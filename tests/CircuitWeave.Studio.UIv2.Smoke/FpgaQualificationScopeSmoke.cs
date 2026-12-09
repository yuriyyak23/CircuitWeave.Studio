using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Physical;

// Synthetic metadata only; never executes EDA or creates an independent receipt.
internal static class FpgaQualificationScopeSmoke
{
    internal static void Run(Action<bool, string> check)
    {
        string rtl = new('a', 64), netlist = new('b', 64), other = new('c', 64);
        const string emptyPcf = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
        var project = new StudioProjectManifest(StudioContractVersions.Project, "fpga-test", "TEST ONLY", []);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "graph", "top", "TEST ONLY", [], []);
        var session = new StudioWorkspaceSession("test-only", project, graph, [], null, null, null, null, []);
        var input = new PhysicalRtlExperimentInput("rtl", rtl, 10);
        var synth = new YosysWslStructuralResult(ToolRunStatus.CompletedUnqualified, "TEST ONLY",
            "rtl", "top", rtl, JsonSha256: netlist, AnalysisMode: YosysWslAnalysisMode.Ice40HxSynthesis);
        var pnr = new NextpnrWslPhysicalResult(ToolRunStatus.CompletedUnqualified, "TEST ONLY",
            "rtl", "top", rtl, netlist, PcfSha256: emptyPcf, AscSha256: other, ReportSha256: other);
        var noReports = new PhysicalObservationData([], [], false);
        var matched = FpgaQualificationProjection.Build(session, 1, false, input, "top", synth, pnr, noReports, null);
        check(matched.Synthesis.Relation == FpgaInputRelation.MatchingInputOnly &&
              matched.PlaceRoute.Relation == FpgaInputRelation.MatchingInputOnly &&
              matched.EmptyExperimentPcf && matched.Gate == "Blocked" &&
              matched.Clock == "NotEstablished" && matched.Board == "NotEstablished" &&
              matched.Sta == "Missing" && matched.RunBinding == "NotEstablished" &&
              !matched.CanClaimSignoff, "FPGA matching boardless metadata never establishes qualification");
        check(FpgaQualificationProjection.Build(session, 1, false, input, "other", synth, pnr, noReports, null)
            .PlaceRoute.Relation == FpgaInputRelation.Mismatched, "FPGA changed top is mismatched");
        check(FpgaQualificationProjection.Build(session, 1, false, input with { Sha256 = other }, "top", synth, pnr, noReports, null)
            .PlaceRoute.Relation == FpgaInputRelation.Mismatched, "FPGA changed RTL is mismatched");
        check(FpgaQualificationProjection.Build(session, 1, false, input, "top", synth, pnr with { NetlistSha256 = other }, noReports, null)
            .PlaceRoute.Relation == FpgaInputRelation.Mismatched, "FPGA substituted netlist does not join");
        check(FpgaQualificationProjection.Build(session, 1, false, input, "top", synth with { AnalysisMode = YosysWslAnalysisMode.Sky130HdAreaEstimation }, pnr, noReports, null)
            .PlaceRoute.Relation == FpgaInputRelation.Mismatched, "ASIC synthesis cannot support FPGA");
        check(FpgaQualificationProjection.Build(session, 1, false, input, "top", null, pnr, noReports, null)
            .PlaceRoute.Relation == FpgaInputRelation.NotEstablished, "FPGA missing synth lineage is not a match");
        var refused = FpgaQualificationProjection.Build(session, 1, false, input, "top", synth,
            new(ToolRunStatus.Blocked, "TEST ONLY"), noReports, null);
        check(refused.PlaceRoute.Outcome == "Blocked" && refused.PlaceRoute.Relation == FpgaInputRelation.NotEstablished,
            "FPGA tool refusal remains separate from input relation");
        var stale = FpgaQualificationProjection.Build(session, 2, true, input, "top", synth, pnr, noReports, null);
        check(stale.PlaceRoute.Relation == FpgaInputRelation.Stale && stale.ReportSha256 == other &&
            !stale.CanClaimSignoff, "FPGA stale report metadata retained but never current");
        var pins = new PhysicalPinnedRun(session, 1, "report", "netlist", netlist, 20, rtl, "device-a",
            PhysicalImplementationKind.Fpga, "corner", "mode", "run", other, "not-applicable", null, DeviceSha256: other);
        var report = new PhysicalObservedRun("report", other, "nextpnr/fpga-text/v1", "NextPnr", "test", "test", pins, [], "", other);
        var reports = new PhysicalObservationData([report], [], false);
        var selected = PhysicalRunSelection.From(report);
        var reportOnly = FpgaQualificationProjection.Build(session, 1, false, input, "top", null, null, reports, selected);
        check(reportOnly.ReportObservation == report && reportOnly.PlaceRoute.Relation == FpgaInputRelation.Missing &&
            reportOnly.QualifiedDevice == "NotEstablished" && !reportOnly.CanClaimSignoff, "FPGA report-only never fills missing experiment/authority");
        check(FpgaQualificationProjection.Build(session, 2, false, input, "top", null, null, reports, selected).ReportObservation is null &&
            FpgaQualificationProjection.Build(session with { }, 1, false, input, "top", null, null, reports, selected).ReportObservation is null,
            "FPGA report scope cannot survive replacement session/revision");
        foreach (var changed in new[]
        {
            pins with { DeviceSha256 = rtl },
            pins with { ConstraintsSha256 = rtl },
            pins with { TargetId = "device-b" },
            pins with { RunId = "other-run" },
            pins with { Corner = "other-corner" }
        })
        {
            var substituted = report with { Pins = changed };
            check(FpgaQualificationProjection.Build(session, 1, false, input, "top", null, null,
                new([substituted], [], false), selected).ReportObservation is null,
                "FPGA changed device/constraints/target/run/corner invalidates selected observation");
        }
        var asic = report with { Pins = pins with { Implementation = PhysicalImplementationKind.Asic } };
        check(FpgaQualificationProjection.Build(session, 1, false, input, "top", null, null,
            new([asic], [], false), PhysicalRunSelection.From(asic)).ReportObservation is null,
            "ASIC report cannot enter FPGA scope");
    }
}
