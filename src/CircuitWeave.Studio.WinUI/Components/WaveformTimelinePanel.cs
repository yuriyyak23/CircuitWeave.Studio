using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record WaveformTimelinePanelProps(StudioWorkspaceSession Workspace, string? SnapshotWarning,
    long SnapshotRevision = 0, Action<StudioWaveformArtifactSelection?>? OpenApprovedViewer = null);

internal static class WaveformTimelineSourceSelection
{
    internal static StudioArtifactInspection? FindExactVcd(
        IEnumerable<StudioArtifactInspection> artifacts, string sourceName)
    {
        if (string.IsNullOrWhiteSpace(sourceName)) return null;
        StudioArtifactInspection[] matches = artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.VcdWaveform &&
            string.Equals(Path.GetFileName(a.AbsolutePath), sourceName, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
}

/// <summary>Read-only bounded digital timing view. Existing Workbench transition pages stay below as fallback.</summary>
internal sealed class WaveformTimelinePanel : Component<WaveformTimelinePanelProps>
{
    private CancellationTokenSource? _indexOperation;

    public override Element Render()
    {
        StudioWorkspaceSession workspace = Props.Workspace;
        long revision = Props.SnapshotRevision;
        StudioSignalCatalog catalog = workspace.Signals!;
        StudioVcdTimeline? timeline = workspace.Timeline;
        (LoadedWaveformProjection? prepared, Action<LoadedWaveformProjection?>? setPrepared) =
            UseState<LoadedWaveformProjection?>(null);
        // O(events) grouping/sorting must never run inside Reactor Render.
        bool projectionCurrent = prepared is { } ready &&
            ReferenceEquals(ready.Workspace, workspace) &&
            ready.Revision == revision &&
            ReferenceEquals(ready.Timeline, timeline);
        WaveformTimelineProjection? projection = projectionCurrent ? prepared!.Projection : null;
        WaveformSignalHierarchy? hierarchy = projectionCurrent ? prepared!.Hierarchy : null;
        UseEffect(() =>
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            setPrepared?.Invoke(null);
            async Task PrepareAsync()
            {
                try
                {
                    (WaveformTimelineProjection model, WaveformSignalHierarchy tree) =
                        await Task.Run(() => (
                            WaveformTimelineProjection.Create(timeline),
                            WaveformSignalHierarchy.Build(catalog)), cancellation.Token);
                    if (!cancellation.IsCancellationRequested &&
                        ReferenceEquals(Props.Workspace, workspace) &&
                        Props.SnapshotRevision == revision)
                        setPrepared?.Invoke(new LoadedWaveformProjection(workspace, revision, timeline, model, tree));
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            }
            _ = PrepareAsync();
            return () => { cancellation.Cancel(); cancellation.Dispose(); };
        }, workspace, revision, timeline);
        // The 100k-signal scope/alias index is built off-dispatcher with the
        // transition projection; neither grouping nor sorting runs in Render.
        IReadOnlyDictionary<string, StudioSignalDescription> signalLookup =
            hierarchy?.UniqueSignals ?? EmptySignalLookup;
        (StudioWorkspaceSession? owner, Action<StudioWorkspaceSession?>? setOwner) = UseState<StudioWorkspaceSession?>(workspace);
        (long ownerRevision, Action<long>? setOwnerRevision) = UseState(revision);
        (string? selected, Action<string?>? setSelected) = UseState<string?>(null);
        (IReadOnlyList<string> pinned, Action<IReadOnlyList<string>>? setPinned) =
            UseState<IReadOnlyList<string>>(Array.Empty<string>());
        (string? search, Action<string>? setSearch) = UseState("");
        (string? scope, Action<string?>? setScope) = UseState<string?>(null);
        (int page, Action<int>? setPage) = UseState(0);
        (int scopePage, Action<int>? setScopePage) = UseState(0);
        (int zoom, Action<int>? setZoom) = UseState(0);
        (ulong offset, Action<ulong>? setOffset) = UseState(0UL);
        (ulong cursor, Action<ulong>? setCursor) = UseState(0UL);
        (ulong? markerA, Action<ulong?>? setMarkerA) = UseState<ulong?>(null);
        (ulong? markerB, Action<ulong?>? setMarkerB) = UseState<ulong?>(null);
        (string? goText, Action<string>? setGoText) = UseState("0");
        (string? format, Action<string>? setFormat) = UseState("bin");
        (PinnedVcdIndex? pinnedIndex, Action<PinnedVcdIndex?>? setPinnedIndex) = UseState<PinnedVcdIndex?>(null);
        (bool indexedMode, Action<bool>? setIndexedMode) = UseState(false);
        (IndexedViewport? indexedPage, Action<IndexedViewport?>? setIndexedPage) = UseState<IndexedViewport?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string? diagnostic, Action<string>? setDiagnostic) = UseState("UI projection only; independent verification NotRun.");
        (string? selfCheck, Action<string>? setSelfCheck) = UseState("NotRun");
        (bool checkingModel, Action<bool>? setCheckingModel) = UseState(false);

        bool current = ReferenceEquals(owner, workspace) && ownerRevision == revision;
        UseEffect(() =>
        {
            setOwner?.Invoke(workspace);
            setOwnerRevision?.Invoke(revision);
            setSelected?.Invoke(null);
            setPinned?.Invoke(Array.Empty<string>());
            setSearch?.Invoke("");
            setScope?.Invoke(null);
            setPage?.Invoke(0);
            setScopePage?.Invoke(0);
            setZoom?.Invoke(0);
            setOffset?.Invoke(0);
            setCursor?.Invoke(0);
            setMarkerA?.Invoke(null);
            setMarkerB?.Invoke(null);
            setPinnedIndex?.Invoke(null);
            setIndexedMode?.Invoke(false);
            setIndexedPage?.Invoke(null);
            setBusy?.Invoke(false);
            setCheckingModel?.Invoke(false);
            setSelfCheck?.Invoke("NotRun");
            setDiagnostic?.Invoke("Snapshot changed: UI selections cleared; proof NotRun.");
            return () => { _indexOperation?.Cancel(); _indexOperation = null; };
        }, workspace, revision);

        // Never reuse preferences, markers, or indexed bytes on another snapshot instance.
        string? activeName = current ? selected : null;
        IReadOnlyList<string> activePins = current ? pinned : Array.Empty<string>();
        string? activeSearch = current ? search : "";
        string? activeScope = current ? scope : null;
        int activePage = current ? page : 0;
        int activeZoom = current ? zoom : 0;
        ulong activeOffset = current ? offset : 0;
        ulong activeCursor = current ? cursor : 0;
        ulong? activeA = current ? markerA : null, activeB = current ? markerB : null;
        PinnedVcdIndex? checkedIndex = current ? pinnedIndex : null;
        bool indexed = current && indexedMode && checkedIndex is not null;
        VcdTimescale? scale = checkedIndex?.Index.Timescale;

        // Without an explicitly indexed viewport, the published 100k preview is
        // the only admitted transition data. Never invent a steady tail.
        ulong last = indexed ? checkedIndex!.Index.LastTimestamp : timeline?.LastTimestamp ?? 0UL;
        if (!indexed && timeline is { Truncated: true, Transitions.Count: > 0 })
            last = Math.Min(last, timeline.Transitions[timeline.Transitions.Count - 1].Timestamp);
        // An all-t=0 VCD has a zero-duration range. Never manufacture t=1.
        ulong span = last == 0 ? 0UL : Math.Max(1UL, last >> Math.Clamp(activeZoom, 0, 12));
        ulong maxStart = last - span;
        ulong start = Math.Min(activeOffset, maxStart);
        ulong end = start + span;
        ulong timeCursor = Math.Min(activeCursor, last);
        int leftScopePage = current ? scopePage : 0;

        StudioSignalDescription? chosen = activeName is not null &&
            signalLookup.TryGetValue(activeName, out StudioSignalDescription? found) ? found :
            signalLookup.Values.FirstOrDefault();
        List<StudioSignalDescription> drawn = activePins
            .Select(name => signalLookup.TryGetValue(name, out StudioSignalDescription? signal) ? signal : null)
            .OfType<StudioSignalDescription>().Take(WaveformTimelineProjection.VisibleRows).ToList();
        if (chosen is not null && drawn.All(s => s.HierarchicalName != chosen.HierarchicalName))
        {
            if (drawn.Count == WaveformTimelineProjection.VisibleRows) drawn.RemoveAt(drawn.Count - 1);
            drawn.Add(chosen);
        }
        IndexedViewport? currentIndexed = indexed && chosen is not null && indexedPage is { } viewport &&
            viewport.Matches(workspace, revision, chosen, start, end) ? indexedPage : null;
        WaveformVisibleRow[] rows = indexed
            ? currentIndexed is { Complete: true, Row: not null } visible
                ? new[] { visible.Row! } : Array.Empty<WaveformVisibleRow>()
            : projection is null || timeline is null ? Array.Empty<WaveformVisibleRow>() :
                drawn.Select(signal => projection.Slice(signal, start, end)).ToArray();
        WaveformTimelineProjection? valueSource = indexed ? currentIndexed?.Projection : projection;
        StudioVcdTransition? valueAtCursor = chosen is null || valueSource is null ||
            (indexed && (timeCursor < start || timeCursor > end)) ? null :
            valueSource.AtOrBefore(chosen.VcdCode, timeCursor);
        string? currentBits = valueAtCursor?.Value;
        string aliasNotice = chosen is null ? "No selected signal identity" :
            hierarchy?.AliasNotice(chosen.VcdCode) ?? "Alias metadata pending";

        IReadOnlyList<StudioSignalDescription> options = UseMemo(
            () => hierarchy is null
                ? (IReadOnlyList<StudioSignalDescription>)Array.Empty<StudioSignalDescription>()
                : WaveformTimelineProjection.SelectSignals(catalog, activeSearch, activeScope, activePage, 20),
            catalog, hierarchy, activeSearch, activeScope, activePage);
        IReadOnlyList<string> scopeChildren = hierarchy?.Children(activeScope) ?? Array.Empty<string>();
        string sourceNotice = "Published preview: " + catalog.Source + " · " +
            (timeline?.Truncated == true ? "TRUNCATED to first 100000 events" : "bounded observed transitions") +
            " · source/RTL/witness relationship UNMAPPED · NOT PROOF";
        StudioArtifactInspection? exactArtifact =
            WaveformTimelineSourceSelection.FindExactVcd(workspace.Artifacts, catalog.Source);
        if (exactArtifact is not null)
            sourceNotice += " · inspected VCD SHA-256 " + exactArtifact.ActualSha256;
        else
            sourceNotice += " · no unique inspected VCD digest association";

        void Seek(ulong tick)
        {
            if (tick > last) { setDiagnostic?.Invoke("Blocked · timestamp is outside published preview bounds."); return; }
            setCursor?.Invoke(tick);
            if (tick < start || tick > end)
                setOffset?.Invoke(Math.Min(tick, maxStart));
        }
        async Task JumpAsync(bool forward)
        {
            if (chosen is null)
                return;
            if (indexed && forward && checkedIndex is not null && timeCursor < last)
            {
                if (_indexOperation is not null || Props.SnapshotWarning is not null) return;
                using CancellationTokenSource operation = new CancellationTokenSource();
                _indexOperation = operation;
                setBusy?.Invoke(true);
                try
                {
                    VcdRangePage page = await Task.Run(() =>
                        PinnedVcdSummary.ReadSignalPageAsync(checkedIndex,
                            chosen.HierarchicalName, timeCursor + 1, last, null, operation.Token),
                        operation.Token);
                    if (operation.IsCancellationRequested || !ReferenceEquals(Props.Workspace, workspace) ||
                        Props.SnapshotRevision != revision || Props.SnapshotWarning is not null) return;
                    StudioVcdTransition? first = page.Transitions.FirstOrDefault();
                    if (first is null)
                        setDiagnostic?.Invoke("No later observed transition in this exact indexed VCD.");
                    else
                    {
                        Seek(first.Timestamp);
                        setDiagnostic?.Invoke("Observed indexed transition at tick " + first.Timestamp +
                            " · load this viewport for a value-level inspection; NotRun / UNQUALIFIED.");
                    }
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
                    or UnauthorizedAccessException or NotSupportedException)
                { if (!operation.IsCancellationRequested) setDiagnostic?.Invoke("Indexed jump Blocked · " +
                    WorkbenchPreview.Text(ex.Message, 256)); }
                finally
                {
                    if (ReferenceEquals(_indexOperation, operation))
                    { _indexOperation = null; setBusy?.Invoke(false); }
                }
                return;
            }
            if (valueSource is null || (indexed && (timeCursor < start || timeCursor > end)))
            {
                setDiagnostic?.Invoke("No complete bounded viewport at the cursor. Load the current signal range.");
                return;
            }
            StudioVcdTransition? transition = valueSource.Adjacent(chosen.VcdCode, timeCursor, forward);
            if (transition is null)
            {
                setDiagnostic?.Invoke(indexed
                    ? "No adjacent transition within the complete indexed viewport; earlier values outside it are Unknown."
                    : "No adjacent transition in the bounded preview; use indexed mode for later observations.");
                return;
            }
            Seek(transition.Timestamp);
            setDiagnostic?.Invoke("Observed transition at tick " + transition.Timestamp +
                " · UI cursor, not formal witness.");
        }
        async Task IndexPublishedAsync()
        {
            if (_indexOperation is not null || exactArtifact is null || Props.SnapshotWarning is not null)
            {
                setDiagnostic?.Invoke("Blocked · no unambiguous current VCD artifact or snapshot is stale.");
                return;
            }
            using CancellationTokenSource op = new CancellationTokenSource();
            _indexOperation = op;
            setBusy?.Invoke(true);
            try
            {
                StudioWaveformArtifactSelection selection = StudioWaveformArtifactSelection.Capture(workspace, exactArtifact);
                PinnedVcdIndex index = await Task.Run(
                    () => selection.CaptureVcdIndexAsync(workspace, op.Token), op.Token);
                if (op.IsCancellationRequested || !ReferenceEquals(workspace, Props.Workspace) ||
                    Props.SnapshotRevision != revision || !selection.IsCurrent(Props.Workspace)) return;
                if (index.Index.Catalog.Signals.Count != catalog.Signals.Count ||
                    !index.Index.Catalog.Signals.SequenceEqual(catalog.Signals))
                    throw new InvalidDataException("Index catalog differs from the published preview declarations.");
                setPinnedIndex?.Invoke(index);
                setDiagnostic?.Invoke(index.Index.Timescale is null
                    ? "Indexed bytes matched; VCD timescale absent. Raw ticks only."
                    : "SHA-checked VCD timescale loaded; local byte integrity only, NOT verification.");
            }
            catch (OperationCanceledException) when (op.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            {
                if (!op.IsCancellationRequested)
                {
                    setPinnedIndex?.Invoke(null);
                    setDiagnostic?.Invoke("Blocked · " + WorkbenchPreview.Text(ex.Message, 256));
                }
            }
            finally
            {
                if (ReferenceEquals(_indexOperation, op))
                {
                    _indexOperation = null;
                    setBusy?.Invoke(false);
                }
            }
        }
        async Task ReadIndexedViewportAsync()
        {
            if (_indexOperation is not null || checkedIndex is null || chosen is null || !indexed ||
                Props.SnapshotWarning is not null || Props.SnapshotRevision != revision)
            {
                setDiagnostic?.Invoke("Blocked · select a signal and an SHA-checked current indexed VCD first.");
                return;
            }
            using CancellationTokenSource operation = new CancellationTokenSource();
            _indexOperation = operation;
            setBusy?.Invoke(true);
            setIndexedPage?.Invoke(null);
            try
            {
                // The existing Traces public reader enforces a <=100 event page,
                // authenticates its cursor and re-hashes the entire VCD before and
                // after the query. Never loop unboundedly over the file.
                VcdRangePage result = await Task.Run(() =>
                    PinnedVcdSummary.ReadSignalPageAsync(checkedIndex, chosen.HierarchicalName,
                        start, end, null, operation.Token), operation.Token);
                if (operation.IsCancellationRequested || !ReferenceEquals(workspace, Props.Workspace) ||
                    Props.SnapshotRevision != revision || Props.SnapshotWarning is not null ||
                    !ReferenceEquals(checkedIndex, pinnedIndex)) return;
                bool complete = result.NextCursor is null;
                // This is a window-only observation. Values before its first
                // transition are Unknown, not extrapolated from an earlier page.
                StudioVcdTimeline window = new StudioVcdTimeline(StudioVcdTimelineReaderSchema,
                    checkedIndex.Index.Catalog, result.Transitions,
                    checkedIndex.Index.LastTimestamp, !complete);
                WaveformTimelineProjection model = WaveformTimelineProjection.Create(window);
                WaveformVisibleRow? row = complete ? model.Slice(chosen, start, end) : null;
                setIndexedPage?.Invoke(new IndexedViewport(workspace, revision,
                    chosen.HierarchicalName, start, end, complete, model, row));
                setDiagnostic?.Invoke(complete
                    ? "Exact indexed viewport: " + result.Transitions.Count +
                      " admitted transitions · prior to first observed value Unknown · UNQUALIFIED."
                    : "Dense indexed viewport: more than 100 transitions · no partial graph; zoom further. Paged reader fallback remains available.");
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
                or UnauthorizedAccessException or NotSupportedException)
            {
                if (!operation.IsCancellationRequested)
                {
                    setIndexedPage?.Invoke(null);
                    setDiagnostic?.Invoke("Indexed query Blocked · " + WorkbenchPreview.Text(ex.Message, 256));
                }
            }
            finally
            {
                if (ReferenceEquals(_indexOperation, operation))
                {
                    _indexOperation = null;
                    setBusy?.Invoke(false);
                }
            }
        }

        async Task ExportSvgAsync()
        {
            if (Props.SnapshotWarning is not null || !ReferenceEquals(workspace, Props.Workspace) ||
                Props.SnapshotRevision != revision || rows.Length == 0)
            {
                setDiagnostic?.Invoke("Blocked · stale or empty viewport.");
                return;
            }
            try
            {
                Microsoft.UI.Xaml.Window window = ReactorApp.PrimaryWindow?.NativeWindow
                    ?? throw new InvalidOperationException("Studio window is not initialized.");
                FileSavePicker picker = new Microsoft.Windows.Storage.Pickers.FileSavePicker(window.AppWindow.Id)
                {
                    SuggestedFileName = "circuitweave-waveform-viewport",
                    DefaultFileExtension = ".svg",
                    ShowOverwritePrompt = true
                };
                picker.FileTypeChoices.Add("SVG image", new List<string> { ".svg" });
                PickFileResult? file = await picker.PickSaveFileAsync();
                if (file is null) { setDiagnostic?.Invoke("SVG export cancelled · published artifacts unchanged."); return; }
                if (!ReferenceEquals(workspace, Props.Workspace) || Props.SnapshotRevision != revision ||
                    Props.SnapshotWarning is not null)
                { setDiagnostic?.Invoke("Blocked · snapshot changed during save dialog."); return; }
                string path = file.Path;
                if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), ".svg", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Choose a local .svg output.");
                if (IsInPublishedWorkspace(path, workspace.ProjectPath))
                    throw new InvalidDataException("Viewport images must be saved outside the published project directory.");
                if (checkedIndex is not null)
                    await PinnedVcdSummary.RequireCurrentAsync(checkedIndex);
                if (!ReferenceEquals(workspace, Props.Workspace) || Props.SnapshotRevision != revision ||
                    Props.SnapshotWarning is not null)
                { setDiagnostic?.Invoke("Blocked · snapshot changed before export."); return; }
                string exportNotice = sourceNotice + (indexed
                    ? " · INDEXED VIEW: exact selected signal/time interval, no prior state assumed"
                    : " · BOUNDED PREVIEW: may be truncated");
                string svg = WaveformTimelineProjection.Svg(rows, start, end, scale,
                    exportNotice, timeCursor, activeA, activeB);
                // CreateNew is intentional: a picker choice never authorizes overwriting an existing file.
                await using FileStream output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    4096, FileOptions.Asynchronous);
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(svg);
                await output.WriteAsync(bytes);
                setDiagnostic?.Invoke("New UI-only SVG image written · not evidence; existing files never overwritten.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or InvalidDataException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            { setDiagnostic?.Invoke("Export blocked · " + WorkbenchPreview.Text(ex.Message, 256)); }
        }

        async Task CheckProjectionAsync()
        {
            if (checkingModel) return;
            setCheckingModel?.Invoke(true);
            setSelfCheck?.Invoke("Running synthetic UI tests; no artifact/evidence authority");
            try
            {
                string result = await Task.Run(WaveformTimelineProjectionChecks.Run);
                if (ReferenceEquals(Props.Workspace, workspace) && Props.SnapshotRevision == revision)
                    setSelfCheck?.Invoke(result);
            }
            finally
            {
                if (ReferenceEquals(Props.Workspace, workspace) && Props.SnapshotRevision == revision)
                    setCheckingModel?.Invoke(false);
            }
        }

        void OpenApprovedViewerPanel()
        {
            if (Props.OpenApprovedViewer is null) return;
            StudioArtifactInspection? source = Props.SnapshotWarning is null &&
                ReferenceEquals(Props.Workspace, workspace) && Props.SnapshotRevision == revision
                ? exactArtifact
                : null;
            StudioWaveformArtifactSelection? selection = source is null ? null :
                StudioWaveformArtifactSelection.Capture(workspace, source);
            Props.OpenApprovedViewer(selection);
        }

        return VStack(8,
            Subtitle("Digital waveform · exact tick projection"),
            Body(timeline is null
                ? "No published transitions: timeline unavailable; use the legacy signal table or explicitly index the VCD in External waveform viewer."
                : projection is null ? "Preparing bounded waveform projection · NotRun (no data drawn yet)."
                : "Accepted bounded preview · no edge interpolation."),
            Body(sourceNotice),
            Button("Open approved waveform viewer panel", OpenApprovedViewerPanel)
                .AutomationName(exactArtifact is null
                    ? "Open the approved waveform viewer panel without a selected timeline trace; does not launch external tools"
                    : "Open the approved waveform viewer panel with this exact inspected timeline VCD; does not launch external tools")
                .IsEnabled(Props.OpenApprovedViewer is not null),
            Body(indexed ? (currentIndexed is null
                ? "Indexed VCD mode · only the selected signal; load this viewport to display bounded observed transitions."
                : currentIndexed.Complete ? "Indexed viewport complete for this exact signal/time interval (earlier value Unknown)." :
                  "Dense indexed viewport: partial page excluded from graph; zoom in.")
                : "Published 100k-event preview mode · pinned rows; later events require indexed mode."),
            Props.SnapshotWarning is null ? Body("Observed VCD transitions only · UNQUALIFIED / NotRun") :
                Body("STALE · " + Props.SnapshotWarning + " · index/export disabled"),
            HStack(8,
                Button("Read SHA-checked timescale", () => _ = IndexPublishedAsync())
                    .IsEnabled(!busy && exactArtifact is not null && Props.SnapshotWarning is null)
                    .AutomationName("Read indexed VCD timescale without launching an EDA tool"),
                Body(scale is null ? "Timescale unavailable · VCD ticks only" :
                    "Timescale " + scale.Magnitude + " " + scale.Unit + " per tick"),
                Button(indexed ? "Use bounded preview" : "Use full indexed range",
                    () =>
                    {
                        setIndexedMode?.Invoke(!indexed);
                        setIndexedPage?.Invoke(null);
                        setOffset?.Invoke(0);
                        setCursor?.Invoke(0);
                        setZoom?.Invoke(0);
                    }).IsEnabled(checkedIndex is not null)
                    .AutomationName("Toggle bounded indexed VCD range mode without running EDA"),
                Button("Load selected indexed viewport", () => _ = ReadIndexedViewportAsync())
                    .IsEnabled(indexed && !busy && chosen is not null &&
                        Props.SnapshotWarning is null)
                    .AutomationName("Read at most 100 exact indexed VCD transitions for current selected signal and time"),
                Button("Fit range", () => { setOffset?.Invoke(0); setZoom?.Invoke(0); })
                    .AutomationName("Fit waveform preview to range")),
            HStack(6,
                Button("Zoom in", () => { setZoom?.Invoke(Math.Min(12, activeZoom + 1)); })
                    .AutomationName("Zoom in VCD time"),
                Button("Zoom out", () => { setZoom?.Invoke(Math.Max(0, activeZoom - 1)); })
                    .AutomationName("Zoom out VCD time"),
                Button("← Pan", () => setOffset?.Invoke(start >= Math.Max(1UL, span / 2)
                    ? start - Math.Max(1UL, span / 2) : 0)).AutomationName("Pan time left"),
                Button("Pan →", () => setOffset?.Invoke(
                    maxStart - start <= Math.Max(1UL, span / 2) ? maxStart :
                    start + Math.Max(1UL, span / 2))).AutomationName("Pan time right"),
                Body("Shared ruler/rows · " + WaveformTimelineProjection.Time(start, scale) +
                    " → " + WaveformTimelineProjection.Time(end, scale))),
            HStack(6,
                TextBox(goText, value => setGoText?.Invoke(value),
                    placeholderText: "Tick or 20 ns").Width(145).AutomationName("Go to exact VCD tick or physical timestamp"),
                Button("Go to timestamp", () =>
                {
                    if (!WaveformTimelineProjection.TryParseTimestamp(goText, scale, last,
                        out ulong tick, out string error))
                        setDiagnostic?.Invoke("Blocked · " + error);
                    else Seek(tick);
                }).AutomationName("Go to bounded exact VCD timestamp, without rounding"),
                Button("Previous transition", () => _ = JumpAsync(false)).AutomationName("Previous observed transition"),
                Button("Next transition", () => _ = JumpAsync(true)).AutomationName("Next observed transition")),
            HStack(8,
                Body("Cursor: " + WaveformTimelineProjection.Time(timeCursor, scale)),
                Button("Marker A ← cursor", () => setMarkerA?.Invoke(timeCursor))
                    .AutomationName("Set marker A at time cursor"),
                Button("Marker B ← cursor", () => setMarkerB?.Invoke(timeCursor))
                    .AutomationName("Set marker B at time cursor"),
                Button("Clear markers", () => { setMarkerA?.Invoke(null); setMarkerB?.Invoke(null); })),
            Body("A: " + (activeA.HasValue ? WaveformTimelineProjection.Time(activeA.Value, scale) : "unset") +
                " · B: " + (activeB.HasValue ? WaveformTimelineProjection.Time(activeB.Value, scale) : "unset") +
                " · Δt = " + (activeA.HasValue && activeB.HasValue
                    ? WaveformTimelineProjection.Delta(activeA.Value, activeB.Value, scale) : "unavailable")),
            HStack(8,
                Button("Binary", () => setFormat?.Invoke("bin")),
                Button("Hex", () => setFormat?.Invoke("hex")),
                Button("Decimal", () => setFormat?.Invoke("dec")),
                Body("Inspector format: " + format)),
            Card(VStack(4,
                BodyStrong("Signal inspector · " + (chosen?.HierarchicalName ?? "no signal")),
                Body(chosen is null ? "No declared signal" : "Scope: " +
                    (chosen.HierarchicalName.Contains('.') ? chosen.HierarchicalName[..chosen.HierarchicalName.LastIndexOf('.')] : "(root)") +
                    " · width: " + chosen.Width + " · kind: " + chosen.DataKind + " · code: " + chosen.VcdCode),
                Body("At cursor: " + (chosen is null ? "Unknown" :
                    WaveformTimelineProjection.Display(currentBits, chosen.Width, format ?? "bin")) +
                    " · observed at " + (valueAtCursor is null ? "no previous sample" : valueAtCursor.Timestamp + " ticks")),
                Body(aliasNotice),
                Body("Origin: " + catalog.Source + " · UI-derived cursor; no clock alignment or bit-range/net mapping asserted."))),
            HStack(6,
                TextBox(search, value => { setSearch?.Invoke(value); setPage?.Invoke(0); },
                    placeholderText: "Full name / exact VCD code").Width(300).AutomationName("Filter VCD signal names or codes"),
                Button("All scopes", () => { setScope?.Invoke(null); setPage?.Invoke(0); }),
                Body("Scope " + (activeScope ?? "all"))),
            Body("Scope hierarchy · bounded levels inferred only from published dotted names; ambiguous flattened names do not establish independent VCD scope identity."),
            HStack(6,
                Button("Up one scope", () =>
                {
                    setScope?.Invoke(WaveformSignalHierarchy.Parent(activeScope));
                    setScopePage?.Invoke(0); setPage?.Invoke(0);
                }).IsEnabled(!string.IsNullOrWhiteSpace(activeScope)),
                Button("Root-only signals", () =>
                {
                    setScope?.Invoke("(root)"); setScopePage?.Invoke(0); setPage?.Invoke(0);
                }),
                Button("Previous scopes", () => setScopePage?.Invoke(Math.Max(0, leftScopePage - 1))).IsEnabled(leftScopePage > 0),
                Button("Next scopes", () => setScopePage?.Invoke(leftScopePage + 1))
                    .IsEnabled((leftScopePage + 1) * 8 < scopeChildren.Count),
                Body($"Child scopes: {scopeChildren.Count} · total prefixes: {hierarchy?.ScopePaths.Count ?? 0}" +
                    (hierarchy?.ScopeTruncated == true ? " · TRUNCATED scope tree at 65536 prefixes" : ""))),
            HStack(4,
                ForEach(scopeChildren.Skip(leftScopePage * 8).Take(8), s =>
                    Button("▸ " + s[(s.LastIndexOf('.') + 1)..], () =>
                    {
                        setScope?.Invoke(s); setScopePage?.Invoke(0); setPage?.Invoke(0);
                    }).AutomationName("Enter nested VCD scope " + s).WithKey(s))),
            HStack(6,
                Button("Previous signals", () => setPage?.Invoke(Math.Max(0, activePage - 1))).IsEnabled(activePage > 0),
                Button("Next signals", () => setPage?.Invoke(activePage + 1)).IsEnabled(options.Count == 20),
                Body("Signals · page " + (activePage + 1) + " · at most 20 declared IDs")),
            VStack(2, ForEach(options, s =>
                HStack(6,
                    Button(s.HierarchicalName + " [" + s.VcdCode + "]",
                        () => setSelected?.Invoke(s.HierarchicalName))
                        .AutomationName("Select VCD signal " + s.HierarchicalName),
                    Button(activePins.Contains(s.HierarchicalName) ? "Unpin" : "Pin",
                        () =>
                        {
                            if (activePins.Contains(s.HierarchicalName))
                                setPinned?.Invoke(activePins.Where(name => name != s.HierarchicalName).ToArray());
                            else if (activePins.Count < WaveformTimelineProjection.VisibleRows)
                                setPinned?.Invoke(activePins.Append(s.HierarchicalName).ToArray());
                            else setDiagnostic?.Invoke("Pin budget reached · maximum eight displayed signals.");
                        }).AutomationName("Toggle waveform signal pin " + s.HierarchicalName))
                    .WithKey(s.HierarchicalName + "|" + s.VcdCode))),
            Body("Timeline: at most eight rows and 96 exact observed edges per row. Dense rows require zoom or the table fallback."),
            Border(ScrollView(VStack(2,
                Ruler(start, end, timeCursor, activeA, activeB),
                ForEach(rows, row => DrawRow(row, start, end, timeCursor, activeA, activeB)
                    .WithKey(row.Signal.HierarchicalName + "|" + row.Signal.VcdCode))
            )).Height(430).Width(1015)).Padding(4).Background(Theme.CardBackground),
            Body("All rows share one time interval and a single scroll host; pixel positions are display-only, timestamps remain exact."),
            Button("Export visible viewport SVG image (new file)", () => _ = ExportSvgAsync())
                .IsEnabled(Props.SnapshotWarning is null && rows.Length > 0 && projection is not null)
                .AutomationName("Export UI waveform viewport image with timescale and source notice"),
            Body(exactArtifact is null
                ? "GTKWave handoff unavailable for this timeline: no unique inspected VCD source. The viewer can still be opened without a selected trace."
                : "GTKWave handoff selects this exact inspected VCD as a candidate; check its bytes and runtime, then explicitly 'Allow once'. Opening the panel never launches EDA."),
            Button("Run UX07 local projection checks", () => _ = CheckProjectionAsync())
                .IsEnabled(!checkingModel)
                .AutomationName("Run UI-only waveform semantic self checks off the UI thread"),
            Body("Local self-check: " + selfCheck + " · synthetic code checks are not published evidence."),
            Body(diagnostic)
        );
    }

    private const string StudioVcdTimelineReaderSchema = "cwstudio.ui-indexed-window/v1";
    private sealed record IndexedViewport(StudioWorkspaceSession Workspace, long Revision,
        string SignalName, ulong Start, ulong End, bool Complete,
        WaveformTimelineProjection Projection, WaveformVisibleRow? Row)
    {
        public bool Matches(StudioWorkspaceSession workspace, long revision,
            StudioSignalDescription signal, ulong start, ulong end) =>
            ReferenceEquals(Workspace, workspace) && Revision == revision &&
            string.Equals(SignalName, signal.HierarchicalName, StringComparison.Ordinal) &&
            Start == start && End == end;
    }

    private static bool IsInPublishedWorkspace(string destination, string projectManifest)
    {
        string? root = Path.GetDirectoryName(Path.GetFullPath(projectManifest));
        if (string.IsNullOrEmpty(root)) return true; // fail closed
        string relative = Path.GetRelativePath(root, Path.GetFullPath(destination));
        return relative == "." || (!Path.IsPathRooted(relative) &&
            relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal));
    }

    private static readonly IReadOnlyDictionary<string, StudioSignalDescription> EmptySignalLookup =
        new Dictionary<string, StudioSignalDescription>(StringComparer.Ordinal);

    private sealed record LoadedWaveformProjection(
        StudioWorkspaceSession Workspace, long Revision, StudioVcdTimeline? Timeline,
        WaveformTimelineProjection Projection, WaveformSignalHierarchy Hierarchy);

    private static Brush Pen(string key)
    {
        if (Microsoft.UI.Xaml.Application.Current is { } app &&
            app.Resources.TryGetValue(key, out object value) && value is Brush brush)
            return brush;
        return new SolidColorBrush(Microsoft.UI.Colors.Black);
    }

    private static Element Ruler(ulong start, ulong end, ulong cursor, ulong? a, ulong? b)
    {
        List<Element> elements = new List<Element>();
        for (int i = 0; i <= 4; i++)
        {
            ulong tick = (ulong)((System.Numerics.BigInteger)start +
                ((System.Numerics.BigInteger)(end - start) * i / 4));
            double x = WaveformTimelineProjection.X(tick, start, end);
            elements.Add(Line(x, 18, x, 32).Stroke(Pen("TextFillColorPrimaryBrush")).StrokeThickness(1));
            string label = tick.ToString(System.Globalization.CultureInfo.InvariantCulture);
            elements.Add(TextBlock(label).FontSize(11).Set(c =>
                Microsoft.UI.Xaml.Controls.Canvas.SetLeft((Microsoft.UI.Xaml.UIElement)c, Math.Max(0, x - 12))));
        }
        AddMarker(elements, cursor, start, end, 35, "TextFillColorPrimaryBrush");
        AddMarker(elements, a, start, end, 35, "SystemAccentColorBrush");
        AddMarker(elements, b, start, end, 35, "SystemAccentColorBrush");
        return HStack(0,
            TextBlock("VCD ticks →").Width(240).AutomationName("Waveform shared ruler"),
            Canvas(elements.ToArray()).Width(WaveformTimelineProjection.Width).Height(36));
    }

    private static Element DrawRow(WaveformVisibleRow row, ulong start, ulong end,
        ulong cursor, ulong? a, ulong? b)
    {
        List<Element> elements = new List<Element>();
        if (row.Dense)
            elements.Add(TextBlock("Dense: " + row.VisibleTransitions + " observed changes; zoom in / table fallback")
                .FontSize(12));
        else
        {
            foreach (WaveformSpan span in row.Spans)
            {
                double x1 = WaveformTimelineProjection.X(span.Start, start, end);
                double x2 = WaveformTimelineProjection.X(span.End, start, end);
                string logic = WaveformTimelineProjection.Logic(span.Value, row.Signal.Width);
                double y = logic == "1" ? 3 : logic == "0" ? 29 : 16;
                elements.Add(Line(x1, y, x2, y).Stroke(Pen("TextFillColorPrimaryBrush"))
                    .StrokeThickness(2));
                if ((logic is "X" or "Z" or "X/Z" or "?") && x2 - x1 >= 18)
                    elements.Add(TextBlock(logic).FontSize(11).Set(c =>
                        Microsoft.UI.Xaml.Controls.Canvas.SetLeft((Microsoft.UI.Xaml.UIElement)c, x1 + 3)));
            }
            foreach (StudioVcdTransition change in row.Changes)
            {
                double x = WaveformTimelineProjection.X(change.Timestamp, start, end);
                elements.Add(Line(x, 3, x, 29).Stroke(Pen("SystemAccentColorBrush"))
                    .StrokeThickness(1));
            }
        }
        AddMarker(elements, cursor, start, end, 33, "TextFillColorPrimaryBrush");
        AddMarker(elements, a, start, end, 33, "SystemAccentColorBrush");
        AddMarker(elements, b, start, end, 33, "SystemAccentColorBrush");
        return HStack(0,
            TextBlock(WorkbenchPreview.Text(row.Signal.HierarchicalName, 44) +
                (row.Dense ? " · dense" : " · " + row.Signal.Width + "b")).Width(240)
                .AutomationName("Waveform row " + row.Signal.HierarchicalName +
                    ": " + row.VisibleTransitions + " observed changes"),
            Canvas(elements.ToArray()).Width(WaveformTimelineProjection.Width).Height(36));
    }

    private static void AddMarker(List<Element> elements, ulong? at, ulong start, ulong end,
        double height, string brush)
    {
        if (!at.HasValue || at.Value < start || at.Value > end) return;
        double x = WaveformTimelineProjection.X(at.Value, start, end);
        elements.Add(Line(x, 0, x, height).Stroke(Pen(brush)).StrokeThickness(1));
    }
}
