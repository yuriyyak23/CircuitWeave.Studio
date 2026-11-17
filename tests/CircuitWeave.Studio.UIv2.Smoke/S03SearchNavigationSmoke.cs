using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.WinUI.Components;

// UIv2 S03 Stage IV: synthetic ID-only search/fan-in fixtures, NOT real HW evidence.
internal static class S03SearchNavigationSmoke
{
    public static int Run()
    {
        int assertions = 0;
        void Check(bool ok, string description)
        {
            assertions++;
            if (!ok) throw new InvalidOperationException(
                "S03 TEST-ONLY search navigation: " + description);
        }

        const string commonName = "same visible label";
        List<StudioGraphNode> nodes =
        [
            new("module:top", "Top", StudioGraphNodeKind.Module)
        ];
        List<StudioGraphEdge> edges = [];
        for (int i = 0; i < 10_000; i++)
        {
            nodes.Add(new("id:" + i.ToString("D5"), commonName,
                StudioGraphNodeKind.Operation, "top", "32"));
            if (i > 0)
                edges.Add(new("edge:" + i.ToString("D5"),
                    "id:" + (i - 1).ToString("D5"),
                    "id:" + i.ToString("D5"), StudioGraphEdgeKind.Data));
        }
        // An ambiguous duplicate ID must not appear in unique-ID search.
        nodes.Add(new("duplicated", "DUPLICATE MARKER", StudioGraphNodeKind.Operation, "top"));
        nodes.Add(new("duplicated", "DUPLICATE MARKER", StudioGraphNodeKind.Operation, "top"));
        edges.Add(new("edge:ambiguous", "duplicated", "id:00001", StudioGraphEdgeKind.Data));

        var snapshot = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/search-A", "module:top", "S03 test only",
            nodes, edges, Trust: StudioDocumentTrust.StructuralOnly);
        var index = HwirGraphProjection.Index.Create(snapshot);

        var exact = index.FindMatch("id:09999");
        Check(exact.Node?.Id == "id:09999" && exact.ExactId &&
            exact.Position == 1 && exact.Count == 1 && !exact.Wrapped,
            "case-sensitive exact published ID wins over repeated names");

        var first = index.FindMatch("same VISIBLE label");
        Check(first.Node?.Id == "id:00000" && first.Position == 1 &&
            first.Count == 10_000 && !first.ExactId && !first.Wrapped,
            "case-insensitive name query uses stable ID order and full count");

        var next = index.FindMatch("same visible label", first.Node?.Id);
        Check(next.Node?.Id == "id:00001" && next.Position == 2 &&
            next.Count == 10_000, "next match moves by exact ID, not label");

        var last = index.FindMatch(commonName, reverse: true);
        Check(last.Node?.Id == "id:09999" && last.Position == 10_000 &&
            !last.Wrapped, "first Previous starts from last match");

        var reverse = index.FindMatch(commonName, last.Node?.Id, reverse: true);
        Check(reverse.Node?.Id == "id:09998" && reverse.Position == 9_999,
            "previous match traverses stable reverse ID order");

        var wrappedForward = index.FindMatch(commonName, last.Node?.Id);
        var wrappedReverse = index.FindMatch(commonName, first.Node?.Id, reverse: true);
        Check(wrappedForward.Node?.Id == first.Node?.Id &&
            wrappedForward.Position == 1 && wrappedForward.Wrapped &&
            wrappedReverse.Node?.Id == last.Node?.Id &&
            wrappedReverse.Position == 10_000 && wrappedReverse.Wrapped,
            "next/previous wrap explicitly and only to real published IDs");

        var lostCursor = index.FindMatch(commonName, "a:missing-ID");
        Check(lostCursor.Node?.Id == "id:00000" && !lostCursor.Wrapped,
            "missing cursor respects ordinal positioning without aliasing names");

        Check(index.FindMatch("DUPLICATE MARKER").Node is null &&
            index.Find("duplicated") is null && index.IssueCount == 1,
            "ambiguous duplicate ID quarantined, including its attached wire");

        var empty = index.FindMatch("nonexistent SEARCH term");
        var blank = index.FindMatch("  ");
        Check(empty.Node is null && empty.Count == 0 && empty.Position == 0 &&
            blank.Node is null && blank.Count == 0,
            "unknown or empty query returns no false-positive selection");

        var byKind = index.FindMatch("Operation");
        Check(byKind.Count == 10_000 && byKind.Node?.Kind == StudioGraphNodeKind.Operation,
            "published node kind is searchable without constructing 10k native controls");

        // Project B has the SAME DISPLAY NAME but no IDs from A.
        var bGraph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/search-B", "module:B", "S03 B",
            [
                new("module:B", "Top", StudioGraphNodeKind.Module),
                new("B:only", commonName, StudioGraphNodeKind.Operation, "B")
            ], []);
        var indexB = HwirGraphProjection.Index.Create(bGraph);
        var hitB = indexB.FindMatch(commonName, first.Node?.Id);
        Check(hitB.Node?.Id == "B:only" && hitB.Count == 1 &&
            indexB.Find(first.Node?.Id) is null &&
            indexB.SnapshotId != index.SnapshotId,
            "snapshot B does not resolve snapshot A ID despite equal display name");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            index.FindMatch(commonName, cancellationToken: cancelled.Token);
            Check(false, "cancelled search must fail closed");
        }
        catch (OperationCanceledException)
        {
            Check(true, "cancelled search throws before any result is emitted");
        }

        // A selected node with >56 published fan-in links must remain in the
        // FIRST bounded focus window; never substitute one of its neighbours.
        List<StudioGraphNode> fanNodes =
        [
            new("module:top", "top", StudioGraphNodeKind.Module),
            new("z:selected", "selected", StudioGraphNodeKind.Operation, "top")
        ];
        List<StudioGraphEdge> fanEdges = [];
        for (int i = 0; i < 70; i++)
        {
            string id = "a:" + i.ToString("D3");
            fanNodes.Add(new(id, commonName, StudioGraphNodeKind.InputPort, "top"));
            fanEdges.Add(new("fan:" + i.ToString("D3"), id, "z:selected",
                StudioGraphEdgeKind.Data));
        }
        var fanGraph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "TEST-ONLY/fan", "module:top", "fan-in",
            fanNodes, fanEdges);
        var fanIndex = HwirGraphProjection.Index.Create(fanGraph);
        var slice = fanIndex.Project("z:selected", null,
            HwirGraphProjection.GroupBy.Module, new HashSet<string>(
                StringComparer.Ordinal), 1, true, false);
        Check(slice.MatchedNodes == 71 &&
            slice.Nodes.Count == HwirGraphProjection.MaxVisibleNodes &&
            slice.Nodes[0].Node.Id == "z:selected",
            "focus pins the exact selected node ahead of 70 incoming neighbours");
        Check(slice.Edges.All(e => slice.Nodes.Any(n => n.Node.Id == e.Edge.FromId) &&
            slice.Nodes.Any(n => n.Node.Id == e.Edge.ToId)) &&
            slice.Edges.Count <= HwirGraphProjection.MaxVisibleEdges,
            "fan-in focus draws no edge with an off-window endpoint");

        Console.WriteLine("S03 TEST-ONLY search/navigation checks: " + assertions +
            "; native Windows/GUI/p95 remains NotRun.");
        return assertions;
    }
}
