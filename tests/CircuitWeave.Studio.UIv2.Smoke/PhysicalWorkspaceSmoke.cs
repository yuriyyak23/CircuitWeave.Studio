using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Presentation.External.Physical;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Integrations;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.ToolProviders;

// All fixtures here are TEST-ONLY synthetic session records; no hardware execution or proof.
internal static class PhysicalWorkspaceSmoke
{
    private static readonly string DigestA = new('a', 64);
    private static readonly string DigestB = new('b', 64);

    internal static void Run(Action<bool, string> check)
    {
        var physicalToolRoutes = ToolRouteCatalog.All
            .Where(tool => tool.Id is "openroad" or "opensta" or "nextpnr-ice40" or "magic" or "netgen" or "klayout").ToArray();
        check(physicalToolRoutes.Length == 6 &&
              physicalToolRoutes.All(tool => tool.Stages == "Physical") &&
              physicalToolRoutes.Where(tool => tool.Id is not ("klayout" or "nextpnr-ice40"))
                  .All(tool => tool.Policy == "Published report only") &&
              physicalToolRoutes.Single(tool => tool.Id == "nextpnr-ice40").Policy ==
                  "Pinned experimental boardless HX8K route after matching Yosys HX netlist; output unqualified" &&
              physicalToolRoutes.Single(tool => tool.Id == "klayout").Policy ==
                  "Read-only artifact viewer; secure handoff pending",
            "S08 physical routes distinguish nextpnr identity probe from report-only tools and viewer handoff");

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
              PhysicalUiStrings.Translate(" · nextpnr-ice40 package: ", UiLanguage.Russian) ==
                  " · пакет nextpnr-ice40: " &&
              PhysicalUiStrings.Translate(" · nextpnr HX8K data: ", UiLanguage.Russian) ==
                  " · данные nextpnr HX8K: " &&
              PhysicalUiStrings.Translate("Qualified Stage 8 runs require producer-bound netlist, target, constraints and ordered stage lineage, qualified pinned tool/runtime/PDK, and a reviewed isolated cancellable broker.", UiLanguage.Russian) ==
                  "Для квалифицированных запусков Stage 8 нужны netlist, target, constraints и упорядоченная lineage стадий, закреплённые producer; квалифицированные tool/runtime/PDK; проверенный изолированный broker с отменой." &&
              PhysicalUiStrings.Translate("Pinned boardless nextpnr experiment is available; Python-hook runtime and board constraints are not qualified for product design.", UiLanguage.Russian) ==
                  "Доступен закреплённый boardless-эксперимент nextpnr; runtime Python hooks и ограничения платы не квалифицированы для проектного запуска." &&
              PhysicalUiStrings.Translate("Yosys and boardless nextpnr experiments are available; qualified physical design remains unavailable.", UiLanguage.Russian) ==
                  "Доступны эксперименты Yosys и boardless nextpnr; квалифицированный Physical Design пока недоступен." &&
              PhysicalUiStrings.Translate("HX8K data pins declared · publication target not selected", UiLanguage.Russian) ==
                  "Пины данных HX8K объявлены в профиле · target публикации не выбран" &&
              PhysicalUiStrings.Translate("Yosys JSON structure · Unqualified", UiLanguage.Russian) ==
                  "Структура Yosys JSON · без квалификации" &&
              PhysicalUiStrings.Translate("Netlist structure", UiLanguage.Russian) ==
                  "Структура netlist" &&
              PhysicalUiStrings.Translate("Published RTL candidate", UiLanguage.Russian) ==
                  "Опубликованный кандидат RTL" &&
              PhysicalUiStrings.Translate("No SystemVerilog artifact in the accepted manifest.", UiLanguage.Russian) ==
                  "В принятом манифесте нет артефакта SystemVerilog." &&
              PhysicalUiStrings.Translate("target and run lineage not established", UiLanguage.Russian) ==
                  "связь с target и запуском не установлена" &&
              PhysicalUiStrings.Translate("Physical Design · report workbench", UiLanguage.English) ==
                  "Physical Design · report workbench",
            "S08 localization includes nextpnr readiness and unqualified Yosys structure without translating evidence identifiers");

