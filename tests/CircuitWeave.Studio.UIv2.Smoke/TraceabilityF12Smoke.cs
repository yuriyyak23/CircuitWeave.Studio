using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Traceability;

/// <summary>Only F12 identity negatives; fixture metadata is synthetic TEST ONLY.</summary>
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
    }
}
