using System.Globalization;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Waveforms;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml.Controls;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>
/// S06 stage-local subviews. This is not another workspace router or another
/// VCD renderer: the existing SimulationWorkspacePage owns waveform state.
/// </summary>
internal sealed class SimulationStagePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        (int selected, Action<int> setSelected) = UseState(0);
        return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
            VStack(3,
                TextBlock(Props.Session?.SelectedCSharpHlsRootId is { } root
                    ? "Root " + UiSafetyPolicy.Preview(root, 96) + " · functional simulation NotRun · root-specific trace binding unavailable"
                    : "Published traces · GTKWave opens a viewer only. Icarus simulation is limited to a pinned sample.")
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                HStack(8,
                Button(selected == 0 ? "● Waveforms" : "Waveforms", () => setSelected(0))
                    .AutomationName("Simulation waveform subview"),
                Button(selected == 1 ? "● Retire Explorer" : "Retire Explorer", () => setSelected(1))
                    .AutomationName("Simulation retire event subview"),
                Button(selected == 2 ? "● CPU Inspector" : "CPU Inspector", () => setSelected(2))
                    .AutomationName("Simulation published processor blocks subview")))
                .Padding(4).Grid(row: 0, column: 0),
            (selected switch
            {
                1 => Component<RetireWorkspacePage, SessionPageProps>(Props),
                2 => Component<CpuInspectorPage, SessionPageProps>(Props),
                _ => Component<SimulationWorkspacePage, SessionPageProps>(Props)
            }).Grid(row: 1, column: 0));
    }
}

internal sealed record RetirePrepared(
    StudioWorkspaceSession Session, long Revision, RetireObservationSnapshot Snapshot, object Epoch);
internal sealed record RetirePageBatch(
    StudioWorkspaceSession Session, long Revision, RetireObservationSnapshot Snapshot,
    RetireQuery Query, RetireQueryPage Page, object Epoch);

/// <summary>Independent candidate retire documents; never an RTL/Golden clock join.</summary>
internal sealed class RetireWorkspacePage : Component<SessionPageProps>
{
    private long _captureTicket;
    private long _queryTicket;
    private object? _captureEpoch;
    private object? _queryEpoch;

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        (RetirePrepared? prepared, Action<RetirePrepared?> setPrepared) = UseState<RetirePrepared?>(null);
        (RetirePageBatch? queried, Action<RetirePageBatch?> setQueried) = UseState<RetirePageBatch?>(null);
        (string term, Action<string> setTerm) = UseState("");
        (int source, Action<int> setSource) = UseState(0);
        (int document, Action<int> setDocument) = UseState(0);
        (string context, Action<string> setContext) = UseState("");
        (int mode, Action<int> setMode) = UseState(0);
        (bool incomplete, Action<bool> setIncomplete) = UseState(false);
        (int page, Action<int> setPage) = UseState(0);
        ((RetireObservationSnapshot? Snapshot, int? TraceOrdinal) reverse,
            Action<(RetireObservationSnapshot?, int?)> setReverse) =
            UseState<(RetireObservationSnapshot?, int?)>((null, null));
        ((RetireObservationSnapshot? Snapshot, int? TraceOrdinal, string Text) exact,
            Action<(RetireObservationSnapshot?, int?, string)> setExact) =
            UseState<(RetireObservationSnapshot?, int?, string)>((null, null, ""));
        ((object? Epoch, string? Key) selection, Action<(object?, string?)> setSelection) =
            UseState<(object?, string?)>((null, null));
        void ClearSelection() => setSelection((null, null));
        object captureEpoch = _captureEpoch = UseMemo(() => new object(),
            new object?[] { new RetireViewKey(session, revision, Props.Stale) });

