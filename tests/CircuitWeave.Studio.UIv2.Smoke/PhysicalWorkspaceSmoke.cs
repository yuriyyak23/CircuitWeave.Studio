using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Presentation.External.Physical;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Integrations;

// All fixtures here are TEST-ONLY synthetic session records; no hardware execution or proof.
internal static class PhysicalWorkspaceSmoke
{
    private static readonly string DigestA = new('a', 64);
    private static readonly string DigestB = new('b', 64);

    internal static void Run(Action<bool, string> check)
    {
        var physicalToolRoutes = ToolRouteCatalog.All
            .Where(tool => tool.Id is "openroad" or "opensta").ToArray();
        check(physicalToolRoutes.Length == 2 &&
              physicalToolRoutes.All(tool => tool.Stages == "Physical" &&
                  tool.Policy == "Published report only"),
            "S08 OpenROAD/OpenSTA catalog routes remain report-only, not executable capabilities");

        check(PhysicalUiStrings.Translate("Physical Design · report workbench", UiLanguage.Russian) ==
              "Physical Design · рабочая область отчётов" &&
              PhysicalUiStrings.Translate("No accepted project", UiLanguage.Russian) == "Нет принятого проекта",
            "S08 workbench chrome localizes with the selected Russian UI language");
        check(PhysicalUiStrings.Translate(" independently bound report(s)", UiLanguage.Russian) ==
              " независимо закреплённых отчётов" &&
              PhysicalUiStrings.Translate(" · incomplete first-4096 scan", UiLanguage.Russian) ==
                  " · неполное сканирование первых 4096 записей" &&
              PhysicalUiStrings.Translate("Next physical report inventory page", UiLanguage.Russian) ==
                  "Следующая страница списка physical-отчётов",
            "S08 composed report count, bounded-scan notice and accessible paging are localized");
        check(PhysicalUiStrings.Translate("NotRun", UiLanguage.Russian) == "NotRun" &&
              PhysicalUiStrings.Translate("opensta/wns-tns-text/v1", UiLanguage.Russian) ==
                  "opensta/wns-tns-text/v1" &&
              PhysicalUiStrings.Translate("Physical Design · report workbench", UiLanguage.English) ==
                  "Physical Design · report workbench",
            "S08 localization leaves evidence/status identifiers and English UI unchanged");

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

        var secondPage = PhysicalWorkspaceProjection.SearchCandidates(Session(overBudget),
            false, "opensta", 1);
        check(secondPage.Rows.Count == PhysicalWorkspaceProjection.MaxVisibleCandidates &&
              secondPage.TotalMatches == PhysicalWorkspaceProjection.MaxInspectedArtifacts &&
              secondPage.Incomplete && secondPage.Page == 1,
            "S08 bounded candidate pages and incomplete scan");
        var exactFilter = PhysicalWorkspaceProjection.SearchCandidates(Session(report, sameHash),
            false, "r2", 0);
        check(exactFilter.Rows.Count == 1 &&
              exactFilter.Rows[0].Inspection.Contains("ambiguous", StringComparison.Ordinal),
            "S08 filtering does not hide duplicate report digests");
        check(PhysicalWorkspaceProjection.SearchCandidates(Session(report), false,
                new string('x', 129), 0).QueryTooLong,
            "S08 overlong filter rejected");
        var selected = new PhysicalCandidateSelection(withNetlist, 7, "test-key");
        check(!selected.IsCurrent(Session(netlist), 7, false, null) &&
              !selected.IsCurrent(withNetlist, 8, false, null) &&
              !selected.IsCurrent(withNetlist, 7, true, null),
            "S08 candidate selection cannot escape epoch or stale snapshot");
        PinnedReportsSmoke(check);
    }

