using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Windows.ApplicationModel.DataTransfer;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Tooling;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record PhysicalPageProps(StudioWorkspaceSession? Session, bool Stale,
    Action<WorkbenchView> Navigate, long Revision = 0,
    IReadOnlyList<PhysicalBoundReport>? BoundReports = null, Action? Browse = null,
    ToolProfileSnapshot? ToolProfile = null, bool ToolsLoading = false,
    UiLanguage Language = UiLanguage.English,
    Action<string>? InspectNextpnrVersion = null,
    bool ToolInspecting = false, Action? CancelToolInspection = null,
    Action<string, string, YosysWslAnalysisMode>? RunYosys = null, bool YosysRunning = false,
    YosysWslStructuralResult? YosysResult = null, Action? CancelYosys = null,
    Action<string, string>? RunNextpnr = null, bool NextpnrRunning = false,
    NextpnrWslPhysicalResult? NextpnrResult = null, Action? CancelNextpnr = null,
    Action<string, string>? RunOpenRoad = null, bool OpenRoadRunning = false,
    OpenRoadWslPhysicalResult? OpenRoadResult = null, Action? CancelOpenRoad = null,
    Action<string, string>? RunPower = null, bool PowerRunning = false,
    OpenRoadWslPhysicalResult? PowerResult = null, Action? CancelPower = null,
    Action<string, string>? RunOpenSta = null, bool OpenStaRunning = false,
    OpenStaWslTimingResult? OpenStaResult = null, Action? CancelOpenSta = null);

internal enum PhysicalPane { Overview, Timing, Area, Power, Placement, Routing, DrcLvs, Reports }

/// <summary>
/// Physical workbench for accepted publications. It displays producer candidates
/// and host-bound reports; an explicit callback may run the isolated structural
/// experiment. Render itself performs no parsing, tool invocation or signoff.
/// </summary>
internal sealed class PhysicalWorkspacePage : Component<PhysicalPageProps>
{
    private static readonly string[] EnglishPanes =
        ["Overview", "Timing", "Area", "Power", "Placement", "Routing", "DRC/LVS", "Reports"];
    private static readonly string[] RussianPanes =
        ["Обзор", "Тайминг", "Площадь", "Энергопотребление", "Размещение", "Трассировка", "DRC/LVS", "Отчёты"];

    public override Element Render()
    {
        string L(string text) => PhysicalUiStrings.Translate(text, Props.Language);
        Element InspectorLine(string key, string? value)
        {
            string preview = UiSafetyPolicy.Preview(value, 240);
            return Grid(columns: [GridSize.Px(108), GridSize.Star()], rows: [GridSize.Auto],
                TextBlock(key).Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    .Grid(row: 0, column: 0),
                TextBlock(preview).AutomationName(L(key) + ": " + preview)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    .Grid(row: 0, column: 1));
        }
        string[] panes = Props.Language == UiLanguage.Russian ? RussianPanes : EnglishPanes;
        (int paneIndex, Action<int>? setPane) = UseState(0);
        (string search, Action<string>? setSearch) = UseState("");
        (string? routeDefCopyStatus, Action<string?>? setRouteDefCopyStatus) = UseState<string?>(null);
        (int page, Action<int>? setPage) = UseState(0);
        (int metricPage, Action<int>? setMetricPage) = UseState(0);
        ((StudioWorkspaceSession? Session, long Revision, string Top) experiment,
            Action<(StudioWorkspaceSession? Session, long Revision, string Top)>? setExperiment) =
            UseState<(StudioWorkspaceSession?, long, string)>((null, -1, ""));
        (PhysicalCandidateSelection? selection, Action<PhysicalCandidateSelection?>? setSelection) =
            UseState<PhysicalCandidateSelection?>(null);
        (PhysicalRunSelection? runSelection, Action<PhysicalRunSelection?>? setRun) =
            UseState<PhysicalRunSelection?>(null);
        (PhysicalRunSelection? leftSelection, Action<PhysicalRunSelection?>? setLeft) =
            UseState<PhysicalRunSelection?>(null);
        (PhysicalRunSelection? rightSelection, Action<PhysicalRunSelection?>? setRight) =
            UseState<PhysicalRunSelection?>(null);
        ((PhysicalRunSelection Selection, string Message)? copyStatus,
            Action<(PhysicalRunSelection Selection, string Message)?>? setCopyStatus) =
            UseState<(PhysicalRunSelection Selection, string Message)?>(null);

        PhysicalPane pane = (PhysicalPane)Math.Clamp(paneIndex, 0, panes.Length - 1);
        PhysicalWorkspaceData data = PhysicalWorkspaceProjection.Build(Props.Session, Props.Stale);
        StudioYosysNetlistPreview? yosysPreview =
            PhysicalWorkspaceProjection.FindUniqueYosysNetlistPreview(Props.Session, Props.Stale);
        string ToolStatus(string id)
        {
            if (Props.ToolsLoading) return L("Loading");
            if (Props.ToolProfile?.Readiness == ToolReadiness.Stale) return L("Stale profile");
            if (Props.ToolProfile?.CurrentSettings?.Profile is null) return L("Profile unavailable");
            string? readiness = Props.ToolProfile.Pins.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                ?.Readiness.ToString();
            return readiness is null ? L("No pin in profile") : readiness;
        }
        string NextpnrTargetDataStatus()
        {
            if (Props.ToolsLoading) return L("Loading");
            if (Props.ToolProfile?.Readiness == ToolReadiness.Stale) return L("Stale profile");
            if (Props.ToolProfile?.CurrentSettings?.Profile is not { } profile)
                return L("Profile unavailable");
            if (!Props.ToolProfile.Pins.Any(p =>
                    p.Id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase)))
                return L("No pin in profile");
            return profile.NextpnrIce40TargetData is null
                ? L("No HX8K data pin")
                : L("HX8K data pins declared · publication target not selected");
        }
        PhysicalToolIdentityDisplay nextpnrIdentity = PhysicalToolIdentityDisplay.From(
            Props.ToolProfile, Props.ToolsLoading);
        string DeclaredIdentity(string label, string? sha256) => sha256 is null
            ? L(label + " unavailable")
            : L(label) + ": " + sha256;
        string nextpnrIdentitySummary = DeclaredIdentity(
                "Profile executable SHA-256 (declared)", nextpnrIdentity.ExecutableSha256) +
            " · " + DeclaredIdentity("Runtime SHA-256 (declared)", nextpnrIdentity.RuntimeSha256) +
            " · " + DeclaredIdentity("HX8K data SHA-256 (declared)", nextpnrIdentity.TargetDataSha256);
        bool CanInspectNextpnrVersion() => NextpnrVersionActionPolicy.CanRun(
            Props.ToolProfile, Props.ToolsLoading || Props.ToolInspecting,
            Props.InspectNextpnrVersion is not null);
        PhysicalCandidatePage candidates =
            PhysicalWorkspaceProjection.SearchCandidates(Props.Session, Props.Stale, search, page);
        PhysicalObservationData observed = PhysicalObservationProjection.Build(
            Props.Session, Props.Revision, Props.Stale, Props.BoundReports);
        PhysicalReportCandidate? selectedCandidate = candidates.Rows.FirstOrDefault(x =>
            selection?.IsCurrent(Props.Session, Props.Revision, Props.Stale, x) == true);
        StudioPhysicalReportPreview? selectedCandidatePreview =
            PhysicalWorkspaceProjection.FindCapturedPreview(Props.Session, selectedCandidate, Props.Stale);
        PhysicalObservedRun? Resolve(PhysicalRunSelection? picked) =>
            picked?.Resolve(observed, Props.Session, Props.Revision, Props.Stale);
        PhysicalObservedRun? selectedRun = Resolve(runSelection);
        PhysicalObservedRun? a = Resolve(leftSelection);
        PhysicalObservedRun? b = Resolve(rightSelection);