        UseEffect(() =>
        {
            RetireWorkLease stop = new();
            CancellationToken token = stop.Token;
            long ticket = Interlocked.Increment(ref _captureTicket);
            setPrepared(null);
            setQueried(null);
            ClearSelection();
            setTerm("");
            setSource(0);
            setDocument(0);
            setContext("");
            setMode(0);
            setIncomplete(false);
            setPage(0);
            setReverse((null, null));
            setExact((null, null, ""));
            if (session is not null && !Props.Stale)
            {
                _ = Task.Run(() =>
                {
                    RetireObservationSnapshot captured;
                    try { captured = RetireObservationProjection.Capture(
                        session.Graph, session.RetireTraces, token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                    finally { stop.Dispose(); }
                    if (token.IsCancellationRequested) return;
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (ticket == Interlocked.Read(ref _captureTicket) && ReferenceEquals(captureEpoch, _captureEpoch) &&
                            RetireObservationProjection.CanCommit(
                                new(session, revision), new(Props.Session, Props.Revision),
                                token.IsCancellationRequested, Props.Stale))
                            setPrepared(new RetirePrepared(session, revision, captured, captureEpoch));
                    });
                });
            }
            else stop.Dispose();
            return () => { Interlocked.Increment(ref _captureTicket); stop.Cancel(); };
        }, new object?[] { captureEpoch });

        RetireObservationSnapshot? snapshot =
            prepared is not null && session is not null && !Props.Stale &&
            ReferenceEquals(prepared.Session, session) && prepared.Revision == revision &&
            ReferenceEquals(prepared.Epoch, captureEpoch)
                ? prepared.Snapshot : null;
        string? sourceKind = source switch { 1 => "golden", 2 => "rtl", _ => null };
        IReadOnlyList<RetireDocumentView> sourceDocuments = RetireObservationProjection.DocumentsForSource(snapshot, sourceKind);
        bool documentValid = document == 0 || (document > 0 && document <= sourceDocuments.Count);
        int? traceOrdinal = document > 0 && documentValid ? sourceDocuments[document - 1].Ordinal : null;
        bool contextValid = RetireObservationProjection.TryContext(context, out int? contextId);
        bool canReverse = mode == 0 && traceOrdinal.HasValue;
        bool newestFirst = canReverse && ReferenceEquals(reverse.Snapshot, snapshot) &&
            reverse.TraceOrdinal == traceOrdinal;
        string sequenceText = canReverse && ReferenceEquals(exact.Snapshot, snapshot) &&
            exact.TraceOrdinal == traceOrdinal ? exact.Text : "";
        long sequence = 0;
        bool parsedSequence = sequenceText.Length is > 0 and <= 19 &&
            sequenceText.All(char.IsAsciiDigit) &&
            long.TryParse(sequenceText, NumberStyles.None, CultureInfo.InvariantCulture, out sequence);
        bool sequenceValid = sequenceText.Length == 0 || parsedSequence;
        RetireQuery filter = new(sourceKind, traceOrdinal, contextId, term,
            mode == 1, incomplete, page, newestFirst, parsedSequence ? sequence : null);

        bool filterValid = documentValid && contextValid && sequenceValid;
        object queryEpoch = _queryEpoch = UseMemo(() => new object(),
            new object?[] { captureEpoch, new RetireViewKey(snapshot, revision, !filterValid || Props.Stale, filter) });
        UseEffect(() =>
        {
            RetireWorkLease stop = new();
            CancellationToken token = stop.Token;
            long ticket = Interlocked.Increment(ref _queryTicket);
            setQueried(null);
            ClearSelection();
            if (session is not null && snapshot is not null && !Props.Stale && filterValid)
            {
                _ = Task.Run(() =>
                {
                    RetireQueryPage result;
                    try { result = RetireObservationProjection.Query(snapshot, filter, token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                    finally { stop.Dispose(); }
                    if (token.IsCancellationRequested) return;
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (ticket == Interlocked.Read(ref _queryTicket) &&
                            ReferenceEquals(captureEpoch, _captureEpoch) && ReferenceEquals(queryEpoch, _queryEpoch) &&
                            RetireObservationProjection.CanCommit(
                                new(session, revision), new(Props.Session, Props.Revision),
                                token.IsCancellationRequested, Props.Stale))
                            setQueried(new RetirePageBatch(session, revision, snapshot, filter, result, queryEpoch));
                    });
                });
            }
            else stop.Dispose();
            return () => { Interlocked.Increment(ref _queryTicket); stop.Cancel(); };
        }, new object?[] { queryEpoch });

