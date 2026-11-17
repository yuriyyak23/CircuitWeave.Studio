using CircuitWeave.Studio.Contracts;
using System.Security.Cryptography;

namespace CircuitWeave.Studio.Traces.VcdIndex;

/// <summary>A VCD index bound to the path and digest used when it was built.</summary>
public sealed class PinnedVcdIndex
{
    internal PinnedVcdIndex(string path, string sha256, VcdTimelineIndex index)
    { Path = path; Sha256 = sha256; Index = index; }
    internal string Path { get; }
    internal string Sha256 { get; }
    public VcdTimelineIndex Index { get; }
    public string ObservedSha256 => Sha256;
}

/// <summary>Read-only index summary bound to explicitly captured VCD bytes.</summary>
public static class PinnedVcdSummary
{
    /// <summary>Capture explicitly selected bytes without authenticating their origin.</summary>
    public static async Task<PinnedVcdIndex> CaptureSelectedAsync(string path, CancellationToken token = default)
    {
        var digest = await HashCurrentAsync(path, token);
        return await CaptureAsync(path, digest, token);
    }
    public static Task RequireCurrentAsync(PinnedVcdIndex pinned, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        return RequireCurrentAsync(pinned.Path, pinned.Sha256, token);
    }
    /// <summary>Bounded first page for an exact signal, with full-byte revalidation around the query.</summary>
    public static async Task<VcdRangePage> ReadSignalAsync(string path, string sha256, string signalId,
        ulong start, ulong end, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(signalId)) throw new ArgumentException("An exact signal name is required.");
        PinnedVcdIndex pinned = await CaptureAsync(path, sha256, token);
        return await ReadSignalAsync(pinned, signalId, start, end, token);
    }

    public static async Task<VcdRangePage> ReadSignalAsync(PinnedVcdIndex pinned, string signalId,
        ulong start, ulong end, CancellationToken token = default)
        => await ReadSignalPageAsync(pinned, signalId, start, end, null, token);

    /// <summary>Each continuation is bound to the index, signal and interval by the VCD reader.</summary>
    public static async Task<VcdRangePage> ReadSignalPageAsync(PinnedVcdIndex pinned, string signalId,
        ulong start, ulong end, VcdRangeCursor? cursor, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        if (string.IsNullOrWhiteSpace(signalId)) throw new ArgumentException("An exact signal name is required.");
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token);
        StudioLoadResult<VcdRangePage> page = await new VcdIndexedReader().ReadRangeAsync(pinned.Index, start, end, signalId, 100, cursor, token);
        if (page.Value is null) throw new InvalidDataException(page.Error ?? "VCD query failed.");
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token);
        return page.Value;
    }
    public static async Task<PinnedVcdIndex> CaptureAsync(string path, string sha256, CancellationToken token = default)
        => new(path, sha256, await BuildAsync(path, sha256, token));
    public static async Task<VcdTimelineIndex> BuildAsync(string path, string sha256, CancellationToken token = default)
    {
        await RequireCurrentAsync(path, sha256, token);
        StudioLoadResult<VcdTimelineIndex> result = await new VcdIndexedReader().BuildIndexAsync(path, token);
        if (result.Value is null) throw new InvalidDataException(result.Error ?? "VCD indexing failed.");
        await RequireCurrentAsync(path, sha256, token);
        return result.Value;
    }

    internal static async Task RequireCurrentAsync(string path, string sha256, CancellationToken token)
    {
        if (sha256 is not { Length: 64 } || !sha256.All(Uri.IsHexDigit))
            throw new ArgumentException("A SHA-256 digest is required.");
        var actual = await HashCurrentAsync(path, token);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(sha256)))
            throw new InvalidDataException("STALE: VCD bytes differ from the selected candidate.");
    }
    private static async Task<string> HashCurrentAsync(string path, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || path.Any(char.IsControl) ||
            !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.StartsWith("//", StringComparison.Ordinal) ||
            !string.Equals(path, Path.GetFullPath(path), StringComparison.Ordinal))
            throw new ArgumentException("A canonical local absolute VCD path is required.");
        var root = Path.GetPathRoot(path)!;
        if (OperatingSystem.IsWindows() && path.AsSpan(root.Length).Contains(':'))
            throw new ArgumentException("Alternate data streams are not supported.");
        if (OperatingSystem.IsWindows() && new DriveInfo(root).DriveType == DriveType.Network)
            throw new InvalidDataException("Network VCD paths are not supported.");
        token.ThrowIfCancellationRequested();
        var current = root;
        if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("VCD path contains a reparse point.");
        foreach (var component in path[root.Length..].Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.None))
        {
            if (component.Length == 0 || component is "." or "..")
                throw new InvalidDataException("VCD path is not canonical.");
            current = Path.Combine(current, component);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("VCD path contains a reparse point.");
        }
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length >= VcdIndexedReader.MaxFileBytes) throw new InvalidDataException("VCD exceeds index limit.");
        var length = stream.Length;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        var remaining = length;
        while (remaining > 0)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), token);
            if (count == 0) throw new InvalidDataException("VCD shrank while hashing.");
            hash.AppendData(buffer, 0, count); remaining -= count;
        }
        if (stream.ReadByte() != -1 || stream.Length != length)
            throw new InvalidDataException("VCD changed length while hashing.");
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