        check(PhysicalUiStrings.Translate("Run iCE40 HX-family synthesis", UiLanguage.Russian) ==
                  "Синтезировать для семейства iCE40 HX" &&
              PhysicalUiStrings.Translate("Yosys RTL experiment", UiLanguage.Russian) ==
                  "Эксперимент Yosys RTL" &&
              PhysicalUiStrings.Translate("iCE40 HX-family synthesis", UiLanguage.Russian) ==
                  "Синтез для семейства iCE40 HX" &&
              PhysicalUiStrings.Translate("Analysis mode", UiLanguage.Russian) == "Режим анализа" &&
              PhysicalUiStrings.Translate("Generic Yosys script", UiLanguage.Russian) ==
                  "Сценарий Yosys для общей структуры",
            "S08 explicit generic and iCE40 HX actions expose localized mode labels");
        check(PhysicalUiStrings.Translate("Estimate SKY130 HD standard-cell area", UiLanguage.Russian) ==
                  "Оценить площадь стандартных ячеек SKY130 HD" &&
              PhysicalUiStrings.Translate("SKY130 HD Liberty area estimate", UiLanguage.Russian) ==
                  "Оценка площади по SKY130 HD Liberty",
            "S08 SKY130 HD Liberty area action and result mode are localized");

        check(PhysicalUiStrings.Translate("Check nextpnr --version once", UiLanguage.Russian) ==
                  "Проверить nextpnr --version один раз" &&
              PhysicalUiStrings.Translate("Explicitly check the pinned nextpnr version once; no design input is launched", UiLanguage.Russian).Contains("входной проект не запускается", StringComparison.Ordinal),
            "S08 exposes a localized fixed nextpnr identity action without claiming a design run");

        var completedHx = new YosysWslStructuralResult(ToolRunStatus.CompletedUnqualified,
            "ICE40 HX-FAMILY MAPPING · package/constraints/P&R NotRun · verification NotRun",
            "scalar_addw.sample.sv", "scalar_addw_preview", DigestA, "Yosys 0.52", DigestB,
            "{\"modules\":{\"scalar_addw_preview\":{\"cells\":{" +
            "\"a\":{\"type\":\"SB_LUT4\"},\"b\":{\"type\":\"SB_CARRY\"}," +
            "\"c\":{\"type\":\"SB_DFFES\"}}}}}", DigestA, DigestB,
            YosysWslAnalysisMode.Ice40HxSynthesis);
        string hxDisplay = PhysicalExperimentSummary.Yosys(completedHx);
        check(hxDisplay.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
              hxDisplay.Contains("SB_CARRY=1", StringComparison.Ordinal) &&
              hxDisplay.Contains("SB_LUT4=1", StringComparison.Ordinal) &&
              hxDisplay.Contains("registers=1", StringComparison.Ordinal) &&
              hxDisplay.Contains("package/PCF/placement/routing/timing/power NotRun", StringComparison.Ordinal),
            "S08 rendered Yosys HX receipt keeps exact counts unqualified and does not claim physical metrics");

        var completedSky130 = new YosysWslStructuralResult(ToolRunStatus.CompletedUnqualified,
            "SKY130 HD LIBERTY MAPPING · pre-placement cell-area estimate · timing/power/P&R/signoff NotRun",
            "scalar_addw.sample.sv", "scalar_addw_preview", DigestA, "Yosys 0.52", DigestB,
            "{\"creator\":\"Yosys 0.52\",\"modules\":{\"\\\\scalar_addw_preview\":{\"area\":982.192,\"num_cells_by_type\":{\"sky130_fd_sc_hd__xor2_1\":4}}}}",
            DigestA, DigestB, YosysWslAnalysisMode.Sky130HdAreaEstimation, 982.192, "µm²", DigestA);
        string sky130Display = PhysicalExperimentSummary.Yosys(completedSky130);
        check(sky130Display.Contains("982.192 µm²", StringComparison.Ordinal) &&
              sky130Display.Contains("SKY130 HD TT 0.25 °C / 1.80 V", StringComparison.Ordinal) &&
              sky130Display.Contains("constraints/timing/power/P&R/signoff NotRun", StringComparison.Ordinal) &&
              sky130Display.Contains("lineage Unmapped", StringComparison.Ordinal) &&
              sky130Display.Contains(DigestA, StringComparison.Ordinal),
            "S08 SKY130 HD area receipt shows library-pinned pre-placement area and retains unqualified limits");