        RetireQueryPage? result = filterValid && queried is not null && snapshot is not null &&
            ReferenceEquals(queried.Session, session) && queried.Revision == revision &&
            ReferenceEquals(queried.Snapshot, snapshot) && queried.Query == filter && !Props.Stale &&
            ReferenceEquals(queried.Epoch, queryEpoch)
                ? queried.Page : null;
        RetireObservedRow? selected = ReferenceEquals(selection.Epoch, queryEpoch)
            ? result?.Rows.FirstOrDefault(row => row.Key == selection.Key) : null;
        bool CurrentQuery() => ReferenceEquals(queryEpoch, _queryEpoch) &&
            ReferenceEquals(captureEpoch, _captureEpoch) &&
            RetireObservationProjection.CanCommit(new(session, revision), new(Props.Session, Props.Revision), false, Props.Stale);
        int golden = snapshot?.Documents.Where(d => d.SourceKind == "golden").Sum(d => d.EventCount) ?? 0;
        int rtl = snapshot?.Documents.Where(d => d.SourceKind == "rtl").Sum(d => d.EventCount) ?? 0;
        string[] documents = snapshot is null ? ["All accepted documents"] :
            ["All accepted documents", ..sourceDocuments.Select(d =>
                d.SourceKind + " · document #" + (d.Ordinal + 1) + " (" + d.EventCount + " events)")];

        if (session is null)
            return VStack(6,
                WorkspaceChrome.Header("Retire Explorer", "No accepted publication", false),
                WorkspaceChrome.Empty("No project", "Open a validated studio.project.json through File > Open."));
        if (Props.Stale)
            return VStack(6,
                WorkspaceChrome.Header("Retire Explorer", "Old snapshot / NotAvailable", true),
                WorkspaceChrome.Empty("Stale capture", "Refresh the accepted publication. Selection and filters are not transferable."));
        if (snapshot is null)
            return VStack(6,
                WorkspaceChrome.Header("Retire Explorer", "Preparing accepted observations", false),
                TextBlock("Preparing bounded in-memory candidate projection; no simulator or viewer launches."));

