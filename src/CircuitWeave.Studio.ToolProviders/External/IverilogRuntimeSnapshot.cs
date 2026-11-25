// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Bounded identity for the pinned Icarus version and compile-only package closure: iverilog.exe,
/// the complete lib/ivl support tree, and the statically observed GNU runtime DLLs.
/// This is a package snapshot, not a dynamic loader trace or source execution approval.
/// </summary>
public sealed class IverilogRuntimeSnapshot
{
    public const int MaximumFileCount = 128;
    public const long MaximumFileBytes = 256L * 1024 * 1024;
    public const long MaximumTotalBytes = 512L * 1024 * 1024;
    private static readonly string[] RuntimeLibraries =
        ["libgcc_s_seh-1.dll", "libstdc++-6.dll", "libwinpthread-1.dll"];
    private static readonly HashSet<string> SupportExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".conf", ".exe", ".tgt", ".vams", ".vpi" };

    private IverilogRuntimeSnapshot(string executablePath, string suiteRoot,
        IReadOnlyDictionary<string, string> fileSha256, string identitySha256)
    {
        ExecutablePath = executablePath;
        SuiteRoot = suiteRoot;
        FileSha256 = fileSha256;
        IdentitySha256 = identitySha256;
    }

    public string ExecutablePath { get; }
    public string SuiteRoot { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    public static async Task<IverilogRuntimeSnapshot> CaptureAsync(string executablePath,
        CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        string bin = Path.GetDirectoryName(executable)!;
        string suite = Directory.GetParent(bin)?.FullName ??
            throw new InvalidDataException("Icarus executable has no suite root.");
        string library = Path.Combine(suite, "lib");
        string ivl = Path.Combine(library, "ivl");
        if (!Path.GetFileName(executable).Equals("iverilog.exe", StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(bin) || !Directory.Exists(library) || !Directory.Exists(ivl))
            throw new InvalidDataException("Icarus runtime requires bin\\iverilog.exe and its suite lib\\ivl tree.");
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(executable)!).DriveType == DriveType.Network)
            throw new IOException("Network Icarus runtimes are not supported.");

        foreach (string directory in new[] { bin, library, ivl })
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
        string include = Path.Combine(ivl, "include");
        if (Directory.Exists(include)) SafeToolPaths.CheckComponentsNoLinks(include, directory: true);

        List<(string Key, string Path, bool Executable, bool NativeDll)> files =
        [ ("bin/iverilog.exe", executable, true, false) ];
        int entries = 0;
        Stack<string> pendingDirectories = new();
        pendingDirectories.Push(ivl);
        while (pendingDirectories.Count > 0)
        {
            string currentDirectory = pendingDirectories.Pop();
            foreach (string path in Directory.EnumerateFileSystemEntries(currentDirectory))
            {
                token.ThrowIfCancellationRequested();
                if (++entries > MaximumFileCount * 2)
                    throw new InvalidDataException("Icarus support-tree entry limit exceeded.");
                FileAttributes attributes = File.GetAttributes(path);
                bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                SafeToolPaths.CheckComponentsNoLinks(path, directory: isDirectory);
                string relative = Path.GetRelativePath(library, path).Replace('\\', '/');
                if (Path.IsPathRooted(relative) || relative.Split('/').Any(x => x is "" or "." or ".."))
                    throw new InvalidDataException("Icarus support tree contains an unsafe relative path.");
                string key = "lib/" + relative;
                if (isDirectory)
                {
                    if (!key.Equals("lib/ivl/include", StringComparison.Ordinal))
                        throw new InvalidDataException("Icarus support tree contains an unexpected directory.");
                    pendingDirectories.Push(path);
                    continue;
                }
                string extension = Path.GetExtension(path);
                if (!SupportExtensions.Contains(extension))
                    throw new InvalidDataException("Icarus support tree contains an unsupported file type: " + extension);
                bool exe = extension.Equals(".exe", StringComparison.OrdinalIgnoreCase);
                bool nativeDll = extension.Equals(".tgt", StringComparison.OrdinalIgnoreCase) ||
                    extension.Equals(".vpi", StringComparison.OrdinalIgnoreCase);
                files.Add((key, path, exe, nativeDll));
            }
        }
        foreach (string name in RuntimeLibraries)
            files.Add(("lib/" + name, Path.Combine(library, name), false, true));
        if (files.Count is < 2 or > MaximumFileCount)
            throw new InvalidDataException("Icarus runtime file-count bound exceeded.");
        foreach (string required in new[] { "lib/ivl/ivl.exe", "lib/ivl/ivlpp.exe", "lib/ivl/vhdlpp.exe" })
            if (!files.Any(x => x.Key.Equals(required, StringComparison.Ordinal)))
                throw new InvalidDataException("Icarus support tree is incomplete: " + required);

        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        long total = 0;
        foreach ((string key, string path, bool isExecutable, bool nativeDll) in files.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            if (length is < 1 or > MaximumFileBytes || (total += length) > MaximumTotalBytes)
                throw new InvalidDataException("Icarus runtime file or aggregate size exceeds its bound.");
            if (isExecutable || nativeDll) ValidatePe(stream, isExecutable, key);
            stream.Position = 0;
            byte[] digest = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != length) throw new InvalidDataException("STALE: Icarus runtime changed while reading.");
            if (!hashes.TryAdd(key, Convert.ToHexString(digest)))
                throw new InvalidDataException("Icarus runtime has duplicate file keys.");
        }

        SortedDictionary<string, string> frozen = new(hashes, StringComparer.Ordinal);
        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(ivl, directory: true);
        foreach ((string Key, string Path, bool Executable, bool NativeDll) file in files) SafeToolPaths.CheckComponentsNoLinks(file.Path, directory: false);
        return new(executable, suite,
            new ReadOnlyDictionary<string, string>(frozen), ComputeIdentity(frozen));
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        IverilogRuntimeSnapshot current = await CaptureAsync(ExecutablePath, token);
        if (!string.Equals(current.IdentitySha256, IdentitySha256, StringComparison.Ordinal) ||
            current.FileSha256.Count != FileSha256.Count || current.FileSha256.Any(x =>
                !FileSha256.TryGetValue(x.Key, out string? hash) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(x.Value))))
            throw new InvalidDataException("STALE: Icarus runtime identity changed.");
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> hashes)
    {
        string canonical = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static void ValidatePe(FileStream stream, bool executable, string key)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using PEReader reader = new(stream, PEStreamOptions.LeaveOpen);
            PEHeaders headers = reader.PEHeaders;
            if (headers.PEHeader?.Magic != PEMagic.PE32Plus || headers.CoffHeader.Machine != Machine.Amd64 ||
                headers.IsDll == executable || headers.CorHeader is not null)
                throw new InvalidDataException("Icarus runtime must contain native AMD64 PE32+ images of the expected type: " + key);
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidDataException("Icarus runtime contains a malformed PE image: " + key, ex);
        }
    }
}
