using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;

internal static class OverviewCapabilitiesSmoke
{
    // All sessions in this file are synthetic TEST-ONLY DTOs, never hardware proof.
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition)
                throw new InvalidOperationException("UXV2-BASE smoke: " + name);
        }

        var empty = StageOverviewProjection.Capture(null, 0, false);
        Check(empty.Count == 8, "eight stage facets");
        Check(empty.All(s => s.Artifact == OverviewArtifactFacet.NoProject &&
            s.Execution == OverviewExecutionFacet.Unknown &&
            s.Evidence == OverviewEvidenceFacet.Unknown &&
            s.Tool == OverviewToolFacet.NotInspected && !s.Stale),
            "no project never acquires proof or tool readiness");

        const string sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string wrongSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture", "top",
            "TEST-ONLY", [new StudioGraphNode("top", "Top", StudioGraphNodeKind.Module)],
            [], Trust: StudioDocumentTrust.StructuralOnly);
        var artifact = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr,
            "fixture.hwir.json", sha, 128);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "fixture",
            "TEST-ONLY publication", [artifact], "hwir");
        var inspected = new StudioArtifactInspection(artifact, "TEST-ONLY/fixture.hwir.json",
            sha, true, 128);
        var session = new StudioWorkspaceSession("TEST-ONLY/studio.project.json",
            project, graph, [inspected], null, null, null, null, []);

        var present = StageOverviewProjection.For(StageId.Hwir, session, 5, false);
        Check(present.Artifact == OverviewArtifactFacet.Present &&
            present.PublishedItems == 1 &&
            present.ArtifactLabel.Contains("graph nodes", StringComparison.Ordinal),
            "exact HWIR artifact makes observed graph content available");
        Check(present.Evidence == OverviewEvidenceFacet.Unqualified &&
            present.Execution == OverviewExecutionFacet.Unknown &&
            present.Tool == OverviewToolFacet.NotInspected,
            "graph content never completes or verifies a stage");

        Check(StageOverviewProjection.For(StageId.Hwir,
            session with { Artifacts = [] }, 5, false).Artifact == OverviewArtifactFacet.Absent,
            "graph without inspected publication artifact is absent");
        Check(StageOverviewProjection.For(StageId.Hwir,
            session with { Artifacts = [inspected with { ActualSha256 = wrongSha }] },
            5, false).Artifact == OverviewArtifactFacet.Absent, "wrong SHA rejects graph");
        Check(StageOverviewProjection.For(StageId.Hwir,
            session with { Artifacts = [inspected with { ActualSize = 127 }] },
            5, false).Artifact == OverviewArtifactFacet.Absent, "wrong size rejects graph");
        Check(StageOverviewProjection.For(StageId.Hwir,
            session with { Artifacts = [inspected, inspected] },
            5, false).Artifact == OverviewArtifactFacet.Absent, "duplicate IDs are not admitted");
        Check(StageOverviewProjection.For(StageId.Hwir,
            session with { Graph = graph with { TopModuleId = "missing" } },
            5, false).Artifact == OverviewArtifactFacet.Absent, "invalid top graph not present");
        var stale = StageOverviewProjection.For(StageId.Hwir, session, 5, true);
        Check(stale.Stale && stale.Evidence != OverviewEvidenceFacet.Qualified,
            "stale snapshot does not upgrade independent proof");
        Check(StageOverviewProjection.For(StageId.Sources, session, 5, false).Artifact ==
            OverviewArtifactFacet.Absent, "no source inventory is absent");
        Check(StageOverviewProjection.For(StageId.Physical, session, 5, false).Artifact ==
            OverviewArtifactFacet.Unsupported, "no physical report host is not a signoff");
        var all = StageOverviewProjection.Capture(session, 5, false);
        Check(all.All(x => x.Execution != OverviewExecutionFacet.Completed &&
            x.Evidence != OverviewEvidenceFacet.Qualified &&
            x.Tool != OverviewToolFacet.Ready), "no implicit progress or verified badges");
        Check(all.Count(x => x.Artifact == OverviewArtifactFacet.Present) == 1,
            "counts present workspaces, never pipeline stages passed");
        return checks;
    }
}
