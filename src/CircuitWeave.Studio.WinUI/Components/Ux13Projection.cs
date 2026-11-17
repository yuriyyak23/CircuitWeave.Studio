using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Immutable, presentation-only rows. Search text is indexed once off the UI thread.
/// It is not a source/RTL identity or a new evidence record.
/// </summary>
internal sealed record Ux13Row(string Key, string Title, string Detail, string? ExactGraphNodeId)
{
    public string SearchText { get; } = (Title + " " + Detail).ToUpperInvariant();
}

internal sealed record Ux13Projection(
    long Revision, string Tab, int Partition, string Scope,
    int Total, bool Truncated, IReadOnlyList<Ux13Row> Rows)
{
    // This is a UI admission limit, not a byte/parser/security limit.
    public const int MaxRows = 10_000;
    public const int MaxCellChars = 240;
    // The exact inspected source-map SHA or null if absent/unqualified.
    // Used to reject stale local search results in addition to SnapshotRevision.
    public string? RelationDigest { get; init; }

    public static Ux13Projection Build(
        long revision, string tab, int partition, StudioGraphSnapshot graph,
        StudioWorkspaceSession workspace, CancellationToken cancellationToken)
    {
        List<Ux13Row> rows = new List<Ux13Row>();
        int total = 0;
        string scope = "Imported snapshot · UI-only, UNQUALIFIED";
        bool producerTruncated = false;
        string? relationDigest = null;

        void Add(string key, string title, string detail, string? exactId = null)
        {
            ++total;
            if (rows.Count >= MaxRows) return;
            if ((total & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            rows.Add(new Ux13Row(key, Limit(title), Limit(detail), exactId));
        }

        switch (tab)
        {
            case "Architecture":
            case "CPU Inspector":
            {
                // The accepted snapshot may be partial/corrupt: duplicated graph IDs
                // are visible as ambiguous observations but never selectable.
                Dictionary<string, int> idCounts = graph.Nodes
                    .GroupBy(n => n.Id, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
                int ordinal = 0;
                foreach (StudioGraphNode node in graph.Nodes)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if ((tab == "CPU Inspector" || partition == 0) &&
                        node.Kind is not (StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance))
                        continue;
                    bool unique = !string.IsNullOrWhiteSpace(node.Id) &&
                        idCounts.GetValueOrDefault(node.Id) == 1;
                    Add("node:" + ordinal++ + ":" + node.Id, node.DisplayName,
                        node.Kind + (tab == "CPU Inspector" ? " · CPU/SMT state NOT MAPPED" : " · structural only") +
                        (unique ? "" : " · AMBIGUOUS graph ID · selection blocked"),
                        unique ? node.Id : null);
                }
                scope = tab == "CPU Inspector" ? "Published module inventory; no live CPU state" :
                    partition == 0 ? "Published modules and instances; no synthetic hardware" :
                    "All published graph nodes; structural-only, not a schematic or proof";
                break;
            }
            case "Source Map":
            {
                // One established WinUI-local exact-relation authority already exists in
                // UX06. Reuse it; a matching GraphNodeId alone is NEVER a validated
                // cross-probe. It checks inspected source-map artifact SHA, project
                // identity, typed source origin, duplicate IDs and contradictory digests.
                TraceabilityProjection relations = TraceabilityProjection.Build(workspace, cancellationToken);
                relationDigest = relations.SourceMapSha256;
                int i = 0;
                foreach (TraceabilityRelationRow relation in relations.Rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Malformed imported mappings may contain a null Source even
                    // when Mapping itself is present; never dereference it.
                    string title = relation.Mapping?.Source?.Symbol ??
                        relation.GraphNodeId ?? "Unknown origin";
                    string detail = relation.StatusText + " · " + relation.Reason +
                        " · source " + (relation.Mapping?.Source?.RelativePath ?? "Unavailable") +
                        " · HWIR hint " + relation.HwirHint +
                        " · candidate RTL hint " + relation.RtlHint;
                    Add("relation:" + i++ + ":" + relation.Key, title, detail,
                        relation.Status == TraceabilityRelationStatus.ExactPublished
                            ? relation.GraphNodeId : null);
                }
                scope = relations.PublishedMapAvailable
                    ? "Published source-map coverage " + relations.Completeness +
                        " · exact admitted associations " + relations.ExactCount +
                        " · SHA-256 " + (relationDigest ?? "NOT PINNED") +
                        " · not independent proof"
                    : "No source-map contract · UNMAPPED / NOT RUN";
                break;
            }
            case "Waveforms":
                if (partition == 0)
                {
                    if (workspace.Signals is { } signals)
                    {
                        int i = 0;
                        foreach (StudioSignalDescription signal in signals.Signals)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            Add("signal:" + i++ + ":" + signal.VcdCode, signal.HierarchicalName,
                                "width " + signal.Width + " · " + signal.DataKind + " · VCD observation");
                        }
                    }
                    scope = "Published VCD declarations; not simulated or independently verified by Studio";
                }
                else
                {
                    if (workspace.Timeline is { } timeline)
                    {
                        int i = 0;
                        foreach (StudioVcdTransition transition in timeline.Transitions)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            Add("transition:" + i++, "t=" + transition.Timestamp + " · " + transition.HierarchicalName,
                                transition.Value + " · X/Z values preserved, candidate observation");
                        }
                        producerTruncated = timeline.Truncated;
                    }
                    scope = "Imported transition preview only; subsequent VCD ticks may be absent";
                }
                break;
            case "Retire Traces":
            {
                int i = 0;
                foreach (StudioRetireTraceDocument trace in workspace.RetireTraces ?? [])
                {
                    foreach (StudioRetireEvent ev in trace.Events)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        Add("retire:" + i++, trace.SourceKind + " · #" + ev.Sequence,
                            "SMT " + ev.ContextId + " · PC " + ev.Pc + " · " + (ev.SlotClass ?? "unknown") +
                            " · " + (ev.RegisterWrite ?? "") + " · " + trace.Disposition + " · UNQUALIFIED");
                    }
                }
                scope = "Candidate retire observations only; comparison is not proof";
                break;
            }
            case "Diagnostics":
            {
                int i = 0;
                foreach (string diagnostic in workspace.Diagnostics)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Add("diagnostic:" + i++, diagnostic, "Imported diagnostic, not evidence");
                }
                scope = "Imported diagnostics (no UI-generated findings)";
                break;
            }
            default: throw new ArgumentOutOfRangeException(nameof(tab), "Unsupported UX13 view.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new Ux13Projection(revision, tab, partition, scope, total,
            producerTruncated || total > rows.Count, rows.AsReadOnly())
        {
            RelationDigest = relationDigest
        };
    }

    public static IReadOnlyList<Ux13Row> Filter(
        Ux13Projection source, string query, bool reverse, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        string needle = (query ?? "").Trim();
        if (needle.Length > 128) needle = needle[..128];
        needle = needle.ToUpperInvariant();
        List<Ux13Row> result = new List<Ux13Row>();
        foreach (Ux13Row row in source.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (needle.Length == 0 || row.SearchText.Contains(needle, StringComparison.Ordinal))
                result.Add(row);
        }
        if (reverse) result.Reverse(); // stable snapshot order; no artifact mutation
        return result.AsReadOnly();
    }

    private static string Limit(string? text) =>
        text is null ? "Unavailable" : WorkbenchPreview.Text(text, MaxCellChars);
}