        return VStack(7,
            WorkspaceChrome.Header("Retire Explorer", "Read-only candidate events / not independent evidence", false),
            TextBlock("Project: " + UiSafetyPolicy.Preview(session.Project.ProjectId, 80) +
                " · revision " + revision + " · HWIR snapshot " +
                UiSafetyPolicy.Preview(snapshot.GraphSnapshotId, 80)).FontSize(12),
            TextBlock("Golden: " + golden + " events · RTL: " + rtl +
                " events · " + snapshot.RejectedDocuments + " refused documents" +
                (snapshot.EventsCapped ? " · bounded capture incomplete" : "")),
            TextBlock("Comparison: two separate candidate sequences, Unqualified / NotRun. " +
                "No published clock/timebase, retire-to-VCD relation, or qualified Golden/RTL correspondence. " +
                "First mismatch, cycle alignment and waveform jump: Blocked.")
                .FontSize(12).Opacity(0.8),
            ScrollView(HStack(8,
                TextBox(term, value => { setTerm(value[..Math.Min(value.Length, 65)]); setPage(0); },
                    placeholderText: "PC / instruction / sequence (max 64)")
                    .Width(280).AutomationName("Filter raw retire PC, instruction or sequence"),
                ComboBox(new[] { "All source kinds", "golden", "rtl" }, source,
                    value => { setSource(value); setDocument(0); setPage(0); setReverse((null, null)); setExact((null, null, "")); })
                    .Header("Source kind").Width(146).AutomationName("Retire source kind"),
                ComboBox(documents, documentValid ? document : -1,
                    value => { setDocument(value); setPage(0); setReverse((null, null)); setExact((null, null, "")); })
                    .Header("Document").Width(250).AutomationName("Trace-local document")))
                .ContentOrientation(ScrollingContentOrientation.Horizontal).HorizontalScrollMode(ScrollingScrollMode.Enabled),
            ScrollView(HStack(8,
                TextBox(context, value => { setContext(value[..Math.Min(value.Length, 5)]); setPage(0); },
                    placeholderText: "Observed context ID")
                    .Width(165).AutomationName("Filter observed retire context (not lane ID)"),
                ComboBox(new[] { "Event table", "Trace-local cycles" }, mode,
                    value => { setMode(value); setPage(0); setReverse((null, null)); setExact((null, null, "")); })
                    .Header("View").Width(195).AutomationName("Retire table or local timeline"),
                Button(incomplete ? "Incomplete only ✓" : "Include incomplete",
                    () => { setIncomplete(!incomplete); setPage(0); })
                    .AutomationName("Toggle missing cycle or slot class filter"),
                canReverse ? Button(newestFirst ? "Sequence ↓" : "Sequence ↑", () =>
                    {
                        setReverse(newestFirst ? (null, null) : (snapshot, traceOrdinal));
                        setPage(0);
                    }).AutomationName(newestFirst ? "Sort by increasing trace-local sequence" :
                        "Sort by decreasing trace-local sequence") : Empty()))
                .ContentOrientation(ScrollingContentOrientation.Horizontal).HorizontalScrollMode(ScrollingScrollMode.Enabled),
            canReverse ? TextBox(sequenceText, value =>
                {
                    if (RetireObservationProjection.CanCommit(new(session, revision),
                        new(Props.Session, Props.Revision), cancelled: false, stale: Props.Stale))
                    {
                        setExact((snapshot, traceOrdinal, value[..Math.Min(value.Length, 20)]));
                        setPage(0);
                    }
                }, placeholderText: "Exact decimal sequence")
                .Width(220).AutomationName("Find exact sequence in selected retire document") : Empty(),
            !documentValid
                ? TextBlock("Blocked: select a document in the current source inventory.").FontSize(12)
                : !contextValid
                ? TextBlock("Blocked: context ID must be 0–1023 or empty.").FontSize(12)
                : !sequenceValid
                    ? TextBlock("Blocked: enter a nonnegative decimal sequence.").FontSize(12)
                : mode == 1
                    ? TextBlock("Timeline uses only observed cycle values in ONE selected document. " +
                        "Missing cycle remains Unknown in the event table; clock frequency and phase are NotAvailable.")
                        .FontSize(12)
                    : TextBlock("Sequence is source-document-local; context ID is NOT a typed lane. Missing cycle = Unknown.")
                        .FontSize(12),
            !filterValid ? Empty() :
            result?.Blocked is not null
                ? WorkspaceChrome.Empty("Filter blocked", result.Blocked)
                : result is null
                    ? TextBlock("Applying bounded filter to captured observations…").FontSize(12)
                    : VStack(5,
                        TextBlock("Matching candidate records " + result.Matches +
                            " · page " + (page + 1) +
                            (result.HasMore ? " · more pages" : "")).FontSize(12),
                        HStack(8,
                            TextBlock("SOURCE").Width(120).Bold(),
                            TextBlock("SEQ").Width(78).Bold(),
                            TextBlock("CONTEXT").Width(78).Bold(),
                            TextBlock("PC").Width(130).Bold(),
                            TextBlock("INSTRUCTION").Width(135).Bold(),
                            TextBlock("CYCLE").Width(100).Bold()),
                        ForEach(result.Rows, row =>
                            Button(HStack(8,
                                TextBlock(row.SourceKind + " #" + (row.TraceOrdinal + 1))
                                    .Width(120),
                                TextBlock(row.Sequence.ToString()).Width(78),
                                TextBlock(row.ContextId.ToString()).Width(78),
                                TextBlock(row.Pc).Width(130),
                                TextBlock(row.Instruction).Width(135),
                                TextBlock(row.Cycle?.ToString() ?? "Unknown").Width(100)),
                                () => { if (CurrentQuery()) setSelection((queryEpoch, row.Key)); })
                                .AutomationName("Inspect retire " + row.SourceKind + " document " +
                                    (row.TraceOrdinal + 1) + " event " + row.EventOrdinal)
                                .WithKey(row.Key)),
                        HStack(8,
                            Button("Previous", () => { if (CurrentQuery()) { setPage(Math.Max(0, page - 1)); ClearSelection(); } })
                                .IsEnabled(page > 0).AutomationName("Previous bounded retire page"),
                            Button("Next", () => { if (CurrentQuery()) { setPage(page + 1); ClearSelection(); } })
                                .IsEnabled(result.HasMore).AutomationName("Next bounded retire page")),
                        selected is null
                            ? TextBlock("Choose an observed event for original fields and exact document-local index.")
                            : Border(VStack(4,
                                TextBlock("Selected candidate observation · " + selected.Key).Bold(),
                                TextBlock(selected.SourceKind + " document #" +
                                    (selected.TraceOrdinal + 1) + " · original event #" + selected.EventOrdinal),
                                TextBlock("Sequence " + selected.Sequence + " · context " +
                                    selected.ContextId + " · cycle " + (selected.Cycle?.ToString() ?? "Unknown")),
                                TextBlock("PC " + selected.Pc + " · raw instruction " + selected.Instruction),
                                TextBlock("slotClass: " + UiSafetyPolicy.Preview(selected.SlotClass, 160) +
                                    " (not a lane identity)"),
                                TextBlock("Register: " + UiSafetyPolicy.Preview(selected.RegisterWrite, 200)),
                                TextBlock("Memory: " + UiSafetyPolicy.Preview(selected.MemoryEffects, 200)),
                                TextBlock("Trap: " + UiSafetyPolicy.Preview(selected.Trap, 200)),
                                TextBlock("Artifact/SHA and retire↔VCD mapping: Unmapped in this API; no jump."))
                                .Padding(8)).Background(Theme.CardBackground)),
            snapshot.Documents.Count == 0
                ? WorkspaceChrome.Empty("No candidate retire documents",
                    "No validated cwstudio.retire-trace/v1 events in this accepted capture. Simulation NotRun/Unknown.")
                : TextBlock("A candidate trace is not independently verified; no CPU simulation is started.")
                    .FontSize(11).Opacity(0.75));
    }
}

