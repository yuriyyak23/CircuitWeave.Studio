using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Physical;

// Synthetic observations only; no target admission, independent receipt or tool execution.
internal static class AsicQualificationScopeSmoke
{
    internal static void Run(Action<bool, string> check)
    {
        string rtl = new('a', 64), stats = new('b', 64), netlist = new('c', 64),
            liberty = new('d', 64), sdc = new('e', 64), other = new('f', 64);
        var project = new StudioProjectManifest(StudioContractVersions.Project, "asic-test", "TEST ONLY", []);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "graph", "top", "TEST ONLY", [], []);
        var session = new StudioWorkspaceSession("test-only", project, graph, [], null, null, null, null, []);
        var input = new PhysicalRtlExperimentInput("rtl", rtl, 10);
        var area = new YosysWslStructuralResult(ToolRunStatus.CompletedUnqualified, "TEST ONLY",
            "rtl", "top", rtl, JsonSha256: stats, AnalysisMode: YosysWslAnalysisMode.Sky130HdAreaEstimation,
            TechnologyLibrarySha256: liberty);
        var route = new OpenRoadWslPhysicalResult(ToolRunStatus.CompletedUnqualified, "TEST ONLY",
            "rtl", "top", rtl, netlist, LibertySha256: liberty, TechnologyLefSha256: other,
            CellLefSha256: other, TimingConstraintsSha256: sdc, RoutingDrcMetricSummarySha256: other);
        var sta = new OpenStaWslTimingResult(ToolRunStatus.CompletedUnqualified, "TEST ONLY",
            "rtl", "top", rtl, netlist, liberty, sdc);
        var noReports = new PhysicalObservationData([], [], false);
        AsicQualificationScope Build(YosysWslStructuralResult? a, OpenRoadWslPhysicalResult? r, OpenStaWslTimingResult? s) =>
            AsicQualificationProjection.Build(session, 1, false, input, "top", a, r, s, noReports, null);

