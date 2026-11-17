using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Waveforms;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Media;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>
/// Read-only timing canvas from an accepted StudioWorkspaceSession.
/// Never starts a simulator/viewer and never upgrades a VCD observation to proof.
/// </summary>
internal sealed class SimulationWorkspacePage : Component<SessionPageProps>
{
    private CancellationTokenSource? _indexOperation;
    private sealed record Prepared(StudioWorkspaceSession Session, long Revision,
        WaveformPreviewIndex Index);
    private sealed record ExactPage(StudioWorkspaceSession Session, long Revision,
        string Signal, WaveformTickWindow Window, VcdRangePage Page);

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        StudioVcdTimeline? timeline = session?.Timeline;
        (Prepared? prepared, Action<Prepared?> setPrepared) = UseState<Prepared?>(null);
        (string? error, Action<string?> setError) = UseState<string?>(null);
        (string query, Action<string> setQuery) = UseState("");
        (int signalPage, Action<int> setSignalPage) = UseState(0);
        (IReadOnlyList<string> pinned, Action<IReadOnlyList<string>> setPinned) =
            UseState<IReadOnlyList<string>>([]);
        (string? selected, Action<string?> setSelected) = UseState<string?>(null);
        (WaveformTickWindow window, Action<WaveformTickWindow> setWindow) =
            UseState(new WaveformTickWindow(0, 0));
        (ulong cursor, Action<ulong> setCursor) = UseState(0UL);
        (ulong? markerA, Action<ulong?> setMarkerA) = UseState<ulong?>(null);
        (ulong? markerB, Action<ulong?> setMarkerB) = UseState<ulong?>(null);
        (string tickInput, Action<string> setTickInput) = UseState("0");
        (bool textFallback, Action<bool> setTextFallback) = UseState(false);
        (PinnedVcdIndex? index, Action<PinnedVcdIndex?> setIndex) = UseState<PinnedVcdIndex?>(null);
        (ExactPage? exactPage, Action<ExactPage?> setExactPage) = UseState<ExactPage?>(null);
        (bool busy, Action<bool> setBusy) = UseState(false);
        (string diagnostic, Action<string> setDiagnostic) =
            UseState("Observations are Unqualified; independent verification NotRun.");

