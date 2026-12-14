using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Presentation.External.Physical;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO.Compression;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Rtl;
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
        check(PhysicalUiStrings.Translate("Run SKY130 HD OpenROAD placement experiment", UiLanguage.Russian) ==
                  "Запустить эксперимент размещения OpenROAD для SKY130 HD" &&
              PhysicalUiStrings.Translate("Run SKY130 HD OpenROAD routing experiment", UiLanguage.Russian) ==
                  "Запустить эксперимент трассировки OpenROAD для SKY130 HD" &&
              PhysicalUiStrings.Translate("Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot", UiLanguage.Russian) ==
                  "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL" &&
              PhysicalUiStrings.Translate("OpenROAD router DRC metric SHA (not independent DRC)", UiLanguage.Russian) ==
                  "SHA метрики DRC самого маршрутизатора OpenROAD (не независимый DRC)" &&
              PhysicalUiStrings.Translate("Cancel OpenROAD routing experiment", UiLanguage.Russian) ==
                  "Отменить эксперимент трассировки OpenROAD" &&
              PhysicalUiStrings.Translate("OpenROAD WSL experiment runtime: ", UiLanguage.Russian) ==
                  "WSL runtime эксперимента OpenROAD: " &&
              PhysicalUiStrings.Translate("Declared WSL runtime identity; host rechecks it on run", UiLanguage.Russian)
                  .Contains("host перепроверит при запуске", StringComparison.Ordinal) &&
              PhysicalUiStrings.Translate("Cancel OpenROAD placement experiment", UiLanguage.Russian) ==
                  "Отменить эксперимент размещения OpenROAD" &&
              PhysicalUiStrings.Translate("OpenROAD experiment geometry", UiLanguage.Russian) ==
                  "Геометрия эксперимента OpenROAD" &&
              PhysicalUiStrings.Translate("Experimental STA worst path", UiLanguage.Russian) ==
                  "Худший путь экспериментального STA" &&
              PhysicalUiStrings.Translate("Experimental STA slack", UiLanguage.Russian) ==
                  "Slack экспериментального STA" &&
              PhysicalUiStrings.Translate("Experimental SDC SHA", UiLanguage.Russian) ==
                  "SHA экспериментального SDC",
            "S08 OpenROAD action, cancellation and test geometry labels are localized");
        check(PhysicalUiStrings.Translate("Save routed DEF and receipt bundle", UiLanguage.Russian) ==
                  "Сохранить routed DEF и receipt" &&
              PhysicalUiStrings.Translate("Save bounded OpenROAD route and receipt ZIP bundle", UiLanguage.Russian) ==
                  "Сохранить ограниченный ZIP-пакет маршрута OpenROAD и receipt",
            "S08 explicit bounded route-bundle export is localized");
        check(PhysicalUiStrings.Translate("Estimate SKY130 HD standard-cell area", UiLanguage.Russian) ==
                  "Оценить площадь стандартных ячеек SKY130 HD" &&
              PhysicalUiStrings.Translate("SKY130 HD Liberty area estimate", UiLanguage.Russian) ==
                  "Оценка площади по SKY130 HD Liberty",
            "S08 SKY130 HD Liberty area action and result mode are localized");

        check(PhysicalUiStrings.Translate("Run synthetic activity power experiment", UiLanguage.Russian) ==
                  "Запустить эксперимент мощности по синтетической активности" &&
              PhysicalUiStrings.Translate("Cancel power experiment", UiLanguage.Russian) ==
                  "Отменить эксперимент мощности" &&
              PhysicalUiStrings.Translate("Activity receipt SHA", UiLanguage.Russian) == "SHA receipt активности",
            "S08 fixed Core synthetic activity power action, cancellation and evidence labels are localized");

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
        check(PhysicalExperimentSummary.YosysCells(completedHx).Count > 0 &&
            PhysicalExperimentSummary.YosysCells(completedHx with { Status = ToolRunStatus.Blocked }).Count == 0,
            "Physical workspace synthesis table uses only completed experiment results");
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

        var completedOpenRoad = new OpenRoadWslPhysicalResult(ToolRunStatus.CompletedUnqualified,
            "SKY130 HD ROUTING EXPERIMENT · arbitrary 100×100 µm test die · no target timing acceptance/PEX/signoff · lineage Unmapped",
            "scalar_addw.sample.sv", "scalar_addw_preview", DigestA, DigestB, DigestA, DigestB,
            "26Q2-1164-g08f67ee5ec", DigestA, DigestB, DigestA, DigestA, DigestB, DigestA,
            "{\"flow__errors__count\":0}", 982.192, 7807.49, 12.5801, 150, 150, 0,
            DigestA, DigestB,
            "Startpoint: a[0]\nEndpoint: result[0]\nPath Group: CW_EXPERIMENTAL_VIRTUAL\nslack (MET) 8.25", 8.25,
            "a[0]", "result[0]")
        {
            TapCellCount = 102,
            TapCellMaster = "sky130_fd_sc_hd__tapvpwrvgnd_1",
            TapCellDistanceMicrons = 14,
            TapCellPowerGroundConnectionCount = 102,
            TapCellSpecialNetDefReferenceCount = 0,
            TapCellSpecialNetDefWildcardMappingCount = 2,
            PhysicalRecipeSha256 = DigestB,
            WellContinuityFillerCellCount = 915,
            WellContinuityFillerCellMasters = "sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8",
            PdnSpecialNetCount = 2,
            PdnStripeSegmentCount = 327
        };
        string openRoadDisplay = PhysicalExperimentSummary.OpenRoad(completedOpenRoad);
        check(openRoadDisplay.Contains("mapped cell area=982.192 µm²", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("test core=7807.49 µm²", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("placement utilization=12.5801%", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("mapped/placed cells=150/150", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("placement failures=0", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("inserted tapcells=102 master=sky130_fd_sc_hd__tapvpwrvgnd_1 spacing=14 µm", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("row gap filler cells (NWELL continuity experiment)=915 masters=sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("OpenROAD DB VDD/VSS-connected tapcells=102/102", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("DEF wildcard VPWR/VGND mappings=2; explicit tap PG refs in DEF SPECIALNETS=0", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("experimental internal VDD/VSS PDN grid=2 special nets / 327 stripe segments; no package/board connection", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("OpenROAD script SHA-256=" + DigestB, StringComparison.Ordinal) &&
              openRoadDisplay.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("lineage Unmapped", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("sample-only virtual-clock STA smoke: a[0] → result[0] worst path slack=8.25 ns", StringComparison.Ordinal) &&
              openRoadDisplay.Contains("SDC assumptions SHA-256=" + DigestA, StringComparison.Ordinal) &&
              openRoadDisplay.Contains("timing report SHA-256=" + DigestB, StringComparison.Ordinal) &&
              openRoadDisplay.Contains("no target timing acceptance/PEX/signoff", StringComparison.Ordinal) &&
              openRoadDisplay.Contains(DigestA, StringComparison.Ordinal) &&
              PhysicalExperimentSummary.OpenRoad(completedOpenRoad with { CellAreaUm2 = null })
                  .Contains("mapped cell area=", StringComparison.Ordinal) == false,
            "S08 OpenROAD receipt renders measured cell/test geometry, all pinned identities and unqualified limits");

        OpenRoadWslPhysicalResult routedOpenRoad = completedOpenRoad with
        {
            RoutingWireLengthReport = "Global route: wirelength=8321 DBU, vias=953; detailed route: wirelength=6161 DBU, vias=995; final router-reported DRC errors=0",
            RoutingGuideCoverageSha256 = DigestB,
            RoutingDrcMetricSummary = "OpenROAD pinned metrics route__drc_errors=0",
            RoutingDrcMetricSummarySha256 = DigestA
        };
        string routedOpenRoadDisplay = PhysicalExperimentSummary.OpenRoad(routedOpenRoad);
        check(routedOpenRoadDisplay.Contains("Global route: wirelength=8321 DBU", StringComparison.Ordinal) &&
              routedOpenRoadDisplay.Contains("final router-reported DRC errors=0", StringComparison.Ordinal) &&
              routedOpenRoadDisplay.Contains("OpenROAD router self-reported DRC metric (independent DRC NotRun)", StringComparison.Ordinal) &&
              routedOpenRoadDisplay.Contains("guide coverage SHA=" + DigestB, StringComparison.Ordinal) &&
              routedOpenRoadDisplay.Contains("DRC metric SHA=" + DigestA, StringComparison.Ordinal),
            "S08 OpenROAD route receipt renders router metrics and retains unqualified limits");

        var completedPower = completedOpenRoad with
        {
            ActivityVcdSha256 = DigestA,
            ActivityReceiptSha256 = DigestB,
            ActivityAnnotationReport = "Annotated 192 primary port bits; propagated activity through combinational logic.",
            PowerReport = "Group Internal Switching Leakage Total\nTotal 1.487902e-04 1.888079e-04 3.245356e-10 3.375984e-04 100.0%",
            DirectVcdAnnotatedPinCount = 192,
            UnannotatedCellPinCount = 505
        };
        string powerDisplay = PhysicalExperimentSummary.Power(completedPower);
        check(powerDisplay.Contains("synthetic vector activity estimate only", StringComparison.Ordinal) &&
              powerDisplay.Contains("synthetic vector activity estimate total=0.3375984 mW", StringComparison.Ordinal) &&
              powerDisplay.Contains("direct annotation=192/192 top-level bits", StringComparison.Ordinal) &&
              powerDisplay.Contains("unannotated standard-cell pins=505", StringComparison.Ordinal) &&
              powerDisplay.Contains("inserted tapcells=102 master=sky130_fd_sc_hd__tapvpwrvgnd_1 spacing=14 µm", StringComparison.Ordinal) &&
              powerDisplay.Contains("row gap filler cells (NWELL continuity experiment)=915 masters=sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8", StringComparison.Ordinal) &&
              powerDisplay.Contains("OpenROAD DB VDD/VSS-connected tapcells=102/102", StringComparison.Ordinal) &&
              powerDisplay.Contains("DEF wildcard VPWR/VGND mappings=2; explicit tap PG refs in DEF SPECIALNETS=0", StringComparison.Ordinal) &&
              powerDisplay.Contains("experimental internal VDD/VSS PDN grid=2 special nets / 327 stripe segments; no package/board connection", StringComparison.Ordinal) &&
              powerDisplay.Contains("OpenROAD script SHA-256=" + DigestB, StringComparison.Ordinal) &&
              powerDisplay.Contains("lineage Unmapped", StringComparison.Ordinal),
            "S08 power receipt shows activity limits and remains an unmapped synthetic estimate");

        var completedNextpnr = new NextpnrWslPhysicalResult(ToolRunStatus.CompletedUnqualified,
            "BOARDLESS EXPERIMENT · HX8K candidate / CT256 · all 128 IOs unconstrained",
            "scalar_addw.sample.sv", "scalar_addw_preview", DigestA, DigestB,
            "nextpnr-ice40 0.9-3", DigestA, DigestB, DigestA, DigestB, DigestA,
            "{\"utilization\":{\"ICESTORM_LC\":{\"used\":34,\"available\":7680}," +
            "\"SB_IO\":{\"used\":128,\"available\":256}," +
            "\"ICESTORM_RAM\":{\"used\":0,\"available\":32}," +
            "\"ICESTORM_PLL\":{\"used\":0,\"available\":2}}}");
        check(PhysicalExperimentSummary.NextpnrResources(completedNextpnr).Count > 0 &&
            PhysicalExperimentSummary.NextpnrResources(completedNextpnr with { ReportJson = "{}" }).Count == 0 &&
            PhysicalExperimentSummary.NextpnrResources(completedNextpnr with { Status = ToolRunStatus.Cancelled }).Count == 0 &&
            PhysicalExperimentSummary.NextpnrResources(completedNextpnr with
                { ReportJson = """{"utilization":{"ICESTORM_LC":{"used":4,"available":2}}}""" }).Count == 0,
            "Physical workspace FPGA resource table fails closed for missing, cancelled and invalid counts");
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
        var handoffId = new RtlDocumentIdentity(experimentSession.Project.ProjectId, 7, rtlCandidate.Artifact.Id, rtlCandidate.ActualSha256);
        var handoff = RtlPhysicalHandoff.Capture(experimentSession, 7, handoffId, new RtlTextMarker(2, "module scalar_addw( // origin"), false);
        check(handoff is not null && handoff.TopHint == "scalar_addw" && handoff.IsCurrent(experimentSession, 7, false) &&
              !handoff.IsCurrent(experimentSession, 8, false) && !handoff.IsCurrent(experimentSession, 7, true) &&
              !handoff.IsCurrent(Session(rtlCandidate), 7, false) &&
              RtlPhysicalHandoff.Capture(experimentSession, 7, handoffId with { Sha256 = DigestB }, new RtlTextMarker(2, "module scalar_addw("), false) is null,
            "S08 lexical top hint is bound to the exact session, revision, artifact and digest");
        check(RtlPhysicalHandoff.SimpleModuleHint("module abc") is null &&
              RtlPhysicalHandoff.SimpleModuleHint("module automatic foo(") is null &&
              RtlPhysicalHandoff.SimpleModuleHint("module static foo(") is null &&
              RtlPhysicalHandoff.SimpleModuleHint("module x$bad(") is null &&
              RtlPhysicalHandoff.SimpleModuleHint("interface foo(") is null &&
              RtlPhysicalHandoff.SimpleModuleHint("module foo #(parameter N=1)") == "foo",
            "S08 lexical hint requires a terminated simple module name and rejects modifiers");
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

        string csharpRtlText = "// generated candidate\nmodule hls_add(input logic [31:0] a);\nendmodule\n";
        byte[] csharpRtlBytes = Encoding.UTF8.GetBytes(csharpRtlText);
        string csharpRtlSha = Convert.ToHexString(SHA256.HashData(csharpRtlBytes));
        StudioArtifactInspection csharpRtl = Artifact("rtl-csharp-add", StudioArtifactKind.SystemVerilog,
            "text/plain", csharpRtlSha, csharpRtlSha, csharpRtlBytes.Length, csharpRtlBytes.Length);
        StudioArtifactInspection otherRootRtl = Artifact("rtl-csharp-other", StudioArtifactKind.SystemVerilog,
            "text/plain", DigestB, DigestB);
        StudioCSharpHlsRoot csharpRoot = new("root-add", "CandidateHwirPublished", "CWHLS0000",
            "Scalar HWIR candidate validated.", "hls_add", "hwir-add", DigestA, DigestA,
            "CandidateOnly", "Unmapped", csharpRtl.Artifact.Id, csharpRtlSha, "CWHLS0000", "");
        StudioWorkspaceSession multiRootSession = Session(csharpRtl, otherRootRtl) with
        {
            CSharpHlsDesignIndex = new(CSharpHlsDesignIndexReader.SchemaV2, "csharp-snapshot",
                DigestA, csharpRoot.RootId, [csharpRoot]),
            SelectedCSharpHlsRootId = csharpRoot.RootId,
            RtlPreviews = [new(csharpRtl.Artifact.Id, csharpRtl.AbsolutePath, csharpRtlSha,
                true, csharpRtlBytes.Length, csharpRtlText, null)]
        };
        PhysicalRtlExperimentInput? selectedCsharpRootRtl =
            PhysicalWorkspaceProjection.FindRtlExperimentInput(multiRootSession, false);
        PhysicalWorkspaceData selectedCsharpRootPhysical = PhysicalWorkspaceProjection.Build(multiRootSession, false);
        check(selectedCsharpRootRtl is { ArtifactId: "rtl-csharp-add", ProducerRootId: "root-add", ProducerTop: "hls_add" } &&
              Prerequisite(selectedCsharpRootPhysical, "Published RTL candidate").State == PhysicalPrerequisiteState.Inspected &&
              Prerequisite(selectedCsharpRootPhysical, "Published RTL candidate").Detail.Contains("target-bound constraints/library", StringComparison.Ordinal) &&
              Prerequisite(selectedCsharpRootPhysical, "Constraints / SDC").State == PhysicalPrerequisiteState.Unknown &&
              Prerequisite(selectedCsharpRootPhysical, "Libraries / corners").State == PhysicalPrerequisiteState.Unknown,
            "S08 selected Core HLS root resolves its exact RTL/top across a multi-root publication without inventing physical pins");
        check(PhysicalWorkspaceProjection.FindRtlExperimentInput(multiRootSession with
                { SelectedCSharpHlsRootId = "unknown-root" }, false) is null &&
              PhysicalWorkspaceProjection.FindRtlExperimentInput(multiRootSession with
                { RtlPreviews = [new(csharpRtl.Artifact.Id, csharpRtl.AbsolutePath, csharpRtlSha,
                    true, csharpRtlBytes.Length, csharpRtlText.Replace("hls_add", "wrong_top", StringComparison.Ordinal), null)] }, false) is null,
            "S08 selected Core HLS root refuses unknown selection and producer-top/RTL marker mismatch");

        // TEST ONLY: even one valid publication-wide RTL artifact cannot stand
        // in for a missing, ambiguous, refused or mismatched explicit root.
        StudioWorkspaceSession singleRootSession = multiRootSession with
        {
            Project = Session(csharpRtl).Project,
            Artifacts = [csharpRtl]
        };
        check(PhysicalWorkspaceProjection.FindRtlExperimentInput(singleRootSession, false) is
                { ProducerRootId: "root-add", ProducerTop: "hls_add" } &&
              PhysicalWorkspaceProjection.Build(singleRootSession, false).Prerequisites[0].State ==
                  PhysicalPrerequisiteState.Inspected,
            "S08 unique exact selected root remains inspectable as a candidate");
        StudioWorkspaceSession WithPhysicalRoot(StudioCSharpHlsRoot changed) => singleRootSession with
        {
            CSharpHlsDesignIndex = singleRootSession.CSharpHlsDesignIndex! with { Roots = [changed] }
        };
        foreach (var refusedPhysicalSelection in new[]
        {
            singleRootSession with { SelectedCSharpHlsRootId = "unknown-root" },
            singleRootSession with { SelectedCSharpHlsRootId = null },
            singleRootSession with { SelectedCSharpHlsRootId = "" },
            singleRootSession with { CSharpHlsDesignIndex = null },
            singleRootSession with
            {
                CSharpHlsDesignIndex = singleRootSession.CSharpHlsDesignIndex! with
                    { Roots = [csharpRoot, csharpRoot] }
            },
            WithPhysicalRoot(csharpRoot with { Status = "Refused" }),
            WithPhysicalRoot(csharpRoot with { RtlStatus = "NotRun" }),
            WithPhysicalRoot(csharpRoot with { RtlSha256 = DigestB }),
            WithPhysicalRoot(csharpRoot with { ModuleName = "wrong_top" }),
            singleRootSession with { RtlPreviews = [] },
            singleRootSession with
                { RtlPreviews = [singleRootSession.RtlPreviews![0] with { HasDeclaredDigest = false }] },
            singleRootSession with
                { RtlPreviews = [singleRootSession.RtlPreviews![0] with { AbsolutePath = "test-only/wrong-rtl" }] },
            singleRootSession with
                { RtlPreviews = [singleRootSession.RtlPreviews![0],
                    singleRootSession.RtlPreviews![0] with { Sha256 = DigestB }] },
            singleRootSession with
                { RtlPreviews = [singleRootSession.RtlPreviews![0],
                    singleRootSession.RtlPreviews![0] with { Size = csharpRtlBytes.Length + 1 }] }
        })
        {
            PhysicalWorkspaceData refusedPhysical = PhysicalWorkspaceProjection.Build(refusedPhysicalSelection, false);
            check(PhysicalWorkspaceProjection.FindRtlExperimentInput(refusedPhysicalSelection, false) is null &&
                  refusedPhysical.Prerequisites[0].State == PhysicalPrerequisiteState.NotSupported &&
                  refusedPhysical.Prerequisites[0].Detail.Contains("no publication-wide fallback", StringComparison.Ordinal) &&
                  !refusedPhysical.CanClaimSignoff,
                "S08 explicit unresolved root refuses without throwing or falling back to unique publication RTL");
        }
        // TEST ONLY: two real marker names in the same digest-bound document
        // do not let an S05 handoff replace the producer-selected top.
        string multiModuleText = csharpRtlText + "module helper();\nendmodule\n";
        byte[] multiModuleBytes = Encoding.UTF8.GetBytes(multiModuleText);
        string multiModuleSha = Convert.ToHexString(SHA256.HashData(multiModuleBytes));
        StudioArtifactInspection multiModuleRtl = Artifact(csharpRtl.Artifact.Id,
            StudioArtifactKind.SystemVerilog, "text/plain", multiModuleSha, multiModuleSha,
            multiModuleBytes.Length, multiModuleBytes.Length);
        StudioWorkspaceSession multiModuleSession = WithPhysicalRoot(csharpRoot with
            { RtlSha256 = multiModuleSha }) with
        {
            Project = Session(multiModuleRtl).Project,
            Artifacts = [multiModuleRtl],
            RtlPreviews = [new(multiModuleRtl.Artifact.Id, multiModuleRtl.AbsolutePath,
                multiModuleSha, true, multiModuleBytes.Length, multiModuleText, null)]
        };
        var rootDocument = new RtlDocumentIdentity(multiModuleSession.Project.ProjectId, 7,
            multiModuleRtl.Artifact.Id, multiModuleSha);
        var selectedTopHandoff = RtlPhysicalHandoff.Capture(multiModuleSession, 7, rootDocument,
            new RtlTextMarker(2, "module hls_add("), false);
        check(selectedTopHandoff is not null && selectedTopHandoff.IsCurrent(multiModuleSession, 7, false) &&
              RtlPhysicalHandoff.Capture(multiModuleSession, 7, rootDocument,
                  new RtlTextMarker(4, "module helper("), false) is null &&
              !(selectedTopHandoff with { TopHint = "helper" }).IsCurrent(multiModuleSession, 7, false),
            "S08 selected Core top cannot be replaced by another lexical module hint");
        var selectedInput = PhysicalWorkspaceProjection.FindRtlExperimentInput(multiModuleSession, false);
        var legacyInput = PhysicalWorkspaceProjection.FindRtlExperimentInput(Session(multiModuleRtl), false);
        check(selectedInput is not null && legacyInput is not null &&
              PhysicalWorkspaceProjection.ResolveExperimentTop(selectedInput, "helper", "helper") == "hls_add" &&
              PhysicalWorkspaceProjection.ResolveExperimentTop(selectedInput, "", null) == "hls_add" &&
              PhysicalWorkspaceProjection.ResolveExperimentTop(legacyInput, "manual", "hint") == "manual" &&
              PhysicalWorkspaceProjection.ResolveExperimentTop(legacyInput, "", "hint") == "" &&
              PhysicalWorkspaceProjection.ResolveExperimentTop(legacyInput, null, "hint") == "hint" &&
              PhysicalWorkspaceProjection.ResolveExperimentTop(null, "old", "old") == "",
            "S08 setup top respects selected Core subject, current legacy draft and unavailable input");

        // The text index may cover the whole document while its marker list
        // is saturated. A hidden duplicate must not look like a unique top.
        string saturatedText = csharpRtlText + string.Concat(Enumerable.Range(0,
            RtlIndexedTextProjection.MaxTextMarkers).Select(i => "module extra_" + i + "();\nendmodule\n")) +
            "module hls_add();\nendmodule\n";
        byte[] saturatedBytes = Encoding.UTF8.GetBytes(saturatedText);
        string saturatedSha = Convert.ToHexString(SHA256.HashData(saturatedBytes));
        StudioArtifactInspection saturatedRtl = Artifact(csharpRtl.Artifact.Id,
            StudioArtifactKind.SystemVerilog, "text/plain", saturatedSha, saturatedSha,
            saturatedBytes.Length, saturatedBytes.Length);
        var saturatedSession = WithPhysicalRoot(csharpRoot with { RtlSha256 = saturatedSha }) with
        {
            Project = Session(saturatedRtl).Project,
            Artifacts = [saturatedRtl],
            RtlPreviews = [new(saturatedRtl.Artifact.Id, saturatedRtl.AbsolutePath, saturatedSha,
                true, saturatedBytes.Length, saturatedText, null)]
        };
        check(PhysicalWorkspaceProjection.FindRtlExperimentInput(saturatedSession, false) is null &&
              PhysicalWorkspaceProjection.Build(saturatedSession, false).Prerequisites[0].State ==
                  PhysicalPrerequisiteState.NotSupported,
            "S08 saturated marker inventory cannot establish candidate top uniqueness");

        check(PhysicalWorkspaceProjection.FindRtlExperimentInput(singleRootSession, true) is null &&
              PhysicalWorkspaceProjection.Build(singleRootSession, true).Prerequisites[0].State ==
                  PhysicalPrerequisiteState.Stale,
            "S08 stale selected root remains stale, not current candidate or signoff");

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

        // The direct preview boundary must reproduce the passive inventory
        // checks, not rely on the caller's "Inspected" presentation string.
        foreach (PhysicalReportCandidate forged in new[]
        {
            previewCandidate with { Format = "nextpnr/fpga-text/v1" },
            previewCandidate with { RelativePath = "other/path" },
            previewCandidate with { DeclaredSha256 = DigestB },
            previewCandidate with { DeclaredBytes = 17 },
            previewCandidate with { Inspection = "Inspected bytes only (forged)" }
        })
            check(PhysicalWorkspaceProjection.FindCapturedPreview(previewSession, forged, false) is null,
                "S08 direct report preview refuses contradictory candidate metadata");

        StudioPhysicalReportPreview validPreview = previewSession.PhysicalReportPreviews!.Single();
        foreach (var conflicting in new[]
        {
            validPreview with { Sha256 = DigestB },
            validPreview with { Size = 17 },
            validPreview
        })
            check(PhysicalWorkspaceProjection.FindCapturedPreview(previewSession with
                { PhysicalReportPreviews = [validPreview, conflicting] }, previewCandidate, false) is null,
                "S08 report preview identity must be unique before filtering pins");

        var duplicateDigestSession = Session(report, Artifact("r2", StudioArtifactKind.VerificationReport,
            "nextpnr/fpga-text/v1")) with { PhysicalReportPreviews = [validPreview] };
        check(PhysicalWorkspaceProjection.FindCapturedPreview(duplicateDigestSession, previewCandidate, false) is null,
            "S08 direct preview cannot bypass duplicate physical digest refusal across formats");

        StudioPhysicalReportPreview[] reportPreviewLimit = [validPreview,
            ..Enumerable.Range(0, PhysicalWorkspaceProjection.MaxPhysicalReportPreviews - 1)
                .Select(i => validPreview with { ArtifactId = "preview-extra-" + i })];
        check(PhysicalWorkspaceProjection.FindCapturedPreview(previewSession with
                { PhysicalReportPreviews = reportPreviewLimit }, previewCandidate, false) == validPreview &&
              PhysicalWorkspaceProjection.FindCapturedPreview(previewSession with
                { PhysicalReportPreviews = [..reportPreviewLimit, validPreview with { ArtifactId = "extra" }] },
                    previewCandidate, false) is null,
            "S08 exact report preview-slot boundary permits only bounded inventory");
        check(PhysicalWorkspaceProjection.FindCapturedPreview(previewSession with
                { PhysicalReportPreviews = [validPreview with { Text = new string('x', 256 * 1024 + 1) }] },
                    previewCandidate, false) is null &&
              PhysicalWorkspaceProjection.FindCapturedPreview(previewSession with
                { PhysicalReportPreviews = [validPreview with { UnavailableReason = "refused" }] },
                    previewCandidate, false) is null,
            "S08 direct preview refuses oversized or contradictory decoded text");

        foreach (var conflicting in new[]
        {
            netlistSummary with { Sha256 = DigestB },
            netlistSummary with { Size = 17 },
            netlistSummary
        })
            check(PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(summarizedNetlist with
                { YosysNetlistPreviews = [netlistSummary, conflicting] }, false) is null,
                "S08 Yosys preview identity must be unique before filtering pins");
        StudioYosysNetlistPreview[] yosysPreviewLimit = [netlistSummary,
            ..Enumerable.Range(0, PhysicalWorkspaceProjection.MaxYosysNetlistPreviews - 1)
                .Select(i => netlistSummary with { ArtifactId = "netlist-extra-" + i })];
        check(PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(summarizedNetlist with
                { YosysNetlistPreviews = yosysPreviewLimit }, false) == netlistSummary &&
              PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(summarizedNetlist with
                { YosysNetlistPreviews = [..yosysPreviewLimit, netlistSummary with { ArtifactId = "extra" }] },
                    false) is null,
            "S08 exact Yosys preview-slot boundary permits only bounded inventory");

        var manifestOnlyExtra = Enumerable.Range(0, PhysicalWorkspaceProjection.MaxInspectedArtifacts)
            .Select(i => Artifact("manifest-extra-" + i, StudioArtifactKind.VerificationReport,
                "application/json").Artifact).ToArray();
        var oversizedManifestReport = previewSession with
        {
            Project = previewSession.Project with { Artifacts = [report.Artifact, ..manifestOnlyExtra] }
        };
        var incompleteManifestData = PhysicalWorkspaceProjection.Build(oversizedManifestReport, false);
        var incompleteManifestSearch = PhysicalWorkspaceProjection.SearchCandidates(
            oversizedManifestReport, false, "", 0);
        check(incompleteManifestData.InventoryIncomplete &&
              incompleteManifestSearch.Incomplete &&
              incompleteManifestSearch.Rows.Single().Inspection.StartsWith("Unknown", StringComparison.Ordinal) &&
              PhysicalWorkspaceProjection.FindCapturedPreview(oversizedManifestReport, previewCandidate, false) is null,
            "S08 oversized manifest alone suppresses report uniqueness and preserves incomplete prefix diagnostic");
        var oversizedManifestNetlist = summarizedNetlist with
        {
            Project = summarizedNetlist.Project with { Artifacts = [netlist.Artifact, ..manifestOnlyExtra] }
        };
        check(PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(oversizedManifestNetlist, false) is null &&
              PhysicalWorkspaceProjection.Build(oversizedManifestNetlist, false).Prerequisites[2].State ==
                  PhysicalPrerequisiteState.Unknown,
            "S08 oversized manifest alone suppresses Yosys structure");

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
        var inventorySession = Session(report, sameHash);
        var inventoryKey = new PhysicalProjectionKey(inventorySession, 7, false);
        var sameInventoryKey = new PhysicalProjectionKey(inventorySession, 7, false);
        check(inventoryKey.Equals(sameInventoryKey) && ((object)inventoryKey).Equals(sameInventoryKey) &&
              inventoryKey.GetHashCode() == sameInventoryKey.GetHashCode(),
            "S08 passive inventory memo key stable for same accepted identity");
        check(!inventoryKey.Equals(new PhysicalProjectionKey(inventorySession with { }, 7, false)) &&
              !inventoryKey.Equals(new PhysicalProjectionKey(inventorySession, 8, false)) &&
              !inventoryKey.Equals(new PhysicalProjectionKey(inventorySession, 7, true)) &&
              !inventoryKey.Equals(new PhysicalProjectionKey(null, 7, false)),
            "S08 passive inventory memo key invalidates replacement, epoch, stale, no project");
        var indexedInventory = inventoryKey.BuildInventory();
        check(indexedInventory.Search("r2", 0).Rows.Single().Inspection.Contains("ambiguous", StringComparison.Ordinal) &&
              indexedInventory.Search("", 99).TotalMatches == 2 &&
              indexedInventory.Search("not-present", 0).Rows.Count == 0 &&
              indexedInventory.Search(new string('x', 129), 0).QueryTooLong,
            "S08 reusable inventory preserves global duplicate and query semantics across pages");
        var mixedId = Artifact(report.Artifact.Id, StudioArtifactKind.SystemVerilog, "text/plain");
        check(PhysicalWorkspaceProjection.BuildCandidateInventory(Session(report, mixedId), false)
                .Search("", 0).Rows.Single().Inspection.Contains("not an exact unique", StringComparison.Ordinal),
            "S08 indexed membership detects duplicate identity outside physical candidates");
        var duplicateManifest = inventorySession with
        {
            Project = inventorySession.Project with { Artifacts = [report.Artifact, report.Artifact, sameHash.Artifact] }
        };
        check(PhysicalWorkspaceProjection.BuildCandidateInventory(
                duplicateManifest with { Artifacts = [report] }, false).Search("", 0).Rows.Single()
                .Inspection.Contains("not an exact unique", StringComparison.Ordinal),
            "S08 indexed membership rejects manifest-only duplicate");
        var staleInventory = new PhysicalProjectionKey(inventorySession, 7, true).BuildInventory();
        check(staleInventory.Search("", 0).Rows.All(r => r.Inspection.StartsWith("Stale", StringComparison.Ordinal)) &&
              !new PhysicalProjectionKey(inventorySession, 7, true).BuildSummary().CanClaimSignoff &&
              new PhysicalProjectionKey(null, 7, false).BuildInventory().Search("", 0).Rows.Count == 0,
            "S08 stale and missing inventory cannot retain admitted observations");
        var selected = new PhysicalCandidateSelection(withNetlist, 7, "test-key");
        check(!selected.IsCurrent(Session(netlist), 7, false, null) &&
              !selected.IsCurrent(withNetlist, 8, false, null) &&
              !selected.IsCurrent(withNetlist, 7, true, null),
            "S08 candidate selection cannot escape epoch or stale snapshot");
        VerifyOpenRoadRouteBundleExport(check);
        PinnedReportsSmoke(check);
    }

    private static void VerifyOpenRoadRouteBundleExport(Action<bool, string> check)
    {
        var scratch = Directory.CreateTempSubdirectory("cw-route-bundle-smoke-");
        string projectDirectory = Path.Combine(scratch.FullName, "project");
        string outputDirectory = Path.Combine(scratch.FullName, "exports");
        Directory.CreateDirectory(projectDirectory);
        Directory.CreateDirectory(outputDirectory);
        string projectPath = Path.Combine(projectDirectory, "studio.project.json");
        File.WriteAllText(projectPath, "{}");

        static string Sha(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        const string routeText = "VERSION 5.8 ;\nDESIGN scalar_addw_preview ;\nEND DESIGN\n";
        const string metrics = "{\"design\":\"scalar_addw_preview\"}";
        const string timing = "Startpoint: in\nEndpoint: out\nslack -1.25\n";
        const string routing = "Global route: wirelength=10 DBU\n";
        const string drc = "route__drc_errors=0\n";
        const string coverage = "guide coverage: complete\n";
        const string wirelength = "detailed route: wirelength=10 DBU\n";
        var result = new OpenRoadWslPhysicalResult(ToolRunStatus.CompletedUnqualified,
            "Sample-only; qualification remains unqualified.",
            ArtifactId: "sample-rtl", Top: "scalar_addw_preview", SourceSha256: DigestA,
            NetlistSha256: DigestB, YosysSha256: DigestA, YosysRuntimeIdentitySha256: DigestB,
            OpenRoadVersion: "OpenROAD test", OpenRoadSha256: DigestA,
            OpenRoadRuntimeIdentitySha256: DigestB, LibertySha256: DigestA,
            TechnologyLefSha256: DigestB, CellLefSha256: DigestA,
            MetricsSha256: Sha(metrics), MetricsJson: metrics, CellAreaUm2: 12.5,
            CoreAreaUm2: 100, UtilizationPercent: 12.5, CellCount: 2, PlacedCellCount: 2,
            PlacementFailures: 0, TimingConstraintsSha256: DigestB,
            TimingReportSha256: Sha(timing), TimingReport: timing,
            ExperimentalWorstPathSlackNs: -1.25, ExperimentalStartpoint: "in", ExperimentalEndpoint: "out",
            RoutingReport: routing, RoutingReportSha256: Sha(routing),
            RoutingDrcMetricSummary: drc, RoutingDrcMetricSummarySha256: Sha(drc),
            RoutingGuideCoverage: coverage, RoutingGuideCoverageSha256: Sha(coverage),
            RoutingWireLengthReport: wirelength, RoutingWireLengthReportSha256: Sha(wirelength),
            RoutingDefText: routeText, RoutingDefSha256: Sha(routeText), PhysicalRecipeSha256: DigestA,
            TapCellCount: 1, WellContinuityFillerCellCount: 1, PdnSpecialNetCount: 2,
            PdnStripeSegmentCount: 1, TapCellPowerGroundConnectionCount: 1,
            TapCellSpecialNetDefWildcardMappingCount: 2);

        var routeSession = Session(Artifact("sample-rtl", StudioArtifactKind.SystemVerilog));
        var input = new PhysicalRtlExperimentInput("sample-rtl", DigestA, 16);
        var gate = new PhysicalRouteExportGate();
        var scope = gate.Resolve(routeSession, 7, false, input, result.Top, result);
        check(scope is not null && ReferenceEquals(scope, gate.Resolve(routeSession, 7, false, input, result.Top, result)) &&
              gate.IsCurrent(scope, routeSession, 7, false, result),
            "S08 route export scope pins exact current result and session");
        var owner = gate.TryBegin(scope)!;
        check(owner is not null && gate.Busy && gate.TryBegin(scope) is null && gate.Owns(owner),
            "S08 route export admits exactly one pending picker");
        check(gate.Resolve(routeSession, 7, false, input, "different_top", result) is null &&
              !gate.IsCurrent(scope, routeSession, 7, false, result) && gate.Busy,
            "S08 top replacement invalidates pending export without releasing owner");
        var again = gate.Resolve(routeSession, 7, false, input, result.Top, result);
        check(!ReferenceEquals(scope, again) && !gate.IsCurrent(scope, routeSession, 7, false, result) &&
              gate.TryBegin(again) is null && !gate.Finish(new object()) && gate.Finish(owner),
            "S08 A-B-A export cannot revive old picker and only owner releases it");
        check(!gate.IsCurrent(again, routeSession with { }, 7, false, result) &&
              !gate.IsCurrent(again, routeSession, 8, false, result) &&
              !gate.IsCurrent(again, routeSession, 7, true, result) &&
              !gate.IsCurrent(again, routeSession, 7, false, result with { }),
            "S08 route export rejects same-looking session/result replacement and stale revision");
        check(gate.Resolve(routeSession, 7, false, input with { Sha256 = DigestB }, result.Top, result) is null &&
              gate.Resolve(routeSession, 7, false, input, result.Top, result with { Status = ToolRunStatus.Blocked }) is null,
            "S08 wrong input digest and noncompleted receipt cannot export");
        gate.Invalidate();
        check(!gate.IsCurrent(again, routeSession, 7, false, result),
            "S08 unmount invalidates route export scope");

        string archivePath = Path.Combine(outputDirectory, "route.zip");
        OpenRoadRouteBundleExporter.WriteNew(archivePath, projectPath, result);
        using ZipArchive archive = ZipFile.OpenRead(archivePath);
        string[] expectedEntries = ["routed.def", "receipt.json", "reports/yosys-metrics.json",
            "reports/opensta-timing.rpt", "reports/openroad-routing.rpt",
            "reports/openroad-router-drc-metric.txt", "reports/openroad-guide-coverage.txt",
            "reports/openroad-wirelength.rpt"];
        byte[] exportedDef = ReadZipEntry(archive, "routed.def");
        using JsonDocument receipt = JsonDocument.Parse(ReadZipEntry(archive, "receipt.json"));
        JsonElement root = receipt.RootElement;
        check(archive.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal)
                  .SequenceEqual(expectedEntries.Order(StringComparer.Ordinal)) &&
              Encoding.UTF8.GetString(exportedDef) == routeText &&
              root.GetProperty("schema").GetString() == "circuitweave.studio.ui-physical-route-bundle/v1" &&
              root.GetProperty("status").GetString() == "CompletedUnqualified" &&
              root.GetProperty("lineage").GetString() == "Unmapped" &&
              root.GetProperty("producerPublication").ValueKind == JsonValueKind.Null &&
              root.GetProperty("routedDefSha256").GetString() == Sha(routeText) &&
              root.GetProperty("experimentalMetrics").GetProperty("independentDrc").GetString() == "NotRun by this UI action",
            "S08 route bundle contains the exact DEF, bounded reports, tool/source identities and unqualified receipt");

        string emptyReportPath = Path.Combine(outputDirectory, "empty-routing-report.zip");
        OpenRoadRouteBundleExporter.WriteNew(emptyReportPath, projectPath, result with
        {
            RoutingReport = string.Empty,
            RoutingReportSha256 = Sha(string.Empty)
        });
        using (ZipArchive emptyReportArchive = ZipFile.OpenRead(emptyReportPath))
        {
            ZipArchiveEntry emptyReport = emptyReportArchive.GetEntry("reports/openroad-routing.rpt")!;
            check(emptyReport.Length == 0,
                "S08 route bundle preserves an explicitly SHA-bound empty optional report");
        }

        string tamperedPath = Path.Combine(outputDirectory, "tampered.zip");
        bool tamperRejected = false;
        try { OpenRoadRouteBundleExporter.WriteNew(tamperedPath, projectPath, result with { RoutingDefSha256 = DigestA }); }
        catch (InvalidDataException) { tamperRejected = true; }
        check(tamperRejected && !File.Exists(tamperedPath),
            "S08 route bundle refuses DEF bytes whose SHA differs from the OpenROAD result");

        string insideProject = Path.Combine(projectDirectory, "route.zip");
        bool projectPathRejected = false;
        try { OpenRoadRouteBundleExporter.WriteNew(insideProject, projectPath, result); }
        catch (InvalidDataException) { projectPathRejected = true; }
        check(projectPathRejected && !File.Exists(insideProject),
            "S08 route bundle refuses destinations inside the accepted publication");

        string existingPath = Path.Combine(outputDirectory, "existing.zip");
        byte[] sentinel = [0x43, 0x57, 0x21];
        File.WriteAllBytes(existingPath, sentinel);
        bool overwriteRejected = false;
        try { OpenRoadRouteBundleExporter.WriteNew(existingPath, projectPath, result); }
        catch (IOException) { overwriteRejected = true; }
        check(overwriteRejected && File.ReadAllBytes(existingPath).SequenceEqual(sentinel),
            "S08 route bundle will not replace an existing file");

        bool blockedRejected = false;
        try { OpenRoadRouteBundleExporter.WriteNew(Path.Combine(outputDirectory, "blocked.zip"), projectPath,
            result with { Status = ToolRunStatus.Blocked }); }
        catch (InvalidDataException) { blockedRejected = true; }
        check(blockedRejected && !File.Exists(Path.Combine(outputDirectory, "blocked.zip")),
            "S08 route bundle refuses blocked or cancelled runs");
    }

    private static byte[] ReadZipEntry(ZipArchive archive, string path)
    {
        ZipArchiveEntry entry = archive.GetEntry(path) ?? throw new InvalidDataException("Missing ZIP entry " + path);
        using Stream stream = entry.Open();
        using MemoryStream buffer = new();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static void PinnedReportsSmoke(Action<bool, string> check)
    {
        // TEST ONLY. View construction exercises the REAL EXT13 narrow parser.
        // All SHA/SDC/Liberty/target values are synthetic test fixtures, not silicon.
        string sha(char value) => new(value, 64);
        string snapshot = sha('c'), sdc = sha('d'), liberty = sha('e'),
            executable = sha('f'), netlistSha = sha('1'), unitsSha = sha('2');
        var utc = new DateTimeOffset(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);
        PhysicalReportView ReadSta(string text, string? toolSha = null, DateTimeOffset? producedUtc = null)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            string digest = Convert.ToHexString(SHA256.HashData(bytes));
            var identity = new PhysicalReportIdentity(
                PhysicalTool.OpenSta, "opensta/wns-tns-text/v1", "chip-A",
                snapshot, sdc, "opensta-2.6", toolSha ?? executable, digest, bytes.Length, producedUtc ?? utc,
                LibertySha256: liberty);
            var host = new PhysicalCurrentTarget(PhysicalTool.OpenSta, "chip-A",
                snapshot, sdc, "opensta-2.6", toolSha ?? executable, digest, bytes.Length, producedUtc ?? utc,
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

        // All bindings below are synthetic, but pass through the real EXT13 reader.
        var conflictingClaim = bound1 with { Pins = scope with { TargetId = "wrong-target" } };
        foreach (PhysicalBoundReport[] ordered in new PhysicalBoundReport[][]
        {
            [bound1, conflictingClaim, bound2],
            [conflictingClaim, bound1, bound2],
            [bound1, bound2, bound1, bound1]
        })
        {
            var result = PhysicalObservationProjection.Build(session, 7, false, ordered);
            check(result.Reports.Count == 1 && result.Reports[0].ReportArtifactId == "sta-2" &&
                  result.Rejections.Count == ordered.Length - 1 &&
                  result.Rejections.All(reason => reason.Contains("duplicate host report", StringComparison.Ordinal)),
                "S08 all ambiguous current associations refused independently of order; unrelated report retained");
        }
        var digestAlias = bound1 with { Pins = scope with { ReportArtifactId = "unknown-report" } };
        check(PhysicalObservationProjection.Build(session, 7, false,
            [bound1, digestAlias]).Reports.Count == 0,
            "S08 contradictory digest claim blocks even if its claimed ID cannot validate");
        var crossedClaim = bound1 with { View = view2 };
        check(PhysicalObservationProjection.Build(session, 7, false,
            [bound1, crossedClaim, bound2]).Reports.Count == 0,
            "S08 crossed report ID/digest claims block both affected associations");
        foreach (PhysicalBoundReport foreignClaim in new[]
        {
            bound1 with { Pins = scope with { AcceptedSession = session with { } } },
            bound1 with { Pins = scope with { Revision = 6 } }
        })
        {
            var result = PhysicalObservationProjection.Build(session, 7, false, [foreignClaim, bound1]);
            check(result.Reports.Count == 1 && result.Reports[0].ReportArtifactId == "sta-1" &&
                  result.Rejections.Count == 1,
                "S08 foreign or stale association rejected without poisoning current binding");
        }

        check(admitted.Reports[0].ToolExecutableSha256 == executable &&
              summary!.Contains(executable, StringComparison.Ordinal) &&
              summary.Contains(admitted.Reports[0].ReportProducedUtc, StringComparison.Ordinal),
            "S08 exact EXT13 executable and UTC retained in selected unqualified summary");
        var otherExecutable = ReadSta(view2.Body, sha('a'));
        var otherToolModel = PhysicalObservationProjection.Build(session, 7, false,
            [bound1, bound2 with { View = otherExecutable }]);
        check(otherToolModel.Reports.Count == 2 &&
              !PhysicalObservationProjection.Compare(otherToolModel.Reports[0],
                  otherToolModel.Reports[1], "wns").Comparable,
            "S08 same version with different executable SHA cannot produce a delta");
        foreach (PhysicalReportView replacementView in new[]
        {
            ReadSta(view1.Body, sha('a')),
            ReadSta(view1.Body, producedUtc: utc.AddSeconds(1))
        })
        {
            var replacementModel = PhysicalObservationProjection.Build(session, 7, false,
                [bound1 with { View = replacementView }]);
            check(replacementModel.Reports.Count == 1 && pick.Resolve(replacementModel, session, 7, false) is null,
                "S08 same report bytes with changed executable or produced UTC invalidates prior selection");
        }
        check(pick.Resolve(PhysicalObservationProjection.Build(session, 7, false, [bound1]),
                  session, 7, false) is not null &&
              pick.Resolve(admitted with { Reports = [admitted.Reports[0], admitted.Reports[0]] },
                  session, 7, false) is null &&
              pick.Resolve(admitted with { Reports = [admitted.Reports[0],
                  admitted.Reports[0] with { ToolExecutableSha256 = sha('a') }] },
                  session, 7, false) is null,
            "S08 exact re-projection resolves; duplicate and contradictory same-key selections refuse");

        // Direct comparison controls exercise scope equality independently of
        // the manifest guard (which already rejects contradictory netlist pins).
        foreach (PhysicalObservedRun changedRun in new[]
        {
            admitted.Reports[1] with { Pins = bound2.Pins with { NetlistArtifactId = "other-net" } },
            admitted.Reports[1] with { Pins = bound2.Pins with { NetlistBytes = 17 } },
            admitted.Reports[1] with { ToolExecutableSha256 = "" },
            admitted.Reports[1] with { ReportArtifactId = "sta-1" }
        })
            check(!PhysicalObservationProjection.Compare(admitted.Reports[0], changedRun, "wns").Comparable,
                "S08 direct comparison requires complete distinct report and exact netlist/tool pins");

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
