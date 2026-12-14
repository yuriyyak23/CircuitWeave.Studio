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

        // Existing typed graph contract only: no Core lowering or runtime fallback.
        // Compare ranks with and without sequential feedback/control connections.
        var typedNodes = new StudioGraphNode[]
        {
            new("module:seq", "seq", StudioGraphNodeKind.Module),
            new("in", "in", StudioGraphNodeKind.InputPort, "seq"),
            new("r0", "r0", StudioGraphNodeKind.Register, "seq"),
            new("r1", "r1", StudioGraphNodeKind.Register, "seq"),
            new("mix", "mix", StudioGraphNodeKind.Operation, "seq"),
            new("next", "next", StudioGraphNodeKind.Operation, "seq"),
            new("out", "out", StudioGraphNodeKind.OutputPort, "seq"),
            new("clock", "clock", StudioGraphNodeKind.ClockDomain, "seq")
        };
        var typedData = new StudioGraphEdge[]
        {
            new("input", "in", "mix", StudioGraphEdgeKind.Data),
            new("current0", "r0", "mix", StudioGraphEdgeKind.Data),
            new("current1", "r1", "mix", StudioGraphEdgeKind.Data),
            new("compute", "mix", "next", StudioGraphEdgeKind.Data),
            new("drive", "next", "out", StudioGraphEdgeKind.Drives)
        };
        var extraEdges = new StudioGraphEdge[]
        {
            new("feedback0", "next", "r0", StudioGraphEdgeKind.Data),
            new("feedback1", "mix", "r1", StudioGraphEdgeKind.Drives),
            new("clock0", "clock", "r0", StudioGraphEdgeKind.Clock),
            new("reset0", "in", "r1", StudioGraphEdgeKind.Reset),
            // Synthetic non-data back edges exercise rank filtering, not legal HWIR.
            new("control-back", "next", "mix", StudioGraphEdgeKind.Reset),
            new("clock-back", "next", "mix", StudioGraphEdgeKind.Clock),
            new("protocol-back", "next", "mix", StudioGraphEdgeKind.Protocol),
            new("unknown-back", "next", "mix", StudioGraphEdgeKind.Unknown)
        };
        var typedGraph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/sequential-rank", "module:seq", "S03 synthetic typed graph",
            typedNodes, typedData, Trust: StudioDocumentTrust.StructuralOnly);
        HwirGraphProjection.Slice Layout(StudioGraphSnapshot graph) =>
            HwirDirectedLayout.Arrange(HwirGraphProjection.Index.Create(graph).Project(
                null, null, HwirGraphProjection.GroupBy.Module, collapsed, 1, false, false));
        var dataOnly = Layout(typedGraph);
        var fullGraph = typedGraph with { Edges = typedData.Concat(extraEdges).ToArray() };
        var full = Layout(fullGraph);
        var reversed = Layout(fullGraph with
        {
            Nodes = fullGraph.Nodes.Reverse().ToArray(),
            Edges = fullGraph.Edges.Reverse().ToArray()
        });
        double X(HwirGraphProjection.Slice slice, string id) =>
            slice.Nodes.Single(n => n.Node.Id == id).X;
        Check(X(full, "r0") < X(full, "mix") && X(full, "r1") < X(full, "mix") &&
            X(full, "mix") < X(full, "next") && X(full, "next") < X(full, "out"),
            "typed register outputs rank before next-state logic without feedback saturation");
        Check(full.Nodes.All(n => X(dataOnly, n.Node.Id) == n.X),
            "register writes and non-data back edges do not change combinational ranks");
        Check(full.Nodes.All(n => reversed.Nodes.Any(p => p.Node.Id == n.Node.Id &&
            p.X == n.X && p.Y == n.Y)),
            "sequential layout coordinates are deterministic under input permutation");
        Check(full.Edges.Select(e => e.Edge).ToHashSet().SetEquals(fullGraph.Edges) &&
            full.Edges.Count == fullGraph.Edges.Count && full.MatchedEdges == fullGraph.Edges.Count &&
            full.Edges.All(e => e.Edge.FromId == e.From.Node.Id && e.Edge.ToId == e.To.Node.Id),
            "rank filtering preserves every exact published feedback/control edge and endpoint");

        var scalar = typedGraph with
        {
            Nodes = typedNodes.Where(n => n.Kind is not (StudioGraphNodeKind.Register or
                StudioGraphNodeKind.ClockDomain)).ToArray(),
            Edges = typedData.Where(e => e.Id is not ("current0" or "current1")).ToArray()
        };
        var scalarLayout = Layout(scalar);
        Check(X(scalarLayout, "in") < X(scalarLayout, "mix") &&
            X(scalarLayout, "mix") < X(scalarLayout, "next") &&
            X(scalarLayout, "next") < X(scalarLayout, "out"),
            "legacy scalar DAG still ranks exact data/drive dependencies");
        using (var layoutCancellation = new CancellationTokenSource())
        {
            layoutCancellation.Cancel();
            try
            {
                _ = HwirDirectedLayout.Arrange(full, layoutCancellation.Token);
                Check(false, "cancelled sequential layout must not complete");
            }
            catch (OperationCanceledException)
            {
                Check(true, "cancelled sequential layout refused");
            }
        }

        // Visible SCC groups are purely presentational. The deliberately
        // cyclic test graph is NOT an admitted circuit or a full-graph verdict.
        var cyclicNodes = new StudioGraphNode[]
        {
            new("module:cycle", "cycle", StudioGraphNodeKind.Module),
            new("input", "input", StudioGraphNodeKind.InputPort, "cycle"),
            new("a", "a", StudioGraphNodeKind.Operation, "cycle"),
            new("b", "b", StudioGraphNodeKind.Operation, "cycle"),
            new("c", "c", StudioGraphNodeKind.Operation, "cycle"),
            new("d", "d", StudioGraphNodeKind.Operation, "cycle"),
            new("out", "out", StudioGraphNodeKind.OutputPort, "cycle"),
            new("isolated", "isolated", StudioGraphNodeKind.Operation, "cycle")
        };
        var cycleEdges = new StudioGraphEdge[]
        {
            new("into", "input", "a", StudioGraphEdgeKind.Data),
            new("ab", "a", "b", StudioGraphEdgeKind.Data),
            new("ba", "b", "a", StudioGraphEdgeKind.Data),
            new("ab-parallel", "a", "b", StudioGraphEdgeKind.Data),
            new("exit", "b", "c", StudioGraphEdgeKind.Data),
            new("self", "c", "c", StudioGraphEdgeKind.Data),
            new("cd", "c", "d", StudioGraphEdgeKind.Data),
            new("drive", "d", "out", StudioGraphEdgeKind.Drives)
        };
        var cyclicGraph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/visible-scc", "module:cycle", "S03 synthetic cyclic layout",
            cyclicNodes, cycleEdges, Trust: StudioDocumentTrust.StructuralOnly);
        var cyclicLayout = Layout(cyclicGraph);
        Check(X(cyclicLayout, "input") < X(cyclicLayout, "a") &&
            X(cyclicLayout, "a") == X(cyclicLayout, "b") &&
            X(cyclicLayout, "b") < X(cyclicLayout, "c") &&
            X(cyclicLayout, "c") < X(cyclicLayout, "d") &&
            X(cyclicLayout, "d") < X(cyclicLayout, "out"),
            "visible SCC is one rank and does not saturate downstream ranks");
        var withoutParallel = Layout(cyclicGraph with
        { Edges = cycleEdges.Where(e => e.Id != "ab-parallel").ToArray() });
        Check(cyclicLayout.Nodes.All(n => X(withoutParallel, n.Node.Id) == n.X),
            "parallel component edges do not alter topological ranks");
        var cyclicReverse = Layout(cyclicGraph with
        { Nodes = cyclicNodes.Reverse().ToArray(), Edges = cycleEdges.Reverse().ToArray() });
        Check(cyclicLayout.Nodes.All(n => cyclicReverse.Nodes.Any(p =>
            p.Node.Id == n.Node.Id && p.X == n.X && p.Y == n.Y)),
            "SCC layout is deterministic under input permutation");
        Check(cyclicLayout.Edges.Select(e => e.Edge).ToHashSet().SetEquals(cycleEdges) &&
            cyclicLayout.Edges.Count == cycleEdges.Length &&
            cyclicLayout.MatchedEdges == cycleEdges.Length &&
            cyclicLayout.Edges.All(e => e.Edge.FromId == e.From.Node.Id && e.Edge.ToId == e.To.Node.Id),
            "SCC rank keeps all original cycle, self-loop and parallel edges");
        Check(X(cyclicLayout, "isolated") == X(cyclicLayout, "a"),
            "disconnected operation remains at its baseline rank");
        var outputCycle = Layout(cyclicGraph with
        {
            Edges = cycleEdges.Append(new StudioGraphEdge("output-back", "out", "d",
                StudioGraphEdgeKind.Data)).ToArray()
        });
        Check(X(outputCycle, "d") == X(outputCycle, "out") &&
            X(outputCycle, "c") < X(outputCycle, "d"),
            "output alignment never splits a visible SCC");
        var incompleteCycle = HwirDirectedLayout.Arrange(cyclicLayout with
        {
            Edges = cyclicLayout.Edges.Where(e => e.Edge.Id != "ba").ToArray(),
            Truncated = true,
            FocusTruncated = true,
            WindowStart = 56
        });
        Check(X(incompleteCycle, "a") < X(incompleteCycle, "b") &&
            incompleteCycle.Truncated && incompleteCycle.FocusTruncated &&
            incompleteCycle.WindowStart == 56 &&
            incompleteCycle.MatchedEdges == cyclicLayout.MatchedEdges,
            "filtered cycle ranks only visible edges and preserves incomplete-window metadata");

        // Roles reuse the exact visible SCC calculation and typed endpoints;
        // rank/coordinates alone cannot distinguish a cycle from a register input.
        HwirGraphProjection.LayoutEdgeRole Role(HwirGraphProjection.Slice slice, string id) =>
            slice.Edges.Single(e => e.Edge.Id == id).Role;
        Check(Role(full, "feedback0") == HwirGraphProjection.LayoutEdgeRole.RegisterInput &&
            Role(full, "feedback1") == HwirGraphProjection.LayoutEdgeRole.RegisterInput &&
            Role(full, "current0") == HwirGraphProjection.LayoutEdgeRole.SignalDependency,
            "typed register input and output dependencies have distinct local roles");
        Check(Role(full, "clock0") == HwirGraphProjection.LayoutEdgeRole.Clock &&
            Role(full, "reset0") == HwirGraphProjection.LayoutEdgeRole.Reset &&
            Role(full, "control-back") == HwirGraphProjection.LayoutEdgeRole.Reset &&
            Role(full, "protocol-back") == HwirGraphProjection.LayoutEdgeRole.Protocol &&
            Role(full, "unknown-back") == HwirGraphProjection.LayoutEdgeRole.Unknown,
            "non-data roles preserve published edge kinds regardless of direction");
        Check(Role(cyclicLayout, "ab") == HwirGraphProjection.LayoutEdgeRole.VisibleCycle &&
            Role(cyclicLayout, "ba") == HwirGraphProjection.LayoutEdgeRole.VisibleCycle &&
            Role(cyclicLayout, "ab-parallel") == HwirGraphProjection.LayoutEdgeRole.VisibleCycle &&
            Role(cyclicLayout, "self") == HwirGraphProjection.LayoutEdgeRole.VisibleCycle &&
            Role(cyclicLayout, "exit") == HwirGraphProjection.LayoutEdgeRole.SignalDependency,
            "visible SCC role covers exact cycle/self/parallel edges but not its exit");
        Check(Role(outputCycle, "output-back") == HwirGraphProjection.LayoutEdgeRole.VisibleCycle &&
            Role(incompleteCycle, "ab") == HwirGraphProjection.LayoutEdgeRole.SignalDependency &&
            Role(incompleteCycle, "self") == HwirGraphProjection.LayoutEdgeRole.VisibleCycle,
            "filtered re-arrangement recomputes local roles rather than carrying stale SCC metadata");
        Check(full.Edges.All(e => Role(reversed, e.Edge.Id) == e.Role) &&
            cyclicLayout.Edges.All(e => Role(cyclicReverse, e.Edge.Id) == e.Role),
            "roles remain deterministic under input permutation");
        var structuralRoles = Layout(typedGraph with
        {
            Edges = typedData.Concat(new StudioGraphEdge[]
            {
                new("ownership", "module:seq", "r0", StudioGraphEdgeKind.Data),
                new("hierarchy", "module:seq", "r1", StudioGraphEdgeKind.Instantiates),
                new("input-back", "mix", "in", StudioGraphEdgeKind.Data)
            }).ToArray()
        });
        Check(Role(structuralRoles, "ownership") == HwirGraphProjection.LayoutEdgeRole.OutsideRankGraph &&
            Role(structuralRoles, "hierarchy") == HwirGraphProjection.LayoutEdgeRole.Structural &&
            Role(structuralRoles, "input-back") == HwirGraphProjection.LayoutEdgeRole.OutsideRankGraph,
            "structural or excluded rank edges never masquerade as register or cycle dependencies");
        Check(HwirGraphProjection.EdgeMarker(HwirGraphProjection.LayoutEdgeRole.RegisterInput) == "R" &&
            HwirGraphProjection.EdgeMarker(HwirGraphProjection.LayoutEdgeRole.VisibleCycle) == "C" &&
            HwirGraphProjection.EdgeMarker(HwirGraphProjection.LayoutEdgeRole.Reset) == "›" &&
            HwirGraphProjection.DescribeRole(HwirGraphProjection.LayoutEdgeRole.Unclassified) == "Not arranged" &&
            HwirGraphProjection.DescribeRole(HwirGraphProjection.LayoutEdgeRole.VisibleCycle) ==
                "Visible rank-cycle edge",
            "text markers and inspector labels distinguish roles without color or proof claims");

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