        var match = Build(area, route, sta);
        check(match.Area.Relation == AsicInputRelation.MatchingInputOnly &&
            match.PlaceRoute.Relation == AsicInputRelation.MatchingInputOnly &&
            match.StandaloneSta.Relation == AsicInputRelation.MatchingInputOnly &&
            match.AreaRouteLibertyRelation == AsicInputRelation.MatchingInputOnly &&
            match.RouteStaPinRelation == AsicInputRelation.MatchingInputOnly &&
            match.AreaStatisticsSha256 == stats && match.RouteNetlistSha256 == netlist &&
            match.AreaStatisticsSha256 != match.RouteNetlistSha256,
            "ASIC area statistics never treated as mapped netlist; only shared Liberty compared");
        check(match.Gate == "Blocked" && match.Authority == "Missing" &&
            match.IndependentDecision == "NotEstablished" && match.Pdk == "NotEstablished" &&
            match.Corners == "NotEstablished" && match.ClockAndConstraints == "NotEstablished" &&
            match.RunBinding == "NotEstablished" && match.IndependentSta == "Missing" &&
            match.IndependentDrc == "Missing" && match.IndependentLvs == "Missing" &&
            match.Signoff == "Missing" && !match.CanClaimSignoff,
            "ASIC matching pins and router DRC digest never qualify target or independent stages");
        check(Build(area with { AnalysisMode = YosysWslAnalysisMode.Ice40HxSynthesis }, route, sta)
            .AreaRouteLibertyRelation == AsicInputRelation.Mismatched, "FPGA area cannot support ASIC");
        check(Build(area with { TechnologyLibrarySha256 = other }, route, sta)
            .AreaRouteLibertyRelation == AsicInputRelation.Mismatched, "changed Liberty invalidates area-route relation");
        check(Build(area, route with { SourceSha256 = other }, sta).RouteStaPinRelation ==
            AsicInputRelation.Mismatched, "changed RTL invalidates route-STA relation");
        check(Build(area, route with { Top = "other" }, sta).PlaceRoute.Relation ==
            AsicInputRelation.Mismatched, "changed top invalidates route observation");
        foreach (var substitute in new[]
        {
            sta with { NetlistSha256 = other },
            sta with { LibertySha256 = other },
            sta with { SdcSha256 = other }
        })
            check(Build(area, route, substitute).RouteStaPinRelation == AsicInputRelation.Mismatched,
                "ASIC netlist/Liberty/SDC mutation cannot join timing observations");
        check(Build(area, route, sta with { SdcSha256 = null }).RouteStaPinRelation ==
            AsicInputRelation.NotEstablished, "absent constraint digest is not equality");
        check(Build(area, route, null).RouteStaPinRelation == AsicInputRelation.Missing,
            "missing standalone STA stays missing");
        var refused = Build(area, route, sta with { Status = ToolRunStatus.Blocked });
        check(refused.StandaloneSta.Outcome == "Blocked" &&
            refused.RouteStaPinRelation == AsicInputRelation.NotEstablished, "blocked timing tool is not completed lineage");
        var stale = AsicQualificationProjection.Build(session, 2, true, input, "top", area, route, sta, noReports, null);
        check(stale.PlaceRoute.Relation == AsicInputRelation.Stale &&
            stale.RouteStaPinRelation == AsicInputRelation.Stale &&
            stale.RouteNetlistSha256 == netlist && !stale.CanClaimSignoff,
            "stale scope retains historical metadata without signoff");
        var pins = new PhysicalPinnedRun(session, 1, "report", "netlist", netlist, 20, rtl, "asic-a",
            PhysicalImplementationKind.Asic, "tt", "mode", "run", sdc, "not-applicable", null,
            LibertySha256: liberty, TechnologySha256: other);
        var report = new PhysicalObservedRun("report", other, "openroad/placement-text/v1", "OpenRoad",
            "test", "test", pins, [], "", other);
        var selection = PhysicalRunSelection.From(report);
        AsicQualificationScope Report(PhysicalObservedRun candidate, PhysicalRunSelection pick,
            StudioWorkspaceSession workspace, long revision = 1, bool isStale = false) =>
            AsicQualificationProjection.Build(workspace, revision, isStale, input, "top", null, null, null,
                new([candidate], [], false), pick);
        var only = Report(report, selection, session);
        check(only.ReportObservation == report && only.PlaceRoute.Relation == AsicInputRelation.Missing &&
            only.Pdk == "NotEstablished" && only.Signoff == "Missing" && !only.CanClaimSignoff,
            "ASIC report-only never fills missing experiment or PDK authority");
        foreach (var changed in new[]
        {
            pins with { TechnologySha256 = rtl },
            pins with { LibertySha256 = rtl },
            pins with { ConstraintsSha256 = rtl },
            pins with { NetlistSha256 = rtl },
            pins with { Corner = "ss" },
            pins with { TargetId = "asic-b" },
            pins with { RunId = "other-run" },
            pins with { TimeUnitConfigurationSha256 = rtl }
        })
            check(Report(report with { Pins = changed }, selection, session).ReportObservation is null,
                "ASIC changed technology/library/constraints/netlist/corner/target/run/unit invalidates selected observation");
        check(Report(report, selection, session, 2).ReportObservation is null &&
            Report(report, selection, session with { }).ReportObservation is null &&
            Report(report, selection, session, isStale: true).ReportObservation is null,
            "ASIC report selection cannot survive stale or replaced session/revision");
        var fpga = report with { Format = "nextpnr/fpga-text/v1", Pins = pins with { Implementation = PhysicalImplementationKind.Fpga } };
        check(Report(fpga, PhysicalRunSelection.From(fpga), session).ReportObservation is null,
            "FPGA report cannot enter ASIC scope");
        var wrongFormat = report with { Format = "nextpnr/fpga-text/v1" };
        check(Report(wrongFormat, PhysicalRunSelection.From(wrongFormat), session).ReportObservation is null,
            "unsupported format cannot enter ASIC scope");
        var timing = report with { Format = "opensta/wns-tns-text/v1", Tool = "OpenSta",
            Pins = pins with { TimeUnit = "ns", TimeUnitConfigurationSha256 = other } };
        var timingOnly = Report(timing, PhysicalRunSelection.From(timing), session);
        check(timingOnly.ReportObservation == timing && timingOnly.IndependentSta == "Missing",
            "host-bound OpenSTA report remains an observation, not independent Q STA");
    }
}
