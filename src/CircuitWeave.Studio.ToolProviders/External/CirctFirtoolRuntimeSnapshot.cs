using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Bounded observation of firtool.exe and direct bin DLLs; not launch approval or full closure.</summary>
public sealed class CirctFirtoolRuntimeSnapshot
{
    public const int MaximumEntries = 4096;
    public const int MaximumFiles = 33;
    public const long MaximumFileBytes = 256L * 1024 * 1024;
    public const long MaximumTotalBytes = 512L * 1024 * 1024;
    private static readonly Regex DllName = new("\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,123}\\.dll\\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private CirctFirtoolRuntimeSnapshot(string executablePath, string libraryDirectory,
        SortedDictionary<string, string> fileSha256, string identitySha256)
    {
        ExecutablePath = executablePath;
        LibraryDirectory = libraryDirectory;
        FileSha256 = fileSha256;
        IdentitySha256 = identitySha256;
    }

    public string ExecutablePath { get; }
    public string LibraryDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    public static async Task<CirctFirtoolRuntimeSnapshot> CaptureAsync(string executablePath,
        string libraryDirectory, CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        string bin = SafeToolPaths.RequireCanonicalAbsolute(libraryDirectory);
        if (!Path.GetFileName(executable).Equals("firtool.exe", StringComparison.OrdinalIgnoreCase) ||
            !SafeToolPaths.Equal(Path.GetDirectoryName(executable)!, bin))
            throw new InvalidDataException("CIRCT firtool runtime must be the firtool.exe file and its direct bin directory.");
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(executable)!).DriveType == DriveType.Network)
            throw new IOException("Network CIRCT firtool runtimes are not supported.");
        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(executable, directory: false);

        string[] entries = Directory.EnumerateFileSystemEntries(bin).Take(MaximumEntries + 1).ToArray();
        if (entries.Length > MaximumEntries) throw new InvalidDataException("CIRCT firtool bin entry limit exceeded.");
        List<string> files = new() { executable };
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase) { "firtool.exe" };
        foreach (string path in entries)
        {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            if (!Path.GetExtension(name).Equals(".dll", StringComparison.OrdinalIgnoreCase)) continue;
            if (!DllName.IsMatch(name) || !names.Add(name) || Directory.Exists(path))
                throw new InvalidDataException("Unsupported or case-aliased CIRCT firtool runtime DLL.");
            files.Add(path);
        }
        if (files.Count > MaximumFiles) throw new InvalidDataException("CIRCT firtool DLL count exceeds the bound.");

        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        long total = 0;
        foreach (string path in files.OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            if (length is < 1 or > MaximumFileBytes || (total += length) > MaximumTotalBytes)
                throw new InvalidDataException("CIRCT firtool runtime file or aggregate size exceeds its bound.");
            ValidatePe(stream, path == executable, path);
            stream.Position = 0;
            byte[] digest = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != length) throw new InvalidDataException("STALE: CIRCT firtool runtime changed while reading.");
            hashes.Add(Path.GetFileName(path), Convert.ToHexString(digest));
        }

        string identity = ComputeIdentity(hashes);
        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        string[] after = Directory.EnumerateFileSystemEntries(bin).Take(MaximumEntries + 1).ToArray();
        string[] beforeDlls = entries.Where(x => Path.GetExtension(x).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(x => Path.GetFileName(x)!).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        string[] afterDlls = after.Where(x => Path.GetExtension(x).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(x => Path.GetFileName(x)!).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        if (after.Length > MaximumEntries || !beforeDlls.SequenceEqual(afterDlls, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("STALE: CIRCT firtool runtime directory inventory changed.");
        foreach (string path in files) SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        return new(executable, bin, hashes, identity);
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        CirctFirtoolRuntimeSnapshot current = await CaptureAsync(ExecutablePath, LibraryDirectory, token);
        if (!string.Equals(current.IdentitySha256, IdentitySha256, StringComparison.Ordinal) ||
            current.FileSha256.Count != FileSha256.Count ||
            current.FileSha256.Any(x => !FileSha256.TryGetValue(x.Key, out string? hash) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(x.Value))))
            throw new InvalidDataException("STALE: CIRCT firtool runtime identity changed.");
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> hashes)
    {
        string canonical = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static void ValidatePe(FileStream stream, bool executable, string path)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using PEReader reader = new(stream, PEStreamOptions.LeaveOpen);
            PEHeaders headers = reader.PEHeaders;
            if (headers.PEHeader?.Magic != PEMagic.PE32Plus || headers.CoffHeader.Machine != Machine.Amd64 ||
                headers.IsDll == executable || headers.CorHeader is not null)
                throw new InvalidDataException("CIRCT firtool runtime must contain native AMD64 PE32+ files of the expected type: " + Path.GetFileName(path));
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidDataException("Malformed CIRCT firtool runtime PE: " + Path.GetFileName(path), ex);
        }
    }
}