        void SelectRun(PhysicalObservedRun? report)
        {
            setRun?.Invoke(report is null ? null : PhysicalRunSelection.From(report));
            setCopyStatus?.Invoke(null);
            setMetricPage?.Invoke(0);
        }

        void CopyRun(PhysicalRunSelection picked)
        {
            var current = PhysicalObservationProjection.Build(
                Props.Session, Props.Revision, Props.Stale, Props.BoundReports);
            PhysicalObservedRun? run = picked.Resolve(current, Props.Session, Props.Revision, Props.Stale);
            if (run is null) return;

            try
            {
                DataPackage package = new();
                package.SetText(run.UnqualifiedSummary());
                Clipboard.SetContent(package);
                setCopyStatus?.Invoke((picked, "Unqualified summary copied."));
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                setCopyStatus?.Invoke((picked, "Clipboard unavailable."));
            }
        }

        void CopyOpenRoadRouteDef(OpenRoadWslPhysicalResult result)
        {
            if (result.Status != ToolRunStatus.CompletedUnqualified || result.RoutingDefText is null ||
                result.RoutingDefSha256 is null)
            {
                setRouteDefCopyStatus?.Invoke("No completed routed DEF is available to copy.");
                return;
            }
            string observedSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(result.RoutingDefText)));
            if (!string.Equals(observedSha, result.RoutingDefSha256, StringComparison.OrdinalIgnoreCase))
            {
                setRouteDefCopyStatus?.Invoke("Routed DEF integrity check failed; clipboard was not changed.");
                return;
            }
            try
            {
                DataPackage package = new();
                package.SetText(result.RoutingDefText);
                Clipboard.SetContent(package);
                setRouteDefCopyStatus?.Invoke("Exact routed DEF copied · SHA-256 " + observedSha);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                setRouteDefCopyStatus?.Invoke("Clipboard unavailable; routed DEF was not copied.");
            }
        }

        async Task SaveOpenRoadRouteBundle(OpenRoadWslPhysicalResult result)
        {
            if (Props.Stale || Props.Session is null || result.Status != ToolRunStatus.CompletedUnqualified)
            {
                setRouteDefCopyStatus?.Invoke(L("Save refused: a current completed OpenROAD result is required."));
                return;
            }
            try
            {
                string? path = await ProjectPicker.PickPhysicalRouteBundleOutputAsync();
                if (path is null)
                {
                    setRouteDefCopyStatus?.Invoke(L("Route bundle save cancelled."));
                    return;
                }
                OpenRoadRouteBundleExporter.WriteNew(path, Props.Session.ProjectPath, result);
                setRouteDefCopyStatus?.Invoke(L("Route bundle saved") + " · " + Path.GetFullPath(path) +
                    " · routed DEF SHA-256 " + result.RoutingDefSha256);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or
                InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                string detail = ex.Message.Length <= 180 ? ex.Message : ex.Message[..180];
                setRouteDefCopyStatus?.Invoke(L("Route bundle save refused") + " (" + ex.GetType().Name + "): " +
                    detail + ". Choose a new local file outside the publication.");
            }
        }
        IReadOnlyList<PhysicalRunComparison> comparisons =
            PhysicalObservationProjection.CompareMetrics(a, b);
        string[] runChoices = new[] { L("All independently pinned runs") }.Concat(
            observed.Reports.Select(r => UiSafetyPolicy.Preview(
                r.Pins.TargetId + " · " + r.Pins.Corner + " · " + r.Pins.RunId, 90))).ToArray();
        int currentRunIndex = Math.Max(0,
            Array.FindIndex(observed.Reports.ToArray(), r => r.Key == selectedRun?.Key) + 1);

        Element prerequisiteTable = VStack(5,
            Grid(columns: [GridSize.Px(175), GridSize.Px(115), GridSize.Star()],
                rows: [GridSize.Auto],
                TextBlock(L("REQUIRED INPUT")).Bold().Grid(row: 0, column: 0),
                TextBlock(L("ARTIFACT STATE")).Bold()
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 1),
                TextBlock(L("OBSERVATION / NEXT STEP")).Bold().Grid(row: 0, column: 2)),
            ForEach(data.Prerequisites, item =>
                Border(Grid(columns: [GridSize.Px(175), GridSize.Px(115), GridSize.Star()],
                    rows: [GridSize.Auto],
                    TextBlock(item.Name).Bold().Grid(row: 0, column: 0),
                    TextBlock(item.State.ToString()).Grid(row: 0, column: 1),
                    VStack(3,
                        TextBlock(L(UiSafetyPolicy.Preview(item.Detail, 260))).FontSize(12)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock(UiSafetyPolicy.Preview(item.NextStep, 170))
                            .FontSize(11).Opacity(0.7)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap))
                        .Grid(row: 0, column: 2)).Padding(7)).Background(Theme.CardBackground).WithKey(item.Name)));

        Element netlistSummary = yosysPreview is null ? Empty() :
            yosysPreview.HasSummary
                ? TextBlock(L("Yosys JSON structure · Unqualified") + ": " +
                    yosysPreview.Modules!.Value.ToString(CultureInfo.InvariantCulture) + L(" modules · ") +
                    yosysPreview.Ports!.Value.ToString(CultureInfo.InvariantCulture) + L(" ports · ") +
                    yosysPreview.Cells!.Value.ToString(CultureInfo.InvariantCulture) + L(" cells · ") +
                    L("target and run lineage not established"))
                    .AutomationName(L("Unqualified Yosys netlist structural summary"))
                : TextBlock(L("Yosys JSON structure unavailable · ") +
                    UiSafetyPolicy.Preview(yosysPreview.UnavailableReason, 160))
                    .AutomationName(L("Yosys JSON structural summary unavailable"));

        Element metricRows(string title, Func<PhysicalObservedMetric, bool> predicate)
        {
            (PhysicalObservedRun report, PhysicalObservedMetric metric)[] rows = observed.Reports
                .Where(r => selectedRun is null || r.Key == selectedRun.Key)
                .SelectMany(r => r.Metrics.Where(predicate).Select(m => (report: r, metric: m)))
                .OrderBy(x => x.report.Pins.Corner, StringComparer.Ordinal)
                .ThenBy(x => x.report.Pins.RunId, StringComparer.Ordinal)
                .ThenBy(x => x.metric.Name, StringComparer.Ordinal)
                .ToArray();
            int last = Math.Max(0, (rows.Length - 1) /
                PhysicalWorkspaceProjection.MaxVisibleCandidates);
            int current = Math.Clamp(metricPage, 0, last);
            return VStack(7,
                TextBlock(title).Bold().FontSize(17),
                TextBlock(L("Observed / Unqualified · exact pinned EXT13 report values. No signoff."))
                    .FontSize(12).Opacity(0.75),
                HStack(8,
                    TextBlock(L("METRIC")).Width(105).Bold(),
                    TextBlock(L("VALUE")).Width(110).Bold(),
                    TextBlock(L("UNIT")).Width(65).Bold(),
                    TextBlock(L("CORNER / MODE")).Bold()),
                ForEach(rows.Skip(current * PhysicalWorkspaceProjection.MaxVisibleCandidates)
                    .Take(PhysicalWorkspaceProjection.MaxVisibleCandidates),
                    item => Button(HStack(8,
                        TextBlock(item.metric.Name).Width(105),
                        TextBlock(item.metric.DisplayValue).Width(110),
                        TextBlock(item.metric.Unit).Width(65),
                        TextBlock(UiSafetyPolicy.Preview(item.report.Pins.Corner + " / " +
                            item.report.Pins.Mode, 65))),
                        () => SelectRun(item.report))
                        .AutomationName(L("Inspect physical ") + item.metric.Name + L(" from ") +
                            UiSafetyPolicy.Preview(item.report.ReportArtifactId, 90))
                        .WithKey(item.report.Key + ":" + item.metric.Name)),
                HStack(8,
                    Button(L("Previous metrics"), () => setMetricPage?.Invoke(Math.Max(0, current - 1)))
                        .IsEnabled(current > 0).AutomationName(L("Previous physical metrics page")),
                    TextBlock(L("Rows ") + rows.Length + L(" · page ") + (current + 1) + " / " + (last + 1)),
                    Button(L("Next metrics"), () => setMetricPage?.Invoke(current + 1))
                        .IsEnabled(current < last).AutomationName(L("Next physical metrics page"))),
                pane == PhysicalPane.Timing
                    ? TextBlock(L("Timing path histogram unavailable. The bound report provides aggregate WNS/TNS; path samples and endpoints are unavailable."))
                        .FontSize(11).Opacity(0.7)
                    : Empty());
        }

        PhysicalRtlExperimentInput? experimentInput =
            PhysicalWorkspaceProjection.FindRtlExperimentInput(Props.Session, Props.Stale);
        string experimentTop = ReferenceEquals(experiment.Session, Props.Session) &&
            experiment.Revision == Props.Revision ? experiment.Top : "";
        ToolProfileRow? yosysPin = Props.ToolsLoading || Props.ToolProfile?.CurrentSettings is null
            ? null : Props.ToolProfile.Pins.FirstOrDefault(p => p.Id == "oss-cad-suite");
        PhysicalToolIdentityDisplay yosysIdentity = PhysicalToolIdentityDisplay.From(yosysPin);
        bool hasWslRuntime = Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime is not null;
        bool hasSky130HdLiberty = Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime?.FileSha256
            .ContainsKey(YosysWslRuntimeSnapshot.Sky130HdLibertyKey) == true;
        bool hasNextpnrWslRuntime = Props.ToolProfile?.CurrentSettings?.Profile?.NextpnrWslRuntime is not null;
        bool hasOpenRoadWslRuntime = Props.ToolProfile?.CurrentSettings?.Profile?.OpenRoadWslRuntime is not null;
        OpenStaSampleExperimentProfile? openStaExperiment = Props.ToolProfile?.CurrentSettings?.Profile?.OpenStaSampleExperiment;
        bool hasOpenStaExperiment = Props.ToolProfile?.CurrentSettings?.Profile?.OpenStaWslRuntime is not null &&
            openStaExperiment is not null && experimentInput?.ArtifactId == openStaExperiment.ArtifactId &&
            string.Equals(experimentInput?.Sha256, openStaExperiment.SourceSha256, StringComparison.OrdinalIgnoreCase) &&
            experimentTop == openStaExperiment.Top;
        string openStaRuntimeStatus = Props.ToolsLoading ? L("Loading") :
            Props.ToolProfile?.Readiness == ToolReadiness.Stale ? L("Stale profile") :
            Props.ToolProfile?.CurrentSettings?.Profile?.OpenStaWslRuntime is { } openStaRuntime
                ? L("Declared standalone runtime identity; host rechecks it on run") + ": " + openStaRuntime.IdentitySha256
                : L("No pinned standalone runtime");
        OpenRoadPowerActivityProfile? powerActivity = Props.ToolProfile?.CurrentSettings?.Profile?.OpenRoadPowerActivity;
        bool hasPowerRuntimes = Props.ToolProfile?.CurrentSettings?.Profile is
            { YosysWslRuntime: not null, OpenRoadWslRuntime: not null };
        string openRoadRuntimeStatus = Props.ToolsLoading ? L("Loading") :
            Props.ToolProfile?.Readiness == ToolReadiness.Stale ? L("Stale profile") :
            Props.ToolProfile?.CurrentSettings?.Profile?.OpenRoadWslRuntime is { } openRoadRuntime
                ? L("Declared WSL runtime identity; host rechecks it on run") + ": " + openRoadRuntime.IdentitySha256
                : ToolStatus("openroad");
        Element experimentResult = Empty();
        if (Props.YosysResult is { } runResult)
        {
            experimentResult = VStack(4,
                TextBlock(L(PhysicalExperimentSummary.Yosys(runResult)))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                InspectorLine(L("Run artifact ID"), runResult.ArtifactId),
                InspectorLine(L("Analysis mode"), runResult.AnalysisMode switch
                {
                    YosysWslAnalysisMode.Ice40HxSynthesis => L("iCE40 HX-family synthesis"),
                    YosysWslAnalysisMode.Sky130HdAreaEstimation => L("SKY130 HD Liberty area estimate"),
                    _ => L("Generic logic structure")
                }),
                InspectorLine(L("Run top"), runResult.Top),
                InspectorLine(L("Run input SHA"), runResult.SourceSha256),
                InspectorLine(L("Yosys version"), runResult.ToolVersion),
                InspectorLine(L("Yosys executable SHA-256"), runResult.ToolSha256),
                InspectorLine(L("Runtime identity SHA"), runResult.RuntimeIdentitySha256),
                InspectorLine(L("SKY130 HD Liberty SHA"), runResult.TechnologyLibrarySha256),
                InspectorLine(L("Mapped cell area"), runResult.CellArea?.ToString("0.####",
                    System.Globalization.CultureInfo.InvariantCulture) +
                    (runResult.CellAreaUnit is null ? "" : " " + runResult.CellAreaUnit)),
                InspectorLine(L("Result JSON SHA"), runResult.JsonSha256));
        }
        Element nextpnrResult = Empty();
        if (Props.NextpnrResult is { } physicalResult)
        {
            nextpnrResult = VStack(4,
                TextBlock(L(PhysicalExperimentSummary.Nextpnr(physicalResult)))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                InspectorLine(L("P&R artifact ID"), physicalResult.ArtifactId),
                InspectorLine(L("P&R top"), physicalResult.Top),
                InspectorLine(L("P&R source SHA"), physicalResult.SourceSha256),
                InspectorLine(L("Yosys netlist SHA"), physicalResult.NetlistSha256),
                InspectorLine(L("nextpnr version"), physicalResult.ToolVersion),
                InspectorLine(L("nextpnr executable SHA"), physicalResult.ToolSha256),
                InspectorLine(L("nextpnr runtime identity"), physicalResult.RuntimeIdentitySha256),
                InspectorLine(L("PCF SHA-256 (empty experiment PCF)"), physicalResult.PcfSha256),
                InspectorLine(L("ASC SHA-256"), physicalResult.AscSha256),
                InspectorLine(L("Report SHA-256"), physicalResult.ReportSha256));
        }
        Element openRoadResult = Empty();
        if (Props.OpenRoadResult is { } openRoadRun)
        {
            openRoadResult = VStack(4,
                TextBlock(L(PhysicalExperimentSummary.OpenRoad(openRoadRun)))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                InspectorLine(L("OpenROAD artifact ID"), openRoadRun.ArtifactId),
                InspectorLine(L("OpenROAD top"), openRoadRun.Top),
                InspectorLine(L("OpenROAD source SHA"), openRoadRun.SourceSha256),
                InspectorLine(L("Mapped netlist SHA"), openRoadRun.NetlistSha256),
                InspectorLine(L("OpenROAD version"), openRoadRun.OpenRoadVersion),
                InspectorLine(L("OpenROAD executable SHA"), openRoadRun.OpenRoadSha256),
                InspectorLine(L("OpenROAD runtime identity"), openRoadRun.OpenRoadRuntimeIdentitySha256),
                InspectorLine(L("OpenROAD script SHA"), openRoadRun.PhysicalRecipeSha256),
                InspectorLine(L("Routed DEF SHA"), openRoadRun.RoutingDefSha256),
                InspectorLine(L("SKY130 mapped cell area"), openRoadRun.CellAreaUm2?.ToString("0.####",
                    System.Globalization.CultureInfo.InvariantCulture) + " µm²"),
                InspectorLine(L("Arbitrary test core area"), openRoadRun.CoreAreaUm2?.ToString("0.####",
                    System.Globalization.CultureInfo.InvariantCulture) + " µm²"),
                InspectorLine(L("Placement utilization"), openRoadRun.UtilizationPercent?.ToString("0.####",
                    System.Globalization.CultureInfo.InvariantCulture) + "%"),
                InspectorLine(L("Mapped cell count"), openRoadRun.CellCount?.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)),
                InspectorLine(L("Placed cell count"), openRoadRun.PlacedCellCount?.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)),
                InspectorLine(L("Placement failures"), openRoadRun.PlacementFailures?.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)),
                InspectorLine(L("OpenROAD metrics SHA"), openRoadRun.MetricsSha256));
            openRoadResult = VStack(4, openRoadResult,
                InspectorLine(L("Experimental STA worst path"),
                    openRoadRun.ExperimentalStartpoint is null || openRoadRun.ExperimentalEndpoint is null
                        ? null : openRoadRun.ExperimentalStartpoint + " → " + openRoadRun.ExperimentalEndpoint),
                InspectorLine(L("Experimental STA slack"), openRoadRun.ExperimentalWorstPathSlackNs is { } timingSlack
                    ? timingSlack.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + " ns" : null),
                InspectorLine(L("Experimental SDC SHA"), openRoadRun.TimingConstraintsSha256),
                InspectorLine(L("Experimental timing report SHA"), openRoadRun.TimingReportSha256),
                InspectorLine(L("Experimental routing metrics"), openRoadRun.RoutingWireLengthReport),
                InspectorLine(L("Experimental route coverage SHA"), openRoadRun.RoutingGuideCoverageSha256),
                InspectorLine(L("OpenROAD router DRC metric SHA (not independent DRC)"), openRoadRun.RoutingDrcMetricSummarySha256),
                Button(L("Copy exact routed DEF"), () => CopyOpenRoadRouteDef(openRoadRun))
                    .IsEnabled(openRoadRun.Status == ToolRunStatus.CompletedUnqualified &&
                        openRoadRun.RoutingDefText is not null && openRoadRun.RoutingDefSha256 is not null)
                    .AutomationName(L("Copy exact OpenROAD routed DEF for independent diagnostics")),
                Button(L("Save routed DEF and receipt bundle"), () => _ = SaveOpenRoadRouteBundle(openRoadRun))
                    .IsEnabled(!Props.Stale && Props.Session is not null &&
                        openRoadRun.Status == ToolRunStatus.CompletedUnqualified &&
                        openRoadRun.RoutingDefText is not null && openRoadRun.RoutingDefSha256 is not null)
                    .AutomationName(L("Save bounded OpenROAD route and receipt ZIP bundle")),
                routeDefCopyStatus is { } routeDefStatus
                    ? TextBlock(L(routeDefStatus)).AutomationName("Routed DEF export status: " + routeDefStatus)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    : Empty());
        }
        bool currentHxNetlist = Props.YosysResult is { Status: ToolRunStatus.CompletedUnqualified,
            AnalysisMode: YosysWslAnalysisMode.Ice40HxSynthesis, Json: not null, JsonSha256: not null } hx &&
            hx.ArtifactId == experimentInput?.ArtifactId && hx.Top == experimentTop &&
            string.Equals(hx.SourceSha256, experimentInput?.Sha256, StringComparison.OrdinalIgnoreCase);
        Element experimentPanel = experimentInput is null ? Empty() : VStack(5,
            TextBlock(L("Yosys RTL experiment")).Bold(),
            InspectorLine(L("Artifact ID"), experimentInput.ArtifactId),
            InspectorLine(L("Observed SHA"), experimentInput.Sha256),
            TextBox(experimentTop, value => setExperiment?.Invoke(
                    (Props.Session, Props.Revision, value[..Math.Min(value.Length, 129)])),
                placeholderText: L("Top module"))
                .AutomationName(L("Top module")),
            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop)
                ? InspectorLine(L("Generic Yosys script"),
                    "read_verilog -sv input.sv; hierarchy -top " + experimentTop + "; proc; opt; write_json")
                : TextBlock(L("Enter a simple top module name.")),
            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop)
                ? InspectorLine(L("iCE40 HX-family script"),
                    "read_verilog -sv input.sv; synth_ice40 -device hx -top " + experimentTop + "; write_json -")
                : Empty(),
            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && hasSky130HdLiberty
                ? InspectorLine(L("SKY130 HD Liberty script"),
                    "read_verilog -sv input.sv; synth -top " + experimentTop + " -noabc; dfflibmap; abc -liberty SKY130_HD_TT; stat -liberty SKY130_HD_TT -json")
                : Empty(),
            hasOpenStaExperiment && Props.OpenStaRunning
                ? Button(L("Cancel standalone OpenSTA experiment"), () => Props.CancelOpenSta?.Invoke())
                    .IsEnabled(Props.CancelOpenSta is not null)
                    .AutomationName(L("Cancel the active isolated standalone OpenSTA experiment"))
                : hasOpenStaExperiment
                    ? Button(L("Run independent OpenSTA on exact sample candidate"), () => Props.RunOpenSta?.Invoke(experimentInput!.ArtifactId, experimentTop))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.YosysRunning && !Props.NextpnrRunning &&
                            !Props.OpenRoadRunning && !Props.PowerRunning && Props.RunOpenSta is not null)
                        .AutomationName(L("Explicitly run the pinned standalone OpenSTA experiment on the exact sample source, mapped netlist, Liberty and SDC"))
                    : Empty(),
            hasOpenStaExperiment
                ? InspectorLine(L("Independent OpenSTA experiment setup"), L("Pinned mapped sample netlist, SKY130 HD TT Liberty and 10 ns virtual clock; no placement parasitics/SPEF; sample-only and Unmapped"))
                : Empty(),
            Props.OpenStaResult is { } staResult
                ? VStack(4,
                    TextBlock(L(PhysicalExperimentSummary.OpenSta(staResult))).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    InspectorLine(L("OpenSTA worst path"), staResult.Startpoint is null || staResult.Endpoint is null ? null : staResult.Startpoint + " → " + staResult.Endpoint),
                    InspectorLine(L("OpenSTA worst slack"), staResult.WorstSlackNs?.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + " ns"),
                    InspectorLine(L("OpenSTA report SHA"), staResult.TimingReportSha256),
                    InspectorLine(L("OpenSTA bounded report"), staResult.TimingReport))
                : Empty(),
            InspectorLine(L("Windows Yosys package SHA-256 (declared; not used here)"), yosysIdentity.ExecutableSha256),
            InspectorLine(L("WSL runtime identity SHA-256 (declared)"),
                Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime?.IdentitySha256),
            InspectorLine(L("SKY130 HD Liberty SHA-256 (declared)"), hasSky130HdLiberty
                ? Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime?.FileSha256
                    .GetValueOrDefault(YosysWslRuntimeSnapshot.Sky130HdLibertyKey)
                : null),
            Props.YosysRunning
                ? Button(L("Cancel Yosys experiment"), () => Props.CancelYosys?.Invoke())
                    .IsEnabled(Props.CancelYosys is not null)
                    .AutomationName(L("Cancel the active isolated Yosys experiment"))
                : VStack(3,
                    Button(L("Run generic Yosys analysis"), () =>
                            Props.RunYosys?.Invoke(experimentInput.ArtifactId, experimentTop,
                                YosysWslAnalysisMode.GenericStructure))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasWslRuntime &&
                            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && Props.RunYosys is not null)
                        .AutomationName(L("Explicitly run pinned WSL Yosys on the accepted RTL snapshot")),
                    Button(L("Run iCE40 HX-family synthesis"), () =>
                            Props.RunYosys?.Invoke(experimentInput.ArtifactId, experimentTop,
                                YosysWslAnalysisMode.Ice40HxSynthesis))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasWslRuntime &&
                            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && Props.RunYosys is not null)
                        .AutomationName(L("Explicitly synthesize the accepted RTL for the pinned iCE40 HX-family Yosys flow")),
                    Button(L("Estimate SKY130 HD standard-cell area"), () =>
                            Props.RunYosys?.Invoke(experimentInput.ArtifactId, experimentTop,
                                YosysWslAnalysisMode.Sky130HdAreaEstimation))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasWslRuntime &&
                            hasSky130HdLiberty && PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) &&
                            Props.RunYosys is not null)
                        .AutomationName(L("Explicitly map the accepted RTL to the pinned SKY130 HD Liberty library for a pre-placement area estimate"))),
            currentHxNetlist && hasNextpnrWslRuntime && Props.NextpnrRunning
                ? Button(L("Cancel nextpnr placement/routing"), () => Props.CancelNextpnr?.Invoke())
                    .IsEnabled(Props.CancelNextpnr is not null)
                    .AutomationName(L("Cancel the active isolated nextpnr experiment"))
                : currentHxNetlist && hasNextpnrWslRuntime
                    ? Button(L("Run boardless nextpnr HX8K experiment"), () =>
                            Props.RunNextpnr?.Invoke(experimentInput!.ArtifactId, experimentTop))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning &&
                            Props.RunNextpnr is not null)
                        .AutomationName(L("Explicitly run pinned nextpnr on the current exact Yosys HX netlist"))
                    : Empty(),
            hasOpenRoadWslRuntime && Props.OpenRoadRunning
                ? Button(L("Cancel OpenROAD routing experiment"), () => Props.CancelOpenRoad?.Invoke())
                    .IsEnabled(Props.CancelOpenRoad is not null)
                    .AutomationName(L("Cancel the active isolated OpenROAD experiment"))
                : hasOpenRoadWslRuntime
                    ? Button(L("Run SKY130 HD OpenROAD routing experiment"), () =>
                        {
                            setRouteDefCopyStatus?.Invoke(null);
                            Props.RunOpenRoad?.Invoke(experimentInput!.ArtifactId, experimentTop);
                        })
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.YosysRunning &&
                            !Props.NextpnrRunning && experimentInput is not null &&
                            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && Props.RunOpenRoad is not null)
                .AutomationName(L("Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot"))
                    : Empty(),
            hasOpenRoadWslRuntime
                ? InspectorLine(L("OpenROAD experiment geometry"), L("Experimental 100 µm die, 5 µm core margin, 25% placement density; sample-only virtual-clock SDC for timing smoke"))
                : Empty(),
            hasOpenRoadWslRuntime
                ? TextBlock(L("Pinned SKY130 HD OpenROAD placement, global/detailed routing and virtual-clock STA smoke available; target timing acceptance/PEX/power/signoff NotRun; lineage Unmapped"))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                : Empty(),
            powerActivity is not null && experimentInput?.ArtifactId == powerActivity.ArtifactId &&
                string.Equals(experimentInput?.Sha256, powerActivity.SourceSha256, StringComparison.OrdinalIgnoreCase) &&
                experimentTop == powerActivity.Top
                ? VStack(4,
                    TextBlock(L("Synthetic activity power experiment: fixed Core rtl-000 only; 263 directed/LFSR vectors at 10 ns cadence; SKY130 HD TT model; not a project workload or signoff result.")).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    Props.PowerRunning
                        ? Button(L("Cancel power experiment"), () => Props.CancelPower?.Invoke())
                            .IsEnabled(Props.CancelPower is not null)
                        : Button(L("Run synthetic activity power experiment"), () => Props.RunPower?.Invoke(experimentInput!.ArtifactId, experimentTop))
                            .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.YosysRunning && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasPowerRuntimes && Props.RunPower is not null)
                            .AutomationName(L("Explicitly run the pinned synthetic activity power experiment")),
                    Props.PowerResult is { } powerResult
                        ? VStack(4,
                            TextBlock(L(PhysicalExperimentSummary.Power(powerResult))).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                            InspectorLine(L("Power report"), powerResult.PowerReport),
                            InspectorLine(L("VCD annotation"), powerResult.ActivityAnnotationReport),
                            InspectorLine(L("Activity VCD SHA"), powerResult.ActivityVcdSha256),
                            InspectorLine(L("Activity receipt SHA"), powerResult.ActivityReceiptSha256))
                        : Empty())
                : Empty(),
            TextBlock(L(hasWslRuntime
                ? hasNextpnrWslRuntime
                    ? hasSky130HdLiberty
                        ? "Pinned WSL Yosys, SKY130 HD Liberty area estimate, and nextpnr boardless experiment available; timing/power/signoff NotRun; lineage Unmapped"
                        : "Pinned WSL Yosys and nextpnr boardless experiment available; board pinout/timing/verification NotRun; lineage Unmapped"
                    : hasSky130HdLiberty
                        ? "Pinned WSL Yosys generic, iCE40 HX-family synthesis and SKY130 HD Liberty area estimate available; nextpnr runtime unavailable; lineage Unmapped"
                        : "Pinned WSL Yosys generic and iCE40 HX-family synthesis are available; nextpnr runtime unavailable; lineage Unmapped"
                : "Unmapped · pinned isolated WSL Yosys runtime unavailable"))
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            experimentResult, nextpnrResult, openRoadResult);

        Element overview = VStack(10,
            TextBlock(L("Publication prerequisites")).Bold().FontSize(17),
            prerequisiteTable,
            netlistSummary,
            experimentPanel,
            observed.HasObservations
                ? VStack(5,
                    TextBlock(L("Observed reports · ") + observed.Reports.Count +
                        L(" independently bound report(s)")).Bold(),
                    ForEach(observed.Reports, run =>
                        Button(run.Tool + " / " + UiSafetyPolicy.Preview(run.ReportArtifactId, 48) +
                            " · " + UiSafetyPolicy.Preview(run.Pins.TargetId + " / " +
                                run.Pins.Corner, 64),
                            () => { SelectRun(run); setPane?.Invoke(7); })
                            .AutomationName(L("Inspect bound physical report ") + run.ReportArtifactId)
                            .WithKey(run.Key)))
                : VStack(6,
                    TextBlock(L("No admitted physical observations. Manifest media type alone cannot select target, corner, SDC, libraries or units."))
                        .FontSize(12),
                    HStack(8,
                        Button(L("Inspect report candidates"), () => setPane?.Invoke(7))
                            .AutomationName(L("Open bounded physical report manifest inventory")),
                        Button(L("Inspect RTL"), () => Props.Navigate(WorkbenchView.Rtl))
                            .AutomationName(L("Open RTL without starting EDA")))),
            HStack(8,
                TextBlock(L("OpenSTA: ") + openStaRuntimeStatus + " · " +
                    L("OpenROAD WSL experiment runtime: ") + openRoadRuntimeStatus)
                    .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                Button(L("Tool Center"), () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName(L("Open Tool Center to inspect physical tool profile")),
                Props.ToolInspecting
                    ? Button(L("Cancel tool inspection"), () => Props.CancelToolInspection?.Invoke())
                        .IsEnabled(Props.CancelToolInspection is not null)
                        .AutomationName(L("Cancel the running external tool inspection"))
                    : Button(L("Check nextpnr --version once"), () =>
                        Props.InspectNextpnrVersion?.Invoke("nextpnr-ice40"))
                        .IsEnabled(CanInspectNextpnrVersion())
                        .AutomationName(L("Explicitly check the pinned nextpnr version once; no design input is launched"))),
            TextBlock(L(" · nextpnr-ice40 package: ") + ToolStatus("nextpnr-ice40"))
                .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            TextBlock(L(" · nextpnr HX8K data: ") + NextpnrTargetDataStatus())
                .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            TextBlock(nextpnrIdentitySummary)
                .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                .AutomationName(nextpnrIdentitySummary),
            TextBlock(L("Qualified Stage 8 runs require producer-bound netlist, target, constraints and ordered stage lineage, qualified pinned tool/runtime/PDK, and a reviewed isolated cancellable broker."))
                .FontSize(11).Opacity(0.75),
            TextBlock(L("Pinned boardless nextpnr experiment is available; Python-hook runtime and board constraints are not qualified for product design."))
                .FontSize(11).Opacity(0.75),
            TextBlock(L("Yosys and boardless nextpnr experiments are available; qualified physical design remains unavailable."))
                .FontSize(11).Opacity(0.75));

        Element reportInventory = VStack(7,
            HStack(8,
                TextBox(search, value => { setSearch?.Invoke(value); setPage?.Invoke(0); },
                    placeholderText: L("Filter artifact ID or format (128 characters max)"))
                    .Width(295).AutomationName(L("Search physical report candidates")),
                TextBlock(L("Candidates ") + candidates.TotalMatches +
                    (candidates.Incomplete ? L(" · incomplete first-4096 scan") : ""))
                    .FontSize(12)),
            HStack(7,
                TextBlock(L("ARTIFACT / FORMAT")).Width(210).Bold(),
                TextBlock(L("OBSERVED BYTES")).Width(100).Bold(),
                TextBlock(L("INTEGRITY")).Bold()),
            candidates.QueryTooLong
                ? WorkspaceChrome.Empty(L("Filter refused"), L("Use 128 or fewer characters."))
                : candidates.Rows.Count == 0
                    ? WorkspaceChrome.Empty(L("No matching reports"),
                        L("Open a genuine producer publication. Neither Yosys nor generic verification JSON is an STA report."))
                    : VStack(4,
                        ForEach(candidates.Rows, report =>
                            Button(HStack(7,
                                VStack(3,
                                    TextBlock(UiSafetyPolicy.Preview(report.ArtifactId, 72))
                                        .Bold().Width(210),
                                    TextBlock(UiSafetyPolicy.Preview(report.Format, 72))
                                        .FontSize(11).Width(210)),
                                TextBlock(report.ObservedBytes.ToString(CultureInfo.InvariantCulture))
                                    .Width(100),
                                TextBlock(UiSafetyPolicy.Preview(report.Inspection, 90))
                                    .FontSize(12)),
                                () => { SelectRun(null); setSelection?.Invoke(new PhysicalCandidateSelection(
                                    Props.Session!, Props.Revision, report.Key)); })
                                .AutomationName(L("Inspect physical candidate ") +
                                    UiSafetyPolicy.Preview(report.ArtifactId, 90) +
                                    L(" (not an admitted physical report)"))
                                .WithKey(report.Key))),
            HStack(8,
                Button(L("Previous page"), () => setPage?.Invoke(Math.Max(0, candidates.Page - 1)))
                    .IsEnabled(candidates.Page > 0)
                    .AutomationName(L("Previous physical report inventory page")),
                TextBlock(L("Page ") + (candidates.Page + 1) + " / " +
                    Math.Max(1, (candidates.TotalMatches + PhysicalWorkspaceProjection.MaxVisibleCandidates - 1) /
                        PhysicalWorkspaceProjection.MaxVisibleCandidates)),
                Button(L("Next page"), () => setPage?.Invoke(candidates.Page + 1))
                    .IsEnabled((candidates.Page + 1) * PhysicalWorkspaceProjection.MaxVisibleCandidates <
                        candidates.TotalMatches)
                    .AutomationName(L("Next physical report inventory page"))),
            observed.HasObservations
                ? VStack(6,
                    TextBlock(L("Host-bound report observations (unqualified)")).Bold(),
                    ForEach(observed.Reports, run =>
                        HStack(8,
                            Button(UiSafetyPolicy.Preview(run.ReportArtifactId, 70),
                                () => SelectRun(run))
                                .AutomationName(L("Inspect accepted bound report ") + run.ReportArtifactId),
                            Button(L("A"), () => setLeft?.Invoke(PhysicalRunSelection.From(run)))
                                .AutomationName(L("Select ") + run.ReportArtifactId + L(" as compare left run")),
                            Button(L("B"), () => setRight?.Invoke(PhysicalRunSelection.From(run)))
                                .AutomationName(L("Select ") + run.ReportArtifactId + L(" as compare right run")))
                            .WithKey(run.Key)),
                    comparisons.Any(item => item.Comparable)
                        ? VStack(5,
                            TextBlock(L("Observed comparison · Unqualified")).Bold(),
                            ForEach(comparisons, item =>
                                TextBlock(item.Comparable
                                    ? item.Metric + " · A " + item.Left!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " · B " + item.Right!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " · Δ (B − A) " + item.Delta!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " " + item.Unit
                                    : item.Metric + " · blocked: " + item.Reason)
                                    .FontSize(12).WithKey(item.Metric)))
                        : TextBlock(L("Compare blocked: ") + comparisons[0].Reason).FontSize(12))
                : TextBlock(L("No host-selected report scope available. Comparison blocked."))
                    .FontSize(12).Opacity(0.75));

        Element unavailable = WorkspaceChrome.Empty(panes[(int)pane] + L(" · unavailable"),
            L(pane switch
            {
                PhysicalPane.Power => "No admitted activity, power methodology, voltage, coverage or power units. Unknown is not 0 W.",
                PhysicalPane.Placement => "EXT13 OpenROAD can expose area, not bounded placement coordinates. Inspect Area or Reports.",
                PhysicalPane.Routing => "No admitted routing/SPEF geometry or parasitic coverage. No native PnR viewer is launched.",
                PhysicalPane.DrcLvs => "No independently admitted DRC/LVS, waiver scope or signoff evidence.",
                _ => "No producer-owned, validated physical report and matching scope."
            }));

        Element center = pane switch
        {
            PhysicalPane.Overview => overview,
            PhysicalPane.Reports => reportInventory,
            PhysicalPane.Timing => observed.Reports.Any(r => r.Metrics.Any(m => m.Name is "wns" or "tns"))
                ? metricRows(L("Timing / WNS / TNS · exact signs preserved"),
                    m => m.Name is "wns" or "tns")
                : WorkspaceChrome.Empty(L("No admitted timing values"),
                    L("OpenSTA needs exact SDC, Liberty, netlist, corner and pinned time-unit configuration. No path IDs are published.")),
            PhysicalPane.Area => observed.Reports.Any(r => r.Metrics.Any(m => m.Name is "design-area" or "utilization"))
                ? metricRows(L("Area / utilization · observed method only"),
                    m => m.Name is "design-area" or "utilization")
                : WorkspaceChrome.Empty(L("No admitted area measurements"),
                    L("A Yosys cell count is not um². OpenROAD needs exact Liberty/LEF, target, corner and constraints.")),
            _ => unavailable
        };

        Element inspector = selectedRun is not null
            ? ScrollView(VStack(5,
                TextBlock(L("Run provenance · unqualified")).Bold().FontSize(16),
                InspectorLine(L("Report ID"), selectedRun.ReportArtifactId),
                InspectorLine(L("Tool/version"), selectedRun.Tool + " / " + selectedRun.ToolVersion),
                InspectorLine(L("Target"), selectedRun.Pins.TargetId),
                InspectorLine(L("Technology"), selectedRun.Pins.Implementation.ToString()),
                InspectorLine(L("Corner / mode"), selectedRun.Pins.Corner + " / " + selectedRun.Pins.Mode),
                InspectorLine(L("Run"), selectedRun.Pins.RunId),
                InspectorLine(L("Time unit"), selectedRun.Pins.TimeUnit),
                InspectorLine(L("Unit config SHA"), selectedRun.Pins.TimeUnitConfigurationSha256),
                InspectorLine(L("Report SHA"), selectedRun.ReportSha256),
                InspectorLine(L("Snapshot SHA"), selectedRun.Pins.SnapshotSha256),
                InspectorLine(L("Netlist SHA"), selectedRun.Pins.NetlistSha256),
                InspectorLine(L("SDC SHA"), selectedRun.Pins.ConstraintsSha256),
                InspectorLine(L("Liberty SHA"), selectedRun.Pins.LibertySha256),
                InspectorLine(L("Technology SHA"), selectedRun.Pins.TechnologySha256),
                InspectorLine(L("Device SHA"), selectedRun.Pins.DeviceSha256),
                InspectorLine(L("Produced UTC"), selectedRun.ReportProducedUtc),
                Button(L("Copy unqualified summary"), () => CopyRun(PhysicalRunSelection.From(selectedRun)))
                    .AutomationName(L("Copy bounded unqualified physical report summary")),
                copyStatus is { } feedback && feedback.Selection == runSelection
                    ? TextBlock(feedback.Message).FontSize(11) : Empty(),
                TextBlock(L("Bounded source report text")).Bold(),
                TextBlock(UiSafetyPolicy.Preview(selectedRun.Body, 4000)).FontSize(11)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock(L("Execution observed, evidence unqualified. No timing PASS or signoff."))
                    .FontSize(11)
            ).Padding(6))
            : selectedCandidate is not null
                ? ScrollView(VStack(5,
                    TextBlock(L("Manifest candidate · NoAdapter")).Bold().FontSize(16),
                    InspectorLine(L("Artifact ID"), selectedCandidate.ArtifactId),
                    InspectorLine(L("Format"), selectedCandidate.Format),
                    InspectorLine(L("Path"), selectedCandidate.RelativePath),
                    InspectorLine(L("Declared SHA"), selectedCandidate.DeclaredSha256),
                    InspectorLine(L("Observed SHA"), selectedCandidate.ObservedSha256),
                    InspectorLine(L("Declared size"), selectedCandidate.DeclaredBytes?.ToString()),
                    InspectorLine(L("Observed size"), selectedCandidate.ObservedBytes.ToString()),
                    InspectorLine(L("Integrity"), selectedCandidate.Inspection),
                    TextBlock(L("Published report text · candidate only")).Bold(),
                    selectedCandidatePreview?.Text is { } candidateText
                        ? TextBlock(UiSafetyPolicy.Preview(candidateText, 16_000))
                            .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                        : TextBlock(L(selectedCandidatePreview?.UnavailableReason ??
                            "No bounded text preview was captured by the loader."))
                            .FontSize(11).Opacity(0.75),
                    TextBlock(L("No independently bound target, corner, units, SDC, library or run. Never infer numeric metrics from this row."))
                        .FontSize(12)
                ).Padding(6))
                : VStack(8,
                    TextBlock(L("Physical Inspector")).Bold().FontSize(16),
                    TextBlock(L("Select a report or candidate to inspect exact digests and scope."))
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock(L("Candidate bytes establish integrity, not STA/PPA authority."))
                        .FontSize(12).Opacity(0.75)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)).Padding(8);

        return VStack(6,
            WorkspaceChrome.Header(L("Physical Design · report workbench"),
                L("Read-only reports · independently pinned observations only · no automatic EDA"), Props.Stale,
                L("Stale capture"), L("Structural only")),
            HStack(12,
                ComboBox(panes, Math.Clamp(paneIndex, 0, panes.Length - 1),
                    i => { setPane?.Invoke(i); setMetricPage?.Invoke(0); })
                    .Width(175).AutomationName(L("Select Physical Design subview")),
                observed.HasObservations
                    ? ComboBox(runChoices, currentRunIndex, i => {
                        SelectRun(i > 0 && i <= observed.Reports.Count
                            ? observed.Reports[i - 1] : null);
                    }).Width(205).AutomationName(L("Select pinned physical target corner and run"))
                    : TextBlock(L("Target/corner: no admitted pin")).FontSize(11),
                TextBlock(L("Artifact: ") + (observed.HasObservations
                    ? "Inspected · host-pinned EXT13" : data.ArtifactState)).FontSize(11)),
            TextBlock(L("Execution: ") + (observed.HasObservations
                ? L("Observed report bytes; tool run unqualified") : data.ExecutionState) +
                L(" · Evidence: ") + data.EvidenceState +
                L(" · Reports: ") + observed.Reports.Count + L(" bound / ") +
                data.TotalReportCandidates + L(" candidate(s)"))
                .FontSize(11).Opacity(0.75),
            Props.Stale
                ? VStack(8,
                    WorkspaceChrome.Empty(L("STALE · retained accepted publication"),
                        L("Previous selections and physical values are disabled. Re-open and revalidate the publication.")),
                    Button(L("Open a fresh publication"), () => Props.Browse?.Invoke())
                        .IsEnabled(Props.Browse is not null)
                        .AutomationName(L("Reopen approved studio publication through existing loader")))
                : Props.Session is null
                    ? VStack(8,
                        WorkspaceChrome.Empty(L("No accepted project"),
                            L("Open a published studio.project.json through the project loader; no sample metrics will be generated.")),
                        Button(L("Open published studio.project.json"), () => Props.Browse?.Invoke())
                            .IsEnabled(Props.Browse is not null)
                            .AutomationName(L("Open a publication through the existing StudioWorkspaceLoader")))
                    : Grid(
                        columns: [GridSize.Star(), GridSize.Px(290)],
                        rows: [GridSize.Star()],
                        ScrollView(VStack(8, center, WorkspaceChrome.Disclaimer(L(
                            "Published observations are UNQUALIFIED. No C# ↔ RTL equivalence or hardware proof is inferred."))).Padding(6))
                            .Grid(row: 0, column: 0),
                        inspector.Grid(row: 0, column: 1)
                    ).Height(505),
            observed.Rejections.Count == 0 ? Empty()
                : TextBlock(L("Blocked host binding(s): ") + observed.Rejections.Count +
                    " · " + UiSafetyPolicy.Preview(observed.Rejections[0], 220))
                    .FontSize(11)
        );
    }
}
