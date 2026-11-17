using System.Globalization;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.WinUI.Components;

// UI-only snapshot projection: neither the graph nor candidate observations constitute CPU proof.
internal sealed record Ux08Block(string Key, string NodeId, string Label, string Kind, string? ParentId);
internal sealed record Ux08RetireRow(
    string Key, string Source, int TraceIndex, int OriginalIndex, long Sequence,
    long? Cycle, int ContextId, string Pc, string Instruction, string? SlotClass,
    string? RegisterWrite, string? MemoryEffects, string? Trap)
{
    // Missing time or slot metadata is unknown, never a synthetic zero-cycle/lane.
    public bool Incomplete => Cycle is null || string.IsNullOrWhiteSpace(SlotClass);
}

internal sealed record Ux08Snapshot(
    string ProjectIdentity, string SnapshotId, IReadOnlyList<Ux08Block> Blocks,
    IReadOnlyList<Ux08RetireRow> Rows, IReadOnlyList<string> Sources,
    IReadOnlyDictionary<int, int> ObservedContexts, int IncompleteCount,
    int RejectedTraceCount, bool LimitReached,
    IReadOnlyList<Ux08RetireRow> IncompletePreview);

internal sealed record Ux08Result(IReadOnlyList<Ux08RetireRow> Rows, int Matches, bool Truncated,
    string? AppliedSource = null, bool IncompleteOnly = false);

/// <summary>
/// CPU/retire presentation input built off the dispatcher only after WorkbenchLoadGate
/// admits a StudioWorkspaceSession. No filesystem, parsing, simulation or tool invocation.
/// </summary>
internal static class Ux08Projection
{
    private const int MaxTraces = 8;
    private const int MaxRows = 200_000;
    public const int MaxVisibleRows = 5_000;

    public static Ux08Snapshot Build(StudioWorkspaceSession workspace, long revision,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        StudioGraphSnapshot graph = workspace.Graph;
        // Ambiguous repeated IDs cannot establish an exact hierarchy or selectable node.
        // Projection mistakes must not make an otherwise accepted publication unloadable.
        Dictionary<string, StudioGraphNode> names = graph.Nodes.Where(n => n is not null && !string.IsNullOrWhiteSpace(n.Id))
            .GroupBy(n => n.Id, StringComparer.Ordinal)
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
        Dictionary<string, string?> parents = graph.Edges.Where(e => e is not null &&
            e.Kind == StudioGraphEdgeKind.Instantiates &&
            !string.IsNullOrWhiteSpace(e.FromId) && !string.IsNullOrWhiteSpace(e.ToId) &&
            names.ContainsKey(e.FromId) && names.ContainsKey(e.ToId))
            .GroupBy(e => e.ToId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key,
                g => g.Select(e => e.FromId).Distinct(StringComparer.Ordinal).Count() == 1
                    ? g.First().FromId : null, StringComparer.Ordinal);

        List<Ux08Block> blocks = new List<Ux08Block>();
        foreach (StudioGraphNode? node in graph.Nodes)
        {
            token.ThrowIfCancellationRequested();
            if (node is null || string.IsNullOrWhiteSpace(node.Id) || !names.ContainsKey(node.Id))
                continue; // missing/ambiguous source identity
            if (node.Kind is StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance or
                StudioGraphNodeKind.Memory or StudioGraphNodeKind.IpBlock or
                StudioGraphNodeKind.Operation or StudioGraphNodeKind.InputPort or
                StudioGraphNodeKind.OutputPort or StudioGraphNodeKind.Channel)
            {
                parents.TryGetValue(node.Id, out string? parent);
                blocks.Add(new(node.Id, node.Id, node.DisplayName, node.Kind.ToString(), parent));
            }
        }

        List<Ux08RetireRow> rows = new List<Ux08RetireRow>();
        List<string> sources = new List<string> { "All source documents" };
        int rejected = 0;
        bool capped = false;
        IReadOnlyList<StudioRetireTraceDocument> traces = workspace.RetireTraces ?? [];
        for (int i = 0; i < traces.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (i >= MaxTraces) { capped = true; break; }
            StudioRetireTraceDocument? trace = traces[i];
            if (trace is null || trace.SchemaVersion != StudioCandidateRetireTraceReader.Schema ||
                trace.SourceKind is not ("golden" or "rtl") ||
                trace.Disposition != "candidateUnqualified" ||
                trace.Events is null || trace.Events.Count > 100_000 ||
                !ValidEvents(trace.Events, token))
            {
                rejected++;
                continue;
            }

            string origin = trace.SourceKind + " · document " + (i + 1).ToString(CultureInfo.InvariantCulture);
            sources.Add(origin);
            for (int index = 0; index < trace.Events.Count; index++)
            {
                if ((index & 1023) == 0) token.ThrowIfCancellationRequested();
                if (rows.Count == MaxRows) { capped = true; break; }
                StudioRetireEvent ev = trace.Events[index];
                string key = workspace.Project.ProjectId + "|" + graph.SnapshotId + "|" +
                    revision.ToString(CultureInfo.InvariantCulture) + "|" + i + "|" +
                    index + "|" + ev.Sequence.ToString(CultureInfo.InvariantCulture);
                rows.Add(new(key, origin, i, index, ev.Sequence, ev.Cycle,
                    ev.ContextId, ev.Pc, ev.Instruction, ev.SlotClass,
                    ev.RegisterWrite, ev.MemoryEffects, ev.Trap));
            }
            if (capped) break;
        }

        return new(workspace.ProjectPath + "|" + workspace.Project.ProjectId + "|" + revision,
            graph.SnapshotId, blocks, rows, sources,
            rows.GroupBy(row => row.ContextId).ToDictionary(g => g.Key, g => g.Count()),
            rows.Count(row => row.Incomplete), rejected, capped,
            rows.Where(row => row.Incomplete).Take(1200).ToArray());
    }

