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

/// <summary>A bounded exact row from the pinned index, not verification evidence.</summary>
public sealed record VcdViewportRow(StudioSignalDescription Signal, VcdIndexedCarryIn CarryIn,
    VcdRangePage Page);

/// <summary>All rows use the same inclusive raw-tick window and one validated pinned index.</summary>
public sealed record VcdViewportSnapshot(Guid IndexId, ulong Start, ulong End,
    IReadOnlyList<VcdViewportRow> Rows);

/// <summary>Read-only index summary bound to explicitly captured VCD bytes.</summary>
public static class PinnedVcdSummary
{
    /// <summary>Capture explicitly selected bytes without authenticating their origin.</summary>
    public static async Task<PinnedVcdIndex> CaptureSelectedAsync(string path, CancellationToken token = default)
    {
        string digest = await HashCurrentAsync(path, token);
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
    /// <summary>
    /// Read the last actual event at or before an exact tick for one named signal.
    /// Full-byte hash checks surround the bounded read, even for null/unknown.
    /// No simulation run or evidence status is established.
    /// </summary>
    public static async Task<VcdIndexedCarryIn> ReadCursorAsync(PinnedVcdIndex pinned,
        string exactSignalId, ulong tick, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        if (string.IsNullOrWhiteSpace(exactSignalId) || tick > pinned.Index.LastTimestamp)
            throw new InvalidDataException("An exact signal and in-range cursor tick are required.");
        token.ThrowIfCancellationRequested();
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token).ConfigureAwait(false);
        StudioLoadResult<VcdIndexedCarryIn> observed = await new VcdIndexedReader()
            .ReadAtOrBeforeAsync(pinned.Index, exactSignalId, tick, token).ConfigureAwait(false);
        if (observed.Value is null)
            throw new InvalidDataException(observed.Error ?? "Cannot inspect VCD cursor.");
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token).ConfigureAwait(false);
        return observed.Value;
    }

    /// <summary>
    /// Exact observed neighbor query; a complete null means confirmed boundary,
    /// an incomplete null means the 32 MiB scan was insufficient. A full-file
    /// SHA check surrounds the read; neither answer is verification evidence.
    /// </summary>
    public static async Task<VcdIndexedAdjacent> ReadAdjacentAsync(PinnedVcdIndex pinned,
        string exactSignalId, ulong tick, bool forward, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        if (string.IsNullOrWhiteSpace(exactSignalId) || tick > pinned.Index.LastTimestamp)
            throw new InvalidDataException("An exact signal and in-range edge tick are required.");
        token.ThrowIfCancellationRequested();
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token).ConfigureAwait(false);
        StudioLoadResult<VcdIndexedAdjacent> candidate = await new VcdIndexedReader()
            .ReadAdjacentAsync(pinned.Index, exactSignalId, tick, forward, token)
            .ConfigureAwait(false);
        if (candidate.Value is null)
            throw new InvalidDataException(candidate.Error ?? "Cannot inspect indexed VCD neighbor.");
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token).ConfigureAwait(false);
        return candidate.Value;
    }

    /// <summary>
    /// Atomically acquire 1-16 exact rows for one shared viewport, with known/unknown
    /// predecessor semantics. Two worker reads at most; a single full SHA before
    /// and after the batch, never one full hash for each row or in UI Render.
    /// Partial pages remain partial (NextCursor non-null).
    /// </summary>
    public static async Task<VcdViewportSnapshot> ReadViewportAsync(
        PinnedVcdIndex pinned, IReadOnlyList<string> signalIds, ulong start, ulong end,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        ArgumentNullException.ThrowIfNull(signalIds);
        if (signalIds.Count is < 1 or > 16 ||
            signalIds.Any(string.IsNullOrWhiteSpace) ||
            signalIds.Distinct(StringComparer.Ordinal).Count() != signalIds.Count ||
            start > end || end > pinned.Index.LastTimestamp)
            throw new InvalidDataException("Invalid bounded VCD viewport, range or exact signal identities.");
        StudioSignalDescription[] signals = new StudioSignalDescription[signalIds.Count];
        for (int i = 0; i < signals.Length; i++)
        {
            if (!pinned.Index.Catalog.Signals.Any(s =>
                string.Equals(s.HierarchicalName, signalIds[i], StringComparison.Ordinal)))
                throw new InvalidDataException("An exact signal does not occur in the captured VCD catalog.");
            signals[i] = pinned.Index.Catalog.Signals.First(s =>
                string.Equals(s.HierarchicalName, signalIds[i], StringComparison.Ordinal));
        }

        token.ThrowIfCancellationRequested();
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token).ConfigureAwait(false);
        using SemaphoreSlim gate = new(2);
        Task<VcdViewportRow>[] jobs = signals.Select(async signal =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                VcdIndexedReader reader = new();
                StudioLoadResult<VcdIndexedCarryIn> carry = await reader.ReadCarryInAsync(
                    pinned.Index, signal.HierarchicalName, start, token).ConfigureAwait(false);
                if (carry.Value is null)
                    throw new InvalidDataException(carry.Error ?? "Cannot establish indexed carry-in.");
                StudioLoadResult<VcdRangePage> page = await reader.ReadRangeAsync(pinned.Index, start, end,
                    signal.HierarchicalName, 100, null, token).ConfigureAwait(false);
                if (page.Value is null)
                    throw new InvalidDataException(page.Error ?? "Cannot read indexed VCD window.");
                return new VcdViewportRow(signal, carry.Value, page.Value);
            }
            finally { gate.Release(); }
        }).ToArray();
        VcdViewportRow[] rows = await Task.WhenAll(jobs).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        await RequireCurrentAsync(pinned.Path, pinned.Sha256, token).ConfigureAwait(false);
        return new VcdViewportSnapshot(pinned.Index.IndexId, start, end, rows);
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
        string actual = await HashCurrentAsync(path, token);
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
        string root = Path.GetPathRoot(path)!;
        if (OperatingSystem.IsWindows() && path.AsSpan(root.Length).Contains(':'))
            throw new ArgumentException("Alternate data streams are not supported.");
        if (OperatingSystem.IsWindows() && new DriveInfo(root).DriveType == DriveType.Network)
            throw new InvalidDataException("Network VCD paths are not supported.");
        token.ThrowIfCancellationRequested();
        string current = root;
        if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("VCD path contains a reparse point.");
        foreach (string component in path[root.Length..].Split(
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
        long length = stream.Length;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        long remaining = length;
        while (remaining > 0)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), token);
            if (count == 0) throw new InvalidDataException("VCD shrank while hashing.");
            hash.AppendData(buffer, 0, count); remaining -= count;
        }
        if (stream.ReadByte() != -1 || stream.Length != length)
            throw new InvalidDataException("VCD changed length while hashing.");
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
