using CircuitWeave.Studio.UIv2.State;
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
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Tooling;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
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
    OpenStaWslTimingResult? OpenStaResult = null, Action? CancelOpenSta = null,
    RtlPhysicalHandoff? Handoff = null, OperationState<PhysicalOperationKind>? Operation = null);

internal enum PhysicalPane { Overview, Timing, Area, Power, Placement, Routing, DrcLvs, Reports }

/// <summary>
/// Physical workbench for accepted publications. It displays producer candidates
/// and host-bound reports; an explicit callback may run the isolated structural
/// experiment. Render itself performs no parsing, tool invocation or signoff.
/// </summary>
internal sealed class PhysicalWorkspacePage : Component<PhysicalPageProps>
{
    private readonly PhysicalProgressDialog _progressDialog = new();
    private readonly PhysicalRouteExportGate _routeExport = new();
    private bool _routeMounted;
    private static readonly string[] EnglishPanes =
        ["Overview", "Timing", "Area", "Power", "Placement", "Routing", "DRC/LVS", "Reports"];
    private static readonly string[] RussianPanes =
        ["Обзор", "Тайминг", "Площадь", "Энергопотребление", "Размещение", "Трассировка", "DRC/LVS", "Отчёты"];
    private static readonly string[] EnglishFpgaPanes =
        ["Overview", "Timing", "Resources", "Power", "Placement", "Routing", "Board constraints", "Reports"];
    private static readonly string[] RussianFpgaPanes =
        ["Обзор", "Тайминг", "Ресурсы", "Энергопотребление", "Размещение", "Трассировка", "Ограничения платы", "Отчёты"];

