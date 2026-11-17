using System.Collections;
using System.Diagnostics;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.GraphNavigation;

internal static class Program
{
    private static int _passed;

    private static int Main()
    {
        try
        {
            Run("hierarchy / exact selection / endpoint navigation", TestHierarchyAndSelection);
            Run("inferred ownership and immutable source copy", TestInferredOwnership);
            Run("unknown kind / missing node / empty input", TestUnknownAndEmpty);
            Run("duplicate IDs, endpoints, owners and recursive references", TestInvalidGraphs);
            Run("oversized label and 500k node capacity", TestResourceLimits);
            Run("cancellation before and during build / projection", TestCancellation);
            Run("fail-closed typed instantiation and enum validity", TestTypedGraphValidation);
            Run("bounded expansion input and cancellation on empty pages", TestBoundedViewsAndCancellation);
            Run("deterministic paged edge and hierarchy navigation", TestDeterministicNavigation);
            Run("synthetic 100 nodes", () => Benchmark(100));
            Run("synthetic 10k nodes", () => Benchmark(10_000));
            Run("synthetic 100k nodes", () => Benchmark(100_000));
            Console.WriteLine($"S08 graph navigation smoke PASS: {_passed} groups. Synthetic measurements are not CPU/RTL or desktop UX qualification.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("S08 graph navigation smoke FAIL: " + ex);
            return 1;
        }
    }

    private static void Run(string name, Action check)
    {
        check();
        _passed++;
        Console.WriteLine("[PASS] " + name);
    }

    private static void TestHierarchyAndSelection()
    {
        var nodes = new[]
        {
            Node("root", StudioGraphNodeKind.Module),
            Node("child", StudioGraphNodeKind.Module, "root"),
            Node("i", StudioGraphNodeKind.Instance, "child", "SAME"),
            Node("other", StudioGraphNodeKind.Operation, "child", "SAME"),
            Node("ref", StudioGraphNodeKind.Instance, "child"),
            Node("definition", StudioGraphNodeKind.Module)
        };
        var edges = new[]
        {
            Edge("tree", "root", "child", StudioGraphEdgeKind.Instantiates),
            Edge("ref-edge", "ref", "definition", StudioGraphEdgeKind.Instantiates),
            Edge("clock", "root", "i", StudioGraphEdgeKind.Clock),
            Edge("reset", "child", "other", StudioGraphEdgeKind.Reset),
            Edge("data", "i", "other", StudioGraphEdgeKind.Data),
            Edge("protocol", "other", "ref", StudioGraphEdgeKind.Protocol)
        };
        var index = GraphNavigationIndex.Create(Graph(nodes, edges));
        Equal(6, index.NodeCount);
        Equal(2, index.RootCount);
        Equal("child", index.GetChildren("root").Items[0].Id);
        Equal(3, index.GetChildren("child").TotalCount);
        Equal("root", index.GetPath("i")[0]);
        Equal("child", index.GetPath("i")[1]);
        Equal("i", index.GetPath("i")[2]);
        Equal("child", index.GetParentId("i"));
        Equal("definition", index.ResolveEndpoint("ref-edge", GraphEndpoint.To).Id);
        Equal("ref", index.ResolveEndpoint("ref-edge", GraphEndpoint.From).Id);
        Equal(1, index.GetIncidentEdges("i", kind: StudioGraphEdgeKind.Clock).TotalCount);
        Equal(1, index.GetIncidentEdges("other", kind: StudioGraphEdgeKind.Reset).TotalCount);
        Equal(1, index.GetIncidentEdges("i", kind: StudioGraphEdgeKind.Data).TotalCount);
        Equal(1, index.GetCrossEdges("ref").Items.Count(e => e.Id == "ref-edge"));
        Equal(0, index.GetCrossEdges("root").Items.Count(e => e.Id == "tree"));
        Equal(StudioGraphEdgeKind.Clock,
            index.GetIncidentEdges("i", kind: StudioGraphEdgeKind.Clock).Items[0].Kind);
        Assert(index.TryGetEdge("protocol", out var protocol) &&
            protocol.Kind == StudioGraphEdgeKind.Protocol);
        Assert(!index.TryGetEdge("absent", out _));

        var state = GraphNavigationState.Initial(index).Select(index, "i")
            .Focus(index, "other").SetZoom(2.5).SwitchRepresentation(index, "dot");
        Equal("i", state.SelectedNodeId);
        Equal("i", state.HighlightedGraphNodeId);
        Equal("other", state.FocusNodeId);
        Equal("dot", state.Representation);
        Equal(2.5, state.Zoom);
        Assert(state.InferredSignalId is null);
        var tree = GraphTreeProjection.Create(index, new[] { "root", "child" });
        Assert(tree.FindVisibleRow("i") >= 0);
        var viewport = tree.GetWindow(tree.FindVisibleRow("i"), 1, state);
        Equal(1, viewport.Items.Length);
        Equal("i", viewport.Items[0].Node.Id);
        Assert(viewport.Items[0].Selected && viewport.Items[0].Highlighted);
        Assert(tree.SetExpanded("root", false).FindVisibleRow("i") == -1);
        Assert(tree.SetExpanded("root", false).VisibleCount < tree.VisibleCount);
        Equal(3, tree.GetWindow(0, 3, state).Items.Length);
        ExpectThrows<ArgumentOutOfRangeException>(() => tree.GetWindow(0, 513));
        ExpectThrows<ArgumentOutOfRangeException>(() => tree.GetWindow(-1, 1));
        ExpectThrows<KeyNotFoundException>(() => state.Select(index, "not-a-node"));
        ExpectThrows<ArgumentOutOfRangeException>(() => state.SetZoom(double.NaN));
        ExpectThrows<ArgumentOutOfRangeException>(() => state.SetZoom(50));
        ExpectThrows<ArgumentException>(() => state.SwitchRepresentation(index, " "));
        ExpectThrows<ArgumentOutOfRangeException>(() =>
            index.ResolveEndpoint("clock", (GraphEndpoint)99));

        // Rebinding never selects a similarly named graph node with another ID.
        var replacement = GraphNavigationIndex.Create(Graph(new[]
        {
            Node("root", StudioGraphNodeKind.Module),
            Node("different-id", StudioGraphNodeKind.Instance, "root", "SAME")
        }, snapshotId: "next"));
        var rebound = state.Rebind(replacement, "rtl-candidate");
        Assert(rebound.SelectedNodeId is null && rebound.HighlightedGraphNodeId is null);
        Assert(rebound.InferredSignalId is null);
        Equal("root", rebound.FocusNodeId);
        ExpectThrows<InvalidOperationException>(() => state.Focus(replacement, "root"));

        var sameIds = GraphNavigationIndex.Create(Graph(nodes, edges, "next"));
        Equal("i", state.Rebind(sameIds, "hwir").HighlightedGraphNodeId);

        // HWIR importer currently constructs SnapshotId from the top module.
        // Different graph contents can therefore legitimately reuse that string.
        var reusedSnapshotId = GraphNavigationIndex.Create(Graph(new[]
        {
            Node("root", StudioGraphNodeKind.Module),
            Node("new-node", StudioGraphNodeKind.Operation, "root", "SAME")
        }));
        Equal(index.SnapshotId, reusedSnapshotId.SnapshotId);
        ExpectThrows<InvalidOperationException>(() =>
            state.SwitchRepresentation(reusedSnapshotId, "rtl"));
        ExpectThrows<InvalidOperationException>(() =>
            state.Focus(reusedSnapshotId, "root"));
        ExpectThrows<InvalidOperationException>(() =>
            GraphTreeProjection.Create(reusedSnapshotId).GetWindow(0, 1, state));
        var reloaded = state.Rebind(reusedSnapshotId, "rtl");
        Assert(reloaded.HighlightedGraphNodeId is null &&
            reloaded.SelectedNodeId is null && reloaded.InferredSignalId is null);
        Equal("root", reloaded.FocusNodeId);
        var independentCopy = GraphNavigationIndex.Create(Graph(nodes, edges));
        ExpectThrows<InvalidOperationException>(() => state.Select(independentCopy, "i"));
        Equal("i", state.Rebind(independentCopy, "dot").HighlightedGraphNodeId);
        Assert(index.EffectiveTrust == StudioDocumentTrust.Untrusted);
        var forgedTrust = GraphNavigationIndex.Create(Graph(nodes, edges, trust: StudioDocumentTrust.VerifiedEvidence));
        Assert(forgedTrust.EffectiveTrust == StudioDocumentTrust.StructuralOnly);
    }

    private static void TestInferredOwnership()
    {
        var list = new List<StudioGraphNode>
        {
            Node("root", StudioGraphNodeKind.Module),
            Node("child", StudioGraphNodeKind.Instance)
        };
        var index = GraphNavigationIndex.Create(Graph(list,
            new[] { Edge("owns", "root", "child", StudioGraphEdgeKind.Instantiates) }));
        Equal("root", index.GetParentId("child"));
        list[1] = Node("tampered", StudioGraphNodeKind.Instance);
        Equal("child", index.GetChildren("root").Items[0].Id);
        Assert(!index.TryGetNode("tampered", out _));
        Assert(index.TryGetNode("child", out _));
        Assert(index.GetRoots(0, 1).Items.Length == 1);
        Assert(index.GetChildren("root", 2).Items.IsEmpty);
    }

    private static void TestUnknownAndEmpty()
    {
        var index = GraphNavigationIndex.Create(Graph(new[]
        {
            Node("root", StudioGraphNodeKind.Module),
            Node("unknown", StudioGraphNodeKind.Unknown, "root")
        }));
        Assert(index.TryGetNode("unknown", out var node) &&
            node.Kind == StudioGraphNodeKind.Unknown);
        Assert(!index.TryGetNode("", out _));
        Assert(!index.TryGetNode("missing", out _));
        Assert(!index.TryGetNode(null, out _));
        ExpectThrows<KeyNotFoundException>(() => index.GetNode("missing"));
        ExpectThrows<KeyNotFoundException>(() => index.GetChildren("missing"));
        ExpectThrows<KeyNotFoundException>(() =>
            GraphTreeProjection.Create(index, new[] { "missing" }));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { Node("", StudioGraphNodeKind.Module) }, top: "")));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            Array.Empty<StudioGraphNode>())));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { Node("root", StudioGraphNodeKind.Operation) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { Node("root", StudioGraphNodeKind.Module) },
            schema: "cwstudio.graph/v99")));
    }

    private static void TestInvalidGraphs()
    {
        var root = Node("root", StudioGraphNodeKind.Module);
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, root })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root }, new[]
            {
                Edge("x", "root", "root", StudioGraphEdgeKind.Data),
                Edge("x", "root", "root", StudioGraphEdgeKind.Reset)
            })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root }, new[] { Edge("x", "root", "missing", StudioGraphEdgeKind.Data) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, Node("orphan", StudioGraphNodeKind.Operation, "missing-module") })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[]
            {
                Node("a", StudioGraphNodeKind.Module, "b"),
                Node("b", StudioGraphNodeKind.Module, "a")
            }, top: "a")));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[]
            {
                Node("a", StudioGraphNodeKind.Module),
                Node("b", StudioGraphNodeKind.Module),
                Node("ia", StudioGraphNodeKind.Instance, "a"),
                Node("ib", StudioGraphNodeKind.Instance, "b")
            },
            new[]
            {
                Edge("ab", "ia", "b", StudioGraphEdgeKind.Instantiates),
                Edge("ba", "ib", "a", StudioGraphEdgeKind.Instantiates)
            }, top: "a")));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[]
            {
                Node("root", StudioGraphNodeKind.Module),
                Node("other", StudioGraphNodeKind.Module),
                Node("child", StudioGraphNodeKind.Instance)
            },
            new[]
            {
                Edge("a", "root", "child", StudioGraphEdgeKind.Instantiates),
                Edge("b", "other", "child", StudioGraphEdgeKind.Instantiates)
            })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[]
            {
                Node("root", StudioGraphNodeKind.Module),
                Node("orphanInstance", StudioGraphNodeKind.Instance),
                Node("other", StudioGraphNodeKind.Module)
            },
            new[] { Edge("reference", "orphanInstance", "other", StudioGraphEdgeKind.Instantiates) })));
    }

    private static void TestResourceLimits()
    {
        var root = Node("root", StudioGraphNodeKind.Module);
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, Node("bad", StudioGraphNodeKind.Operation, "root", new string('x', 4097)) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root }, new[] { Edge("huge", "root", "root", StudioGraphEdgeKind.Data,
                new string('y', 4097)) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, Node(new string('z', 513), StudioGraphNodeKind.Operation, "root") })));
        var before = GC.GetTotalMemory(false);
        var huge = Graph(new CountOnlyList<StudioGraphNode>(500_000));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(huge));
        var after = GC.GetTotalMemory(false);
        Console.WriteLine($"500k capacity preflight REJECTED; observed heap delta={after - before} bytes (not a memory guarantee).");
    }

    private static void TestCancellation()
    {
        var source = Synthetic(10_000);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        ExpectThrows<OperationCanceledException>(() =>
            GraphNavigationIndex.Create(source, cancelled.Token));
        var index = GraphNavigationIndex.Create(source);
        ExpectThrows<OperationCanceledException>(() =>
            GraphTreeProjection.Create(index, new[] { "root" }, cancelled.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetPath("n000001", cancelled.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetIncidentEdges("root", cancellationToken: cancelled.Token));
        ExpectThrows<OperationCanceledException>(() =>
            GraphTreeProjection.Create(index).GetWindow(0, 1,
                cancellationToken: cancelled.Token));

        using var midway = new CancellationTokenSource();
        var cancellingNodes = new CancelOnReadList<StudioGraphNode>(
            source.Nodes, midway, trigger: 2048);
        var during = source with { Nodes = cancellingNodes };
        ExpectThrows<OperationCanceledException>(() =>
            GraphNavigationIndex.Create(during, midway.Token));
    }


    private static void TestTypedGraphValidation()
    {
        var root = Node("root", StudioGraphNodeKind.Module);
        var other = Node("other", StudioGraphNodeKind.Module);
        var owned = Node("child", StudioGraphNodeKind.Instance, "root");
        var definition = Node("definition", StudioGraphNodeKind.Module);
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, Node("invalid", (StudioGraphNodeKind)int.MaxValue, "root") })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root }, new[]
            {
                Edge("bogus", "root", "root", (StudioGraphEdgeKind)(-1))
            })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root }, trust: (StudioDocumentTrust)12345)));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, owned, other },
            new[] { Edge("contradiction", "other", "child", StudioGraphEdgeKind.Instantiates) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, other },
            new[] { Edge("top-child", "other", "root", StudioGraphEdgeKind.Instantiates) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root }, new[]
            {
                Edge("self-child", "root", "root", StudioGraphEdgeKind.Instantiates)
            })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, owned }, new[]
            {
                Edge("wrong-target", "child", "root", StudioGraphEdgeKind.Instantiates),
                Edge("bad-source", "child", "child", StudioGraphEdgeKind.Instantiates)
            })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, owned }, new[]
            {
                Edge("non-module", "child", "child", StudioGraphEdgeKind.Instantiates)
            })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, owned, Node("op", StudioGraphNodeKind.Operation, "root") },
            new[] { Edge("instance-op", "child", "op", StudioGraphEdgeKind.Instantiates) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, Node("op", StudioGraphNodeKind.Operation, "root"), owned },
            new[] { Edge("operation-instantiates", "op", "child", StudioGraphEdgeKind.Instantiates) })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, owned, other, definition },
            new[]
            {
                Edge("target-a", "child", "other", StudioGraphEdgeKind.Instantiates),
                Edge("target-b", "child", "definition", StudioGraphEdgeKind.Instantiates)
            })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, owned },
            new[] { Edge("wrong-kind", "child", "root", StudioGraphEdgeKind.Instantiates),
                Edge("port-target", "child", "child", StudioGraphEdgeKind.Instantiates) })));

        // Valid duplicate links to the same definition do not imply duplicate containment.
        var multipleLinks = GraphNavigationIndex.Create(Graph(
            new[] { root, owned, definition }, new[]
            {
                Edge("r1", "child", "definition", StudioGraphEdgeKind.Instantiates),
                Edge("r2", "child", "definition", StudioGraphEdgeKind.Instantiates)
            }));
        Equal(2, multipleLinks.GetIncidentEdges("child").TotalCount);
        Equal("root", multipleLinks.GetParentId("child"));

        // Producer HWIR v0.1 owner hint uses bare "alu" and module node "module:alu".
        var alias = GraphNavigationIndex.Create(Graph(
            new[]
            {
                Node("module:alu", StudioGraphNodeKind.Module),
                Node("hwir:alu:op0", StudioGraphNodeKind.Operation, "alu")
            }, top: "module:alu"));
        Equal("module:alu", alias.GetParentId("hwir:alu:op0"));

        // graph/v1 has a typed IpBlock: keep it as an exact cross reference,
        // never coerce it to a module or silently infer RTL/source mapping.
        var ipReference = GraphNavigationIndex.Create(Graph(
            new[] { root, owned, Node("ip", StudioGraphNodeKind.IpBlock) },
            new[] { Edge("ip-reference", "child", "ip", StudioGraphEdgeKind.Instantiates) }));
        Equal("ip", ipReference.ResolveEndpoint("ip-reference", GraphEndpoint.To).Id);
        Equal(1, ipReference.GetCrossEdges("child").TotalCount);
        Equal("root", ipReference.GetParentId("child"));

        var valid = GraphNavigationIndex.Create(Graph(
            new[] { root, owned, other },
            new[] { Edge("data", "other", "child", StudioGraphEdgeKind.Data) }));
        Equal(StudioGraphEdgeKind.Data, valid.GetIncidentEdges("child").Items[0].Kind);
        ExpectThrows<ArgumentOutOfRangeException>(() =>
            valid.GetIncidentEdges("child", kind: (StudioGraphEdgeKind)999));

        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, Node("bad\nid", StudioGraphNodeKind.Operation, "root") })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root, Node("bad\uFFFDid", StudioGraphNodeKind.Operation, "root") })));
        ExpectThrows<InvalidDataException>(() => GraphNavigationIndex.Create(Graph(
            new[] { root }, new[]
            {
                Edge("bad\0edge", "root", "root", StudioGraphEdgeKind.Clock)
            })));
    }

    private static void TestBoundedViewsAndCancellation()
    {
        var index = GraphNavigationIndex.Create(Graph(new[]
        {
            Node("root", StudioGraphNodeKind.Module),
            Node("child", StudioGraphNodeKind.Operation, "root")
        }));
        var projection = GraphTreeProjection.Create(index, new[] { "root" });
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        ExpectThrows<OperationCanceledException>(() =>
            index.GetRoots(cancellationToken: cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetRoots(offset: int.MaxValue, cancellationToken: cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetChildren("root", cancellationToken: cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetIncidentEdges("child", cancellationToken: cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetIncidentEdges("child", kind: StudioGraphEdgeKind.Clock,
                cancellationToken: cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetCrossEdges("child", cancellationToken: cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            index.GetPath("nonexistent", cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            projection.SetExpanded("root", true, cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            projection.FindVisibleRow("missing", cts.Token));
        ExpectThrows<OperationCanceledException>(() =>
            projection.GetWindow(int.MaxValue, 1, cancellationToken: cts.Token));
        ExpectThrows<InvalidDataException>(() =>
            GraphTreeProjection.Create(index,
                Enumerable.Repeat("root", GraphNavigationIndex.MaximumNodes + 1)));
        Equal(2, projection.VisibleCount);
        Equal("child", projection.GetWindow(1, 1).Items[0].Node.Id);
        Equal(-1, projection.FindVisibleRow("missing"));
    }

    private static void TestDeterministicNavigation()
    {
        var orderedNodes = new[]
        {
            Node("root", StudioGraphNodeKind.Module),
            Node("a", StudioGraphNodeKind.Operation, "root"),
            Node("b", StudioGraphNodeKind.Operation, "root"),
            Node("c", StudioGraphNodeKind.Operation, "root")
        };
        var orderedEdges = new[]
        {
            Edge("clk", "root", "a", StudioGraphEdgeKind.Clock),
            Edge("d1", "a", "b", StudioGraphEdgeKind.Data),
            Edge("d2", "a", "c", StudioGraphEdgeKind.Data),
            Edge("d3", "a", "b", StudioGraphEdgeKind.Data),
            Edge("reset", "root", "c", StudioGraphEdgeKind.Reset),
            Edge("loop", "b", "b", StudioGraphEdgeKind.Data)
        };
        var index = GraphNavigationIndex.Create(Graph(orderedNodes, orderedEdges));
        var reversed = GraphNavigationIndex.Create(Graph(
            orderedNodes.Reverse().ToArray(), orderedEdges.Reverse().ToArray()));
        Equal("a", index.GetChildren("root", 0, 1).Items[0].Id);
        Equal("b", index.GetChildren("root", 1, 1).Items[0].Id);
        Equal("c", index.GetChildren("root", 2, 1).Items[0].Id);
        Equal(3, index.GetChildren("root", 2, 1).TotalCount);
        Assert(!index.GetChildren("root", 3, 1).HasMore);
        Assert(index.GetChildren("root", 1, 1).HasMore);
        Equal(4, index.GetIncidentEdges("a").TotalCount);
        Equal(3, index.GetIncidentEdges("a", kind: StudioGraphEdgeKind.Data).TotalCount);
        Equal("d2", index.GetIncidentEdges("a", 1, 1, StudioGraphEdgeKind.Data).Items[0].Id);
        Equal(4, index.GetCrossEdges("a").TotalCount); // clock is also a non-containment cross edge
        Equal(1, index.GetIncidentEdges("b", kind: StudioGraphEdgeKind.Data).Items.Count(
            e => e.Id == "loop"));
        Equal(0, index.GetIncidentEdges("b", kind: StudioGraphEdgeKind.Clock).Items.Length);
        Equal(string.Join("|", index.GetIncidentEdges("a").Items.Select(e => e.Id)),
            string.Join("|", reversed.GetIncidentEdges("a").Items.Select(e => e.Id)));
        Equal(string.Join("|", index.GetChildren("root").Items.Select(n => n.Id)),
            string.Join("|", reversed.GetChildren("root").Items.Select(n => n.Id)));
        Equal(StudioGraphEdgeKind.Clock, index.GetIncidentEdges("root",
            kind: StudioGraphEdgeKind.Clock).Items[0].Kind);
        Equal(StudioGraphEdgeKind.Reset, index.GetIncidentEdges("root",
            kind: StudioGraphEdgeKind.Reset).Items[0].Kind);
    }

    private static void Benchmark(int count)
    {
        var snapshot = Synthetic(count);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var heapBefore = GC.GetTotalMemory(true);
        var watch = Stopwatch.StartNew();
        var index = GraphNavigationIndex.Create(snapshot);
        var buildElapsed = watch.ElapsedMilliseconds;
        var collapsed = GraphTreeProjection.Create(index);
        Equal(1, collapsed.VisibleCount);
        var expanded = collapsed.SetExpanded("root", true);
        Equal(count, expanded.VisibleCount);
        var window = expanded.GetWindow(count - Math.Min(32, count), Math.Min(32, count));
        Equal(Math.Min(32, count), window.Items.Length);
        Equal(count - Math.Min(32, count), window.Offset);
        Equal(count - 1, index.GetChildren("root", 0, 1).TotalCount);
        Assert(index.GetChildren("root", count - 2, 1).Items.Length == 1);
        Assert(window.Items.All(item => item.Node.Id.Length > 0));
        watch.Stop();
        var heapAfter = GC.GetTotalMemory(false);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Console.WriteLine($"BENCH synthetic nodes={count} edges={count - 1} " +
            $"build_ms={buildElapsed} full_ms={watch.ElapsedMilliseconds} " +
            $"heap_delta_bytes={heapAfter - heapBefore} allocated_thread_bytes={allocated} " +
            $"visible={expanded.VisibleCount} materialized_rows={window.Items.Length}. " +
            "Machine-specific measurement; no guaranteed latency/memory budget.");
    }

    private static StudioGraphSnapshot Synthetic(int count)
    {
        var nodes = new StudioGraphNode[count];
        var edges = new StudioGraphEdge[Math.Max(0, count - 1)];
        nodes[0] = Node("root", StudioGraphNodeKind.Module);
        for (var i = 1; i < count; i++)
        {
            var id = $"n{i:D6}";
            nodes[i] = Node(id, StudioGraphNodeKind.Operation, "root");
            edges[i - 1] = Edge($"e{i:D6}", "root", id,
                (i % 3) switch
                {
                    0 => StudioGraphEdgeKind.Clock,
                    1 => StudioGraphEdgeKind.Reset,
                    _ => StudioGraphEdgeKind.Data
                });
        }
        return Graph(nodes, edges);
    }

    private static StudioGraphNode Node(string id, StudioGraphNodeKind kind,
        string? owner = null, string? label = null) =>
        new(id, label ?? id, kind, owner);

    private static StudioGraphEdge Edge(string id, string from, string to,
        StudioGraphEdgeKind kind, string? label = null) =>
        new(id, from, to, kind, label);

    private static StudioGraphSnapshot Graph(
        IReadOnlyList<StudioGraphNode> nodes,
        IReadOnlyList<StudioGraphEdge>? edges = null,
        string snapshotId = "synthetic-s08", string top = "root",
        string schema = StudioContractVersions.Graph,
        StudioDocumentTrust trust = StudioDocumentTrust.Untrusted) =>
        new(schema, snapshotId, top, "Synthetic - unqualified",
            nodes, edges ?? Array.Empty<StudioGraphEdge>(),
            Trust: trust, Notice: "Synthetic structural graph only; NOT RUN for hardware proof.");

    private static void Assert(bool condition)
    {
        if (!condition) throw new Exception("Assertion failed.");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected '{expected}', got '{actual}'.");
    }

    private static void ExpectThrows<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new Exception("Expected " + typeof(TException).Name + ".");
    }

    // Ensures 500k input capacity is checked by count before touching untrusted entries.
    private sealed class CountOnlyList<T>(int count) : IReadOnlyList<T>
    {
        public int Count => count;
        public T this[int index] => throw new Exception("Capacity guard enumerated entries.");
        public IEnumerator<T> GetEnumerator() =>
            throw new Exception("Capacity guard enumerated entries.");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CancelOnReadList<T>(
        IReadOnlyList<T> items, CancellationTokenSource source, int trigger)
        : IReadOnlyList<T>
    {
        public int Count => items.Count;
        public T this[int index]
        {
            get
            {
                if (index == trigger) source.Cancel();
                return items[index];
            }
        }
        public IEnumerator<T> GetEnumerator() => items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