        var completedNextpnr = new NextpnrWslPhysicalResult(ToolRunStatus.CompletedUnqualified,
            "BOARDLESS EXPERIMENT · HX8K candidate / CT256 · all 128 IOs unconstrained",
            "scalar_addw.sample.sv", "scalar_addw_preview", DigestA, DigestB,
            "nextpnr-ice40 0.9-3", DigestA, DigestB, DigestA, DigestB, DigestA,
            "{\"utilization\":{\"ICESTORM_LC\":{\"used\":34,\"available\":7680}," +
            "\"SB_IO\":{\"used\":128,\"available\":256}," +
            "\"ICESTORM_RAM\":{\"used\":0,\"available\":32}," +
            "\"ICESTORM_PLL\":{\"used\":0,\"available\":2}}}");
        string nextpnrDisplay = PhysicalExperimentSummary.Nextpnr(completedNextpnr);
        check(nextpnrDisplay.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
              nextpnrDisplay.Contains("ICESTORM_LC=34/7680", StringComparison.Ordinal) &&
              nextpnrDisplay.Contains("SB_IO=128/256", StringComparison.Ordinal) &&
              nextpnrDisplay.Contains("board/timing/power/signoff NotRun", StringComparison.Ordinal) &&
              nextpnrDisplay.Contains("lineage Unmapped", StringComparison.Ordinal),
            "S08 rendered nextpnr receipt exposes utilization while preserving all unqualified boundaries");

        check(PhysicalExperimentSummary.Nextpnr(completedNextpnr with { ReportJson = "{}" })
                  .Contains("utilization unavailable", StringComparison.Ordinal) &&
              PhysicalExperimentSummary.Yosys(completedHx with { Json = "{}" })
                  .Contains("selected top summary unavailable", StringComparison.Ordinal),
            "S08 rendered experiment result degrades malformed receipts to bounded unavailable summaries");
        string executableSha = new('a', 64);
        string runtimeSha = new('b', 64);
        string targetSha = new('c', 64);
        ToolProfileRow declaredNextpnr = new("nextpnr-ice40", "1", "local.exe", executableSha,
            ToolReadiness.Configured, "TOOL_PIN_CONFIGURED_NOT_INSPECTED", "runtime", runtimeSha,
            [], TargetDataIdentity: targetSha);
        PhysicalToolIdentityDisplay exactPins = PhysicalToolIdentityDisplay.From(declaredNextpnr);
        check(exactPins.ExecutableSha256 == executableSha.ToUpperInvariant() &&
              exactPins.RuntimeSha256 == runtimeSha.ToUpperInvariant() &&
              exactPins.TargetDataSha256 == targetSha.ToUpperInvariant() &&
              declaredNextpnr.Readiness == ToolReadiness.Configured &&
              PhysicalToolIdentityDisplay.From(null) == new PhysicalToolIdentityDisplay(null, null, null) &&
              PhysicalToolIdentityDisplay.From(new ToolProfileSnapshot(null, ToolReadiness.Stale,
                  "TOOL_PROFILE_REFRESH_PENDING", [declaredNextpnr], "refresh"), loading: false) ==
                  new PhysicalToolIdentityDisplay(null, null, null) &&
              PhysicalToolIdentityDisplay.From(new ToolProfileSnapshot(null, ToolReadiness.Configured,
                  "TOOL_PROFILE_CONFIGURED_NOT_APPROVED", [declaredNextpnr], "configured"), loading: true) ==
                  new PhysicalToolIdentityDisplay(null, null, null) &&
              PhysicalToolIdentityDisplay.From(declaredNextpnr with { RuntimeIdentity = "not-a-hash" })
                  .RuntimeSha256 is null &&
              PhysicalUiStrings.Translate("Profile executable SHA-256 (declared)", UiLanguage.Russian)
                  .Contains("объявлен", StringComparison.Ordinal),
            "S08 shows exact separate declared executable/runtime/HX8K pins and rejects malformed identity without qualifying tool");
        check(PhysicalUiStrings.Translate("Cancel tool inspection", UiLanguage.Russian) ==
                  "Отменить проверку инструмента" &&
              PhysicalUiStrings.Translate("Cancel the running external tool inspection", UiLanguage.Russian).Contains("Отменить", StringComparison.Ordinal),
            "S08 exposes cancellation for the running one-use version action");

        var noProject = PhysicalWorkspaceProjection.Build(null, false);
        check(!noProject.HasProject && noProject.Prerequisites.Count == 7, "S08 no project");
        check(!noProject.CanDisplayMetrics && !noProject.CanClaimSignoff,
            "S08 no project cannot claim signoff or metrics");

