using System.Globalization;
using Windows.ApplicationModel.DataTransfer;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Tooling;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record PhysicalPageProps(StudioWorkspaceSession? Session, bool Stale,
    Action<WorkbenchView> Navigate, long Revision = 0,
    IReadOnlyList<PhysicalBoundReport>? BoundReports = null, Action? Browse = null,
    ToolProfileSnapshot? ToolProfile = null, bool ToolsLoading = false);

internal enum PhysicalPane { Overview, Timing, Area, Power, Placement, Routing, DrcLvs, Reports }

/// <summary>
/// Native read-only physical workbench. The normal loader supplies candidates,
/// not host-bound reports. There is no parser, tool invocation or signoff in Render.
/// </summary>
internal sealed class PhysicalWorkspacePage : Component<PhysicalPageProps>
{
    private static readonly string[] Panes =
        ["Overview", "Timing", "Area", "Power", "Placement", "Routing", "DRC/LVS", "Reports"];

    public override Element Render()
    {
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

        PhysicalPane pane = (PhysicalPane)Math.Clamp(paneIndex, 0, Panes.Length - 1);
        PhysicalWorkspaceData data = PhysicalWorkspaceProjection.Build(Props.Session, Props.Stale);
        string ToolStatus(string id)
        {
            if (Props.ToolsLoading) return "Loading";
            if (Props.ToolProfile?.Readiness == ToolReadiness.Stale) return "Stale profile";
            if (Props.ToolProfile?.CurrentSettings?.Profile is null) return "Profile unavailable";
            return Props.ToolProfile.Pins.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                ?.Readiness.ToString() ?? "No pin in profile";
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
        string[] runChoices = new[] { "All independently pinned runs" }.Concat(
            observed.Reports.Select(r => UiSafetyPolicy.Preview(
                r.Pins.TargetId + " · " + r.Pins.Corner + " · " + r.Pins.RunId, 90))).ToArray();
        int currentRunIndex = Math.Max(0,
            Array.FindIndex(observed.Reports.ToArray(), r => r.Key == selectedRun?.Key) + 1);

        Element prerequisiteTable = VStack(5,
            HStack(8,
                TextBlock("REQUIRED INPUT").Width(175).Bold(),
                TextBlock("ARTIFACT STATE").Width(115).Bold(),
                TextBlock("OBSERVATION / NEXT STEP").Bold()),
            ForEach(data.Prerequisites, item =>
                Border(HStack(8,
                    TextBlock(item.Name).Width(175).Bold(),
                    TextBlock(item.State.ToString()).Width(115),
                    VStack(3,
                        TextBlock(UiSafetyPolicy.Preview(item.Detail, 260)).FontSize(12),
                        TextBlock(UiSafetyPolicy.Preview(item.NextStep, 170))
                            .FontSize(11).Opacity(0.7))
                ).Padding(7)).Background(Theme.CardBackground).WithKey(item.Name)));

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
                TextBlock("Observed / Unqualified · exact pinned EXT13 report values. No signoff.")
                    .FontSize(12).Opacity(0.75),
                HStack(8,
                    TextBlock("METRIC").Width(105).Bold(),
                    TextBlock("VALUE").Width(110).Bold(),
                    TextBlock("UNIT").Width(65).Bold(),
                    TextBlock("CORNER / MODE").Bold()),
                ForEach(rows.Skip(current * PhysicalWorkspaceProjection.MaxVisibleCandidates)
                    .Take(PhysicalWorkspaceProjection.MaxVisibleCandidates),
                    item => Button(HStack(8,
                        TextBlock(item.metric.Name).Width(105),
                        TextBlock(item.metric.DisplayValue).Width(110),
                        TextBlock(item.metric.Unit).Width(65),
                        TextBlock(UiSafetyPolicy.Preview(item.report.Pins.Corner + " / " +
                            item.report.Pins.Mode, 65))),
                        () => SelectRun(item.report))
                        .AutomationName("Inspect physical " + item.metric.Name + " from " +
                            UiSafetyPolicy.Preview(item.report.ReportArtifactId, 90))
                        .WithKey(item.report.Key + ":" + item.metric.Name)),
                HStack(8,
                    Button("Previous metrics", () => setMetricPage?.Invoke(Math.Max(0, current - 1)))
                        .IsEnabled(current > 0).AutomationName("Previous physical metrics page"),
                    TextBlock("Rows " + rows.Length + " · page " + (current + 1) + " / " + (last + 1)),
                    Button("Next metrics", () => setMetricPage?.Invoke(current + 1))
                        .IsEnabled(current < last).AutomationName("Next physical metrics page")),
                pane == PhysicalPane.Timing
                    ? TextBlock("Timing path histogram unavailable. The bound report provides aggregate WNS/TNS; path samples and endpoints are unavailable.")
                        .FontSize(11).Opacity(0.7)
                    : Empty());
        }

