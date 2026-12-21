using System.Globalization;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>UI-only observation segment. Null is Unknown, never inferred zero.</summary>
public sealed record WaveformSegment(ulong Start, ulong End, string? Value);

public enum ObservedTickKind { Unavailable, NoEvent, SingleEvent, MultipleEvents }
public enum ObservedLogicEdge { Rising, Falling }

/// <summary>Raw VCD values immediately before and after all events at one covered tick.
/// A single known logic edge is not a clock-cycle or state-transition contract.</summary>
public sealed record WaveformTickObservation(ObservedTickKind Kind,
    string? Before, string? After, int? EventCount, ObservedLogicEdge? Edge)
{
    public static WaveformTickObservation Unavailable { get; } =
        new(ObservedTickKind.Unavailable, null, null, null, null);
}

// A snapshot shares one complete raw VCD tick, not an HDL sampling phase.
// Each alias retains its exact name and shared VCD code.
internal enum ClockEdgeSnapshotStatus { Unavailable, NotKnownEdge, InvalidSignalPage, Ready }

internal sealed record ClockEdgeSignalObservation(string SignalName, string VcdCode,
    int Width, WaveformTickObservation Observation);

internal sealed record ClockEdgeSnapshot(ClockEdgeSnapshotStatus Status, ulong Tick,
    ObservedLogicEdge? Edge, IReadOnlyList<ClockEdgeSignalObservation> Rows);

public sealed record WaveformPreviewRow(
    StudioSignalDescription Signal,
    IReadOnlyList<WaveformSegment> Segments,
    IReadOnlyList<StudioVcdTransition> Changes,
    bool Dense,
    int ObservedTransitions,
    string? ValueAtStart);

/// <summary>Inclusive, exact VCD tick interval; zero-duration captures stay zero-duration.</summary>
public readonly record struct WaveformTickWindow(ulong Start, ulong End)
{
    public ulong Span => End - Start;

    public static WaveformTickWindow Fit(ulong last) => new(0, last);

    public static WaveformTickWindow? Between(ulong? first, ulong? second, ulong last) =>
        first is { } a && second is { } b && a != b && a <= last && b <= last
            ? new WaveformTickWindow(Math.Min(a, b), Math.Max(a, b))
            : null;

    public WaveformTickWindow Zoom(ulong anchor, ulong last, bool inward)
    {
        if (End < Start || End > last) throw new ArgumentOutOfRangeException(nameof(last));
        ulong oldSpan = Span;
        if (oldSpan == 0 || last == 0) return this;
        ulong size = inward ? Math.Max(1UL, oldSpan / 2) :
            oldSpan > last / 2 ? last : oldSpan * 2;
        if (size == oldSpan) return this;
        anchor = Math.Clamp(anchor, Start, End);
        // The product of two ulong values fits in UInt128, including full-range tick windows.
        ulong relative = (ulong)((UInt128)(anchor - Start) * size / oldSpan);
        ulong begin = anchor - Math.Min(relative, anchor);
        begin = Math.Min(begin, last - size);
        return new(begin, begin + size);
    }

    public WaveformTickWindow Pan(ulong last, bool right)
    {
        if (End < Start || End > last) throw new ArgumentOutOfRangeException(nameof(last));
        ulong shift = Math.Max(1UL, Span / 2);
        ulong maxStart = last - Span;
        ulong begin = right
            ? (maxStart - Start < shift ? maxStart : Start + shift)
            : (Start < shift ? 0 : Start - shift);
        return new(begin, begin + Span);
    }
}

/// <summary>
/// Bounded snapshot of the admitted 100k-event preview. Grouping and sorting belong on
/// a worker, NOT in Reactor Render. Aliases use VcdCode; signal names are labels only.
/// Dense intervals are not silently decimated into false hardware edges.
/// </summary>
public sealed class WaveformPreviewIndex
{
    public const int VisibleRows = 8;
    public const int MaxVisibleTransitionsPerRow = 96;
    public const int CanvasWidth = 580;
    private readonly IReadOnlyDictionary<string, StudioVcdTransition[]> _byCode;
    private readonly IReadOnlyDictionary<string, StudioSignalDescription> _byName;
    private readonly IReadOnlyDictionary<string, int> _declaredWidths;
    private readonly IReadOnlyDictionary<string, LogicEdgeTicks> _logicEdges;

    private sealed record LogicEdgeTicks(ulong[] Rising, ulong[] Falling);

