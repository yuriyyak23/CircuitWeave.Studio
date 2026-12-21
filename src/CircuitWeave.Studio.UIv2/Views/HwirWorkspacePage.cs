using System.Numerics;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record S03IndexResult(HwirGraphCapture Capture,
    HwirGraphProjection.Index? Index, string? Error);

internal sealed record S03ProjectionRequest(
    HwirGraphProjection.Index Index, string? SelectedId, string Search,
    HwirGraphProjection.GroupBy Group, string? GroupFilter,
    IReadOnlySet<string> Collapsed, bool Focus, int Depth,
    bool SelectedEdgesOnly, int TypedFilter, int FocusDirection,
    int WindowOffset);

internal sealed record S03ProjectionResult(S03ProjectionRequest Request,
    HwirGraphProjection.Slice? Slice, string? Error, bool CompactOverview);

internal sealed record S03FindRequest(HwirGraphCapture Capture,
    HwirGraphProjection.Index Index, string Query, string? AfterId,
    bool Reverse, int Sequence, string? SelectedId);

internal sealed record S03FindResult(S03FindRequest Request,
    HwirGraphProjection.SearchHit? Hit, string? Error);

internal readonly record struct S03ProjectionMemoKey(HwirGraphProjection.Index? Index,
    string? SelectedId, HwirGraphProjection.GroupBy Group, string? GroupFilter,
    IReadOnlySet<string> Collapsed, bool Focus, int Depth, bool SelectedEdgesOnly,
    int TypedFilter, int FocusDirection, int GraphWindow);

internal readonly record struct S03ViewportEffectKey(double Width, double Height, int Mode);

/// <summary>
/// Read-only native viewport. Only the pinned accepted graph is drawn;
/// no ambient Graphviz launch, HDL parsing, or trust/proof promotion.
/// </summary>
internal sealed class HwirWorkspacePage : Component<HwirPageProps>
{
    private const double InitialViewportWidth = 930;
    private const double InitialViewportHeight = 510;
    private static readonly IReadOnlySet<string> EmptyCollapsedNodes =
        new HashSet<string>(StringComparer.Ordinal);
    private CancellationTokenSource? _graphvizStop;

