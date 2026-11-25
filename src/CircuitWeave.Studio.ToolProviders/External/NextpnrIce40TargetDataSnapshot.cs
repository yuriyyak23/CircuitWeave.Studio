// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Passive digest snapshot for the two candidate HX8K data files. It does not
/// establish a selected FPGA target, qualify nextpnr runtime behavior, or grant
/// permission to execute any external tool.
/// </summary>
public sealed class NextpnrIce40TargetDataSnapshot
{
    public const string ChipDatabaseFile = "chipdb-8k.txt";
    public const string TimingFile = "timings_hx8k.txt";
    public const long MaximumFileBytes = 64L * 1024 * 1024;
    public const long MaximumTotalBytes = 64L * 1024 * 1024;

    private NextpnrIce40TargetDataSnapshot(string directory,
        SortedDictionary<string, string> fileSha256)
    {
        IceboxDirectory = directory;
        FileSha256 = new ReadOnlyDictionary<string, string>(fileSha256);
        IdentitySha256 = ComputeIdentity(fileSha256);
    }

    public string IceboxDirectory { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public string IdentitySha256 { get; }

    public static async Task<NextpnrIce40TargetDataSnapshot> CaptureAsync(string executablePath,
        CancellationToken token = default)
    {
        string executable = SafeToolPaths.RequireCanonicalAbsolute(executablePath);
        if (!Path.GetFileName(executable).Equals("nextpnr-ice40.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("HX8K target data inventory requires the pinned nextpnr-ice40.exe.");
        string bin = Path.GetDirectoryName(executable)!;
        string packageRoot = Directory.GetParent(bin)?.FullName ??
            throw new InvalidDataException("nextpnr-ice40 must be below its package bin directory.");
        string directory = SafeToolPaths.RequireCanonicalAbsolute(Path.Combine(packageRoot, "share", "icebox"));
        SafeToolPaths.CheckComponentsNoLinks(executable, directory: false);
        SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);

        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        long total = 0;
        foreach (string name in new[] { ChipDatabaseFile, TimingFile })
        {
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(directory, name);
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            if (length is < 1 or > MaximumFileBytes || (total = checked(total + length)) > MaximumTotalBytes)
                throw new InvalidDataException("nextpnr-ice40 target data exceeds its file or aggregate size bound.");
            byte[] digest = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != length)
                throw new InvalidDataException("STALE: nextpnr-ice40 target data changed while reading.");
            hashes.Add(name, Convert.ToHexString(digest));
        }
        SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
        return new NextpnrIce40TargetDataSnapshot(directory, hashes);
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> hashes)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        if (hashes.Count != 2 || !hashes.ContainsKey(ChipDatabaseFile) || !hashes.ContainsKey(TimingFile))
            throw new InvalidDataException("HX8K target data identity requires exactly its chip database and timing file.");
        foreach (KeyValuePair<string, string> entry in hashes)
            if (entry.Value is not { Length: 64 } || entry.Value.Any(c => !Uri.IsHexDigit(c)))
                throw new InvalidDataException("HX8K target data contains an invalid SHA-256 pin.");
        string canonical = string.Join('\n', hashes.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public bool Matches(NextpnrIce40TargetDataProfile profile)
    {
        if (profile is null || !SafeToolPaths.Equal(IceboxDirectory, profile.IceboxDirectory) ||
            FileSha256.Count != profile.FileSha256.Count || !IsSha256(profile.IdentitySha256))
            return false;

        try
        {
            string declaredIdentity = ComputeIdentity(profile.FileSha256);
            if (!string.Equals(declaredIdentity, profile.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(IdentitySha256, declaredIdentity, StringComparison.OrdinalIgnoreCase))
                return false;

            foreach (KeyValuePair<string, string> captured in FileSha256)
            {
                if (!profile.FileSha256.TryGetValue(captured.Key, out string? declaredPin) ||
                    !IsSha256(declaredPin) ||
                    !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(captured.Value),
                        Convert.FromHexString(declaredPin)))
                    return false;
            }
            return true;
        }
        catch (InvalidDataException)
        {
            // Public profile objects can be constructed without the JSON reader;
            // malformed or inconsistent pins are an admission refusal.
            return false;
        }
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(Uri.IsHexDigit);
}
