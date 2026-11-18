using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Traceability;

/// <summary>Trace table and F12 identity checks; fixture metadata is synthetic TEST ONLY.</summary>
internal static class TraceabilityF12Smoke
{
    public static void Run(Action<bool, string> check)
    {
        string good = new('a', 64);
        string wrong = new('b', 64);
        var location = new StudioSourceLocation("test-repo", "test-commit",
            "src/Unit.cs", 12, 5, "Unit.Method");
        var mapping = new StudioImportedSourceMapping("node-1", location,
            "TestAssembly", good, "candidate", "node-1", "maybe_rtl");
        var map = new StudioImportedSourceMap(StudioContractVersions.SourceMap,
            "test-project", "partial", [mapping]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "test-project", "top", "TEST ONLY",
            [new StudioGraphNode("top", "top", StudioGraphNodeKind.Module),
             new StudioGraphNode("node-1", "Unit.Method", StudioGraphNodeKind.Operation,
                Source: location)], []);
        var mapReference = new StudioArtifactReference("source-map",
            StudioArtifactKind.SourceMap, "source-map.json", good, 100);
        var graphReference = new StudioArtifactReference("graph",
            StudioArtifactKind.HardwareIr, "graph.json", good, 120);
        var manifest = new StudioProjectManifest(StudioContractVersions.Project,
            "test-project", "TEST ONLY", [mapReference, graphReference],
            DefaultGraphArtifactId: "graph");
        var inspectedMap = new StudioArtifactInspection(mapReference, "TEST-ONLY/map",
            good, true, 100);
        var inspectedGraph = new StudioArtifactInspection(graphReference, "TEST-ONLY/graph",
            good, true, 120);
        var session = new StudioWorkspaceSession("TEST-ONLY/studio.project.json",
            manifest, graph, [inspectedMap, inspectedGraph], map,
            null, null, null, []);

        ExactSourceTarget? admitted = ExactSourceTargets.Resolve(session, "node-1", 7, false);
        check(admitted is { Line: 12 } &&
            admitted.SourceMapSha256 == good && admitted.GraphSha256 == good &&
            ExactSourceTargets.Resolve(session with
            {
                SourceMap = map with { Mappings = [mapping, mapping] }
            }, "node-1", 7, false) is null &&
            ExactSourceTargets.Resolve(session with
            {
                SourceMap = map with { Mappings = [mapping, mapping with { GraphNodeId = "node-2" }] }
            }, "node-1", 7, false) is null,
            "UXV2-TRACE unique node AND location required for F12 (TEST ONLY)");

        check(ExactSourceTargets.Resolve(session with
            {
                Artifacts = [inspectedMap with { ActualSha256 = wrong }, inspectedGraph]
            }, "node-1", 7, false) is null &&
            ExactSourceTargets.Resolve(session with
            {
                Artifacts = [inspectedMap, inspectedGraph with { ActualSha256 = wrong }]
            }, "node-1", 7, false) is null &&
            ExactSourceTargets.Resolve(session with
            {
                Project = manifest with { Artifacts = [mapReference, mapReference, graphReference] }
            }, "node-1", 7, false) is null &&
            admitted is not null && !admitted.IsCurrent(session, 8, false) &&
            !admitted.IsCurrent(session, 7, true),
            "UXV2-TRACE mismatched digest, duplicate manifest and stale revision block F12 (TEST ONLY)");
        var original = TraceabilityProjector.Build(session, 7, false);
        var duplicate = TraceabilityProjector.Build(session with
        {
            SourceMap = map with { Mappings = [mapping, mapping with { GraphNodeId = "node-2" }] }
        }, 8, false);
        var exactRows = TraceabilityProjector.Filter(original, "unit.cs", TraceRelationStatus.ExactPublished);
        var ambiguousRows = TraceabilityProjector.Filter(duplicate, "unit.cs", TraceRelationStatus.Ambiguous);
        check(exactRows.Count == 1 && ambiguousRows.Count == 2 &&
            TraceabilityProjector.Filter(duplicate, "unit.cs", TraceRelationStatus.ExactPublished).Count == 0,
            "UXV2-TRACE text and status filters expose duplicate locations as ambiguous");
        var clicked = exactRows.Single();
        check(TraceabilityProjector.ResolveSelection(original, exactRows, clicked, null) == clicked &&
            ambiguousRows[0].Key == clicked.Key &&
            TraceabilityProjector.ResolveSelection(duplicate, ambiguousRows, clicked, null) is null &&
            TraceabilityProjector.ResolveSelection(original, [], null, "node-1") is null,
            "UXV2-TRACE old row keys and filtered-out definitions cannot select a row");

        var duplicateGraph = TraceabilityProjector.Build(session with
        {
            Graph = graph with { Nodes = [..graph.Nodes, graph.Nodes[0], graph.Nodes[1]] }
        }, 9, false);
        check(duplicateGraph.Exact("node-1") is null &&
            duplicateGraph.Rows.Count(row => row.GraphNodeId == "top" &&
                row.Status == TraceRelationStatus.Ambiguous) == 2 &&
            duplicateGraph.Rows.Single(row => row.GraphNodeId == "node-1").Status ==
                TraceRelationStatus.Ambiguous,
            "UXV2-TRACE mapped and graph-only rows expose duplicate node IDs");

        var beyondPreview = TraceabilityProjector.Build(session with
        {
            SourceMap = map with
            {
                Mappings = [mapping, ..Enumerable.Range(0, TraceabilityProjector.MaxProjectedRows - 1)
                    .Select(i => mapping with
                    {
                        GraphNodeId = "hidden-" + i,
                        Source = location with { Line = 100 + i }
                    }), mapping]
            }
        }, 10, false);
        check(beyondPreview.Truncated && beyondPreview.Rows.Count == TraceabilityProjector.MaxProjectedRows &&
            beyondPreview.TotalRows == TraceabilityProjector.MaxProjectedRows + 2 &&
            beyondPreview.Rows[0].Status == TraceRelationStatus.Ambiguous &&
            beyondPreview.Exact("node-1") is null,
            "UXV2-TRACE a duplicate beyond the preview cap still blocks exact navigation");
    }
}
