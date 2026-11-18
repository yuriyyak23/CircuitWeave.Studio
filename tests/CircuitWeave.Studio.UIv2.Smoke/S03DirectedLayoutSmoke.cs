using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.WinUI.Components;

// Synthetic UI-only fixtures. No compiled hardware, timing, or verification claims.
internal static class S03DirectedLayoutSmoke
{
    public static int Run()
    {
        int count = 0;
        void Check(bool condition, string label)
        {
            count++;
            if (!condition) throw new InvalidOperationException("S03 layout smoke: " + label);
        }

        StudioGraphNode[] nodes =
        [
            new("module:top", "Top", StudioGraphNodeKind.Module),
            new("a", "same display", StudioGraphNodeKind.InputPort, "top", "32"),
            new("b", "same display", StudioGraphNodeKind.InputPort, "top", "32"),
            new("add", "add", StudioGraphNodeKind.Operation, "top", "32"),
            new("sign", "sign extend", StudioGraphNodeKind.Operation, "top", "64"),
            new("result", "result", StudioGraphNodeKind.OutputPort, "top")
        ];
        StudioGraphEdge[] edges =
        [
            new("own", "module:top", "a", StudioGraphEdgeKind.Data, "published ownership"),
            new("arg:0", "a", "add", StudioGraphEdgeKind.Data),
            new("arg:1", "b", "add", StudioGraphEdgeKind.Data),
            new("sign:in", "add", "sign", StudioGraphEdgeKind.Data),
            new("drive", "sign", "result", StudioGraphEdgeKind.Drives)
        ];
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/flow", "module:top", "S03 synthetic flow", nodes, edges,
            Trust: StudioDocumentTrust.StructuralOnly);
        var index = HwirGraphProjection.Index.Create(graph);
        var sourceSlice = index.Project(null, null, HwirGraphProjection.GroupBy.Module,
            new HashSet<string>(StringComparer.Ordinal), 1, false, false);
        var arranged = HwirDirectedLayout.Arrange(sourceSlice);
        var again = HwirDirectedLayout.Arrange(sourceSlice);
        Check(arranged.Nodes.Count == 6 && arranged.Edges.Count == 5,
            "all published IDs retained, no phantom nodes or edges");
        Check(arranged.Nodes.Select(n => n.Node.Id).SequenceEqual(
            sourceSlice.Nodes.Select(n => n.Node.Id)) &&
            arranged.Edges.Select(e => e.Edge.Id).SequenceEqual(
                sourceSlice.Edges.Select(e => e.Edge.Id)),
            "original graph order and unique identities preserved");
        Check(arranged.Nodes.Zip(again.Nodes)
            .All(pair => pair.First.X == pair.Second.X &&
                pair.First.Y == pair.Second.Y), "deterministic coordinates");

        var byId = arranged.Nodes.ToDictionary(n => n.Node.Id, StringComparer.Ordinal);
        Check(byId["a"].X == byId["b"].X &&
            byId["a"].X < byId["add"].X &&
            byId["add"].X < byId["sign"].X &&
            byId["sign"].X < byId["result"].X,
            "inputs left, operations along flow, result right");
        Check(index.Find("a")?.Id == "a" && index.Find("b")?.Id == "b" &&
            byId["a"].Y != byId["b"].Y,
            "same display name does not merge identities");

        foreach (var edge in arranged.Edges)
        {
            var route = HwirDirectedLayout.Route(edge);
            Check(route.Count >= 4 && route.Zip(route.Skip(1)).All(pair =>
                Math.Abs(pair.First.X - pair.Second.X) < 0.001 ||
                Math.Abs(pair.First.Y - pair.Second.Y) < 0.001),
                "each published edge has only orthogonal visual segments");
            Check(edge.From.Node.Id == edges.Single(e => e.Id == edge.Edge.Id).FromId &&
                  edge.To.Node.Id == edges.Single(e => e.Id == edge.Edge.Id).ToId,
                "published edge endpoints unchanged");
        }
        var fit = HwirDirectedLayout.Fit(arranged, 860, 460);
        Check(fit.Zoom is >= 0.25 and <= 2.25 &&
            arranged.Nodes.Min(n => n.X * fit.Zoom + fit.PanX) >= -0.001 &&
            arranged.Nodes.Max(n => (n.X + HwirDirectedLayout.NodeWidth) * fit.Zoom + fit.PanX)
                <= 860.001,
            "viewport-first centered fit keeps six nodes in width");
        var pointer = HwirDirectedLayout.ZoomAt(fit, 205, 144, 1.12);
        Check(Math.Abs((205 - fit.PanX) / fit.Zoom -
            (205 - pointer.PanX) / pointer.Zoom) < 0.001 &&
            Math.Abs((144 - fit.PanY) / fit.Zoom -
            (144 - pointer.PanY) / pointer.Zoom) < 0.001,
            "wheel zoom preserves anchor");
        var otherFit = HwirDirectedLayout.Fit(arranged, 630, 370);
        Check(otherFit.Zoom <= fit.Zoom,
            "smaller viewport re-fits without fixed 930 by 510 assumptions");