    private WaveformPreviewIndex(StudioVcdTimeline source, ulong previewEnd,
        IReadOnlyDictionary<string, StudioVcdTransition[]> byCode,
        IReadOnlyDictionary<string, StudioSignalDescription> byName,
        IReadOnlyDictionary<string, int> declaredWidths,
        IReadOnlyDictionary<string, LogicEdgeTicks> logicEdges)
    {
        Source = source;
        PreviewEnd = previewEnd;
        _byCode = byCode;
        _byName = byName;
        _declaredWidths = declaredWidths;
        _logicEdges = logicEdges;
    }

    public StudioSignalDescription? FindSignal(string name) =>
        _byName.TryGetValue(name, out StudioSignalDescription? signal) ? signal : null;

    public StudioVcdTimeline Source { get; }
    public ulong PreviewEnd { get; }

    public static WaveformPreviewIndex Create(StudioVcdTimeline source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Transitions.Count > VcdTimelineReader.MaxPreviewTransitions)
            throw new InvalidDataException("Published preview exceeds reader bound.");
        Dictionary<string, int> widths = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, StudioSignalDescription> byName = new Dictionary<string, StudioSignalDescription>(StringComparer.Ordinal);
        foreach (StudioSignalDescription declaration in source.Catalog.Signals)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (widths.TryGetValue(declaration.VcdCode, out int existing) &&
                existing != declaration.Width)
                throw new InvalidDataException("Conflicting width for aliased VCD code.");
            widths[declaration.VcdCode] = declaration.Width;
            if (!byName.TryAdd(declaration.HierarchicalName, declaration))
                throw new InvalidDataException("Duplicate exact VCD signal identity.");
        }

        Dictionary<string, List<StudioVcdTransition>> grouped = new Dictionary<string, List<StudioVcdTransition>>(StringComparer.Ordinal);
        ulong previous = 0;
        bool hasPrevious = false;
        foreach (StudioVcdTransition change in source.Transitions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (hasPrevious && change.Timestamp < previous)
                throw new InvalidDataException("VCD preview timestamps are not ordered.");
            if (change.Timestamp > source.LastTimestamp ||
                !widths.TryGetValue(change.VcdCode, out int width) ||
                change.Value is null || change.Value.Length != width)
                throw new InvalidDataException("VCD preview transition disagrees with admitted catalog.");
            previous = change.Timestamp;
            hasPrevious = true;
            if (!grouped.TryGetValue(change.VcdCode, out List<StudioVcdTransition>? list))
                grouped.Add(change.VcdCode, list = new List<StudioVcdTransition>());
            list.Add(change);
        }

        // A truncated preview does NOT cover the full source LastTimestamp.
        ulong observedEnd = source.Truncated ? (hasPrevious ? previous : 0UL) : source.LastTimestamp;
        // One linear pass on the existing worker. Each retained edge consumes
        // one event, so the total number of edge ticks is bounded by the preview.
        Dictionary<string, LogicEdgeTicks> edges = new(StringComparer.Ordinal);
        foreach ((string? code, List<StudioVcdTransition>? changes) in grouped)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (widths[code] != 1 || changes.Count < 2) continue;
            List<ulong> rising = new(), falling = new();
            for (int first = 0; first < changes.Count;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ulong tick = changes[first].Timestamp;
                if (source.Truncated && tick >= observedEnd) break;
                int beyond = first + 1;
                while (beyond < changes.Count && changes[beyond].Timestamp == tick)
                {
                    if ((beyond & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
                    beyond++;
                }
                if (first > 0 && beyond - first == 1)
                {
                    switch (ClassifyKnownEdge(changes[first - 1].Value, changes[first].Value))
                    {
                        case ObservedLogicEdge.Rising: rising.Add(tick); break;
                        case ObservedLogicEdge.Falling: falling.Add(tick); break;
                    }
                }
                first = beyond;
            }
            if (rising.Count != 0 || falling.Count != 0)
                edges.Add(code, new(rising.ToArray(), falling.ToArray()));
        }
        return new(source, observedEnd,
            grouped.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal),
            byName, widths, edges);
    }

    private StudioVcdTransition[] Get(string code) =>
        _byCode.TryGetValue(code, out StudioVcdTransition[]? rows) ? rows : [];

    private static int Lower(StudioVcdTransition[] data, ulong timestamp)
    {
        int low = 0, high = data.Length;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (data[mid].Timestamp < timestamp) low = mid + 1;
            else high = mid;
        }
        return low;
    }

    private static int Upper(StudioVcdTransition[] data, ulong timestamp)
    {
        int low = 0, high = data.Length;
        while (low < high)
        {
            int mid = low + (high - low) / 2;
            if (data[mid].Timestamp <= timestamp) low = mid + 1;
            else high = mid;
        }
        return low;
    }

    // A truncated reader may stop in the middle of the final timestamp.
    // PreviewEnd is still useful for navigation, but not a complete sample.
    internal bool CoversCompleteTick(ulong tick) =>
        tick <= PreviewEnd && (!Source.Truncated || tick < PreviewEnd);

    internal bool HasDeclaredCode(string code) => _declaredWidths.ContainsKey(code);

    public WaveformTickObservation ObserveTick(string exactSignalName, ulong tick)
    {
        if (!CoversCompleteTick(tick) || FindSignal(exactSignalName) is not { } signal)
            return WaveformTickObservation.Unavailable;

        StudioVcdTransition[] changes = Get(signal.VcdCode);
        int first = Lower(changes, tick), beyond = Upper(changes, tick);
        int count = beyond - first;
        string? before = first == 0 ? null : changes[first - 1].Value;
        string? after = beyond == 0 ? null : changes[beyond - 1].Value;
        ObservedLogicEdge? edge = count == 1 && signal.Width == 1
            ? ClassifyKnownEdge(before, after) : null;
        return new(count == 0 ? ObservedTickKind.NoEvent :
                count == 1 ? ObservedTickKind.SingleEvent : ObservedTickKind.MultipleEvents,
            before, after, count, edge);
    }

    // At most the current visible pin page, with no silent truncation,
    // substitution, or partial result on an invalid requested signal identity.
    internal ClockEdgeSnapshot ObserveClockEdge(string exactClockName, ulong tick,
        IReadOnlyList<string> signalNames)
    {
        if (!CoversCompleteTick(tick) || FindSignal(exactClockName) is not { Width: 1 })
            return new(ClockEdgeSnapshotStatus.Unavailable, tick, null, []);
        WaveformTickObservation clock = ObserveTick(exactClockName, tick);
        if (clock.Edge is not { } edge)
            return new(ClockEdgeSnapshotStatus.NotKnownEdge, tick, null, []);
        if (signalNames.Count > VisibleRows)
            return new(ClockEdgeSnapshotStatus.InvalidSignalPage, tick, null, []);

        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        List<ClockEdgeSignalObservation> rows = new List<ClockEdgeSignalObservation>(signalNames.Count);
        foreach (string name in signalNames)
        {
            if (string.IsNullOrEmpty(name) || !seen.Add(name) ||
                FindSignal(name) is not { } signal)
                return new(ClockEdgeSnapshotStatus.InvalidSignalPage, tick, null, []);
            WaveformTickObservation observation = ObserveTick(name, tick);
            if (observation.Kind == ObservedTickKind.Unavailable)
                return new(ClockEdgeSnapshotStatus.Unavailable, tick, null, []);
            rows.Add(new(name, signal.VcdCode, signal.Width, observation));
        }
        return new(ClockEdgeSnapshotStatus.Ready, tick, edge, rows.AsReadOnly());
    }

    internal static ObservedLogicEdge? ClassifyKnownEdge(string? before, string? after) =>
        (before, after) switch
        {
            ("0", "1") => ObservedLogicEdge.Rising,
            ("1", "0") => ObservedLogicEdge.Falling,
            _ => null
        };

    /// <summary>Strict adjacent known logic edge inside the bounded preview only.
    /// No assertion about intervening unobserved full-capture events or cycles.</summary>
    public ulong? AdjacentLogicEdge(string exactSignalName, ulong tick,
        ObservedLogicEdge polarity, bool forward)
    {
        if (FindSignal(exactSignalName) is not { Width: 1 } signal ||
            !_logicEdges.TryGetValue(signal.VcdCode, out LogicEdgeTicks? edges)) return null;
        ulong[] ticks = polarity switch
        {
            ObservedLogicEdge.Rising => edges.Rising,
            ObservedLogicEdge.Falling => edges.Falling,
            _ => []
        };
        int found = Array.BinarySearch(ticks, tick);
        int adjacent = found >= 0 ? found + (forward ? 1 : -1) :
            ~found - (forward ? 0 : 1);
        return adjacent >= 0 && adjacent < ticks.Length ? ticks[adjacent] : null;
    }

    public StudioVcdTransition? AtOrBefore(string code, ulong tick)
    {
        StudioVcdTransition[] changes = Get(code);
        int i = Upper(changes, tick);
        return i == 0 ? null : changes[i - 1];
    }

    public StudioVcdTransition? Adjacent(string code, ulong tick, bool forward)
    {
        StudioVcdTransition[] changes = Get(code);
        int i = forward ? Upper(changes, tick) : Lower(changes, tick) - 1;
        return i >= 0 && i < changes.Length ? changes[i] : null;
    }

    public WaveformPreviewRow Slice(StudioSignalDescription signal, WaveformTickWindow window)
    {
        if (window.End < window.Start || window.End > PreviewEnd)
            throw new ArgumentOutOfRangeException(nameof(window));
        StudioVcdTransition[] data = Get(signal.VcdCode);
        int first = Lower(data, window.Start), beyond = Upper(data, window.End);
        int count = beyond - first;
        string? before = AtOrBefore(signal.VcdCode, window.Start)?.Value;
        if (count > MaxVisibleTransitionsPerRow)
            return new(signal, [], [], true, count, before);

        List<WaveformSegment> spans = new List<WaveformSegment>(count + 1);
        List<StudioVcdTransition> changes = new List<StudioVcdTransition>(count);
        ulong from = window.Start;
        string? value = before;
        for (int i = first; i < beyond; i++)
        {
            StudioVcdTransition t = data[i];
            if (t.Timestamp > from) spans.Add(new(from, t.Timestamp, value));
            changes.Add(t);
            from = t.Timestamp;
            value = t.Value; // includes ordered same-tick changes (no fake duration)
        }
        if (from < window.End) spans.Add(new(from, window.End, value));
        return new(signal, spans, changes, false, count, before);
    }

    public static double X(ulong timestamp, WaveformTickWindow window, int width = CanvasWidth)
    {
        if (window.End <= window.Start) return 0;
        if (timestamp <= window.Start) return 0;
        if (timestamp >= window.End) return width;
        return (double)((decimal)(timestamp - window.Start) / window.Span * width);
    }

    public static string Logic(string? bits, int width)
    {
        if (bits is null) return "?";
        if (width == 1 && bits == "0") return "0";
        if (width == 1 && bits == "1") return "1";
        bool x = bits.Any(c => c is 'x' or 'X');
        bool z = bits.Any(c => c is 'z' or 'Z');
        if (x && z) return "X/Z";
        if (x) return "X";
        if (z) return "Z";
        return width > 1 && bits.Length == width && bits.All(c => c is '0' or '1')
            ? "BUS" : "?";
    }

    public static bool TryTick(string? input, ulong last, out ulong tick)
    {
        tick = 0;
        return !string.IsNullOrWhiteSpace(input) && input.Length <= 20 &&
            ulong.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out tick) &&
            tick <= last;
    }
}