        var empty = PhysicalWorkspaceProjection.Build(Session(), false);
        check(Prerequisite(empty, "Published RTL candidate").State == PhysicalPrerequisiteState.Absent,
            "S08 no published RTL candidate is distinct from the absent synthesis netlist");
        check(empty.Prerequisites[1].State == PhysicalPrerequisiteState.Absent,
            "S08 no netlist is absent");
        check(empty.Prerequisites[2].State == PhysicalPrerequisiteState.Absent &&
              empty.Prerequisites[3].State == PhysicalPrerequisiteState.Unknown &&
              empty.Prerequisites[4].State == PhysicalPrerequisiteState.Unknown,
            "S08 missing SDC/libraries cannot be zero or qualified");
        check(empty.Prerequisites[5].State == PhysicalPrerequisiteState.NotSupported &&
              empty.TotalReportCandidates == 0 && !empty.HasAdmittedPhysicalReport,
            "S08 no schema remains NoAdapter");
        check(empty.ExecutionState.StartsWith("Unknown", StringComparison.Ordinal) &&
              empty.ToolState.StartsWith("NotInspected", StringComparison.Ordinal),
            "S08 execution is distinct from tool capability");

        StudioArtifactInspection rtlCandidate = Artifact("rtl", StudioArtifactKind.SystemVerilog, "text/plain");
        var experimentSession = Session(rtlCandidate);
        var experimentInput = PhysicalWorkspaceProjection.FindRtlExperimentInput(experimentSession, false);
        check(experimentInput == new PhysicalRtlExperimentInput(rtlCandidate.Artifact.Id,
                  rtlCandidate.ActualSha256, rtlCandidate.ActualSize) &&
              PhysicalWorkspaceProjection.FindRtlExperimentInput(experimentSession, true) is null &&
              PhysicalWorkspaceProjection.FindRtlExperimentInput(Session(rtlCandidate, rtlCandidate), false) is null &&
              PhysicalWorkspaceProjection.FindRtlExperimentInput(Session(rtlCandidate with { ActualSha256 = DigestB }),
                  false) is null,
            "S08 experiment requires a unique, current, digest-bound RTL candidate");
        check(PhysicalWorkspaceProjection.IsExperimentTop("scalar_addw_preview") &&
              !PhysicalWorkspaceProjection.IsExperimentTop("") &&
              !PhysicalWorkspaceProjection.IsExperimentTop("top; proc") &&
              !PhysicalWorkspaceProjection.IsExperimentTop(new string('a', 129)),
            "S08 experiment requires an explicit simple top identifier");
        PhysicalWorkspaceData oneRtl = PhysicalWorkspaceProjection.Build(Session(rtlCandidate), false);
        check(Prerequisite(oneRtl, "Published RTL candidate").State == PhysicalPrerequisiteState.Inspected &&
              Prerequisite(oneRtl, "Published RTL candidate").Detail.Contains("remains a candidate", StringComparison.Ordinal) &&
              Prerequisite(oneRtl, "Published RTL candidate").Detail.Contains("no admitted top", StringComparison.Ordinal),
            "S08 exact RTL bytes are exposed as candidate only without top or Source/HWIR lineage");
        check(PhysicalWorkspaceProjection.Build(Session(rtlCandidate, rtlCandidate with
                { Artifact = rtlCandidate.Artifact with { Id = "rtl-2", RelativePath = "rtl-2.sv" } }), false)
                .Prerequisites[0].State == PhysicalPrerequisiteState.NotSupported &&
              PhysicalWorkspaceProjection.Build(Session(rtlCandidate with
                { Artifact = rtlCandidate.Artifact with { Sha256 = DigestB } }), false)
                .Prerequisites[0].State == PhysicalPrerequisiteState.NotSupported,
            "S08 ambiguous or altered RTL candidate cannot be selected by order or label");
        StudioWorkspaceSession incompleteRtlSession = Session(rtlCandidate) with
        {
            Artifacts = new[] { rtlCandidate }.Concat(Enumerable.Range(0,
                PhysicalWorkspaceProjection.MaxInspectedArtifacts).Select(i => Artifact(
                "rtl-extra" + i, StudioArtifactKind.VerificationReport, "application/json"))).ToArray()
        };
        check(Prerequisite(PhysicalWorkspaceProjection.Build(incompleteRtlSession, false),
                  "Published RTL candidate").State == PhysicalPrerequisiteState.Unknown &&
              Prerequisite(PhysicalWorkspaceProjection.Build(Session(rtlCandidate), true),
                  "Published RTL candidate").State == PhysicalPrerequisiteState.Stale,
            "S08 incomplete inventory and stale snapshot cannot claim complete/current RTL candidates");

