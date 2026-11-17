// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.WaveformViewers.External;

/// <summary>One flat file listed by a local P00 artifact-pack checksum manifest.</summary>
public sealed record P00ArtifactPackFile(string Name, string Sha256, long Bytes);

/// <summary>
/// Byte-consistency result for an explicitly selected P00 SHA256SUMS.txt.
/// This is not an authenticated producer receipt or verification result.
/// </summary>
public sealed record P00ArtifactPackVerification(string RootDirectory, string ManifestSha256,
    IReadOnlyList<P00ArtifactPackFile> Files, string? SelectedWaveformSha256, bool SelectedWaveformMatched);

/// <summary>Strict, bounded verifier for a local flat P00 artifact pack. Never executes pack contents.</summary>
public static class P00ArtifactPackVerifier
{
    public const int MaximumManifestBytes = 64 * 1024;
    public const int MaximumFiles = 64;
    public const long MaximumFileBytes = 16 * 1024 * 1024;
    public const long MaximumTotalBytes = 32 * 1024 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static async Task<P00ArtifactPackVerification> VerifyAsync(string manifestPath,
        string? selectedWaveformPath = null, CancellationToken cancellationToken = default)
    {
        string manifest = NormalizeLocalPath(manifestPath);
        if (!string.Equals(Path.GetFileName(manifest), "SHA256SUMS.txt", StringComparison.Ordinal))
            throw new InvalidDataException("Select the exact SHA256SUMS.txt file from the P00 pack.");
        string root = Path.GetDirectoryName(manifest) ?? throw new InvalidDataException("Manifest has no parent directory.");
        CheckNoReparseComponents(root, directory: true);
        CheckNoReparseComponents(manifest, directory: false);

        FileInfo manifestInfo = new FileInfo(manifest);
        if (!manifestInfo.Exists || manifestInfo.Length <= 0 || manifestInfo.Length > MaximumManifestBytes)
            throw new InvalidDataException("Checksum manifest is missing, empty, or exceeds 64 KiB.");
        long manifestLength = manifestInfo.Length;
        DateTime manifestWriteUtc = manifestInfo.LastWriteTimeUtc;
        byte[] manifestBytes;
        await using (FileStream stream = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.Read,
            4096, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            if (stream.Length != manifestLength || stream.Length > MaximumManifestBytes)
                throw new InvalidDataException("Checksum manifest changed before it was read.");
            manifestBytes = new byte[checked((int)stream.Length)];
            await stream.ReadExactlyAsync(manifestBytes, cancellationToken).ConfigureAwait(false);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Checksum manifest exceeds its byte limit.");
        }
        CheckNoReparseComponents(manifest, directory: false);
        manifestInfo.Refresh();
        if (!manifestInfo.Exists || manifestInfo.Length != manifestLength || manifestInfo.LastWriteTimeUtc != manifestWriteUtc)
            throw new InvalidDataException("Checksum manifest changed while it was read.");

        string text;
        try { text = StrictUtf8.GetString(manifestBytes); }
        catch (DecoderFallbackException ex) { throw new InvalidDataException("Checksum manifest is not strict UTF-8.", ex); }
        if (text.Length == 0 || text[0] == '\uFEFF' || !text.EndsWith('\n'))
            throw new InvalidDataException("Checksum manifest must be UTF-8 without BOM and end with LF.");

        string[] lines = text.Split('\n');
        if (lines.Length < 2 || lines.Length - 1 > MaximumFiles)
            throw new InvalidDataException("Checksum manifest must contain 1 to 64 file entries.");
        List<(string Name, string Hash)> expected = new(lines.Length - 1);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Length - 1; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string line = lines[i];
            if (line.EndsWith('\r')) line = line[..^1];
            if (line.Length < 67 || line[64] != ' ' || line[65] != ' ')
                throw new InvalidDataException($"Malformed checksum entry on line {i + 1}.");
            string hash = line[..64];
            if (!hash.All(Uri.IsHexDigit)) throw new InvalidDataException($"Invalid SHA-256 on line {i + 1}.");
            string name = line[66..];
            ValidateBasename(name);
            if (!names.Add(name)) throw new InvalidDataException("Duplicate or case-aliased checksum filename.");
            expected.Add((name, hash.ToUpperInvariant()));
        }

