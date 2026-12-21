// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Verified OpenROAD ELF/Tcl runtime and exact sample SKY130 HD collateral.</summary>
public sealed class OpenRoadWslRuntimeSnapshot
{
    private const string ExpectedLockSha256 = "7D2FACE7158F70C352D9C69B4828A072D806EDBA6AE92E6C0938809D794D938B";
    private const string ExpectedRuntimeIdentitySha256 = "3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3";
    private const string ExpectedLibertySha256 = "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9";
    private const string ExpectedTechnologyLefSha256 = "8E99B4E8B016DB0713029EBCAE6B2CC2AEDD9C2C49682E2F23521DD0B1A2085E";
    private const string ExpectedCellLefSha256 = "44180AAA0068B1FCB0789F128B090304C01AD48F511D3F7AFA66C90B3E176EC5";
    public const int MaximumManifestBytes = 1024 * 1024;
    internal const int MaximumCollateralBytes = 32 * 1024 * 1024;
    public const int MaximumFileCount = 512;
    public const long MaximumFileBytes = 128L * 1024 * 1024;
    public const long MaximumTotalBytes = 512L * 1024 * 1024;

    public OpenRoadWslRuntimeProfile Profile { get; }
    public IReadOnlyDictionary<string, (long Length, string Sha256)> Files { get; }
    internal ReadOnlyMemory<byte> LockBytes { get; }
    public long TotalBytes { get; }

    private OpenRoadWslRuntimeSnapshot(OpenRoadWslRuntimeProfile profile,
        SortedDictionary<string, (long Length, string Sha256)> files, long totalBytes, byte[] lockBytes)
    {
        Profile = profile;
        Files = new ReadOnlyDictionary<string, (long Length, string Sha256)>(files);
        TotalBytes = totalBytes;
        LockBytes = lockBytes;
    }

