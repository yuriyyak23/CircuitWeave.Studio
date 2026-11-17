using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Traces.VcdIndex;

/// <summary>VCD time is an integer tick; conversion to physical time is explicit and may overflow.</summary>
public sealed record VcdTimescale(int Magnitude, string Unit, ulong FemtosecondsPerTick);

/// <summary>
/// An index-scoped continuation. The internal MAC binds every field to the source
/// index; copying or modifying the public record fields invalidates the cursor.
/// </summary>
public sealed record VcdRangeCursor(
    Guid IndexId, long ByteOffset, ulong Timestamp, bool InDumpvars,
    ulong Start, ulong End, string? SignalId)
{
    internal byte[]? Authenticator { get; init; }
}

public sealed record VcdRangePage(
    IReadOnlyList<StudioVcdTransition> Transitions, VcdRangeCursor? NextCursor);

/// <summary>Observed last transition strictly before the requested window; null means Unknown.
/// Complete=false means the bounded checkpoint scan cannot establish a carry-in.</summary>
public sealed record VcdIndexedCarryIn(StudioVcdTransition? Transition, bool Complete);

/// <summary>
/// First strictly later (or last strictly earlier) observed VCD timestamp.
/// Complete=false means a bounded scan cannot establish a neighbor; null
/// with Complete=true means no such observed event exists in this file.
/// </summary>
public sealed record VcdIndexedAdjacent(StudioVcdTransition? Transition, bool Complete);


internal readonly record struct VcdCheckpoint(ulong Time, long Offset, bool InDumpvars);
internal sealed class VcdCodeMarkers
{
    internal long Count;
    internal readonly List<VcdCheckpoint> Markers = [];
}

/// <summary>
/// Validated file metadata and bounded sparse checkpoints, not an in-memory event collection.
/// The catalog's first declaration is the primary name for legacy unfiltered previews.
/// </summary>
public sealed class VcdTimelineIndex
{
    internal VcdTimelineIndex(
        string path, long bytes, DateTime writeTimeUtc, long bodyOffset,
        StudioSignalCatalog catalog, VcdTimescale? timescale,
        ulong lastTimestamp, long eventCount, Dictionary<string, StudioSignalDescription> byName,
        Dictionary<string, StudioSignalDescription> byCode,
        List<VcdCheckpoint> global, Dictionary<string, VcdCodeMarkers> perCode)
    {
        Path = path;
        ByteLength = bytes;
        WriteTimeUtc = writeTimeUtc;
        BodyOffset = bodyOffset;
        Catalog = catalog;
        Timescale = timescale;
        LastTimestamp = lastTimestamp;
        EventCount = eventCount;
        ByName = byName;
        ByCode = byCode;
        Global = global;
        PerCode = perCode;
        CheckpointCount = global.Count + perCode.Values.Sum(v => v.Markers.Count);
    }

    public Guid IndexId { get; } = Guid.NewGuid();
    public string Path { get; }
    public long ByteLength { get; }
    public DateTime WriteTimeUtc { get; }
    public StudioSignalCatalog Catalog { get; }
    public VcdTimescale? Timescale { get; }
    public ulong LastTimestamp { get; }
    public long EventCount { get; }
    public int CheckpointCount { get; }

    // Not a hardware trust signature: this random key prevents callers from
    // forging resume state (offset/time) within a previously validated index.
    internal byte[] CursorKey { get; } = RandomNumberGenerator.GetBytes(32);

    internal long BodyOffset { get; }
    internal Dictionary<string, StudioSignalDescription> ByName { get; }
    internal Dictionary<string, StudioSignalDescription> ByCode { get; }
    internal List<VcdCheckpoint> Global { get; }
    internal Dictionary<string, VcdCodeMarkers> PerCode { get; }
}

/// <summary>
/// Single-pass, fail-closed ASCII VCD subset indexer. Bounded by file/header/line/signal/
/// checkpoint limits. No VCD-provided executables, plugins, paths or commands are invoked.
/// </summary>
public sealed class VcdIndexedReader
{
    public const long MaxFileBytes = 1024L * 1024 * 1024; // files >= 1 GiB are refused
    public const int MaxPageSize = 4096;
    public const int MaxPageValueChars = 4 * 1024 * 1024;
    public const int MaxCheckpoints = 262144;
    public const long MaxCatalogNameChars = 8_000_000;
    private const int MaxHeaderBytes = 2 * 1024 * 1024;
    private const int MaxSignals = 100_000;
    private const long MaxEvents = 20_000_000;
    private const int GlobalStride = 4096;
    private const int CodeStride = 512;

