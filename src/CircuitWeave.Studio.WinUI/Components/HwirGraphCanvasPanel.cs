using CircuitWeave.Studio.Contracts;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record HwirGraphIndexLoad(StudioGraphSnapshot Graph,
    HwirGraphProjection.Index? Index, string? Error);

internal sealed class HwirGraphCanvasPanel : Component<HwirGraphPanelProps>
{
    private const double CanvasWidth = 930, CanvasHeight = 510;

    public override Element Render()
    {
        (int mode, Action<int> setMode) = UseState(0); // Graph, Hierarchy, Table, Legacy
        (int grouping, Action<int> setGrouping) = UseState(0);
        (string search, Action<string> setSearch) = UseState("");
        (string? groupFilter, Action<string?> setGroupFilter) = UseState<string?>(null);
        (IReadOnlySet<string> collapsed, Action<IReadOnlySet<string>> setCollapsed) =
            UseState<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal));
        (bool focus, Action<bool> setFocus) = UseState(false);
        (bool selectedEdgesOnly, Action<bool> setSelectedEdgesOnly) = UseState(false);
        (int depth, Action<int> setDepth) = UseState(1);
        (double zoom, Action<double> setZoom) = UseState(0.85);
        (double panX, Action<double> setPanX) = UseState(0d);
        (double panY, Action<double> setPanY) = UseState(0d);
        (int tablePage, Action<int> setTablePage) = UseState(0);
        (int issuePage, Action<int> setIssuePage) = UseState(0);
        (int outlinePage, Action<int> setOutlinePage) = UseState(0);
        (int focusDirection, Action<int> setFocusDirection) = UseState(0);
        (string notice, Action<string> setNotice) = UseState("");
        (HwirGraphIndexLoad? loaded, Action<HwirGraphIndexLoad?> setLoaded) =
            UseState<HwirGraphIndexLoad?>(null);
        // Stable Reactor ref: never cache a possibly-recycled native WinUI element.
        ElementRef<Canvas> captureCanvas = this.UseElementRef<Microsoft.UI.Xaml.Controls.Canvas>();

        StudioGraphSnapshot graph = Props.Graph;
        // Local graph preferences are not evidence; when the accepted immutable
        // snapshot changes, discard filters/viewport from the previous revision.
        // Keep the user's representation mode (Graph/Hierarchy/Table/Legacy).
        UseEffect(() =>
        {
            setSearch("");
            setGroupFilter(null);
            setCollapsed(new HashSet<string>(StringComparer.Ordinal));
            setFocus(false);
            setSelectedEdgesOnly(false);
            setDepth(1);
            setTablePage(0);
            setIssuePage(0);
            setOutlinePage(0);
            setZoom(0.85);
            setPanX(0);
            setPanY(0);
            setNotice("");
        }, new object[] { graph });
        // Parse/index only in a cancelled worker, never on the UI Render thread.
        // A late result for the previous snapshot cannot become the active index.
        UseEffect(() =>
        {
            CancellationTokenSource cancellation = new();
            _ = Task.Run(() =>
            {
                HwirGraphProjection.Index? prepared = null;
                string? error = null;
                try { prepared = HwirGraphProjection.Index.Create(graph, cancellation.Token); }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }
                if (cancellation.IsCancellationRequested) return;
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!cancellation.IsCancellationRequested)
                        setLoaded(new HwirGraphIndexLoad(graph, prepared, error));
                });
            }, cancellation.Token);
            return () => cancellation.Cancel();
        }, new object[] { graph });

        HwirGraphProjection.Index? activeIndex = ReferenceEquals(loaded?.Graph, graph)
            ? loaded?.Index : null;
        HwirGraphProjection.GroupBy groupBy = (HwirGraphProjection.GroupBy)Math.Clamp(grouping, 0, 2);
        int outlineTotal = activeIndex?.GroupCount(groupBy) ?? 0;
        int outlineLastPage = Math.Max(0, (outlineTotal - 1) / 24);
        int currentOutlinePage = Math.Clamp(outlinePage, 0, outlineLastPage);
        IReadOnlyList<(string Group, int Count)> outline = UseMemo(
            () => activeIndex is null
                ? Array.Empty<(string Group, int Count)>()
                : activeIndex.GroupOutline(groupBy, currentOutlinePage * 24, 24),
            new object[] { activeIndex!, groupBy, currentOutlinePage });
        bool large = activeIndex?.PublishedNodeCount >= 1000;
        bool needsOutline = large && groupFilter is null && !focus &&
            string.IsNullOrWhiteSpace(search);
        HwirGraphProjection.Slice? slice = UseMemo(
            () => activeIndex is null || mode == 3 || needsOutline
                ? null : activeIndex.Project(Props.SelectedNodeId, search, groupBy,
                    collapsed, depth, focus, selectedEdgesOnly, groupFilter,
                    (HwirGraphProjection.FocusDirection)Math.Clamp(focusDirection, 0, 2)),
            new object[] { activeIndex!, mode, needsOutline, Props.SelectedNodeId!,
                search, groupBy, collapsed, depth, focus, selectedEdgesOnly,
                groupFilter!, focusDirection });

        if (activeIndex is null)
            return VStack(10,
                TextBlock("HWIR structural projection · " + graph.Trust + " · no proof").Bold(),
                TextBlock(ReferenceEquals(loaded?.Graph, graph) && loaded?.Error is not null
                    ? "Graph indexing rejected (" + loaded.Error + "); no unvalidated edges or legacy controls are displayed."
                    : "Preparing bounded graph index for the accepted immutable snapshot. No tools launched."),
                TextBlock("Legacy node/edge lists are available after the same snapshot passes the unique-ID graph gate."));
        HwirGraphProjection.Index index = activeIndex;
        StudioGraphNode? selected = index.Find(Props.SelectedNodeId);

        void Select(string id)
        {
            // Props.Select is already revision-gated by
            // StudioWorkbench.SelectNode(expectedSnapshotRevision); a stale callback
            // must not turn a reused ID into a selection in the newer workspace.
            if (index.Find(id) is null) return;
            Props.Select(id);
        }

        void Center(HwirGraphProjection.PlacedNode node)
        {
            setPanX(Math.Clamp(430 - (node.X + 95) * zoom, -1800, 1800));
            setPanY(Math.Clamp(235 - (node.Y + 24) * zoom, -1300, 1300));
        }

        void FitAll()
        {
            if (slice is not null && slice.Nodes.Count > 0)
            {
                int rows = (slice.Nodes.Count + 3) / 4;
                setZoom(Math.Clamp(Math.Min(860.0 / 860, 460.0 / (rows * 84 + 48)), 0.35, 2));
            }
            else setZoom(0.85);
            setPanX(0);
            setPanY(0);
        }

        void RevealGroup(StudioGraphNode node)
        {
            string group = HwirGraphProjection.Index.Group(node, groupBy);
            if (!collapsed.Contains(group)) return;
            HashSet<string> open = new(collapsed, StringComparer.Ordinal);
            open.Remove(group);
            setCollapsed(open);
        }

        void FitSelected()
        {
            if (selected is not null) RevealGroup(selected);
            if (selected is null) { setNotice("No selected published node."); return; }
            if (slice?.Nodes.FirstOrDefault(n => n.Node.Id == selected.Id) is { } placed)
            {
                Center(placed);
            }
            else
            {
                // A selected node may be outside a bounded group/viewport. Change
                // only UI filters; do not infer connectivity or load a new artifact.
                setSearch(selected.Id);
                setGroupFilter(null);
                setFocus(true);
                setDepth(0);
                setPanX(Math.Clamp(430 - 119 * zoom, -1800, 1800));
                setPanY(Math.Clamp(235 - 48 * zoom, -1300, 1300));
                setNotice("Selection centered in depth-zero exact-ID focus.");
            }
        }

        void SearchNode()
        {
            StudioGraphNode? hit = index.Search(search);
            if (hit is null) { setNotice("No matching published node."); return; }
            RevealGroup(hit);
            setSearch(hit.Id);
            setGroupFilter(null);
            setFocus(true);
            setDepth(0);
            Select(hit.Id);
            // Depth-zero focus has exactly this published node at (24,24).
            setPanX(Math.Clamp(430 - 119 * zoom, -1800, 1800));
            setPanY(Math.Clamp(235 - 48 * zoom, -1300, 1300));
            setNotice("Found exact node: " + WorkbenchPreview.Text(hit.Id, 96));
        }

        void ToggleGroup(string group)
        {
            HashSet<string> next = new(collapsed, StringComparer.Ordinal);
            if (!next.Add(group)) next.Remove(group);
            setCollapsed(next);
        }

        void CopyStructuralReport()
        {
            // Explicit user gesture, clipboard only. No files, EDA launch or
            // published artifact write. No claim of independent verification.
            string summary = "CircuitWeave Studio · STRUCTURAL HWIR UI PROJECTION · NOT VERIFIED\n" +
                "Snapshot: " + graph.SnapshotId + "\n" +
                "Trust: " + graph.Trust + "\n" +
                "Published nodes: " + index.PublishedNodeCount + "\n" +
                "Published edges: " + index.PublishedEdgeCount + "\n" +
                "Resolved unique-ID edges: " + index.ValidEdgeCount + "\n" +
                "Unresolved / ambiguous: " + index.IssueCount + "\n" +
                "Selected node: " + (selected?.Id ?? "none") + "\n" +
                "Visual subset: " + (slice?.Nodes.Count ?? 0) + " nodes, " +
                (slice?.Edges.Count ?? 0) + " edges; layout is NOT physical placement.\n" +
                "Widths are reported only when published for nodes. Edge widths are unavailable in StudioGraphEdge.";
            try
            {
                DataPackage data = new();
                data.SetText(summary);
                Clipboard.SetContent(data);
                setNotice("Structural summary copied explicitly (UI projection; not evidence).");
            }
            catch (Exception ex)
            {
                setNotice("Structural copy failed: " + ex.GetType().Name +
                    "; no published artifacts modified.");
            }
        }

        async Task CopyCanvasPngAsync()
        {
            // Explicit user gesture only. A native render of the already-bounded
            // UI canvas is captured into clipboard; no file or artifact writes.
            Canvas? native = captureCanvas.Current;
            if (native is null || mode != 0)
            {
                setNotice("Canvas is not mounted; select Graph before copying its PNG.");
                return;
            }
            try
            {
                RenderTargetBitmap bitmap = new();
                await bitmap.RenderAsync(native);
                IBuffer pixels = await bitmap.GetPixelsAsync();
                if (bitmap.PixelWidth <= 0 || bitmap.PixelHeight <= 0)
                    throw new InvalidOperationException("Rendered canvas is empty.");
                if (!ReferenceEquals(Props.Graph, graph) ||
                    !ReferenceEquals(captureCanvas.Current, native))
                {
                    setNotice("Snapshot or view changed during image capture; discarded stale image.");
                    return;
                }
                InMemoryRandomAccessStream stream = new();
                BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                    (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels.ToArray());
                await encoder.FlushAsync();
                stream.Seek(0);
                DataPackage payload = new();
                payload.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
                payload.SetText("HWIR structural UI projection · not physical placement · not verified. Snapshot: " + graph.SnapshotId);
                Clipboard.SetContent(payload);
                setNotice("UI-rendered PNG copied to clipboard by request; not a published engineering artifact.");
            }
            catch (Exception ex)
            {
                setNotice("Canvas image capture unavailable: " + ex.GetType().Name +
                    ". Original artifacts unchanged; use structural summary.");
            }
        }

        Element RenderCanvas(HwirGraphProjection.Slice view)
        {
            SolidColorBrush normal = new(Microsoft.UI.Colors.Gray);
            SolidColorBrush incoming = new(Microsoft.UI.Colors.DarkOrange);
            SolidColorBrush outgoing = new(Microsoft.UI.Colors.DodgerBlue);
            List<Element> elements = new();
            foreach (HwirGraphProjection.PlacedEdge edge in view.Edges)
            {
                bool isIn = selected is not null && edge.Edge.ToId == selected.Id;
                bool isOut = selected is not null && edge.Edge.FromId == selected.Id;
                double x1 = (edge.From.X + 92) * zoom + panX;
                double y1 = (edge.From.Y + 22) * zoom + panY;
                double x2 = (edge.To.X + 92) * zoom + panX;
                double y2 = (edge.To.Y + 22) * zoom + panY;
                // Only endpoints resolved to *unique* published identities.
                // A self-loop is an actual published edge. Render its own three
                // segments rather than silently omit the connection.
                // These three segments all reference the SAME published edge ID.
                SolidColorBrush stroke = isIn ? incoming : isOut ? outgoing : normal;
                double thickness = isIn || isOut ? 2.8 : 1.2;
                if (edge.From.Node.Id == edge.To.Node.Id)
                {
                    double bx = x1 + 58 * zoom;
                    double top = y1 - 32 * zoom;
                    elements.Add(Line(x1, y1, bx, top).Stroke(stroke)
                        .StrokeThickness(thickness).WithKey("self-loop:a:" + edge.Edge.Id));
                    elements.Add(Line(bx, top, bx + 32 * zoom, top).Stroke(stroke)
                        .StrokeThickness(thickness).WithKey("self-loop:b:" + edge.Edge.Id));
                    elements.Add(Line(bx + 32 * zoom, top, x1, y1).Stroke(stroke)
                        .StrokeThickness(thickness).WithKey("self-loop:c:" + edge.Edge.Id));
                }
                else
                {
                    elements.Add(Line(x1, y1, x2, y2).Stroke(stroke)
                        .StrokeThickness(thickness).WithKey("edge:" + edge.Edge.Id));
                }
            }
            foreach (HwirGraphProjection.PlacedNode node in view.Nodes)
            {
                string kind = node.Node.Kind.ToString();
                string width = string.IsNullOrWhiteSpace(node.Node.Width) ? "" : " · " + node.Node.Width;
                string prefix = node.Node.Kind == StudioGraphNodeKind.Unknown ? "[Unknown] " : "[" + kind + "] ";
                string name = WorkbenchPreview.Text(node.Node.DisplayName, 32).Replace('\n', ' ');
                elements.Add(Button((selected?.Id == node.Node.Id ? "● " : "") +
                    prefix + name + width, () =>
                    {
                        Select(node.Node.Id);
                        Center(node);
                    })
                    .Width(184 * zoom).Height(49 * zoom)
                    .Canvas(node.X * zoom + panX, node.Y * zoom + panY)
                    .AutomationName("HWIR node " + node.Node.Id + ", kind " + kind +
                        (selected?.Id == node.Node.Id ? ", selected" : ""))
                    .ToolTip("Published node " + node.Node.Id + " · " + node.Group +
                        " · StructuralOnly; not physical placement")
                    .WithKey("node:" + node.Node.Id));
            }
            elements.Add(TextBlock("STRUCTURAL HWIR UI PROJECTION · NOT PHYSICAL · NOT VERIFIED")
                .FontSize(12).Canvas(12, CanvasHeight - 24).WithKey("projection-watermark"));
            return VStack(6,
                TextBlock($"Canvas subset: {view.Nodes.Count} nodes · {view.Edges.Count} resolved edges in subset" +
                    (view.Truncated ? " · TRUNCATED (bounded UI)" : "") +
                    (view.FocusTruncated ? " · neighbourhood capped" : "")).Bold(),
                TextBlock("Structural HWIR UI layout, not schematic netlist, placement, or proof. " +
                    "Blue = outgoing; orange = incoming; grey = other real edges; " +
                    "triangular loops denote published self-loop edges. " +
                    "Crossings are not electrical junctions.").TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                ScrollView(
                    Canvas(elements.ToArray()).Width(CanvasWidth).Height(CanvasHeight)
                        .Background(Theme.LayerFill)
                        .Ref(captureCanvas)
                        // Reactor's pointer-wheel modifier is a routed WinUI event.
                        // The zoom change is bounded and UI-only; no graph reload.
                        .OnPointerWheelChanged((_, e) =>
                        {
                            if (captureCanvas.Current is not { } surface) return;
                            int wheel = e.GetCurrentPoint(surface).Properties.MouseWheelDelta;
                            if (wheel == 0) return;
                            setZoom(Math.Clamp(zoom + (wheel > 0 ? 0.15 : -0.15), 0.35, 2.0));
                            e.Handled = true;
                        })
                        .OnPan(
                            onChanged: g =>
                            {
                                if (captureCanvas.Current is { } element)
                                    element.Translation = new Vector3(
                                        (float)Math.Clamp(g.Translation.X, -1800, 1800),
                                        (float)Math.Clamp(g.Translation.Y, -1300, 1300), 0);
                            },
                            onEnded: g =>
                            {
                                setPanX(Math.Clamp(panX + g.Translation.X, -1800, 1800));
                                setPanY(Math.Clamp(panY + g.Translation.Y, -1300, 1300));
                                if (captureCanvas.Current is { } element)
                                    element.Translation = Vector3.Zero;
                            },
                            minimumDistance: 8.0,
                            withInertia: false))
                    .Height(CanvasHeight + 15),
                RenderMinimap(view));
        }

        Element RenderMinimap(HwirGraphProjection.Slice view)
        {
            List<Element> dots = new();
            foreach (HwirGraphProjection.PlacedNode node in view.Nodes)
            {
                dots.Add(TextBlock(selected?.Id == node.Node.Id ? "◆" : "·")
                    .Canvas(Math.Min(212, node.X / 4.1), Math.Min(111, node.Y / 11))
                    .WithKey("minimap:" + node.Node.Id));
            }
            return HStack(10,
                VStack(4, TextBlock("Minimap · visible subset only").Bold(),
                    Canvas(dots.ToArray()).Width(225).Height(124)),
                VStack(4,
                    TextBlock("Local viewport, not a physical floorplan."),
                    TextBlock($"Zoom {zoom:0.00}× · pan {panX:0}, {panY:0}")));
        }

        Element RenderOutline()
        {
            return VStack(8,
                TextBlock(large
                    ? "Large graph · bounded module/kind outline first. Pick a group to inspect its real nodes."
                    : "Groups from published node attributes. Select a group for its bounded graph."),
                TextBlock("Instance grouping cannot infer an absent parent InstanceId."),
                HStack(8,
                    Button("← Groups", () => setOutlinePage(currentOutlinePage - 1))
                        .IsEnabled(currentOutlinePage > 0).AutomationName("Previous HWIR groups"),
                    TextBlock($"Groups: {outlineTotal} · page {currentOutlinePage + 1}/{outlineLastPage + 1}"),
                    Button("Groups →", () => setOutlinePage(currentOutlinePage + 1))
                        .IsEnabled(currentOutlinePage < outlineLastPage).AutomationName("Next HWIR groups")),
                ForEach(outline, entry =>
                    HStack(8,
                        Button((collapsed.Contains(entry.Group) ? "▸ " : "▾ ") +
                            WorkbenchPreview.Text(entry.Group, 80) + " · " + entry.Count,
                            () =>
                            {
                                if (collapsed.Contains(entry.Group)) ToggleGroup(entry.Group);
                                setGroupFilter(entry.Group);
                                setMode(0);
                            })
                            .AutomationName("Open HWIR group " + entry.Group).WithKey("outline:" + entry.Group),
                        Button(collapsed.Contains(entry.Group) ? "Expand" : "Collapse",
                            () => ToggleGroup(entry.Group))
                            .AutomationName("Toggle HWIR group " + entry.Group)
                    ).WithKey("group:" + entry.Group)),
                outlineTotal == 0 ? TextBlock("No published groups.") : Empty());
        }

        Element RenderTable(HwirGraphProjection.Slice? view)
        {
            if (view is null) return RenderOutline();
            int pages = Math.Max(0, (view.Nodes.Count - 1) / 16);
            int current = Math.Clamp(tablePage, 0, pages);
            return VStack(8,
                TextBlock("Bounded structural table · published identities and optional node widths").Bold(),
                HStack(8,
                    Button("Previous", () => setTablePage(current - 1)).IsEnabled(current > 0),
                    TextBlock($"Page {current + 1}/{pages + 1}"),
                    Button("Next", () => setTablePage(current + 1)).IsEnabled(current < pages)),
                ForEach(view.Nodes.Skip(current * 16).Take(16), row =>
                    HStack(8,
                        Button(WorkbenchPreview.Text(row.Node.DisplayName, 62), () => Select(row.Node.Id))
                            .AutomationName("Select HWIR table node " + row.Node.Id),
                        TextBlock(row.Node.Kind.ToString()),
                        TextBlock("width " + (string.IsNullOrWhiteSpace(row.Node.Width) ? "Unknown" : row.Node.Width)),
                        TextBlock(WorkbenchPreview.Text(row.Group, 48)))
                        .WithKey("table:" + row.Node.Id)),
                view.Truncated ? TextBlock("Further rows not materialized; narrow the group/query/focus.") : Empty());
        }

        Element RenderHierarchy(HwirGraphProjection.Slice? view)
        {
            return VStack(8,
                RenderOutline(),
                view is null ? Empty() : VStack(6,
                    TextBlock("Visible members of selected scope; no inferred parent instances").Bold(),
                    ForEach(view.Nodes.Take(24), node =>
                        Button(WorkbenchPreview.Text(node.Group, 36) + " / " +
                            WorkbenchPreview.Text(node.Node.DisplayName, 52), () => Select(node.Node.Id))
                            .AutomationName("HWIR hierarchy node " + node.Node.Id)
                            .WithKey("hierarchy:" + node.Node.Id)),
                    view.Truncated ? TextBlock("Hierarchy members capped; select a narrower scope.") : Empty()));
        }

        (int incomingCount, int outgoingCount) = index.Fan(selected?.Id);
        IReadOnlyList<StudioGraphEdge> localEdges = index.SelectedEdges(selected?.Id);
        int issueLast = Math.Max(0, (index.Issues.Count - 1) / 10);
        int currentIssuePage = Math.Clamp(issuePage, 0, issueLast);

        return VStack(12,
            TextBlock("HWIR structural graph · UI projection only · " + graph.Trust +
                " · canvas asserts no independent verification").Bold()
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            TextBlock("Snapshot " + WorkbenchPreview.Text(graph.SnapshotId, 130) +
                " · Nodes " + index.PublishedNodeCount + " (unique IDs " + index.UniqueNodeCount +
                ") · Edges " + index.PublishedEdgeCount + " (resolved " + index.ValidEdgeCount +
                ", missing/ambiguous " + index.IssueCount + ")")
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            HStack(8,
                ComboBox(["Graph", "Hierarchy / Outline", "Table", "Legacy lists"], mode, setMode)
                    .Header("Representation").AutomationName("HWIR representation"),
                ComboBox(["Module", "Kind", "Instance (published only)"], grouping, i =>
                    { setGrouping(i); setGroupFilter(null); setOutlinePage(0); })
                    .Header("Group by").AutomationName("HWIR group by")),
            HStack(8,
                TextBox(search, setSearch, placeholderText: "Exact ID or local search")
                    .Width(340).AutomationName("Search HWIR nodes"),
                Button("Find & select", SearchNode).AutomationName("Select published search result"),
                Button("Clear search", () => setSearch("")),
                Button("All groups", () => setGroupFilter(null))),
            HStack(8,
                Button(focus ? "Neighbourhood ON" : "Neighbourhood OFF", () => setFocus(!focus))
                    .AutomationName("Toggle bounded fan neighbourhood"),
                ComboBox(["Depth 0", "Depth 1", "Depth 2", "Depth 3"], depth, setDepth)
                    .Header("Local depth"),
                ComboBox(["Both directions", "Incoming only", "Outgoing only"],
                    focusDirection, setFocusDirection)
                    .Header("Neighbourhood direction").AutomationName("HWIR fan direction"),
                Button(selectedEdgesOnly ? "Selected edges ONLY" : "All scoped edges",
                    () => setSelectedEdgesOnly(!selectedEdgesOnly)),
                Button("Fit graph", FitAll).AutomationName("Fit visible HWIR graph"),
                Button("Fit selected", FitSelected).AutomationName("Center selected HWIR node")),
            HStack(8,
                Button("Zoom −", () => setZoom(Math.Clamp(zoom - 0.15, 0.35, 2.0)))
                    .AutomationName("Zoom out HWIR canvas"),
                Button("Zoom +", () => setZoom(Math.Clamp(zoom + 0.15, 0.35, 2.0)))
                    .AutomationName("Zoom in HWIR canvas"),
                Button("←", () => setPanX(Math.Clamp(panX + 70, -1800, 1800)))
                    .AutomationName("Pan HWIR left"),
                Button("→", () => setPanX(Math.Clamp(panX - 70, -1800, 1800)))
                    .AutomationName("Pan HWIR right"),
                Button("↑", () => setPanY(Math.Clamp(panY + 60, -1300, 1300)))
                    .AutomationName("Pan HWIR up"),
                Button("↓", () => setPanY(Math.Clamp(panY - 60, -1300, 1300)))
                    .AutomationName("Pan HWIR down"),
                Button("Reset", () => { setZoom(0.85); setPanX(0); setPanY(0); })),
            !string.IsNullOrWhiteSpace(notice) ? TextBlock(notice).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
            mode == 3 ? Component<HwirGraphPanel, HwirGraphPanelProps>(Props) :
                mode == 1 ? RenderHierarchy(slice) :
                mode == 2 ? RenderTable(slice) :
                needsOutline ? RenderOutline() :
                slice is null || slice.Nodes.Count == 0
                    ? TextBlock("No published nodes in this scope. Change filters; no synthetic nodes are created.")
                    : RenderCanvas(slice),
            Card(VStack(8,
                TextBlock("Selection inspector · published structural facts").Bold(),
                selected is null ? TextBlock("No unique-ID selected node; inspector has no inferred selection.") :
                    VStack(5,
                        TextBlock(selected.DisplayName + " · " + selected.Kind).Bold(),
                        TextBlock("Node ID: " + selected.Id).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock("ModuleId: " + (selected.ModuleId ?? "Unknown")),
                        TextBlock("Published width: " + (string.IsNullOrWhiteSpace(selected.Width) ? "Unknown" : selected.Width)),
                        TextBlock($"Incoming: {incomingCount} · outgoing: {outgoingCount} (structural, not proof)"),
                        TextBlock("HWIR artifact digest: " +
                            (graph.Provenance?.HwirDigest ?? "Unknown")).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        ForEach(localEdges, edge =>
                            TextBlock(edge.Kind + " · " + edge.FromId + " → " + edge.ToId +
                                " · " + (edge.Label ?? "no published label") +
                                " · edge width Unknown (not in contract)")
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).WithKey("selected-edge:" + edge.Id)),
                        index.IncidentEdgeCount(selected.Id) > localEdges.Count
                            ? TextBlock("Incident edge preview capped at 16.") : Empty()),
                TextBlock("Source/RTL/waveform/physical cross-probe: unavailable unless a separately admitted exact relation is published.").Opacity(0.8)
            )),
            Card(VStack(8,
                TextBlock("Unresolved / ambiguous connections · NOT WIRED").Bold(),
                TextBlock($"Total: {index.IssueCount}. Preview retains at most {HwirGraphProjection.MaxIssuePreview} issues, sorted by edge ID."),
                HStack(8,
                    Button("Previous issues", () => setIssuePage(currentIssuePage - 1)).IsEnabled(currentIssuePage > 0),
                    TextBlock($"Page {currentIssuePage + 1}/{issueLast + 1}"),
                    Button("Next issues", () => setIssuePage(currentIssuePage + 1)).IsEnabled(currentIssuePage < issueLast)),
                ForEach(index.Issues.Skip(currentIssuePage * 10).Take(10), issue =>
                    TextBlock(issue.Reason + " · " + issue.EdgeId + ": " +
                        issue.FromId + " → " + issue.ToId)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                        .WithKey("issue:" + issue.Ordinal))
            )),
            HStack(8,
                Button("Copy structural summary", CopyStructuralReport)
                    .AutomationName("Copy read-only HWIR structural summary"),
                Button("Copy rendered canvas PNG", () => _ = CopyCanvasPngAsync())
                    .IsEnabled(mode == 0 && slice is not null && slice.Nodes.Count > 0)
                    .AutomationName("Copy current structural canvas as PNG image")),
            TextBlock("PNG export is an explicit rendered-image clipboard copy, not a write to a published artifact. " +
                "Structural summary is copied separately; image capture success requires native Windows testing.")
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
        );
    }
}
