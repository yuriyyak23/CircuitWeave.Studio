using System.Globalization;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>One observed candidate event. TraceOrdinal is only a position in this accepted session,
/// never an artifact ID, clock ID, SMT lane, or proof of a Golden/RTL correspondence.</summary>
public sealed record RetireObservedRow(
    int TraceOrdinal, int EventOrdinal, string SourceKind, long Sequence,
    long? Cycle, int ContextId, string Pc, string Instruction,
    string SlotClass, string RegisterWrite, string MemoryEffects, string Trap)
{
    public string Key => TraceOrdinal.ToString(CultureInfo.InvariantCulture) + ":" +
        EventOrdinal.ToString(CultureInfo.InvariantCulture);
    public bool Incomplete => Cycle is null || string.IsNullOrWhiteSpace(SlotClass);
}

public sealed record RetireDocumentView(int Ordinal, string SourceKind, int EventCount);
public sealed record CpuPublishedBlock(string Id, string Name, StudioGraphNodeKind Kind);

public sealed record RetireObservationSnapshot(
    string GraphSnapshotId, IReadOnlyList<RetireDocumentView> Documents,
    IReadOnlyList<RetireObservedRow> Events, IReadOnlyList<CpuPublishedBlock> CpuBlocks,
    int RejectedDocuments, bool EventsCapped, bool BlocksCapped);

public sealed record RetireQuery(
    string? SourceKind = null, int? TraceOrdinal = null, int? ContextId = null,
    string Search = "", bool Timeline = false, bool IncompleteOnly = false, int Page = 0,
    bool NewestSequenceFirst = false, long? ExactSequence = null);

public sealed record RetireQueryPage(
    IReadOnlyList<RetireObservedRow> Rows, int Matches, bool HasMore, string? Blocked = null);

/// <summary>
/// Bounded, read-only in-memory projection of loader-admitted retire documents and HWIR nodes.
/// No new JSON parser, filesystem access, cross-source alignment or VCD time conversion.
/// </summary>
public static class RetireObservationProjection
{
    internal static IReadOnlyList<RetireDocumentView> DocumentsForSource(
        RetireObservationSnapshot? capture, string? source) =>
        capture?.Documents.Where(d => source is null || d.SourceKind == source).ToArray() ?? [];

    internal static bool TryContext(string text, out int? context)
    {
        context = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (text.Length > 4 || !text.All(char.IsAsciiDigit) ||
            !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
            value > 1023) return false;
        context = value;
        return true;
    }

    public const int PageSize = 40;
    public const int MaxTraces = 8;
    public const int MaxEvents = 200_000;
    public const int MaxBlocks = 4096;