    public override Element Render()
    {
        string L(string text) => PhysicalUiStrings.Translate(text, Props.Language);
        Element InspectorLine(string key, string? value)
        {
            string preview = UiSafetyPolicy.Preview(value, 240);
            return Grid(columns: [GridSize.Px(220), GridSize.Star()], rows: [GridSize.Auto],
                TextBlock(key).Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    .Grid(row: 0, column: 0),
                TextBlock(preview).AutomationName(L(key) + ": " + preview)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    .Grid(row: 0, column: 1));
        }
        Element InspectorField(string key, string? value)
        {
            string preview = UiSafetyPolicy.Preview(value, 240);
            return VStack(3, TextBlock(key).Bold().FontSize(12)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock(preview).AutomationName(key + ": " + preview)
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));
        }
        (bool fpga, Action<bool>? setFpga) = UseState(false);
        (bool evidence, Action<bool>? setEvidence) = UseState(false);
        Element Evidence(Element content) => evidence ? content : Empty();
        Element Section(string icon, string title, params Element[] contents) =>
            Border(VStack(8,
                HStack(8, TextBlock(icon).FontSize(18), TextBlock(title).Bold().FontSize(17)),
                VStack(6, contents)).Padding(12)).Background(Theme.CardBackground);
        Element Table(params (string Name, string? Value, string Scope)[] rows) =>
            VStack(3,
                Grid(columns: [GridSize.Star(), GridSize.Star(), GridSize.Star()], rows: [GridSize.Auto],
                    TextBlock(L("METRIC")).Bold().Grid(row: 0, column: 0),
                    TextBlock(L("VALUE")).Bold().Grid(row: 0, column: 1),
                    TextBlock(L("SCOPE")).Bold().Grid(row: 0, column: 2)).Padding(8),
                ForEach(rows, row =>
                    Border(Grid(columns: [GridSize.Star(), GridSize.Star(), GridSize.Star()], rows: [GridSize.Auto],
                        TextBlock(row.Name).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 0),
                        TextBlock(UiSafetyPolicy.Preview(row.Value, 500)).Bold()
                            .AutomationName(row.Name + ": " + UiSafetyPolicy.Preview(row.Value, 500))
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 1),
                        TextBlock(row.Scope).FontSize(12).Opacity(0.8)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 2))
                        .Padding(8)).Background(Theme.CardBackground).WithKey(row.Name)));
        string? Number(double? number, string unit = "") => number is { } v && double.IsFinite(v)
            ? v.ToString("0.######", CultureInfo.InvariantCulture) + unit : null;
        string? Count(int? n) => n?.ToString(CultureInfo.InvariantCulture);
        Element Receipt(ToolRunStatus status, string message, Func<string> full) => VStack(4,
            TextBlock(status.ToString()).Bold(),
            TextBlock(UiSafetyPolicy.Preview(message, 300)).FontSize(12)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            TextBlock(L("Experiment only · Unmapped · not signoff")).FontSize(12),
            evidence ? TextBlock(full()).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty());
        string[] panes = Props.Language == UiLanguage.Russian
            ? (fpga ? RussianFpgaPanes : RussianPanes)
            : (fpga ? EnglishFpgaPanes : EnglishPanes);
        (int paneIndex, Action<int>? setPane) = UseState(0);
        (string search, Action<string>? setSearch) = UseState("");
        ((PhysicalRouteExportGate.Scope Scope, string Message)? routeDefCopyStatus,
            Action<(PhysicalRouteExportGate.Scope Scope, string Message)?>? setRouteDefCopyStatus) =
            UseState<(PhysicalRouteExportGate.Scope, string)?>(null);
        (bool routeBusy, Action<bool> setRouteBusy) = UseState(false);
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
        PhysicalProjectionKey projectionKey = new PhysicalProjectionKey(Props.Session, Props.Revision, Props.Stale);
        PhysicalWorkspaceData data = UseMemo(() => projectionKey.BuildSummary(), new object?[] { projectionKey });
        PhysicalWorkspaceProjection.CandidateInventory candidateInventory = UseMemo(() => projectionKey.BuildInventory(), new object?[] { projectionKey });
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
        PhysicalCandidatePage candidates = UseMemo(() => candidateInventory.Search(search, page),
            new object?[] { candidateInventory, search, page });
        PhysicalObservationData allObserved = UseMemo(() => PhysicalObservationProjection.Build(
            Props.Session, Props.Revision, Props.Stale, Props.BoundReports),
            new object[] { projectionKey, (object?)Props.BoundReports ?? DBNull.Value });
        PhysicalObservationData observed = UseMemo(() => allObserved with
        {
            Reports = allObserved.Reports.Where(r => r.Pins.Implementation ==
                (fpga ? PhysicalImplementationKind.Fpga : PhysicalImplementationKind.Asic)).ToArray()
        }, new object[] { allObserved, fpga });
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
            PhysicalObservationData current = PhysicalObservationProjection.Build(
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

        PhysicalRtlExperimentInput? experimentInput =
            PhysicalWorkspaceProjection.FindRtlExperimentInput(Props.Session, Props.Stale);
        UseEffect(() =>
        {
            if (Props.Handoff?.IsCurrent(Props.Session, Props.Revision, Props.Stale) == true)
                setExperiment?.Invoke((Props.Session, Props.Revision, Props.Handoff.TopHint));
            return static () => { };
        }, Props.Handoff, Props.Session, Props.Revision, Props.Stale);
        string experimentTop = PhysicalWorkspaceProjection.ResolveExperimentTop(experimentInput,
            ReferenceEquals(experiment.Session, Props.Session) && experiment.Revision == Props.Revision
                ? experiment.Top : null,
            Props.Handoff?.IsCurrent(Props.Session, Props.Revision, Props.Stale) == true
                ? Props.Handoff.TopHint : null);
        UseEffect(() =>
        {
            _routeMounted = true;
            return () => { _routeMounted = false; _routeExport.Invalidate(); };
        }, Array.Empty<object?>());
        PhysicalRouteExportGate.Scope? routeScope = _routeExport.Resolve(Props.Session, Props.Revision, Props.Stale || fpga,
            experimentInput, experimentTop, Props.OpenRoadResult);
        bool RouteCurrent(OpenRoadWslPhysicalResult result) => _routeMounted &&
            _routeExport.IsCurrent(routeScope, Props.Session, Props.Revision, Props.Stale, Props.OpenRoadResult) &&
            ReferenceEquals(routeScope?.Result, result);
        void RouteNotice(string message)
        {
            if (routeScope is not null) setRouteDefCopyStatus?.Invoke((routeScope, message));
        }

        void CopyOpenRoadRouteDef(OpenRoadWslPhysicalResult result)
        {
            if (!RouteCurrent(result) || _routeExport.Busy) return;
            if (result.Status != ToolRunStatus.CompletedUnqualified || result.RoutingDefText is null ||
                result.RoutingDefSha256 is null)
            {
                RouteNotice("No completed routed DEF is available to copy.");
                return;
            }
            string observedSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(result.RoutingDefText)));
            if (!string.Equals(observedSha, result.RoutingDefSha256, StringComparison.OrdinalIgnoreCase))
            {
                RouteNotice("Routed DEF integrity check failed; clipboard was not changed.");
                return;
            }
            try
            {
                DataPackage package = new();
                package.SetText(result.RoutingDefText);
                Clipboard.SetContent(package);
                RouteNotice("Exact routed DEF copied · SHA-256 " + observedSha);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                RouteNotice("Clipboard unavailable; routed DEF was not copied.");
            }
        }

        async Task SaveOpenRoadRouteBundle(OpenRoadWslPhysicalResult result)
        {
            if (!RouteCurrent(result) || routeScope is null) return;
            object? owner = _routeExport.TryBegin(routeScope);
            if (owner is null) return;
            bool CurrentSave() => RouteCurrent(result) && _routeExport.Owns(owner);
            try
            {
                setRouteBusy(true);
                string? path = await ProjectPicker.PickPhysicalRouteBundleOutputAsync();
                if (!CurrentSave()) return;
                if (path is null)
                {
                    RouteNotice(L("Route bundle save cancelled."));
                    return;
                }
                OpenRoadRouteBundleExporter.WriteNew(path, routeScope.Session.ProjectPath, result);
                RouteNotice(L("Route bundle saved") + " · " + Path.GetFullPath(path) +
                    " · routed DEF SHA-256 " + result.RoutingDefSha256);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or
                InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                if (CurrentSave())
                {
                    string detail = UiSafetyPolicy.Preview(ex.Message, 180);
                    RouteNotice(L("Route bundle save refused") + " (" + ex.GetType().Name + "): " +
                        detail + ". Choose a new local file outside the publication.");
                }
            }
            finally
            {
                if (_routeExport.Finish(owner) && _routeMounted) setRouteBusy(false);
            }
        }
        IReadOnlyList<PhysicalRunComparison> comparisons =
            PhysicalObservationProjection.CompareMetrics(a, b);
        bool hasComparableMetric = comparisons.Any(item => item.Comparable);
        bool showComparisonRows = hasComparableMetric ||
            comparisons.Select(item => item.Reason).Distinct(StringComparer.Ordinal).Skip(1).Any();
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
                rows.Length == 0 ? TextBlock(L("No resource measurements available"))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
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


        bool coreHlsPhysicalTargetMissing = experimentInput?.ProducerRootId is not null;
        FpgaQualificationScope fpgaScope = FpgaQualificationProjection.Build(Props.Session,
            Props.Revision, Props.Stale, experimentInput, experimentTop, Props.YosysResult,
            Props.NextpnrResult, observed, runSelection);
        AsicQualificationScope asicScope = AsicQualificationProjection.Build(Props.Session,
            Props.Revision, Props.Stale, experimentInput, experimentTop, Props.YosysResult,
            Props.OpenRoadResult, Props.OpenStaResult, observed, runSelection);
        // These are operation-level states, not percentages or current-file telemetry.
        List<string> runningOperations = new List<string>();
        List<Action> cancellationActions = new List<Action>();
        void AddRunning(bool running, string name, Action? cancel)
        {
            if (!running) return;
            runningOperations.Add(name);
            if (cancel is not null) cancellationActions.Add(cancel);
        }
        AddRunning(Props.YosysRunning, "Yosys", Props.CancelYosys);
        AddRunning(Props.NextpnrRunning, "nextpnr", Props.CancelNextpnr);
        AddRunning(Props.OpenRoadRunning, "OpenROAD routing", Props.CancelOpenRoad);
        AddRunning(Props.PowerRunning, "OpenROAD power", Props.CancelPower);
        AddRunning(Props.OpenStaRunning, "OpenSTA", Props.CancelOpenSta);
        Action? cancelRunning = Props.Operation?.CanCancel != false && runningOperations.Count > 0 && cancellationActions.Count == runningOperations.Count
            ? () => { foreach (Action cancel in cancellationActions) cancel(); } : null;
        UseEffect(() =>
        {
            _progressDialog.Update(runningOperations.Count > 0, string.Join(" · ", runningOperations),
                Props.Operation?.ArtifactId ?? experimentInput?.ArtifactId ?? "—",
                Props.Operation?.Top ?? (experimentTop.Length > 0 ? experimentTop : "—"),
                cancelRunning, Props.Language == UiLanguage.Russian, runningOperations.Count > 1,
                Props.Operation?.Phase);
            return static () => { };
        }, Props.YosysRunning, Props.NextpnrRunning, Props.OpenRoadRunning, Props.PowerRunning,
            Props.OpenStaRunning, Props.CancelYosys, Props.CancelNextpnr, Props.CancelOpenRoad,
            Props.CancelPower, Props.CancelOpenSta, experimentInput?.ArtifactId, experimentTop, Props.Language, Props.Operation);
        ToolProfileRow? yosysPin = Props.ToolsLoading || Props.ToolProfile?.CurrentSettings is null
            ? null : Props.ToolProfile.Pins.FirstOrDefault(p => p.Id == "oss-cad-suite");
        PhysicalToolIdentityDisplay yosysIdentity = PhysicalToolIdentityDisplay.From(yosysPin);
        bool hasWslRuntime = Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime is not null;
        bool hasSky130HdLiberty = Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime?.FileSha256
            .ContainsKey(YosysWslRuntimeSnapshot.Sky130HdLibertyKey) == true;
        bool hasNextpnrWslRuntime = Props.ToolProfile?.CurrentSettings?.Profile?.NextpnrWslRuntime is not null;
        bool hasOpenRoadWslRuntime = Props.ToolProfile?.CurrentSettings?.Profile?.OpenRoadWslRuntime is not null;
        OpenStaSampleExperimentProfile? openStaExperiment = Props.ToolProfile?.CurrentSettings?.Profile?.OpenStaSampleExperiment;
        bool hasOpenStaExperiment = !coreHlsPhysicalTargetMissing &&
            Props.ToolProfile?.CurrentSettings?.Profile?.OpenStaWslRuntime is not null &&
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
        string experimentScope = L("Experiment / Unqualified");
        string placementScope = L("Test geometry / Unqualified");
        string timingScope = L("Virtual clock / Unqualified");
        Element AsicArea(OpenRoadWslPhysicalResult r) => r.Status != ToolRunStatus.CompletedUnqualified
            ? TextBlock(r.Status.ToString()) : Table(
            (L("SKY130 mapped cell area"), Number(r.CellAreaUm2, " µm²"), placementScope),
            (L("Arbitrary test core area"), Number(r.CoreAreaUm2, " µm²"), placementScope),
            (L("Placement utilization"), Number(r.UtilizationPercent, "%"), placementScope),
            (L("Mapped cell count"), Count(r.CellCount), placementScope),
            (L("Placed cell count"), Count(r.PlacedCellCount), placementScope),
            (L("Placement failures"), Count(r.PlacementFailures), placementScope));
        Element AsicTiming(OpenRoadWslPhysicalResult r) => r.Status != ToolRunStatus.CompletedUnqualified
            ? TextBlock(r.Status.ToString()) : Table(
            (L("Experimental STA worst path"), r.ExperimentalStartpoint is null || r.ExperimentalEndpoint is null
                ? null : r.ExperimentalStartpoint + " → " + r.ExperimentalEndpoint, timingScope),
            (L("Experimental STA slack"), Number(r.ExperimentalWorstPathSlackNs, " ns"), timingScope));
        Element AsicRouting(OpenRoadWslPhysicalResult r) => r.Status != ToolRunStatus.CompletedUnqualified
            ? TextBlock(r.Status.ToString()) : Table(
            (L("Experimental routing metrics"), r.RoutingWireLengthReport, experimentScope),
            (L("Router DRC (self-reported)"), r.RoutingDrcMetricSummary, L("Independent DRC NotRun")),
            (L("Tapcells"), Count(r.TapCellCount), placementScope),
            (L("Connected tapcells"), Count(r.TapCellPowerGroundConnectionCount), placementScope),
            (L("Well continuity fillers"), Count(r.WellContinuityFillerCellCount), placementScope),
            (L("PDN special nets"), Count(r.PdnSpecialNetCount), placementScope),
            (L("PDN stripe segments"), Count(r.PdnStripeSegmentCount), placementScope));
        Element FpgaResources(NextpnrWslPhysicalResult r)
        {
            IReadOnlyList<PhysicalExperimentSummary.ResourceRow> metrics = PhysicalExperimentSummary.NextpnrResources(r);
            return VStack(4,
                TextBlock("CW-INT-15: " + fpgaScope.PlaceRoute.Relation +
                    " · experimental observations only; no current target acceptance")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                metrics.Count == 0 ? TextBlock(L("No resource measurements available"))
                    : Table(metrics.Select(m => (m.Name, (string?)(m.Used.ToString(CultureInfo.InvariantCulture) +
                        " / " + m.Available.ToString(CultureInfo.InvariantCulture)), L("Used / available · boardless"))).ToArray()));
        }
        Element YosysMetrics(YosysWslStructuralResult r)
        {
            if (r.Status != ToolRunStatus.CompletedUnqualified) return TextBlock(r.Status.ToString());
            if (r.AnalysisMode == YosysWslAnalysisMode.Sky130HdAreaEstimation)
                return Table((L("Mapped cell area"), r.CellAreaUnit is { Length: > 0 }
                    ? Number(r.CellArea, " " + r.CellAreaUnit) : null, L("Pre-placement estimate")));
            IReadOnlyList<KeyValuePair<string, int>> cells = PhysicalExperimentSummary.YosysCells(r);
            return cells.Count == 0 ? TextBlock(L("No resource measurements available"))
                : Table(cells.Select(m => (m.Key, (string?)m.Value.ToString(CultureInfo.InvariantCulture),
                    L("Cell count · not area"))).ToArray());
        }
        Element experimentResult = Empty();
        if (Props.YosysResult is { } runResult &&
            (runResult.AnalysisMode == YosysWslAnalysisMode.GenericStructure ||
             (fpga ? runResult.AnalysisMode == YosysWslAnalysisMode.Ice40HxSynthesis
                   : runResult.AnalysisMode == YosysWslAnalysisMode.Sky130HdAreaEstimation)))
        {
            experimentResult = Section("▦", L("Synthesis results"),
                Receipt(runResult.Status, runResult.Message, () => PhysicalExperimentSummary.Yosys(runResult)),
                fpga ? TextBlock("FPGA synthesis scope: " + fpgaScope.Synthesis.Relation + " · Unqualified")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) :
                    TextBlock("ASIC area scope: " + asicScope.Area.Relation + " · Unqualified")
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                YosysMetrics(runResult),
                Evidence(VStack(4,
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
                InspectorLine(L("Result JSON SHA"), runResult.JsonSha256))));
        }
        Element nextpnrResult = Empty();
        if (fpga && Props.NextpnrResult is { } physicalResult)
        {
            nextpnrResult = Section("▥", L("FPGA resource utilization"),
                Receipt(physicalResult.Status, physicalResult.Message, () => PhysicalExperimentSummary.Nextpnr(physicalResult)),
                TextBlock(L("iCE40 HX8K / CT256 · boardless · timing/power/signoff NotRun"))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                FpgaResources(physicalResult), Evidence(VStack(4,
                InspectorLine(L("P&R artifact ID"), physicalResult.ArtifactId),
                InspectorLine(L("P&R top"), physicalResult.Top),
                InspectorLine(L("P&R source SHA"), physicalResult.SourceSha256),
                InspectorLine(L("Yosys netlist SHA"), physicalResult.NetlistSha256),
                InspectorLine(L("nextpnr version"), physicalResult.ToolVersion),
                InspectorLine(L("nextpnr executable SHA"), physicalResult.ToolSha256),
                InspectorLine(L("nextpnr runtime identity"), physicalResult.RuntimeIdentitySha256),
                InspectorLine(L("PCF SHA-256 (empty experiment PCF)"), physicalResult.PcfSha256),
                InspectorLine(L("ASC SHA-256"), physicalResult.AscSha256),
                InspectorLine(L("Report SHA-256"), physicalResult.ReportSha256))));
        }
        Element openRoadResult = Empty();
        if (!fpga && Props.OpenRoadResult is { } openRoadRun)
        {
            openRoadResult = Section("▣", L("ASIC placement and routing results"),
                Receipt(openRoadRun.Status, openRoadRun.Message, () => PhysicalExperimentSummary.OpenRoad(openRoadRun)),
                openRoadRun.RamTargetEvidence is { } ramTarget
                    ? VStack(4,
                        InspectorLine(L("RAM target evidence"), $"{ramTarget.Status} · {ramTarget.EvidenceId}"),
                        InspectorLine(L("Candidate constraints SHA-256"), ramTarget.Subject.ConstraintsSha256),
                        InspectorLine(L("Target timing constraint binding"), ramTarget.Status))
                    : Empty(),
                openRoadRun.RamTargetObservation is { } observation
                    ? VStack(4,
                        TextBlock(L("Candidate-bound physical experiment")).Bold(),
                        InspectorLine(L("Candidate SHA-256"), observation.Candidate.CandidateSha256),
                        InspectorLine(L("Compiler invocation"), observation.Candidate.CompilerInvocation.ToString("D")),
                        InspectorLine(L("Experimental timing constraints SHA-256"), observation.ExperimentalSdcSha256),
                        InspectorLine(L("Cell area"), Number(observation.CellAreaUm2, " µm²")),
                        InspectorLine(L("Utilization"), Number(observation.UtilizationPercent, " %")),
                        InspectorLine(L("Cell count"), Count(observation.CellCount)),
                        InspectorLine(L("Experimental slack"), Number(observation.ExperimentalSlackNs, " ns")))
                    : Empty(),
                TextBlock("CW-INT-16: " + asicScope.PlaceRoute.Relation +
                    " · experimental observations only; no target acceptance")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                AsicArea(openRoadRun), TextBlock(L("Timing")).Bold(), AsicTiming(openRoadRun),
                TextBlock(L("Routing / DRC / power grid")).Bold(), AsicRouting(openRoadRun),
                Evidence(VStack(4,
                InspectorLine(L("OpenROAD artifact ID"), openRoadRun.ArtifactId),
                InspectorLine(L("OpenROAD top"), openRoadRun.Top),
                InspectorLine(L("OpenROAD source SHA"), openRoadRun.SourceSha256),
                InspectorLine(L("Mapped netlist SHA"), openRoadRun.NetlistSha256),
                InspectorLine(L("OpenROAD version"), openRoadRun.OpenRoadVersion),
                InspectorLine(L("OpenROAD executable SHA"), openRoadRun.OpenRoadSha256),
                InspectorLine(L("OpenROAD runtime identity"), openRoadRun.OpenRoadRuntimeIdentitySha256),
                InspectorLine(L("OpenROAD script SHA"), openRoadRun.PhysicalRecipeSha256),
                InspectorLine(L("Routed DEF SHA"), openRoadRun.RoutingDefSha256),
                InspectorLine(L("OpenROAD metrics SHA"), openRoadRun.MetricsSha256),
                InspectorLine(L("Experimental SDC SHA"), openRoadRun.TimingConstraintsSha256),
                InspectorLine(L("Experimental timing report SHA"), openRoadRun.TimingReportSha256),
                InspectorLine(L("Experimental route coverage SHA"), openRoadRun.RoutingGuideCoverageSha256),
                InspectorLine(L("OpenROAD router DRC metric SHA (not independent DRC)"), openRoadRun.RoutingDrcMetricSummarySha256))),
                Button(L("Copy exact routed DEF"), () => CopyOpenRoadRouteDef(openRoadRun))
                    .IsEnabled(routeScope is not null && !routeBusy)
                    .AutomationName(L("Copy exact OpenROAD routed DEF for independent diagnostics")),
                Button(L("Save routed DEF and receipt bundle"), () => _ = SaveOpenRoadRouteBundle(openRoadRun))
                    .IsEnabled(routeScope is not null && !routeBusy)
                    .AutomationName(L("Save bounded OpenROAD route and receipt ZIP bundle")),
                routeDefCopyStatus is { } routeDefStatus && ReferenceEquals(routeDefStatus.Scope, routeScope)
                    ? TextBlock(L(routeDefStatus.Message)).AutomationName("Routed DEF export status: " + routeDefStatus.Message)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    : Empty());
        }
        bool currentHxNetlist = Props.YosysResult is { Status: ToolRunStatus.CompletedUnqualified,
            AnalysisMode: YosysWslAnalysisMode.Ice40HxSynthesis, Json: not null, JsonSha256: not null } hx &&
            hx.ArtifactId == experimentInput?.ArtifactId && hx.Top == experimentTop &&
            string.Equals(hx.SourceSha256, experimentInput?.Sha256, StringComparison.OrdinalIgnoreCase);
        Element experimentPanel = experimentInput is null ? Empty() : Section("⚙", L("Experiment setup"),
            InspectorLine(L("Artifact ID"), experimentInput.ArtifactId),
            Evidence(InspectorLine(L("Observed SHA"), experimentInput.Sha256)),
            Props.Handoff?.IsCurrent(Props.Session, Props.Revision, Props.Stale) == true
                ? TextBlock(L("RTL lexical top hint · review before running; not a validated module identity."))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
            coreHlsPhysicalTargetMissing
                ? TextBlock("Selected Core HLS root and RTL top are exact candidates. Only generic structural analysis is available; target-specific actions remain blocked because this publication has no target-bound constraints or library.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                : Empty(),
            experimentInput.ProducerTop is not null
                ? InspectorLine(L("Top module"), experimentTop)
                : TextBox(experimentTop, value => setExperiment?.Invoke(
                        (Props.Session, Props.Revision, value[..Math.Min(value.Length, 129)])),
                    placeholderText: L("Top module"))
                    .AutomationName(L("Top module")),
            evidence && PhysicalWorkspaceProjection.IsExperimentTop(experimentTop)
                ? InspectorLine(L("Generic Yosys script"),
                    "read_verilog -sv input.sv; hierarchy -top " + experimentTop + "; proc; opt; write_json")
                : !PhysicalWorkspaceProjection.IsExperimentTop(experimentTop)
                    ? TextBlock(L("Enter a simple top module name.")) : Empty(),
            evidence && fpga && PhysicalWorkspaceProjection.IsExperimentTop(experimentTop)
                ? InspectorLine(L("iCE40 HX-family script"),
                    "read_verilog -sv input.sv; synth_ice40 -device hx -top " + experimentTop + "; write_json -")
                : Empty(),
            evidence && !fpga && PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && hasSky130HdLiberty
                ? InspectorLine(L("SKY130 HD Liberty script"),
                    "read_verilog -sv input.sv; synth -top " + experimentTop + " -noabc; dfflibmap; abc -liberty SKY130_HD_TT; stat -liberty SKY130_HD_TT -json")
                : Empty(),
            !fpga && hasOpenStaExperiment && Props.OpenStaRunning
                ? Button(L("Cancel standalone OpenSTA experiment"), () => Props.CancelOpenSta?.Invoke())
                    .IsEnabled(Props.CancelOpenSta is not null && Props.Operation?.CanCancel != false)
                    .AutomationName(L("Cancel the active isolated standalone OpenSTA experiment"))
                : !fpga && hasOpenStaExperiment
                    ? Button(L("Run independent OpenSTA on exact sample candidate"), () => Props.RunOpenSta?.Invoke(experimentInput!.ArtifactId, experimentTop))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.YosysRunning && !Props.NextpnrRunning &&
                            !Props.OpenRoadRunning && !Props.PowerRunning && Props.RunOpenSta is not null)
                        .AutomationName(L("Explicitly run the pinned standalone OpenSTA experiment on the exact sample source, mapped netlist, Liberty and SDC"))
                    : Empty(),
            !fpga && hasOpenStaExperiment
                ? InspectorLine(L("Independent OpenSTA experiment setup"), L("Pinned mapped sample netlist, SKY130 HD TT Liberty and 10 ns virtual clock; no placement parasitics/SPEF; sample-only and Unmapped"))
                : Empty(),
            !fpga && Props.OpenStaResult is { } staResult
                ? Section("◷", "OpenSTA",
                    Receipt(staResult.Status, staResult.Message, () => PhysicalExperimentSummary.OpenSta(staResult)),
                    Table((L("OpenSTA worst path"), staResult.Startpoint is null || staResult.Endpoint is null
                        ? null : staResult.Startpoint + " → " + staResult.Endpoint, timingScope),
                        (L("OpenSTA worst slack"), Number(staResult.WorstSlackNs, " ns"), timingScope)),
                    Evidence(VStack(4,
                    InspectorLine(L("OpenSTA report SHA"), staResult.TimingReportSha256),
                    InspectorLine(L("OpenSTA bounded report"), staResult.TimingReport))))
                : Empty(),
            Evidence(VStack(4, InspectorLine(L("Windows Yosys package SHA-256 (declared; not used here)"), yosysIdentity.ExecutableSha256),
            InspectorLine(L("WSL runtime identity SHA-256 (declared)"),
                Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime?.IdentitySha256),
            !fpga ? InspectorLine(L("SKY130 HD Liberty SHA-256 (declared)"), hasSky130HdLiberty
                ? Props.ToolProfile?.CurrentSettings?.Profile?.YosysWslRuntime?.FileSha256
                    .GetValueOrDefault(YosysWslRuntimeSnapshot.Sky130HdLibertyKey)
                : null) : Empty())),
            Props.YosysRunning
                ? Button(L("Cancel Yosys experiment"), () => Props.CancelYosys?.Invoke())
                    .IsEnabled(Props.CancelYosys is not null && Props.Operation?.CanCancel != false)
                    .AutomationName(L("Cancel the active isolated Yosys experiment"))
                : VStack(3,
                    Button(L("Run generic Yosys analysis"), () =>
                            Props.RunYosys?.Invoke(experimentInput.ArtifactId, experimentTop,
                                YosysWslAnalysisMode.GenericStructure))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasWslRuntime &&
                            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && Props.RunYosys is not null)
                        .AutomationName(L("Explicitly run pinned WSL Yosys on the accepted RTL snapshot")),
                    fpga ? Button(L("Run iCE40 HX-family synthesis"), () =>
                            Props.RunYosys?.Invoke(experimentInput.ArtifactId, experimentTop,
                                YosysWslAnalysisMode.Ice40HxSynthesis))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasWslRuntime &&
                            !coreHlsPhysicalTargetMissing &&
                            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && Props.RunYosys is not null)
                        .AutomationName(L("Explicitly synthesize the accepted RTL for the pinned iCE40 HX-family Yosys flow")) : Empty(),
                    !fpga ? Button(L("Estimate SKY130 HD standard-cell area"), () =>
                            Props.RunYosys?.Invoke(experimentInput.ArtifactId, experimentTop,
                                YosysWslAnalysisMode.Sky130HdAreaEstimation))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasWslRuntime &&
                            !coreHlsPhysicalTargetMissing &&
                            hasSky130HdLiberty && PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) &&
                            Props.RunYosys is not null)
                        .AutomationName(L("Explicitly map the accepted RTL to the pinned SKY130 HD Liberty library for a pre-placement area estimate")) : Empty()),
            fpga && currentHxNetlist && hasNextpnrWslRuntime && Props.NextpnrRunning
                ? Button(L("Cancel nextpnr placement/routing"), () => Props.CancelNextpnr?.Invoke())
                    .IsEnabled(Props.CancelNextpnr is not null && Props.Operation?.CanCancel != false)
                    .AutomationName(L("Cancel the active isolated nextpnr experiment"))
                : fpga && currentHxNetlist && hasNextpnrWslRuntime
                    ? Button(L("Run boardless nextpnr HX8K experiment"), () =>
                            Props.RunNextpnr?.Invoke(experimentInput!.ArtifactId, experimentTop))
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.NextpnrRunning && !Props.OpenRoadRunning &&
                            !coreHlsPhysicalTargetMissing && Props.RunNextpnr is not null)
                        .AutomationName(L("Explicitly run pinned nextpnr on the current exact Yosys HX netlist"))
                    : Empty(),
            !fpga && hasOpenRoadWslRuntime && Props.OpenRoadRunning
                ? Button(L("Cancel OpenROAD routing experiment"), () => Props.CancelOpenRoad?.Invoke())
                    .IsEnabled(Props.CancelOpenRoad is not null && Props.Operation?.CanCancel != false)
                    .AutomationName(L("Cancel the active isolated OpenROAD experiment"))
                : !fpga && hasOpenRoadWslRuntime
                    ? Button(L("Run SKY130 HD OpenROAD routing experiment"), () =>
                        {
                            setRouteDefCopyStatus?.Invoke(null);
                            Props.RunOpenRoad?.Invoke(experimentInput!.ArtifactId, experimentTop);
                        })
                        .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.YosysRunning &&
                            !Props.NextpnrRunning && experimentInput is not null &&
                            !coreHlsPhysicalTargetMissing &&
                            PhysicalWorkspaceProjection.IsExperimentTop(experimentTop) && Props.RunOpenRoad is not null)
                .AutomationName(L("Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot"))
                    : Empty(),
            !fpga && hasOpenRoadWslRuntime
                ? InspectorLine(L("OpenROAD experiment geometry"), L("Experimental 100 µm die, 5 µm core margin, 25% placement density; sample-only virtual-clock SDC for timing smoke"))
                : Empty(),
            !fpga && hasOpenRoadWslRuntime
                ? TextBlock(L("Pinned SKY130 HD OpenROAD placement, global/detailed routing and virtual-clock STA smoke available; target timing acceptance/PEX/power/signoff NotRun; lineage Unmapped"))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                : Empty(),
            !fpga && !coreHlsPhysicalTargetMissing && powerActivity is not null && experimentInput?.ArtifactId == powerActivity.ArtifactId &&
                string.Equals(experimentInput?.Sha256, powerActivity.SourceSha256, StringComparison.OrdinalIgnoreCase) &&
                experimentTop == powerActivity.Top
                ? VStack(4,
                    TextBlock(L("Synthetic activity power experiment: fixed Core rtl-000 only; 263 directed/LFSR vectors at 10 ns cadence; SKY130 HD TT model; not a project workload or signoff result.")).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    Props.PowerRunning
                        ? Button(L("Cancel power experiment"), () => Props.CancelPower?.Invoke())
                            .IsEnabled(Props.CancelPower is not null && Props.Operation?.CanCancel != false)
                        : Button(L("Run synthetic activity power experiment"), () => Props.RunPower?.Invoke(experimentInput!.ArtifactId, experimentTop))
                            .IsEnabled(!Props.Stale && !Props.ToolsLoading && !Props.YosysRunning && !Props.NextpnrRunning && !Props.OpenRoadRunning && hasPowerRuntimes && Props.RunPower is not null)
                            .AutomationName(L("Explicitly run the pinned synthetic activity power experiment")),
                    Props.PowerResult is { } powerResult
                        ? Section("ϟ", L("Power"),
                            Receipt(powerResult.Status, powerResult.Message, () => PhysicalExperimentSummary.Power(powerResult)),
                            Table((L("Synthetic activity total"), PhysicalExperimentSummary.SyntheticPowerTotal(powerResult), experimentScope),
                                (L("Direct VCD annotated pins"), Count(powerResult.DirectVcdAnnotatedPinCount), experimentScope),
                                (L("Unannotated cell pins"), Count(powerResult.UnannotatedCellPinCount), experimentScope)),
                            InspectorLine(L("Power report"), powerResult.PowerReport),
                            Evidence(VStack(4,
                            InspectorLine(L("VCD annotation"), powerResult.ActivityAnnotationReport),
                            InspectorLine(L("Activity VCD SHA"), powerResult.ActivityVcdSha256),
                            InspectorLine(L("Activity receipt SHA"), powerResult.ActivityReceiptSha256))))
                        : Empty())
                : Empty(),
            TextBlock(L(fpga
                ? "Boardless FPGA experiment only; board constraints and timing not admitted."
                : "ASIC sample experiments only; project timing, PEX and signoff not admitted."))
                .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));

        Element FpgaStage(string name, FpgaExperimentScope stage) => VStack(3,
            TextBlock(name + " · " + stage.Outcome + " · " + stage.Relation)
                .Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            InspectorField("Experiment artifact / top", (stage.ArtifactId ?? "Unknown") + " / " + (stage.Top ?? "Unknown")),
            InspectorField("RTL input SHA", stage.RtlSha256),
            InspectorField("Netlist SHA", stage.NetlistSha256),
            InspectorField("Tool version / executable SHA", (stage.ToolVersion ?? "Unknown") + " / " + (stage.ToolSha256 ?? "Unknown")),
            InspectorField("Runtime SHA", stage.RuntimeSha256));
        Element FpgaQualificationPanel() => Section("≡", "FPGA · CW-INT-15 · Qualification",
            TextBlock(fpgaScope.Gate + " · authority " + fpgaScope.Authority +
                " · independent decision " + fpgaScope.IndependentDecision)
                .Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            TextBlock("MatchingInputOnly compares artifact/top/RTL/netlist metadata, not run, device, clock, board or proof. No FPGA target approval.")
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            InspectorField("Current experiment RTL / top", (experimentInput?.ArtifactId ?? "Unknown") + " / " + experimentTop),
            InspectorField("Current experiment RTL SHA", experimentInput?.Sha256),
            FpgaStage("HX-family synthesis observation", fpgaScope.Synthesis),
            FpgaStage("Boardless HX8K/CT256 P&R observation", fpgaScope.PlaceRoute),
            InspectorField(fpgaScope.EmptyExperimentPcf ? "Empty experiment PCF SHA (not board constraints)" : "PCF SHA (board constraints not established)", fpgaScope.PcfSha256),
            InspectorField("ASC output SHA", fpgaScope.AscSha256),
            InspectorField("P&R report SHA", fpgaScope.ReportSha256),
            InspectorField("Qualified device / board / clock / run binding",
                fpgaScope.QualifiedDevice + " / " + fpgaScope.Board + " / " + fpgaScope.Clock + " / " + fpgaScope.RunBinding),
            InspectorField("Independent STA / board acceptance", fpgaScope.Sta + " / " + fpgaScope.BoardAcceptance),
            fpgaScope.ReportObservation is { } report
                ? VStack(3,
                    TextBlock("Selected EXT13 report only · Unqualified · separate scope").Bold(),
                    InspectorField("Target / run", report.Pins.TargetId + " / " + report.Pins.RunId),
                    InspectorField("Snapshot SHA", report.Pins.SnapshotSha256),
                    InspectorField("Device SHA", report.Pins.DeviceSha256),
                    InspectorField("Constraints SHA", report.Pins.ConstraintsSha256),
                    InspectorField("Netlist SHA", report.Pins.NetlistSha256),
                    InspectorField("Report SHA", report.ReportSha256))
                : TextBlock("No selected current FPGA EXT13 report; no scope is inferred from report names.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));

        Element AsicStage(string name, AsicExperimentScope stage) => VStack(3,
            TextBlock(name + " · " + stage.Outcome + " · " + stage.Relation)
                .Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            InspectorField("Experiment artifact / top", (stage.ArtifactId ?? "Unknown") + " / " + (stage.Top ?? "Unknown")),
            InspectorField("RTL input SHA", stage.RtlSha256),
            InspectorField("Liberty SHA (experiment)", stage.LibertySha256),
            InspectorField("Tool version / executable SHA", (stage.ToolVersion ?? "Unknown") + " / " + (stage.ToolSha256 ?? "Unknown")),
            InspectorField("Runtime SHA", stage.RuntimeSha256));
        Element AsicQualificationPanel() => Section("≡", "ASIC · CW-INT-16 · Qualification",
            TextBlock(asicScope.Gate + " · authority " + asicScope.Authority +
                " · independent decision " + asicScope.IndependentDecision)
                .Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            TextBlock("MatchingInputOnly compares experimental metadata, not approved PDK, corner, clock, same-run lineage or proof. No ASIC target approval.")
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            InspectorField("Current experiment RTL / top", (experimentInput?.ArtifactId ?? "Unknown") + " / " + experimentTop),
            InspectorField("Current experiment RTL SHA", experimentInput?.Sha256),
            AsicStage("SKY130 HD pre-placement area observation", asicScope.Area),
            InspectorField("Area statistics JSON SHA (not netlist)", asicScope.AreaStatisticsSha256),
            AsicStage("OpenROAD sample placement / routing observation", asicScope.PlaceRoute),
            InspectorField("OpenROAD mapped netlist SHA", asicScope.RouteNetlistSha256),
            InspectorField("OpenROAD Yosys executable / runtime SHA", (asicScope.RouteYosysSha256 ?? "Unknown") + " / " + (asicScope.RouteYosysRuntimeSha256 ?? "Unknown")),
            InspectorField("Technology LEF SHA", asicScope.TechnologyLefSha256),
            InspectorField("Cell LEF SHA", asicScope.CellLefSha256),
            InspectorField("Physical recipe SHA", asicScope.PhysicalRecipeSha256),
            InspectorField("Metrics SHA", asicScope.RouteMetricsSha256),
            InspectorField("Routed DEF SHA", asicScope.RoutedDefSha256),
            InspectorField("Virtual-clock SDC SHA (not target constraints)", asicScope.VirtualSdcSha256),
            InspectorField("Virtual-clock STA report SHA (experiment)", asicScope.VirtualTimingReportSha256),
            InspectorField("Router DRC report SHA (not independent DRC)", asicScope.RouterDrcReportSha256),
            InspectorField("Router DRC metric SHA (not independent DRC)", asicScope.RouterDrcMetricSha256),
            AsicStage("Standalone OpenSTA sample observation (not independent Q)", asicScope.StandaloneSta),
            InspectorField("Standalone netlist SHA", asicScope.StandaloneNetlistSha256),
            InspectorField("Standalone SDC SHA", asicScope.StandaloneSdcSha256),
            InspectorField("Standalone timing report SHA", asicScope.StandaloneTimingReportSha256),
            InspectorField("Area / route Liberty comparison only", asicScope.AreaRouteLibertyRelation.ToString()),
            InspectorField("Route / standalone STA netlist, Liberty, SDC comparison only", asicScope.RouteStaPinRelation.ToString()),
            InspectorField("Qualified target / PDK / corners", asicScope.Target + " / " + asicScope.Pdk + " / " + asicScope.Corners),
            InspectorField("Qualified clock / constraints and run binding", asicScope.ClockAndConstraints + " / " + asicScope.RunBinding),
            InspectorField("Independent STA / DRC / LVS / signoff", asicScope.IndependentSta + " / " + asicScope.IndependentDrc + " / " + asicScope.IndependentLvs + " / " + asicScope.Signoff),
            asicScope.ReportObservation is { } asicReport
                ? VStack(3,
                    TextBlock("Selected ASIC EXT13 report only · Unqualified · separate scope").Bold(),
                    InspectorField("Target / run", asicReport.Pins.TargetId + " / " + asicReport.Pins.RunId),
                    InspectorField("Corner / mode", asicReport.Pins.Corner + " / " + asicReport.Pins.Mode),
                    InspectorField("Snapshot SHA", asicReport.Pins.SnapshotSha256),
                    InspectorField("Netlist SHA", asicReport.Pins.NetlistSha256),
                    InspectorField("Constraints SHA", asicReport.Pins.ConstraintsSha256),
                    InspectorField("Liberty SHA", asicReport.Pins.LibertySha256),
                    InspectorField("Technology SHA", asicReport.Pins.TechnologySha256),
                    InspectorField("Time unit / configuration SHA", asicReport.Pins.TimeUnit + " / " + (asicReport.Pins.TimeUnitConfigurationSha256 ?? "Unknown")),
                    InspectorField("Report SHA", asicReport.ReportSha256))
                : TextBlock("No selected current ASIC EXT13 report; no scope is inferred from report names.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));

        Element overview = VStack(12,
            Section(fpga ? "▥" : "▣", fpga ? "FPGA · iCE40" : "ASIC · SKY130 HD",
                TextBlock(L(fpga
                    ? "FPGA synthesis and boardless place/route; no board acceptance."
                    : "ASIC area, placement, routing, timing and power observations; no signoff."))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                Table((L("Bound reports"), observed.Reports.Count.ToString(CultureInfo.InvariantCulture), L("Observed / Unqualified")),
                    (L("Report candidates"), data.TotalReportCandidates.ToString(CultureInfo.InvariantCulture), L("Shared inventory")))),
            Props.Operation?.Outcome == ToolRunStatus.CleanupUnconfirmed
                ? TextBlock(Props.Language == UiLanguage.Russian
                    ? "Очистка не подтверждена. Новые физические эксперименты заблокированы в этой сессии Studio. Проверьте очистку хоста."
                    : "Cleanup unconfirmed. Further physical experiments are blocked in this Studio session. Inspect host cleanup.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                : Empty(),
            fpga ? FpgaQualificationPanel() : AsicQualificationPanel(),
            experimentPanel, experimentResult, nextpnrResult, openRoadResult,
            evidence || experimentInput is null
                ? Section("≡", L("Publication prerequisites"), prerequisiteTable, netlistSummary) : Empty(),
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
            Section("⚙", L("Tool readiness"),
                !fpga ? TextBlock(L("OpenSTA: ") + (evidence ? openStaRuntimeStatus : ToolStatus("opensta")))
                    .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                !fpga ? TextBlock(L("OpenROAD WSL experiment runtime: ") +
                    (evidence ? openRoadRuntimeStatus : hasOpenRoadWslRuntime ? L("Declared runtime") : ToolStatus("openroad")))
                    .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                Button(L("Tool Center"), () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName(L("Open Tool Center to inspect physical tool profile")),
                fpga && Props.ToolInspecting
                    ? Button(L("Cancel tool inspection"), () => Props.CancelToolInspection?.Invoke())
                        .IsEnabled(Props.CancelToolInspection is not null)
                        .AutomationName(L("Cancel the running external tool inspection"))
                    : fpga ? Button(L("Check nextpnr --version once"), () =>
                        Props.InspectNextpnrVersion?.Invoke("nextpnr-ice40"))
                        .IsEnabled(CanInspectNextpnrVersion())
                        .AutomationName(L("Explicitly check the pinned nextpnr version once; no design input is launched")) : Empty(),
                fpga ? TextBlock(L(" · nextpnr-ice40 package: ") + ToolStatus("nextpnr-ice40"))
                    .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                fpga ? TextBlock(L(" · nextpnr HX8K data: ") + NextpnrTargetDataStatus())
                    .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                fpga && evidence ? TextBlock(nextpnrIdentitySummary)
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                    .AutomationName(nextpnrIdentitySummary) : Empty()),
            Evidence(TextBlock(L("Qualified Stage 8 runs require producer-bound netlist, target, constraints and ordered stage lineage, qualified pinned tool/runtime/PDK, and a reviewed isolated cancellable broker."))
                .FontSize(11).Opacity(0.75).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)));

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
                    showComparisonRows
                        ? VStack(5,
                            TextBlock(L(hasComparableMetric
                                ? "PairForReview · observed comparison · Unqualified" : "Compare blocked")).Bold(),
                            ForEach(comparisons, item =>
                                TextBlock(item.Comparable
                                    ? item.Metric + " · A " + item.Left!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " · B " + item.Right!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " · Δ (B − A) " + item.Delta!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " " + item.Unit
                                    : item.Metric + " · " + L(item.Reason))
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
                PhysicalPane.DrcLvs when fpga => "No admitted board pinout, PCF, clock or board acceptance. Boardless routing does not establish board readiness.",
                PhysicalPane.DrcLvs => "No independently admitted DRC/LVS, waiver scope or signoff evidence.",
                _ => "No producer-owned, validated physical report and matching scope."
            }));

        Element center = pane switch
        {
            PhysicalPane.Overview => overview,
            PhysicalPane.Reports => reportInventory,
            PhysicalPane.Timing => VStack(8,
                !fpga && Props.OpenRoadResult is { } timingRun
                    ? Section("◷", L("Experimental timing · Unqualified"),
                        TextBlock("CW-INT-16: " + asicScope.PlaceRoute.Relation + " · virtual clock; not independent STA"),
                        AsicTiming(timingRun)) : Empty(),
                !fpga && Props.OpenStaResult is { } standalone
                    ? Section("◷", "OpenSTA · sample / Unqualified",
                        TextBlock("CW-INT-16: " + asicScope.StandaloneSta.Relation + " · not independent Q STA"),
                        Table((L("OpenSTA worst slack"),
                        Number(standalone.WorstSlackNs, " ns"), timingScope))) : Empty(),
                observed.Reports.Any(r => r.Metrics.Any(m => m.Name is "wns" or "tns"))
                    ? metricRows(L("Timing / WNS / TNS · exact signs preserved"), m => m.Name is "wns" or "tns")
                    : WorkspaceChrome.Empty(L("No admitted timing values"),
                        L("OpenSTA needs exact SDC, Liberty, netlist, corner and pinned time-unit configuration. No path IDs are published."))),
            PhysicalPane.Area or PhysicalPane.Placement => VStack(8,
                !fpga && Props.OpenRoadResult is { } areaRun
                    ? Section("▣", L("ASIC placement and routing results"),
                        TextBlock("CW-INT-16: " + asicScope.PlaceRoute.Relation + " · test geometry"),
                        AsicArea(areaRun)) : Empty(),
                fpga && Props.NextpnrResult is { } resourceRun
                    ? Section("▥", L("FPGA resource utilization"), FpgaResources(resourceRun)) : Empty(),
                observed.Reports.Any(r => r.Metrics.Any(m => m.Name is "design-area" or "utilization"))
                    ? metricRows(L("Area / utilization · observed method only"), m => m.Name is "design-area" or "utilization")
                    : unavailable),
            PhysicalPane.Routing or PhysicalPane.DrcLvs => VStack(8,
                !fpga && Props.OpenRoadResult is { } routeRun
                    ? Section("▣", L("Routing / DRC / power grid"),
                        TextBlock("CW-INT-16: " + asicScope.PlaceRoute.Relation + " · independent DRC/LVS Missing"),
                        AsicRouting(routeRun)) : Empty(),
                fpga && pane == PhysicalPane.Routing && Props.NextpnrResult is { } pnrRun
                    ? Section("▥", L("FPGA resource utilization"), FpgaResources(pnrRun)) : Empty(),
                unavailable),
            PhysicalPane.Power => VStack(8,
                !fpga && Props.PowerResult is { } powerRun
                    ? Section("ϟ", L("Power"), Receipt(powerRun.Status, powerRun.Message,
                        () => PhysicalExperimentSummary.Power(powerRun)),
                        Table((L("Synthetic activity total"), PhysicalExperimentSummary.SyntheticPowerTotal(powerRun), experimentScope),
                            (L("Direct VCD annotated pins"), Count(powerRun.DirectVcdAnnotatedPinCount), experimentScope),
                            (L("Unannotated cell pins"), Count(powerRun.UnannotatedCellPinCount), experimentScope)),
                        InspectorLine(L("Power report"), powerRun.PowerReport)) : Empty(),
                unavailable),
            _ => unavailable
        };

        Element inspector = selectedRun is not null
            ? ScrollView(VStack(5,
                TextBlock(L("Run provenance · unqualified")).Bold().FontSize(16),
                InspectorField(L("Report ID"), selectedRun.ReportArtifactId),
                InspectorField(L("Tool/version"), selectedRun.Tool + " / " + selectedRun.ToolVersion),
                InspectorField(L("Target"), selectedRun.Pins.TargetId),
                InspectorField(L("Technology"), selectedRun.Pins.Implementation.ToString()),
                InspectorField(L("Corner / mode"), selectedRun.Pins.Corner + " / " + selectedRun.Pins.Mode),
                InspectorField(L("Run"), selectedRun.Pins.RunId),
                InspectorField(L("Time unit"), selectedRun.Pins.TimeUnit),
                InspectorField(L("Unit config SHA"), selectedRun.Pins.TimeUnitConfigurationSha256),
                InspectorField(L("Report SHA"), selectedRun.ReportSha256),
                InspectorField(L("Snapshot SHA"), selectedRun.Pins.SnapshotSha256),
                InspectorField(L("Netlist SHA"), selectedRun.Pins.NetlistSha256),
                InspectorField(L("SDC SHA"), selectedRun.Pins.ConstraintsSha256),
                InspectorField(L("Liberty SHA"), selectedRun.Pins.LibertySha256),
                InspectorField(L("Technology SHA"), selectedRun.Pins.TechnologySha256),
                InspectorField(L("Device SHA"), selectedRun.Pins.DeviceSha256),
                InspectorField(L("Produced UTC"), selectedRun.ReportProducedUtc),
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
                    InspectorField(L("Artifact ID"), selectedCandidate.ArtifactId),
                    InspectorField(L("Format"), selectedCandidate.Format),
                    InspectorField(L("Path"), selectedCandidate.RelativePath),
                    InspectorField(L("Declared SHA"), selectedCandidate.DeclaredSha256),
                    InspectorField(L("Observed SHA"), selectedCandidate.ObservedSha256),
                    InspectorField(L("Declared size"), selectedCandidate.DeclaredBytes?.ToString()),
                    InspectorField(L("Observed size"), selectedCandidate.ObservedBytes.ToString()),
                    InspectorField(L("Integrity"), selectedCandidate.Inspection),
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

        bool busy = Props.YosysRunning || Props.NextpnrRunning || Props.OpenRoadRunning ||
            Props.OpenStaRunning || Props.PowerRunning || Props.ToolInspecting;
        void SwitchTechnology(bool nextFpga)
        {
            if (busy || nextFpga == fpga) return;
            setFpga?.Invoke(nextFpga);
            setPane?.Invoke(0);
            SelectRun(null);
            setSelection?.Invoke(null);
            setLeft?.Invoke(null);
            setRight?.Invoke(null);
        }
        Element header = VStack(6,
            WorkspaceChrome.Header(L("Physical Design · report workbench"),
                L("Read-only reports · independently pinned observations only · no automatic EDA"), Props.Stale,
                L("Stale capture"), L("Structural only")),
            HStack(8,
                Button((fpga ? "▣ " : "● ") + "ASIC · SKY130 HD", () => SwitchTechnology(false))
                    .IsEnabled(!busy).AutomationName("ASIC workspace"),
                Button((fpga ? "● " : "▥ ") + "FPGA · iCE40", () => SwitchTechnology(true))
                    .IsEnabled(!busy).AutomationName("FPGA workspace"),
                Button(L(evidence ? "Hide technical evidence" : "Show technical evidence"),
                    () => setEvidence?.Invoke(!evidence)).AutomationName(evidence
                        ? "Hide technical evidence" : "Show technical evidence")),
            HStack(12,
                ComboBox(panes, Math.Clamp(paneIndex, 0, panes.Length - 1),
                    i => { setPane?.Invoke(i); setMetricPage?.Invoke(0); })
                    .IsEnabled(!busy).Width(175).AutomationName(L("Select Physical Design subview")),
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
                .FontSize(11).Opacity(0.75).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));
        bool showInspector = pane == PhysicalPane.Reports || selectedRun is not null || selectedCandidate is not null;
        Element body = Props.Stale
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
                        columns: [GridSize.Star(), GridSize.Px(showInspector ? 290 : 0)],
                        rows: [GridSize.Star()],
                        ScrollView(VStack(8, center, WorkspaceChrome.Disclaimer(L(
                            "Published observations are UNQUALIFIED. No C# ↔ RTL equivalence or hardware proof is inferred."))).Padding(6))
                            .Grid(row: 0, column: 0),
                        (showInspector ? inspector : Empty()).Grid(row: 0, column: 1)
                    );
        return Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
            header.Grid(row: 0, column: 0),
            body.Grid(row: 1, column: 0),
            (observed.Rejections.Count == 0 ? Empty()
                : TextBlock(L("Blocked host binding(s): ") + observed.Rejections.Count +
                    " · " + UiSafetyPolicy.Preview(observed.Rejections[0], 220))
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)).Grid(row: 2, column: 0))
            .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Stretch)
            .OnMount(root => _progressDialog.Attach(root))
            .OnUnmount(_ => _progressDialog.Detach());
    }
}