        var netlist = Artifact("yosys", StudioArtifactKind.YosysNetlist, "application/json");
        var withNetlist = Session(netlist);
        var yosysOnly = PhysicalWorkspaceProjection.Build(withNetlist, false);
        check(yosysOnly.Prerequisites[1].State == PhysicalPrerequisiteState.Inspected &&
              yosysOnly.Prerequisites[2].State == PhysicalPrerequisiteState.NotSupported,
            "S08 manifest integrity and structural JSON admission remain separate");
        StudioYosysNetlistPreview netlistSummary = new("yosys", DigestA, 16,
            1, 2, 3, null);
        var summarizedNetlist = withNetlist with { YosysNetlistPreviews = [netlistSummary] };
        check(PhysicalWorkspaceProjection.Build(summarizedNetlist, false)
                  .Prerequisites[2].State == PhysicalPrerequisiteState.Inspected,
            "S08 exact bounded Yosys JSON summary satisfies structure inspection only");
        check(PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(summarizedNetlist, false) ==
                  netlistSummary &&
              PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(summarizedNetlist, true) is null,
            "S08 Yosys structural summary binds unique exact netlist and hides stale snapshots");
        StudioWorkspaceSession orphanYosysInspection = summarizedNetlist with
        {
            Project = summarizedNetlist.Project with { Artifacts = [] }
        };
        StudioWorkspaceSession changedYosysManifestEntry = summarizedNetlist with
        {
            Project = summarizedNetlist.Project with
            {
                Artifacts = [netlist.Artifact with { RelativePath = "different/netlist.json" }]
            }
        };
        StudioWorkspaceSession duplicateYosysManifestEntry = summarizedNetlist with
        {
            Project = summarizedNetlist.Project with { Artifacts = [netlist.Artifact, netlist.Artifact] }
        };
        check(PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(orphanYosysInspection, false) is null &&
              PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(changedYosysManifestEntry, false) is null &&
              PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(duplicateYosysManifestEntry, false) is null &&
              PhysicalWorkspaceProjection.Build(orphanYosysInspection, false).Prerequisites[1].State ==
                  PhysicalPrerequisiteState.NotSupported,
            "S08 Yosys structural summary requires one exact manifest-bound artifact entry");
        StudioWorkspaceSession incompleteNetlistSession = summarizedNetlist with
        {
            Artifacts = new[] { netlist }.Concat(Enumerable.Range(0,
                PhysicalWorkspaceProjection.MaxInspectedArtifacts).Select(i => Artifact(
                "extra" + i, StudioArtifactKind.VerificationReport, "application/json"))).ToArray()
        };
        check(PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(incompleteNetlistSession, false) is null &&
              PhysicalWorkspaceProjection.Build(incompleteNetlistSession, false).Prerequisites[2].State ==
                  PhysicalPrerequisiteState.Unknown,
            "S08 Yosys preview refuses uniqueness when the bounded artifact inventory is incomplete");
        StudioYosysNetlistPreview malformedSummary = new("yosys", DigestA, 16,
            null, null, null, "Yosys JSON is malformed or too deeply nested.");
        var malformedNetlist = PhysicalWorkspaceProjection.Build(withNetlist with
        {
            YosysNetlistPreviews = [malformedSummary]
        }, false);
        check(malformedNetlist.Prerequisites[1].State == PhysicalPrerequisiteState.Inspected &&
              malformedNetlist.Prerequisites[2].State == PhysicalPrerequisiteState.NotSupported &&
              malformedNetlist.Prerequisites[2].Detail.Contains("malformed", StringComparison.Ordinal),
            "S08 exact integrity does not turn malformed Yosys JSON into a structural prerequisite");
        StudioYosysNetlistPreview oversizedSummary = new("yosys", DigestA, 2 * 1024 * 1024 + 1,
            null, null, null, "Yosys JSON preview is limited to 2 MiB.");
        StudioArtifactInspection oversizedNetlistArtifact = Artifact("yosys",
            StudioArtifactKind.YosysNetlist, "application/json",
            declaredBytes: 2 * 1024 * 1024 + 1, observedBytes: 2 * 1024 * 1024 + 1);
        StudioWorkspaceSession oversizedNetlistSession = Session(oversizedNetlistArtifact) with
        {
            YosysNetlistPreviews = [oversizedSummary]
        };
        PhysicalWorkspaceData oversizedNetlist = PhysicalWorkspaceProjection.Build(oversizedNetlistSession, false);
        check(oversizedNetlist.Prerequisites[2].State == PhysicalPrerequisiteState.NotSupported &&
              oversizedNetlist.Prerequisites[2].Detail.Contains("2 MiB", StringComparison.Ordinal),
            "S08 oversized Yosys JSON remains outside structural admission");
        StudioYosysNetlistPreview forgedOversizedSummary = oversizedSummary with
        { Modules = 1, Ports = 2, Cells = 3, UnavailableReason = null };
        StudioWorkspaceSession forgedOversizedSummarySession = oversizedNetlistSession with
        { YosysNetlistPreviews = [forgedOversizedSummary] };
        StudioYosysNetlistPreview forgedNegativeCounts = netlistSummary with
        { Modules = -1 };
        StudioWorkspaceSession forgedNegativeCountsSession = withNetlist with
        { YosysNetlistPreviews = [forgedNegativeCounts] };
        check(!forgedOversizedSummary.HasSummary &&
              PhysicalWorkspaceProjection.Build(forgedOversizedSummarySession, false)
                  .Prerequisites[2].State == PhysicalPrerequisiteState.NotSupported &&
              !forgedNegativeCounts.HasSummary &&
              PhysicalWorkspaceProjection.Build(forgedNegativeCountsSession, false)
                  .Prerequisites[2].State == PhysicalPrerequisiteState.NotSupported,
            "S08 direct summary records cannot bypass size or nonnegative-count bounds");
        var wrongNetlistMime = Artifact("yosys-text", StudioArtifactKind.YosysNetlist, "text/plain");
        StudioWorkspaceSession wrongMimeWithPreview = Session(wrongNetlistMime) with
        {
            YosysNetlistPreviews = [netlistSummary with { ArtifactId = "yosys-text" }]
        };
        check(PhysicalWorkspaceProjection.Build(wrongMimeWithPreview, false)
                  .Prerequisites[2].State == PhysicalPrerequisiteState.NotSupported &&
              PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(wrongMimeWithPreview, false) is null,
            "S08 unsupported Yosys netlist media type fails structural admission");
        check(yosysOnly.Prerequisites[5].State == PhysicalPrerequisiteState.NotSupported &&
              !yosysOnly.HasAdmittedPhysicalReport && !yosysOnly.CanClaimSignoff,
            "S08 Yosys netlist cannot complete physical stage");
        check(StageAvailabilityProjector.For(StageId.Physical, withNetlist).Artifacts == 0,
            "S08 stage availability remains 0");

