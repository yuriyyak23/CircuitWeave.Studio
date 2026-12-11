using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Graph;

// S03 UI-only regression fixtures: never real compiled hardware or proof.
internal static class S03GraphWindowSmoke
{
    public static int Run()
    {
        int assertions = 0;
        void Check(bool condition, string message)
        {
            assertions++;
            if (!condition)
                throw new InvalidOperationException("S03 graph window smoke: " + message);
        }

        // The imported graph index can be large while one native scene remains
        // capped to 56 nodes / 96 published edges.
        var nodes = new List<StudioGraphNode>
        {
            new("module:top", "top", StudioGraphNodeKind.Module)
        };
        var edges = new List<StudioGraphEdge>();
        for (int i = 0; i < 10_000; i++)
        {
            nodes.Add(new("node:" + i.ToString("D5"), "same display name",
                StudioGraphNodeKind.Operation, "top", "32"));
            if (i > 0)
                edges.Add(new("edge:" + i.ToString("D5"),
                    "node:" + (i - 1).ToString("D5"),
                    "node:" + i.ToString("D5"), StudioGraphEdgeKind.Data));
        }
        var snapshot = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/window-A", "module:top", "S03 synthetic test graph",
            nodes, edges, Trust: StudioDocumentTrust.StructuralOnly);
        var index = HwirGraphProjection.Index.Create(snapshot);
        var collapsed = new HashSet<string>(StringComparer.Ordinal);
        HwirGraphProjection.Slice Window(int requested, string? module = null) =>
            index.Project(null, null, HwirGraphProjection.GroupBy.Module,
                collapsed, 1, false, false, groupFilter: module,
                windowOffset: requested);

        var first = Window(0);
        var second = Window(HwirGraphProjection.MaxVisibleNodes);
        Check(first.MatchedNodes == 10_001 &&
            second.MatchedNodes == 10_001, "exact published match counts");
        Check(first.WindowStart == 0 &&
            second.WindowStart == HwirGraphProjection.MaxVisibleNodes,
            "bounded deterministic next-page offsets");
        Check(first.Nodes.Count == HwirGraphProjection.MaxVisibleNodes &&
            second.Nodes.Count == HwirGraphProjection.MaxVisibleNodes &&
            first.Edges.Count <= HwirGraphProjection.MaxVisibleEdges &&
            second.Edges.Count <= HwirGraphProjection.MaxVisibleEdges,
            "fixed native budgets for 10k data");
        Check(!first.Nodes.Select(n => n.Node.Id).Intersect(
            second.Nodes.Select(n => n.Node.Id), StringComparer.Ordinal).Any(),
            "adjacent pages do not duplicate nodes despite equal display names");

        var firstMembers = HwirHierarchyMemberPage.Read(first, 0);
        var middleMembers = HwirHierarchyMemberPage.Read(first, 1);
        var finalMembers = HwirHierarchyMemberPage.Read(first, int.MaxValue);
        Check(firstMembers.PageCount == 3 && firstMembers.Nodes.Count == 24 &&
            middleMembers.Nodes.Count == 24 && finalMembers.Nodes.Count == 8 &&
            finalMembers.Index == 2 && firstMembers.Nodes.Concat(middleMembers.Nodes)
                .Concat(finalMembers.Nodes).SequenceEqual(first.Nodes),
            "hierarchy pages cover a full graph window exactly once");
        var followingMembers = HwirHierarchyMemberPage.Read(second, 0);
        Check(HwirHierarchyMemberPage.Read(null, 0).PageCount == 0 &&
            !followingMembers.Nodes.Select(n => n.Node.Id).Intersect(
                finalMembers.Nodes.Select(n => n.Node.Id), StringComparer.Ordinal).Any(),
            "pending or adjacent windows do not reuse prior member rows");

        int windowCount = HwirGraphWindowNavigation.WindowCount(first);
        Check(windowCount == 179 &&
            HwirGraphWindowNavigation.ParseWindow(first, "179") == 178 &&
            HwirGraphWindowNavigation.ParseWindow(first, "1") == 0,
            "direct window navigation reaches the final partial window");
        Check(HwirGraphWindowNavigation.ParseWindow(first, "180") is null &&
            HwirGraphWindowNavigation.ParseWindow(first, "-1") is null &&
            HwirGraphWindowNavigation.ParseWindow(first, "99999999999") is null &&
            HwirGraphWindowNavigation.ParseWindow(null, "1") is null,
            "direct navigation rejects out-of-scope and malformed window numbers");

