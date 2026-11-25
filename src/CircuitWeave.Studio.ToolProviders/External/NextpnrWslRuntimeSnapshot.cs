// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Verified regular-file closure for a sample-local Linux nextpnr runtime.</summary>
public sealed class NextpnrWslRuntimeSnapshot
{
    public const int MaximumManifestBytes = 1024 * 1024;
    public const int MaximumFileCount = 2048;
    public const long MaximumFileBytes = 128L * 1024 * 1024;
    public const long MaximumTotalBytes = 320L * 1024 * 1024;

    public string RuntimeDirectory { get; }
    public string LockFilePath { get; }
    public string IdentitySha256 { get; }
    public string ExpectedVersion { get; }
    public IReadOnlyDictionary<string, string> FileSha256 { get; }
    public long TotalBytes { get; }

    private NextpnrWslRuntimeSnapshot(NextpnrWslRuntimeProfile profile,
        SortedDictionary<string, string> files, long totalBytes)
    {
        RuntimeDirectory = profile.RuntimeDirectory;
        LockFilePath = profile.LockFilePath;
        IdentitySha256 = profile.IdentitySha256;
        ExpectedVersion = profile.ExpectedVersion;
        FileSha256 = new ReadOnlyDictionary<string, string>(files);
        TotalBytes = totalBytes;
    }

    public static string ComputeIdentity(IReadOnlyDictionary<string, string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        string canonical = string.Join('\n', files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ":" + x.Value.ToUpperInvariant())) + "\n";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static async Task<NextpnrWslRuntimeSnapshot> CaptureAsync(NextpnrWslRuntimeProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ValidateProfile(profile);
        SafeToolPaths.CheckComponentsNoLinks(profile.RuntimeDirectory, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(profile.LockFilePath, directory: false);
        await using FileStream lockStream = new(profile.LockFilePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (lockStream.Length is < 1 or > MaximumManifestBytes)
            throw new InvalidDataException("nextpnr runtime manifest exceeds its size limit.");
        byte[] lockBytes = new byte[(int)lockStream.Length];
        await lockStream.ReadExactlyAsync(lockBytes, cancellationToken).ConfigureAwait(false);
        if (lockStream.ReadByte() != -1 || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(lockBytes), Convert.FromHexString(profile.LockFileSha256)))
            throw new InvalidDataException("STALE: nextpnr runtime manifest differs from its pinned SHA-256.");

        using JsonDocument document = JsonDocument.Parse(lockBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schema", out JsonElement schema) || schema.GetString() != "circuitweave.hybridcpu.nextpnr-wsl-experiment-lock/v1" ||
            !root.TryGetProperty("toolchain", out JsonElement toolchain) ||
            !toolchain.TryGetProperty("runtime", out JsonElement runtime) ||
            !runtime.TryGetProperty("identitySha256", out JsonElement identityElement) ||
            identityElement.GetString() is not { } identity ||
            !string.Equals(identity, profile.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
            !root.TryGetProperty("runtimeFiles", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array ||
            entries.GetArrayLength() is < 1 or > MaximumFileCount)
            throw new InvalidDataException("Invalid nextpnr runtime lock manifest.");

        SortedDictionary<string, string> expected = new(StringComparer.Ordinal);
        foreach (JsonElement entry in entries.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ValueKind != JsonValueKind.Object ||
                !entry.TryGetProperty("path", out JsonElement pathElement) || pathElement.GetString() is not { } relative ||
                !entry.TryGetProperty("type", out JsonElement typeElement) || typeElement.GetString() != "file" ||
                !entry.TryGetProperty("sha256", out JsonElement shaElement) || shaElement.GetString() is not { } sha ||
                !Regex.IsMatch(sha, @"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(relative, @"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\z", RegexOptions.CultureInvariant) ||
                relative.Split('/').Any(x => x is "." or "..") || !expected.TryAdd(relative, sha.ToUpperInvariant()))
                throw new InvalidDataException("Invalid nextpnr runtime file entry.");
        }
        if (!expected.ContainsKey("usr/bin/nextpnr-ice40") ||
            !expected.ContainsKey("usr/share/nextpnr/ice40/chipdb-8k.bin") ||
            !expected.ContainsKey("usr/lib/python3.14/encodings/__init__.py") ||
            !expected.ContainsKey("usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"))
            throw new InvalidDataException("nextpnr runtime lock omits a required executable, target database, Python, or loader file.");
        if (!string.Equals(ComputeIdentity(expected), profile.IdentitySha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("nextpnr runtime aggregate identity does not match its file pins.");

        SortedDictionary<string, string> actual = new(StringComparer.Ordinal);
        long total = 0;
        foreach ((string relative, string expectedSha) in expected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string full = Path.Combine(profile.RuntimeDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            SafeToolPaths.CheckComponentsNoLinks(full, directory: false);
            await using FileStream stream = new(full, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = stream.Length;
            if (length > MaximumFileBytes)
                throw new InvalidDataException("nextpnr runtime file is outside its per-file size limit: " + relative + " (" + length + " bytes).");
            total = checked(total + length);
            if (total > MaximumTotalBytes)
                throw new InvalidDataException("nextpnr runtime exceeds its aggregate size limit.");
            byte[] digest = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            if (stream.Length != length || !CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expectedSha)))
                throw new InvalidDataException("STALE: nextpnr runtime file changed: " + relative);
            actual.Add(relative, expectedSha);
        }
        foreach (string path in EnumerateRegularFiles(profile.RuntimeDirectory))
        {
            string relative = Path.GetRelativePath(profile.RuntimeDirectory, path).Replace(Path.DirectorySeparatorChar, '/');
            if (!expected.ContainsKey(relative))
                throw new InvalidDataException("STALE: unpinned nextpnr runtime file was added.");
        }
        return new NextpnrWslRuntimeSnapshot(profile, actual, total);
    }

    public static void ValidateProfile(NextpnrWslRuntimeProfile profile)
    {
        if (profile.ExpectedVersion != "nextpnr-ice40 0.9-3" ||
            !Regex.IsMatch(profile.LockFileSha256 ?? "", @"\A[0-9a-fA-F]{64}\z") ||
            !Regex.IsMatch(profile.IdentitySha256 ?? "", @"\A[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("Invalid nextpnr WSL profile identity or version.");
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.RuntimeDirectory);
        _ = SafeToolPaths.RequireCanonicalAbsolute(profile.LockFilePath);
    }

    private static IEnumerable<string> EnumerateRegularFiles(string root)
    {
        Stack<string> pending = new();
        pending.Push(root);
        while (pending.Count > 0)
        {
            string directory = pending.Pop();
            SafeToolPaths.CheckComponentsNoLinks(directory, directory: true);
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("nextpnr runtime may not contain reparse points.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
                else yield return entry;
            }
        }
    }
}