    public async Task<StudioLoadResult<VcdTimelineIndex>> BuildIndexAsync(
        string path, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string fullPath = System.IO.Path.GetFullPath(path);
            FileInfo info = new FileInfo(fullPath);
            if (!info.Exists || info.Length >= MaxFileBytes)
                return new(null, "VCD absent or at least 1 GiB; indexing refused.");
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                return new(null, "VCD symbolic link or reparse point refused.");
            await using FileStream file = new FileStream(fullPath, FileMode.Open, FileAccess.Read,
                FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length >= MaxFileBytes)
                return new(null, "VCD exceeds bounded file limit.");
            using AsciiVcdLines lines = new AsciiVcdLines(file);
            List<string> scopes = new List<string>();
            List<StudioSignalDescription> signals = new List<StudioSignalDescription>();
            Dictionary<string, StudioSignalDescription> byName = new Dictionary<string, StudioSignalDescription>(StringComparer.Ordinal);
            Dictionary<string, StudioSignalDescription> byCode = new Dictionary<string, StudioSignalDescription>(StringComparer.Ordinal);
            VcdTimescale? timescale = (VcdTimescale?)null;
            long headerSize = 0L;
            long catalogNameChars = 0;
            StringBuilder directive = new StringBuilder();
            bool inHeaderDirective = false;
            bool ended = false;
            string? line;
            while ((line = await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false)) is not null)
            {
                headerSize = lines.Offset;
                if (headerSize > MaxHeaderBytes)
                    throw new InvalidDataException("VCD header exceeds 2 MiB.");
                string trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                if (!inHeaderDirective && !trimmed.StartsWith('$'))
                    throw new InvalidDataException("VCD header requires a directive.");
                if (directive.Length + trimmed.Length > MaxHeaderBytes)
                    throw new InvalidDataException("Oversized VCD header directive.");
                if (inHeaderDirective) directive.Append(' ');
                directive.Append(trimmed);
                string[] words = Words(directive.ToString());
                if (words.Length == 0 || words[^1] != "$end")
                {
                    if (Array.IndexOf(words, "$end") >= 0)
                        throw new InvalidDataException("Unexpected tokens after VCD $end.");
                    inHeaderDirective = true;
                    continue;
                }
                inHeaderDirective = false;
                directive.Clear();
                switch (words[0])
                {
                    case "$date":
                    case "$version":
                    case "$comment":
                        break; // informational, never evaluated
                    case "$timescale":
                        if (timescale is not null)
                            throw new InvalidDataException("Duplicate VCD timescale.");
                        timescale = ReadTimescale(words);
                        break;
                    case "$scope":
                        if (words.Length != 4 || words[1] != "module" || words[2].Length > 256)
                            throw new InvalidDataException("Unsupported VCD scope declaration.");
                        scopes.Add(words[2]);
                        if (scopes.Count > 64)
                            throw new InvalidDataException("VCD scope depth exceeded.");
                        break;
                    case "$upscope":
                        if (words.Length != 2 || scopes.Count == 0)
                            throw new InvalidDataException("Unbalanced VCD upscope.");
                        scopes.RemoveAt(scopes.Count - 1);
                        break;
                    case "$var":
                        if (words.Length is not (6 or 7) || words[3].Length is < 1 or > 64 ||
                            !int.TryParse(words[2], NumberStyles.None,
                                CultureInfo.InvariantCulture, out int width) ||
                            width is < 1 or > 65536 ||
                            !SupportedKind(words[1]) || words[4].Length is < 1 or > 256 ||
                            (words.Length == 7 && !IsValidVarRange(words[5], width)))
                            throw new InvalidDataException("Unsupported VCD variable kind, width or identifier.");
                        string name = string.Join('.', scopes.Append(words[4]));
                        catalogNameChars += name.Length;
                        if (catalogNameChars > MaxCatalogNameChars)
                            throw new InvalidDataException("VCD expanded signal names exceed memory budget.");
                        if (byName.ContainsKey(name) || signals.Count >= MaxSignals)
                            throw new InvalidDataException("Duplicate signal ID or signal count exceeded.");
                        StudioSignalDescription signal = new StudioSignalDescription(name, words[3], width, words[1]);
                        // All admitted kinds are digital values. Icarus commonly
                        // aliases a testbench reg to a child wire with the same
                        // identifier code; their declaration kinds need not match.
                        if (byCode.TryGetValue(signal.VcdCode, out StudioSignalDescription? existing) && existing.Width != width)
                            throw new InvalidDataException("VCD alias conflict (width).");
                        byCode.TryAdd(signal.VcdCode, signal);
                        byName.Add(name, signal);
                        signals.Add(signal);
                        break;
                    case "$enddefinitions":
                        if (words.Length != 2 || scopes.Count != 0)
                            throw new InvalidDataException("Incomplete VCD enddefinitions/scope.");
                        ended = true;
                        break;
                    default:
                        throw new InvalidDataException("Unsupported VCD header directive: " + words[0]);
                }
                if (ended) break;
            }
            if (!ended || inHeaderDirective)
                throw new InvalidDataException("Missing or incomplete VCD header/enddefinitions.");
            long bodyOffset = lines.Offset;
            VcdEventScanner scanner = new VcdEventScanner(byCode);
            List<VcdCheckpoint> global = new List<VcdCheckpoint>();
            Dictionary<string, VcdCodeMarkers> perCode = new Dictionary<string, VcdCodeMarkers>(StringComparer.Ordinal);
            long eventCount = 0;
            int checkpoints = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                long offset = lines.Offset;
                if (offset >= MaxFileBytes)
                    throw new InvalidDataException("VCD grew beyond bounded file size while indexing.");
                line = await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null) break;
                if (lines.Offset >= MaxFileBytes)
                    throw new InvalidDataException("VCD grew beyond bounded file size while indexing.");
                if (!scanner.Consume(line, out string? code, out _, expandVectors: false)) continue;
                if (eventCount >= MaxEvents)
                    throw new InvalidDataException("VCD event count exceeds bounded index limit.");
                VcdCheckpoint marker = new VcdCheckpoint(scanner.Timestamp, offset, scanner.InDumpvars);
                if (eventCount % GlobalStride == 0)
                {
                    global.Add(marker);
                    checkpoints++;
                }
                if (!perCode.TryGetValue(code!, out VcdCodeMarkers? codeMarkers))
                {
                    codeMarkers = new VcdCodeMarkers();
                    perCode.Add(code!, codeMarkers);
                }
                if (codeMarkers.Count % CodeStride == 0)
                {
                    codeMarkers.Markers.Add(marker);
                    checkpoints++;
                }
                if (checkpoints > MaxCheckpoints)
                    throw new InvalidDataException("VCD sparse-index checkpoint budget exceeded.");
                codeMarkers.Count++;
                eventCount++;
            }
            if (scanner.InDumpvars || scanner.InComment)
                throw new InvalidDataException("Unclosed VCD event directive.");
            if (file.Length != info.Length ||
                File.GetLastWriteTimeUtc(fullPath) != info.LastWriteTimeUtc)
                throw new InvalidDataException("VCD changed during indexing.");
            StudioSignalCatalog catalog = new StudioSignalCatalog(StudioContractVersions.TraceCatalog,
                System.IO.Path.GetFileName(fullPath), signals, false,
                "Signal declarations only; no event transitions parsed.");
            return new(new VcdTimelineIndex(fullPath, file.Length, info.LastWriteTimeUtc,
                bodyOffset, catalog, timescale, scanner.Timestamp, eventCount,
                byName, byCode, global, perCode), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new(null, ex.Message);
        }
    }

    /// <summary>
    /// Recover only an OBSERVED predecessor from the nearest per-code checkpoint.
    /// A global checkpoint could skip the last change of a quiet signal and is
    /// deliberately not used. Refuse a too-large intervening scan rather than
    /// inventing a stable signal value. The pinned caller validates full SHA.
    /// </summary>
    public Task<StudioLoadResult<VcdIndexedCarryIn>> ReadCarryInAsync(
        VcdTimelineIndex index, string exactSignalId, ulong start,
        CancellationToken cancellationToken = default) =>
        ReadObservedBoundaryAsync(index, exactSignalId, start, inclusive: false, cancellationToken);

    /// <summary>
    /// Last actual observation at or before the tick, including all same-tick
    /// events in file order. Never infers a waveform from missing observations.
    /// A bounded scan may report Complete=false instead of a guessed value.
    /// </summary>
    public Task<StudioLoadResult<VcdIndexedCarryIn>> ReadAtOrBeforeAsync(
        VcdTimelineIndex index, string exactSignalId, ulong tick,
        CancellationToken cancellationToken = default) =>
        ReadObservedBoundaryAsync(index, exactSignalId, tick, inclusive: true, cancellationToken);

    private async Task<StudioLoadResult<VcdIndexedCarryIn>> ReadObservedBoundaryAsync(
        VcdTimelineIndex index, string exactSignalId, ulong start,
        bool inclusive, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(index);
            if (!index.ByName.TryGetValue(exactSignalId, out StudioSignalDescription? signal) ||
                start > index.LastTimestamp)
                return new(null, "Unknown exact VCD signal or invalid carry-in tick.");
            if (!IsUnchanged(index))
                return new(null, "VCD changed since indexing.");
            if ((!inclusive && start == 0) ||
                !index.PerCode.TryGetValue(signal.VcdCode, out VcdCodeMarkers? markers) ||
                markers.Markers.Count == 0 ||
                (inclusive ? markers.Markers[0].Time > start : markers.Markers[0].Time >= start))
                return new(new VcdIndexedCarryIn(null, true), null);

            // Use only code-specific checkpoints: unrelated busy signals cannot
            // establish the value of a quiet signal. At the first same-tick
            // checkpoint scan from body start so no event at that tick is lost.
            VcdCheckpoint point = FindBefore(markers.Markers, start) ??
                new VcdCheckpoint(0, index.BodyOffset, false);
            await using FileStream file = new(index.Path, FileMode.Open, FileAccess.Read,
                FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length != index.ByteLength)
                return new(null, "VCD length changed since indexing.");
            file.Seek(point.Offset, SeekOrigin.Begin);
            using AsciiVcdLines lines = new(file);
            long origin = lines.Offset;
            VcdEventScanner scanner = new(index.ByCode, point.Time, point.InDumpvars);
            StudioVcdTransition? predecessor = null;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (lines.Offset - origin > 32L * 1024 * 1024)
                    return new(new VcdIndexedCarryIn(null, false), null);
                string? line = await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null) break;
                if (lines.Offset > index.ByteLength)
                    throw new InvalidDataException("VCD grew during carry-in read.");
                bool hasTransition = scanner.Consume(line, out string? code, out string? value, expandVectors: false);
                if (inclusive ? scanner.Timestamp > start : scanner.Timestamp >= start) break;
                if (!hasTransition || code != signal.VcdCode) continue;
                if (value!.Length < signal.Width)
                    value = value.PadLeft(signal.Width, value[0] is 'X' or 'Z' ? value[0] : '0');
                predecessor = new StudioVcdTransition(scanner.Timestamp,
                    exactSignalId, signal.VcdCode, value);
            }
            if (!IsUnchanged(index))
                return new(null, "VCD changed during carry-in read.");
            return new(new VcdIndexedCarryIn(predecessor, true), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new(null, ex.Message);
        }
    }

    /// <summary>
    /// Find a strictly adjacent *observed tick* for an exact named VCD signal.
    /// Checkpoints are per VCD code: starting at a global marker could skip
    /// a quiet signal. No interpolation or guessed clock edges are permitted.
    /// Scans at most 32 MiB and refuses to assert exhaustion on a partial scan.
    /// The pinned caller independently revalidates full SHA before/after.
    /// </summary>
    public async Task<StudioLoadResult<VcdIndexedAdjacent>> ReadAdjacentAsync(
        VcdTimelineIndex index, string exactSignalId, ulong tick, bool forward,
        CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(index);
            if (string.IsNullOrWhiteSpace(exactSignalId) ||
                !index.ByName.TryGetValue(exactSignalId, out StudioSignalDescription? signal) ||
                tick > index.LastTimestamp)
                return new(null, "Unknown exact VCD signal or invalid neighbor tick.");
            if (!IsUnchanged(index))
                return new(null, "VCD changed since indexing.");

            if ((!forward && tick == 0) ||
                (forward && tick == index.LastTimestamp) ||
                !index.PerCode.TryGetValue(signal.VcdCode, out VcdCodeMarkers? markers) ||
                markers.Markers.Count == 0)
                return new(new VcdIndexedAdjacent(null, true), null);

            // For next, the first code marker strictly after the cursor can
            // be used ONLY when it is the very first code event. Otherwise use
            // the most recent marker at/before the cursor to avoid skipping an
            // earlier matching timestamp between checkpoints.
            VcdCheckpoint? point = forward
                ? FindAtOrBefore(markers.Markers, tick) ?? markers.Markers[0]
                : FindBefore(markers.Markers, tick);
            if (point is null)
                return new(new VcdIndexedAdjacent(null, true), null);

            await using FileStream file = new(index.Path, FileMode.Open, FileAccess.Read,
                FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length != index.ByteLength)
                return new(null, "VCD length changed since indexing.");
            file.Seek(point.Value.Offset, SeekOrigin.Begin);
            using AsciiVcdLines lines = new(file);
            long origin = lines.Offset;
            VcdEventScanner scanner = new(index.ByCode, point.Value.Time, point.Value.InDumpvars);
            StudioVcdTransition? neighbor = null;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (lines.Offset - origin > 32L * 1024 * 1024)
                    return new(new VcdIndexedAdjacent(null, false), null);
                string? line = await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null) break;
                if (lines.Offset > index.ByteLength)
                    throw new InvalidDataException("VCD grew during indexed neighbor search.");
                bool hasEvent = scanner.Consume(line, out string? code, out string? value,
                    expandVectors: false);
                if (!forward && scanner.Timestamp >= tick) break;
                if (!hasEvent || code != signal.VcdCode) continue;
                if (forward && scanner.Timestamp <= tick) continue;
                if (value!.Length < signal.Width)
                    value = value.PadLeft(signal.Width,
                        value[0] is 'X' or 'Z' ? value[0] : '0');
                neighbor = new StudioVcdTransition(scanner.Timestamp,
                    exactSignalId, signal.VcdCode, value);
                if (forward) break;
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsUnchanged(index))
                return new(null, "VCD changed during indexed neighbor search.");
            return new(new VcdIndexedAdjacent(neighbor, true), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or
            UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new(null, ex.Message);
        }
    }

    private static VcdCheckpoint? FindAtOrBefore(List<VcdCheckpoint> markers, ulong tick)
    {
        int lo = 0, hi = markers.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (markers[mid].Time <= tick) lo = mid + 1;
            else hi = mid;
        }
        return lo == 0 ? null : markers[lo - 1];
    }

    public async Task<StudioLoadResult<VcdRangePage>> ReadRangeAsync(
        VcdTimelineIndex index, ulong start, ulong end, string? exactSignalId = null,
        int pageSize = 1024, VcdRangeCursor? cursor = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(index);
            if (start > end || pageSize is < 1 or > MaxPageSize)
                return new(null, "Invalid VCD time range or page size.");
            if (exactSignalId is not null && !index.ByName.TryGetValue(exactSignalId, out _))
                return new(null, "Unknown exact hierarchical VCD signal ID.");
            if (!IsUnchanged(index))
                return new(null, "VCD changed since indexing; rebuild index.");
            VcdCheckpoint point;
            if (cursor is null)
            {
                point = new(0, index.BodyOffset, false);
                VcdCheckpoint? best = FindBefore(index.Global, start);
                if (best is not null) point = best.Value;
                if (exactSignalId is not null)
                {
                    string code = index.ByName[exactSignalId].VcdCode;
                    if (index.PerCode.TryGetValue(code, out VcdCodeMarkers? markers))
                    {
                        VcdCheckpoint? specific = FindBefore(markers.Markers, start);
                        if (specific is not null && specific.Value.Offset > point.Offset)
                            point = specific.Value;
                    }
                }
            }
            else
            {
                if (cursor.IndexId != index.IndexId || cursor.Start != start ||
                    cursor.End != end || cursor.SignalId != exactSignalId ||
                    cursor.ByteOffset < index.BodyOffset || cursor.ByteOffset > index.ByteLength ||
                    cursor.Timestamp > index.LastTimestamp ||
                    cursor.Authenticator is null || cursor.Authenticator.Length != 32 ||
                    !CryptographicOperations.FixedTimeEquals(
                        cursor.Authenticator, CursorMac(index, cursor)))
                    return new(null, "Stale, forged or incompatible VCD range cursor.");
                point = new(cursor.Timestamp, cursor.ByteOffset, cursor.InDumpvars);
            }

            await using FileStream file = new FileStream(index.Path, FileMode.Open, FileAccess.Read,
                FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (file.Length != index.ByteLength)
                return new(null, "VCD length changed since indexing.");
            file.Seek(point.Offset, SeekOrigin.Begin);
            using AsciiVcdLines lines = new AsciiVcdLines(file);
            VcdEventScanner scanner = new VcdEventScanner(index.ByCode, point.Time, point.InDumpvars);
            List<StudioVcdTransition> result = new List<StudioVcdTransition>(Math.Min(pageSize, 1024));
            int valueChars = 0;
            VcdRangeCursor? next = null;
            string? codeFilter = exactSignalId is null ? null : index.ByName[exactSignalId].VcdCode;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                long offset = lines.Offset;
                string? line = await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null) break;
                if (lines.Offset > index.ByteLength)
                    throw new InvalidDataException("VCD grew beyond indexed byte boundary during range query.");
                if (!scanner.Consume(line, out string? code, out string? value, expandVectors: false))
                {
                    if (scanner.Timestamp > end) break;
                    continue;
                }
                if (scanner.Timestamp < start) continue;
                if (scanner.Timestamp > end) break;
                if (codeFilter is not null && code != codeFilter) continue;
                int valueWidth = index.ByCode[code!].Width;
                if (result.Count == pageSize || (result.Count > 0 && valueChars + valueWidth > MaxPageValueChars))
                {
                    VcdRangeCursor unsigned = new VcdRangeCursor(index.IndexId, offset, scanner.Timestamp,
                        scanner.InDumpvars, start, end, exactSignalId);
                    next = unsigned with { Authenticator = CursorMac(index, unsigned) };
                    break;
                }
                string name = exactSignalId ?? index.ByCode[code!].HierarchicalName;
                if (value!.Length < valueWidth)
                    value = value.PadLeft(valueWidth, value[0] is 'X' or 'Z' ? value[0] : '0');
                result.Add(new StudioVcdTransition(scanner.Timestamp, name, code!, value!));
                valueChars += value!.Length;
            }
            if (!IsUnchanged(index))
                return new(null, "VCD changed during range query.");
            return new(new VcdRangePage(result, next), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new(null, ex.Message);
        }
    }

    private static bool IsUnchanged(VcdTimelineIndex index)
    {
        FileInfo info = new FileInfo(index.Path);
        return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0 &&
               info.Length == index.ByteLength &&
               info.LastWriteTimeUtc == index.WriteTimeUtc;
    }

    private static byte[] CursorMac(VcdTimelineIndex index, VcdRangeCursor cursor)
    {
        using MemoryStream data = new MemoryStream(128);
        using (BinaryWriter writer = new BinaryWriter(data, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(cursor.IndexId.ToByteArray());
            writer.Write(cursor.ByteOffset);
            writer.Write(cursor.Timestamp);
            writer.Write(cursor.InDumpvars);
            writer.Write(cursor.Start);
            writer.Write(cursor.End);
            writer.Write(cursor.SignalId is not null);
            if (cursor.SignalId is not null) writer.Write(cursor.SignalId);
        }
        return HMACSHA256.HashData(index.CursorKey, data.ToArray());
    }

    private static VcdCheckpoint? FindBefore(List<VcdCheckpoint> markers, ulong start)
    {
        int lo = 0, hi = markers.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (markers[mid].Time < start) lo = mid + 1;
            else hi = mid;
        }
        return lo == 0 ? null : markers[lo - 1];
    }

    private static string[] Words(string value) =>
        value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static bool SupportedKind(string type) =>
        type is "wire" or "reg" or "logic" or "tri" or "tri0" or "tri1" or
            "wand" or "wor" or "integer" or "supply0" or "supply1" or "bit";

    // Only packed scalar/vector ranges are admitted in this subset. Reject stray
    // $var tokens rather than silently ignoring malformed declaration metadata.
    private static bool IsValidVarRange(string token, int width)
    {
        if (token.Length < 3 || token[0] != '[' || token[^1] != ']')
            return false;
        ReadOnlySpan<char> indices = token.AsSpan(1, token.Length - 2);
        int colon = indices.IndexOf(':');
        if (colon < 0)
            return width == 1 && long.TryParse(indices, NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out _);
        if (colon == 0 || colon == indices.Length - 1 ||
            !long.TryParse(indices[..colon], NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out long from) ||
            !long.TryParse(indices[(colon + 1)..], NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out long to))
            return false;
        return Math.Abs((decimal)from - to) + 1 == width;
    }

    private static VcdTimescale ReadTimescale(string[] words)
    {
        if (words.Length is < 3 or > 4)
            throw new InvalidDataException("Invalid VCD timescale directive.");
        string body = string.Concat(words.Skip(1).Take(words.Length - 2));
        int cut = 0;
        while (cut < body.Length && body[cut] is >= '0' and <= '9') cut++;
        if (!int.TryParse(body.AsSpan(0, cut), NumberStyles.None,
                CultureInfo.InvariantCulture, out int amount) ||
            amount is not (1 or 10 or 100))
            throw new InvalidDataException("Unsupported VCD timescale magnitude.");
        string unit = body[cut..];
        ulong factor = unit switch
        {
            "s" => 1_000_000_000_000_000UL,
            "ms" => 1_000_000_000_000UL,
            "us" => 1_000_000_000UL,
            "ns" => 1_000_000UL,
            "ps" => 1_000UL,
            "fs" => 1UL,
            _ => throw new InvalidDataException("Unsupported VCD timescale unit.")
        };
        return new(amount, unit, factor * (ulong)amount);
    }

    private sealed class VcdEventScanner(
        Dictionary<string, StudioSignalDescription> codes,
        ulong timestamp = 0, bool inDumpvars = false)
    {
        public ulong Timestamp { get; private set; } = timestamp;
        public bool InDumpvars { get; private set; } = inDumpvars;
        public bool InComment { get; private set; }

        public bool Consume(string source, out string? code, out string? bits, bool expandVectors = true)
        {
            code = null;
            bits = null;
            string line = source.Trim();
            if (line.Length == 0) return false;
            if (InComment)
            {
                if (line == "$end") InComment = false;
                else if (line.Contains("$end", StringComparison.Ordinal))
                    throw new InvalidDataException("Unsupported inline VCD comment termination.");
                return false;
            }
            if (line[0] == '$')
            {
                // $dumpall carries value changes at the current time, just like
                // $dumpvars. Icarus may emit an empty block before timestamp 0.
                if (line is "$dumpvars" or "$dumpall" && !InDumpvars) { InDumpvars = true; return false; }
                if (line == "$end" && InDumpvars) { InDumpvars = false; return false; }
                if (line == "$comment") { InComment = true; return false; }
                if (line.StartsWith("$comment ", StringComparison.Ordinal))
                {
                    if (!line.EndsWith(" $end", StringComparison.Ordinal)) InComment = true;
                    return false;
                }
                throw new InvalidDataException("Unsupported VCD event directive: " +
                    line[..Math.Min(48, line.Length)]);
            }
            if (line[0] == '#')
            {
                if (InDumpvars ||
                    !ulong.TryParse(line.AsSpan(1), NumberStyles.None,
                        CultureInfo.InvariantCulture, out ulong time) ||
                    time < Timestamp)
                    throw new InvalidDataException("VCD timestamps must be monotonically increasing.");
                Timestamp = time;
                return false;
            }
            bool vector = line[0] is 'b' or 'B' or 'h' or 'H' or 'o' or 'O';
            if (vector)
            {
                int separator = line.IndexOfAny([' ', '\t']);
                if (separator <= 1)
                    throw new InvalidDataException("Malformed VCD vector.");
                ReadOnlySpan<char> digits = line.AsSpan(1, separator - 1);
                code = line[(separator + 1)..].Trim();
                char radix = char.ToLowerInvariant(line[0]);
                StringBuilder builder = new StringBuilder(digits.Length * (radix == 'h' ? 4 : radix == 'o' ? 3 : 1));
                foreach (char c in digits)
                {
                    if (c is 'x' or 'X' or 'z' or 'Z')
                        builder.Append(char.ToUpperInvariant(c), radix == 'h' ? 4 : radix == 'o' ? 3 : 1);
                    else
                    {
                        int digit = c is >= '0' and <= '9' ? c - '0'
                            : c is >= 'a' and <= 'f' ? c - 'a' + 10
                            : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
                        int baseValue = radix == 'h' ? 16 : radix == 'o' ? 8 : 2;
                        if (digit < 0 || digit >= baseValue)
                            throw new InvalidDataException("Malformed VCD radix/vector digit.");
                        int width = radix == 'h' ? 4 : radix == 'o' ? 3 : 1;
                        for (int bit = width - 1; bit >= 0; bit--)
                            builder.Append((digit & (1 << bit)) == 0 ? '0' : '1');
                    }
                }
                bits = builder.ToString();
            }
            else if (line[0] is '0' or '1' or 'x' or 'X' or 'z' or 'Z')
            {
                code = line[1..].Trim();
                bits = char.ToUpperInvariant(line[0]).ToString();
            }
            else throw new InvalidDataException("Unsupported VCD transition encoding (real/strength).");
            if (code.Length == 0 || code.Any(char.IsWhiteSpace) ||
                !codes.TryGetValue(code, out StudioSignalDescription? signal) ||
                bits.Length == 0 || bits.Length > signal.Width ||
                (!vector && signal.Width != 1))
                throw new InvalidDataException("VCD code, vector width or 4-state pattern refused.");
            // IEEE VCD omits redundant leading bits: X and Z extend themselves,
            // while known values extend with zero, regardless of HDL signedness.
            if (expandVectors && vector && bits.Length < signal.Width)
                bits = bits.PadLeft(signal.Width, bits[0] is 'X' or 'Z' ? bits[0] : '0');
            return true;
        }
    }

    private sealed class AsciiVcdLines : IDisposable
    {
        private const int MaxLineBytes = 65536;
        private readonly Stream _stream;
        private readonly byte[] _buffer = ArrayPool<byte>.Shared.Rent(65536);
        private readonly byte[] _line = ArrayPool<byte>.Shared.Rent(MaxLineBytes);
        private int _at;
        private int _length;
        private int _lineSize;
        private bool _end;
        public long Offset { get; private set; }

        public AsciiVcdLines(Stream stream)
        {
            _stream = stream;
            Offset = stream.Position;
        }

        public async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_at == _length)
                {
                    if (_end)
                    {
                        if (_lineSize == 0) return null;
                        return TakeLine();
                    }
                    _length = await _stream.ReadAsync(_buffer.AsMemory(), cancellationToken)
                        .ConfigureAwait(false);
                    _at = 0;
                    if (_length == 0) { _end = true; continue; }
                }
                byte b = _buffer[_at++];
                Offset++;
                if (b == (byte)'\n') return TakeLine();
                if (b > 127 || (b < 32 && b != (byte)'\t' && b != (byte)'\r'))
                    throw new InvalidDataException("Non-ASCII/control byte in VCD.");
                if (_lineSize == MaxLineBytes)
                    throw new InvalidDataException("VCD line exceeds 64 KiB.");
                _line[_lineSize++] = b;
            }
        }

        private string TakeLine()
        {
            int size = _lineSize;
            if (size > 0 && _line[size - 1] == '\r') size--;
            string result = Encoding.ASCII.GetString(_line, 0, size);
            _lineSize = 0;
            return result;
        }

        public void Dispose()
        {
            ArrayPool<byte>.Shared.Return(_buffer);
            ArrayPool<byte>.Shared.Return(_line);
        }
    }
}
