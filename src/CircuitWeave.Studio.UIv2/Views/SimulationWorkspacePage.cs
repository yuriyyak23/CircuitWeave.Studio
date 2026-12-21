using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Waveforms;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.WaveformViewers;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>
/// Read-only timing canvas from an accepted StudioWorkspaceSession.
/// Never starts a simulator/viewer and never upgrades a VCD observation to proof.
/// </summary>
internal sealed class SimulationWorkspacePage : Component<SessionPageProps>
{
    private const double SignalBrowserHeight = 420;
    private CancellationTokenSource? _indexOperation;
    private SimulationQueryScope? _exactPageScope;
    private SimulationQueryScope? _exactPageRequestScope;
    private ClockIndexedQuery? _clockQuery;
    private ClockIndexedQuery? _clockRequestScope;
    private CancellationTokenSource? _probeOperation;
    private CancellationTokenSource? _edgeOperation;
    private SimulationQueryScope? _cursorScope;
    private SimulationQueryScope? _cursorRequestScope;
    private long _viewportTicket;
    private long _browserTicket;
    private readonly WaveformExportGate _exportGate = new();
    private bool _exportMounted;
    private CancellationTokenSource? _gtkWaveOperation;
    private GtkWaveUiScope? _gtkWaveScope;
    private GtkWaveUiScope? _gtkWaveSelectionScope;
    private GtkWavePreviewSelection? _gtkWaveActiveSelection;
    private sealed record Prepared(StudioWorkspaceSession Session, long Revision,
        WaveformPreviewIndex Index, WaveformSignalHierarchy Hierarchy);
    private const int SignalColumnWidth = 225;
    private const int TrackHeight = 36;

    private sealed record IndexedViewport(StudioWorkspaceSession Session, long Revision,
        PinnedVcdIndex Index, WaveformTickWindow Window, string[] SignalNames,
        IReadOnlyList<WaveformIndexedRow> Rows);
    private sealed record ExactPage(SimulationQueryScope Scope, VcdRangePage Page);
    private sealed record SignalBrowserPage(StudioWorkspaceSession Session, long Revision,
        StudioSignalCatalog Catalog, string Scope, string Query, int Page,
        WaveformSignalSearchPage Results, string? Error = null);
    private sealed record ExactProbe(SimulationQueryScope Scope, VcdIndexedCarryIn Observation);
    private sealed record ExactClockRead(ClockIndexedQuery Scope, ClockEdgeSnapshot? Snapshot, string? Error);

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        StudioVcdTimeline? timeline = session?.Timeline;
        (bool compactViewport, Action<bool> setCompactViewport) = UseState(false);
        (Prepared? prepared, Action<Prepared?> setPrepared) = UseState<Prepared?>(null);
        (string? error, Action<string?> setError) = UseState<string?>(null);
        (string query, Action<string> setQuery) = UseState("");
        (int signalPage, Action<int> setSignalPage) = UseState(0);
        (int scopePage, Action<int> setScopePage) = UseState(0);
        (int pinnedPage, Action<int> setPinnedPage) = UseState(0);
        (string scope, Action<string> setScope) = UseState("");
        // null = initial eight; [] = intentionally unpinned all signals.
        (IReadOnlyList<string>? pinned, Action<IReadOnlyList<string>?> setPinned) =
            UseState<IReadOnlyList<string>?>(null);
        (string? selected, Action<string?> setSelected) = UseState<string?>(null);
        (PreviewClockSelection? clockSelection, Action<PreviewClockSelection?> setClockSelection) =
            UseState<PreviewClockSelection?>(null);
        (bool showClockSamples, Action<bool> setShowClockSamples) = UseState(false);
        (ExactClockRead? exactClockRead, Action<ExactClockRead?> setExactClockRead) =
            UseState<ExactClockRead?>(null);
        (WaveformTickWindow window, Action<WaveformTickWindow> setWindow) =
            UseState(new WaveformTickWindow(0, 0));
        (ulong cursor, Action<ulong> setCursor) = UseState(0UL);
        (ulong? markerA, Action<ulong?> setMarkerA) = UseState<ulong?>(null);
        (ulong? markerB, Action<ulong?> setMarkerB) = UseState<ulong?>(null);
        (string tickInput, Action<string> setTickInput) = UseState("0");
        (double plotWidth, Action<double> setPlotWidth) =
            UseState((double)WaveformPreviewIndex.CanvasWidth);
        (bool showSignalBrowser, Action<bool> setShowSignalBrowser) = UseState(true);
        (bool textFallback, Action<bool> setTextFallback) = UseState(false);
        (PinnedVcdIndex? index, Action<PinnedVcdIndex?> setIndex) = UseState<PinnedVcdIndex?>(null);
        (ExactPage? exactPage, Action<ExactPage?> setExactPage) = UseState<ExactPage?>(null);
        (IndexedViewport? viewport, Action<IndexedViewport?> setViewport) =
            UseState<IndexedViewport?>(null);
        (bool details, Action<bool> setDetails) = UseState(false);
        (bool exportBusy, Action<bool> setExportBusy) = UseState(false);
        (GtkWavePreviewSelection? gtkWaveSelection, Action<GtkWavePreviewSelection?> setGtkWaveSelection) =
            UseState<GtkWavePreviewSelection?>(null);
        (string? gtkWaveDiagnostic, Action<string?> setGtkWaveDiagnostic) = UseState<string?>(null);
        (bool gtkWaveBusy, Action<bool> setGtkWaveBusy) = UseState(false);
        (IReadOnlyList<ulong> bookmarks, Action<IReadOnlyList<ulong>> setBookmarks) =
            UseState<IReadOnlyList<ulong>>([]);
        (ulong? rangeStart, Action<ulong?> setRangeStart) = UseState<ulong?>(null);
        (ulong? rangeEnd, Action<ulong?> setRangeEnd) = UseState<ulong?>(null);
        (SignalBrowserPage? signalResults, Action<SignalBrowserPage?> setSignalResults) =
            UseState<SignalBrowserPage?>(null);
        (ExactProbe? probe, Action<ExactProbe?> setProbe) = UseState<ExactProbe?>(null);
        (bool probing, Action<bool> setProbing) = UseState(false);
        (bool seekingEdge, Action<bool> setSeekingEdge) = UseState(false);
        (bool busy, Action<bool> setBusy) = UseState(false);
        (string diagnostic, Action<string> setDiagnostic) =
            UseState("Observations are Unqualified; independent verification NotRun.");

