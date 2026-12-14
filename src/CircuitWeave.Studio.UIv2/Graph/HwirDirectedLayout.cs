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
        Dictionary<string, int> columns = signal.ToDictionary(
            n => n.Node.Id,
            n => n.Node.Kind == StudioGraphNodeKind.InputPort ? 0 : 1,
            StringComparer.Ordinal);
        // Rank only explicit data/drive edges. An already typed Register is a
        // sequential boundary: its incoming values belong to the next state,
        // not to the combinational dependency rank of its current output.
        // Clock/reset/protocol/unknown edges remain visible but never rank nodes.
        // This is a bounded presentation heuristic, not cycle detection or HWIR
        // validation; it does not recognize registers from names or edge labels.
        HwirGraphProjection.PlacedEdge[] flow = slice.Edges.Where(e =>
                (e.Edge.Kind is StudioGraphEdgeKind.Data or StudioGraphEdgeKind.Drives) &&
                e.To.Node.Kind != StudioGraphNodeKind.Register)
            .OrderBy(e => e.Edge.Id, StringComparer.Ordinal).ToArray();
        for (int pass = 0; pass < MaxColumn; pass++)
        {
            token.ThrowIfCancellationRequested();
            bool changed = false;
            foreach (HwirGraphProjection.PlacedEdge? edge in flow)
            {
                token.ThrowIfCancellationRequested();
                if (!columns.TryGetValue(edge.Edge.FromId, out int from) ||
                    !columns.TryGetValue(edge.Edge.ToId, out int to) ||
                    edge.Edge.FromId == edge.Edge.ToId ||
                    edge.To.Node.Kind == StudioGraphNodeKind.InputPort)
                    continue;
                int next = Math.Min(MaxColumn, from + 1);
                if (next > to) { columns[edge.Edge.ToId] = next; changed = true; }
            }
            if (!changed) break;
        }
        int nonOutputMax = signal.Where(n => n.Node.Kind != StudioGraphNodeKind.OutputPort)
            .Select(n => columns[n.Node.Id]).DefaultIfEmpty(0).Max();
        foreach (HwirGraphProjection.PlacedNode? output in signal.Where(n => n.Node.Kind == StudioGraphNodeKind.OutputPort))
            columns[output.Node.Id] = Math.Max(columns[output.Node.Id],
                Math.Min(MaxColumn, nonOutputMax + 1));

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
            foreach (var node in structural.Concat(buckets.SelectMany(layer => layer)))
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
        // flags and ordering. Only coordinates change.
        HwirGraphProjection.PlacedNode[] placed = slice.Nodes.Select(n => byId[n.Node.Id]).ToArray();
        HwirGraphProjection.PlacedEdge[] edges = slice.Edges.Select(e => new HwirGraphProjection.PlacedEdge(
            e.Edge, byId[e.Edge.FromId], byId[e.Edge.ToId])).ToArray();
        return new(placed, edges, slice.MatchedNodes, slice.MatchedEdges,
            slice.Truncated, slice.FocusTruncated) { WindowStart = slice.WindowStart };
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
