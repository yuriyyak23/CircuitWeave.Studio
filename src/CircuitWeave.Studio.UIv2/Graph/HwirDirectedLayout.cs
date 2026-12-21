using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Graph;

namespace CircuitWeave.Studio.UIv2.Graph;

/// <summary>
/// Bounded *presentation* layout of an already validated HwirGraphProjection.Slice.
/// Does not parse, resolve, add nodes/edges, infer pins, or qualify hardware.
/// The shared legacy Index remains the only identity/connectivity index.
/// </summary>
internal static class HwirDirectedLayout
{
    public const double NodeWidth = 184;
    public const double NodeHeight = 48;
    private const double ColumnPitch = 254;
    private const double RowPitch = 92;
    private const int MaxColumn = 7;
    private const double MinimumManualZoom = 0.02;

    internal readonly record struct Point(double X, double Y);
    internal readonly record struct Viewport(double Zoom, double PanX, double PanY);

    internal static HwirGraphProjection.Slice Arrange(
        HwirGraphProjection.Slice slice, CancellationToken token = default) =>
        Arrange(slice, out _, token);

    internal static HwirGraphProjection.Slice Arrange(
        HwirGraphProjection.Slice slice, out bool compactOverview, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(slice);
        token.ThrowIfCancellationRequested();
        compactOverview = false;
        if (slice.Nodes.Count == 0) return slice;
        // Only the already bounded slice participates. Stable IDs, not display names.
        HwirGraphProjection.PlacedNode[] structural = slice.Nodes.Where(n => n.Node.Kind is
            StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance)
            .OrderBy(n => n.Node.Id, StringComparer.Ordinal).ToArray();
        HwirGraphProjection.PlacedNode[] signal = slice.Nodes.Where(n => n.Node.Kind is not
            (StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance))
            .OrderBy(n => n.Node.Id, StringComparer.Ordinal).ToArray();
        // Rank only explicit data/drive edges. An already typed Register is a
        // sequential boundary: incoming values do not rank its current output.
        // Clock/reset/protocol/unknown edges remain visible but never rank nodes.
        HwirGraphProjection.PlacedEdge[] flow = slice.Edges.Where(e =>
                (e.Edge.Kind is StudioGraphEdgeKind.Data or StudioGraphEdgeKind.Drives) &&
                e.To.Node.Kind != StudioGraphNodeKind.Register)
            .OrderBy(e => e.Edge.Id, StringComparer.Ordinal).ToArray();
        Dictionary<string, int> columns = RankComponents(signal, flow, token,
            out Dictionary<string, int> components);

        IGrouping<int, HwirGraphProjection.PlacedNode>[] buckets = signal.GroupBy(n => columns[n.Node.Id]).OrderBy(g => g.Key).ToArray();
        int largest = buckets.Select(g => g.Count()).DefaultIfEmpty(1).Max();
        // Wide fan-out and ownership-heavy windows can put most cards in one rank.
        // Wrap the ranks in reading order so Fit has a useful overview in that case.
        compactOverview = largest > 12;
        double signalTop = structural.Length == 0 ? 36 :
            36 + Math.Ceiling(structural.Length / 8.0) * RowPitch + 35;
        Dictionary<string, HwirGraphProjection.PlacedNode> byId =
            new(StringComparer.Ordinal);

        if (compactOverview)
        {
            int perRow = (int)Math.Ceiling(Math.Sqrt(slice.Nodes.Count * 0.85));
            int slot = 0;
            foreach (HwirGraphProjection.PlacedNode? node in structural.Concat(buckets.SelectMany(layer => layer)))
            {
                token.ThrowIfCancellationRequested();
                byId.Add(node.Node.Id, node with
                {
                    X = 36 + slot % perRow * (NodeWidth + 25),
                    Y = 36 + slot / perRow * (NodeHeight + 19)
                });
                slot++;
            }
        }
        else
        {
            for (int i = 0; i < structural.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                HwirGraphProjection.PlacedNode original = structural[i];
                byId.Add(original.Node.Id, original with
                {
                    X = 36 + (i % 8) * ColumnPitch,
                    Y = 36 + (i / 8) * RowPitch
                });
            }

            foreach (IGrouping<int, HwirGraphProjection.PlacedNode>? layer in buckets)
            {
                token.ThrowIfCancellationRequested();
                // Place siblings near their already placed actual drivers. There are
                // no hypothetical edges and every tie is resolved by exact node ID.
                HwirGraphProjection.PlacedNode[] ordered = layer.OrderBy(n =>
                {
                    double[] drivers = flow.Where(e => e.Edge.ToId == n.Node.Id &&
                        byId.ContainsKey(e.Edge.FromId))
                        .Select(e => byId[e.Edge.FromId].Y).ToArray();
                    return drivers.Length == 0 ? double.MaxValue : drivers.Average();
                }).ThenBy(n => n.Node.Id, StringComparer.Ordinal).ToArray();
                double padding = (largest - ordered.Length) * RowPitch / 2;
                for (int row = 0; row < ordered.Length; row++)
                {
                    HwirGraphProjection.PlacedNode original = ordered[row];
                    byId.Add(original.Node.Id, original with
                    {
                        X = 36 + layer.Key * ColumnPitch,
                        Y = signalTop + padding + row * RowPitch
                    });
                }
            }
        }
        // Preserve original published identities, directions, kind, truncation
        // flags and ordering. Coordinates and local presentation roles are the
        // only changes; recompute roles even when re-arranging a filtered slice.
        HwirGraphProjection.PlacedNode[] placed = slice.Nodes.Select(n => byId[n.Node.Id]).ToArray();
        HwirGraphProjection.PlacedEdge[] edges = slice.Edges.Select(e =>
        {
            token.ThrowIfCancellationRequested();
            return e with
            {
                From = byId[e.Edge.FromId],
                To = byId[e.Edge.ToId],
                Role = ClassifyRole(e, components)
            };
        }).ToArray();
        return new(placed, edges, slice.MatchedNodes, slice.MatchedEdges,
            slice.Truncated, slice.FocusTruncated) { WindowStart = slice.WindowStart };
    }