internal sealed record Ux13Matches(
    long Revision, string Tab, int Partition, string Query, bool Reverse,
    IReadOnlyList<Ux13Row> Rows, string? RelationDigest = null);

/// <summary>Cancellation ownership for UI-only background work, separate from WorkbenchLoadGate.</summary>
internal sealed class Ux13RevisionGate : IDisposable
{
    private readonly object _sync = new();
    private CancellationTokenSource? _active;
    private long _sequence;
    private bool _disposed;

    public Ux13Ticket Begin(long revision)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _active?.Cancel();
            _active?.Dispose();
            _active = new CancellationTokenSource();
            return new Ux13Ticket(++_sequence, revision, _active.Token);
        }
    }

    public bool IsCurrent(Ux13Ticket ticket)
    {
        lock (_sync)
            return !_disposed && ticket.Sequence == _sequence &&
                !ticket.Token.IsCancellationRequested;
    }

    public void Cancel(Ux13Ticket ticket)
    {
        lock (_sync)
            if (!_disposed && ticket.Sequence == _sequence) _active?.Cancel();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            _active?.Cancel();
            _active?.Dispose();
            _active = null;
        }
    }
}

internal readonly record struct Ux13Ticket(long Sequence, long Revision, CancellationToken Token);

internal sealed record Ux13TabPreference(
    long Revision, string Tab, string Filter, bool Reverse, int Partition,
    int FirstVisibleIndex, string? FocusedKey, double ScrollOffset = 0);