        long revision = Props.Revision;
        GridSize[] waveformColumns = compactViewport
            ? showSignalBrowser
                ? [GridSize.Star(), GridSize.Px(0)]
                : [GridSize.Px(0), GridSize.Star()]
            : [GridSize.Px(showSignalBrowser ? 204 : 0), GridSize.Star()];
        UseEffect(() =>
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            _exportMounted = true;
            setExportBusy(_exportGate.Busy);
            setPrepared(null);
            setError(null);
            setQuery("");
            setSignalPage(0);
            setScopePage(0);
            setPinnedPage(0);
            setScope("");
            setPinned(null);
            setSelected(null);
            setClockSelection(null);
            setShowClockSamples(false);
            setExactClockRead(null);
            setWindow(new(0, 0));
            setCursor(0);
            setMarkerA(null);
            setMarkerB(null);
            setIndex(null);
            setExactPage(null);
            setViewport(null);
            setDetails(false);
            setGtkWaveSelection(null);
            setGtkWaveDiagnostic(null);
            setGtkWaveBusy(_gtkWaveOperation is not null);
            _gtkWaveSelectionScope = null;
            _gtkWaveActiveSelection = null;
            _gtkWaveOperation?.Cancel();
            setBookmarks([]);
            setRangeStart(null);
            setRangeEnd(null);
            setSignalResults(null);
            setProbe(null);
            // Canceled cursor reads retain ownership and busy state until their finally.
            _edgeOperation?.Cancel();
            Interlocked.Increment(ref _browserTicket);
            Interlocked.Increment(ref _viewportTicket);
            _indexOperation?.Cancel();
            _probeOperation?.Cancel();
            setBusy(false);
            if (session is not null && timeline is not null)
            {
                async Task PrepareAsync()
                {
                    try
                    {
                        (WaveformPreviewIndex Preview, WaveformSignalHierarchy Hierarchy) preparedModels = await Task.Run(() =>
                        {
                            WaveformPreviewIndex preview = WaveformPreviewIndex.Create(timeline, cancellation.Token);
                            WaveformSignalHierarchy hierarchy = WaveformSignalHierarchy.Build(timeline.Catalog);
                            return (Preview: preview, Hierarchy: hierarchy);
                        }, cancellation.Token);
                        if (!cancellation.IsCancellationRequested &&
                            ReferenceEquals(Props.Session, session) && Props.Revision == revision)
                        {
                            setPrepared(new Prepared(session, revision,
                                preparedModels.Preview, preparedModels.Hierarchy));
                            setWindow(new WaveformTickWindow(0,
                                Math.Min(preparedModels.Preview.PreviewEnd, 64UL)));
                        }
                    }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                    catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
                    {
                        if (!cancellation.IsCancellationRequested &&
                            ReferenceEquals(Props.Session, session) && Props.Revision == revision)
                            setError("Blocked: " + UiSafetyPolicy.Preview(ex.Message, 160));
                    }
                }
                _ = PrepareAsync();
            }
            return () =>
            {
                _exportMounted = false;
                _exportGate.Invalidate();
                cancellation.Cancel();
                _indexOperation?.Cancel();
                _probeOperation?.Cancel();
                _edgeOperation?.Cancel();
                _gtkWaveOperation?.Cancel();
            };
        }, session, Props.Revision, timeline);

        bool current = session is not null && !Props.Stale &&
            prepared is not null && ReferenceEquals(prepared.Session, session) &&
            prepared.Revision == revision && ReferenceEquals(prepared.Index.Source, timeline);
        WaveformPreviewIndex? model = current ? prepared!.Index : null;
        WaveformSignalHierarchy? hierarchy = current ? prepared!.Hierarchy : null;
        StudioSignalCatalog? catalog = model?.Source.Catalog;
        StudioArtifactInspection? artifact = session is null ? null :
            WaveformArtifactAssociation.FindUnique(session.Artifacts, session.Signals, timeline);
        bool associated = artifact is not null;
        ToolProfileSnapshot toolProfile = Props.ToolProfile ?? ToolProfileSnapshot.NotLoaded;
        string? gtkWaveProfileIdentity = GtkWaveActionPolicy.ProfileIdentity(toolProfile);
        GtkWaveUiScope? gtkWaveScope = _gtkWaveScope = GtkWaveUiScope.Resolve(_gtkWaveScope,
            session, revision, artifact, toolProfile, gtkWaveProfileIdentity,
            current && GtkWaveActionPolicy.CanPrepare(toolProfile, Props.ToolsLoading, true, false));
        UseEffect(() =>
        {
            _gtkWaveOperation?.Cancel();
            _gtkWaveSelectionScope = null;
            _gtkWaveActiveSelection = null;
            setGtkWaveSelection(null);
            setGtkWaveDiagnostic(null);
            setGtkWaveBusy(_gtkWaveOperation is not null);
            return () =>
            {
                if (ReferenceEquals(_gtkWaveScope, gtkWaveScope)) _gtkWaveScope = null;
                _gtkWaveSelectionScope = null;
                _gtkWaveActiveSelection = null;
                _gtkWaveOperation?.Cancel();
            };
        }, new object?[] { gtkWaveScope });
        bool CurrentGtkWave() => gtkWaveScope is not null &&
            ReferenceEquals(gtkWaveScope, _gtkWaveScope) && !Props.Stale &&
            ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
            ReferenceEquals(Props.ToolProfile, toolProfile) &&
            GtkWaveActionPolicy.CanPrepare(toolProfile, Props.ToolsLoading, true, false);
        bool gtkWaveCanPrepare = gtkWaveScope is not null && Props.PrepareGtkWave is not null &&
            !busy && GtkWaveUiScope.CanStart(gtkWaveScope, _gtkWaveScope, _gtkWaveOperation);
        bool gtkWavePreviewCurrent = gtkWaveScope is not null &&
            ReferenceEquals(_gtkWaveSelectionScope, gtkWaveScope) &&
            ReferenceEquals(_gtkWaveActiveSelection, gtkWaveSelection) &&
            GtkWaveActionPolicy.IsCurrent(gtkWaveSelection, session, revision, Props.Stale, artifact, toolProfile);

        bool OwnGtkWave(CancellationTokenSource operation) => CurrentGtkWave() &&
            GtkWaveUiScope.CanComplete(gtkWaveScope, _gtkWaveScope, operation, _gtkWaveOperation);
        void FinishGtkWave(CancellationTokenSource operation)
        {
            if (ReferenceEquals(_gtkWaveOperation, operation))
            {
                _gtkWaveOperation = null;
                if (_exportMounted) setGtkWaveBusy(false);
            }
            operation.Dispose();
        }

        async Task PrepareGtkWaveAsync()
        {
            if (!gtkWaveCanPrepare || !CurrentGtkWave() ||
                !GtkWaveUiScope.CanStart(gtkWaveScope, _gtkWaveScope, _gtkWaveOperation) ||
                session is null || artifact is null || gtkWaveProfileIdentity is null ||
                Props.PrepareGtkWave is not { } prepare) return;
            CancellationTokenSource operation = new();
            _gtkWaveOperation = operation;
            try
            {
                setGtkWaveBusy(true);
                _gtkWaveSelectionScope = null;
                _gtkWaveActiveSelection = null;
                setGtkWaveSelection(null);
                setGtkWaveDiagnostic("Checking the exact GTKWave runtime and VCD bytes; no process will be launched.");
                ViewerOpenResult result = await prepare(session, revision, artifact.AbsolutePath,
                    artifact.ActualSha256, operation.Token);
                if (!OwnGtkWave(operation)) return;
                if (operation.IsCancellationRequested)
                {
                    setGtkWaveDiagnostic("GTKWave preview preparation canceled.");
                    return;
                }
                if (result.Preview is { } preview)
                {
                    _gtkWaveSelectionScope = gtkWaveScope;
                    _gtkWaveActiveSelection = new GtkWavePreviewSelection(session, revision,
                        artifact.Artifact.Id, artifact.ActualSha256, gtkWaveProfileIdentity, preview);
                    setGtkWaveSelection(_gtkWaveActiveSelection);
                }
                setGtkWaveDiagnostic(result.Diagnostic);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                if (OwnGtkWave(operation)) setGtkWaveDiagnostic("GTKWave preview preparation canceled.");
            }
            finally { FinishGtkWave(operation); }
        }
        async Task OpenGtkWaveAsync()
        {
            if (!gtkWavePreviewCurrent || !CurrentGtkWave() ||
                !GtkWaveUiScope.CanStart(gtkWaveScope, _gtkWaveScope, _gtkWaveOperation) ||
                gtkWaveSelection is null || session is null ||
                !ReferenceEquals(_gtkWaveSelectionScope, gtkWaveScope) ||
                !ReferenceEquals(_gtkWaveActiveSelection, gtkWaveSelection) ||
                !GtkWaveActionPolicy.IsCurrent(gtkWaveSelection, Props.Session, Props.Revision,
                    Props.Stale, artifact, toolProfile) || Props.OpenGtkWave is not { } open) return;
            GtkWavePreviewSelection selection = gtkWaveSelection;
            CancellationTokenSource operation = new();
            _gtkWaveOperation = operation;
            try
            {
                setGtkWaveBusy(true);
                // The exact reviewed preview is one UI intent; a new action requires preparation.
                _gtkWaveSelectionScope = null;
                _gtkWaveActiveSelection = null;
                setGtkWaveSelection(null);
                setGtkWaveDiagnostic("Opening the exact reviewed VCD in the pinned GTKWave profile…");
                ViewerOpenResult result = await open(session, revision, selection.Preview, operation.Token);
                if (OwnGtkWave(operation))
                    setGtkWaveDiagnostic(!operation.IsCancellationRequested || result.StartedAndRunning
                        ? result.Diagnostic : "GTKWave launch cancellation returned; viewer handoff is not established by this UI.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                if (OwnGtkWave(operation))
                    setGtkWaveDiagnostic("GTKWave launch cancellation returned; viewer handoff is not established by this UI.");
            }
            finally { FinishGtkWave(operation); }
        }
        StudioGraphNode? graphNode = Props.SelectedHwirNode is { } selectedId
            ? session?.Graph.Nodes.Where(node => node.Id == selectedId).Take(2).ToArray()
                is [var uniqueNode] ? uniqueNode : null
            : null;
        string? moduleId = graphNode is { Kind: StudioGraphNodeKind.Module } &&
            graphNode.Id.StartsWith("module:", StringComparison.Ordinal)
            ? graphNode.Id["module:".Length..] : graphNode?.ModuleId;
        // ImmediateDispatchVectors.sv instantiates scalar_word_dispatch_partial as dut.
        // Bind this local mapping only to the exact admitted capture from that publication.
        const string dispatchScope = "scalar_immediate_dispatch_golden_tb.dut";
        const string dispatchVcdSha = "1530757e4511f580b4ac9ea54c23177887184e8e1fc3b88c0ab229283c776033";
        string? mappedScope = moduleId == "scalar_word_dispatch_partial" &&
            string.Equals(artifact?.ActualSha256, dispatchVcdSha, StringComparison.OrdinalIgnoreCase)
            ? dispatchScope : null;
        UseEffect(() =>
        {
            if (catalog is null || Props.SelectedHwirNode is null) return;
            string[] matchingSignals = mappedScope is null ? [] : catalog.Signals
                .Where(signal => signal.HierarchicalName.StartsWith(mappedScope + ".", StringComparison.Ordinal))
                .Take(WaveformIndexedViewport.RowsPerPage)
                .Select(signal => signal.HierarchicalName).ToArray();
            setScope(matchingSignals.Length == 0 ? "" : mappedScope!);
            setPinned(matchingSignals);
            setSelected(null);
            setPinnedPage(0);
            setScopePage(0);
            setSignalPage(0);
            setQuery("");
        }, catalog, Props.SelectedHwirNode, mappedScope);
        PinnedVcdIndex? checkedIndex = current && associated ? index : null;
        ulong last = checkedIndex?.Index.LastTimestamp ?? model?.PreviewEnd ?? 0UL;
        WaveformTickWindow visible = model is null || window.End > last || window.End < window.Start
            ? WaveformTickWindow.Fit(last) : window;
        ulong at = Math.Min(cursor, last);
        string[] pinNames = pinned is null && catalog is not null
            ? catalog.Signals.Take(WaveformIndexedViewport.RowsPerPage)
                .Select(s => s.HierarchicalName).ToArray()
            : (pinned ?? []).Take(WaveformIndexedViewport.MaxPinned).ToArray();
        StudioSignalDescription[] rows = model is null ? [] :
            pinNames.Skip(pinnedPage * WaveformIndexedViewport.RowsPerPage)
                .Take(WaveformIndexedViewport.RowsPerPage)
                .Select(model.FindSignal).OfType<StudioSignalDescription>().ToArray();
        StudioSignalDescription? active = selected is null
            ? rows.FirstOrDefault() : model?.FindSignal(selected);
        // Preview is never extended into the indexed tail; it has no events there.
        WaveformPreviewRow[] previewPlots = model is null || visible.End > model.PreviewEnd
            ? [] : rows.Select(s => model.Slice(s, visible)).ToArray();
        string[] rowNames = rows.Select(s => s.HierarchicalName).ToArray();
        IndexedViewport? exact = viewport is { } v && current &&
            ReferenceEquals(v.Session, session) && v.Revision == revision &&
            ReferenceEquals(v.Index, checkedIndex) && v.Window == visible &&
            v.SignalNames.SequenceEqual(rowNames, StringComparer.Ordinal) ? v : null;
        WaveformPreviewRow[] plots = exact is not null
            ? exact.Rows.Select(r => r.Plot).ToArray()
            : checkedIndex is null ? previewPlots : [];
        WaveformIndexedRow? indexedActive = exact?.Rows.FirstOrDefault(r =>
            r.Signal.HierarchicalName == active?.HierarchicalName);
        WaveformExportGate.Scope? exportScope = _exportGate.Resolve(exact, active?.HierarchicalName);
        void CopyVisibleTransitions(bool svg)
        {
            if (!_exportMounted || !_exportGate.CanBegin(exportScope, Props.Stale) ||
                !ReferenceEquals(Props.Session, session) || Props.Revision != revision ||
                indexedActive is null || artifact is null || exact is null ||
                !string.Equals(exact.Index.ObservedSha256, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
                return;
            string format = svg ? "SVG" : "CSV";
            string? text = svg
                ? WaveformIndexedViewport.FormatObservedSvg(indexedActive, exact.Index.ObservedSha256)
                : WaveformIndexedViewport.FormatObservedCsv(indexedActive, exact.Index.ObservedSha256);
            if (text is null)
            {
                setDiagnostic(format + " unavailable. Select a signal with a complete observed window within export bounds.");
                return;
            }

            try
            {
                DataPackage data = new();
                data.SetText(text);
                Clipboard.SetContent(data);
                setDiagnostic("Copied visible transitions as UI-derived " + format + ". Observation remains Unqualified.");
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                setDiagnostic("Clipboard unavailable.");
            }
        }

        async Task SaveVisibleTransitionsAsync(bool svg)
        {
            if (!_exportMounted || !_exportGate.CanBegin(exportScope, Props.Stale) ||
                !ReferenceEquals(Props.Session, session) || Props.Revision != revision ||
                indexedActive is null || artifact is null || exact is null || session is null ||
                !string.Equals(exact.Index.ObservedSha256, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
                return;
            string? text = svg
                ? WaveformIndexedViewport.FormatObservedSvg(indexedActive, exact.Index.ObservedSha256)
                : WaveformIndexedViewport.FormatObservedCsv(indexedActive, exact.Index.ObservedSha256);
            if (text is null)
            {
                setDiagnostic("Export unavailable: the selected window is incomplete or outside export bounds.");
                return;
            }
            object? exportOwner = _exportGate.TryBegin(exportScope, Props.Stale);
            if (exportOwner is null) return;
            setExportBusy(true);
            bool CurrentExport() => _exportMounted &&
                _exportGate.CanComplete(exportScope, exportOwner, Props.Stale) &&
                ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                string.Equals(exact.Index.ObservedSha256, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase);
            string extension = svg ? ".svg" : ".csv";
            try
            {
                Window owner = ReactorApp.PrimaryWindow?.NativeWindow ??
                    throw new InvalidOperationException("Main window is unavailable.");
                FileSavePicker picker = new(owner.AppWindow.Id)
                {
                    SuggestedFileName = "waveform-transitions",
                    DefaultFileExtension = extension
                };
                picker.FileTypeChoices.Add(svg ? "SVG" : "CSV", new List<string> { extension });
                string? destination = (await picker.PickSaveFileAsync())?.Path;
                if (destination is null) return;
                if (!CurrentExport()) return;
                WaveformFileExport.WriteNew(destination, session.ProjectPath, extension, text);
                setDiagnostic("Saved UI-derived transitions. Observation remains Unqualified.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
            {
                if (CurrentExport())
                    setDiagnostic("Export failed. Choose a new local file outside the publication; existing files are not replaced.");
            }
            finally
            {
                if (_exportGate.Finish(exportOwner) && _exportMounted)
                    setExportBusy(false);
            }
        }

        VcdTimescale? timebase = checkedIndex?.Index.Timescale;
        SimulationQueryScope? exactScope = SimulationQueryScope.Resolve(_exactPageScope,
            current ? session : null, revision, checkedIndex, active?.HierarchicalName, visible, Props.Stale);
        _exactPageScope = exactScope;
        ExactPage? pageData = exactPage is { } p &&
            SimulationQueryScope.CanPublish(p.Scope, exactScope, false, Props.Stale) ? p : null;

        UseEffect(() =>
        {
            // Cancel a superseded page request, never a shared index build.
            if (_exactPageRequestScope is not null && !ReferenceEquals(_exactPageRequestScope, _exactPageScope))
                _indexOperation?.Cancel();
            return () =>
            {
                if (exactScope is not null && ReferenceEquals(_exactPageRequestScope, exactScope))
                    _indexOperation?.Cancel();
            };
        }, exactScope);

        SignalBrowserPage? browser = signalResults is { } filtered && current &&
            ReferenceEquals(filtered.Session, session) && filtered.Revision == revision &&
            ReferenceEquals(filtered.Catalog, catalog) &&
            filtered.Scope == scope && filtered.Query == query && filtered.Page == signalPage
            ? filtered : null;
        StudioSignalDescription[] choices = browser?.Results.Signals.ToArray() ?? [];
        bool hasNextSignals = browser?.Results.HasNext ?? false;

        // Do not filter 100k signal names during Render. One cancelling worker
        // delivers a bounded page; old snapshots and old text queries are refused.
        UseEffect(() =>
        {
            CancellationTokenSource stop = new();
            long request = Interlocked.Increment(ref _browserTicket);
            setSignalResults(null);
            if (current && catalog is not null && session is not null)
            {
                async Task FilterAsync()
                {
                    try
                    {
                        WaveformSignalSearchPage found = await Task.Run(() =>
                            WaveformSignalSearch.Find(catalog, scope, query, signalPage, stop.Token),
                            stop.Token);
                        if (!stop.IsCancellationRequested &&
                            Interlocked.Read(ref _browserTicket) == request &&
                            ReferenceEquals(Props.Session, session) &&
                            Props.Revision == revision && !Props.Stale)
                            setSignalResults(new SignalBrowserPage(session, revision, catalog,
                                scope, query, signalPage, found));
                    }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                    catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
                    {
                        if (!stop.IsCancellationRequested &&
                            Interlocked.Read(ref _browserTicket) == request &&
                            ReferenceEquals(Props.Session, session) &&
                            Props.Revision == revision && !Props.Stale)
                        {
                            string message = "Search Blocked: " +
                                UiSafetyPolicy.Preview(ex.Message, 150);
                            setSignalResults(new SignalBrowserPage(session!, revision, catalog!,
                                scope, query, signalPage,
                                new WaveformSignalSearchPage([], signalPage, false), message));
                            setDiagnostic(message);
                        }
                    }
                }
                _ = FilterAsync();
            }
            return () => { stop.Cancel(); Interlocked.Increment(ref _browserTicket); };
        }, session, revision, catalog, scope, query, signalPage, Props.Stale);

        // One request ticket for all eight rows and one atomic state transition.
        // All disk reads, SHA hashing and projection are outside Reactor Render.
        UseEffect(() =>
        {
            CancellationTokenSource op = new CancellationTokenSource();
            long ticket = Interlocked.Increment(ref _viewportTicket);
            setViewport(null);
            if (checkedIndex is not null && current && session is not null && rowNames.Length > 0)
            {
                async Task ReadWindowAsync()
                {
                    try
                    {
                        VcdViewportSnapshot batch = await PinnedVcdSummary.ReadViewportAsync(
                            checkedIndex, rowNames, visible.Start, visible.End, op.Token);
                        IReadOnlyList<WaveformIndexedRow> projected = await Task.Run(() =>
                            WaveformIndexedViewport.Project(batch, op.Token), op.Token);
                        if (!op.IsCancellationRequested && ticket == Interlocked.Read(ref _viewportTicket) &&
                            ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                            !Props.Stale && ReferenceEquals(index, checkedIndex))
                            setViewport(new IndexedViewport(session, revision, checkedIndex,
                                visible, rowNames, projected));
                    }
                    catch (OperationCanceledException) when (op.IsCancellationRequested) { }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or
                        ArgumentException or UnauthorizedAccessException or NotSupportedException)
                    {
                        if (!op.IsCancellationRequested && ticket == Interlocked.Read(ref _viewportTicket) &&
                            ReferenceEquals(Props.Session, session) && Props.Revision == revision)
                            setDiagnostic("Indexed viewport Blocked: " +
                                UiSafetyPolicy.Preview(ex.Message, 180));
                    }
                }
                _ = ReadWindowAsync();
            }
            return () => { op.Cancel(); Interlocked.Increment(ref _viewportTicket); };
        }, session, revision, checkedIndex, visible, string.Join("\u001f", rowNames), Props.Stale);

        // Cursor operations share a render-local scope, independent of the visible window.
        SimulationQueryScope? cursorScope = SimulationQueryScope.ResolveCursor(_cursorScope,
            current ? session : null, revision, checkedIndex, active?.HierarchicalName, at, Props.Stale);
        _cursorScope = cursorScope;
        UseEffect(() =>
        {
            if (_cursorRequestScope is not null && !ReferenceEquals(_cursorRequestScope, _cursorScope))
            {
                _probeOperation?.Cancel();
                _edgeOperation?.Cancel();
            }
            return () =>
            {
                if (cursorScope is not null && ReferenceEquals(_cursorRequestScope, cursorScope))
                {
                    _probeOperation?.Cancel();
                    _edgeOperation?.Cancel();
                }
            };
        }, cursorScope);

        ExactProbe? pinnedProbe = probe is { } observed &&
            SimulationQueryScope.CanPublish(observed.Scope, cursorScope, false, Props.Stale)
                ? observed : null;
        WaveformCursorReading cursorReading = active is null ? WaveformCursorReading.Unresolved :
            checkedIndex is null
                ? WaveformCursorResolution.FromPreview(model!, active.VcdCode, at)
                : pinnedProbe is not null
                    ? WaveformCursorResolution.FromProbe(pinnedProbe.Observation, at)
                    : WaveformCursorResolution.FromIndexed(indexedActive, at);
        // Only a current admitted preview contributes to this passive
        // observation. It is not a scenario sample or indexed proof.
        WaveformTickObservation tickObservation = current && associated &&
            model is not null && active is not null
            ? model.ObserveTick(active.HierarchicalName, at)
            : WaveformTickObservation.Unavailable;
        string tickObservationDescription = tickObservation.Kind == ObservedTickKind.Unavailable
            ? "Before/after preview unavailable: exact tick coverage or signal association missing."
            : "Preview before tick: " + (tickObservation.Before is { } before
                ? UiSafetyPolicy.Preview(before, 64) : "Unknown") +
              " · after tick: " + (tickObservation.After is { } after
                ? UiSafetyPolicy.Preview(after, 64) : "Unknown") +
              " · events: " + tickObservation.EventCount +
              " · " + (tickObservation.Edge is { } edge ? edge + " logic edge" :
                tickObservation.Kind == ObservedTickKind.MultipleEvents
                    ? "multiple same-tick events; no single edge inferred" : "no single known edge");
        string cursorDescription = cursorReading.State switch
        {
            WaveformCursorState.Observed =>
                UiSafetyPolicy.Preview(cursorReading.Bits, 64) +
                " (last observed at tick " + cursorReading.ObservedAt + ")",
            WaveformCursorState.BeforeFirstObservation => "Unknown: no earlier observed VCD event",
            _ => checkedIndex is null ? "Preview tick unavailable or incomplete" :
                "Unresolved: indexed page/carry-in incomplete; use Probe exact tick"
        };

        void Seek(ulong tick)
        {
            if (model is null || tick > last) { setDiagnostic("Blocked: outside the admitted VCD tick range."); return; }
            setCursor(tick);
            if (tick < visible.Start || tick > visible.End)
            {
                ulong start = tick > visible.Span ? tick - visible.Span : 0;
                start = Math.Min(start, last - visible.Span);
                setWindow(new(start, start + visible.Span));
            }
            setExactPage(null);
        }

        bool IsCurrentCapture() => current && !Props.Stale &&
            ReferenceEquals(Props.Session, session) && Props.Revision == revision;

        PreviewClockSelection? clock = clockSelection is { } chosenClock &&
            chosenClock.IsCurrent(session, revision, model, artifact, Props.Stale) && current
            ? chosenClock : null;
        // A stale episode clears the user draft even if the same publication
        // later becomes current again.
        UseEffect(() =>
        {
            if (Props.Stale || (clockSelection is not null && clock is null))
                setClockSelection(null);
            return static () => { };
        }, session, revision, model, artifact, Props.Stale);
        bool clockNavigationEnabled = clock is not null && !busy && !probing && !seekingEdge;
        ulong? PreviousClockEdge(ObservedLogicEdge polarity) =>
            clock is null ? null : model!.AdjacentLogicEdge(clock.SignalName, at, polarity, false);
        ulong? NextClockEdge(ObservedLogicEdge polarity) =>
            clock is null ? null : model!.AdjacentLogicEdge(clock.SignalName, at, polarity, true);
        void SelectClock()
        {
            if (!IsCurrentCapture()) return;
            PreviewClockSelection? candidate = PreviewClockSelection.Capture(session, revision, model,
                artifact, active?.HierarchicalName, Props.Stale);
            if (candidate is not null) setClockSelection(candidate);
        }
        void SeekClock(ulong? tick)
        {
            if (!clockNavigationEnabled || !IsCurrentCapture() || clock is null ||
                !clock.IsCurrent(Props.Session, Props.Revision, model, artifact, Props.Stale) ||
                tick is not { } target) return;
            Seek(target);
        }
        ulong? previousRising = PreviousClockEdge(ObservedLogicEdge.Rising);
        ulong? nextRising = NextClockEdge(ObservedLogicEdge.Rising);
        ulong? previousFalling = PreviousClockEdge(ObservedLogicEdge.Falling);
        ulong? nextFalling = NextClockEdge(ObservedLogicEdge.Falling);

        // One exact point query shares the existing manual index/page owner.
        // Query identity includes ordered visible names, not merely the cursor.
        ClockIndexedQuery? clockQuery = _clockQuery = ClockIndexedQuery.Resolve(_clockQuery,
            session, revision, checkedIndex, clock, at, rowNames,
            showClockSamples && current && !Props.Stale && artifact is not null &&
            checkedIndex is not null && string.Equals(checkedIndex.ObservedSha256,
                artifact.ActualSha256, StringComparison.OrdinalIgnoreCase));
        UseEffect(() =>
        {
            if (_clockRequestScope is not null && !ReferenceEquals(_clockRequestScope, _clockQuery))
                _indexOperation?.Cancel();
            return () =>
            {
                if (clockQuery is not null && ReferenceEquals(_clockRequestScope, clockQuery))
                    _indexOperation?.Cancel();
            };
        }, new object?[] { clockQuery });
        ExactClockRead? currentClockRead = exactClockRead is { } read &&
            ReferenceEquals(read.Scope, clockQuery) ? read : null;

        async Task ReadIndexedClockAsync()
        {
            if (!_exportMounted || !IsCurrentCapture() || clockQuery is null ||
                !ReferenceEquals(clockQuery, _clockQuery) || _indexOperation is not null ||
                _probeOperation is not null || _edgeOperation is not null) return;
            CancellationTokenSource op = new();
            _indexOperation = op;
            _clockRequestScope = clockQuery;
            bool CanPublishClock() => _exportMounted && ReferenceEquals(_indexOperation, op) &&
                ReferenceEquals(_clockRequestScope, clockQuery) && ReferenceEquals(_clockQuery, clockQuery) &&
                !op.IsCancellationRequested && IsCurrentCapture();
            setBusy(true);
            setExactClockRead(null);
            try
            {
                ClockEdgeSnapshot result = await Task.Run(() => clockQuery.ReadAsync(op.Token), op.Token);
                if (CanPublishClock()) setExactClockRead(new(clockQuery, result, null));
            }
            catch (OperationCanceledException) when (op.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                ArgumentException or UnauthorizedAccessException or NotSupportedException)
            {
                if (CanPublishClock())
                    setExactClockRead(new(clockQuery, null, UiSafetyPolicy.Preview(ex.Message, 180)));
            }
            finally
            {
                if (ReferenceEquals(_indexOperation, op))
                {
                    _clockRequestScope = null;
                    _indexOperation = null;
                    if (_exportMounted) setBusy(false);
                }
                op.Dispose();
            }
        }

        Element ClockSamplesPanel()
        {
            if (!showClockSamples || clock is null) return Empty();
            if (currentClockRead?.Error is { } exactError)
                return TextBlock("Indexed observations Blocked: " + exactError)
                    .FontSize(11).TextWrapping(TextWrapping.Wrap);
            bool fromIndex = currentClockRead is not null;
            ClockEdgeSnapshot? snapshot = fromIndex ? currentClockRead!.Snapshot :
                clock.ObserveAt(session, revision, model, artifact, Props.Stale, at, rowNames);
            if (snapshot is null || snapshot.Status != ClockEdgeSnapshotStatus.Ready)
                return TextBlock(snapshot?.Status switch
                {
                    ClockEdgeSnapshotStatus.NotKnownEdge =>
                        "Cursor is not a known single-event edge of the selected clock candidate.",
                    ClockEdgeSnapshotStatus.InvalidSignalPage =>
                        "Clock observations unavailable: invalid pinned signal page.",
                    _ => fromIndex
                        ? "Indexed observations Unresolved: complete carry-in and same-tick page required for every row."
                        : "Clock observations unavailable: current complete preview tick required; load index and read exact observations."
                }).FontSize(11).TextWrapping(TextWrapping.Wrap);

            string SampleBits(string? value) => value is null
                ? "Unknown" : UiSafetyPolicy.Preview(value, 64);
            return VStack(4,
                TextBlock((fromIndex ? "SHA-checked indexed" : "Preview") +
                    " clock candidate " + snapshot.Edge + " at tick " + snapshot.Tick +
                    " · visible pinned page only").Bold().FontSize(12).TextWrapping(TextWrapping.Wrap),
                TextBlock("Before all events / after all events at this VCD tick. " +
                    "No intra-tick order, sampling phase, expected state or mismatch inferred; identical VCD codes are aliases.")
                    .FontSize(11).TextWrapping(TextWrapping.Wrap),
                snapshot.Rows.Count == 0 ? TextBlock("No pinned signals on this page.").FontSize(11) :
                    VStack(3, snapshot.Rows.Select(sample =>
                        (Element)VStack(1,
                            TextBlock(UiSafetyPolicy.Preview(sample.SignalName, 100) +
                                " · code=" + UiSafetyPolicy.Preview(sample.VcdCode, 16) +
                                " · width=" + sample.Width).FontSize(11).TextWrapping(TextWrapping.Wrap),
                            TextBlock("Before " + SampleBits(sample.Observation.Before) +
                                " / after " + SampleBits(sample.Observation.After) +
                                " · events " + sample.Observation.EventCount +
                                (sample.Observation.Kind == ObservedTickKind.MultipleEvents
                                    ? " · multiple events" : ""))
                                .FontFamily("Cascadia Mono").FontSize(11).TextWrapping(TextWrapping.Wrap)))
                        .ToArray()));
        }

        WaveformTickWindow? markerWindow = WaveformTickWindow.Between(markerA, markerB, last);
        WaveformTickWindow? selectedWindow = WaveformTickWindow.Between(rangeStart, rangeEnd, last);

        void GoToMarker(ulong? marker)
        {
            if (IsCurrentCapture() && marker is { } tick && tick <= last)
                Seek(tick);
        }

        void ZoomToWindow(WaveformTickWindow? target)
        {
            if (IsCurrentCapture() && target is { } bounded)
            {
                setWindow(bounded);
                setExactPage(null);
            }
        }

        void ApplyRevealLayout(bool revealSucceeded)
        {
            bool next = SimulationWorkspaceLayoutProjection.ResolveBrowserAfterReveal(
                compactViewport, showSignalBrowser, revealSucceeded);
            if (next != showSignalBrowser)
                setShowSignalBrowser(next);
        }

        void RevealPinned(StudioSignalDescription signal)
        {
            if (!IsCurrentCapture()) return;
            int index = Array.IndexOf(pinNames, signal.HierarchicalName);
            if (index < 0) return;
            setSelected(signal.HierarchicalName);
            setPinnedPage(index / WaveformIndexedViewport.RowsPerPage);
            setExactPage(null);
            ApplyRevealLayout(revealSucceeded: true);
        }

        void MovePin(string name, bool upward)
        {
            if (!IsCurrentCapture()) return;
            string[] reordered = pinNames.ToArray();
            int i = Array.IndexOf(reordered, name);
            int j = upward ? i - 1 : i + 1;
            if (i < 0 || j < 0 || j >= reordered.Length) return;
            (reordered[i], reordered[j]) = (reordered[j], reordered[i]);
            setPinned(reordered);
            setPinnedPage(j / WaveformIndexedViewport.RowsPerPage);
        }

        void Pin(StudioSignalDescription signal)
        {
            if (!IsCurrentCapture()) return;
            bool adding = Array.IndexOf(pinNames, signal.HierarchicalName) < 0;
            WaveformPinUpdate? update = WaveformIndexedViewport.TogglePin(pinNames, signal.HierarchicalName);
            if (update is null)
            {
                setDiagnostic("Maximum 64 pinned signals; unpin another signal first.");
                return;
            }
            setPinned(update.Pins);
            setSelected(update.SelectedSignal);
            setPinnedPage(update.Page);
            setExactPage(null);
            ApplyRevealLayout(revealSucceeded: adding);
        }

        void Jump(bool forward)
        {
            if (active is null || model is null) return;
            if (checkedIndex is not null)
            {
                _ = JumpIndexedAsync(forward);
                return;
            }
            StudioVcdTransition? next = model.Adjacent(active.VcdCode, at, forward);
            if (next is null)
                setDiagnostic("No more observed transitions in bounded preview; tail not inferred.");
            else Seek(next.Timestamp);
        }

        async Task JumpIndexedAsync(bool forward)
        {
            if (!IsCurrentCapture() || !ReferenceEquals(cursorScope, _cursorScope)) return;
            if (cursorScope is null || checkedIndex is null || session is null || active is null ||
                !SimulationQueryScope.CanStartCursor(cursorScope, _cursorScope,
                    _probeOperation, _edgeOperation, _indexOperation, Props.Stale))
            {
                setDiagnostic("Blocked: selected signal and a current SHA-checked index required.");
                return;
            }
            CancellationTokenSource op = new();
            _edgeOperation = op;
            _cursorRequestScope = cursorScope;
            bool CanCompleteEdge() => ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                SimulationQueryScope.CanCompleteCursor(cursorScope, _cursorScope, op, _edgeOperation,
                    op.IsCancellationRequested, Props.Stale);
            string exactName = active.HierarchicalName;
            ulong originalTick = at;
            PinnedVcdIndex capturedIndex = checkedIndex;
            setSeekingEdge(true);
            try
            {
                VcdIndexedAdjacent result = await Task.Run(() =>
                    PinnedVcdSummary.ReadAdjacentAsync(
                        capturedIndex, exactName, originalTick, forward, op.Token), op.Token);
                if (!CanCompleteEdge()) return;

                if (!result.Complete)
                    setDiagnostic("Edge Unresolved: indexed scan exceeded 32 MiB; " +
                        "no timestamp or missing edge inferred.");
                else if (result.Transition is null)
                    setDiagnostic(forward
                        ? "End of observed VCD signal: no strictly later transition."
                        : "Start of observed VCD signal: no strictly earlier transition.");
                else
                {
                    Seek(result.Transition.Timestamp);
                    setDiagnostic((forward ? "Next" : "Previous") +
                        " exact observed tick " + result.Transition.Timestamp +
                        " · SHA-checked VCD; observation is Unqualified.");
                }
            }
            catch (OperationCanceledException) when (op.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                ArgumentException or UnauthorizedAccessException or NotSupportedException)
            {
                if (CanCompleteEdge())
                    setDiagnostic("Indexed edge Blocked: " +
                        UiSafetyPolicy.Preview(ex.Message, 180));
            }
            finally
            {
                if (ReferenceEquals(_edgeOperation, op))
                {
                    _cursorRequestScope = null;
                    _edgeOperation = null;
                    setSeekingEdge(false);
                }
                op.Dispose();
            }
        }

        ulong? SnapToObserved(ulong tick)
        {
            if (active is null || model is null) return null;
            IReadOnlyList<StudioVcdTransition> observed = checkedIndex is not null
                ? indexedActive?.ObservedPage ?? []
                : previewPlots.FirstOrDefault(p => p.Signal.HierarchicalName == active.HierarchicalName)?.Changes ?? [];
            ulong? nearest = null;
            ulong best = ulong.MaxValue;
            foreach (ulong eventTick in observed.Select(t => t.Timestamp))
            {
                ulong difference = eventTick >= tick ? eventTick - tick : tick - eventTick;
                if (nearest is null || difference < best)
                { nearest = eventTick; best = difference; }
            }
            return nearest;
        }

        void SetSnappedMarker(bool markA)
        {
            ulong? tick = SnapToObserved(at);
            if (tick is null) setDiagnostic("No exact observed edge in this row/window; marker unchanged.");
            else if (markA) setMarkerA(tick);
            else setMarkerB(tick);
        }

        async Task ProbeCursorAsync()
        {
            if (!IsCurrentCapture() || !ReferenceEquals(cursorScope, _cursorScope)) return;
            if (cursorScope is null || checkedIndex is null || session is null || active is null ||
                !SimulationQueryScope.CanStartCursor(cursorScope, _cursorScope,
                    _probeOperation, _edgeOperation, _indexOperation, Props.Stale))
            {
                setDiagnostic("Blocked: select a signal and load a current SHA-checked index first.");
                return;
            }
            CancellationTokenSource op = new CancellationTokenSource();
            _probeOperation = op;
            _cursorRequestScope = cursorScope;
            bool CanCompleteProbe() => ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                SimulationQueryScope.CanCompleteCursor(cursorScope, _cursorScope, op, _probeOperation,
                    op.IsCancellationRequested, Props.Stale);
            setProbing(true);
            setProbe(null);
            try
            {
                string name = active.HierarchicalName;
                ulong tick = at;
                VcdIndexedCarryIn result = await Task.Run(() =>
                    PinnedVcdSummary.ReadCursorAsync(
                        checkedIndex, name, tick, op.Token), op.Token);
                if (!CanCompleteProbe()) return;
                setProbe(new ExactProbe(cursorScope, result));
                setDiagnostic(result.Complete
                    ? "Exact indexed cursor inspected; observation only, NOT verification."
                    : "Cursor probe Unresolved: bounded checkpoint scan limit; no value inferred.");
            }
            catch (OperationCanceledException) when (op.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (CanCompleteProbe())
                    setDiagnostic("Cursor probe Blocked: " + UiSafetyPolicy.Preview(ex.Message, 160));
            }
            finally
            {
                if (ReferenceEquals(_probeOperation, op))
                {
                    _cursorRequestScope = null;
                    _probeOperation = null;
                    setProbing(false);
                }
                op.Dispose();
            }
        }

        async Task LoadIndexAsync()
        {
            if (!current || !associated || artifact is null || session is null || _indexOperation is not null)
            {
                setDiagnostic("Blocked: exact unique admitted VCD artifact and current snapshot required.");
                return;
            }
            CancellationTokenSource op = new CancellationTokenSource();
            _indexOperation = op;
            setBusy(true);
            setDiagnostic("Checking captured VCD digest and building bounded index...");
            try
            {
                StudioWaveformArtifactSelection captured = StudioWaveformArtifactSelection.Capture(session, artifact);
                PinnedVcdIndex built = await Task.Run(
                    () => captured.CaptureVcdIndexAsync(session, op.Token), op.Token);
                if (!op.IsCancellationRequested && ReferenceEquals(Props.Session, session) &&
                    Props.Revision == revision && !Props.Stale && captured.IsCurrent(Props.Session) &&
                    built.Index.Catalog.Signals.SequenceEqual(timeline!.Catalog.Signals))
                {
                    setIndex(built);
                    setWindow(WaveformTickWindow.Fit(built.Index.LastTimestamp));
                    setExactPage(null);
                    setDiagnostic(built.Index.Timescale is null
                        ? "SHA-checked index loaded. No timescale: raw VCD ticks only."
                        : "SHA-checked index loaded; timescale parsed. No simulator/evidence claim.");
                }
                else if (!op.IsCancellationRequested)
                    setDiagnostic("Blocked: VCD identity or snapshot changed during indexing.");
            }
            catch (OperationCanceledException) when (op.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            {
                if (!op.IsCancellationRequested)
                {
                    setIndex(null);
                    setDiagnostic("Blocked: " + UiSafetyPolicy.Preview(ex.Message, 200));
                }
            }
            finally
            {
                if (ReferenceEquals(_indexOperation, op)) { _indexOperation = null; setBusy(false); }
                op.Dispose();
            }
        }

        async Task ReadExactAsync(VcdRangeCursor? continuation)
        {
            if (!IsCurrentCapture() || !ReferenceEquals(exactScope, _exactPageScope)) return;
            if (exactScope is null || checkedIndex is null || session is null || active is null ||
                _indexOperation is not null)
            { setDiagnostic("Blocked: first load an exact SHA-checked VCD index."); return; }
            CancellationTokenSource op = new CancellationTokenSource();
            _indexOperation = op;
            _exactPageRequestScope = exactScope;
            bool CanPublishPage() => ReferenceEquals(_indexOperation, op) &&
                ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                SimulationQueryScope.CanPublish(exactScope, _exactPageScope,
                    op.IsCancellationRequested, Props.Stale);
            setBusy(true);
            setExactPage(null);
            try
            {
                string name = active.HierarchicalName;
                WaveformTickWindow capturedWindow = visible;
                VcdRangePage result = await Task.Run(() => PinnedVcdSummary.ReadSignalPageAsync(
                    checkedIndex, name, capturedWindow.Start, capturedWindow.End, continuation, op.Token), op.Token);
                if (!CanPublishPage()) return;
                setExactPage(new ExactPage(exactScope, result));
                setDiagnostic(result.NextCursor is null
                    ? "Indexed page complete. Earlier unobserved values remain Unknown; not proof."
                    : "Indexed page truncated at 100 events; use Next page. Partial page is NOT the full waveform.");
            }
            catch (OperationCanceledException) when (op.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            { if (CanPublishPage()) setDiagnostic("Indexed read Blocked: " + UiSafetyPolicy.Preview(ex.Message, 200)); }
            finally
            {
                if (ReferenceEquals(_indexOperation, op))
                {
                    _exactPageRequestScope = null;
                    _indexOperation = null;
                    setBusy(false);
                }
                op.Dispose();
            }
        }

        return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
            WorkspaceChrome.Header("Simulation · Waveforms",
                artifact?.Artifact.RelativePath.EndsWith(".sample.vcd", StringComparison.OrdinalIgnoreCase) == true
                    ? "Sample VCD · demonstration only · raw ticks unless indexed timescale is SHA-checked"
                    : "Published VCD observations · raw ticks unless indexed timescale is SHA-checked", Props.Stale).Grid(row: 0, column: 0),
            (session is null
                ? WorkspaceChrome.Empty("No project", "Open an admitted studio.project.json.")
                : timeline is null || session.Signals is null || timeline.Catalog.Signals.Count == 0
                    ? WorkspaceChrome.Empty("No admitted waveform",
                        "Open a project with a published VCD artifact; simulation is NotRun/Unknown.")
                    : Props.Stale
                        ? WorkspaceChrome.Empty("Stale snapshot",
                            "Reload the admitted publication. No stale indexed rows will be displayed.")
                        : model is null
                            ? WorkspaceChrome.Empty(error ?? "Preparing waveform projection",
                                "Worker is preparing a bounded read-only VCD projection.")
                            : !associated
                                ? WorkspaceChrome.Empty("Blocked: ambiguous VCD identity",
                                    "Require unique admitted VCD name, SHA-256 and size matching preview.")
                                : ScrollView(VStack(8,
                                    Props.SelectedHwirNode is null ? TextBlock("") :
                                        TextBlock(mappedScope is null
                                            ? "HWIR selection · no linked VCD scope. Browse captured signals manually."
                                            : "HWIR → VCD · " + moduleId + " → " + mappedScope)
                                            .FontSize(12),
                                    ToolRow(
                                        Button(compactViewport
                                                ? showSignalBrowser ? "Show waveform" : "Show signals"
                                                : showSignalBrowser ? "Hide signals" : "Show signals",
                                            () => setShowSignalBrowser(!showSignalBrowser)),
                                        Button("Fit", () => setWindow(WaveformTickWindow.Fit(last)))
                                            .AutomationName("Fit indexed or preview tick range"),
                                        Button("Zoom +", () => setWindow(visible.Zoom(at, last, true)))
                                            .AutomationName("Zoom time around cursor"),
                                        Button("Zoom −", () => setWindow(visible.Zoom(at, last, false)))
                                            .AutomationName("Zoom time out around cursor"),
                                        Button("◀", () => setWindow(visible.Pan(last, false)))
                                            .AutomationName("Pan earlier in VCD time"),
                                        Button("▶", () => setWindow(visible.Pan(last, true)))
                                            .AutomationName("Pan later in VCD time"),
                                        TextBox(tickInput, setTickInput, placeholderText: "Raw tick")
                                            .Width(116).AutomationName("Unsigned VCD tick, not nanoseconds"),
                                        Button("Go", () =>
                                        {
                                            if (WaveformPreviewIndex.TryTick(tickInput, last, out ulong tick))
                                                Seek(tick);
                                            else setDiagnostic("Blocked: invalid/out-of-range unsigned VCD tick.");
                                        }).AutomationName("Go to exact tick"),
                                        Button("Prev edge", () => Jump(false))
                                            .IsEnabled(active is not null && !seekingEdge && !probing && !busy)
                                            .AutomationName("Previous exact observed VCD tick, including indexed pages"),
                                        Button("Next edge", () => Jump(true))
                                            .IsEnabled(active is not null && !seekingEdge && !probing && !busy)
                                            .AutomationName("Next exact observed VCD tick, including indexed pages"),
                                        Button("Index VCD", () => _ = LoadIndexAsync())
                                            .IsEnabled(!busy && checkedIndex is null)
                                            .AutomationName("Read SHA-checked VCD index; starts no simulator")
                                    ),
                                    HStack(8,
                                        TextBlock("VCD " + visible.Start + "–" + visible.End + " ticks")
                                            .Bold().FontSize(12),
                                        TextBlock(checkedIndex is null
                                            ? (timeline.Truncated ? "PREVIEW TRUNCATED; tail inaccessible until indexing" :
                                                "Preview, no timebase")
                                            : exact is null ? "Indexed rows loading / Blocked"
                                            : exact.Rows.Any(r => !r.PageComplete || !r.CarryIn.Complete)
                                                ? "PARTIAL or unknown carry-in — zoom for exact intervals"
                                                : "SHA-checked multirow index")
                                            .FontSize(11).Opacity(0.75)),
                                            TextBlock(gtkWaveDiagnostic ?? (gtkWavePreviewCurrent
                                                ? "GTKWave preview is bound to this publication, VCD SHA-256 and inspected tool profile."
                                                : gtkWaveProfileIdentity is null
                                                    ? "GTKWave preview is unavailable: configure one valid pinned executable and runtime map in Tool Center."
                                                    : toolProfile.Pins.Any(pin => pin.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase) &&
                                                        pin.Readiness == ToolReadiness.Inspected)
                                                        ? "GTKWave remains NotRun. Prepare a digest-bound preview; preparation never launches a process."
                                                        : "GTKWave remains NotRun. Inspect the pinned executable in Tool Center before preparing a preview.")).FontSize(11),
                                            HStack(6,
                                                Button("Prepare GTKWave preview",
                                                    () => _ = PrepareGtkWaveAsync())
                                                    .IsEnabled(gtkWaveCanPrepare && !gtkWaveBusy)
                                                    .AutomationName("Prepare exact GTKWave preview without launching"),
                                                gtkWavePreviewCurrent
                                                    ? Button("Open in GTKWave…", () => _ = OpenGtkWaveAsync())
                                                        .IsEnabled(!gtkWaveBusy && Props.OpenGtkWave is not null)
                                                        .AutomationName("Explicitly open the reviewed VCD in pinned GTKWave")
                                                    : Empty(),
                                                gtkWaveBusy
                                                    ? Button("Cancel", () =>
                                                    {
                                                        if (!CurrentGtkWave() || _gtkWaveOperation is null) return;
                                                        setGtkWaveDiagnostic("Cancellation requested · waiting for launch task; viewer handoff may already have occurred.");
                                                        _gtkWaveOperation.Cancel();
                                                    })
                                                        .AutomationName("Cancel GTKWave preview or launch")
                                                    : Empty()),
                                    Expander("Transitions, range and export", VStack(5,
                                        ToolRow(
                                            Button("Read selected page", () => _ = ReadExactAsync(null))
                                                .IsEnabled(!busy && checkedIndex is not null && active is not null),
                                            Button("Next page", () => _ = ReadExactAsync(pageData?.Page.NextCursor))
                                                .IsEnabled(!busy && pageData?.Page.NextCursor is not null),
                                            Button(textFallback ? "Hide transitions" : "Transitions table",
                                                () => setTextFallback(!textFallback)),
                                            Button(details ? "Hide details" : "Details / provenance",
                                                () => setDetails(!details)),
                                            Button("Bookmark", () =>
                                            {
                                                if (!bookmarks.Contains(at) && bookmarks.Count < 8)
                                                    setBookmarks([.. bookmarks, at]);
                                            }).AutomationName("Bookmark raw tick in current snapshot"),
                                            Button("Range start", () => setRangeStart(at)),
                                            Button("Range end", () => setRangeEnd(at)),
                                            Button("Zoom range", () => ZoomToWindow(selectedWindow))
                                                .IsEnabled(selectedWindow is not null)
                                                .AutomationName("Zoom shared waveform time axis to selected raw-tick range")),
                                        ToolRow(
                                            ForEach(bookmarks.Take(8), tick =>
                                                Button("@" + tick, () => Seek(tick))
                                                    .AutomationName("Go to UI-only tick bookmark " + tick)
                                                    .WithKey(tick.ToString())),
                                            TextBlock(rangeStart is not null && rangeEnd is not null
                                                ? "UI-only selection " + Math.Min(rangeStart.Value, rangeEnd.Value) +
                                                    "–" + Math.Max(rangeStart.Value, rangeEnd.Value) + " ticks"
                                                : "Time-range selection: not set").FontSize(11)),
                                        ToolRow(
                                            Button("Copy visible transitions as CSV", () => CopyVisibleTransitions(false))
                                                .IsEnabled(!exportBusy && indexedActive is { PageComplete: true } csvRow &&
                                                    csvRow.ObservedPage.Count is > 0 and <= WaveformIndexedViewport.MaxCsvTransitions)
                                                .AutomationName("Copy current indexed signal transitions with source SHA"),
                                            Button("Copy transition SVG markup", () => CopyVisibleTransitions(true))
                                                .IsEnabled(!exportBusy && indexedActive is { PageComplete: true } svgRow &&
                                                    svgRow.ObservedPage.Count is > 0 and <= WaveformIndexedViewport.MaxCsvTransitions)
                                                .AutomationName("Copy static indexed transition SVG markup with source SHA"),
                                            TextBlock("Clipboard includes the selected signal name and SHA-256. " +
                                                "UI-derived, Unqualified.").FontSize(11)),
                                        ToolRow(
                                            Button("Save transitions CSV…", () => _ = SaveVisibleTransitionsAsync(false))
                                                .IsEnabled(!exportBusy && indexedActive is { PageComplete: true } saveCsv &&
                                                    saveCsv.ObservedPage.Count is > 0 and <= WaveformIndexedViewport.MaxCsvTransitions)
                                                .AutomationName("Save current indexed signal transitions as CSV"),
                                            Button("Save transition SVG…", () => _ = SaveVisibleTransitionsAsync(true))
                                                .IsEnabled(!exportBusy && indexedActive is { PageComplete: true } saveSvg &&
                                                    saveSvg.ObservedPage.Count is > 0 and <= WaveformIndexedViewport.MaxCsvTransitions)
                                                .AutomationName("Save current indexed signal transitions as SVG"),
                                            TextBlock(exportBusy
                                                ? "Export destination picker pending; dismiss it before another export."
                                                : "Includes signal name and SHA-256; new local file only. UI-derived, Unqualified.")
                                                .FontSize(11)),
                                            textFallback
                                            ? TransitionTable(active, indexedActive, pageData, plots) : Empty())),
                                    details
                                        ? (Element)VStack(3,
                                            TextBlock("Published observation, execution origin unproven; " +
                                                "independent verification NotRun/Unqualified.").FontSize(11),
                                            TextBlock("Project " + UiSafetyPolicy.Preview(session.Project.ProjectId, 64) +
                                                " · Artifact " + UiSafetyPolicy.Preview(artifact!.Artifact.Id, 64) +
                                                " · SHA-256 " + artifact.ActualSha256 +
                                                " · bytes " + artifact.ActualSize).FontSize(11),
                                            TextBlock(checkedIndex is null
                                                ? "Timebase Unknown · preview ticks only"
                                                : checkedIndex.Index.Timescale is null
                                                    ? "Pinned VCD has no timescale; raw ticks only."
                                                    : "Pinned timescale " +
                                                        checkedIndex.Index.Timescale.Magnitude + " " +
                                                        checkedIndex.Index.Timescale.Unit +
                                                        "; exact integer unit conversion only.").FontSize(11),
                                            TextBlock("Candidate retire / first mismatch: Unmapped; missing exact " +
                                                "RTL digest, Golden oracle, clock/reset, signal map, retire IDs and timebase.")
                                                .FontSize(11),
                                            TextBlock(diagnostic).FontSize(11),
                                            WorkspaceChrome.Disclaimer())
                                        : TextBlock(diagnostic).FontSize(11).Opacity(0.65),
                                    Grid(
                                        columns: waveformColumns,
                                        rows: [GridSize.Auto],
                                        showSignalBrowser ? SignalBrowser(hierarchy!, choices, hasNextSignals, browser is null,
                                            browser?.Error, pinNames,
                                            signalPage, scopePage, scope, query,
                                            setQuery, setSignalPage, setScopePage, setScope, Pin, RevealPinned,
                                            compactViewport)
                                            .Grid(row: 0, column: 0) : Empty(),
                                        (compactViewport && showSignalBrowser ? Empty() : ScrollView(VStack(6,
                                            HStack(6,
                                                TextBlock(pinNames.Length == 0 ? "No pinned signals" :
                                                    "Pinned " + pinNames.Length + " · rows " +
                                                    (pinnedPage * WaveformIndexedViewport.RowsPerPage + 1) +
                                                    "–" + Math.Min(pinNames.Length,
                                                        (pinnedPage + 1) * WaveformIndexedViewport.RowsPerPage))
                                                    .Bold().FontSize(11),
                                                Button("Rows ◀", () => setPinnedPage(Math.Max(0, pinnedPage - 1)))
                                                    .IsEnabled(pinnedPage > 0),
                                                Button("Rows ▶", () => setPinnedPage(pinnedPage + 1))
                                                    .IsEnabled((pinnedPage + 1) *
                                                        WaveformIndexedViewport.RowsPerPage < pinNames.Length)),
                                            Border(ScrollView(VStack(2,
                                                Track(
                                                    TextBlock("PINNED SIGNAL / WIDTH").Bold().FontSize(11)
                                                        .Padding(6).VAlign(VerticalAlignment.Center),
                                                    DrawRuler(visible, at, markerA, markerB, timebase, plotWidth),
                                                    plotWidth),
                                                ForEach(plots, plot =>
                                                    Track(HStack(1,
                                                        Button((plot.Signal.HierarchicalName == active?.HierarchicalName ? "● " : "") +
                                                            UiSafetyPolicy.Preview(plot.Signal.HierarchicalName.Split('.').Last(), 22) +
                                                            " [" + plot.Signal.Width + "]",
                                                            () => setSelected(plot.Signal.HierarchicalName))
                                                            .Width(169).Height(TrackHeight).Padding(4)
                                                            .ToolTip(plot.Signal.HierarchicalName)
                                                            .AutomationName("Inspect exact signal " +
                                                                plot.Signal.HierarchicalName),
                                                        Button("↑", () => MovePin(plot.Signal.HierarchicalName, true))
                                                            .Width(27).Height(36)
                                                            .AutomationName("Move pinned row up " +
                                                                plot.Signal.HierarchicalName),
                                                        Button("↓", () => MovePin(plot.Signal.HierarchicalName, false))
                                                            .Width(27).Height(36)
                                                            .AutomationName("Move pinned row down " +
                                                                plot.Signal.HierarchicalName)),
                                                        DrawWaveform(plot, visible, at, markerA, markerB,
                                                            exact?.Rows.FirstOrDefault(r =>
                                                                r.Signal.HierarchicalName ==
                                                                    plot.Signal.HierarchicalName)?.Completeness,
                                                            plotWidth), plotWidth)
                                                        .WithKey(plot.Signal.HierarchicalName + "|" + plot.Signal.VcdCode)),
                                                plots.Length == 0
                                                    ? TextBlock(checkedIndex is not null
                                                        ? "Reading indexed rows; no preview is extrapolated." :
                                                        "No pinned signals on this page.")
                                                    : Empty()
                                            )).ContentOrientation(ScrollingContentOrientation.Horizontal)
                                                .HorizontalScrollMode(ScrollingScrollMode.Enabled))
                                                .Background(Theme.CardBackground)
                                                .OnSizeChanged((_, args) =>
                                                {
                                                    double width = Math.Clamp(args.NewSize.Width - SignalColumnWidth - 2, 220, 1600);
                                                    if (double.IsFinite(width) &&
                                                        Math.Abs(width - plotWidth) >= 2)
                                                        setPlotWidth(width);
                                                })
                                                .AutomationName("Synchronized read-only waveform ruler and indexed rows"),
                                            ToolRow(
                                                TextBlock("Cursor " + WaveformIndexedViewport.FormatTick(at, timebase))
                                                    .Bold().FontSize(12),
                                                Button("Snap A", () => SetSnappedMarker(true))
                                                    .AutomationName("Set A to actual observed edge"),
                                                Button("Snap B", () => SetSnappedMarker(false))
                                                    .AutomationName("Set B to actual observed edge"),
                                                Button("Go to A", () => GoToMarker(markerA))
                                                    .IsEnabled(markerA is { } aTick && aTick <= last)
                                                    .AutomationName("Go to marker A raw tick"),
                                                Button("Go to B", () => GoToMarker(markerB))
                                                    .IsEnabled(markerB is { } bTick && bTick <= last)
                                                    .AutomationName("Go to marker B raw tick"),
                                                Button("Zoom A/B", () => ZoomToWindow(markerWindow))
                                                    .IsEnabled(markerWindow is not null)
                                                    .AutomationName("Zoom shared waveform axis between markers A and B"),
                                                Button("Clear A/B", () => { setMarkerA(null); setMarkerB(null); }),
                                                TextBlock("Δ " + (markerA is not null && markerB is not null
                                                    ? WaveformIndexedViewport.FormatTick(
                                                        markerA >= markerB ? markerA.Value - markerB.Value :
                                                        markerB.Value - markerA.Value, timebase)
                                                    : "—")).FontSize(12)),
                                            TextBlock(active is null ? "Select a pinned signal to inspect." :
                                                "Signal " + UiSafetyPolicy.Preview(active.HierarchicalName, 45) +
                                                " · code=" + UiSafetyPolicy.Preview(active.VcdCode, 16) +
                                                " · width=" + active.Width + " · value@" + at + "=" +
                                                cursorDescription)
                                                .FontFamily("Cascadia Mono").FontSize(12).TextWrapping(TextWrapping.Wrap),
                                            active is null ? Empty() :
                                                VStack(2,
                                                    TextBlock(tickObservationDescription)
                                                        .FontSize(11).TextWrapping(TextWrapping.Wrap)
                                                        .AutomationName("Selected signal before and after preview tick"),
                                                    TextBlock("Raw observations only; no clock cycle, reset/enable behavior or reference comparison established.")
                                                        .FontSize(11).Opacity(0.72).TextWrapping(TextWrapping.Wrap)),
                                            VStack(3,
                                                TextBlock(clock is null ? "Clock candidate: not selected" :
                                                    "Clock candidate: " + UiSafetyPolicy.Preview(clock.SignalName, 100))
                                                    .FontSize(12).TextWrapping(TextWrapping.Wrap),
                                                ToolRow(
                                                    Button("Use selected signal as clock", SelectClock)
                                                        .IsEnabled(current && associated && active is { Width: 1 })
                                                        .AutomationName("Choose exact one-bit preview signal as local clock candidate"),
                                                    Button("Clear clock", () => { setClockSelection(null); setShowClockSamples(false); })
                                                        .IsEnabled(clock is not null),
                                                    Button("Prev rising", () => SeekClock(previousRising))
                                                        .IsEnabled(clockNavigationEnabled && previousRising is not null),
                                                    Button("Next rising", () => SeekClock(nextRising))
                                                        .IsEnabled(clockNavigationEnabled && nextRising is not null),
                                                    Button("Prev falling", () => SeekClock(previousFalling))
                                                        .IsEnabled(clockNavigationEnabled && previousFalling is not null),
                                                    Button("Next falling", () => SeekClock(nextFalling))
                                                        .IsEnabled(clockNavigationEnabled && nextFalling is not null)),
                                                Button(showClockSamples ? "Hide clock observations" : "Show clock observations",
                                                        () => setShowClockSamples(!showClockSamples))
                                                    .IsEnabled(clock is not null)
                                                    .AutomationName("Toggle before and after observations for the visible pinned signals"),
                                                showClockSamples && clock is not null
                                                    ? ToolRow(
                                                        Button("Read indexed observations", () => _ = ReadIndexedClockAsync())
                                                            .IsEnabled(clockQuery is not null && !busy && !probing && !seekingEdge)
                                                            .AutomationName("Read SHA-checked before and after observations at current tick"),
                                                        TextBlock(clockQuery is null ? "Load a current SHA-checked index." :
                                                            _clockRequestScope is not null ? "Reading bounded exact point..." :
                                                            "On-demand full-capture point only; incomplete rows refuse the whole result.")
                                                            .FontSize(11).TextWrapping(TextWrapping.Wrap))
                                                    : Empty(),
                                                ClockSamplesPanel(),
                                                TextBlock("Known single-event logic edges inside the bounded preview only. " +
                                                    "No inferred clock period or cycle numbering; full indexed tail is not searched.")
                                                    .FontSize(11).Opacity(0.72).TextWrapping(TextWrapping.Wrap)),
                                            HStack(6,
                                                Button("Probe exact tick", () => _ = ProbeCursorAsync())
                                                    .IsEnabled(!busy && !probing && !seekingEdge && checkedIndex is not null &&
                                                        active is not null)
                                                    .AutomationName("SHA-revalidate and inspect exact VCD value at cursor"),
                                                TextBlock(seekingEdge ? "Finding exact adjacent observed tick..." :
                                                    probing ? "Checking indexed VCD bytes..." :
                                                    pinnedProbe is not null ? "SHA-checked cursor observation" :
                                                    checkedIndex is null ? "Preview observations only" :
                                                    cursorReading.State == WaveformCursorState.Unresolved
                                                        ? "Click Probe for exact value beyond indexed page"
                                                        : "Indexed visible row")
                                                        .FontSize(11).Opacity(0.72)),
                                            TextBlock(active is null ? "" : hierarchy!.AliasNotice(active.VcdCode))
                                                .FontSize(11).Opacity(0.75)
                                        ))).Grid(row: 0, column: 1)
                                    )
                                ).Padding(8))).Grid(row: 1, column: 0)
        ).OnSizeChanged((_, args) =>
        {
            bool nextCompact = SimulationWorkspaceLayoutProjection.ResolveCompact(
                args.NewSize.Width, compactViewport);
            if (nextCompact != compactViewport)
                setCompactViewport(nextCompact);
        });
    }

    private static Element ToolRow(params Element[] children) =>
        ScrollView(HStack(6, children))
            .ContentOrientation(ScrollingContentOrientation.Horizontal)
            .HorizontalScrollMode(ScrollingScrollMode.Enabled);

    private static Element Track(Element label, Element plot, double width) =>
        Grid(columns: [GridSize.Px(SignalColumnWidth), GridSize.Px(width)],
            rows: [GridSize.Px(TrackHeight)],
            label.Grid(row: 0, column: 0), plot.Grid(row: 0, column: 1));

    private static Element SignalBrowser(WaveformSignalHierarchy hierarchy,
        StudioSignalDescription[] choices, bool hasNext, bool searching,
        string? searchError, IReadOnlyList<string> pins, int page, int scopePage,
        string scope, string query, Action<string> search, Action<int> move,
        Action<int> moveScope, Action<string> chooseScope, Action<StudioSignalDescription> pin,
        Action<StudioSignalDescription> reveal, bool compact)
    {
        IReadOnlyList<string> scopes = hierarchy.Children(scope);
        Element browser = VStack(3,
            TextBlock("SIGNAL TREE / PINS").Bold().FontSize(11),
            HStack(3,
                Button("Root", () => { chooseScope(""); moveScope(0); move(0); })
                    .AutomationName("Navigate to root scope"),
                Button("Parent", () =>
                {
                    chooseScope(WaveformSignalHierarchy.Parent(scope) ?? "");
                    moveScope(0);
                    move(0);
                }).IsEnabled(scope.Length > 0)),
            TextBlock(scope.Length == 0 ? "Root scopes" : UiSafetyPolicy.Preview(scope, 30))
                .FontFamily("Cascadia Mono").FontSize(11),
            HStack(3,
                Button("◀", () => moveScope(Math.Max(0, scopePage - 1)))
                    .IsEnabled(scopePage > 0),
                TextBlock("Scopes " + (scopePage + 1)).FontSize(11),
                Button("▶", () => moveScope(scopePage + 1))
                    .IsEnabled((scopePage + 1) * 3 < scopes.Count)),
            ForEach(scopes.Skip(scopePage * 3).Take(3), child =>
                Button("▸ " + UiSafetyPolicy.Preview(
                    child[(child.LastIndexOf('.') + 1)..], 24), () =>
                    {
                        chooseScope(child);
                        moveScope(0);
                        move(0);
                    }).Width(188).MinHeight(32)
                    .AutomationName("Open signal scope " + child)
                    .WithKey(child)),
            TextBox(query, text => { search(text); move(0); },
                placeholderText: "Signal or code:!")
                .Width(188).AutomationName("Find exact hierarchical signal or VCD code"),
            HStack(3,
                Button("Prev", () => move(Math.Max(0, page - 1))).IsEnabled(page > 0),
                TextBlock("Signals " + (page + 1)).FontSize(11),
                Button("Next", () => move(page + 1)).IsEnabled(hasNext)),
            searching ? TextBlock("Searching admitted signal catalog…").FontSize(11) :
                searchError is not null ? TextBlock(searchError).FontSize(11) :
                choices.Length == 0 ? TextBlock("No signal matches. Change scope or search.").FontSize(11) :
                Empty(),
            ForEach(choices, s =>
            {
                bool pinned = pins.Contains(s.HierarchicalName, StringComparer.Ordinal);
                string label = UiSafetyPolicy.Preview(s.HierarchicalName, 23);
                return HStack(4,
                    Button(label, () =>
                    {
                        if (pinned) reveal(s);
                        else pin(s);
                    }).Width(154).MinHeight(32)
                        .AutomationName((pinned ? "Reveal pinned " : "Pin and reveal ") +
                            s.HierarchicalName + ", code " + s.VcdCode + ", width " + s.Width),
                    pinned ? Button("−", () => pin(s)).Width(30).MinHeight(32)
                        .AutomationName("Unpin " + s.HierarchicalName) : Empty())
                    .WithKey(s.HierarchicalName + "|" + s.VcdCode);
            }),
            hierarchy.ScopeTruncated
                ? TextBlock("Scope tree bounded; more scopes not materialized.").FontSize(10)
                : Empty()
        );
        Element constrainedBrowser = ScrollView(browser).Height(SignalBrowserHeight);
        return compact ? constrainedBrowser : constrainedBrowser.Width(194);
    }

    private static Element DrawRuler(WaveformTickWindow window, ulong cursor, ulong? a,
        ulong? b, VcdTimescale? timebase, double width)
    {
        IReadOnlyList<WaveformRulerMark> marks =
            WaveformRulerProjection.Build(window, width, timebase);
        List<Element> elements = new(marks.Count * 2 + 4);
        foreach (WaveformRulerMark mark in marks)
        {
            elements.Add(PlotRule(Math.Min(mark.X, width - 1), 20, 1, 14,
                "TextFillColorPrimaryBrush"));
            elements.Add(TextBlock(mark.VisibleLabel).FontSize(10)
                .ToolTip(mark.Label).AutomationName("Exact VCD time " + mark.Label)
                .Canvas(mark.LabelLeft, 2));
        }
        Markers(elements, window, cursor, a, b, width);
        return Canvas(elements.ToArray()).Width(width).Height(36)
            .AutomationName("Shared VCD tick ruler");
    }

    private static Element DrawWaveform(WaveformPreviewRow row, WaveformTickWindow window,
        ulong cursor, ulong? a, ulong? b, string? indexedStatus, double width)
    {
        List<Element> elements = new List<Element>();
        if (row.Dense)
            elements.Add(TextBlock(indexedStatus ?? ("DENSE: " + row.ObservedTransitions +
                " transitions. Zoom in; no edge decimation.")).FontSize(11));
        else
        {
            foreach (WaveformSegment span in row.Segments)
            {
                double x1 = WaveformPreviewIndex.X(span.Start, window, (int)width);
                double x2 = WaveformPreviewIndex.X(span.End, window, (int)width);
                string logic = WaveformPreviewIndex.Logic(span.Value, row.Signal.Width);
                double y = logic == "1" ? 3 : logic == "0" ? 29 : 16;
                if (x2 > x1)
                    elements.Add(PlotRule(x1, y, x2 - x1, 2, "TextFillColorPrimaryBrush"));
                if ((logic is "X" or "Z" or "X/Z" or "?" or "BUS") && x2 - x1 >= 24)
                    elements.Add(TextBlock(logic).FontSize(10).Canvas(x1 + 3, 19));
            }
            foreach (StudioVcdTransition transition in row.Changes)
            {
                double x = WaveformPreviewIndex.X(transition.Timestamp, window, (int)width);
                elements.Add(PlotRule(Math.Min(x, width - 1), 3, 1, 27,
                    "TextFillColorPrimaryBrush"));
            }
        }
        Markers(elements, window, cursor, a, b, width);
        return Canvas(elements.ToArray()).Width(width).Height(36)
            .AutomationName("Waveform " + row.Signal.HierarchicalName +
                ", " + row.ObservedTransitions + " exact observed changes" +
                (row.Dense ? ", dense / partial; no interpolated edges" : ""));
    }

    private static Element PlotRule(double x, double y, double width, double height, string brushKey) =>
        Border(Empty()).Background(Theme.Ref(brushKey)).Width(width).Height(height).Canvas(x, y);

    private static void Markers(List<Element> elements, WaveformTickWindow window,
        ulong cursor, ulong? a, ulong? b, double width)
    {
        foreach (ulong? tick in new ulong?[] { cursor, a, b })
        {
            if (tick is not { } value || value < window.Start || value > window.End) continue;
            double x = WaveformPreviewIndex.X(value, window, (int)width);
            elements.Add(PlotRule(Math.Min(x, width - 1), 0, 1, 34,
                "AccentTextFillColorPrimaryBrush"));
        }
    }

    private static Element TransitionTable(StudioSignalDescription? active,
        WaveformIndexedRow? indexed, ExactPage? page, WaveformPreviewRow[] previews)
    {
        IReadOnlyList<StudioVcdTransition> events = page?.Page.Transitions ??
            indexed?.ObservedPage ??
            previews.FirstOrDefault(p => p.Signal.HierarchicalName == active?.HierarchicalName)?.Changes ??
            [];
        (StudioVcdTransition Transition, int Ordinal)[] cells = events.Take(100).Select((transition, ordinal) =>
            (Transition: transition, Ordinal: ordinal)).ToArray();
        return Border(ScrollView(VStack(3,
            TextBlock(active is null ? "Select a signal for exact transitions." :
                "Observed transition table · " + UiSafetyPolicy.Preview(active.HierarchicalName, 64) +
                " · " + cells.Length + " observed page events · " +
                (page?.Page.NextCursor is not null || indexed is { PageComplete: false }
                    ? "PARTIAL; continuation required" : "bounded window"))
                .Bold().FontSize(12),
            indexed is null ? Empty() :
                TextBlock(indexed.Completeness).FontSize(11),
            ForEach(cells, cell =>
                TextBlock(cell.Transition.Timestamp + " ticks | code=" +
                    UiSafetyPolicy.Preview(cell.Transition.VcdCode, 20) + " | " +
                    UiSafetyPolicy.Preview(cell.Transition.Value, 64))
                    .FontFamily("Cascadia Mono").FontSize(11)
                    .AutomationName("Observed transition at raw tick " +
                        cell.Transition.Timestamp + " value " + cell.Transition.Value)
                    .WithKey(cell.Ordinal.ToString()))
        )).Height(190)).Background(Theme.CardBackground);
    }
}