    private static void PinnedReportsSmoke(Action<bool, string> check)
    {
        // TEST ONLY. View construction exercises the REAL EXT13 narrow parser.
        // All SHA/SDC/Liberty/target values are synthetic test fixtures, not silicon.
        string sha(char value) => new(value, 64);
        string snapshot = sha('c'), sdc = sha('d'), liberty = sha('e'),
            executable = sha('f'), netlistSha = sha('1'), unitsSha = sha('2');
        var utc = new DateTimeOffset(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);
        PhysicalReportView ReadSta(string text)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            string digest = Convert.ToHexString(SHA256.HashData(bytes));
            var identity = new PhysicalReportIdentity(
                PhysicalTool.OpenSta, "opensta/wns-tns-text/v1", "chip-A",
                snapshot, sdc, "opensta-2.6", executable, digest, bytes.Length, utc,
                LibertySha256: liberty);
            var host = new PhysicalCurrentTarget(PhysicalTool.OpenSta, "chip-A",
                snapshot, sdc, "opensta-2.6", executable, digest, bytes.Length, utc,
                LibertySha256: liberty);
            return PhysicalReportProjection.Read(bytes, identity, host);
        }

        var view1 = ReadSta("wns -0.125\ntns -2.500\n");
        var view2 = ReadSta("wns -0.075\ntns -1.250\n");
        StudioArtifactInspection PhysicalArtifact(string name, PhysicalReportView view) =>
            Artifact(name, StudioArtifactKind.VerificationReport, view.Identity.Format,
                declaredSha: view.Identity.ReportSha256,
                observedSha: view.Identity.ReportSha256,
                declaredBytes: view.Identity.ReportBytes, observedBytes: view.Identity.ReportBytes);
        var netlist = Artifact("net", StudioArtifactKind.YosysNetlist,
            declaredSha: netlistSha, observedSha: netlistSha);
        var report1 = PhysicalArtifact("sta-1", view1);
        var report2 = PhysicalArtifact("sta-2", view2);
        var session = Session(netlist, report1, report2);
        var scope = new PhysicalPinnedRun(session, 7, "sta-1", "net", netlistSha,
            snapshot, "chip-A", PhysicalImplementationKind.Asic,
            "SS_0p80V_125C", "functional", "run-one", sdc, "ns", unitsSha,
            LibertySha256: liberty);
        var bound1 = new PhysicalBoundReport(view1, scope);
        var bound2 = new PhysicalBoundReport(view2, scope with
        {
            ReportArtifactId = "sta-2", RunId = "run-two"
        });
        var admitted = PhysicalObservationProjection.Build(session, 7, false, [bound1, bound2]);
        check(admitted.Reports.Count == 2 && admitted.Rejections.Count == 0 &&
              !admitted.CanClaimSignoff && admitted.Reports[0].Metrics.Count == 2,
            "S08 separately pinned EXT13 observations remain unqualified");
        check(admitted.Reports[0].Metrics[0].Value == -0.125 &&
              admitted.Reports[0].Metrics[0].DisplayValue.StartsWith("-", StringComparison.Ordinal) &&
              admitted.Reports[0].Metrics[0].Unit == "ns" &&
              !view1.IsVerifiedEvidence,
            "S08 WNS sign/polarity retained, tool-configured unit pinned; no PASS");
        var pick = PhysicalRunSelection.From(admitted.Reports[0]);
        var summary = pick.Resolve(admitted, session, 7, false)?.UnqualifiedSummary();
        check(summary is not null && summary.Length < 1600 &&
              summary.Contains("Unqualified", StringComparison.Ordinal) &&
              summary.Contains("wns: -0.125 ns", StringComparison.Ordinal) &&
              summary.Contains(view1.Identity.ReportSha256, StringComparison.Ordinal) &&
              !summary.Contains(view1.Body, StringComparison.Ordinal),
            "S08 copied summary carries admission context and omits raw report body");
        var repinned = PhysicalObservationProjection.Build(session, 7, false,
            [bound1 with { Pins = scope with { Corner = "FF_1p00V_0C" } }]);
        check(repinned.HasObservations && pick.Resolve(repinned, session, 7, false) is null &&
              pick.Resolve(admitted, session, 8, false) is null &&
              pick.Resolve(admitted, session, 7, true) is null &&
              pick.Resolve(admitted, Session(netlist, report1, report2), 7, false) is null,
            "S08 selection and copy fail closed for stale or replaced accepted scope");

