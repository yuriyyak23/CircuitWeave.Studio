using System.Collections.ObjectModel;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Identity snapshot for the observed Windows OSS CAD Suite Yosys distribution.
/// Capturing a snapshot neither authenticates its origin nor authorizes execution.
/// </summary>
public sealed class YosysWindowsInstallation
{
    private static readonly string[] LibraryNames =
    [
        "libgcc_s_seh-1.dll", "libwinpthread-1.dll", "libstdc++-6.dll", "libffi-8.dll",
        "libreadline8.dll", "libtermcap-0.dll", "tcl86.dll", "zlib1.dll"
    ];

    public string ExecutablePath { get; }
    public string LibraryDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    private YosysWindowsInstallation(string executable, string directory, Dictionary<string, string> hashes)
    {
        ExecutablePath = executable;
        LibraryDirectory = directory;
        FileSha256 = new ReadOnlyDictionary<string, string>(hashes);
        // Filenames are fixed ASCII and hashes are fixed uppercase hexadecimal.
        string identity = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value)) + "\n";
        IdentitySha256 = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(identity)));
    }

    public static async Task<YosysWindowsInstallation> CaptureAsync(string executablePath,
        string libraryDirectory, CancellationToken cancellationToken = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        string directory = SafeToolPaths.RequireCanonicalAbsolute(libraryDirectory);
        if (!string.Equals(Path.GetFileName(executable), "yosys.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected yosys.exe.", nameof(executablePath));
        SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
        Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["yosys.exe"] = await HashPeX64Async(executable, false, cancellationToken)
        };
        foreach (string name in LibraryNames)
            hashes.Add(name, await HashPeX64Async(Path.Combine(directory, name), true, cancellationToken));
        return new YosysWindowsInstallation(executable, directory, hashes);
    }

    /// <summary>Reject changed, missing or replaced files; does not eliminate path races.</summary>
    public async Task RequireCurrentAsync(CancellationToken cancellationToken = default)
    {
        YosysWindowsInstallation current = await CaptureAsync(ExecutablePath, LibraryDirectory, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(IdentitySha256),
                Convert.FromHexString(current.IdentitySha256)))
            throw new InvalidDataException("STALE: Yosys executable or dependency changed.");
    }

    private static async Task<string> HashPeX64Async(string path, bool dll, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (file.Length is < 64 or > 256L * 1024 * 1024)
            throw new InvalidDataException("Yosys binary size outside policy.");
        using (PEReader pe = new PEReader(file, PEStreamOptions.LeaveOpen))
        {
            PEHeaders header = pe.PEHeaders;
            if (header.PEHeader is null || header.CoffHeader.Machine != Machine.Amd64 ||
                header.PEHeader.Magic != PEMagic.PE32Plus ||
                ((header.CoffHeader.Characteristics & Characteristics.Dll) != 0) != dll)
                throw new InvalidDataException("Expected a Windows x64 " + (dll ? "DLL." : "executable."));
        }
        file.Position = 0;
        return Convert.ToHexString(await SHA256.HashDataAsync(file, token));
    }
}