// A local user-selected clock candidate, never a published clock domain.
// Reference custody prevents an equal-looking replacement preview or artifact
// from inheriting the selection. No persistence or execution authority.
internal sealed class PreviewClockSelection
{
    private readonly object _session;
    private readonly long _revision;
    private readonly WaveformPreviewIndex _preview;
    private readonly object _artifact;
    public string SignalName { get; }

    private PreviewClockSelection(object session, long revision,
        WaveformPreviewIndex preview, object artifact, string signalName)
    {
        _session = session;
        _revision = revision;
        _preview = preview;
        _artifact = artifact;
        SignalName = signalName;
    }

    internal static PreviewClockSelection? Capture(object? session, long revision,
        WaveformPreviewIndex? preview, object? artifact, string? signalName, bool stale) =>
        !stale && session is not null && revision > 0 && preview is not null &&
        artifact is not null && signalName is not null &&
        preview.FindSignal(signalName) is { Width: 1 }
            ? new(session, revision, preview, artifact, signalName) : null;

    internal bool IsCurrent(object? session, long revision, WaveformPreviewIndex? preview,
        object? artifact, bool stale) => !stale &&
        ReferenceEquals(_session, session) && _revision == revision &&
        ReferenceEquals(_preview, preview) && ReferenceEquals(_artifact, artifact);

