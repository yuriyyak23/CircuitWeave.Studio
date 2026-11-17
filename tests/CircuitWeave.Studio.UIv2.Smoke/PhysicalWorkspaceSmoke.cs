using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;

// All fixtures here are TEST-ONLY synthetic session records; no hardware execution or proof.
internal static class PhysicalWorkspaceSmoke
{
    private static readonly string DigestA = new('a', 64);
    private static readonly string DigestB = new('b', 64);

    internal static void Run(Action<bool, string> check)
    {
        var noProject = PhysicalWorkspaceProjection.Build(null, false);
        check(!noProject.HasProject && noProject.Prerequisites.Count == 5, "S08 no project");
        check(!noProject.CanDisplayMetrics && !noProject.CanClaimSignoff,
            "S08 no project cannot claim signoff or metrics");

        var empty = PhysicalWorkspaceProjection.Build(Session(), false);
        check(empty.Prerequisites[0].State == PhysicalPrerequisiteState.Absent,
            "S08 no netlist is absent");
        check(empty.Prerequisites[1].State == PhysicalPrerequisiteState.Unknown &&
              empty.Prerequisites[2].State == PhysicalPrerequisiteState.Unknown,
            "S08 missing SDC/libraries cannot be zero or qualified");
        check(empty.Prerequisites[3].State == PhysicalPrerequisiteState.NotSupported &&
              empty.TotalReportCandidates == 0 && !empty.HasAdmittedPhysicalReport,
            "S08 no schema remains NoAdapter");
        check(empty.ExecutionState.StartsWith("Unknown", StringComparison.Ordinal) &&
              empty.ToolState.StartsWith("NotInspected", StringComparison.Ordinal),
            "S08 execution is distinct from tool capability");

        var netlist = Artifact("yosys", StudioArtifactKind.YosysNetlist);
        var withNetlist = Session(netlist);
        var yosysOnly = PhysicalWorkspaceProjection.Build(withNetlist, false);
        check(yosysOnly.Prerequisites[0].State == PhysicalPrerequisiteState.Inspected,
            "S08 netlist bytes only inspected");
        check(yosysOnly.Prerequisites[3].State == PhysicalPrerequisiteState.NotSupported &&
              !yosysOnly.HasAdmittedPhysicalReport && !yosysOnly.CanClaimSignoff,
            "S08 Yosys netlist cannot complete physical stage");
        check(StageAvailabilityProjector.For(StageId.Physical, withNetlist).Artifacts == 0,
            "S08 stage availability remains 0");

        var report = Artifact("r1", StudioArtifactKind.VerificationReport,
            "opensta/wns-tns-text/v1");
        var candidate = PhysicalWorkspaceProjection.Build(Session(netlist, report), false);
        check(candidate.TotalReportCandidates == 1 &&
              candidate.ReportCandidates[0].Inspection.Contains("NoAdapter", StringComparison.Ordinal),
            "S08 inspected format hint is not admitted report");
        check(!candidate.CanCompareReports && !candidate.CanDisplayMetrics &&
              !candidate.CanClaimSignoff,
            "S08 units/corner/SDC/target missing disable comparison, PPA and signoff");
        check(candidate.Prerequisites[4].State == PhysicalPrerequisiteState.NotSupported,
            "S08 signoff cannot be inferred from a generic verification report");

        var badSha = Artifact("wrong-sha", StudioArtifactKind.VerificationReport,
            "opensta/wns-tns-text/v1", observedSha: DigestB);
        var mismatch = PhysicalWorkspaceProjection.Build(Session(badSha), false);
        check(mismatch.ReportCandidates[0].Inspection.Contains("NotSupported", StringComparison.Ordinal),
            "S08 wrong report SHA rejected");
        var badSize = Artifact("wrong-size", StudioArtifactKind.VerificationReport,
            "openroad/placement-text/v1", observedBytes: 17);
        check(PhysicalWorkspaceProjection.Build(Session(badSize), false)
            .ReportCandidates[0].Inspection.Contains("NotSupported", StringComparison.Ordinal),
            "S08 wrong report byte length rejected");
        var missingPin = Artifact("missing-sha", StudioArtifactKind.VerificationReport,
            "nextpnr/fpga-text/v1", declaredSha: null, hasDeclaredDigest: false);
        check(PhysicalWorkspaceProjection.Build(Session(missingPin), false)
            .ReportCandidates[0].Inspection.Contains("NotSupported", StringComparison.Ordinal),
            "S08 missing pinned digest rejected");
        var wrongNetlist = Artifact("bad-netlist", StudioArtifactKind.YosysNetlist,
            observedSha: DigestB);
        check(PhysicalWorkspaceProjection.Build(Session(wrongNetlist), false)
            .Prerequisites[0].State == PhysicalPrerequisiteState.NotSupported,
            "S08 unsupported netlist integrity");

        var sameHash = Artifact("r2", StudioArtifactKind.VerificationReport,
            "opensta/wns-tns-text/v1");
        var ambiguous = PhysicalWorkspaceProjection.Build(Session(report, sameHash), false);
        check(ambiguous.ReportCandidates.All(r =>
            r.Inspection.Contains("ambiguous", StringComparison.Ordinal)),
            "S08 two physical IDs with same SHA are ambiguous");
        var duplicateId = PhysicalWorkspaceProjection.Build(Session(report, report), false);
        check(duplicateId.ReportCandidates.All(r =>
            r.Inspection.Contains("ambiguous", StringComparison.Ordinal)),
            "S08 duplicate report ID is ambiguous");

        var stale = PhysicalWorkspaceProjection.Build(Session(report), true);
        check(stale.Stale &&
              stale.Prerequisites.All(p => p.State == PhysicalPrerequisiteState.Stale) &&
              stale.ReportCandidates[0].Inspection.StartsWith("Stale", StringComparison.Ordinal) &&
              !stale.CanDisplayMetrics,
            "S08 stale snapshot suppresses all physical claims");
        check(!new PhysicalReportState("candidate", DigestA, true, true).CanDisplayPpa,
            "S08 legacy flags do not admit PPA");
        var misleadingNetlist = Artifact("netlist-report-mime",
            StudioArtifactKind.YosysNetlist, "opensta/wns-tns-text/v1");
        check(PhysicalWorkspaceProjection.Build(Session(misleadingNetlist), false)
            .TotalReportCandidates == 0,
            "S08 physical media type on wrong artifact kind cannot become report");
        var unrelated = Artifact("generic", StudioArtifactKind.VerificationReport, "json/v1");
        check(PhysicalWorkspaceProjection.Build(Session(unrelated), false).TotalReportCandidates == 0,
            "S08 no generic JSON admission");

        var overBudget = Enumerable.Range(0, PhysicalWorkspaceProjection.MaxInspectedArtifacts + 1)
            .Select(i => Artifact("r" + i, StudioArtifactKind.VerificationReport,
                "opensta/wns-tns-text/v1")).ToArray();
        var bounded = PhysicalWorkspaceProjection.Build(Session(overBudget), false);
        check(bounded.InventoryIncomplete &&
              bounded.ReportCandidates.Count == PhysicalWorkspaceProjection.MaxVisibleCandidates &&
              bounded.TotalReportCandidates == PhysicalWorkspaceProjection.MaxInspectedArtifacts,
            "S08 bounded scan and projection do not pretend completeness");
    }

    private static StudioArtifactInspection Artifact(
        string id, StudioArtifactKind kind, string? media = null,
        string? declaredSha = null, string? observedSha = null,
        long declaredBytes = 16, long observedBytes = 16, bool hasDeclaredDigest = true)
    {
        var reference = new StudioArtifactReference(id, kind, "test-only/" + id,
            hasDeclaredDigest ? declaredSha ?? DigestA : null, declaredBytes, media);
        return new(reference, "test-only/" + id, observedSha ?? DigestA,
            hasDeclaredDigest, observedBytes);
    }

    private static StudioWorkspaceSession Session(params StudioArtifactInspection[] artifacts) =>
        new("test-only/studio.project.json",
            new StudioProjectManifest(StudioContractVersions.Project, "test-only-project",
                "S08 TEST-ONLY", artifacts.Select(a => a.Artifact).ToArray()),
            new StudioGraphSnapshot(StudioContractVersions.Graph, "test-only-snapshot", "top",
                "TEST-ONLY", [], []),
            artifacts, null, null, null, null, []);
}