/// <summary>
/// UI-session-only preferences; scoped by accepted snapshot revision and tab.
/// No persistent file writes or hardware authority. Reconcile clears old revisions.
/// </summary>
internal sealed class Ux13ViewStateStore
{
    private readonly Dictionary<string, Ux13TabPreference> _tabs = new(StringComparer.Ordinal);
    private long _revision = -1;

    public Ux13TabPreference Read(long revision, string tab)
    {
        if (_revision != revision)
        {
            _revision = revision;
            _tabs.Clear();
        }
        if (!_tabs.TryGetValue(tab, out Ux13TabPreference? saved))
            _tabs.Add(tab, saved = new(revision, tab, "", false, 0, 0, null));
        return saved;
    }

    public void Save(Ux13TabPreference state)
    {
        if (_revision == state.Revision && _tabs.ContainsKey(state.Tab))
            _tabs[state.Tab] = state with
            {
                FirstVisibleIndex = Math.Max(0, state.FirstVisibleIndex),
                ScrollOffset = double.IsFinite(state.ScrollOffset)
                    ? Math.Max(0, state.ScrollOffset) : 0
            };
    }
}

/// <summary>Headless assertions runnable from the WinUI Diagnostics action, not a GUI benchmark.</summary>
internal static class Ux13ProjectionSmoke
{
    public static string Run()
    {
        using Ux13RevisionGate gate = new Ux13RevisionGate();
        Ux13Ticket old = gate.Begin(4);
        Ux13Ticket newer = gate.Begin(5);
        if (gate.IsCurrent(old) || !gate.IsCurrent(newer))
            throw new InvalidOperationException("Stale revision gate failed.");
        foreach (int count in new[] { 10, 100, 884, 10_000 })
        {
            Ux13Row[] cases = Enumerable.Range(0, count)
                .Select(i => new Ux13Row("id:" + i, "Object " + i, "StructuralOnly", null))
                .ToArray();
            Ux13Projection probe = new Ux13Projection(5, "Architecture", 0, "Synthetic UI test only",
                cases.Length, false, cases);
            IReadOnlyList<Ux13Row> hit = Ux13Projection.Filter(probe, "Object " + (count - 1) + " StructuralOnly",
                false, CancellationToken.None);
            if (hit.Count != 1 || hit[0].Key != "id:" + (count - 1))
                throw new InvalidOperationException("UI search failed at size " + count);
        }
        Ux13Row[] rows = Enumerable.Range(0, 10_000)
            .Select(i => new Ux13Row("id:" + i, "Object " + i, "StructuralOnly", null))
            .ToArray();
        Ux13Projection index = new Ux13Projection(5, "Architecture", 0, "Synthetic UI test only",
            rows.Length, false, rows);
        Ux13ViewStateStore store = new Ux13ViewStateStore();
        store.Read(5, "Architecture");
        store.Save(new(5, "Architecture", "Object", true, 0, 884, "id:884"));
        if (store.Read(5, "Architecture").FirstVisibleIndex != 884 ||
            store.Read(6, "Architecture").FirstVisibleIndex != 0 ||
            store.Read(6, "Architecture").Filter != "")
            throw new InvalidOperationException("Snapshot-aware preferences failed.");
        if (Ux13Projection.Filter(index, "Object 884 StructuralOnly", true, CancellationToken.None)
            .First().Key != "id:884")
            throw new InvalidOperationException("Local order failed.");
        return "PASS (headless only): 10/100/884/10,000 rows, exact filters, stale revision, tab preferences; WinUI/visual tree NOT RUN";
    }
}