    // Check the whole local selection scope again before exposing a snapshot.
    internal ClockEdgeSnapshot? ObserveAt(object? session, long revision,
        WaveformPreviewIndex? preview, object? artifact, bool stale, ulong tick,
        IReadOnlyList<string> signalNames) =>
        IsCurrent(session, revision, preview, artifact, stale)
            ? _preview.ObserveClockEdge(SignalName, tick, signalNames) : null;
}

// Local request custody for an explicit full-capture point query. Returning to
// a previous set of rows/tick creates a new scope, never revives a result.
internal sealed class ClockIndexedQuery
{
    private readonly object _session;
    private readonly long _revision;
    private readonly PinnedVcdIndex _index;
    private readonly PreviewClockSelection _clock;
    private readonly ulong _tick;
    private readonly string[] _visible;
    private readonly string[] _requested;

    private ClockIndexedQuery(object session, long revision, PinnedVcdIndex index,
        PreviewClockSelection clock, ulong tick, IReadOnlyList<string> names)
    {
        _session = session;
        _revision = revision;
        _index = index;
        _clock = clock;
        _tick = tick;
        _visible = names.ToArray();
        _requested = _visible.Contains(clock.SignalName, StringComparer.Ordinal)
            ? _visible : [clock.SignalName, .. _visible];
    }

