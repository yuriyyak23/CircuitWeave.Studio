using System.Collections.ObjectModel;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Identity of the selected GTKWave EXE, direct bin DLLs, and recursive lib DLLs.
/// This is not publisher authentication or a complete plugin inventory.
/// </summary>
public sealed class GtkWaveRuntimeSnapshot
{
    public string ExecutablePath { get; }
    public string LibraryDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    private GtkWaveRuntimeSnapshot(string executable, string library, Dictionary<string, string> files)
    {
        ExecutablePath = executable;
        LibraryDirectory = library;
        FileSha256 = new ReadOnlyDictionary<string, string>(files);
        string canonical = string.Join('\n', files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value)) + "\n";
        IdentitySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static async Task<GtkWaveRuntimeSnapshot> CaptureAsync(string executablePath,
        string libraryDirectory, CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        string library = SafeToolPaths.RequireCanonicalAbsolute(libraryDirectory);
        if (!string.Equals(Path.GetFileName(executable), "gtkwave.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select gtkwave.exe.");
        string bin = Path.GetDirectoryName(executable)!;
        if (bin.Contains(';') || library.Contains(';'))
            throw new ArgumentException("GTKWave runtime paths cannot contain PATH separators.");
        if (SafeToolPaths.Equal(bin, library)) throw new ArgumentException("Select separate bin and library directories.");
        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(executable, directory: false);
        List<(string Name, string Path)> entries = new List<(string Name, string Path)> { ("bin/gtkwave.exe", executable) };
        int visited = 0;
        foreach ((string? label, string? root) in new[] { ("bin", bin), ("lib", library) })
        {
            IEnumerable<string> paths;
            if (label == "lib")
            {
                List<string> discovered = new List<string>();
                Stack<(string Path, int Depth)> pending = new();
                pending.Push((root, 0));
                while (pending.Count != 0)
                {
                    token.ThrowIfCancellationRequested();
                    (string? directory, int depth) = pending.Pop();
                    foreach (string child in Directory.EnumerateFileSystemEntries(directory))
                    {
                        token.ThrowIfCancellationRequested();
                        if (++visited > 16384)
                            throw new InvalidDataException("Runtime directory entry count exceeds 16384.");
                        bool isDirectory = Directory.Exists(child);
                        SafeToolPaths.CheckComponentsNoLinks(child, directory: isDirectory);
                        if (isDirectory)
                        {
                            if (depth >= 32) throw new InvalidDataException("Runtime directory depth exceeds 32.");
                            pending.Push((child, depth + 1));
                        }
                        else if (Path.GetExtension(child).Equals(".dll", StringComparison.OrdinalIgnoreCase)) discovered.Add(child);
                        if (discovered.Count + entries.Count > 1025)
                            throw new InvalidDataException("Runtime DLL count exceeds 1024.");
                    }
                }
                paths = discovered;
            }
            else
            {
                List<string> discovered = new();
                foreach (string child in Directory.EnumerateFileSystemEntries(root))
                {
                    token.ThrowIfCancellationRequested();
                    if (++visited > 16384)
                        throw new InvalidDataException("Runtime directory entry count exceeds 16384.");
                    if (!Directory.Exists(child) && Path.GetExtension(child).Equals(".dll", StringComparison.OrdinalIgnoreCase))
                        discovered.Add(child);
                }
                paths = discovered;
            }
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                string name = Path.GetFileName(path);
                if (name.Length > 128 || name.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+')))
                    throw new InvalidDataException("Unsupported DLL name in selected runtime directory.");
                SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
                string relative = label == "lib" ? Path.GetRelativePath(library, path).Replace('\\', '/') : name;
                entries.Add((label + "/" + relative, path));
                if (entries.Count > 1025) throw new InvalidDataException("Runtime DLL count exceeds 1024.");
            }
        }
        if (entries.Count == 1) throw new InvalidDataException("No runtime DLLs found.");
        if (entries.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Count)
            throw new InvalidDataException("Case-aliased runtime files are not supported.");
        Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        long total = 0;
        foreach ((string? name, string? path) in entries.OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length is < 1 or > 256L * 1024 * 1024 || (total = checked(total + file.Length)) > 1024L * 1024 * 1024)
                throw new InvalidDataException("Runtime file size exceeds policy.");
            // Pin only a loadable native x64 runtime, rather than blessing arbitrary
            // bytes merely because their file name ends in .dll.
            try
            {
                using PEReader pe = new PEReader(file, PEStreamOptions.LeaveOpen);
                bool expectedDll = name != "bin/gtkwave.exe";
                if (pe.PEHeaders.PEHeader is not { Magic: PEMagic.PE32Plus } ||
                    pe.PEHeaders.CoffHeader.Machine != Machine.Amd64 ||
                    pe.PEHeaders.IsDll != expectedDll || pe.PEHeaders.CorHeader is not null)
                    throw new InvalidDataException("Expected a native Windows x64 " +
                        (expectedDll ? "runtime DLL: " : "GTKWave executable: ") + name);
                file.Position = 0;
            }
            catch (BadImageFormatException ex)
            {
                throw new InvalidDataException("Invalid Windows PE runtime file: " + name, ex);
            }
            hashes.Add(name, Convert.ToHexString(await SHA256.HashDataAsync(file, token)));
        }
        return new GtkWaveRuntimeSnapshot(executable, library, hashes);
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        GtkWaveRuntimeSnapshot current = await CaptureAsync(ExecutablePath, LibraryDirectory, token);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(IdentitySha256),
                Convert.FromHexString(current.IdentitySha256)))
            throw new InvalidDataException("STALE: GTKWave executable or runtime DLL set changed.");
    }
}