        long revision = Props.Revision;
        UseEffect(() =>
        {
            var cancellation = new CancellationTokenSource();
            setPrepared(null);
            setError(null);
            setQuery("");
            setSignalPage(0);
            setPinned([]);
            setSelected(null);
            setWindow(new(0, 0));
            setCursor(0);
            setMarkerA(null);
            setMarkerB(null);
            setIndex(null);
            setExactPage(null);
            _indexOperation?.Cancel();
            setBusy(false);
            if (session is not null && timeline is not null)
            {
                async Task PrepareAsync()
                {
                    try
                    {
                        var model = await Task.Run(() =>
                            WaveformPreviewIndex.Create(timeline, cancellation.Token), cancellation.Token);
                        if (!cancellation.IsCancellationRequested &&
                            ReferenceEquals(Props.Session, session) && Props.Revision == revision)
                        {
                            setPrepared(new Prepared(session, revision, model));
                            setWindow(WaveformTickWindow.Fit(model.PreviewEnd));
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
            return () => { cancellation.Cancel(); _indexOperation?.Cancel(); };
        }, session, Props.Revision, timeline);

        bool current = session is not null && !Props.Stale &&
            prepared is not null && ReferenceEquals(prepared.Session, session) &&
            prepared.Revision == revision && ReferenceEquals(prepared.Index.Source, timeline);
        WaveformPreviewIndex? model = current ? prepared!.Index : null;
        StudioSignalCatalog? catalog = model?.Source.Catalog;
        ulong last = model?.PreviewEnd ?? 0UL;
        WaveformTickWindow visible = model is null || window.End > last || window.End < window.Start
            ? WaveformTickWindow.Fit(last) : window;
        ulong at = Math.Min(cursor, last);
        var pinNames = pinned.Count == 0 && catalog is not null
            ? catalog.Signals.Take(WaveformPreviewIndex.VisibleRows).Select(s => s.HierarchicalName).ToArray()
            : pinned.Take(WaveformPreviewIndex.VisibleRows).ToArray();
        StudioSignalDescription[] rows = model is null ? [] :
            pinNames.Select(model.FindSignal).OfType<StudioSignalDescription>().ToArray();
        StudioSignalDescription? active = selected is null
            ? rows.FirstOrDefault() : model?.FindSignal(selected);
        // Only this bounded 8-row range is projected in Render. Index building is off-dispatcher.
        WaveformPreviewRow[] plots = model is null ? [] :
            rows.Select(s => model.Slice(s, visible)).ToArray();

        StudioArtifactInspection[] matching = session is null || timeline is null
            ? [] : session.Artifacts.Where(a => a.Artifact.Kind == StudioArtifactKind.VcdWaveform &&
                string.Equals(Path.GetFileName(a.AbsolutePath), timeline.Catalog.Source,
                    StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        StudioArtifactInspection? artifact = matching.Length == 1 ? matching[0] : null;
        bool associated = artifact is { HasDeclaredDigest: true, ActualSize: > 0 } &&
            artifact.Artifact.ByteLength == artifact.ActualSize &&
            string.Equals(artifact.Artifact.Sha256, artifact.ActualSha256,
                StringComparison.OrdinalIgnoreCase) &&
            session is not null && session.Signals is not null && timeline is not null &&
            session.Signals.Signals.SequenceEqual(timeline.Catalog.Signals);
        PinnedVcdIndex? checkedIndex = current && associated ? index : null;
        ExactPage? pageData = exactPage is { } p && current &&
            ReferenceEquals(p.Session, session) && p.Revision == revision &&
            p.Signal == active?.HierarchicalName && p.Window == visible ? p : null;

        StudioSignalDescription[] choices = UseMemo(() => catalog?.Signals
            .Where(s => string.IsNullOrWhiteSpace(query) ||
                s.HierarchicalName.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) ||
                s.VcdCode.Contains(query.Trim(), StringComparison.Ordinal))
            .Skip(Math.Max(0, signalPage) * 10).Take(11).ToArray() ?? [],
            catalog, query, signalPage);

        void Seek(ulong tick)
        {
            if (model is null || tick > last) { setDiagnostic("Blocked: outside the observed preview."); return; }
            setCursor(tick);
            if (tick < visible.Start || tick > visible.End)
            {
                ulong start = tick > visible.Span ? tick - visible.Span : 0;
                start = Math.Min(start, last - visible.Span);
                setWindow(new(start, start + visible.Span));
            }
            setExactPage(null);
        }

        void Pin(StudioSignalDescription signal)
        {
            string[] currentPins = pinNames;
            if (currentPins.Contains(signal.HierarchicalName, StringComparer.Ordinal))
                setPinned(currentPins.Where(s => s != signal.HierarchicalName).ToArray());
            else if (currentPins.Length < WaveformPreviewIndex.VisibleRows)
                setPinned([.. currentPins, signal.HierarchicalName]);
            else
                setPinned([.. currentPins.Take(currentPins.Length - 1), signal.HierarchicalName]);
            setSelected(signal.HierarchicalName);
            setExactPage(null);
        }

        void Jump(bool forward)
        {
            if (active is null || model is null) return;
            StudioVcdTransition? next = model.Adjacent(active.VcdCode, at, forward);
            if (next is null) setDiagnostic("No more observed transitions in bounded preview; tail not inferred.");
            else Seek(next.Timestamp);
        }

        async Task LoadIndexAsync()
        {
            if (!current || !associated || artifact is null || session is null || _indexOperation is not null)
            {
                setDiagnostic("Blocked: exact unique admitted VCD artifact and current snapshot required.");
                return;
            }
            var op = new CancellationTokenSource();
            _indexOperation = op;
            setBusy(true);
            setDiagnostic("Checking captured VCD digest and building bounded index...");
            try
            {
                var captured = StudioWaveformArtifactSelection.Capture(session, artifact);
                PinnedVcdIndex built = await Task.Run(
                    () => captured.CaptureVcdIndexAsync(session, op.Token), op.Token);
                if (!op.IsCancellationRequested && ReferenceEquals(Props.Session, session) &&
                    Props.Revision == revision && !Props.Stale && captured.IsCurrent(Props.Session) &&
                    built.Index.Catalog.Signals.SequenceEqual(timeline!.Catalog.Signals))
                {
                    setIndex(built);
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
            if (!current || checkedIndex is null || session is null || active is null ||
                _indexOperation is not null)
            { setDiagnostic("Blocked: first load an exact SHA-checked VCD index."); return; }
            var op = new CancellationTokenSource();
            _indexOperation = op;
            setBusy(true);
            setExactPage(null);
            try
            {
                string name = active.HierarchicalName;
                WaveformTickWindow capturedWindow = visible;
                VcdRangePage result = await Task.Run(() => PinnedVcdSummary.ReadSignalPageAsync(
                    checkedIndex, name, capturedWindow.Start, capturedWindow.End, continuation, op.Token), op.Token);
                if (op.IsCancellationRequested || !ReferenceEquals(Props.Session, session) ||
                    Props.Revision != revision || Props.Stale ||
                    !ReferenceEquals(index, checkedIndex)) return;
                setExactPage(new ExactPage(session, revision, name, capturedWindow, result));
                setDiagnostic(result.NextCursor is null
                    ? "Indexed page complete. Earlier unobserved values remain Unknown; not proof."
                    : "Indexed page truncated at 100 events; use Next page. Partial page is NOT the full waveform.");
            }
            catch (OperationCanceledException) when (op.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            { if (!op.IsCancellationRequested) setDiagnostic("Indexed read Blocked: " + UiSafetyPolicy.Preview(ex.Message, 200)); }
            finally
            {
                if (ReferenceEquals(_indexOperation, op)) { _indexOperation = null; setBusy(false); }
                op.Dispose();
            }
        }

        return VStack(5,
            WorkspaceChrome.Header("Simulation · Waveforms",
                "Read-only digital observations · tick ruler · independent verification NotRun", Props.Stale),
            session is null
                ? WorkspaceChrome.Empty("No project", "Open an admitted studio.project.json.")
                : timeline is null || session.Signals is null || timeline.Catalog.Signals.Count == 0
                    ? WorkspaceChrome.Empty("No admitted waveform", "No published VCD preview. Simulation NotRun/Unknown; no inferred events.")
                    : Props.Stale
                        ? WorkspaceChrome.Empty("Stale snapshot", "Reload accepted publication before inspecting VCD or accessing its index.")
                        : model is null
                            ? WorkspaceChrome.Empty(error ?? "Preparing waveform projection",
                                "Bounded worker projection. Text fallback is retained once the preview is ready.")
                            : !associated
                                ? WorkspaceChrome.Empty("Blocked: ambiguous or unqualified VCD identity",
                                    "An exact unique manifest VCD with declared SHA-256/size matching the admitted preview is required.")
                                : VStack(5,
                                HStack(6,
                                    Button("Fit", () => setWindow(WaveformTickWindow.Fit(last)))
                                        .AutomationName("Fit observed VCD tick range"),
                                    Button("Zoom +", () => setWindow(visible.Zoom(at, last, true)))
                                        .AutomationName("Zoom waveform around exact cursor tick"),
                                    Button("Zoom −", () => setWindow(visible.Zoom(at, last, false)))
                                        .AutomationName("Zoom out waveform around cursor"),
                                    Button("◀", () => setWindow(visible.Pan(last, false)))
                                        .AutomationName("Pan waveform toward earlier VCD ticks"),
                                    Button("▶", () => setWindow(visible.Pan(last, true)))
                                        .AutomationName("Pan waveform toward later VCD ticks"),
                                    TextBox(tickInput, setTickInput, placeholderText: "VCD tick")
                                        .Width(115).AutomationName("Exact unsigned VCD tick"),
                                    Button("Go", () =>
                                    {
                                        if (WaveformPreviewIndex.TryTick(tickInput, last, out ulong tick)) Seek(tick);
                                        else setDiagnostic("Blocked: invalid/out-of-range raw VCD tick; no physical units inferred.");
                                    }).AutomationName("Go to exact VCD tick"),
                                    Button("Prev", () => Jump(false)).AutomationName("Previous observed transition"),
                                    Button("Next", () => Jump(true)).AutomationName("Next observed transition")
                                ),
                                HStack(8,
                                    TextBlock("Observed preview · ticks " + visible.Start + "–" + visible.End)
                                        .Bold().FontSize(12),
                                    TextBlock(timeline.Truncated ? "TRUNCATED · tail not shown" : "Bounded preview")
                                        .FontSize(11).Opacity(0.7),
                                    TextBlock("No accepted timescale in preview · ticks only")
                                        .FontSize(11).Opacity(0.7)),
                                HStack(8,
                                    SignalBrowser(choices, pinNames, signalPage, query,
                                        setQuery, setSignalPage, Pin),
                                    VStack(3,
                                        HStack(0,
                                            TextBlock("SIGNAL / BITS").Width(185).Bold().FontSize(11),
                                            DrawRuler(visible, at, markerA, markerB)),
                                        ForEach(plots, plot =>
                                            HStack(0,
                                                Button(UiSafetyPolicy.Preview(plot.Signal.HierarchicalName, 27) +
                                                    " [" + plot.Signal.Width + "]",
                                                    () => setSelected(plot.Signal.HierarchicalName))
                                                    .Width(185).Height(36)
                                                    .AutomationName("Inspect waveform " + plot.Signal.HierarchicalName),
                                                DrawWaveform(plot, visible, at, markerA, markerB))
                                                .WithKey(plot.Signal.HierarchicalName + "|" + plot.Signal.VcdCode)),
                                        plots.Length == 0 ? TextBlock("No visible observed rows") : Empty()
                                    ).Padding(4)
                                ),
                                HStack(6,
                                    TextBlock("Cursor " + at + " ticks").Bold(),
                                    Button("Set A", () => setMarkerA(at)).AutomationName("Set cursor A"),
                                    Button("Set B", () => setMarkerB(at)).AutomationName("Set cursor B"),
                                    Button("Clear A/B", () => { setMarkerA(null); setMarkerB(null); }),
                                    TextBlock(markerA is not null && markerB is not null
                                        ? "Δ = " + (markerA >= markerB ? markerA.Value - markerB.Value :
                                            markerB.Value - markerA.Value) + " ticks"
                                        : "Δ = —").FontSize(12)),
                                TextBlock(active is null ? "No signal selected" :
                                    "Inspect · " + UiSafetyPolicy.Preview(active.HierarchicalName, 55) +
                                    "  code=" + UiSafetyPolicy.Preview(active.VcdCode, 20) +
                                    "  width=" + active.Width +
                                    "  at cursor: " + UiSafetyPolicy.Preview(
                                        model.AtOrBefore(active.VcdCode, at)?.Value ?? "Unknown (no earlier observation)", 70))
                                    .FontFamily("Cascadia Mono").FontSize(12),
                                HStack(6,
                                    Button("SHA-checked VCD index", () => _ = LoadIndexAsync())
                                        .IsEnabled(!busy && associated && checkedIndex is null)
                                        .AutomationName("Explicitly inspect admitted VCD bytes; no EDA launch"),
                                    Button("Read selected indexed page", () => _ = ReadExactAsync(null))
                                        .IsEnabled(!busy && checkedIndex is not null && active is not null),
                                    Button("Next indexed page", () => _ = ReadExactAsync(pageData?.Page.NextCursor))
                                        .IsEnabled(!busy && pageData?.Page.NextCursor is not null),
                                    Button(textFallback ? "Hide text fallback" : "Text fallback",
                                        () => setTextFallback(!textFallback)),
                                    TextBlock(busy ? "Reading (cancellable on snapshot switch)" :
                                        checkedIndex is null ? "Index NotRun" :
                                        checkedIndex.Index.Timescale is null ? "Timescale absent · ticks" :
                                        "Timebase accepted in indexed VCD").FontSize(11)),
                                TextBlock(pageData is null ? "Indexed observations: NotRun / no selected page" :
                                    "Indexed signal page · " + pageData.Page.Transitions.Count +
                                    " observed events; " + (pageData.Page.NextCursor is null ? "complete" : "more pages") +
                                    " · sample at range start Unknown unless observed")
                                    .FontSize(11),
                                textFallback ? TextFallback(timeline, rows) : Empty(),
                                TextBlock("Source: published workspace preview; run origin unproven · " +
                                    (associated ? "unique inspected VCD" : "Blocked: ambiguous/missing VCD digest association") +
                                    " · retire/first-mismatch: Unqualified/NotRun (no independent alignment) · external viewer: Blocked (one-use approved host not wired)")
                                    .FontSize(11).Opacity(0.7),
                                TextBlock(diagnostic).FontSize(11).Opacity(0.7),
                                WorkspaceChrome.Disclaimer()
                            ).Padding(6)
        );
    }

    private static Element SignalBrowser(StudioSignalDescription[] choices,
        IReadOnlyList<string> pins, int page, string query,
        Action<string> search, Action<int> move, Action<StudioSignalDescription> pin)
    {
        return VStack(4,
            TextBlock("SIGNALS / PINS").Bold().FontSize(11),
            TextBox(query, text => { search(text); move(0); }, placeholderText: "Name or VCD code")
                .Width(208).AutomationName("Search published signal names and VCD codes"),
            HStack(4,
                Button("Prev", () => move(Math.Max(0, page - 1))).IsEnabled(page > 0),
                TextBlock("Page " + (page + 1)).FontSize(11),
                Button("Next", () => move(page + 1)).IsEnabled(choices.Length > 10)),
            ForEach(choices.Take(10), s =>
                Button((pins.Contains(s.HierarchicalName, StringComparer.Ordinal) ? "● " : "+ ") +
                    UiSafetyPolicy.Preview(s.HierarchicalName, 27),
                    () => pin(s)).Width(208).Height(27)
                    .AutomationName("Pin or unpin " + s.HierarchicalName)
                    .WithKey(s.HierarchicalName + "|" + s.VcdCode))
        ).Width(214);
    }

    private static Brush Pen(string key)
    {
        if (Microsoft.UI.Xaml.Application.Current is { } app &&
            app.Resources.TryGetValue(key, out object value) && value is Brush brush)
            return brush;
        return new SolidColorBrush(Microsoft.UI.Colors.Black);
    }

    private static Element DrawRuler(WaveformTickWindow window, ulong cursor, ulong? a, ulong? b)
    {
        var elements = new List<Element>(18);
        for (int i = 0; i <= 4; i++)
        {
            ulong tick = window.Start + (ulong)((decimal)window.Span * i / 4);
            double x = WaveformPreviewIndex.X(tick, window);
            elements.Add(Line(x, 16, x, 32).Stroke(Pen("TextFillColorPrimaryBrush")));
            elements.Add(TextBlock(tick.ToString()).FontSize(10).Set(c =>
                Microsoft.UI.Xaml.Controls.Canvas.SetLeft((Microsoft.UI.Xaml.UIElement)c, Math.Max(0, x - 10))));
        }
        Markers(elements, window, cursor, a, b);
        return Canvas(elements.ToArray()).Width(WaveformPreviewIndex.CanvasWidth).Height(36)
            .AutomationName("Shared VCD tick ruler");
    }

    private static Element DrawWaveform(WaveformPreviewRow row, WaveformTickWindow window,
        ulong cursor, ulong? a, ulong? b)
    {
        var elements = new List<Element>();
        if (row.Dense)
            elements.Add(TextBlock("DENSE: " + row.ObservedTransitions + " transitions. Zoom in; no edge decimation.")
                .FontSize(11));
        else
        {
            foreach (WaveformSegment span in row.Segments)
            {
                double x1 = WaveformPreviewIndex.X(span.Start, window);
                double x2 = WaveformPreviewIndex.X(span.End, window);
                string logic = WaveformPreviewIndex.Logic(span.Value, row.Signal.Width);
                double y = logic == "1" ? 3 : logic == "0" ? 29 : 16;
                elements.Add(Line(x1, y, x2, y).Stroke(Pen("TextFillColorPrimaryBrush"))
                    .StrokeThickness(2));
                if (logic is "X" or "Z" or "X/Z" or "?" or "BUS" && x2 - x1 >= 24)
                    elements.Add(TextBlock(logic).FontSize(11).Set(c =>
                        Microsoft.UI.Xaml.Controls.Canvas.SetLeft((Microsoft.UI.Xaml.UIElement)c, x1 + 3)));
            }
            foreach (StudioVcdTransition transition in row.Changes)
            {
                double x = WaveformPreviewIndex.X(transition.Timestamp, window);
                elements.Add(Line(x, 3, x, 29).Stroke(Pen("SystemAccentColorBrush"))
                    .StrokeThickness(1));
            }
        }
        Markers(elements, window, cursor, a, b);
        return Canvas(elements.ToArray()).Width(WaveformPreviewIndex.CanvasWidth).Height(36)
            .AutomationName("Waveform " + row.Signal.HierarchicalName +
                ", " + row.ObservedTransitions + " exact observed changes" +
                (row.Dense ? ", too dense to draw" : ""));
    }

    private static void Markers(List<Element> elements, WaveformTickWindow window,
        ulong cursor, ulong? a, ulong? b)
    {
        foreach (ulong? tick in new ulong?[] { cursor, a, b })
        {
            if (tick is not { } value || value < window.Start || value > window.End) continue;
            double x = WaveformPreviewIndex.X(value, window);
            elements.Add(Line(x, 0, x, 34).Stroke(Pen("SystemAccentColorBrush"))
                .StrokeThickness(1));
        }
    }

    private static Element TextFallback(StudioVcdTimeline timeline, StudioSignalDescription[] signals) =>
        Border(ScrollView(VStack(3,
            ForEach(signals, signal =>
                TextBlock(UiSafetyPolicy.Preview(signal.HierarchicalName, 40) + " · " +
                    string.Join("   ", timeline.Transitions
                        .Where(t => t.VcdCode == signal.VcdCode).Take(12)
                        .Select(t => t.Timestamp + ":" + UiSafetyPolicy.Preview(t.Value, 16))))
                    .FontFamily("Cascadia Mono").FontSize(11)
                    .WithKey(signal.HierarchicalName + "|" + signal.VcdCode))
        )).Height(145)).Background(Theme.CardBackground);
}