        var anotherNetlist = Artifact("yosys-other", StudioArtifactKind.YosysNetlist,
            declaredSha: DigestB, observedSha: DigestB);
        var multipleNetlists = PhysicalWorkspaceProjection.Build(
            Session(netlist, anotherNetlist), false);
        check(PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(
                  Session(netlist, anotherNetlist) with { YosysNetlistPreviews = [netlistSummary] }, false) is null,
            "S08 multiple netlists have no selected structural summary without producer binding");
        check(multipleNetlists.Prerequisites[1].State == PhysicalPrerequisiteState.NotSupported &&
              multipleNetlists.Prerequisites[1].Detail.Contains("target/run binding", StringComparison.Ordinal),
            "S08 distinct valid netlists remain ambiguous without exact target/run binding");
        check(PhysicalWorkspaceProjection.Build(Session(netlist, netlist), false)
                .Prerequisites[1].State == PhysicalPrerequisiteState.NotSupported,
            "S08 duplicate netlist entries cannot be admitted as unique");

        var report = Artifact("r1", StudioArtifactKind.VerificationReport,
            "opensta/wns-tns-text/v1");
        var candidate = PhysicalWorkspaceProjection.Build(Session(netlist, report), false);
        check(candidate.TotalReportCandidates == 1 &&
              candidate.ReportCandidates[0].Inspection.Contains("NoAdapter", StringComparison.Ordinal),
            "S08 inspected format hint is not admitted report");
        check(!candidate.CanCompareReports && !candidate.CanDisplayMetrics &&
              !candidate.CanClaimSignoff,
            "S08 units/corner/SDC/target missing disable comparison, PPA and signoff");
        check(candidate.Prerequisites[6].State == PhysicalPrerequisiteState.NotSupported,
            "S08 signoff cannot be inferred from a generic verification report");
        var previewSession = Session(report) with
        {
            PhysicalReportPreviews = [new("r1", DigestA, 16, "wns -1\ntns -2\n", null)]
        };
        var previewCandidate = PhysicalWorkspaceProjection.SearchCandidates(
            previewSession, false, "r1", 0).Rows.Single();
        check(PhysicalWorkspaceProjection.FindCapturedPreview(previewSession, previewCandidate, false)?.Text ==
              "wns -1\ntns -2\n" &&
              PhysicalWorkspaceProjection.FindCapturedPreview(previewSession, previewCandidate, true) is null,
            "S08 report text preview binds to current exact candidate and stale snapshots hide it");
        check(PhysicalWorkspaceProjection.FindCapturedPreview(previewSession,
                  previewCandidate with { ObservedSha256 = DigestB }, false) is null &&
              PhysicalWorkspaceProjection.FindCapturedPreview(previewSession,
                  previewCandidate with { Inspection = "NotSupported · ambiguous ID or digest" }, false) is null,
            "S08 report text preview refuses digest mismatch and ambiguous candidate selection");
        StudioWorkspaceSession orphanReportInspection = previewSession with
        {
            Project = previewSession.Project with { Artifacts = [] }
        };
        PhysicalReportCandidate orphanReportRow = PhysicalWorkspaceProjection.SearchCandidates(
            orphanReportInspection, false, "r1", 0).Rows.Single();
        check(orphanReportRow.Inspection.Contains("NotSupported", StringComparison.Ordinal) &&
              PhysicalWorkspaceProjection.FindCapturedPreview(orphanReportInspection,
                  orphanReportRow, false) is null,
            "S08 physical report candidates require exact unique manifest membership");
        StudioWorkspaceSession incompletePreviewSession = previewSession with
        {
            Artifacts = previewSession.Artifacts.Concat(Enumerable.Range(0,
                PhysicalWorkspaceProjection.MaxInspectedArtifacts).Select(i => Artifact(
                "preview-extra" + i, StudioArtifactKind.VerificationReport, "application/json"))).ToArray()
        };
        check(PhysicalWorkspaceProjection.FindCapturedPreview(incompletePreviewSession,
                  previewCandidate, false) is null,
            "S08 physical preview refuses uniqueness scans over an incomplete bounded inventory");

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
            .Prerequisites[1].State == PhysicalPrerequisiteState.NotSupported,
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

