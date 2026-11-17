// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Bounded, separate vvp runtime identity for fixed version inspection; not simulation approval.</summary>
public sealed class VvpRuntimeSnapshot
{
    public const int FileCount = 7;
    public const long MaximumFileBytes = 256L * 1024 * 1024;
    public const long MaximumTotalBytes = 512L * 1024 * 1024;
    private static readonly string[] RuntimeDlls =
    [
        "libgcc_s_seh-1.dll", "libreadline8.dll", "libstdc++-6.dll",
        "libwinpthread-1.dll", "libtermcap-0.dll"
    ];

    private VvpRuntimeSnapshot(string executablePath, string libraryDirectory,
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

    public static async Task<VvpRuntimeSnapshot> CaptureAsync(string executablePath,
        string libraryDirectory, CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        string library = SafeToolPaths.RequireCanonicalAbsolute(libraryDirectory);
        string bin = Path.GetDirectoryName(executable)!;
        string suite = Directory.GetParent(bin)?.FullName ??
            throw new InvalidDataException("vvp executable has no suite root.");
        if (!Path.GetFileName(executable).Equals("vvp.exe", StringComparison.OrdinalIgnoreCase) ||
            !SafeToolPaths.Equal(library, Path.Combine(suite, "lib")))
            throw new InvalidDataException("vvp runtime requires bin\\vvp.exe and its sibling suite lib directory.");
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(executable)!).DriveType == DriveType.Network)
            throw new IOException("Network vvp runtimes are not supported.");

        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        List<(string Key, string Path, bool Executable)> files =
        [
            ("bin/vvp.exe", executable, true),
            ("bin/libvvp-1.dll", Path.Combine(bin, "libvvp-1.dll"), false)
        ];
        foreach (string name in RuntimeDlls)
            files.Add(("lib/" + name, Path.Combine(library, name), false));

        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        long total = 0;
        foreach ((string key, string path, bool isExecutable) in files.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            if (length is < 1 or > MaximumFileBytes || (total += length) > MaximumTotalBytes)
                throw new InvalidDataException("vvp runtime file or aggregate size exceeds its bound.");
            ValidatePe(stream, isExecutable, path);
            stream.Position = 0;
            byte[] digest = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != length) throw new InvalidDataException("STALE: vvp runtime changed while reading.");
            hashes.Add(key, Convert.ToHexString(digest));
        }

        string identity = ComputeIdentity(hashes);
        SafeToolPaths.CheckComponentsNoLinks(bin, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(library, directory: true);
        foreach ((string Key, string Path, bool Executable) file in files) SafeToolPaths.CheckComponentsNoLinks(file.Path, directory: false);
        return new(executable, library, hashes, identity);
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        VvpRuntimeSnapshot current = await CaptureAsync(ExecutablePath, LibraryDirectory, token);
        if (!string.Equals(current.IdentitySha256, IdentitySha256, StringComparison.Ordinal) ||
            current.FileSha256.Count != FileSha256.Count || current.FileSha256.Any(x =>
                !FileSha256.TryGetValue(x.Key, out string? hash) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), Convert.FromHexString(x.Value))))
            throw new InvalidDataException("STALE: vvp runtime identity changed.");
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
                throw new InvalidDataException("vvp runtime must contain native AMD64 PE32+ files of the expected type: " + Path.GetFileName(path));
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidDataException("vvp runtime contains a malformed PE image: " + Path.GetFileName(path), ex);
        }
    }
}