        var cmp = PhysicalObservationProjection.Compare(admitted.Reports[0], admitted.Reports[1], "wns");
        check(cmp.Comparable && cmp.Delta is > 0 && cmp.Unit == "ns",
            "S08 explicit same-scope observed run delta only");
        check(!PhysicalObservationProjection.Compare(admitted.Reports[0],
            admitted.Reports[0], "wns").Comparable, "S08 same run cannot compare");

        var allMetrics = PhysicalObservationProjection.CompareMetrics(
            admitted.Reports[0], admitted.Reports[1]);
        check(allMetrics.Count == 2 &&
              allMetrics[0] is { Metric: "tns", Comparable: true, Left: -2.5, Right: -1.25,
                  Delta: 1.25, Unit: "ns" } &&
              allMetrics[1] is { Metric: "wns", Comparable: true, Unit: "ns" },
            "S08 all shared aggregate metrics retain their exact units and values");

        // Exactly two additional targeted negative gate scenarios for this increment.
        var noUnits = PhysicalObservationProjection.Build(session, 7, false,
            [new(view1, scope with { TimeUnit = "", TimeUnitConfigurationSha256 = null })]);
        check(!noUnits.HasObservations && noUnits.Reports.Count == 0,
            "S08 missing physical units/config cannot expose a metric");
        var separate = Session(netlist, report1, report2);
        var separateReport = PhysicalObservationProjection.Build(separate, 7, false,
            [new(view2, bound2.Pins with { AcceptedSession = separate })]);
        check(separateReport.Reports.Count == 1 &&
              !PhysicalObservationProjection.Compare(admitted.Reports[0],
                  separateReport.Reports[0], "wns").Comparable,
            "S08 different accepted session scope cannot produce a PPA delta");
        check(!PhysicalObservationProjection.Compare(admitted.Reports[0],
            admitted.Reports[1], "critical-path").Comparable,
            "S08 unreported path cannot be invented");

        PhysicalObservationData Project(PhysicalPinnedRun pins) =>
            PhysicalObservationProjection.Build(session, 7, false, [new(view1, pins)]);
        check(Project(scope with { Corner = "" }).Reports.Count == 0,
            "S08 missing PVT corner blocks observations");
        check(Project(scope with { TimeUnit = "unknown" }).Reports.Count == 0,
            "S08 unknown OpenSTA unit blocks observations");
        check(Project(scope with { TimeUnitConfigurationSha256 = null }).Reports.Count == 0,
            "S08 unpinned time config blocks observations");
        check(Project(scope with { ConstraintsSha256 = sha('a') }).Reports.Count == 0,
            "S08 wrong SDC blocks observations");
        check(Project(scope with { LibertySha256 = null }).Reports.Count == 0,
            "S08 missing Liberty blocks observations");
        check(Project(scope with { TargetId = "other-target" }).Reports.Count == 0,
            "S08 different ASIC target blocks observations");
        check(Project(scope with { NetlistSha256 = sha('a') }).Reports.Count == 0,
            "S08 stale RTL/netlist digest blocks observations");
        check(Project(scope with { Implementation = PhysicalImplementationKind.Fpga }).Reports.Count == 0,
            "S08 ASIC/FPGA mismatch blocks observations");
        check(Project(scope with { SnapshotSha256 = sha('a') }).Reports.Count == 0,
            "S08 stale snapshot digest blocks observations");
        check(Project(scope with { Revision = 8 }).Reports.Count == 0 &&
              PhysicalObservationProjection.Build(session, 8, false, [bound1]).Reports.Count == 0 &&
              PhysicalObservationProjection.Build(session, 7, true, [bound1]).Reports.Count == 0,
            "S08 epoch and stale suppression");
        check(PhysicalObservationProjection.Build(Session(netlist, report1, report2),
            7, false, [bound1]).Reports.Count == 0,
            "S08 reloaded session instance cannot inherit report scope");
        check(PhysicalObservationProjection.Build(Session(netlist, report1 with
            { ActualSha256 = sha('a') }, report2), 7, false,
            [new(view1, scope with { AcceptedSession = Session() })]).Reports.Count == 0,
            "S08 forged manifest or wrong session never admits observed metric");
        var duplicated = Session(netlist, report1, report1);
        check(PhysicalObservationProjection.Build(duplicated, 7, false,
            [new(view1, scope with { AcceptedSession = duplicated })]).Reports.Count == 0,
            "S08 duplicate physical ID/digest blocked");
        var wrongBytes = Session(netlist, report1 with { ActualSize = report1.ActualSize + 1 });
        check(PhysicalObservationProjection.Build(wrongBytes, 7, false,
            [new(view1, scope with { AcceptedSession = wrongBytes })]).Reports.Count == 0,
            "S08 wrong report size blocks metric admission");
        var boundary = PhysicalObservationProjection.Build(session, 7, false,
            Enumerable.Repeat(bound1, PhysicalObservationProjection.MaxBindings + 1).ToArray());
        check(boundary.TooManyBindings && boundary.Reports.Count == 0,
            "S08 over-budget host binding collection refused");
        check(PhysicalObservationProjection.Build(session, 7, false,
            [bound1, bound1]).Reports.Count == 0,
            "S08 duplicate host binding cannot retain a selected report");