    // Condense strongly connected components of the *visible* rank graph.
    // These are layout groups, not a legality diagnostic: a truncated or
    // filtered slice cannot establish absence of a full-design cycle.
    // Both DFS passes have depth <= MaxVisibleNodes, and the DAG is traversed
    // once. Parallel published edges contribute one component dependency.
    private static Dictionary<string, int> RankComponents(
        HwirGraphProjection.PlacedNode[] signal, HwirGraphProjection.PlacedEdge[] flow,
        CancellationToken token, out Dictionary<string, int> components)
    {
        if (signal.Length > HwirGraphProjection.MaxVisibleNodes ||
            flow.Length > HwirGraphProjection.MaxVisibleEdges)
            throw new ArgumentException("HWIR layout requires a bounded graph window.");

        Dictionary<string, int> ids = signal.Select((n, i) => (Id: n.Node.Id, Index: i))
            .ToDictionary(n => n.Id, n => n.Index, StringComparer.Ordinal);
        int count = signal.Length;
        List<int>[] outgoing = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        List<int>[] incoming = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        foreach (HwirGraphProjection.PlacedEdge edge in flow)
        {
            token.ThrowIfCancellationRequested();
            if (!ids.TryGetValue(edge.Edge.FromId, out int from) ||
                !ids.TryGetValue(edge.Edge.ToId, out int to) ||
                signal[to].Node.Kind == StudioGraphNodeKind.InputPort)
                continue;
            outgoing[from].Add(to);
            incoming[to].Add(from);
        }

        // Kosaraju: deterministic DFS finishing order, followed by reverse DFS.
        bool[] visited = new bool[count];
        List<int> finish = new List<int>(count);
        void Visit(int node)
        {
            token.ThrowIfCancellationRequested();
            if (visited[node]) return;
            visited[node] = true;
            foreach (int next in outgoing[node]) Visit(next);
            finish.Add(node);
        }
        for (int i = 0; i < count; i++) Visit(i);

        int[] component = Enumerable.Repeat(-1, count).ToArray();
        int componentCount = 0;
        void Assign(int node, int group)
        {
            token.ThrowIfCancellationRequested();
            if (component[node] >= 0) return;
            component[node] = group;
            foreach (int previous in incoming[node]) Assign(previous, group);
        }
        for (int i = finish.Count - 1; i >= 0; i--)
            if (component[finish[i]] < 0)
                Assign(finish[i], componentCount++);

        HashSet<int>[] successors = Enumerable.Range(0, componentCount).Select(_ => new HashSet<int>()).ToArray();
        int[] indegree = new int[componentCount];
        int[] rank = new int[componentCount];
        bool[] outputOnly = Enumerable.Repeat(true, componentCount).ToArray();
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            int group = component[i];
            if (signal[i].Node.Kind != StudioGraphNodeKind.InputPort) rank[group] = 1;
            if (signal[i].Node.Kind != StudioGraphNodeKind.OutputPort) outputOnly[group] = false;
            foreach (int next in outgoing[i])
            {
                int target = component[next];
                if (group != target && successors[group].Add(target)) indegree[target]++;
            }
        }