        var far = Window(int.MaxValue);
        var again = Window(int.MaxValue);
        int lastStart = ((10_001 - 1) / HwirGraphProjection.MaxVisibleNodes) *
            HwirGraphProjection.MaxVisibleNodes;
        Check(far.WindowStart == lastStart &&
            far.Nodes.Count == 10_001 - lastStart &&
            far.Nodes.Count > 0, "oversized offset clamps to populated last page");
        Check(far.Nodes.Select(n => n.Node.Id).SequenceEqual(
            again.Nodes.Select(n => n.Node.Id)), "last page stable on repetition");
        Check(far.Edges.All(e => far.Nodes.Any(n => n.Node.Id == e.Edge.FromId) &&
            far.Nodes.Any(n => n.Node.Id == e.Edge.ToId)),
            "no cross-window phantom endpoint or invented wire");

        int visited = 0;
        var counted = index.Project(null, null, HwirGraphProjection.GroupBy.Module,
            collapsed, 1, false, false, nodeFilter: _ => { visited++; return true; },
            windowOffset: int.MaxValue);
        Check(visited == 10_001 && counted.WindowStart == far.WindowStart &&
            counted.Nodes.Select(n => n.Node.Id).SequenceEqual(far.Nodes.Select(n => n.Node.Id)),
            "out-of-range navigation counts and clamps with one candidate scan");
        int exactPageVisits = 0;
        var exactPage = index.Project(null, null, HwirGraphProjection.GroupBy.Module,
            collapsed, 1, false, false, nodeFilter: _ => ++exactPageVisits <= HwirGraphProjection.MaxVisibleNodes,
            windowOffset: HwirGraphProjection.MaxVisibleNodes);
        Check(exactPage.WindowStart == 0 && exactPage.MatchedNodes == HwirGraphProjection.MaxVisibleNodes &&
            exactPage.Nodes.Count == HwirGraphProjection.MaxVisibleNodes &&
            exactPageVisits == 10_001, "offset equal to match count clamps to full prior window");
        using (var rejectCancellation = new CancellationTokenSource())
        {
            int rejected = 0;
            try
            {
                _ = index.Project(null, null, HwirGraphProjection.GroupBy.Module, collapsed, 1,
                    false, false, nodeFilter: _ =>
                    {
                        if (++rejected == 2) rejectCancellation.Cancel();
                        return false;
                    }, cancellationToken: rejectCancellation.Token);
                Check(false, "cancelled rejecting filter must not complete");
            }
            catch (OperationCanceledException)
            {
                Check(rejected == 2, "cancellation is observed even when every candidate is rejected");
            }
        }

        var laidOut = HwirDirectedLayout.Arrange(far);
        Check(laidOut.WindowStart == far.WindowStart &&
            laidOut.MatchedNodes == far.MatchedNodes &&
            laidOut.Edges.Select(e => e.Edge.Id).SequenceEqual(
                far.Edges.Select(e => e.Edge.Id)),
            "directed layout preserves pagination metadata and published edges");

        // A self-loop extends beyond the node card. Fit must keep its routed
        // geometry inside the viewport in both drawing modes.
        var fitNode = laidOut.Nodes[0];
        var loop = new HwirGraphProjection.PlacedEdge(
            new StudioGraphEdge("fit-loop", fitNode.Node.Id, fitNode.Node.Id, StudioGraphEdgeKind.Data),
            fitNode, fitNode);
        var fitSlice = laidOut with { Nodes = [fitNode], Edges = [loop] };
        foreach (bool compactFit in new[] { false, true })
        {
            var fit = HwirDirectedLayout.Fit(fitSlice, 200, 150, compactFit);
            var route = HwirDirectedLayout.Route(loop, compactFit);
            Check(route.All(point =>
                point.X * fit.Zoom + fit.PanX >= 0 &&
                point.X * fit.Zoom + fit.PanX <= 200 &&
                point.Y * fit.Zoom + fit.PanY >= 0 &&
                point.Y * fit.Zoom + fit.PanY <= 150),
                "fit includes self-loop routing in normal and compact modes");
            Check(fitNode.X * fit.Zoom + fit.PanX >= 0 &&
                (fitNode.X + HwirDirectedLayout.NodeWidth) * fit.Zoom + fit.PanX <= 200 &&
                fitNode.Y * fit.Zoom + fit.PanY >= 0 &&
                (fitNode.Y + HwirDirectedLayout.NodeHeight) * fit.Zoom + fit.PanY <= 150,
                "fit preserves entire node card with routed edge");
        }