        // This format describes an entire single-directory package. Refuse unlisted files,
        // subdirectories and reparse entries so an operator sees the exact inspected set.
        List<string> children = new(expected.Count + 1);
        foreach (string child in Directory.EnumerateFileSystemEntries(root))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (children.Count >= MaximumFiles + 1)
                throw new InvalidDataException("P00 pack has too many filesystem entries.");
            children.Add(child);
        }
        if (children.Count != expected.Count + 1)
            throw new InvalidDataException("P00 pack contains missing or unlisted filesystem entries.");
        HashSet<string> expectedNames = new(names, StringComparer.OrdinalIgnoreCase) { "SHA256SUMS.txt" };
        foreach (string child in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CheckNoReparseComponents(child, directory: false);
            string childName = Path.GetFileName(child);
            if (!expectedNames.Remove(childName))
                throw new InvalidDataException("P00 pack contains an unlisted, duplicate, or directory entry.");
            if ((File.GetAttributes(child) & FileAttributes.Directory) != 0)
                throw new InvalidDataException("P00 checksum packs must be flat directories of regular files.");
        }
        if (expectedNames.Count != 0) throw new InvalidDataException("P00 pack is missing a listed file.");

        long totalBytes = 0;
        List<P00ArtifactPackFile> verified = new(expected.Count);
        foreach ((string name, string expectedHash) in expected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(root, name);
            CheckNoReparseComponents(path, directory: false);
            FileInfo before = new FileInfo(path);
            if (!before.Exists || before.Length <= 0 || before.Length > MaximumFileBytes)
                throw new InvalidDataException($"P00 pack file is missing, empty, or oversized: {name}");
            long length = before.Length;
            DateTime writeUtc = before.LastWriteTimeUtc;
            totalBytes = checked(totalBytes + length);
            if (totalBytes > MaximumTotalBytes) throw new InvalidDataException("P00 pack exceeds the 32 MiB total limit.");
            byte[] digest;
            await using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                if (stream.Length != length) throw new InvalidDataException($"P00 pack file changed before hashing: {name}");
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] buffer = new byte[64 * 1024];
                long hashed = 0;
                while (true)
                {
                    int read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                    if (read == 0) break;
                    hashed = checked(hashed + read);
                    if (hashed > MaximumFileBytes) throw new InvalidDataException($"P00 pack file grew beyond its limit: {name}");
                    hash.AppendData(buffer, 0, read);
                }
                if (hashed != length) throw new InvalidDataException($"P00 pack file changed while hashing: {name}");
                digest = hash.GetHashAndReset();
            }
            CheckNoReparseComponents(path, directory: false);
            before.Refresh();
            if (!before.Exists || before.Length != length || before.LastWriteTimeUtc != writeUtc)
                throw new InvalidDataException($"P00 pack file changed while hashing: {name}");
            string actualHash = Convert.ToHexString(digest);
            if (!string.Equals(actualHash, expectedHash, StringComparison.Ordinal))
                throw new InvalidDataException($"P00 pack checksum mismatch: {name}");
            verified.Add(new(name, actualHash, length));
        }

        string? selectedHash = null;
        bool selectedMatched = false;
        if (!string.IsNullOrWhiteSpace(selectedWaveformPath))
        {
            string selected = NormalizeLocalPath(selectedWaveformPath);
            if (PathEquals(Path.GetDirectoryName(selected) ?? "", root))
            {
                P00ArtifactPackFile? match = verified.SingleOrDefault(file =>
                    string.Equals(file.Name, Path.GetFileName(selected), StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    selectedHash = match.Sha256;
                    selectedMatched = true;
                }
            }
        }

        return new(Path.GetFullPath(root), Convert.ToHexString(SHA256.HashData(manifestBytes)),
            Array.AsReadOnly(verified.ToArray()), selectedHash, selectedMatched);
    }

    private static string NormalizeLocalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || !Path.IsPathFullyQualified(path))
            throw new InvalidDataException("P00 paths must be absolute and at most 4096 characters.");
        if (OperatingSystem.IsWindows())
        {
            if (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("\\?\\", StringComparison.Ordinal) ||
                path.StartsWith("\\.\\", StringComparison.Ordinal))
                throw new InvalidDataException("Network and device paths are not supported for P00 packs.");
            string root = Path.GetPathRoot(path) ?? "";
            if (path[root.Length..].Contains(':')) throw new InvalidDataException("Alternate data streams are not supported.");
            DriveInfo? drive = DriveInfo.GetDrives().FirstOrDefault(d =>
                string.Equals(d.Name, root, StringComparison.OrdinalIgnoreCase));
            if (drive?.DriveType == DriveType.Network) throw new InvalidDataException("Network drives are not supported for P00 packs.");
        }
        return Path.GetFullPath(path);
    }

    private static void ValidateBasename(string name)
    {
        if (name.Length is < 1 or > 128 || name is "." or ".." || name.EndsWith('.') || name.EndsWith(' ') ||
            name.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')))
            throw new InvalidDataException("Checksum names must be safe ASCII flat filenames.");
        string device = name.Split('.')[0];
        if (device.Equals("CON", StringComparison.OrdinalIgnoreCase) || device.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            device.Equals("AUX", StringComparison.OrdinalIgnoreCase) || device.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
            (device.Length == 4 && (device.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                                    device.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && device[3] is >= '1' and <= '9'))
            throw new InvalidDataException("Checksum names cannot use reserved device filenames.");
    }

    private static void CheckNoReparseComponents(string path, bool directory)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full) ?? throw new InvalidDataException("Invalid P00 path root.");
        string current = root;
        string remainder = full[root.Length..];
        string[] components = remainder.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < components.Length; i++)
        {
            current = Path.Combine(current, components[i]);
            if (!File.Exists(current) && !Directory.Exists(current))
            {
                if (i == components.Length - 1) throw new FileNotFoundException("P00 path component is missing.", current);
                continue;
            }
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse points are not supported in P00 pack paths.");
            if (i < components.Length - 1 && (attributes & FileAttributes.Directory) == 0)
                throw new InvalidDataException("P00 path contains a non-directory ancestor.");
            if (i == components.Length - 1 && directory && (attributes & FileAttributes.Directory) == 0)
                throw new InvalidDataException("P00 pack root is not a directory.");
            if (i == components.Length - 1 && !directory && (attributes & FileAttributes.Directory) != 0)
                throw new InvalidDataException("P00 file path points to a directory.");
        }
        if (components.Length == 0 && !directory)
            throw new InvalidDataException("P00 path must name a file.");
    }

    private static bool PathEquals(string left, string right) => string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