    internal static ClockIndexedQuery? Resolve(ClockIndexedQuery? previous, object? session,
        long revision, PinnedVcdIndex? index, PreviewClockSelection? clock, ulong tick,
        IReadOnlyList<string> names, bool eligible)
    {
        if (!eligible || session is null || index is null || clock is null ||
            tick > index.Index.LastTimestamp || names.Count > WaveformPreviewIndex.VisibleRows ||
            names.Any(string.IsNullOrWhiteSpace) ||
            names.Distinct(StringComparer.Ordinal).Count() != names.Count)
            return null;
        return previous is not null && ReferenceEquals(previous._session, session) &&
            previous._revision == revision && ReferenceEquals(previous._index, index) &&
            ReferenceEquals(previous._clock, clock) && previous._tick == tick &&
            previous._visible.SequenceEqual(names, StringComparer.Ordinal)
            ? previous : new(session, revision, index, clock, tick, names);
    }

    internal async Task<ClockEdgeSnapshot> ReadAsync(CancellationToken token)
    {
        // Exactly one existing SHA-revalidated batch; no paging, no per-row
        // hash and no synthetic carry-in. Keep the existing reader bounds.
        VcdViewportSnapshot batch = await PinnedVcdSummary.ReadViewportAsync(
            _index, _requested, _tick, _tick, token).ConfigureAwait(false);
        return Project(batch, token);
    }

    internal ClockEdgeSnapshot Project(VcdViewportSnapshot batch, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ClockEdgeSnapshot Unavailable() =>
            new(ClockEdgeSnapshotStatus.Unavailable, _tick, null, []);
        if (batch.IndexId != _index.Index.IndexId || batch.Start != _tick ||
            batch.End != _tick || batch.Rows.Count != _requested.Length ||
            !batch.Rows.Select(r => r.Signal.HierarchicalName)
                .SequenceEqual(_requested, StringComparer.Ordinal))
            return Unavailable();

        // Reuse the established identity/time/width validation. A point page
        // still needs both a complete strict predecessor and all same-tick
        // events; a complete null predecessor is Unknown, not a read failure.
        Dictionary<string, ClockEdgeSignalObservation> observed = new Dictionary<string, ClockEdgeSignalObservation>(StringComparer.Ordinal);
        foreach (WaveformIndexedRow row in WaveformIndexedViewport.Project(batch, token))
        {
            token.ThrowIfCancellationRequested();
            if (!row.CarryIn.Complete || !row.PageComplete ||
                row.CarryIn.Transition is { } predecessor &&
                    predecessor.HierarchicalName != row.Signal.HierarchicalName)
                return Unavailable();
            string? before = row.CarryIn.Transition?.Value;
            int count = row.ObservedPage.Count;
            string? after = count == 0 ? before : row.ObservedPage[^1].Value;
            ObservedLogicEdge? edge = count == 1 && row.Signal.Width == 1
                ? WaveformPreviewIndex.ClassifyKnownEdge(before, after) : null;
            WaveformTickObservation observation = new WaveformTickObservation(
                count == 0 ? ObservedTickKind.NoEvent :
                count == 1 ? ObservedTickKind.SingleEvent : ObservedTickKind.MultipleEvents,
                before, after, count, edge);
            observed.Add(row.Signal.HierarchicalName, new(row.Signal.HierarchicalName,
                row.Signal.VcdCode, row.Signal.Width, observation));
        }
        ClockEdgeSignalObservation clockRow = observed[_clock.SignalName];
        if (clockRow.Width != 1) return Unavailable();
        if (clockRow.Observation.Edge is not { } knownEdge)
            return new(ClockEdgeSnapshotStatus.NotKnownEdge, _tick, null, []);
        token.ThrowIfCancellationRequested();
        return new(ClockEdgeSnapshotStatus.Ready, _tick, knownEdge,
            Array.AsReadOnly(_visible.Select(name => observed[name]).ToArray()));
    }
}
