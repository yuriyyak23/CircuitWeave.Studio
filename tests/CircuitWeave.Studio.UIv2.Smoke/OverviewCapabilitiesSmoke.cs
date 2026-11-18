using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;

// Synthetic, TEST-ONLY fixtures; never hardware evidence.
internal static class OverviewCapabilitiesSmoke
{
    public static int Run()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            count++;
            if (!ok) throw new InvalidOperationException("UXV2 P0 smoke: " + name);
        }

        var empty = StageOverviewProjector.Build(null, false, 0);
        Check(empty.Count == 8 && empty.All(x =>
            x.Artifact == OverviewArtifactState.NoProject &&
            x.Execution == OverviewExecutionState.Unknown &&
            x.Evidence == OverviewEvidenceState.Unknown &&
            x.Tool == OverviewToolState.NotInspected),
            "all empty facets are unknown/no-project");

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

        StageOverviewRow Row(StudioWorkspaceSession value, long revision = 5, bool stale = false) =>
            StageOverviewProjector.Build(value, stale, revision)
                .Single(x => x.Stage.Id == StageId.Hwir);

        var admitted = Row(session);
        Check(admitted.Artifact == OverviewArtifactState.Inspected &&
            admitted.ObservedItems == 1 &&
            admitted.ArtifactSummary.Contains("graph nodes", StringComparison.Ordinal),
            "unique HWIR SHA/length and top module reveal one graph node");
        Check(admitted.Evidence == OverviewEvidenceState.Unknown &&
            admitted.Execution == OverviewExecutionState.Unknown &&
            admitted.Tool == OverviewToolState.NotInspected,
            "graph integrity does not imply proof, execution or tool approval");

        Check(Row(session with { Artifacts = [] }).Artifact == OverviewArtifactState.Absent,
            "unbound graph DTO is not advertised as admitted HWIR");
        Check(Row(session with { Artifacts = [inspected with { ActualSha256 = wrongSha }] })
                .Artifact == OverviewArtifactState.Absent,
            "wrong SHA fails closed");
        Check(Row(session with { Artifacts = [inspected with { ActualSize = 127 }] })
                .Artifact == OverviewArtifactState.Absent,
            "wrong byte length fails closed");
        Check(Row(session with { Artifacts = [inspected, inspected] })
                .Artifact == OverviewArtifactState.Absent,
            "duplicate identity fails closed");
        Check(Row(session with { Graph = graph with { TopModuleId = "missing" } })
                .Artifact == OverviewArtifactState.Absent,
            "invalid or missing top module fails closed");
        Check(Row(session with { Artifacts = [inspected with { ActualSize = 0 }] })
                .Artifact == OverviewArtifactState.Absent,
            "zero-length graph is never an accepted artifact");

        var staleRow = Row(session, stale: true);
        Check(staleRow.Artifact == OverviewArtifactState.Stale &&
            staleRow.ObservedItems == 0 &&
            staleRow.Evidence == OverviewEvidenceState.Unknown &&
            staleRow.NextAction.Contains("Revalidate", StringComparison.Ordinal),
            "stale graph cannot preserve current inspection/qualified status");

        var all = StageOverviewProjector.Build(session, false, 5);
        Check(all.Count == 8 && all.Count(x => x.Artifact == OverviewArtifactState.Inspected) == 1,
            "only exact admitted HWIR is present; no phantom pipeline progress");
        Check(all.All(x => x.Execution == OverviewExecutionState.Unknown &&
            x.Tool == OverviewToolState.NotInspected &&
            x.Evidence != OverviewEvidenceState.Unqualified),
            "unrelated stages cannot inherit HWIR trust");
        Check(all.Single(x => x.Stage.Id == StageId.Physical).Artifact ==
            OverviewArtifactState.NotAssessed,
            "missing independent physical adapter is not signoff or asserted absence");
        var readyGuide = admitted.Guide;
        Check(readyGuide is { CanOpen: true } && staleRow.Guide is { CanOpen: false } &&
            empty.Where(x => x.Guide is not null).All(x => x.Guide is { CanOpen: false }) &&
            Row(session with { Artifacts = [inspected with { ActualSha256 = wrongSha }] })
                .Guide is { CanOpen: false },
            "guided graph task requires the current exact admitted graph");

        var fst = new StudioArtifactReference("fst", StudioArtifactKind.FstWaveform,
            "fixture.fst", sha, 128);
        var fstSession = session with
        {
            Artifacts = [inspected, new StudioArtifactInspection(fst, "TEST-ONLY/fixture.fst", sha, true, 128)]
        };
        var simulation = StageOverviewProjector.Build(fstSession, false, 5)
            .Single(x => x.Stage.Id == StageId.Simulation);
        Check(simulation.Artifact == OverviewArtifactState.Inspected &&
            simulation.Guide is { CanOpen: false },
            "FST presence cannot enable the built-in VCD guided task");

        var rtl = new StudioArtifactReference("rtl", StudioArtifactKind.SystemVerilog,
            "fixture.sv", sha, 128);
        var report = new StudioArtifactReference("report", StudioArtifactKind.VerificationReport,
            "fixture.report.json", sha, 128);
        var reviewable = session with
        {
            Project = project with { Artifacts = [artifact, rtl, report] },
            Artifacts = [inspected,
                new StudioArtifactInspection(rtl, "TEST-ONLY/fixture.sv", sha, true, 128),
                new StudioArtifactInspection(report, "TEST-ONLY/fixture.report.json", wrongSha, true, 128)]
        };
        var review = StageOverviewProjector.Build(reviewable, false, 5);
        Check(review.Single(x => x.Stage.Id == StageId.Rtl).Guide is { CanOpen: true } &&
            review.Single(x => x.Stage.Id == StageId.Verification).Guide is { CanOpen: false },
            "review actions distinguish exact RTL from wrong-SHA report metadata");
        var physical = review.Single(x => x.Stage.Id == StageId.Physical);
        Check(physical.Guide is { CanOpen: true } &&
            physical.Artifact == OverviewArtifactState.NotAssessed &&
            physical.Evidence == OverviewEvidenceState.Unknown &&
            StageOverviewProjector.Build(reviewable, true, 5)
                .Where(x => x.Guide is not null).All(x => !x.Guide!.CanOpen),
            "physical prerequisites need a current publication and do not assert report admission");

        // This existing smoke entry point remains the sole Program.cs hook;
        // PR #30 can append its own S03 hook without an adjacent-file conflict.
        count += DocumentNavigationSmoke.Run();
        return count;
    }
}
