using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Profile metadata for the separately pinned Linux Yosys/bubblewrap runtime.</summary>
public sealed record YosysWslRuntimeProfile(string Distribution, string RuntimeDirectory,
    string ExpectedVersionOutput, IReadOnlyDictionary<string, string> FileSha256,
    string IdentitySha256);

/// <summary>Current identity of the complete WSL ELF closure; setup metadata grants no launch permission.</summary>
public sealed class YosysWslRuntimeSnapshot
{
    public const long MaximumFileBytes = 64L * 1024 * 1024;
    public const long MaximumTotalBytes = 128L * 1024 * 1024;

    public static IReadOnlyList<string> RequiredFileKeys { get; } = Array.AsReadOnly(new[]
    {
        "usr/bin/bwrap", "usr/bin/dash", "usr/bin/mkdir", "usr/bin/prlimit", "usr/bin/rmdir",
        "usr/bin/setpriv", "usr/bin/yosys",
        "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
        "usr/lib/x86_64-linux-gnu/libc.so.6", "usr/lib/x86_64-linux-gnu/libcap-ng.so.0",
        "usr/lib/x86_64-linux-gnu/libcap.so.2",
        "usr/lib/x86_64-linux-gnu/libffi.so.8", "usr/lib/x86_64-linux-gnu/libgcc_s.so.1",
        "usr/lib/x86_64-linux-gnu/libm.so.6", "usr/lib/x86_64-linux-gnu/libpcre2-8.so.0",
        "usr/lib/x86_64-linux-gnu/libreadline.so.8", "usr/lib/x86_64-linux-gnu/libselinux.so.1",
        "usr/lib/x86_64-linux-gnu/libsystemd.so.0",
        "usr/lib/x86_64-linux-gnu/libsmartcols.so.1", "usr/lib/x86_64-linux-gnu/libstdc++.so.6",
        "usr/lib/x86_64-linux-gnu/libtcl8.6.so", "usr/lib/x86_64-linux-gnu/libtinfo.so.6",
        "usr/lib/x86_64-linux-gnu/libz.so.1",
        "usr/lib/x86_64-linux-gnu/libbz2.so.1.0",
        "usr/lib/x86_64-linux-gnu/yosys-abc"
    }.Concat(YosysWslIce40RuntimeKeys.ShareFileKeys).ToArray());

    public string Distribution { get; }
    public string RuntimeDirectory { get; }
    public string ExpectedVersionOutput { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }
    public long TotalBytes { get; }

    private YosysWslRuntimeSnapshot(YosysWslRuntimeProfile profile, long totalBytes)
    {
        Distribution = profile.Distribution;
        RuntimeDirectory = profile.RuntimeDirectory;
        ExpectedVersionOutput = profile.ExpectedVersionOutput;
        FileSha256 = new ReadOnlyDictionary<string, string>(
            profile.FileSha256.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal));
        IdentitySha256 = profile.IdentitySha256;
        TotalBytes = totalBytes;
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        string canonical = string.Join('\n', files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(canonical)));
    }

    public static async Task<YosysWslRuntimeSnapshot> CaptureAsync(
        YosysWslRuntimeProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The pinned WSL Yosys runner requires Windows x64.");
        ValidateProfile(profile);

        string root = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        long total = 0;
        foreach (string relative in RequiredFileKeys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            bool isYosysShareData = relative.StartsWith("usr/share/yosys/", StringComparison.Ordinal);
            if ((!isYosysShareData && stream.Length < 1) || stream.Length > MaximumFileBytes)
                throw new InvalidDataException("Pinned WSL runtime file is outside its size limit: " + relative);
            total = checked(total + stream.Length);
            if (total > MaximumTotalBytes)
                throw new InvalidDataException("Pinned WSL runtime exceeds its total byte limit.");
            string digest = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(digest),
                    Convert.FromHexString(profile.FileSha256[relative])))
                throw new InvalidDataException("STALE: WSL runtime file differs from its profile pin: " + relative);
        }
        return new YosysWslRuntimeSnapshot(profile, total);
    }

    public static void ValidateProfile(YosysWslRuntimeProfile profile)
    {
        if (!string.Equals(profile.Distribution, "Ubuntu", StringComparison.Ordinal) ||
            !Regex.IsMatch(profile.ExpectedVersionOutput ?? "",
                @"\AYosys 0\.52 \(git sha1 [0-9a-f]{40}\)\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.IdentitySha256 ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            profile.FileSha256 is null || profile.FileSha256.Count != RequiredFileKeys.Count ||
            !profile.FileSha256.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(RequiredFileKeys))
            throw new InvalidDataException("Invalid pinned WSL Yosys runtime profile.");

        foreach ((string path, string digest) in profile.FileSha256)
        {
            if (!Regex.IsMatch(path, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z", RegexOptions.CultureInvariant) ||
                path.Split('/').Any(segment => segment is "." or "..") ||
                !Regex.IsMatch(digest ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant))
                throw new InvalidDataException("Invalid WSL runtime file pin.");
        }
        string identity = profile.IdentitySha256 ?? throw new InvalidDataException("Missing WSL runtime identity.");
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(ComputeIdentity(profile.FileSha256)),
                Convert.FromHexString(identity)))
            throw new InvalidDataException("WSL runtime aggregate identity differs from its file pins.");
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
    }
}
