// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Verifies the separately packaged standalone OpenSTA runtime closure.</summary>
public sealed class OpenStaWslRuntimeSnapshot
{
    public const string ExpectedLockSha256 = "13CE34B3FEDD468BE86B0E8384772C4B515A41DF785E30A522B74334429E5128";
    public const string ExpectedRuntimeIdentitySha256 = "9150F1C499BDD9DD97FD7FD6A6544EFB6D340174965562DD9D0E5A88830CA674";
    public const string ExpectedExecutableSha256 = "35C1F0B1EFEEE0757D7B33FE15322ED2580B7C21616E3266F29808D5DBCB266E";
    public const int MaximumManifestBytes = 1024 * 1024;
    public const int MaximumFileCount = 512;
    public const long MaximumFileBytes = 32L * 1024 * 1024;
    public const long MaximumTotalBytes = 64L * 1024 * 1024;

    public OpenStaWslRuntimeProfile Profile { get; }
    public IReadOnlyDictionary<string, (long Length, string Sha256)> Files { get; }
    public long TotalBytes { get; }

    private OpenStaWslRuntimeSnapshot(OpenStaWslRuntimeProfile profile,
        SortedDictionary<string, (long Length, string Sha256)> files, long totalBytes)
    {
        Profile = profile;
        Files = new ReadOnlyDictionary<string, (long Length, string Sha256)>(files);
        TotalBytes = totalBytes;
    }

    public static async Task<OpenStaWslRuntimeSnapshot> CaptureAsync(OpenStaWslRuntimeProfile profile,
        CancellationToken cancellationToken = default)
    {
        ValidateProfile(profile);
        SafeToolPaths.CheckComponentsNoLinks(profile.RuntimeDirectory, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(profile.LockFilePath, directory: false);
        await using FileStream lockStream = new(profile.LockFilePath, FileMode.Open, FileAccess.Read,
            FileShare.Read, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (lockStream.Length is < 1 or > MaximumManifestBytes) throw new InvalidDataException("OpenSTA runtime lock exceeds its size limit.");
        byte[] bytes = new byte[(int)lockStream.Length];
        await lockStream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        if (lockStream.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(bytes), Convert.FromHexString(profile.LockFileSha256)))
            throw new InvalidDataException("STALE: OpenSTA runtime lock differs from its pinned SHA-256.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            root.GetProperty("schema").GetString() != "circuitweave.opensta-wsl-runtime-lock/v1" ||
            root.GetProperty("toolVersion").GetString() != profile.ExpectedVersion ||
            root.GetProperty("toolSha256").GetString() != ExpectedExecutableSha256 ||
            root.GetProperty("identitySha256").GetString() is not { } identity ||
            !identity.Equals(profile.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
            root.GetProperty("files").ValueKind != JsonValueKind.Array ||
            root.GetProperty("files").GetArrayLength() is < 1 or > MaximumFileCount)
            throw new InvalidDataException("OpenSTA runtime lock schema, version or inventory is invalid.");

        SortedDictionary<string, (long Length, string Sha256)> expected = new(StringComparer.Ordinal);
        StringBuilder canonical = new();
        foreach (JsonElement entry in root.GetProperty("files").EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relative = entry.GetProperty("path").GetString() ?? "";
            long length = entry.GetProperty("length").GetInt64();
            string sha = entry.GetProperty("sha256").GetString() ?? "";
            if (length < 1 || !Regex.IsMatch(relative, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z") ||
                relative.Split('/').Any(part => part is "." or "..") ||
                !Regex.IsMatch(sha, @"\A[0-9a-fA-F]{64}\z") || !expected.TryAdd(relative, (length, sha.ToUpperInvariant())))
                throw new InvalidDataException("Invalid OpenSTA runtime file inventory entry.");
            canonical.Append(relative).Append('\t').Append(length).Append('\t').Append(sha.ToUpperInvariant()).Append('\n');
        }
        string computed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString())));
        if (!computed.Equals(profile.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
            !expected.TryGetValue("usr/bin/sta", out (long Length, string Sha256) sta) || sta.Sha256 != ExpectedExecutableSha256 ||
            !expected.ContainsKey("usr/bin/prlimit") ||
            !expected.ContainsKey("usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2") ||
            !expected.ContainsKey("usr/lib/x86_64-linux-gnu/libc.so.6") ||
            !expected.ContainsKey("usr/share/tcltk/tcl8.6/init.tcl"))
            throw new InvalidDataException("OpenSTA runtime identity or required loader/Tcl files are incomplete.");

        long total = 0;
        foreach ((string relative, (long fileLength, string fileSha)) in expected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(profile.RuntimeDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != fileLength || stream.Length > MaximumFileBytes) throw new InvalidDataException("OpenSTA runtime file length differs from lock: " + relative);
            total = checked(total + fileLength);
            if (total > MaximumTotalBytes) throw new InvalidDataException("OpenSTA runtime exceeds its aggregate size limit.");
            byte[] digest = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(fileSha))) throw new InvalidDataException("STALE: OpenSTA runtime file differs from lock: " + relative);
        }
        foreach (string path in EnumerateRegularFiles(profile.RuntimeDirectory))
        {
            string relative = Path.GetRelativePath(profile.RuntimeDirectory, path).Replace(Path.DirectorySeparatorChar, '/');
            if (!expected.ContainsKey(relative)) throw new InvalidDataException("STALE: unpinned OpenSTA runtime file was added.");
        }
        return new(profile, expected, total);
    }

    public static void ValidateProfile(OpenStaWslRuntimeProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Distribution != "Ubuntu-24.04" || profile.ExpectedVersion != "3.1.0" ||
            !profile.LockFileSha256.Equals(ExpectedLockSha256, StringComparison.OrdinalIgnoreCase) ||
            !profile.IdentitySha256.Equals(ExpectedRuntimeIdentitySha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid pinned OpenSTA profile identity.");
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.LockFilePath);
    }

    private static IEnumerable<string> EnumerateRegularFiles(string root)
    {
        Stack<string> pending = new(); pending.Push(root);
        while (pending.Count > 0)
        {
            string directory = pending.Pop(); SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("OpenSTA runtime may not contain reparse points.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry); else yield return entry;
            }
        }
    }
}