        Element overview = VStack(10,
            TextBlock("Publication prerequisites").Bold().FontSize(17),
            prerequisiteTable,
            observed.HasObservations
                ? VStack(5,
                    TextBlock("Observed reports · " + observed.Reports.Count +
                        " independently bound report(s)").Bold(),
                    ForEach(observed.Reports, run =>
                        Button(run.Tool + " / " + UiSafetyPolicy.Preview(run.ReportArtifactId, 48) +
                            " · " + UiSafetyPolicy.Preview(run.Pins.TargetId + " / " +
                                run.Pins.Corner, 64),
                            () => { SelectRun(run); setPane?.Invoke(7); })
                            .AutomationName("Inspect bound physical report " + run.ReportArtifactId)
                            .WithKey(run.Key)))
                : VStack(6,
                    TextBlock("No admitted physical observations. Manifest media type alone cannot select target, corner, SDC, libraries or units.")
                        .FontSize(12),
                    HStack(8,
                        Button("Inspect report candidates", () => setPane?.Invoke(7))
                            .AutomationName("Open bounded physical report manifest inventory"),
                        Button("Inspect RTL", () => Props.Navigate(WorkbenchView.Rtl))
                            .AutomationName("Open RTL without starting EDA"))),
            HStack(8,
                TextBlock("OpenSTA: " + ToolStatus("opensta") + " · OpenROAD: " + ToolStatus("openroad"))
                    .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                Button("Tool Center", () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName("Open Tool Center to inspect physical tool profile")),
            TextBlock("Physical Design reads reports. Tool launch is unavailable here.")
                .FontSize(11).Opacity(0.75));

        Element reportInventory = VStack(7,
            HStack(8,
                TextBox(search, value => { setSearch?.Invoke(value); setPage?.Invoke(0); },
                    placeholderText: "Filter artifact ID or format (128 characters max)")
                    .Width(295).AutomationName("Search physical report candidates"),
                TextBlock("Candidates " + candidates.TotalMatches +
                    (candidates.Incomplete ? " · incomplete first-4096 scan" : ""))
                    .FontSize(12)),
            HStack(7,
                TextBlock("ARTIFACT / FORMAT").Width(210).Bold(),
                TextBlock("OBSERVED BYTES").Width(100).Bold(),
                TextBlock("INTEGRITY").Bold()),
            candidates.QueryTooLong
                ? WorkspaceChrome.Empty("Filter refused", "Use 128 or fewer characters.")
                : candidates.Rows.Count == 0
                    ? WorkspaceChrome.Empty("No matching reports",
                        "Open a genuine producer publication. Neither Yosys nor generic verification JSON is an STA report.")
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
                                .AutomationName("Inspect physical candidate " +
                                    UiSafetyPolicy.Preview(report.ArtifactId, 90) +
                                    " (not an admitted physical report)")
                                .WithKey(report.Key))),
            HStack(8,
                Button("Previous page", () => setPage?.Invoke(Math.Max(0, candidates.Page - 1)))
                    .IsEnabled(candidates.Page > 0)
                    .AutomationName("Previous physical report inventory page"),
                TextBlock("Page " + (candidates.Page + 1) + " / " +
                    Math.Max(1, (candidates.TotalMatches + PhysicalWorkspaceProjection.MaxVisibleCandidates - 1) /
                        PhysicalWorkspaceProjection.MaxVisibleCandidates)),
                Button("Next page", () => setPage?.Invoke(candidates.Page + 1))
                    .IsEnabled((candidates.Page + 1) * PhysicalWorkspaceProjection.MaxVisibleCandidates <
                        candidates.TotalMatches)
                    .AutomationName("Next physical report inventory page")),
            observed.HasObservations
                ? VStack(6,
                    TextBlock("Host-bound report observations (unqualified)").Bold(),
                    ForEach(observed.Reports, run =>
                        HStack(8,
                            Button(UiSafetyPolicy.Preview(run.ReportArtifactId, 70),
                                () => SelectRun(run))
                                .AutomationName("Inspect accepted bound report " + run.ReportArtifactId),
                            Button("A", () => setLeft?.Invoke(PhysicalRunSelection.From(run)))
                                .AutomationName("Select " + run.ReportArtifactId + " as compare left run"),
                            Button("B", () => setRight?.Invoke(PhysicalRunSelection.From(run)))
                                .AutomationName("Select " + run.ReportArtifactId + " as compare right run"))
                            .WithKey(run.Key)),
                    comparisons.Any(item => item.Comparable)
                        ? VStack(5,
                            TextBlock("Observed comparison · Unqualified").Bold(),
                            ForEach(comparisons, item =>
                                TextBlock(item.Comparable
                                    ? item.Metric + " · A " + item.Left!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " · B " + item.Right!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " · Δ (B − A) " + item.Delta!.Value.ToString("G17", CultureInfo.InvariantCulture) +
                                        " " + item.Unit
                                    : item.Metric + " · blocked: " + item.Reason)
                                    .FontSize(12).WithKey(item.Metric)))
                        : TextBlock("Compare blocked: " + comparisons[0].Reason).FontSize(12))
                : TextBlock("No host-selected report scope available. Comparison blocked.")
                    .FontSize(12).Opacity(0.75));

        Element unavailable = WorkspaceChrome.Empty(pane + " · unavailable",
            pane switch
            {
                PhysicalPane.Power => "No admitted activity, power methodology, voltage, coverage or power units. Unknown is not 0 W.",
                PhysicalPane.Placement => "EXT13 OpenROAD can expose area, not bounded placement coordinates. Inspect Area or Reports.",
                PhysicalPane.Routing => "No admitted routing/SPEF geometry or parasitic coverage. No native PnR viewer is launched.",
                PhysicalPane.DrcLvs => "No independently admitted DRC/LVS, waiver scope or signoff evidence.",
                _ => "No producer-owned, validated physical report and matching scope."
            });

        Element center = pane switch
        {
            PhysicalPane.Overview => overview,
            PhysicalPane.Reports => reportInventory,
            PhysicalPane.Timing => observed.Reports.Any(r => r.Metrics.Any(m => m.Name is "wns" or "tns"))
                ? metricRows("Timing / WNS / TNS · exact signs preserved",
                    m => m.Name is "wns" or "tns")
                : WorkspaceChrome.Empty("No admitted timing values",
                    "OpenSTA needs exact SDC, Liberty, netlist, corner and pinned time-unit configuration. No path IDs are published."),
            PhysicalPane.Area => observed.Reports.Any(r => r.Metrics.Any(m => m.Name is "design-area" or "utilization"))
                ? metricRows("Area / utilization · observed method only",
                    m => m.Name is "design-area" or "utilization")
                : WorkspaceChrome.Empty("No admitted area measurements",
                    "A Yosys cell count is not um². OpenROAD needs exact Liberty/LEF, target, corner and constraints."),
            _ => unavailable
        };

        Element inspector = selectedRun is not null
            ? ScrollView(VStack(5,
                TextBlock("Run provenance · unqualified").Bold().FontSize(16),
                WorkspaceChrome.Line("Report ID", selectedRun.ReportArtifactId),
                WorkspaceChrome.Line("Tool/version", selectedRun.Tool + " / " + selectedRun.ToolVersion),
                WorkspaceChrome.Line("Target", selectedRun.Pins.TargetId),
                WorkspaceChrome.Line("Technology", selectedRun.Pins.Implementation.ToString()),
                WorkspaceChrome.Line("Corner / mode", selectedRun.Pins.Corner + " / " + selectedRun.Pins.Mode),
                WorkspaceChrome.Line("Run", selectedRun.Pins.RunId),
                WorkspaceChrome.Line("Time unit", selectedRun.Pins.TimeUnit),
                WorkspaceChrome.Line("Unit config SHA", selectedRun.Pins.TimeUnitConfigurationSha256),
                WorkspaceChrome.Line("Report SHA", selectedRun.ReportSha256),
                WorkspaceChrome.Line("Snapshot SHA", selectedRun.Pins.SnapshotSha256),
                WorkspaceChrome.Line("Netlist SHA", selectedRun.Pins.NetlistSha256),
                WorkspaceChrome.Line("SDC SHA", selectedRun.Pins.ConstraintsSha256),
                WorkspaceChrome.Line("Liberty SHA", selectedRun.Pins.LibertySha256),
                WorkspaceChrome.Line("Technology SHA", selectedRun.Pins.TechnologySha256),
                WorkspaceChrome.Line("Device SHA", selectedRun.Pins.DeviceSha256),
                WorkspaceChrome.Line("Produced UTC", selectedRun.ReportProducedUtc),
                Button("Copy unqualified summary", () => CopyRun(PhysicalRunSelection.From(selectedRun)))
                    .AutomationName("Copy bounded unqualified physical report summary"),
                copyStatus is { } feedback && feedback.Selection == runSelection
                    ? TextBlock(feedback.Message).FontSize(11) : Empty(),
                TextBlock("Bounded source report text").Bold(),
                TextBlock(UiSafetyPolicy.Preview(selectedRun.Body, 4000)).FontSize(11),
                TextBlock("Execution observed, evidence unqualified. No timing PASS or signoff.")
                    .FontSize(11)
            ).Padding(6))
            : selectedCandidate is not null
                ? ScrollView(VStack(5,
                    TextBlock("Manifest candidate · NoAdapter").Bold().FontSize(16),
                    WorkspaceChrome.Line("Artifact ID", selectedCandidate.ArtifactId),
                    WorkspaceChrome.Line("Format", selectedCandidate.Format),
                    WorkspaceChrome.Line("Path", selectedCandidate.RelativePath),
                    WorkspaceChrome.Line("Declared SHA", selectedCandidate.DeclaredSha256),
                    WorkspaceChrome.Line("Observed SHA", selectedCandidate.ObservedSha256),
                    WorkspaceChrome.Line("Declared size", selectedCandidate.DeclaredBytes?.ToString()),
                    WorkspaceChrome.Line("Observed size", selectedCandidate.ObservedBytes.ToString()),
                    WorkspaceChrome.Line("Integrity", selectedCandidate.Inspection),
                    TextBlock("No independently bound target, corner, units, SDC, library or run. Never infer numeric metrics from this row.")
                        .FontSize(12)
                ).Padding(6))
                : VStack(8,
                    TextBlock("Physical Inspector").Bold().FontSize(16),
                    TextBlock("Select a report or candidate to inspect exact digests and scope."),
                    TextBlock("Candidate bytes establish integrity, not STA/PPA authority.")
                        .FontSize(12).Opacity(0.75)).Padding(8);

        return VStack(6,
            WorkspaceChrome.Header("Physical Design · report workbench",
                "Read-only reports · independently pinned observations only · no automatic EDA", Props.Stale),
            HStack(12,
                ComboBox(Panes, Math.Clamp(paneIndex, 0, Panes.Length - 1),
                    i => { setPane?.Invoke(i); setMetricPage?.Invoke(0); })
                    .Width(175).AutomationName("Select Physical Design subview"),
                observed.HasObservations
                    ? ComboBox(runChoices, currentRunIndex, i => {
                        SelectRun(i > 0 && i <= observed.Reports.Count
                            ? observed.Reports[i - 1] : null);
                    }).Width(205).AutomationName("Select pinned physical target corner and run")
                    : TextBlock("Target/corner: no admitted pin").FontSize(11),
                TextBlock("Artifact: " + (observed.HasObservations
                    ? "Inspected · host-pinned EXT13" : data.ArtifactState)).FontSize(11)),
            TextBlock("Execution: " + (observed.HasObservations
                ? "Observed report bytes; tool run unqualified" : data.ExecutionState) +
                " · Evidence: " + data.EvidenceState +
                " · Reports: " + observed.Reports.Count + " bound / " +
                data.TotalReportCandidates + " candidate(s)")
                .FontSize(11).Opacity(0.75),
            Props.Stale
                ? VStack(8,
                    WorkspaceChrome.Empty("STALE · retained accepted publication",
                        "Previous selections and physical values are disabled. Re-open and revalidate the publication."),
                    Button("Open a fresh publication", () => Props.Browse?.Invoke())
                        .IsEnabled(Props.Browse is not null)
                        .AutomationName("Reopen approved studio publication through existing loader"))
                : Props.Session is null
                    ? VStack(8,
                        WorkspaceChrome.Empty("No accepted project",
                            "Open a published studio.project.json through the project loader; no sample metrics will be generated."),
                        Button("Open published studio.project.json", () => Props.Browse?.Invoke())
                            .IsEnabled(Props.Browse is not null)
                            .AutomationName("Open a publication through the existing StudioWorkspaceLoader"))
                    : Grid(
                        columns: [GridSize.Star(), GridSize.Px(290)],
                        rows: [GridSize.Star()],
                        ScrollView(VStack(8, center, WorkspaceChrome.Disclaimer()).Padding(6))
                            .Grid(row: 0, column: 0),
                        inspector.Grid(row: 0, column: 1)
                    ).Height(505),
            observed.Rejections.Count == 0 ? Empty()
                : TextBlock("Blocked host binding(s): " + observed.Rejections.Count +
                    " · " + UiSafetyPolicy.Preview(observed.Rejections[0], 220))
                    .FontSize(11)
        );
    }
}