        var hiddenReport = Enumerable.Range(0, PhysicalWorkspaceProjection.MaxInspectedArtifacts)
            .Select(i => Artifact("generic" + i, StudioArtifactKind.VerificationReport, "application/json"))
            .Append(report).ToArray();
        var hiddenPhysical = PhysicalWorkspaceProjection.Build(Session(hiddenReport), false);
        check(hiddenPhysical.InventoryIncomplete && hiddenPhysical.TotalReportCandidates == 0 &&
              hiddenPhysical.Prerequisites[5].State == PhysicalPrerequisiteState.Unknown &&
              hiddenPhysical.Prerequisites[5].Detail.Contains("beyond the inspected prefix", StringComparison.Ordinal) &&
              PhysicalUiStrings.Translate(hiddenPhysical.Prerequisites[5].Detail, UiLanguage.Russian)
                  .Contains("за просмотренной частью", StringComparison.Ordinal),
            "S08 truncated manifest stays Unknown beyond the scan limit and translates its actionable detail");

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
        var scope = new PhysicalPinnedRun(session, 7, "sta-1", "net", netlistSha, 16,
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
        StudioWorkspaceSession incompleteSession = session with
        {
            Artifacts = session.Artifacts.Concat(Enumerable.Range(0,
                PhysicalWorkspaceProjection.MaxInspectedArtifacts).Select(i => Artifact(
                "physical-extra" + i, StudioArtifactKind.VerificationReport, "application/json"))).ToArray()
        };
        PhysicalObservationData incompleteObservations = PhysicalObservationProjection.Build(
            incompleteSession, 7, false, [bound1 with { Pins = scope with { AcceptedSession = incompleteSession } }]);
        check(incompleteObservations.Reports.Count == 0 && incompleteObservations.Rejections.Count == 1 &&
              incompleteObservations.Rejections[0].Contains("bounded physical inspection limit", StringComparison.Ordinal),
            "S08 host-pinned observations refuse to scan an oversized manifest inventory");
        StudioWorkspaceSession oversizedProjectInventory = session with
        {
            Project = session.Project with
            {
                Artifacts = [.. session.Project.Artifacts,
                    .. Enumerable.Range(0, PhysicalWorkspaceProjection.MaxInspectedArtifacts + 1)
                        .Select(i => new StudioArtifactReference("manifest-extra" + i,
                            StudioArtifactKind.DotGraph, "test-only/manifest-extra" + i + ".dot"))]
            }
        };
        PhysicalObservationData oversizedManifestObservations = PhysicalObservationProjection.Build(
            oversizedProjectInventory, 7, false,
            [bound1 with { Pins = scope with { AcceptedSession = oversizedProjectInventory } }]);
        check(oversizedManifestObservations.Reports.Count == 0 &&
              oversizedManifestObservations.Rejections.Single().Contains(
                  "bounded physical inspection limit", StringComparison.Ordinal),
            "S08 host-pinned observations reject oversized manifest even when inspection list is small");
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
        check(Project(scope with { NetlistBytes = 17 }).Reports.Count == 0,
            "S08 host netlist byte-length pin must match the accepted artifact");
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
        PhysicalObservationData ReprojectManifest(StudioWorkspaceSession changed) =>
            PhysicalObservationProjection.Build(changed, 7, false,
                [bound1 with { Pins = bound1.Pins with { AcceptedSession = changed } }]);
        var orphanReport = session with
        {
            Project = session.Project with
            { Artifacts = session.Project.Artifacts.Where(a => a.Id != report1.Artifact.Id).ToArray() }
        };
        var alteredReport = session with
        {
            Project = session.Project with
            {
                Artifacts = session.Project.Artifacts.Select(a => a.Id == report1.Artifact.Id
                    ? a with { MediaType = "opensta/other/v1" }
                    : a).ToArray()
            }
        };
        var duplicateReportId = session with
        {
            Project = session.Project with
            { Artifacts = [.. session.Project.Artifacts, report1.Artifact with { RelativePath = "other.json" }] }
        };
        var duplicateReportDigest = session with
        {
            Project = session.Project with
            { Artifacts = [.. session.Project.Artifacts, report1.Artifact with { Id = "sta-copy" }] }
        };
        check(ReprojectManifest(orphanReport).Reports.Count == 0 &&
              ReprojectManifest(alteredReport).Reports.Count == 0 &&
              ReprojectManifest(duplicateReportId).Reports.Count == 0 &&
              ReprojectManifest(duplicateReportDigest).Reports.Count == 0,
            "S08 report inspection must be a unique exact manifest member");
        var orphanNetlist = session with
        {
            Project = session.Project with
            { Artifacts = session.Project.Artifacts.Where(a => a.Id != netlist.Artifact.Id).ToArray() }
        };
        var alteredNetlist = session with
        {
            Project = session.Project with
            {
                Artifacts = session.Project.Artifacts.Select(a => a.Id == netlist.Artifact.Id
                    ? a with { Sha256 = sha('a') }
                    : a).ToArray()
            }
        };
        var duplicateNetlistId = session with
        {
            Project = session.Project with
            { Artifacts = [.. session.Project.Artifacts, netlist.Artifact with { RelativePath = "other-net.json" }] }
        };
        var duplicateNetlistDigest = session with
        {
            Project = session.Project with
            { Artifacts = [.. session.Project.Artifacts, netlist.Artifact with { Id = "net-copy" }] }
        };
        check(ReprojectManifest(orphanNetlist).Reports.Count == 0 &&
              ReprojectManifest(alteredNetlist).Reports.Count == 0 &&
              ReprojectManifest(duplicateNetlistId).Reports.Count == 0 &&
              ReprojectManifest(duplicateNetlistDigest).Reports.Count == 0,
            "S08 netlist inspection must be a unique exact manifest member");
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

    private static PhysicalPrerequisite Prerequisite(PhysicalWorkspaceData data, string name) =>
        data.Prerequisites.Single(item => item.Name == name);
}