    public static RetireObservationSnapshot Capture(
        StudioGraphSnapshot graph, IReadOnlyList<StudioRetireTraceDocument>? traces,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        cancellationToken.ThrowIfCancellationRequested();

        List<RetireDocumentView> docs = [];
        List<RetireObservedRow> rows = [];
        int rejected = 0;
        bool eventsCapped = false;
        bool documentsCapped = (traces?.Count ?? 0) > MaxTraces;
        for (int t = 0; t < Math.Min(traces?.Count ?? 0, MaxTraces); t++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StudioRetireTraceDocument? doc = traces![t];
            if (!IsValidatedCandidate(doc, cancellationToken))
            {
                rejected++;
                continue;
            }
            docs.Add(new RetireDocumentView(t, doc!.SourceKind, doc.Events.Count));
            for (int i = 0; i < doc.Events.Count; i++)
            {
                if ((i & 511) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (rows.Count == MaxEvents) { eventsCapped = true; break; }
                StudioRetireEvent ev = doc.Events[i];
                rows.Add(new(t, i, doc.SourceKind, ev.Sequence, ev.Cycle, ev.ContextId,
                    ev.Pc, ev.Instruction, ev.SlotClass, ev.RegisterWrite, ev.MemoryEffects, ev.Trap));
            }
            if (eventsCapped) break;
        }

        // Repeated graph node IDs have no selectable identity. A display name
        // never repairs a duplicated ID or creates a processor/probe relation.
        Dictionary<string, StudioGraphNode> unique = new(StringComparer.Ordinal);
        HashSet<string> ambiguous = new(StringComparer.Ordinal);
        foreach (StudioGraphNode? node in graph.Nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node is null || string.IsNullOrWhiteSpace(node.Id) || ambiguous.Contains(node.Id))
                continue;
            if (!unique.TryAdd(node.Id, node))
            {
                unique.Remove(node.Id);
                ambiguous.Add(node.Id);
            }
        }
        CpuPublishedBlock[] blocks = unique.Values.Where(node =>
                node.Kind is StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance or
                    StudioGraphNodeKind.Register or StudioGraphNodeKind.Memory or
                    StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort or
                    StudioGraphNodeKind.ClockDomain or StudioGraphNodeKind.IpBlock)
            .OrderBy(node => node.Id, StringComparer.Ordinal)
            .Take(MaxBlocks + 1)
            .Select(node => new CpuPublishedBlock(node.Id, node.DisplayName, node.Kind))
            .ToArray();
        bool blocksCapped = blocks.Length > MaxBlocks;
        return new(graph.SnapshotId, docs, rows,
            blocks.Take(MaxBlocks).ToArray(), rejected, eventsCapped || documentsCapped, blocksCapped);
    }

    public static RetireQueryPage Query(RetireObservationSnapshot capture, RetireQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        if (query.Page < 0 || query.Search.Length > 64)
            return new([], 0, false, "Blocked: invalid page or search longer than 64 characters.");
        if (query.Timeline && query.TraceOrdinal is null)
            return new([], 0, false, "NotAvailable: select exactly one trace document for its local cycle timeline.");
        if (query.NewestSequenceFirst && (query.Timeline || query.TraceOrdinal is null))
            return new([], 0, false, "NotAvailable: select one trace document in the event table to reverse sequence order.");
        if (query.ExactSequence is long sequence &&
            (sequence < 0 || query.Timeline || query.TraceOrdinal is null))
            return new([], 0, false, "NotAvailable: select one trace document in the event table for exact sequence lookup.");
        if (query.TraceOrdinal is int ordinal &&
            !capture.Documents.Any(d => d.Ordinal == ordinal &&
                (query.SourceKind is null || d.SourceKind == query.SourceKind)))
            return new([], 0, false, "Blocked: source document not in accepted capture.");

        IEnumerable<RetireObservedRow> Observations()
        {
            for (int i = 0; i < capture.Events.Count; i++)
            {
                if ((i & 511) == 0) cancellationToken.ThrowIfCancellationRequested();
                // Capture preserves increasing sequence within each document.
                int index = query.NewestSequenceFirst ? capture.Events.Count - 1 - i : i;
                yield return capture.Events[index];
            }
        }

        IEnumerable<RetireObservedRow> filtered = Observations().Where(row =>
            (query.SourceKind is null || row.SourceKind == query.SourceKind) &&
            (query.TraceOrdinal is null || row.TraceOrdinal == query.TraceOrdinal) &&
            (query.ContextId is null || row.ContextId == query.ContextId) &&
            (query.ExactSequence is null || row.Sequence == query.ExactSequence) &&
            (!query.IncompleteOnly || row.Incomplete) &&
            (!query.Timeline || row.Cycle.HasValue) &&
            (query.Search.Length == 0 ||
             row.Pc.Contains(query.Search, StringComparison.OrdinalIgnoreCase) ||
             row.Instruction.Contains(query.Search, StringComparison.OrdinalIgnoreCase) ||
             row.Sequence.ToString(CultureInfo.InvariantCulture)
                 .Contains(query.Search, StringComparison.OrdinalIgnoreCase)));
        // Sorting by cycle is admissible only inside one source document.
        if (query.Timeline)
            filtered = filtered.OrderBy(row => row.Cycle).ThenBy(row => row.EventOrdinal);
        List<RetireObservedRow> page = [];
        int total = 0;
        long first = (long)query.Page * PageSize;
        foreach (RetireObservedRow row in filtered)
        {
            if ((total & 511) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (total >= first && total < first + PageSize) page.Add(row);
            total++;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(page, total, first + PageSize < total);
    }

    public static bool CanCommit(StudioWorkspaceSessionIdentity candidate,
        StudioWorkspaceSessionIdentity current, bool cancelled, bool stale) =>
        !cancelled && !stale && candidate.Session is not null &&
        ReferenceEquals(candidate.Session, current.Session) &&
        candidate.Revision == current.Revision;

    // Scope guard for dispatcher callbacks; no producer-supplied clock relation is
    // present in cwstudio.retire-trace/v1 or in StudioWorkspaceSession.
    private static bool IsValidatedCandidate(StudioRetireTraceDocument? doc,
        CancellationToken cancellationToken)
    {
        if (doc is null || doc.SchemaVersion != StudioCandidateRetireTraceReader.Schema ||
            doc.SourceKind is not ("golden" or "rtl") ||
            doc.Disposition != "candidateUnqualified" ||
            doc.Events is null || doc.Events.Count > 100_000)
            return false;
        long last = -1;
        foreach (StudioRetireEvent? ev in doc.Events)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ev is null || ev.Sequence < 0 || ev.Sequence <= last ||
                ev.Cycle is < 0 || ev.ContextId is < 0 or > 1023 ||
                !CanonicalUnsigned(ev.Pc) || !CanonicalUnsigned(ev.Instruction) ||
                ev.SlotClass is null || ev.RegisterWrite is null ||
                ev.MemoryEffects is null || ev.Trap is null ||
                ev.SlotClass.Length > 4096 || ev.RegisterWrite.Length > 4096 ||
                ev.MemoryEffects.Length > 4096 || ev.Trap.Length > 4096)
                return false;
            last = ev.Sequence;
        }
        return true;
    }

