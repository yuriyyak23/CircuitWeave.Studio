using System.Globalization;
using Windows.ApplicationModel.DataTransfer;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Tooling;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record PhysicalPageProps(StudioWorkspaceSession? Session, bool Stale,
    Action<WorkbenchView> Navigate, long Revision = 0,
    IReadOnlyList<PhysicalBoundReport>? BoundReports = null, Action? Browse = null,
    ToolProfileSnapshot? ToolProfile = null, bool ToolsLoading = false,
    UiLanguage Language = UiLanguage.English);

internal enum PhysicalPane { Overview, Timing, Area, Power, Placement, Routing, DrcLvs, Reports }

/// <summary>
/// Native read-only physical workbench. The normal loader supplies candidates,
/// not host-bound reports. There is no parser, tool invocation or signoff in Render.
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
        Element InspectorLine(string key, string? value) => Grid(
            columns: [GridSize.Px(108), GridSize.Star()], rows: [GridSize.Auto],
            TextBlock(key).Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                .Grid(row: 0, column: 0),
            TextBlock(UiSafetyPolicy.Preview(value, 240))
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                .Grid(row: 0, column: 1));
        string[] panes = Props.Language == UiLanguage.Russian ? RussianPanes : EnglishPanes;
        (int paneIndex, Action<int>? setPane) = UseState(0);
        (string search, Action<string>? setSearch) = UseState("");
        (int page, Action<int>? setPage) = UseState(0);
        (int metricPage, Action<int>? setMetricPage) = UseState(0);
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
        string ToolStatus(string id)
        {
            if (Props.ToolsLoading) return L("Loading");
            if (Props.ToolProfile?.Readiness == ToolReadiness.Stale) return L("Stale profile");
            if (Props.ToolProfile?.CurrentSettings?.Profile is null) return L("Profile unavailable");
            string? readiness = Props.ToolProfile.Pins.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                ?.Readiness.ToString();
            return readiness is null ? L("No pin in profile") : readiness;
        }
        PhysicalCandidatePage candidates =
            PhysicalWorkspaceProjection.SearchCandidates(Props.Session, Props.Stale, search, page);
        PhysicalObservationData observed = PhysicalObservationProjection.Build(
            Props.Session, Props.Revision, Props.Stale, Props.BoundReports);
        PhysicalReportCandidate? selectedCandidate = candidates.Rows.FirstOrDefault(x =>
            selection?.IsCurrent(Props.Session, Props.Revision, Props.Stale, x) == true);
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
                        TextBlock(UiSafetyPolicy.Preview(item.Detail, 260)).FontSize(12)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock(UiSafetyPolicy.Preview(item.NextStep, 170))
                            .FontSize(11).Opacity(0.7)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap))
                        .Grid(row: 0, column: 2)).Padding(7)).Background(Theme.CardBackground).WithKey(item.Name)));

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

        Element overview = VStack(10,
            TextBlock(L("Publication prerequisites")).Bold().FontSize(17),
            prerequisiteTable,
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
                TextBlock(L("OpenSTA: ") + ToolStatus("opensta") + " · OpenROAD: " + ToolStatus("openroad"))
                    .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                Button(L("Tool Center"), () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName(L("Open Tool Center to inspect physical tool profile"))),
            TextBlock(L("Physical Design reads reports. Tool launch is unavailable here."))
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