    private static bool ValidEvents(IReadOnlyList<StudioRetireEvent> events, CancellationToken token)
    {
        long previous = -1;
        foreach (StudioRetireEvent? ev in events)
        {
            token.ThrowIfCancellationRequested();
            if (ev is null || ev.Sequence <= previous || ev.Sequence < 0 ||
                ev.Cycle is < 0 || ev.ContextId is < 0 or > 1023 ||
                !CanonicalUInt64(ev.Pc) || !CanonicalUInt64(ev.Instruction) ||
                ev.SlotClass is null || ev.RegisterWrite is null ||
                ev.MemoryEffects is null || ev.Trap is null ||
                ev.SlotClass.Length > 4096 || ev.RegisterWrite.Length > 4096 ||
                ev.MemoryEffects.Length > 4096 || ev.Trap.Length > 4096)
                return false;
            previous = ev.Sequence;
        }
        return true;
    }

    private static bool CanonicalUInt64(string? value) =>
        value is { Length: >= 3 and <= 18 } &&
        value.StartsWith("0x", StringComparison.Ordinal) &&
        ulong.TryParse(value.AsSpan(2), NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out ulong number) &&
        value == "0x" + number.ToString("x", CultureInfo.InvariantCulture);

    /// <summary>Cycle order is meaningful only within the selected trace document.
    /// Never align Golden and RTL candidates or extrapolate into VCD time here.</summary>
    public static IReadOnlyList<Ux08RetireRow> Timeline(Ux08Result query,
        string? selectedSource, int limit = 1200)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (selectedSource is null ||
            !string.Equals(query.AppliedSource, selectedSource, StringComparison.Ordinal))
            return [];
        return query.Rows.Where(row => row.Cycle.HasValue &&
                string.Equals(row.Source, selectedSource, StringComparison.Ordinal))
            .OrderBy(row => row.Cycle).ThenBy(row => row.OriginalIndex)
            .Take(Math.Clamp(limit, 1, 1200)).ToArray();
    }

    /// <summary>Searches original accepted rows without changing their order or content.
    /// Sorting is an explicitly selected UI view, not a rewrite of evidence.</summary>
    public static Ux08Result Query(Ux08Snapshot snapshot, string? search, string? source,
        int? context, bool incompleteOnly, int sort, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string q = (search ?? "").Trim();
        if (q.Length > 64) q = q[..64];
        IEnumerable<Ux08RetireRow> filtered = snapshot.Rows.Where(row =>
            (source is null || row.Source == source) &&
            (context is null || row.ContextId == context) &&
            (!incompleteOnly || row.Incomplete) &&
            (q.Length == 0 || row.Pc.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                row.Instruction.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                row.Sequence.ToString(CultureInfo.InvariantCulture).Contains(q, StringComparison.OrdinalIgnoreCase)));
        // Operate on bounded accepted data, and keep each original index visible in sorted views.
        Ux08RetireRow[] matches = filtered.ToArray();
        token.ThrowIfCancellationRequested();
        IEnumerable<Ux08RetireRow> ordered = sort switch
        {
            1 => matches.OrderBy(row => row.Cycle ?? long.MaxValue)
                .ThenBy(row => row.TraceIndex).ThenBy(row => row.OriginalIndex),
            2 => matches.OrderByDescending(row => row.Sequence)
                .ThenBy(row => row.TraceIndex).ThenBy(row => row.OriginalIndex),
            _ => matches
        };
        return new(ordered.Take(MaxVisibleRows).ToArray(), matches.Length,
            matches.Length > MaxVisibleRows || snapshot.LimitReached, source, incompleteOnly);
    }
}