    public override Element Render()
    {
        string T(string value) => HwirUiStrings.Translate(value, Props.Language);
        (int mode, Action<int>? setMode) = UseState(0); // Graph / Hierarchy / Table
        (int grouping, Action<int>? setGrouping) = UseState(0); // Module / Kind / Instance
        (string? search, Action<string>? setSearch) = UseState("");
        (string? groupFilter, Action<string?>? setGroupFilter) = UseState<string?>(null);
        (IReadOnlySet<string>? collapsed, Action<IReadOnlySet<string>>? setCollapsed) =
            UseState(EmptyCollapsedNodes);
        (bool focus, Action<bool>? setFocus) = UseState(false);
        (int depth, Action<int>? setDepth) = UseState(1);
        (int typedFilter, Action<int>? setTypedFilter) = UseState(0); // All / Ports / Clock / Reset
        (bool selectedEdgesOnly, Action<bool>? setSelectedEdgesOnly) = UseState(false);
        (bool showOverviewEdges, Action<bool>? setShowOverviewEdges) = UseState(false);
        (int focusDirection, Action<int>? setFocusDirection) = UseState(0);
        (bool showFilters, Action<bool>? setShowFilters) = UseState(false);
        (bool inspectorOpen, Action<bool>? setInspectorOpen) = UseState(false);
        (string? selectedEdgeId, Action<string?>? setSelectedEdgeId) = UseState<string?>(null);
        (bool autoFit, Action<bool>? setAutoFit) = UseState(true);
        (double viewportWidth, Action<double>? setViewportWidth) = UseState(InitialViewportWidth);
        (double viewportHeight, Action<double>? setViewportHeight) = UseState(InitialViewportHeight);
        (double zoom, Action<double>? setZoom) = UseState(1.0);
        (double panX, Action<double>? setPanX) = UseState(0d);
        (double panY, Action<double>? setPanY) = UseState(0d);
        (int outlinePage, Action<int>? setOutlinePage) = UseState(0);
        ((HwirGraphProjection.Slice? Window, int Index) memberPage,
            Action<(HwirGraphProjection.Slice?, int)> setMemberPage) =
            UseState<(HwirGraphProjection.Slice?, int)>((null, 0));
        (int tablePage, Action<int>? setTablePage) = UseState(0);
        (int edgePage, Action<int>? setEdgePage) = UseState(0);
        (int graphWindow, Action<int>? setGraphWindow) = UseState(0);
        ((HwirGraphProjection.Slice? Window, string Text) windowJump,
            Action<(HwirGraphProjection.Slice?, string)> setWindowJump) =
            UseState<(HwirGraphProjection.Slice?, string)>((null, ""));
        ElementRef<TextBox> windowJumpRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TextBox>();
        (string? notice, Action<string>? setNotice) = UseState("");
        (GraphvizLayoutResult? graphvizResult, Action<GraphvizLayoutResult?>? setGraphvizResult) =
            UseState<GraphvizLayoutResult?>(null);
        (bool graphvizRunning, Action<bool>? setGraphvizRunning) = UseState(false);
        (S03IndexResult? indexed, Action<S03IndexResult?>? setIndexed) = UseState<S03IndexResult?>(null);
        (S03ProjectionResult? projected, Action<S03ProjectionResult?>? setProjected) = UseState<S03ProjectionResult?>(null);
        (S03FindRequest? findRequest, Action<S03FindRequest?>? setFindRequest) =
            UseState<S03FindRequest?>(null);
        (S03FindResult? findResult, Action<S03FindResult?>? setFindResult) =
            UseState<S03FindResult?>(null);
        ElementRef<Grid> viewportRef = this.UseElementRef<Grid>();
        ElementRef<Canvas> surfaceRef = this.UseElementRef<Canvas>();
        ElementRef<TextBox> searchRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TextBox>();

        (HwirGraphCapture? capture, string? captureReason) = UseMemo(
            () => HwirGraphCapture.Inspect(Props.Session, Props.Revision),
            Props.Session, Props.Revision);

        // The accepted byte identity (not just a module name) owns every worker.
        UseEffect(() =>
        {
            if (capture is null) return () => { };
            CancellationTokenSource stop = new();
            _ = Task.Run(() =>
            {
                HwirGraphProjection.Index? index = null;
                string? error = null;
                try { index = HwirGraphProjection.Index.Create(capture.Graph, stop.Token); }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }
                if (stop.IsCancellationRequested) return;
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!stop.IsCancellationRequested &&
                        capture.IsCurrent(Props.Session, Props.Revision))
                        setIndexed(new S03IndexResult(capture, index, error));
                });
            }, stop.Token);
            return () => stop.Cancel();
        }, capture);

        HwirGraphProjection.Index? index =
            ReferenceEquals(indexed?.Capture, capture) ? indexed?.Index : null;
        // Search is user initiated, runs off Render, and is bound to the
        // exact inspected capture AND pre-search selection epoch.
        UseEffect(() =>
        {
            if (findRequest is null || capture is null ||
                !ReferenceEquals(findRequest.Capture, capture) ||
                !ReferenceEquals(findRequest.Index, index))
                return () => { };
            CancellationTokenSource stop = new();
            _ = Task.Run(() =>
            {
                HwirGraphProjection.SearchHit? hit = null;
                string? error = null;
                try
                {
                    hit = findRequest.Index.FindMatch(findRequest.Query,
                        findRequest.AfterId, findRequest.Reverse, stop.Token);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }
                if (stop.IsCancellationRequested) return;
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (stop.IsCancellationRequested || Props.Stale ||
                        !findRequest.Capture.IsCurrent(Props.Session, Props.Revision) ||
                        !string.Equals(Props.SelectedId, findRequest.SelectedId,
                            StringComparison.Ordinal)) return;
                    setFindResult(new S03FindResult(findRequest, hit, error));
                    if (error is not null)
                    {
                        setNotice("Search unavailable: " + error +
                            " · no selection changed.");
                        return;
                    }
                    if (hit?.Node is not { } node)
                    {
                        setNotice("No admitted unique published HWIR node matches this query.");
                        return;
                    }
                    // A matching name is never a source/RTL relation.
                    // Navigate only to the exact admitted published node ID.
                    setMode(0);
                    setGrouping(0);
                    setGroupFilter(null);
                    setCollapsed(new HashSet<string>(StringComparer.Ordinal));
                    setFocus(true);
                    setDepth(2);
                    setTypedFilter(0);
                    setSelectedEdgesOnly(false);
                    setFocusDirection(0);
                    setGraphWindow(0);
                    setSelectedEdgeId(null);
                    setInspectorOpen(true);
                    setAutoFit(true);
                    Props.SelectNode(node.Id);
                    setNotice("Match " + hit.Position + "/" + hit.Count +
                        (hit.ExactId ? " · exact ID" : " · published ID") +
                        (hit.Wrapped ? " · wrapped" : "") +
                        " · StructuralOnly / Unqualified.");
                });
            }, stop.Token);
            return () => stop.Cancel();
        }, findRequest, capture, index);

        // A change in the admitted graph retires its UI request. Readiness
        // changes during a run must not cancel the very operation that owns it.
        UseEffect(() =>
        {
            setGraphvizRunning(false);
            return () =>
            {
                CancellationTokenSource? old = _graphvizStop;
                _graphvizStop = null;
                old?.Cancel();
            };
        }, capture, Props.Stale);

        void RunGraphviz() => _ = RunGraphvizOnUiAsync();

        async Task RunGraphvizOnUiAsync()
        {
            if (!Props.GraphvizReady || Props.Stale || capture is null ||
                Props.RunGraphviz is not { } run || _graphvizStop is not null ||
                !capture.IsCurrent(Props.Session, Props.Revision)) return;
            CancellationTokenSource stop = new();
            _graphvizStop = stop;
            setGraphvizRunning(true);
            setGraphvizResult(null);
            try
            {
                // UI owns admission and lifecycle; the existing provider owns
                // asynchronous process work. Do not start the UI callback in Task.Run.
                GraphvizLayoutResult result = await run(capture.Graph, stop.Token);
                if (!ReferenceEquals(_graphvizStop, stop) || stop.IsCancellationRequested ||
                    Props.Stale || !capture.IsCurrent(Props.Session, Props.Revision)) return;
                setGraphvizResult(result);
                setNotice(result.Outcome == GraphvizLayoutOutcome.CandidateReady
                    ? "Sanitized Graphviz layout ready · visualization only · not evidence."
                    : "Graphviz blocked: " + result.Diagnostic);
            }
            catch (OperationCanceledException)
            {
                if (ReferenceEquals(_graphvizStop, stop))
                    setNotice("Graphviz action cancelled; provider task returned.");
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_graphvizStop, stop))
                    setNotice("Graphviz action failed: " + ex.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(_graphvizStop, stop))
                {
                    _graphvizStop = null;
                    setGraphvizRunning(false);
                }
                stop.Dispose();
            }
        }

        void CancelGraphviz()
        {
            if (_graphvizStop is not { } stop || stop.IsCancellationRequested) return;
            stop.Cancel();
            setNotice("Graphviz cancellation requested; waiting for provider return.");
        }

        async Task SaveGraphvizSvgAsync()
        {
            if (graphvizResult is not { Outcome: GraphvizLayoutOutcome.CandidateReady,
                    DisplaySvg: { } svg } || Props.SaveGraphvizSvg is null || capture is null ||
                Props.Stale || !capture.IsCurrent(Props.Session, Props.Revision)) return;
            try
            {
                string expectedSha = graphvizResult.DisplaySvgSha256 ?? "";
                if (!SvgDisplaySanitizer.TryCreate(svg.Markup, out SafeSvgDocument? verified,
                        out _) || verified is null ||
                    !string.Equals(expectedSha, Convert.ToHexString(
                        System.Security.Cryptography.SHA256.HashData(
                            System.Text.Encoding.UTF8.GetBytes(verified.Markup))),
                        StringComparison.OrdinalIgnoreCase))
                {
                    setNotice("SVG candidate changed or failed sanitization; it was not saved.");
                    return;
                }
                string? outcome = await Props.SaveGraphvizSvg(verified.Markup);
                setNotice(outcome is null
                    ? "SVG save cancelled."
                    : outcome.StartsWith("Saved", StringComparison.Ordinal)
                        ? "Sanitized SVG saved for visualization only · not evidence."
                        : outcome);
            }
            catch (Exception ex)
            {
                setNotice("SVG save failed: " + ex.GetType().Name);
            }
        }

        UseEffect(() =>
        {
            setFindRequest(null);
            setFindResult(null);
            setSearch("");
            setGroupFilter(null);
            setCollapsed(new HashSet<string>(StringComparer.Ordinal));
            setGraphWindow(0);
            setFocus(false);
            setSelectedEdgeId(null);
            setAutoFit(true);
            return () => { };
        }, capture);

        HwirGraphProjection.GroupBy group = (HwirGraphProjection.GroupBy)Math.Clamp(grouping, 0, 2);
        S03ProjectionMemoKey projectionKey = new(index, Props.SelectedId, group,
            groupFilter, collapsed!, focus, depth, selectedEdgesOnly, typedFilter,
            focusDirection, graphWindow);
        S03ProjectionRequest? request = UseMemo(
            () => projectionKey.Index is null ? null :
                // Search is an action, not a filter that can hide the selected
                // fan-in/fan-out path. Use explicit bounded group/kind filters.
                new S03ProjectionRequest(projectionKey.Index, projectionKey.SelectedId, "",
                    projectionKey.Group, projectionKey.GroupFilter, projectionKey.Collapsed,
                    projectionKey.Focus, projectionKey.Depth, projectionKey.SelectedEdgesOnly,
                    projectionKey.TypedFilter, projectionKey.FocusDirection,
                    projectionKey.GraphWindow * HwirGraphProjection.MaxVisibleNodes),
            projectionKey);

        // Projection scans and layout are off the Reactor Render/UI thread.
        // Both the query and the capture are checked before accepting callbacks.
        UseEffect(() =>
        {
            if (request is null || capture is null) return () => { };
            CancellationTokenSource stop = new();
            _ = Task.Run(() =>
            {
                HwirGraphProjection.Slice? slice = null;
                string? error = null;
                bool compactOverview = false;
                try
                {
                    Func<StudioGraphNode, bool>? nodes = request.TypedFilter == 1
                        ? n => n.Kind is StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort
                        : null;
                    StudioGraphEdgeKind? edges = request.TypedFilter switch
                    {
                        2 => StudioGraphEdgeKind.Clock,
                        3 => StudioGraphEdgeKind.Reset,
                        _ => null
                    };
                    slice = request.Index.Project(request.SelectedId, request.Search,
                        request.Group, request.Collapsed, request.Depth,
                        request.Focus, request.SelectedEdgesOnly, request.GroupFilter,
                        (HwirGraphProjection.FocusDirection)Math.Clamp(
                            request.FocusDirection, 0, 2), nodes, edges, stop.Token,
                        request.WindowOffset);
                    slice = HwirDirectedLayout.Arrange(slice, out compactOverview, stop.Token);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }
                if (stop.IsCancellationRequested) return;
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!stop.IsCancellationRequested &&
                        capture.IsCurrent(Props.Session, Props.Revision))
                        setProjected(new S03ProjectionResult(request, slice, error, compactOverview));
                });
            }, stop.Token);
            return () => stop.Cancel();
        }, request);

        HwirGraphProjection.Slice? view = ReferenceEquals(projected?.Request, request)
            ? projected?.Slice : null;
        bool compact = view is not null && projected!.CompactOverview;
        int windowCount = HwirGraphWindowNavigation.WindowCount(view);
        int currentWindow = view?.WindowStart / HwirGraphProjection.MaxVisibleNodes ?? 0;
        string jumpText = ReferenceEquals(windowJump.Window, view) ? windowJump.Text : "";
        bool canNavigateWindows = view is not null && windowCount > 0 && !Props.Stale;

        void MoveWindow(int target)
        {
            if (!canNavigateWindows || Props.Stale || capture is null ||
                !capture.IsCurrent(Props.Session, Props.Revision) ||
                target < 0 || target >= windowCount || target == currentWindow)
                return;
            setGraphWindow(target);
            setAutoFit(true);
            setSelectedEdgeId(null);
            setWindowJump((null, ""));
            setNotice("");
        }

        void JumpWindow()
        {
            if (!canNavigateWindows || Props.Stale || capture is null ||
                !capture.IsCurrent(Props.Session, Props.Revision)) return;
            if (HwirGraphWindowNavigation.ParseWindow(view, jumpText) is { } target)
                MoveWindow(target);
            else
                setNotice($"Enter a window number from 1 to {windowCount}.");
        }

        // Fit only the immutable, already projected slice. Resizing the native
        // editor re-fits while auto-fit is armed; manual zoom/pan disarms it.
        UseEffect(() =>
        {
            if (view is not null && autoFit && mode == 0)
            {
                HwirDirectedLayout.Viewport fit = HwirDirectedLayout.Fit(view, viewportWidth, viewportHeight, compact);
                setZoom(fit.Zoom);
                setPanX(fit.PanX);
                setPanY(fit.PanY);
            }
            return () => { };
        }, view, autoFit, UseMemo(
            () => new S03ViewportEffectKey(viewportWidth, viewportHeight, mode),
            viewportWidth, viewportHeight, mode));

        bool Select(string id)
        {
            if (Props.Stale || capture is null ||
                !capture.IsCurrent(Props.Session, Props.Revision) ||
                index?.Find(id) is null) return false;
            Props.SelectNode(id);
            return true;
        }

        void Fit()
        {
            if (view is null) return;
            HwirDirectedLayout.Viewport fit = HwirDirectedLayout.Fit(view, viewportWidth, viewportHeight, compact);
            setAutoFit(true);
            setZoom(fit.Zoom);
            setPanX(fit.PanX);
            setPanY(fit.PanY);
        }

        void FindNode(bool reverse = false, bool advance = false)
        {
            if (capture is null || index is null || Props.Stale ||
                !capture.IsCurrent(Props.Session, Props.Revision))
            {
                setNotice("Stale or absent graph: search is unavailable.");
                return;
            }
            string query = (search ?? "").Trim();
            if (query.Length == 0)
            {
                setNotice("Enter a published node ID, name fragment or kind.");
                return;
            }
            bool sameResult = findResult?.Hit?.Node is not null &&
                ReferenceEquals(findResult.Request.Capture, capture) &&
                ReferenceEquals(findResult.Request.Index, index) &&
                string.Equals(findResult.Request.Query, query, StringComparison.Ordinal);
            string? cursor = advance && sameResult
                ? findResult!.Hit!.Node!.Id : null;
            setFindResult(null);
            setFindRequest(new S03FindRequest(capture, index, query, cursor,
                reverse, (findRequest?.Sequence ?? 0) + 1, Props.SelectedId));
            setNotice("Searching accepted unique HWIR IDs (cancellable)…");
        }

        bool hasSearchHit = findResult?.Hit?.Node is not null &&
            ReferenceEquals(findResult.Request.Capture, capture) &&
            ReferenceEquals(findResult.Request.Index, index) &&
            string.Equals(findResult.Request.Query, (search ?? "").Trim(),
                StringComparison.Ordinal);

        void ToggleGroup(string name)
        {
            HashSet<string> next = new(collapsed, StringComparer.Ordinal);
            if (!next.Add(name)) next.Remove(name);
            setCollapsed(next);
        }

        Element Draw(HwirGraphProjection.Slice slice)
        {
            List<Element> shapes = new();
            SolidColorBrush normal = new(Microsoft.UI.Colors.Gray);
            SolidColorBrush into = new(Microsoft.UI.Colors.DarkOrange);
            SolidColorBrush outOf = new(Microsoft.UI.Colors.DodgerBlue);
            foreach (HwirGraphProjection.PlacedEdge link in slice.Edges)
            {
                bool input = link.Edge.ToId == Props.SelectedId;
                bool output = link.Edge.FromId == Props.SelectedId;
                if (compact && !showOverviewEdges && !input && !output && selectedEdgeId != link.Edge.Id)
                    continue;
                SolidColorBrush stroke = input ? into : output ? outOf : normal;
                double thick = input || output || selectedEdgeId == link.Edge.Id ? 2.8 : 1.5;
                IReadOnlyList<HwirDirectedLayout.Point> route = HwirDirectedLayout.Route(link, compact);
                for (int part = 1; part < route.Count; part++)
                {
                    HwirDirectedLayout.Point a = route[part - 1];
                    HwirDirectedLayout.Point b = route[part];
                    shapes.Add(Line(a.X * zoom + panX, a.Y * zoom + panY,
                        b.X * zoom + panX, b.Y * zoom + panY)
                        .Stroke(stroke).StrokeThickness(thick)
                        .WithKey("edge:" + link.Edge.Id + ":" + part));
                }
                HwirDirectedLayout.Point tip = route[^1];
                HwirDirectedLayout.Point beforeTip = route[^2];
                double angle = Math.Atan2(tip.Y - beforeTip.Y, tip.X - beforeTip.X);
                for (int wing = -1; wing <= 1; wing += 2)
                    shapes.Add(Line(tip.X * zoom + panX, tip.Y * zoom + panY,
                        (tip.X - 11 * Math.Cos(angle + wing * 0.58)) * zoom + panX,
                        (tip.Y - 11 * Math.Sin(angle + wing * 0.58)) * zoom + panY)
                        .Stroke(stroke).StrokeThickness(thick)
                        .WithKey("arrow:" + link.Edge.Id + ":" + wing));
                // Explicit hit target: this button selects the *published* edge,
                // not a new junction at a line crossing.
                HwirDirectedLayout.Point hit = route[route.Count / 2];
                string role = HwirGraphProjection.DescribeRole(link.Role);
                shapes.Add(Button(HwirGraphProjection.EdgeMarker(link.Role), () =>
                    {
                        setSelectedEdgeId(link.Edge.Id);
                        setInspectorOpen(true);
                    })
                    .Width(26).Height(26)
                    .Canvas(hit.X * zoom + panX - 13, hit.Y * zoom + panY - 13)
                    .AutomationName("Inspect published HWIR edge " +
                        UiSafetyPolicy.Preview(link.Edge.Id, 100) + " · " + role)
                    .ToolTip("Published " + link.Edge.Kind + " edge " +
                        UiSafetyPolicy.Preview(link.Edge.Id, 100) + " · " + role)
                    .WithKey("edge-hit:" + link.Edge.Id));
            }
            foreach (HwirGraphProjection.PlacedNode placed in slice.Nodes)
            {
                StudioGraphNode node = placed.Node;
                double fontSize = Math.Clamp(14 * zoom, 9, 18);
                string name = UiSafetyPolicy.Preview(node.DisplayName, 120).Replace('\n', ' ');
                string prefix = node.Kind switch
                {
                    StudioGraphNodeKind.InputPort => "IN",
                    StudioGraphNodeKind.OutputPort => "OUT",
                    StudioGraphNodeKind.Operation => "OP",
                    StudioGraphNodeKind.Module => "MODULE",
                    StudioGraphNodeKind.Instance => "INSTANCE",
                    _ => node.Kind.ToString()
                };
                string marker = Props.SelectedId == node.Id ? "● " : "";
                string caption = marker + (compact
                    ? CompactNodeCaption(name, HwirDirectedLayout.NodeWidth * zoom, fontSize, marker.Length)
                    : prefix + " · " + UiSafetyPolicy.Preview(name, 26));
                shapes.Add(Button(caption,
                    () =>
                    {
                        Select(node.Id);
                        setSelectedEdgeId(null);
                        setInspectorOpen(true);
                        if (!compact)
                        {
                            setAutoFit(false);
                            setPanX(viewportWidth / 2 - (placed.X +
                                HwirDirectedLayout.NodeWidth / 2) * zoom);
                            setPanY(viewportHeight / 2 - (placed.Y +
                                HwirDirectedLayout.NodeHeight / 2) * zoom);
                        }
                    })
                    .Width(HwirDirectedLayout.NodeWidth * zoom)
                    .Height(HwirDirectedLayout.NodeHeight * zoom)
                    .Padding(4)
                    .FontSize(fontSize)
                    .Canvas(placed.X * zoom + panX, placed.Y * zoom + panY)
                    .AutomationName("HWIR " + node.Kind + " " +
                        UiSafetyPolicy.Preview(node.Id, 100) +
                        (Props.SelectedId == node.Id ? ", selected" : ""))
                    .ToolTip(name + " · " + node.Kind + " · " + UiSafetyPolicy.Preview(node.Id, 120))
                    .WithKey("node:" + node.Id));
            }
            StudioGraphNode? selectedNode = index?.Find(Props.SelectedId);
            HwirGraphProjection.PlacedEdge? selectedLink = selectedEdgeId is null ? null :
                slice.Edges.FirstOrDefault(e => e.Edge.Id == selectedEdgeId);
            StudioGraphEdge? selectedEdge = selectedLink?.Edge;
            Element details;
            if (selectedEdge is not null)
                details = VStack(7,
                    TextBlock(T("Directed edge")).Bold(),
                    TextBlock(T("ID: ") + selectedEdge.Id)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock(T("Kind: ") + selectedEdge.Kind),
                    TextBlock(T("Layout role: ") +
                        HwirGraphProjection.DescribeRole(selectedLink!.Role))
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock(T("Visible window only · not hardware admission or proof."))
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).FontSize(11),
                    TextBlock(T("Pin / bus width: Unknown (not published)")),
                    TextBlock(T("Label: ") + (selectedEdge.Label ?? T("Unknown"))),
                    Button(T("From · ") + UiSafetyPolicy.Preview(selectedEdge.FromId, 35),
                        () => { Select(selectedEdge.FromId); setSelectedEdgeId(null); }),
                    Button(T("To · ") + UiSafetyPolicy.Preview(selectedEdge.ToId, 35),
                        () => { Select(selectedEdge.ToId); setSelectedEdgeId(null); }));
            else if (selectedNode is not null)
            {
                IReadOnlyList<StudioGraphEdge> incidents = index!.SelectedEdges(selectedNode.Id, 8);
                details = VStack(7,
                    TextBlock(T("Node · ") + selectedNode.Kind).Bold(),
                    TextBlock(T("ID: ") + selectedNode.Id)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock(T("Module: ") + (selectedNode.ModuleId ?? T("Unknown"))),
                    TextBlock(T("Width: ") + (selectedNode.Width ?? T("Unknown"))),
                    TextBlock(T("Source: candidate hint only · cross-probe unavailable"))
                        .FontSize(11),
                    TextBlock(T("Published incident edges: ") + index.IncidentEdgeCount(selectedNode.Id)),
                    ForEach(incidents, edge =>
                        Button(edge.Kind + " · " + UiSafetyPolicy.Preview(edge.Id, 27), () =>
                        {
                            setSelectedEdgeId(edge.Id);
                            setFocus(true);
                            setDepth(2);
                            setGroupFilter(null);
                            setAutoFit(true);
                        }).AutomationName(T("Inspect published edge ") +
                            UiSafetyPolicy.Preview(edge.Id, 100)).WithKey("incident:" + edge.Id)));
            }
            else
                details = TextBlock(selectedEdgeId is null
                    ? T("Select a published node or edge on the canvas.")
                    : T("Selected edge is outside the bounded slice; select its endpoint or narrow the scope."));
            Element inspector = ScrollView(VStack(9,
                HStack(6, TextBlock(T("Graph Inspector")).Bold(),
                    Button("×", () => setInspectorOpen(false))
                        .AutomationName(T("Close HWIR Inspector"))),
                details,
                TextBlock(T("Snapshot: ") + UiSafetyPolicy.Preview(
                    capture?.Graph.SnapshotId, 64)).FontSize(11)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock(T("Artifact: ") + (capture?.ArtifactId ?? T("Unknown")))
                    .FontSize(11),
                TextBlock("Selected Core root: " + UiSafetyPolicy.Preview(capture?.SelectedRootId ?? "Not selected", 128))
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock("Graph top ID: " + UiSafetyPolicy.Preview(capture?.Graph.TopModuleId ?? "Unknown", 128))
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock("Canonical HWIR digest (index): " + (capture?.CanonicalHwirSha256 ?? "Not published"))
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock(T("SHA-256: ") + (capture?.Sha256 ?? T("Unknown")))
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock(T("Unresolved/ambiguous edges: ") + (index?.IssueCount ?? 0))
                    .FontSize(11),
                TextBlock(T("No exact source/RTL relation admitted in this view."))
                    .FontSize(11).Opacity(0.7)
            ).Padding(10)).Width(278);

            // The allocated viewport owns clipping and input. Only its graph child
            // receives the transient pan translation.
            Element viewport = Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Star()],
                Canvas(shapes.ToArray()).Ref(surfaceRef).Grid(row: 0, column: 0))
                .Ref(viewportRef)
                .Background(Theme.LayerFill)
                .OnSizeChanged((sender, args) =>
                {
                    double width = args.NewSize.Width;
                    double height = args.NewSize.Height;
                    if (!double.IsFinite(width) || !double.IsFinite(height) ||
                        width < 0 || height < 0 || sender is not Grid host)
                        return;
                    Rect bounds = new Rect(0, 0, width, height);
                    if (host.Clip is RectangleGeometry clip)
                        clip.Rect = bounds;
                    else
                        host.Clip = new RectangleGeometry { Rect = bounds };

                    if (width > 0 && Math.Abs(width - viewportWidth) >= 1)
                        setViewportWidth(width);
                    if (height > 0 && Math.Abs(height - viewportHeight) >= 1)
                        setViewportHeight(height);
                })
                .OnPointerWheelChanged((_, e) =>
                {
                    if (viewportRef.Current is not { } nativeViewport) return;
                    int delta = e.GetCurrentPoint(nativeViewport).Properties.MouseWheelDelta;
                    if (delta == 0) return;
                    Point pointer = e.GetCurrentPoint(nativeViewport).Position;
                    HwirDirectedLayout.Viewport next = HwirDirectedLayout.ZoomAt(
                        new(zoom, panX, panY), pointer.X, pointer.Y,
                        delta > 0 ? 1.12 : 1 / 1.12);
                    setAutoFit(false);
                    setZoom(next.Zoom);
                    setPanX(next.PanX);
                    setPanY(next.PanY);
                    e.Handled = true;
                })
                .OnPan(
                    onChanged: g =>
                    {
                        if (surfaceRef.Current is { } surface)
                            surface.Translation = new Vector3(
                                (float)Math.Clamp(g.Translation.X, -20000, 20000),
                                (float)Math.Clamp(g.Translation.Y, -20000, 20000), 0);
                    },
                    onEnded: g =>
                    {
                        setAutoFit(false);
                        setPanX(Math.Clamp(panX + g.Translation.X, -20000, 20000));
                        setPanY(Math.Clamp(panY + g.Translation.Y, -20000, 20000));
                        if (surfaceRef.Current is { } surface)
                            surface.Translation = Vector3.Zero;
                    },
                    minimumDistance: 8, withInertia: false);

            return Grid(
                columns: [GridSize.Star(), GridSize.Auto],
                rows: [GridSize.Star()],
                Grid(
                    columns: [GridSize.Star()],
                    rows: [GridSize.Star(), GridSize.Auto],
                    viewport.Grid(row: 0, column: 0),
                    VStack(0, TextBlock("STRUCTURAL · UNQUALIFIED").FontSize(11))
                        .Padding(6).Grid(row: 1, column: 0))
                    .Background(Theme.LayerFill).Grid(row: 0, column: 0),
                (inspectorOpen ? inspector : Empty()).Grid(row: 0, column: 1));
        }

        Element RenderHierarchy()
        {
            if (index is null)
                return WorkspaceChrome.Empty("Indexing", "Read-only published graph index pending.");
            int count = index.GroupCount(group);
            int last = Math.Max(0, (count - 1) / 24);
            int page = Math.Clamp(outlinePage, 0, last);
            IReadOnlyList<(string Group, int Count)> outline = index.GroupOutline(group, page * 24, 24);
            HwirHierarchyMemberPage members = HwirHierarchyMemberPage.Read(view,
                ReferenceEquals(memberPage.Window, view) ? memberPage.Index : 0);
            return Grid(
                columns: [GridSize.Px(285), GridSize.Star()],
                rows: [GridSize.Auto, GridSize.Star()],
                HStack(7,
                    Button("Module scopes", () =>
                    {
                        setGrouping(0); setGroupFilter(null); setOutlinePage(0);
                        setGraphWindow(0);
                    }),
                    Button("Kinds", () =>
                    {
                        setGrouping(1); setGroupFilter(null); setOutlinePage(0);
                        setGraphWindow(0);
                    }),
                    Button("Instances", () =>
                    {
                        setGrouping(2); setGroupFilter(null); setOutlinePage(0);
                        setGraphWindow(0);
                    }),
                    Button("All", () => { setGroupFilter(null); setGraphWindow(0); setAutoFit(true); }))
                    .Grid(row: 0, column: 0, columnSpan: 2),
                ScrollView(VStack(6,
                    HStack(6,
                        Button("‹", () => setOutlinePage(page - 1))
                            .IsEnabled(page > 0).AutomationName("Previous HWIR scope page"),
                        TextBlock($"{page + 1}/{last + 1} · {count} scopes"),
                        Button("›", () => setOutlinePage(page + 1))
                            .IsEnabled(page < last).AutomationName("Next HWIR scope page")),
                    ForEach(outline, item =>
                        HStack(4,
                            Button((item.Group == groupFilter ? "● " : "") +
                                UiSafetyPolicy.Preview(item.Group, 29) +
                                " (" + item.Count + ")", () =>
                                {
                                    setGroupFilter(item.Group);
                                    setFocus(false);
                                    setGraphWindow(0);
                                    if (collapsed.Contains(item.Group)) ToggleGroup(item.Group);
                                    setAutoFit(true);
                                })
                                .AutomationName("Show published HWIR scope " +
                                    UiSafetyPolicy.Preview(item.Group, 75)),
                            Button(collapsed.Contains(item.Group) ? "▸" : "▾",
                                () => ToggleGroup(item.Group))
                                .AutomationName("Collapse or expand scope " +
                                    UiSafetyPolicy.Preview(item.Group, 75))
                        ).WithKey("scope:" + item.Group))
                ).Padding(8)).Grid(row: 1, column: 0),
                ScrollView(VStack(7,
                    TextBlock("Published scope members").Bold(),
                    TextBlock(groupFilter is null ? "All indexed scopes" :
                        "Current scope: " + UiSafetyPolicy.Preview(groupFilter, 80))
                        .FontSize(11),
                    view is null ? TextBlock("Preparing scope members…") :
                        members.PageCount == 0 ? TextBlock("No visible members. Select a scope or clear filters.") :
                        HStack(6,
                            Button("‹", () => setMemberPage((view, members.Index - 1)))
                                .IsEnabled(members.Index > 0)
                                .AutomationName("Previous HWIR scope member page"),
                            TextBlock($"Page {members.Index + 1}/{members.PageCount} in this graph window"),
                            Button("›", () => setMemberPage((view, members.Index + 1)))
                                .IsEnabled(members.Index + 1 < members.PageCount)
                                .AutomationName("Next HWIR scope member page")),
                    ForEach(members.Nodes, member =>
                        Button(member.Node.Kind + "  ·  " +
                            UiSafetyPolicy.Preview(member.Node.Id, 72),
                            () =>
                            {
                                if (!Select(member.Node.Id)) return;
                                setGroupFilter(null);
                                setGraphWindow(0);
                                setFocus(true);
                                setDepth(2);
                                setAutoFit(true);
                                setInspectorOpen(true);
                                setMode(0);
                            })
                            .AutomationName("Inspect HWIR scope member " +
                                UiSafetyPolicy.Preview(member.Node.Id, 100))
                            .WithKey("member:" + member.Node.Id)),
                    TextBlock("Definitions, instances and ports are separate published nodes. " +
                        "An instance parent path is Unknown unless supplied by the producer.")
                        .FontSize(11).Opacity(0.7)
                ).Padding(8)).Grid(row: 1, column: 1));
        }

        Element RenderTable(HwirGraphProjection.Slice slice)
        {
            int last = Math.Max(0, (slice.Nodes.Count - 1) / 20);
            int current = Math.Clamp(tablePage, 0, last);
            HwirGraphProjection.PlacedNode[] rows = slice.Nodes.Skip(current * 20).Take(20).ToArray();
            int edgeLast = Math.Max(0, (slice.Edges.Count - 1) / 12);
            int currentEdge = Math.Clamp(edgePage, 0, edgeLast);
            HwirGraphProjection.PlacedEdge[] edgeRows = slice.Edges.Skip(currentEdge * 12).Take(12).ToArray();
            return Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto, GridSize.Star()],
                HStack(9,
                    TextBlock($"Nodes · {slice.Nodes.Count} bounded").Bold(),
                    Button("‹", () => setTablePage(current - 1))
                        .IsEnabled(current > 0).AutomationName("Previous HWIR node table page"),
                    TextBlock($"{current + 1}/{last + 1}"),
                    Button("›", () => setTablePage(current + 1))
                        .IsEnabled(current < last).AutomationName("Next HWIR node table page"))
                    .Grid(row: 0, column: 0),
                ScrollView(VStack(4,
                    ForEach(rows, item =>
                        Button(HStack(9,
                            TextBlock(item.Node.Id == Props.SelectedId ? "●" : "○"),
                            TextBlock(UiSafetyPolicy.Preview(item.Node.Id, 64)).Width(290),
                            TextBlock(item.Node.Kind.ToString()).Width(130),
                            TextBlock("Width: " + (item.Node.Width ?? "Unknown"))),
                            () =>
                            {
                                Select(item.Node.Id);
                                setFocus(true); setDepth(2); setGroupFilter(null);
                                setGraphWindow(0);
                                setAutoFit(true); setInspectorOpen(true); setMode(0);
                            })
                            .AutomationName("Inspect HWIR node on canvas " +
                                UiSafetyPolicy.Preview(item.Node.Id, 100))
                            .WithKey("row:" + item.Node.Id))
                ).Padding(4)).Grid(row: 1, column: 0),
                HStack(9,
                    TextBlock($"Directed edges · {slice.Edges.Count} bounded").Bold(),
                    Button("‹", () => setEdgePage(currentEdge - 1))
                        .IsEnabled(currentEdge > 0).AutomationName("Previous HWIR edge table page"),
                    TextBlock($"{currentEdge + 1}/{edgeLast + 1}"),
                    Button("›", () => setEdgePage(currentEdge + 1))
                        .IsEnabled(currentEdge < edgeLast).AutomationName("Next HWIR edge table page"))
                    .Grid(row: 2, column: 0),
                ScrollView(VStack(4,
                    ForEach(edgeRows, item =>
                        Button(item.Edge.Kind + "  ·  " +
                            HwirGraphProjection.DescribeRole(item.Role) + "  ·  " +
                            UiSafetyPolicy.Preview(item.Edge.Id, 48) + "  ·  " +
                            UiSafetyPolicy.Preview(item.Edge.FromId, 34) + " → " +
                            UiSafetyPolicy.Preview(item.Edge.ToId, 34),
                            () =>
                            {
                                setSelectedEdgeId(item.Edge.Id);
                                setInspectorOpen(true); setAutoFit(true); setMode(0);
                            })
                            .AutomationName("Inspect directed HWIR edge on canvas " +
                                UiSafetyPolicy.Preview(item.Edge.Id, 100) + " · " +
                                HwirGraphProjection.DescribeRole(item.Role))
                            .WithKey("edge-row:" + item.Edge.Id))
                ).Padding(4)).Grid(row: 3, column: 0));
        }

        Element body;
        if (capture is null)
            body = WorkspaceChrome.Empty("HWIR unavailable", captureReason);
        else if (index is null)
            body = WorkspaceChrome.Empty(
                indexed is not null && ReferenceEquals(indexed.Capture, capture) &&
                indexed.Error is not null ? "Graph rejected" : "Preparing graph",
                indexed is not null && ReferenceEquals(indexed.Capture, capture) &&
                indexed.Error is not null ? indexed.Error : "Bounded background index; no EDA process launched.");
        else if (mode == 1)
            body = RenderHierarchy();
        else if (view is null)
            body = WorkspaceChrome.Empty(
                projected is not null && ReferenceEquals(projected.Request, request) &&
                projected.Error is not null ? "Projection rejected" : "Preparing visible slice",
                projected is not null && ReferenceEquals(projected.Request, request) &&
                projected.Error is not null ? projected.Error : "Cancellable deterministic local layout; no Graphviz required.");
        else
            body = mode == 0 ? Draw(view) : RenderTable(view);

        Element toolbar = HStack(6,
            Button(T("Graph"), () => { setMode(0); setAutoFit(true); })
                .AutomationName(T("HWIR graph view")),
            Button(T("Hierarchy"), () => setMode(1))
                .AutomationName(T("HWIR hierarchy view")),
            Button(T("Table"), () => { setMode(2); setTablePage(0); })
                .AutomationName(T("HWIR table view")),
            Props.GraphvizReady && !Props.Stale
                ? Button(graphvizRunning ? "Graphviz running…" : "Run pinned Graphviz once",
                    RunGraphviz).IsEnabled(!graphvizRunning)
                    .AutomationName("Run explicitly approved pinned Graphviz once")
                : Button("Graphviz unavailable", () => { }).IsEnabled(false)
                    .AutomationName("Graphviz unavailable; inspect the pinned profile in Tool Center"),
            graphvizRunning ? Button("Cancel Graphviz", CancelGraphviz)
                .AutomationName("Cancel Graphviz process") : Empty(),
            graphvizResult is { Outcome: GraphvizLayoutOutcome.CandidateReady,
                    DisplaySvg: not null }
                ? HStack(4,
                    TextBlock("Visualization candidate · " +
                        (graphvizResult.CandidateSvgSha256 ?? "SHA unavailable") + " · not evidence"),
                    Button("Save sanitized SVG", () => _ = SaveGraphvizSvgAsync())
                        .IsEnabled(Props.SaveGraphvizSvg is not null && !Props.Stale)
                        .AutomationName("Save sanitized Graphviz SVG for visualization only"))
                : Empty(),
            TextBox(search, value =>
                {
                    setSearch(value.Length > 128 ? value[..128] : value);
                    setFindRequest(null);
                    setFindResult(null);
                },
                placeholderText: T("HWIR ID / name / kind")).Width(170).Ref(searchRef)
                .AutomationName(T("Search admitted HWIR node IDs, Control F")),
            Button(T("Find"), () => FindNode()).IsEnabled(index is not null && !Props.Stale)
                .AutomationName(T("Find first matching published HWIR node, Enter")),
            Button("‹", () => FindNode(reverse: true, advance: true))
                .IsEnabled(hasSearchHit && findResult!.Hit!.Count > 1)
                .AutomationName(T("Previous matching HWIR node, Shift F3")),
            Button("›", () => FindNode(advance: true))
                .IsEnabled(hasSearchHit && findResult!.Hit!.Count > 1)
                .AutomationName(T("Next matching HWIR node, F3")),
            Button(T("Fit"), Fit).IsEnabled(view is not null),
            Button("−", () =>
            {
                setAutoFit(false);
                HwirDirectedLayout.Viewport next = HwirDirectedLayout.ZoomAt(new(zoom, panX, panY),
                    viewportWidth / 2, viewportHeight / 2, 1 / 1.12);
                setZoom(next.Zoom); setPanX(next.PanX); setPanY(next.PanY);
            }).AutomationName(T("Zoom out HWIR")),
            Button("+", () =>
            {
                setAutoFit(false);
                HwirDirectedLayout.Viewport next = HwirDirectedLayout.ZoomAt(new(zoom, panX, panY),
                    viewportWidth / 2, viewportHeight / 2, 1.12);
                setZoom(next.Zoom); setPanX(next.PanX); setPanY(next.PanY);
            }).AutomationName(T("Zoom in HWIR")),
            Button(T("Top scope"), () =>
            {
                if (capture is null) return;
                string top = capture.Graph.TopModuleId;
                setGrouping(0);
                // The importer keeps child ModuleId in unprefixed producer form.
                setGroupFilter(top.StartsWith("module:", StringComparison.Ordinal)
                    ? top["module:".Length..] : top);
                setFocus(false); setGraphWindow(0); setAutoFit(true); setMode(0);
            }).IsEnabled(capture is not null && index is not null),
            Button(T(focus ? "Exit focus" : "Focus node"), () =>
                { setFocus(!focus); setGraphWindow(0); setAutoFit(true); })
                .AutomationName(T("Toggle bounded graph neighbourhood"))
                .IsEnabled(Props.SelectedId is not null),
            Button(T("Filters") + (showFilters ? " ▴" : " ▾"),
                () => setShowFilters(!showFilters))
                .AutomationName(T("Show HWIR graph filters")),
            Button(T(inspectorOpen ? "Hide details" : "Inspect"),
                () => setInspectorOpen(!inspectorOpen))
                .AutomationName(T("Toggle HWIR context inspector")));

        Element filters = showFilters ? HStack(7,
            Button(T("Depth ") + depth, () =>
                { setDepth((depth + 1) % 4); setGraphWindow(0); }),
            Button(T(focusDirection switch
                { 1 => "Fan-in", 2 => "Fan-out", _ => "Both directions" }),
                () => { setFocusDirection((focusDirection + 1) % 3); setGraphWindow(0); }),
            Button(T(typedFilter switch
                { 1 => "Ports", 2 => "Clock edges", 3 => "Reset edges", _ => "All types" }),
                () => { setTypedFilter((typedFilter + 1) % 4);
                    setGraphWindow(0); setAutoFit(true); }),
            Button(T(selectedEdgesOnly ? "Selected edges" : "All edges"),
                () => { setSelectedEdgesOnly(!selectedEdgesOnly); setGraphWindow(0); }),
            Button(T("Clear filters"), () =>
            {
                setSearch(""); setFindRequest(null); setFindResult(null);
                setGrouping(0); setGroupFilter(null);
                setFocus(false); setDepth(1); setFocusDirection(0);
                setTypedFilter(0); setSelectedEdgesOnly(false);
                setGraphWindow(0);
                setCollapsed(new HashSet<string>(StringComparer.Ordinal));
                setAutoFit(true);
            })) : Empty();

        void OnKey(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
            if (ctrl && e.Key == VirtualKey.F)
            {
                searchRef.Current?.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
                e.Handled = true;
                return;
            }
            if (e.Key == VirtualKey.F3)
            {
                bool shift = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                    VirtualKey.Shift) & CoreVirtualKeyStates.Down) != 0;
                FindNode(reverse: shift, advance: true);
                e.Handled = true;
                return;
            }
            if (e.Key == VirtualKey.Enter &&
                e.OriginalSource is Microsoft.UI.Xaml.Controls.TextBox input)
            {
                if (ReferenceEquals(input, windowJumpRef.Current))
                    JumpWindow();
                else if (ReferenceEquals(input, searchRef.Current))
                    FindNode();
                else
                    return;
                e.Handled = true;
                return;
            }
            if (e.OriginalSource is Microsoft.UI.Xaml.Controls.TextBox ||
                view is null || mode != 0 || view.Nodes.Count == 0) return;
            if (e.Key is VirtualKey.PageDown or VirtualKey.PageUp)
            {
                MoveWindow(currentWindow + (e.Key == VirtualKey.PageDown ? 1 : -1));
                e.Handled = true;
                return;
            }
            if (e.Key is not (VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down))
                return;
            HwirGraphProjection.PlacedNode current = view.Nodes.FirstOrDefault(n => n.Node.Id == Props.SelectedId)
                ?? view.Nodes[0];
            // Directional spatial navigation follows the new signal-flow layout,
            // never the former arbitrary four-column array index.
            HwirGraphProjection.PlacedNode? next = view.Nodes.Where(n => n.Node.Id != current.Node.Id)
                .Where(n => e.Key switch
                {
                    VirtualKey.Left => n.X < current.X - 1,
                    VirtualKey.Right => n.X > current.X + 1,
                    VirtualKey.Up => n.Y < current.Y - 1,
                    _ => n.Y > current.Y + 1
                })
                .OrderBy(n => e.Key is VirtualKey.Left or VirtualKey.Right
                    ? Math.Abs(n.X - current.X) + 2 * Math.Abs(n.Y - current.Y)
                    : Math.Abs(n.Y - current.Y) + 2 * Math.Abs(n.X - current.X))
                .ThenBy(n => n.Node.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (next is not null)
            {
                Select(next.Node.Id);
                setAutoFit(false);
                setPanX(viewportWidth / 2 - (next.X + HwirDirectedLayout.NodeWidth / 2) * zoom);
                setPanY(viewportHeight / 2 - (next.Y + HwirDirectedLayout.NodeHeight / 2) * zoom);
                setInspectorOpen(true);
                setSelectedEdgeId(null);
            }
            e.Handled = true;
        }

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
            VStack(4,
                HStack(12,
                    TextBlock("HWIR · " + (capture is null ? "No artifact" :
                        UiSafetyPolicy.Preview(capture.Graph.Title, 75))).Bold().FontSize(16),
                    TextBlock(Props.Stale ? "STALE" : "StructuralOnly · Unqualified")
                        .FontSize(11).Opacity(0.7)),
                toolbar, filters).Padding(6).Grid(row: 0, column: 0),
            body.Grid(row: 1, column: 0),
            VStack(4,
                HStack(9,
                    TextBlock(view is null ? captureReason :
                        view.MatchedNodes == 0 ? "No unique published nodes match this scope." :
                        $"Nodes {view.WindowStart + 1}–{view.WindowStart + view.Nodes.Count}" +
                        $" of {view.MatchedNodes} matched · " +
                        $"{view.Edges.Count} published edges in window" +
                        (view.FocusTruncated ? " · neighbourhood capped" : ""))
                        .FontSize(11),
                    Button("‹ Previous", () => MoveWindow(currentWindow - 1))
                        .IsEnabled(canNavigateWindows && currentWindow > 0)
                        .AutomationName("Previous bounded HWIR graph window, Page Up"),
                    TextBlock(view is null ? "Window pending" : windowCount == 0
                        ? "No windows" : $"Window {currentWindow + 1}/{windowCount}")
                        .FontSize(11),
                    Button("Next ›", () => MoveWindow(currentWindow + 1))
                        .IsEnabled(canNavigateWindows && currentWindow + 1 < windowCount)
                        .AutomationName("Next bounded HWIR graph window, Page Down")),
                view is not null && mode == 0 && view.Edges.Any(e =>
                    e.Role is HwirGraphProjection.LayoutEdgeRole.RegisterInput or
                        HwirGraphProjection.LayoutEdgeRole.VisibleCycle)
                    ? TextBlock(T("R: register input · C: visible rank-cycle edge · layout only"))
                        .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    : Empty(),
                compact && mode == 0 ? HStack(8,
                    TextBlock(showOverviewEdges
                        ? "Compact overview · all window edges"
                        : "Compact overview · select a node to see its edges").FontSize(11),
                    Button(showOverviewEdges ? "Selected edges only" : "Show all window edges",
                        () => setShowOverviewEdges(!showOverviewEdges))) : Empty(),
                windowCount > 1 ? HStack(7,
                    TextBox(jumpText, value => setWindowJump((view, value[..Math.Min(value.Length, 10)])),
                        placeholderText: "Window number")
                        .Width(130).IsEnabled(canNavigateWindows)
                        .Ref(windowJumpRef).AutomationName("HWIR graph window number"),
                    Button("Go to window", JumpWindow)
                        .IsEnabled(canNavigateWindows && jumpText.Length > 0)) : Empty(),
                TextBlock(view is not null && Props.SelectedId is not null &&
                    !view.Nodes.Any(n => n.Node.Id == Props.SelectedId)
                    ? "Selected node is outside this window. Use Find or Focus node to inspect it."
                    : index is null ? "Layout: deterministic local (pending)" :
                    $"Local layout · {index.IssueCount} unresolved/ambiguous edges · " +
                    "Graphviz not invoked · structural only")
                    .FontSize(11).Opacity(0.75),
                TextBlock(notice).FontSize(11).Opacity(0.75)
            ).Padding(5).Grid(row: 2, column: 0)
        ).OnPreviewKeyDown(OnKey);
    }

    private static string CompactNodeCaption(string name, double width, double fontSize, int markerLength)
    {
        // Keep the suffix visible where generated names differ only by an index.
        int limit = Math.Clamp((int)((width - 12) / (fontSize * 0.65)) - markerLength, 5, 32);
        if (name.Length <= limit) return name;
        int head = (limit - 1) / 2;
        int tail = limit - 1 - head;
        int tailStart = name.Length - tail;
        if (char.IsHighSurrogate(name[head - 1])) head--;
        if (char.IsLowSurrogate(name[tailStart])) tailStart++;
        return name[..head] + "…" + name[tailStart..];
    }
}