    private static bool CanonicalUnsigned(string? value) =>
        value is { Length: >= 3 and <= 18 } &&
        value.StartsWith("0x", StringComparison.Ordinal) &&
        ulong.TryParse(value.AsSpan(2), NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out ulong number) &&
        value == "0x" + number.ToString("x", CultureInfo.InvariantCulture);
}

/// <summary>UI-only epoch capture; never serialized into publication data.</summary>
public sealed record StudioWorkspaceSessionIdentity(
    CircuitWeave.Studio.Integration.StudioWorkspaceSession? Session, long Revision);

// Local UI dependency, never an admission grant. Object reference identity
// matters even when accepted session/snapshot records have equal values.
internal readonly struct RetireViewKey(object? subject, long revision, bool stale, RetireQuery? query = null)
    : IEquatable<RetireViewKey>
{
    private object? Subject { get; } = subject;
    private long Revision { get; } = revision;
    private bool Stale { get; } = stale;
    private RetireQuery? Query { get; } = query;
    public bool Equals(RetireViewKey other) => ReferenceEquals(Subject, other.Subject) &&
        Revision == other.Revision && Stale == other.Stale && Query == other.Query;
    public override bool Equals(object? obj) => obj is RetireViewKey other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Subject is null ? 0 :
        System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Subject), Revision, Stale, Query);
}

/// <summary>Worker owns its CTS until finally; cleanup can race disposal safely.</summary>
internal sealed class RetireWorkLease : IDisposable
{
    private readonly object _sync = new();
    private readonly CancellationTokenSource _source = new();
    private bool _disposed;
    internal CancellationToken Token { get; }
    internal RetireWorkLease() => Token = _source.Token;
    internal void Cancel()
    {
        lock (_sync) { if (!_disposed) _source.Cancel(); }
    }
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            _source.Dispose();
        }
    }
}
