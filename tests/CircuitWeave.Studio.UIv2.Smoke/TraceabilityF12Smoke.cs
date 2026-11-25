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
        StudioWorkspaceSession absentEndpoint = session with
        {
            SourceMap = map with { Mappings = [mapping,
                mapping with { GraphNodeId = "node-2", HwirNodeId = "node-2" }] }
        };
        check(admitted is { Line: 12 } &&
            admitted.SourceMapSha256 == good && admitted.GraphSha256 == good &&
            ExactSourceTargets.Resolve(session with
            {
                SourceMap = map with { Mappings = [mapping, mapping] }
            }, "node-1", 7, false) is null &&
            ExactSourceTargets.Resolve(absentEndpoint, "node-1", 7, false) is not null &&
            ExactSourceTargets.Resolve(absentEndpoint, "node-2", 7, false) is null,
            "UXV2-TRACE duplicate mapped node identity and absent graph endpoint fail independently (TEST ONLY)");

        string graphNodeId = "hwir:module-1:node-1";
        StudioImportedSourceMapping prefixedHint = mapping with
        { GraphNodeId = graphNodeId, HwirNodeId = "module-1:node-1" };
        StudioWorkspaceSession producerHintSession = session with
        {
            Graph = graph with { Nodes = [graph.Nodes[0],
                new StudioGraphNode(graphNodeId, "producer-mapped node",
                    StudioGraphNodeKind.Operation, Source: location)] },
            SourceMap = map with { Mappings = [prefixedHint] }
        };
        StudioWorkspaceSession wrongHintSession = producerHintSession with
        {
            SourceMap = map with { Mappings =
                [prefixedHint with { HwirNodeId = "module-1:other-node" }] }
        };
        StudioWorkspaceSession missingHintSession = producerHintSession with
        {
            SourceMap = map with { Mappings = [prefixedHint with { HwirNodeId = null }] }
        };
        check(ExactSourceTargets.Resolve(producerHintSession, graphNodeId, 7, false) is not null &&
              ExactSourceTargets.Resolve(wrongHintSession, graphNodeId, 7, false) is null &&
              TraceabilityProjector.Build(producerHintSession, 7, false).Rows.Single(row =>
                  row.GraphNodeId == graphNodeId).Status ==
                  TraceRelationStatus.ExactPublished &&
              TraceabilityProjector.Build(missingHintSession, 7, false).Rows.Single(row =>
                  row.GraphNodeId == graphNodeId).Status == TraceRelationStatus.ExactPublished &&
              TraceabilityProjector.Build(wrongHintSession, 7, false) is { } conflictingHint &&
              conflictingHint.Rows.Single(row => row.GraphNodeId == graphNodeId).Status ==
                  TraceRelationStatus.Unmapped &&
              conflictingHint.Exact(graphNodeId) is null &&
              conflictingHint.Rows.Single(row => row.GraphNodeId == graphNodeId).Reason
                  .Contains("HWIR endpoint conflicts", StringComparison.Ordinal),
            "UXV2-TRACE source-to-HWIR projection requires a matching optional endpoint hint and leaves conflicts Unmapped");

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

        StudioArtifactReference collidingMapId = new("source-map",
            StudioArtifactKind.VerificationReport, "other-report.json", wrong, 200);
        StudioArtifactInspection inspectedCollision = new(collidingMapId,
            "TEST-ONLY/collision", wrong, true, 200);
        check(ExactSourceTargets.Resolve(session with
            {
                Artifacts = [inspectedMap, inspectedGraph, inspectedCollision]
            }, "node-1", 7, false) is null &&
            ExactSourceTargets.Resolve(session with
            {
                Project = manifest with { Artifacts = [mapReference, graphReference, collidingMapId] }
            }, "node-1", 7, false) is null,
            "UXV2-TRACE same SourceMap ID under another artifact kind blocks exact F12 navigation (TEST ONLY)");

        StudioArtifactReference collidingGraphId = new("graph",
            StudioArtifactKind.VerificationReport, "other-graph-report.json", wrong, 201);
        StudioArtifactInspection inspectedGraphCollision = new(collidingGraphId,
            "TEST-ONLY/graph-collision", wrong, true, 201);
        check(ExactSourceTargets.Resolve(session with
            {
                Artifacts = [inspectedMap, inspectedGraph, inspectedGraphCollision]
            }, "node-1", 7, false) is null &&
            ExactSourceTargets.Resolve(session with
            {
                Project = manifest with { Artifacts = [mapReference, graphReference, collidingGraphId] }
            }, "node-1", 7, false) is null,
            "UXV2-TRACE same graph ID under another artifact kind blocks exact F12 navigation (TEST ONLY)");
        var original = TraceabilityProjector.Build(session, 7, false);
        var fanoutSession = session with
        {
            Graph = graph with { Nodes = [..graph.Nodes,
                new StudioGraphNode("node-2", "Unit.Method derived node",
                    StudioGraphNodeKind.Operation, Source: location)] },
            SourceMap = map with { Mappings = [mapping,
                mapping with { GraphNodeId = "node-2", HwirNodeId = "node-2" }] }
        };
        var fanout = TraceabilityProjector.Build(fanoutSession, 8, false);
        var exactRows = TraceabilityProjector.Filter(original, "unit.cs", TraceRelationStatus.ExactPublished);
        var fanoutRows = TraceabilityProjector.Filter(fanout, "unit.cs", TraceRelationStatus.ExactPublished);
        check(exactRows.Count == 1 && fanoutRows.Count == 2 &&
            fanoutRows.Select(row => row.GraphNodeId).Distinct(StringComparer.Ordinal).Count() == 2 &&
            ExactSourceTargets.Resolve(fanoutSession, "node-1", 8, false) is not null &&
            ExactSourceTargets.Resolve(fanoutSession, "node-2", 8, false) is not null,
            "UXV2-TRACE repeated source spans retain distinct explicit graph-node endpoints");
        TraceRelationRow exactWithoutRtl = exactRows[0] with
        { Mapping = exactRows[0].Mapping! with { RtlSignal = null } };
        TraceRelationRow candidateRtlHint = exactRows[0] with
        { Mapping = exactRows[0].Mapping! with { RtlSignal = "candidate.signal" } };
        check(TraceabilityProjector.RtlRelation(exactRows[0]) == TraceRtlRelationStatus.Unmapped &&
              TraceabilityProjector.RtlRelation(exactWithoutRtl) == TraceRtlRelationStatus.Unmapped &&
              TraceabilityProjector.RtlRelation(candidateRtlHint) == TraceRtlRelationStatus.Unmapped &&
              TraceabilityProjector.CandidateRtlSignalHint(candidateRtlHint) == "candidate.signal" &&
              TraceabilityProjector.CandidateRtlSignalHint(
                  candidateRtlHint with { Status = TraceRelationStatus.Ambiguous }) is null &&
              fanoutRows.All(row => TraceabilityProjector.RtlRelation(row) == TraceRtlRelationStatus.Unmapped) &&
              TraceabilityProjector.RtlRelation(exactRows[0] with
                  { Status = TraceRelationStatus.Ambiguous }) == TraceRtlRelationStatus.Ambiguous &&
              TraceabilityProjector.RtlRelation(exactRows[0] with
                  { Status = TraceRelationStatus.NotAvailable }) == TraceRtlRelationStatus.NotAvailable &&
              TraceabilityProjector.SourceArtifactRelation(exactRows[0]) ==
                  TraceSourceArtifactStatus.Unmapped &&
              TraceabilityProjector.SourceArtifactRelation(
                  exactRows[0] with { Status = TraceRelationStatus.Ambiguous }) ==
                  TraceSourceArtifactStatus.Ambiguous &&
              TraceabilityProjector.SourceArtifactRelation(exactRows[0] with
                  { Status = TraceRelationStatus.NotAvailable }) == TraceSourceArtifactStatus.NotAvailable,
            "UXV2-TRACE requires exact source/RTL artifact bindings; opaque digests and signal names remain unmapped");
        var clicked = exactRows.Single();
        check(TraceabilityProjector.ResolveSelection(original, exactRows, clicked, null) == clicked &&
            fanoutRows[0].Key == clicked.Key &&
            TraceabilityProjector.ResolveSelection(fanout, fanoutRows, clicked, null) is null &&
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
