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
    public const string Sky130HdLibertyKey = "usr/share/yosys/sky130_fd_sc_hd__tt_025C_1v80.lib";
    public static IReadOnlyList<string> OptionalFileKeys { get; } = Array.AsReadOnly(new[]
    {
        Sky130HdLibertyKey
    });

    public static IReadOnlyList<string> RequiredFileKeys { get; } = Array.AsReadOnly(new[]
    {
        "usr/bin/bwrap", "usr/bin/cw-cgroup-dir", "usr/bin/dash", "usr/bin/prlimit",
        "usr/bin/setpriv", "usr/bin/cw-run-nobody", "usr/bin/yosys",
        "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
        "usr/lib/x86_64-linux-gnu/libc.so.6", "usr/lib/x86_64-linux-gnu/libcap-ng.so.0",
        "usr/lib/x86_64-linux-gnu/libcap.so.2",
        "usr/lib/x86_64-linux-gnu/libffi.so.8", "usr/lib/x86_64-linux-gnu/libgcc_s.so.1",
        "usr/lib/x86_64-linux-gnu/libdl.so.2", "usr/lib/x86_64-linux-gnu/libm.so.6",
        "usr/lib/x86_64-linux-gnu/libpthread.so.0", "usr/lib/x86_64-linux-gnu/librt.so.1",
        "usr/lib/x86_64-linux-gnu/libpcre2-8.so.0",
        "usr/lib/x86_64-linux-gnu/libreadline.so.8", "usr/lib/x86_64-linux-gnu/libselinux.so.1",
        "usr/lib/x86_64-linux-gnu/libsmartcols.so.1", "usr/lib/x86_64-linux-gnu/libstdc++.so.6",
        "usr/lib/x86_64-linux-gnu/libtcl8.6.so", "usr/lib/x86_64-linux-gnu/libtinfo.so.6",
        "usr/lib/x86_64-linux-gnu/libcrypto.so.3", "usr/lib/x86_64-linux-gnu/libssl.so.3",
        "usr/lib/x86_64-linux-gnu/libz.so.1", "usr/lib/x86_64-linux-gnu/libzstd.so.1",
        "usr/lib/x86_64-linux-gnu/libbz2.so.1.0",
        "usr/lib/x86_64-linux-gnu/yosys-abc"
    }.Concat(YosysWslIce40RuntimeKeys.ShareFileKeys).ToArray());

    /// <summary>Files from the exact locked closure that must regain Linux execute bits after NTFS staging.</summary>
    public static IReadOnlyList<string> ExecutableFileKeys { get; } = Array.AsReadOnly(new[]
    {
        "usr/bin/bwrap", "usr/bin/cw-cgroup-dir", "usr/bin/dash", "usr/bin/prlimit",
        "usr/bin/setpriv", "usr/bin/cw-run-nobody", "usr/bin/yosys",
        "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "usr/lib/x86_64-linux-gnu/yosys-abc"
    });

    public string Distribution { get; }
    public string RuntimeDirectory { get; }
    public string ExpectedVersionOutput { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }
    public long TotalBytes { get; }

    private YosysWslRuntimeSnapshot(YosysWslRuntimeProfile profile, long totalBytes,
        IReadOnlyCollection<string> selectedKeys)
    {
        Distribution = profile.Distribution;
        RuntimeDirectory = profile.RuntimeDirectory;
        ExpectedVersionOutput = profile.ExpectedVersionOutput;
        FileSha256 = new ReadOnlyDictionary<string, string>(selectedKeys.ToDictionary(
            key => key, key => profile.FileSha256[key], StringComparer.Ordinal));
        IdentitySha256 = ComputeIdentity(FileSha256);
        TotalBytes = totalBytes;
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> files)
        => Convert.ToHexString(SHA256.HashData(EncodeInventory(files)));

    internal static byte[] EncodeInventory(IReadOnlyDictionary<string, string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        string canonical = string.Join('\n', files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Encoding.ASCII.GetBytes(canonical);
    }

    public static async Task<YosysWslRuntimeSnapshot> CaptureAsync(
        YosysWslRuntimeProfile profile, CancellationToken cancellationToken = default,
        bool includeSky130HdLiberty = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The pinned WSL Yosys runner requires Windows x64.");
        profile = FreezeAndValidate(profile);
        string[] selectedKeys = includeSky130HdLiberty
            ? RequiredFileKeys.Concat(OptionalFileKeys).ToArray()
            : RequiredFileKeys.ToArray();
        if (includeSky130HdLiberty && !profile.FileSha256.ContainsKey(Sky130HdLibertyKey))
            throw new InvalidDataException("SKY130 HD Liberty data is not pinned in this WSL profile.");

        string root = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        SafeToolPaths.CheckComponentsNoLinks(root, directory: true);
        long total = 0;
        foreach (string relative in selectedKeys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
                throw new FileNotFoundException("Pinned Yosys runtime file is missing: " + relative +
                    ". Restore the exact files from the approved runtime bundle and retain the existing SHA-256 pins.", path);
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = PinnedRuntimeLease.OpenPinnedInput(path);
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
        return new YosysWslRuntimeSnapshot(profile, total, selectedKeys);
    }

    public static void ValidateProfile(YosysWslRuntimeProfile profile) => _ = FreezeAndValidate(profile);

    private static YosysWslRuntimeProfile FreezeAndValidate(YosysWslRuntimeProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // IReadOnlyDictionary can wrap a live map. Validate and hash the same private inventory.
        var pins = new Dictionary<string, string>(StringComparer.Ordinal);
        int limit = RequiredFileKeys.Count + OptionalFileKeys.Count;
        if (profile.FileSha256 is null)
            throw new InvalidDataException("Missing WSL runtime pins.");
        foreach ((string key, string digest) in profile.FileSha256)
        {
            if (pins.Count >= limit || key is null || !pins.TryAdd(key, digest))
                throw new InvalidDataException("Duplicate or unexpected WSL runtime pin.");
        }
        profile = profile with { FileSha256 = pins };
        if (profile.Distribution is not ("Ubuntu" or "Ubuntu-24.04") ||
            !Regex.IsMatch(profile.ExpectedVersionOutput ?? "",
                @"\AYosys 0\.52 \(git sha1 [0-9a-f]{40}\)\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(profile.IdentitySha256 ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
            !(profile.FileSha256.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(RequiredFileKeys) ||
              profile.FileSha256.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(
                  RequiredFileKeys.Concat(OptionalFileKeys))))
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
        return profile;
    }
}