        var moduleOnly = Window(0, "top");
        Check(moduleOnly.MatchedNodes == 10_000 &&
            moduleOnly.Nodes.All(n => n.Node.ModuleId == "top"),
            "module scope filter reflects exact published ModuleId");
        var noScope = Window(2000, "unknown-scope");
        Check(noScope.MatchedNodes == 0 && noScope.WindowStart == 0 &&
            noScope.Nodes.Count == 0 && noScope.Edges.Count == 0,
            "empty scope refuses synthetic fallback on out-of-range page");
        var single = index.Project(null, "node:00777", HwirGraphProjection.GroupBy.Module,
            collapsed, 1, false, false, windowOffset: int.MaxValue);
        Check(single.MatchedNodes == 1 && single.WindowStart == 0 &&
            single.Nodes.Single().Node.Id == "node:00777",
            "search-narrowed page resets to valid matching ID");

        // Changed accepted graph identities must not be joined via display text.
        var secondGraph = snapshot with
        {
            SnapshotId = "TEST-ONLY/window-B",
            Nodes =
            [
                new StudioGraphNode("module:B", "top", StudioGraphNodeKind.Module),
                new StudioGraphNode("other", "same display name",
                    StudioGraphNodeKind.Operation, "B")
            ],
            Edges = [],
            TopModuleId = "module:B"
        };
        var other = HwirGraphProjection.Index.Create(secondGraph);
        var otherSlice = other.Project(null, null, HwirGraphProjection.GroupBy.Module,
            collapsed, 1, false, false, windowOffset: int.MaxValue);
        Check(other.SnapshotId != index.SnapshotId &&
            other.Find("node:00777") is null &&
            otherSlice.MatchedNodes == 2 &&
            otherSlice.Nodes.All(n => n.Node.Id is "module:B" or "other"),
            "project B does not inherit any graph A node or pagination");

        // Duplicate ID is quarantined even when a far page is requested:
        // a same-named label never legitimizes an ambiguous endpoint.
        var ambiguousGraph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/ambiguous", "module:top", "Ambiguous test-only",
            [
                new("module:top", "top", StudioGraphNodeKind.Module),
                new("duplicate", "same", StudioGraphNodeKind.InputPort, "top"),
                new("duplicate", "same", StudioGraphNodeKind.InputPort, "top"),
                new("sink", "same", StudioGraphNodeKind.OutputPort, "top")
            ],
            [
                new("safe", "module:top", "sink", StudioGraphEdgeKind.Data),
                new("ambiguous", "duplicate", "sink", StudioGraphEdgeKind.Data)
            ]);
        var ambiguousIndex = HwirGraphProjection.Index.Create(ambiguousGraph);
        var ambiguousPage = ambiguousIndex.Project(null, null,
            HwirGraphProjection.GroupBy.Module, collapsed,
            1, false, false, windowOffset: int.MaxValue);
        Check(ambiguousPage.MatchedNodes == 2 &&
            ambiguousIndex.Find("duplicate") is null &&
            ambiguousIndex.IssueCount == 1 &&
            ambiguousPage.Edges.Count == 1 &&
            ambiguousPage.Edges[0].Edge.Id == "safe",
            "duplicate node and ambiguous edge stay quarantined across paging");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            index.Project(null, null, HwirGraphProjection.GroupBy.Module,
                collapsed, 1, false, false,
                cancellationToken: cancelled.Token, windowOffset: 5000);
            Check(false, "cancelled deep-window scan must not complete");
        }
        catch (OperationCanceledException)
        {
            Check(true, "cancelled deep-window scan refused");
        }

        Console.WriteLine("S03 TEST-ONLY graph exploration checks: " + assertions +
            "; Windows GUI/UIA/p95 and real HybridCPU acceptance still NotRun.");
        return assertions;
    }
}
