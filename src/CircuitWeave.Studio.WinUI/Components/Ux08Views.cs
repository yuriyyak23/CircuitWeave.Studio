using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record Ux08OverviewProps(
    Ux08Snapshot? Data, StudioWorkspaceSession? Workspace, string? Warning,
    string? SelectedNodeId, Action<string> Select);

internal sealed class Ux08ProcessorOverview : Component<Ux08OverviewProps>
{
    public override Element Render()
    {
        (int page, Action<int> setPage) = UseState(0);
        Ux08Snapshot? data = Props.Data;
        if (data is null || Props.Workspace is null)
            return VStack(8, Subtitle("Processor Overview"),
                Body("No accepted CPU publication · NoData / NotRun."));
        const int pageSize = 80;
        int last = Math.Max(0, (data.Blocks.Count - 1) / pageSize);
        int current = Math.Clamp(page, 0, last);
        Ux08Block[] visible = data.Blocks.Skip(current * pageSize).Take(pageSize).ToArray();
        int modules = data.Blocks.Count(b => b.Kind == "Module");
        int instances = data.Blocks.Count(b => b.Kind == "Instance");
        int memory = data.Blocks.Count(b => b.Kind == "Memory");
        int ports = data.Blocks.Count(b => b.Kind is "InputPort" or "OutputPort");

        return VStack(9,
            Subtitle("Processor Overview · published structural metadata"),
            Body("Project: " + Props.Workspace.Project.ProjectId +
                 " · snapshot: " + data.SnapshotId),
            Body("STRUCTURAL ONLY / UNQUALIFIED · not a confirmed CPU datapath."),
            Props.Warning is null ? Body("Accepted read-only snapshot.") :
                Body("STALE previous capture: " + Props.Warning),
            HStack(10,
                Card(VStack(3, BodyStrong("Modules"), Title(modules.ToString()))),
                Card(VStack(3, BodyStrong("Instances"), Title(instances.ToString()))),
                Card(VStack(3, BodyStrong("Memory nodes"), Title(memory.ToString()))),
                Card(VStack(3, BodyStrong("Ports"), Title(ports.ToString())))),
            Body("Hierarchy follows only explicit Instantiates graph edges. ALU / Control " +
                 "functional taxonomy and interfaces beyond typed graph nodes: Unmapped; no name guessing."),
            Body("Registers/memory values and CPU state: Unknown / NotRun. No CPU probes published through StudioWorkspaceSession."),
            HStack(8,
                Button("Previous blocks", () => setPage(Math.Max(0, current - 1)))
                    .IsEnabled(current > 0).AutomationName("Previous processor blocks"),
                Button("Next blocks", () => setPage(Math.Min(last, current + 1)))
                    .IsEnabled(current < last).AutomationName("Next processor blocks"),
                Body($"Published nodes {Math.Min(data.Blocks.Count, current * pageSize + 1)}–" +
                     $"{Math.Min(data.Blocks.Count, (current + 1) * pageSize)} / {data.Blocks.Count}")),
            visible.Length == 0 ? Body("No published module or interface nodes.") :
                ListView<Ux08Block>(visible, block => block.Key, (block, _) =>
                    Button((block.NodeId == Props.SelectedNodeId ? "Selected · " : "") +
                           block.Kind + " · " + WorkbenchPreview.Text(block.Label, 120) +
                           (block.ParentId is null ? " · parent Unmapped" :
                               " · instantiated by " + WorkbenchPreview.Text(block.ParentId, 70)),
                        () => Props.Select(block.NodeId))
                        .IsEnabled(Props.Warning is null)
                        .AutomationName("Select published processor node " + block.NodeId))
                    .Height(310),
            Card(VStack(5,
                BodyStrong("SMT / Lane Matrix — NoData / NotRun"),
                Body("No validated cwstudio.cpu-probes/v1 artifact is exposed by this accepted " +
                     "workspace API. Retire slotClass is not a lane identity; no 4×8 matrix, " +
                     "occupied cycles or register values can be asserted."),
                Body("Fallback: the real published module/instance inventory above remains available."))));
    }
}

internal sealed record Ux08RetireProps(Ux08Snapshot? Data, string ComparisonSummary, string? Warning);