    public static async Task<OpenRoadWslRuntimeSnapshot> CaptureAsync(OpenRoadWslRuntimeProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ValidateProfile(profile);
        SafeToolPaths.CheckComponentsNoLinks(profile.RuntimeDirectory, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(profile.LockFilePath, directory: false);
        await using FileStream lockStream = new(profile.LockFilePath, FileMode.Open, FileAccess.Read,
            FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (lockStream.Length is < 1 or > MaximumManifestBytes)
            throw new InvalidDataException("OpenROAD runtime lock exceeds its size limit.");
        byte[] lockBytes = new byte[(int)lockStream.Length];
        await lockStream.ReadExactlyAsync(lockBytes, cancellationToken).ConfigureAwait(false);
        if (lockStream.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(lockBytes), Convert.FromHexString(profile.LockFileSha256)))
            throw new InvalidDataException("STALE: OpenROAD runtime lock differs from its pinned SHA-256.");

        using JsonDocument document = JsonDocument.Parse(lockBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schema", out JsonElement schema) || schema.GetInt32() != 1 ||
            !root.TryGetProperty("version", out JsonElement version) || version.GetString() != profile.ExpectedVersion ||
            !root.TryGetProperty("identitySha256", out JsonElement identity) ||
            !string.Equals(identity.GetString(), profile.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
            !root.TryGetProperty("files", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array ||
            entries.GetArrayLength() is < 1 or > MaximumFileCount)
            throw new InvalidDataException("OpenROAD runtime lock schema, version or identity is invalid.");

        SortedDictionary<string, (long Length, string Sha256)> expected = new(StringComparer.Ordinal);
        StringBuilder canonical = new();
        foreach (JsonElement entry in entries.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ValueKind != JsonValueKind.Object ||
                !entry.TryGetProperty("path", out JsonElement pathElement) || pathElement.GetString() is not { } relative ||
                !entry.TryGetProperty("length", out JsonElement lengthElement) || !lengthElement.TryGetInt64(out long length) || length < 1 ||
                !entry.TryGetProperty("sha256", out JsonElement shaElement) || shaElement.GetString() is not { } sha ||
                !Regex.IsMatch(relative, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z", RegexOptions.CultureInvariant) ||
                relative.Split('/').Any(part => part is "." or "..") ||
                !Regex.IsMatch(sha, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
                !expected.TryAdd(relative, (length, sha.ToUpperInvariant())))
                throw new InvalidDataException("Invalid OpenROAD runtime file entry.");
            canonical.Append(relative).Append('\t').Append(length.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append('\t').Append(sha.ToUpperInvariant()).Append('\n');
        }
        string computedIdentity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString())));
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(computedIdentity),
                Convert.FromHexString(profile.IdentitySha256)) ||
            !expected.ContainsKey("usr/bin/openroad") ||
            !expected.TryGetValue("usr/bin/dash", out (long Length, string Sha256) dashPin) ||
            !string.Equals(dashPin.Sha256, "86D31F6FB799E91FA21BAD341484564510CA287703A16E9E46C53338776F4F42", StringComparison.Ordinal) ||
            !expected.TryGetValue("usr/bin/bwrap", out (long Length, string Sha256) bwrapPin) ||
            !string.Equals(bwrapPin.Sha256, "E318903862396F96DE3DF57264E0158682B952FD3FB53AC23D876413E7B30F71", StringComparison.Ordinal) ||
            !expected.ContainsKey("lib64/ld-linux-x86-64.so.2") ||
            !expected.ContainsKey("usr/lib/tcltk/x86_64-linux-gnu/tclreadline2.3.8/pkgIndex.tcl") ||
            !expected.ContainsKey("usr/share/tcltk/tcl8.6/init.tcl"))
            throw new InvalidDataException("OpenROAD runtime identity or required executable/Tcl files are incomplete.");

        long total = 0;
        foreach ((string relative, (long expectedLength, string expectedSha)) in expected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(profile.RuntimeDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != expectedLength || stream.Length > MaximumFileBytes)
                throw new InvalidDataException("OpenROAD runtime file length differs from lock: " + relative);
            total = checked(total + expectedLength);
            if (total > MaximumTotalBytes)
                throw new InvalidDataException("OpenROAD runtime exceeds its aggregate size limit.");
            byte[] digest = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expectedSha)))
                throw new InvalidDataException("STALE: OpenROAD runtime file differs from lock: " + relative);
        }
        int observedFiles = 0;
        foreach (string path in EnumerateRegularFiles(profile.RuntimeDirectory, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++observedFiles > MaximumFileCount)
                throw new InvalidDataException("OpenROAD runtime exceeds its file count limit.");
            string relative = Path.GetRelativePath(profile.RuntimeDirectory, path).Replace(Path.DirectorySeparatorChar, '/');
            if (!expected.ContainsKey(relative))
                throw new InvalidDataException("STALE: unpinned OpenROAD runtime file was added.");
        }
        if (observedFiles != expected.Count)
            throw new InvalidDataException("OpenROAD runtime inventory differs from the lock.");
        await VerifyCollateralAsync(profile.LibertyPath, profile.LibertySha256, cancellationToken).ConfigureAwait(false);
        await VerifyCollateralAsync(profile.TechnologyLefPath, profile.TechnologyLefSha256, cancellationToken).ConfigureAwait(false);
        await VerifyCollateralAsync(profile.CellLefPath, profile.CellLefSha256, cancellationToken).ConfigureAwait(false);
        return new(profile, expected, total, lockBytes);
    }

    public static void ValidateProfile(OpenRoadWslRuntimeProfile profile)
    {
        string[] hashes = [profile.LockFileSha256, profile.IdentitySha256, profile.LibertySha256,
            profile.TechnologyLefSha256, profile.CellLefSha256];
        if (profile.Distribution != "Ubuntu-24.04" || profile.ExpectedVersion != "26Q2-1164-g08f67ee5ec" ||
            !((string.Equals(profile.LockFileSha256, ExpectedLockSha256, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(profile.IdentitySha256, ExpectedRuntimeIdentitySha256, StringComparison.OrdinalIgnoreCase)) ||
              (string.Equals(profile.LockFileSha256, "FE1F321F1B93F922200968146C8725835BEBCEB0D1BBB7A6546E9873EB4EF78B", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(profile.IdentitySha256, "DB3D3DC20FA3EDDD2C97A02102DA6BB2BA6906F01DFF658DB9732F76D8739AA4", StringComparison.OrdinalIgnoreCase))) ||
            !string.Equals(profile.LibertySha256, ExpectedLibertySha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(profile.TechnologyLefSha256, ExpectedTechnologyLefSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(profile.CellLefSha256, ExpectedCellLefSha256, StringComparison.OrdinalIgnoreCase) ||
            hashes.Any(hash => !Regex.IsMatch(hash ?? "", @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant)))
            throw new InvalidDataException("Invalid pinned OpenROAD profile identity.");
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.LockFilePath);
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.LibertyPath);
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.TechnologyLefPath);
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.CellLefPath);
    }

    private static async Task VerifyCollateralAsync(string path, string expected, CancellationToken token)
    {
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > MaximumCollateralBytes)
            throw new InvalidDataException("OpenROAD technology collateral is empty or exceeds its size limit.");
        byte[] digest = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expected)))
            throw new InvalidDataException("STALE: pinned OpenROAD technology collateral changed.");
    }

    private static IEnumerable<string> EnumerateRegularFiles(string root, CancellationToken token)
    {
        Stack<string> pending = new();
        pending.Push(root);
        int entries = 0;
        while (pending.Count != 0)
        {
            token.ThrowIfCancellationRequested();
            string directory = pending.Pop();
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                if (++entries > MaximumFileCount * 8)
                    throw new InvalidDataException("OpenROAD runtime directory inventory exceeds its limit.");
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("OpenROAD runtime may not contain reparse points.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
                else yield return entry;
            }
        }
    }
}