        var differentCorner = PhysicalObservationProjection.Build(session, 7, false,
            [bound1, bound2 with { Pins = bound2.Pins with { Corner = "FF_1p00V_0C" } }]);
        check(differentCorner.Reports.Count == 2 &&
              !PhysicalObservationProjection.Compare(differentCorner.Reports[0],
                  differentCorner.Reports[1], "wns").Comparable,
            "S08 same metric different PVT corner not comparable");
        var differentUnits = PhysicalObservationProjection.Build(session, 7, false,
            [bound1, bound2 with { Pins = bound2.Pins with { TimeUnit = "ps" } }]);
        check(differentUnits.Reports.Count == 2 &&
              !PhysicalObservationProjection.Compare(differentUnits.Reports[0],
                  differentUnits.Reports[1], "wns").Comparable,
            "S08 incompatible units not silently normalized");

        check(!PhysicalObservationProjection.CompareMetrics(null, admitted.Reports[0])
                  .Any(metric => metric.Comparable) &&
              !PhysicalObservationProjection.CompareMetrics(
                  differentUnits.Reports[0], differentUnits.Reports[1])
                  .Any(metric => metric.Comparable),
            "S08 the report table suppresses deltas for missing or differently scoped runs");

        // TEST ONLY: EXT13 OpenROAD area/utilization is not a placement geometry
        // report and neither case ever supplies real power or signoff.
        string technology = sha('3'), device = sha('4');
        PhysicalReportView ReadOther(PhysicalTool tool, string format, string body,
            string target = "chip-A")
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            string digest = Convert.ToHexString(SHA256.HashData(bytes));
            var identity = new PhysicalReportIdentity(tool, format, target, snapshot, sdc,
                "pinned-1", executable, digest, bytes.Length, utc,
                LibertySha256: tool == PhysicalTool.NextPnr ? null : liberty,
                TechnologySha256: tool == PhysicalTool.OpenRoad ? technology : null,
                DeviceSha256: tool == PhysicalTool.NextPnr ? device : null);
            var host = new PhysicalCurrentTarget(tool, target, snapshot, sdc,
                "pinned-1", executable, digest, bytes.Length, utc,
                LibertySha256: tool == PhysicalTool.NextPnr ? null : liberty,
                TechnologySha256: tool == PhysicalTool.OpenRoad ? technology : null,
                DeviceSha256: tool == PhysicalTool.NextPnr ? device : null);
            return PhysicalReportProjection.Read(bytes, identity, host);
        }
        var area = ReadOther(PhysicalTool.OpenRoad, "openroad/placement-text/v1",
            "Design area 340.25 um^2 32% utilization.\n");
        var areaArt = PhysicalArtifact("area", area);
        var areaSession = Session(netlist, areaArt);
        var areaPins = scope with
        {
            AcceptedSession = areaSession, ReportArtifactId = "area",
            RunId = "place-run", TimeUnit = "not-applicable",
            TimeUnitConfigurationSha256 = null, TechnologySha256 = technology
        };
        var areaModel = PhysicalObservationProjection.Build(areaSession, 7, false,
            [new(area, areaPins)]);
        check(areaModel.Reports.Count == 1 &&
              areaModel.Reports[0].Metrics.Count == 2 &&
              areaModel.Reports[0].Metrics.Any(m =>
                  m.Name == "design-area" && m.Unit == "um^2" && m.Value == 340.25) &&
              areaModel.Reports[0].Metrics.All(m => m.Name != "power") &&
              !areaModel.CanClaimSignoff,
            "S08 exact OpenROAD area and utilization are unqualified, never power or signoff");
        check(PhysicalObservationProjection.Build(areaSession, 7, false,
            [new(area, areaPins with { TechnologySha256 = sha('a') })]).Reports.Count == 0,
            "S08 incorrect LEF/technology pin blocks area observation");

        var fpga = ReadOther(PhysicalTool.NextPnr, "nextpnr/fpga-text/v1",
            "TEST ONLY / device resource report has no generic PPA metric.\n",
            target: "fpga-part-A");
        var fpgaSession = Session(netlist, PhysicalArtifact("fpga", fpga));
        var fpgaPins = scope with
        {
            AcceptedSession = fpgaSession, ReportArtifactId = "fpga",
            RunId = "fpga-run", TargetId = "fpga-part-A",
            Implementation = PhysicalImplementationKind.Fpga,
            TimeUnit = "not-applicable", TimeUnitConfigurationSha256 = null,
            LibertySha256 = null, DeviceSha256 = device
        };
        var fpgaModel = PhysicalObservationProjection.Build(fpgaSession, 7, false,
            [new(fpga, fpgaPins)]);
        check(fpgaModel.Reports.Count == 1 && fpgaModel.Reports[0].Metrics.Count == 0,
            "S08 nextpnr pinned text stays observation without invented FPGA PPA");

        bool rejectedAmbiguousArea = false;
        try { ReadOther(PhysicalTool.OpenRoad, "openroad/placement-text/v1",
            "Design area 1 um^2 10% utilization.\nDesign area 2 um^2 20% utilization.\n"); }
        catch (InvalidDataException) { rejectedAmbiguousArea = true; }
        check(rejectedAmbiguousArea,
            "S08 repeated/partial OpenROAD area summary blocked by narrow reader");

        // Same target and corner but different netlist SHA is not comparable.
        var secondNetlist = Artifact("net-2", StudioArtifactKind.YosysNetlist,
            declaredSha: sha('5'), observedSha: sha('5'));
        var twoNetlistSession = Session(netlist, secondNetlist, report1, report2);
        var x1 = bound1 with { Pins = scope with { AcceptedSession = twoNetlistSession } };
        var x2 = bound2 with { Pins = bound2.Pins with {
            AcceptedSession = twoNetlistSession, NetlistArtifactId = "net-2",
            NetlistSha256 = sha('5')
        } };
        var netlistMismatch = PhysicalObservationProjection.Build(twoNetlistSession, 7, false,
            [x1, x2]);
        check(netlistMismatch.Reports.Count == 2 &&
              !PhysicalObservationProjection.Compare(netlistMismatch.Reports[0],
                  netlistMismatch.Reports[1], "wns").Comparable,
            "S08 cross-netlist comparison refused without exact match");

        bool rejectedMalformed = false;
        try { ReadSta("wns NaN\ntns 0\n"); }
        catch (InvalidDataException) { rejectedMalformed = true; }
        check(rejectedMalformed, "S08 malformed/NaN OpenSTA report rejected by EXT13");
        bool cancelled = false;
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            try { PhysicalObservationProjection.Build(session, 7, false,
                [bound1], cancellation.Token); }
            catch (OperationCanceledException) { cancelled = true; }
        }
        check(cancelled, "S08 cancelled projection cannot publish old selection");

        // No executor/registry/host is constructed or called by this test.
        // Native Windows GUI and passive process-count evidence remain NotRun.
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