        // The bounded fan-out in the small native pane matches the reported overflow shape.
        var fanOut = arranged with
        {
            Nodes = Enumerable.Range(0, 56).Select(i => arranged.Nodes[0] with { Y = 92 * i }).ToArray(),
            Edges = []
        };
        var compact = HwirDirectedLayout.Fit(fanOut, 240, 200);
        Check(compact.Zoom is > 0 and < 0.25 &&
            fanOut.Nodes.All(n =>
                n.X * compact.Zoom + compact.PanX >= 0 &&
                n.Y * compact.Zoom + compact.PanY >= 0 &&
                (n.X + HwirDirectedLayout.NodeWidth) * compact.Zoom + compact.PanX <= 240 &&
                (n.Y + HwirDirectedLayout.NodeHeight) * compact.Zoom + compact.PanY <= 200),
            "fit keeps a long graph window inside the actual compact viewport");
        Check(HwirDirectedLayout.ZoomAt(compact, 120, 100, 1.12).Zoom < 0.25,
            "wheel zoom remains continuous after fitting a tall graph");

        var ownershipGraph = graph with
        {
            Nodes = new[] { nodes[0] }.Concat(Enumerable.Range(0, 55).Select(i =>
                new StudioGraphNode($"op{i:D2}", $"Operation {i}", StudioGraphNodeKind.Operation, "top"))).ToArray(),
            Edges = Enumerable.Range(0, 55).Select(i =>
                new StudioGraphEdge($"owns:op{i:D2}", nodes[0].Id, $"op{i:D2}", StudioGraphEdgeKind.Data)).ToArray()
        };
        var ownershipSlice = HwirGraphProjection.Index.Create(ownershipGraph).Project(
            null, null, HwirGraphProjection.GroupBy.Module, new HashSet<string>(), 1, false, false);
        var overview = HwirDirectedLayout.Arrange(ownershipSlice, out bool compactOverview);
        Check(compactOverview && overview.Nodes.Select(n => n.X).Distinct().Count() == 7 &&
            overview.Nodes.Select(n => n.Y).Distinct().Count() == 8 &&
            HwirDirectedLayout.Fit(overview, 900, 450).Zoom >= 0.5,
            "56-node ownership fan-out wraps into a readable overview");
        Check(overview.Nodes.Select(n => n.Node.Id).SequenceEqual(ownershipSlice.Nodes.Select(n => n.Node.Id)) &&
            overview.Edges.Select(e => e.Edge).SequenceEqual(ownershipSlice.Edges.Select(e => e.Edge)) &&
            overview.Edges.All(e => HwirDirectedLayout.Route(e, true)[^1] ==
                new HwirDirectedLayout.Point(e.To.X + HwirDirectedLayout.NodeWidth / 2, e.To.Y)),
            "wrapping retains published identity and direction");

        // Self-loop is a routed single published edge, never duplicated.
        var loopGraph = graph with
        {
            Edges = edges.Append(new StudioGraphEdge("loop", "add", "add",
                StudioGraphEdgeKind.Data)).ToArray()
        };
        var loopIndex = HwirGraphProjection.Index.Create(loopGraph);
        var loopSlice = HwirDirectedLayout.Arrange(loopIndex.Project(null, null,
            HwirGraphProjection.GroupBy.Module,
            new HashSet<string>(), 1, false, false));
        Check(loopSlice.Edges.Count == 6 &&
            HwirDirectedLayout.Route(loopSlice.Edges.Single(e => e.Edge.Id == "loop"))
                .Count == 5, "self-loop remains a single exact graph edge");

        var danglingGraph = graph with
        {
            Edges = edges.Append(new StudioGraphEdge("dangling", "not-present", "add",
                StudioGraphEdgeKind.Data)).ToArray()
        };
        var danglingIndex = HwirGraphProjection.Index.Create(danglingGraph);
        var danglingSlice = HwirDirectedLayout.Arrange(danglingIndex.Project(null, null,
            HwirGraphProjection.GroupBy.Module,
            new HashSet<string>(), 1, false, false));
        Check(danglingIndex.IssueCount == 1 && danglingSlice.Edges.Count == 5,
            "unresolved endpoint cannot become a phantom connection");

        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        try
        {
            HwirDirectedLayout.Arrange(sourceSlice, stopped.Token);
            Check(false, "cancelled layout must not finish");
        }
        catch (OperationCanceledException)
        {
            Check(true, "cancelled layout refused");
        }

        Console.WriteLine("S03 TEST-ONLY directed layout contract checks: " + count +
            ". Native responsiveness/UIA/accepted HybridCPU remains NotRun.");
        return count;
    }
}
