// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Bounded identity inventory for the pinned Verilator executable and all direct
/// suite-bin/suite-lib DLLs. It is not complete loader closure or source approval.
/// </summary>
public sealed class VerilatorRuntimeSnapshot
{
    public const int MaximumFileCount = 512;
    public const long MaximumFileBytes = 256L * 1024 * 1024;
    public const long MaximumTotalBytes = 512L * 1024 * 1024;

    private VerilatorRuntimeSnapshot(string executablePath, string binDirectory,
        string libraryDirectory, SortedDictionary<string, string> fileSha256,
        string identitySha256)
    {
        ExecutablePath = executablePath;
        BinDirectory = binDirectory;
        LibraryDirectory = libraryDirectory;
        FileSha256 = fileSha256;
        IdentitySha256 = identitySha256;
    }

    public string ExecutablePath { get; }
    public string BinDirectory { get; }
    public string LibraryDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    public static async Task<VerilatorRuntimeSnapshot> CaptureAsync(string executablePath,
        CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        string bin = Path.GetDirectoryName(executable)!;
        string suite = Directory.GetParent(bin)?.FullName ??
            throw new InvalidDataException("Verilator executable has no suite root.");
        string library = Path.Combine(suite, "lib");
        if (!Path.GetFileName(executable).Equals("verilator_bin.exe", StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(bin) || !Directory.Exists(library))
            throw new InvalidDataException("Verilator runtime requires bin\\verilator_bin.exe and its sibling suite lib directory.");
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(executable)!).DriveType == DriveType.Network)
            throw new IOException("Network Verilator runtimes are not supported.");

        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        List<(string Key, string Path, bool Executable)> paths = new List<(string Key, string Path, bool Executable)>
        {
            ("bin/verilator_bin.exe", executable, true)
        };
        AddDlls(bin, "bin", paths);
        AddDlls(library, "lib", paths);
        if (paths.Count is < 2 or > MaximumFileCount)
            throw new InvalidDataException("Verilator runtime DLL inventory is empty or exceeds its file-count bound.");

        HashSet<string> flatNames = new(StringComparer.OrdinalIgnoreCase);
        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        long total = 0;
        foreach ((string key, string path, bool isExecutable) in paths.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            if (!flatNames.Add(name))
                throw new InvalidDataException("Verilator runtime has colliding DLL names that cannot be staged safely.");
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            if (length is < 1 or > MaximumFileBytes || (total += length) > MaximumTotalBytes)
                throw new InvalidDataException("Verilator runtime file or aggregate size exceeds its bound.");
            ValidatePe(stream, isExecutable, name);
            stream.Position = 0;
            byte[] digest = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != length) throw new InvalidDataException("STALE: Verilator runtime changed while reading.");
            hashes.Add(key, Convert.ToHexString(digest));
        }

        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        foreach ((string Key, string Path, bool Executable) file in paths) SafeToolPaths.CheckComponentsNoLinks(file.Path, directory: false);
        return new(executable, bin, library, hashes, ComputeIdentity(hashes));
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        VerilatorRuntimeSnapshot current = await CaptureAsync(ExecutablePath, token);
        if (!string.Equals(current.IdentitySha256, IdentitySha256, StringComparison.Ordinal) ||
            current.FileSha256.Count != FileSha256.Count || current.FileSha256.Any(x =>
                !FileSha256.TryGetValue(x.Key, out string? hash) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(x.Value))))
            throw new InvalidDataException("STALE: Verilator runtime identity changed.");
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> hashes)
    {
        string canonical = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static void AddDlls(string directory, string keyPrefix,
        List<(string Key, string Path, bool Executable)> paths)
    {
        int seen = 0;
        foreach (string path in Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            if (++seen > MaximumFileCount) throw new InvalidDataException("Verilator runtime directory entry limit exceeded.");
            string name = Path.GetFileName(path);
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,127}\\.dll\\z",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                throw new InvalidDataException("Verilator runtime contains an unsupported DLL filename.");
            paths.Add((keyPrefix + "/" + name, path, false));
            if (paths.Count > MaximumFileCount) throw new InvalidDataException("Verilator runtime file-count bound exceeded.");
        }
    }

    private static void ValidatePe(FileStream stream, bool executable, string name)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using PEReader reader = new(stream, PEStreamOptions.LeaveOpen);
            PEHeaders headers = reader.PEHeaders;
            if (headers.PEHeader?.Magic != PEMagic.PE32Plus || headers.CoffHeader.Machine != Machine.Amd64 ||
                headers.IsDll == executable || headers.CorHeader is not null)
                throw new InvalidDataException("Verilator runtime must contain native AMD64 PE32+ files of the expected type: " + name);
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidDataException("Verilator runtime contains a malformed PE image: " + name, ex);
        }
    }
}