/// <summary>Native, finite-height, keyed Reactor lists. Search executes only on a user
/// action, off the dispatcher. UI selection cannot become cross-layer authority.</summary>
internal sealed class Ux08RetireExplorer : Component<Ux08RetireProps>
{
    private CancellationTokenSource? _searchCts;
    private long _searchGeneration;

    public override Element Render()
    {
        (string query, Action<string> setQuery) = UseState("");
        (int source, Action<int> setSource) = UseState(0);
        (int context, Action<int> setContext) = UseState(0);
        (int sort, Action<int> setSort) = UseState(0);
        (int mode, Action<int> setMode) = UseState(0);
        (bool unknownOnly, Action<bool> setUnknownOnly) = UseState(false);
        (Ux08Result? result, Action<Ux08Result?> setResult) = UseState<Ux08Result?>(null);
        (string? selectedKey, Action<string?> setSelectedKey) = UseState<string?>(null);
        (bool searching, Action<bool> setSearching) = UseState(false);
        (string? queryError, Action<string?> setQueryError) = UseState<string?>(null);

        UseEffect(() => () =>
        {
            Interlocked.Increment(ref _searchGeneration);
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            _searchCts = null;
        }, Array.Empty<object>());

        Ux08Snapshot? data = Props.Data;
        if (data is null || data.Rows.Count == 0)
            return VStack(10, Subtitle("Retire Events · NoData / NotRun"),
                Body("No validated candidate retire observations are present."),
                Body("Golden-vs-RTL independent comparison: NotRun."),
                Body(data is null ? "No accepted project data." :
                    $"Rejected invalid trace documents: {data.RejectedTraceCount}."));

        // The initial viewport is bounded. The explicit Apply action searches all
        // accepted rows off the UI thread, then returns at most 5,000 keyed rows.
        // Pre-indexed incomplete records include events beyond the initial 500 rows.
        Ux08Result view = mode == 2 && (result is null || !result.IncompleteOnly)
            ? new Ux08Result(data.IncompletePreview, data.IncompleteCount,
                data.IncompleteCount > data.IncompletePreview.Count || data.LimitReached,
                IncompleteOnly: true)
            : result ?? new Ux08Result(data.Rows.Take(500).ToArray(), data.Rows.Count,
                data.Rows.Count > 500 || data.LimitReached);
        string[] contexts = ["All contexts",
            ..data.ObservedContexts.Keys.OrderBy(id => id)
                .Select(id => "Context " + id)];
        string[] modes = ["Events table", "Trace-local cycle timeline", "Incomplete / unknown"];
        string[] sorts = ["Original evidence order", "Cycle ascending (view only)",
            "Sequence descending (view only)"];

        async Task ApplyAsync()
        {
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            Ux08Snapshot sourceSnapshot = data;
            CancellationTokenSource cts = new CancellationTokenSource();
            _searchCts = cts;
            long generation = Interlocked.Increment(ref _searchGeneration);
            int? ctx = context == 0 ? null :
                data.ObservedContexts.Keys.OrderBy(id => id).ElementAt(context - 1);
            string? selectedSource = source == 0 ? null : data.Sources[source];
            setQueryError(null);
            setSearching(true);
            try
            {
                Ux08Result filtered = await Task.Run(() =>
                    Ux08Projection.Query(sourceSnapshot, query, selectedSource, ctx,
                        unknownOnly || mode == 2, sort, cts.Token), cts.Token);
                if (!cts.IsCancellationRequested &&
                    generation == Interlocked.Read(ref _searchGeneration) &&
                    ReferenceEquals(sourceSnapshot, Props.Data))
                {
                    setResult(filtered);
                    setSelectedKey(null);
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
            catch (Exception)
            {
                if (generation == Interlocked.Read(ref _searchGeneration))
                    setQueryError("Filter failed; previous accepted rows remain unchanged.");
            }
            finally
            {
                if (generation == Interlocked.Read(ref _searchGeneration))
                    setSearching(false);
            }
        }

        // Sequence and cycle clocks are scoped to a single source document.
        // Comparing two candidate timelines requires a separately published correspondence.
        bool timelineReady = mode == 1 && source > 0 && result is not null &&
            string.Equals(result.AppliedSource, data.Sources[source], StringComparison.Ordinal);
        Ux08RetireRow[] shown = mode switch
        {
            1 when timelineReady => Ux08Projection.Timeline(view, data.Sources[source]).ToArray(),
            1 => [], // no mixed clock domains
            2 => view.Rows.Where(r => r.Incomplete).Take(1200).ToArray(),
            _ => view.Rows.ToArray()
        };
        Ux08RetireRow? selected = shown.FirstOrDefault(r => r.Key == selectedKey);
        string Label(Ux08RetireRow row) => mode == 1
            ? "● cycle " + row.Cycle + " · " + row.Source +
              " · SMT " + row.ContextId + " · seq " + row.Sequence
            : row.Source + " · original #" + row.OriginalIndex +
              " · seq " + row.Sequence + " · SMT " + row.ContextId +
              " · PC " + row.Pc + " · instruction " + row.Instruction +
              " · cycle " + (row.Cycle?.ToString() ?? "Unknown");

        return VStack(8,
            Subtitle("Retire Events · accepted candidate observations"),
            Body("Project/snapshot: " + WorkbenchPreview.Text(data.ProjectIdentity, 200) +
                 " / " + data.SnapshotId),
            Body("NOT RUN / UNQUALIFIED · candidate JSONL is not independent hardware evidence."),
            Props.Warning is null ? Body("Captured snapshot only — read-only.") :
                Body("STALE previous capture: " + Props.Warning),
            Body($"Records: {data.Rows.Count}; incomplete/unknown time or slot: {data.IncompleteCount}; " +
                 $"rejected source documents: {data.RejectedTraceCount}" +
                 (data.LimitReached ? "; IMPORT VIEW CAPPED — not complete coverage" : "")),
            Body("Observed context IDs (retire records, NOT SMT probe state): " +
                 (data.ObservedContexts.Count == 0 ? "none" :
                     string.Join(", ", data.ObservedContexts.OrderBy(kv => kv.Key).Take(16)
                         .Select(kv => kv.Key + "=" + kv.Value)) +
                     (data.ObservedContexts.Count > 16 ? " … (more in filter)" : ""))),
            Card(VStack(5,
                BodyStrong("Golden / RTL comparison — no proof promotion"),
                Body(WorkbenchPreview.Text(Props.ComparisonSummary, 500)),
                Body("This is a local candidate diagnostic, not an independent comparison verdict."),
                Body("Published first mismatch / checker / assumptions / scope: NotRun / Unavailable. " +
                     "Do not treat a locally aligned sequence or matching bytes as Verified."))),
            HStack(8,
                TextBox(query, setQuery, placeholderText: "PC, instruction bits or sequence")
                    .AutomationName("Filter retire events by PC, instruction or sequence")
                    .Width(270),
                Button(searching ? "Searching…" : "Apply filter",
                    () => _ = ApplyAsync()).IsEnabled(!searching)
                    .AutomationName("Apply retire filter off UI thread"),
                Button("Reset filter", () =>
                {
                    setQuery(""); setSource(0); setContext(0);
                    setSort(0); setUnknownOnly(false); setMode(0);
                    setResult(null); setSelectedKey(null); setQueryError(null);
                    _searchCts?.Cancel();
                    Interlocked.Increment(ref _searchGeneration);
                    setSearching(false);
                }).AutomationName("Reset retire filters")),
            HStack(8,
                ComboBox(data.Sources.ToArray(), Math.Clamp(source, 0, data.Sources.Count - 1),
                    setSource).Header("Source document").AutomationName("Retire source filter").Width(225),
                ComboBox(contexts, Math.Clamp(context, 0, contexts.Length - 1),
                    setContext).Header("Observed SMT context").AutomationName("Retire context filter").Width(180),
                ComboBox(sorts, sort, setSort).Header("View order").AutomationName("Retire order").Width(220)),
            HStack(8,
                ComboBox(modes, mode, index => { setMode(index); setSelectedKey(null); })
                    .Header("Retire view").AutomationName("Retire table or timeline").Width(240),
                Button(unknownOnly ? "Incomplete only: yes" : "Incomplete only: no",
                    () => setUnknownOnly(!unknownOnly))
                    .AutomationName("Toggle incomplete retire filter")),
            mode == 1 && !timelineReady
                ? Body("Timeline NoData: select one source document and Apply filter. " +
                       "Different candidate cycle domains must never be merged.")
                : Body("Time domain: document-local observed cycle only; no waveform time mapping."),
            mode == 2 && (result is null || !result.IncompleteOnly)
                ? Body("Incomplete preview includes unknown events beyond the initial 500 rows; " +
                       "Apply filter to constrain source, context or query.") : Body(""),
            queryError is null ? Body("Filter status: ready.") : Body(queryError),
            Body("Apply filter after changing options. Result: " + view.Matches +
                 " matches; " + shown.Length + " rows in this view" +
                 (view.Truncated ? " · bounded preview, refine filter for later rows" : "") +
                 (result is null && mode == 0 ? " · initial first 500 rows" : "")),
            // Explicit column semantics (sequence/SMT/PC/raw instruction/cycle):
            // a decoded opcode or absolute timestamp is not in the v1 contract.
            HStack(8,
                BodyStrong("Event").Width(76),
                BodyStrong("Source").Width(150),
                BodyStrong("Sequence").Width(82),
                BodyStrong("SMT").Width(56),
                BodyStrong("PC").Width(96),
                BodyStrong("Instruction bits").Width(114),
                BodyStrong("Cycle").Width(88)),
            shown.Length == 0 ? Body(mode == 1 && !timelineReady
                ? "Select one source and Apply filter; no cross-trace cycle ordering is inferred."
                : "No events for this view. Missing timing stays Unknown.") :
                ListView<Ux08RetireRow>(shown, row => row.Key, (row, _) =>
                    HStack(8,
                        Button(row.Key == selectedKey ? "Selected" : "Inspect",
                            () => setSelectedKey(row.Key))
                            .Width(76).AutomationName("Inspect retire record " + row.Key),
                        TextBlock(WorkbenchPreview.Text(row.Source, 32)).Width(150),
                        TextBlock(row.Sequence.ToString()).Width(82),
                        TextBlock(row.ContextId.ToString()).Width(56),
                        TextBlock(row.Pc).Width(96),
                        TextBlock(row.Instruction).Width(114),
                        TextBlock(row.Cycle?.ToString() ?? "Unknown").Width(88))
                        .AutomationName(Label(row)))
                    .Height(330),
            selected is null ? Body("Select a row to inspect the original event identity.") :
                Card(VStack(4,
                    BodyStrong("Selected observed event — not CPU state"),
                    Body("Identity: " + WorkbenchPreview.Text(selected.Key, 240)),
                    Body("Source: " + selected.Source + " · original row " + selected.OriginalIndex),
                    Body("Sequence " + selected.Sequence + " · context " + selected.ContextId +
                         " · cycle " + (selected.Cycle?.ToString() ?? "Unknown")),
                    Body("PC " + selected.Pc + " · instruction bits " + selected.Instruction +
                         " (decoded opcode unavailable)"),
                    Body("Slot: " + (string.IsNullOrWhiteSpace(selected.SlotClass) ?
                        "Unknown" : WorkbenchPreview.Text(selected.SlotClass, 100))),
                    Body("Published register write: " +
                         (string.IsNullOrWhiteSpace(selected.RegisterWrite) ? "Not supplied" :
                             WorkbenchPreview.Text(selected.RegisterWrite, 200))),
                    Body("Published memory effects: " +
                         (string.IsNullOrWhiteSpace(selected.MemoryEffects) ? "Not supplied" :
                             WorkbenchPreview.Text(selected.MemoryEffects, 200))),
                    Body("Trap: " + (string.IsNullOrWhiteSpace(selected.Trap) ? "Not supplied" :
                        WorkbenchPreview.Text(selected.Trap, 200))),
                    Body("Source / RTL jump: Unmapped — no exact retire-to-source/RTL relationship in current API."),
                    Body("Waveform sync: Blocked — no validated trace-cycle ↔ waveform-time correspondence."))),
            Body("Cycle timeline shows only recorded cycles, not real-time timestamps. " +
                 "No clock period or pipeline latency is inferred. Events without cycles " +
                 "remain inspectable through Incomplete / unknown; no hardware stepping is performed."));
    }
}