        Queue<int> ready = new Queue<int>();
        for (int i = 0; i < componentCount; i++)
            if (indegree[i] == 0) ready.Enqueue(i);
        while (ready.TryDequeue(out int group))
        {
            token.ThrowIfCancellationRequested();
            foreach (int target in successors[group])
            {
                rank[target] = Math.Max(rank[target], Math.Min(MaxColumn, rank[group] + 1));
                if (--indegree[target] == 0) ready.Enqueue(target);
            }
        }
        int nonOutputMax = 0;
        for (int i = 0; i < componentCount; i++)
            if (!outputOnly[i]) nonOutputMax = Math.Max(nonOutputMax, rank[i]);
        // Keep legacy output alignment for sinks, without splitting an SCC
        // that also contains non-output nodes or moving a source of another rank.
        for (int i = 0; i < componentCount; i++)
            if (outputOnly[i] && successors[i].Count == 0)
                rank[i] = Math.Max(rank[i], Math.Min(MaxColumn, nonOutputMax + 1));

        token.ThrowIfCancellationRequested();
        components = signal.Select((n, i) => (Id: n.Node.Id, Group: component[i]))
            .ToDictionary(n => n.Id, n => n.Group, StringComparer.Ordinal);
        return signal.Select((n, i) => (Id: n.Node.Id, Column: rank[component[i]]))
            .ToDictionary(n => n.Id, n => n.Column, StringComparer.Ordinal);
    }

    // Use the same SCC result as layout, never coordinate direction, labels,
    // component names or a second graph traversal. Register input describes
    // an existing typed endpoint, not a proven feedback path or enable/reset pin.
    private static HwirGraphProjection.LayoutEdgeRole ClassifyRole(
        HwirGraphProjection.PlacedEdge edge, IReadOnlyDictionary<string, int> components)
    {
        return edge.Edge.Kind switch
        {
            StudioGraphEdgeKind.Instantiates => HwirGraphProjection.LayoutEdgeRole.Structural,
            StudioGraphEdgeKind.Clock => HwirGraphProjection.LayoutEdgeRole.Clock,
            StudioGraphEdgeKind.Reset => HwirGraphProjection.LayoutEdgeRole.Reset,
            StudioGraphEdgeKind.Protocol => HwirGraphProjection.LayoutEdgeRole.Protocol,
            StudioGraphEdgeKind.Data or StudioGraphEdgeKind.Drives => RankRole(),
            _ => HwirGraphProjection.LayoutEdgeRole.Unknown
        };

        HwirGraphProjection.LayoutEdgeRole RankRole()
        {
            if (!components.TryGetValue(edge.Edge.FromId, out int from) ||
                !components.TryGetValue(edge.Edge.ToId, out int to) ||
                edge.To.Node.Kind == StudioGraphNodeKind.InputPort)
                return HwirGraphProjection.LayoutEdgeRole.OutsideRankGraph;
            if (edge.To.Node.Kind == StudioGraphNodeKind.Register)
                return HwirGraphProjection.LayoutEdgeRole.RegisterInput;
            return from == to ? HwirGraphProjection.LayoutEdgeRole.VisibleCycle :
                HwirGraphProjection.LayoutEdgeRole.SignalDependency;
        }
    }

    /// <summary>
    /// Routed polyline for one actual directed edge. Crossing segments are
    /// visual crossings only, never electrical junctions or extra graph edges.
    /// </summary>
    internal static IReadOnlyList<Point> Route(HwirGraphProjection.PlacedEdge edge, bool compactOverview = false)
    {
        HwirGraphProjection.PlacedNode a = edge.From;
        HwirGraphProjection.PlacedNode b = edge.To;
        if (a.Node.Id == b.Node.Id)
        {
            double right = a.X + NodeWidth;
            if (compactOverview)
                return [new(right - 24, a.Y), new(right - 24, a.Y - 8),
                    new(right + 8, a.Y - 8), new(right + 8, a.Y + NodeHeight / 2),
                    new(right, a.Y + NodeHeight / 2)];
            return [new(right - 24, a.Y), new(right - 24, a.Y - 30),
                new(right + 34, a.Y - 30), new(right + 34, a.Y + NodeHeight / 2),
                new(right, a.Y + NodeHeight / 2)];
        }
        if (compactOverview)
        {
            double exit = a.X + NodeWidth, sourceY = a.Y + NodeHeight / 2;
            double targetX = b.X + NodeWidth / 2, gutterY = b.Y - 8;
            return [new(exit, sourceY), new(exit + 8, sourceY),
                new(exit + 8, gutterY), new(targetX, gutterY), new(targetX, b.Y)];
        }
        if (edge.Edge.Kind == StudioGraphEdgeKind.Instantiates &&
            a.Node.Kind == StudioGraphNodeKind.Module &&
            b.Node.Kind == StudioGraphNodeKind.Instance && b.Y > a.Y + NodeHeight)
        {
            double x1 = a.X + NodeWidth / 2, x2 = b.X + NodeWidth / 2;
            double mid = (a.Y + NodeHeight + b.Y) / 2;
            return [new(x1, a.Y + NodeHeight), new(x1, mid),
                new(x2, mid), new(x2, b.Y)];
        }
        double startX = a.X + NodeWidth, startY = a.Y + NodeHeight / 2;
        double endX = b.X, endY = b.Y + NodeHeight / 2;
        if (endX > startX + 24)
        {
            double bend = (startX + endX) / 2;
            return [new(startX, startY), new(bend, startY),
                new(bend, endY), new(endX, endY)];
        }
        // A back edge exits to the right and returns from the left; never
        // draws a diagonal through the source or destination card.
        double outerRight = Math.Max(startX, b.X + NodeWidth) + 36;
        double outerBottom = Math.Max(a.Y, b.Y) + NodeHeight + 38;
        double outerLeft = b.X - 36;
        return [new(startX, startY), new(outerRight, startY),
            new(outerRight, outerBottom), new(outerLeft, outerBottom),
            new(outerLeft, endY), new(endX, endY)];
    }

    internal static Viewport Fit(HwirGraphProjection.Slice slice,
        double availableWidth, double availableHeight, bool compactOverview = false)
    {
        if (slice.Nodes.Count == 0) return new(1, 0, 0);
        availableWidth = double.IsFinite(availableWidth) && availableWidth > 0 ? availableWidth : 980;
        availableHeight = double.IsFinite(availableHeight) && availableHeight > 0 ? availableHeight : 520;
        double minX = slice.Nodes.Min(n => n.X), minY = slice.Nodes.Min(n => n.Y);
        double maxX = slice.Nodes.Max(n => n.X + NodeWidth);
        double maxY = slice.Nodes.Max(n => n.Y + NodeHeight);
        // Fit the same bounded routed polylines as Draw, not only node cards.
        // Include hidden overview edges conservatively so revealing them does not clip.
        foreach (HwirGraphProjection.PlacedEdge edge in slice.Edges)
            foreach (Point point in Route(edge, compactOverview))
            {
                minX = Math.Min(minX, point.X);
                minY = Math.Min(minY, point.Y);
                maxX = Math.Max(maxX, point.X);
                maxY = Math.Max(maxY, point.Y);
            }
        double width = maxX - minX, height = maxY - minY;
        double horizontalMargin = Math.Min(38, availableWidth * 0.15);
        double verticalMargin = Math.Min(38, availableHeight * 0.15);
        double scale = Math.Min(1.25, Math.Min(
            (availableWidth - 2 * horizontalMargin) / Math.Max(1, width),
            (availableHeight - 2 * verticalMargin) / Math.Max(1, height)));
        return new(scale, (availableWidth - width * scale) / 2 - minX * scale,
            (availableHeight - height * scale) / 2 - minY * scale);
    }

    internal static Viewport ZoomAt(Viewport current, double x, double y, double factor)
    {
        double next = Math.Clamp(current.Zoom * factor, Math.Min(MinimumManualZoom, current.Zoom), 2.25);
        double ratio = next / current.Zoom;
        return new(next, x + (current.PanX - x) * ratio,
            y + (current.PanY - y) * ratio);
    }
}