/// <summary>Published structural HWIR only; absent typed CPU probes stay absent.</summary>
internal sealed class CpuInspectorPage : Component<SessionPageProps>
{
    private long _ticket;
    private object? _epoch;

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        (RetirePrepared? prepared, Action<RetirePrepared?> setPrepared) = UseState<RetirePrepared?>(null);
        (int page, Action<int> setPage) = UseState(0);
        (string? nodeId, Action<string?> setNodeId) = UseState<string?>(null);
        object epoch = _epoch = UseMemo(() => new object(),
            new object?[] { new RetireViewKey(session, revision, Props.Stale) });
        UseEffect(() =>
        {
            RetireWorkLease stop = new();
            CancellationToken token = stop.Token;
            long ticket = Interlocked.Increment(ref _ticket);
            setPrepared(null);
            setPage(0);
            setNodeId(null);
            if (session is not null && !Props.Stale)
            {
                _ = Task.Run(() =>
                {
                    RetireObservationSnapshot captured;
                    try { captured = RetireObservationProjection.Capture(
                        session.Graph, null, token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                    finally { stop.Dispose(); }
                    if (token.IsCancellationRequested) return;
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (ticket == Interlocked.Read(ref _ticket) && ReferenceEquals(epoch, _epoch) &&
                            RetireObservationProjection.CanCommit(
                                new(session, revision), new(Props.Session, Props.Revision),
                                token.IsCancellationRequested, Props.Stale))
                            setPrepared(new(session, revision, captured, epoch));
                    });
                });
            }
            else stop.Dispose();
            return () => { Interlocked.Increment(ref _ticket); stop.Cancel(); };
        }, new object?[] { epoch });

        RetireObservationSnapshot? data = prepared is not null && !Props.Stale &&
            ReferenceEquals(prepared.Session, session) && prepared.Revision == revision &&
            ReferenceEquals(prepared.Epoch, epoch)
                ? prepared.Snapshot : null;
        if (session is null || Props.Stale)
            return VStack(6, WorkspaceChrome.Header("CPU Inspector", "NotAvailable", Props.Stale),
                WorkspaceChrome.Empty(session is null ? "No project" : "Stale project",
                    "Open or refresh an admitted studio.project.json."));
        if (data is null)
            return VStack(6, WorkspaceChrome.Header("CPU Inspector", "Preparing structural HWIR", false),
                TextBlock("Preparing read-only block inventory."));
        const int pageSize = 32;
        int last = Math.Max(0, (data.CpuBlocks.Count - 1) / pageSize);
        int shownPage = Math.Clamp(page, 0, last);
        CpuPublishedBlock? selected = data.CpuBlocks.FirstOrDefault(b => b.Id == nodeId);
        return VStack(7,
            WorkspaceChrome.Header("CPU Inspector", "Published HWIR structure only / Unqualified", false),
            TextBlock("Graph snapshot " + UiSafetyPolicy.Preview(data.GraphSnapshotId, 90) +
                " · " + data.CpuBlocks.Count + " unique structural nodes" +
                (data.BlocksCapped ? " · bounded inventory incomplete" : "")),
            TextBlock("No published typed per-SMT/per-lane probe schema, CPU register values, " +
                "cycle-to-clock association or datapath qualification: NotAvailable / NotRun. " +
                "Retire contextId and slotClass are NOT lane IDs. No artificial 4×8 matrix.")
                .FontSize(12),
            HStack(8,
                Button("Previous blocks", () => setPage(Math.Max(0, shownPage - 1)))
                    .IsEnabled(shownPage > 0),
                Button("Next blocks", () => setPage(Math.Min(last, shownPage + 1)))
                    .IsEnabled(shownPage < last),
                TextBlock("Page " + (shownPage + 1) + " / " + (last + 1))),
            ForEach(data.CpuBlocks.Skip(shownPage * pageSize).Take(pageSize), block =>
                Button(block.Kind + " · " + UiSafetyPolicy.Preview(block.Name, 100),
                    () => { if (ReferenceEquals(epoch, _epoch) && !Props.Stale &&
                        ReferenceEquals(Props.Session, session) && Props.Revision == revision) setNodeId(block.Id); })
                    .AutomationName("Inspect exact published HWIR node " +
                        UiSafetyPolicy.Preview(block.Id, 100))
                    .WithKey(block.Id)),
            selected is null
                ? TextBlock("Select an exact graph node for read-only structural identity.")
                : Border(VStack(5,
                    TextBlock("Selected published node").Bold(),
                    TextBlock("ID " + UiSafetyPolicy.Preview(selected.Id, 220)),
                    TextBlock("Kind " + selected.Kind + " · name " +
                        UiSafetyPolicy.Preview(selected.Name, 160)),
                    TextBlock("CPU probe/typed lane relation: Unmapped; no CPU state inferred."))
                    .Padding(8)).Background(Theme.CardBackground));
    }
}
