using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components.Comparison;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record EngineeringAnalyticsPanelProps(
    StudioWorkspaceSession Workspace, EngineeringAnalyticsReport? Report, string? SnapshotWarning,
    ComparisonPair? Pair = null, Action? OpenComparison = null);

internal sealed record AnalyticsChartSelection(StudioWorkspaceSession Workspace, string Key);

/// <summary>Read-only bounded charts + always-present keyboard/Narrator raw tables.</summary>
internal sealed class EngineeringAnalyticsPanel : Component<EngineeringAnalyticsPanelProps>
{
    public override Element Render()
    {
        (bool log, Action<bool>? setLog) = UseState(false);
        (AnalyticsChartSelection? selection, Action<AnalyticsChartSelection?>? setSelection) =
            UseState<AnalyticsChartSelection?>(null);
        (int sourcePage, Action<int>? setSourcePage) = UseState(0);

        EngineeringAnalyticsReport? report = Props.Report;
        if (Props.SnapshotWarning is not null)
            return VStack(8,
                StudioVisuals.EmptyState(StudioDisplayStatus.Stale, "Analytics snapshot is stale",
                    "The previous capture is retained but cannot be shown as current measurements."),
                TextBlock(WorkbenchPreview.Text(Props.SnapshotWarning, 512)),
                TextBlock("No refresh, EDA execution or re-validation is initiated by this view."));
        if (report is null || !report.IsFor(Props.Workspace))
            return VStack(8,
                StudioVisuals.EmptyState(StudioDisplayStatus.NotRun, "Analytics projection not ready",
                    "The loaded session has no matching, admitted UI aggregate."),
                TextBlock("NoData is not an observed zero. Select or reload a published project."));

        // Selection belongs to the exact accepted session; a reused key after reload
        // must never silently resolve to a different publication's artifact.
        string? selectedKey = ReferenceEquals(selection?.Workspace, report.Source)
            ? selection.Key : null;
        void SelectKey(string key) => setSelection(new(report.Source, key));

        // A pair is admitted by UX15's independent loader/generation gate, not
        // discovered by name matching in analytics. Reject a prior/changed primary.
        ComparisonPair? pair = Props.Pair;
        bool paired = pair is { Primary: not null, Comparison: not null, Report: not null,
            PrimaryWarning: null, ComparisonWarning: null } &&
            (ReferenceEquals(pair.Primary, report.Source) ||
             ReferenceEquals(pair.Comparison, report.Source));
        IReadOnlyList<AnalyticsStructuralDelta> structuralDeltas = paired
            ? EngineeringAnalyticsProjection.CompareStructural(pair!.Primary!, pair.Comparison!)
            : [];
        AnalyticsStructuralDelta? selectedDelta = structuralDeltas
            .FirstOrDefault(x => "paired:" + x.Metric == selectedKey);

        // A click never opens a file or asserts new evidence. It reveals the exact
        // manifest artifact reference and inspected SHA-256 of the loaded session.
        AnalyticsDatum? selectedDatum = report.NodeKinds.Concat(report.WidthHistogram)
            .Concat(report.WaveTicks).FirstOrDefault(x => x.Key == selectedKey);
        AnalyticsAvailability? selectedAvailability = report.Availability
            .FirstOrDefault(x => "availability:" + x.Name == selectedKey);
        AnalyticsSourceRow? selectedRow = report.SourceRows
            .FirstOrDefault(x => "source:" + x.Assembly == selectedKey);
        AnalyticsOrigin? origin = selectedDatum?.Origin ?? selectedAvailability?.Origin ??
            selectedRow?.Origin ?? selectedDelta?.PrimaryOrigin;
        string? sourceDescription = selectedDatum is not null
            ? selectedDatum.Label + " · " + selectedDatum.Value + " " + selectedDatum.Unit +
              " · " + selectedDatum.Method
            : selectedAvailability is not null ? selectedAvailability.Name + " · " +
              selectedAvailability.State
            : selectedRow is not null ? "Source assembly · " + selectedRow.Assembly :
            selectedDelta is not null ? "UI-derived structural delta " + selectedDelta.Metric +
                " | primary " + selectedDelta.Primary + " | comparison " +
                selectedDelta.Comparison + " | Δ " + selectedDelta.Delta + " " + selectedDelta.Unit
                : null;

        double AxisLength(long value, long maximum)
        {
            if (value <= 0 || maximum <= 0) return 0;
            double v = log ? Math.Log10(1d + value) : value;
            double max = log ? Math.Log10(1d + maximum) : maximum;
            return Math.Clamp(220d * v / max, 2d, 220d);
        }

        Element Chart(string heading, IReadOnlyList<AnalyticsDatum> items, string absence, string tableLabel)
        {
            if (items.Count == 0)
                return Card(VStack(5,
                    TextBlock(heading).Bold(),
                    StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "NoData", absence)));

            long maximum = items.Max(x => x.Value);
            return Card(VStack(8,
                TextBlock(heading).Bold(),
                TextBlock(log
                    ? "Display axis log10(1 + count); all raw table values remain untransformed."
                    : "Display axis linear count; UI-derived counts, not verified evidence.")
                    .Opacity(0.7),
                ForEach(items.Take(16), datum =>
                    VStack(3,
                        TextBlock(WorkbenchPreview.Text(datum.Label, 120) +
                            " · " + datum.Value.ToString("N0") + " " + datum.Unit),
                        Border(TextBlock(" ")).Width(AxisLength(datum.Value, maximum))
                            .Height(11).Background(Theme.Accent)
                    ).WithKey("bar:" + datum.Key)),
                TextBlock(tableLabel + " · accessible raw-value table").Bold(),
                ForEach(items.Take(16), datum =>
                    Button(WorkbenchPreview.Text(datum.Label, 120) + " | " +
                        datum.Value + " " + datum.Unit + " | artifact " + datum.Origin.Id +
                        " | structural/unqualified",
                        () => SelectKey(datum.Key))
                        .AutomationName("Inspect raw " + heading + " row " + datum.Label)
                        .ToolTip("Show inspected artifact and SHA-256 provenance")
                        .WithKey("table:" + datum.Key)),
                TextBlock("Chart records " + items.Count +
                    "; table contains the same raw values. Select a row for exact artifact provenance.")
                    .Opacity(0.7)));
        }

        Element Kpi(string name, long? value, string unit, AnalyticsOrigin? item, string key)
            => Card(VStack(5,
                TextBlock(name).Bold(),
                Title(value is null || item is null ? "NoData" : value.Value.ToString("N0")),
                TextBlock(unit + " · " + (item is null ? "not published" : "UI-derived / structural only")),
                Button("Inspect source", () => SelectKey(key))
                    .AutomationName("Inspect source for " + name)
                    .ToolTip(item is null ? "NoData · no published artifact origin" :
                        "Inspected origin: " + WorkbenchPreview.Text(item.Id, 128) +
                        " · " + WorkbenchPreview.Text(item.RelativePath, 256) +
                        " · SHA-256 " + item.Sha256 + " · NOT VERIFIED")
                    .IsEnabled(item is not null)));

        int lastSourcePage = Math.Max(0, (report.SourceRows.Count - 1) / 16);
        int currentSourcePage = Math.Clamp(sourcePage, 0, lastSourcePage);
        AnalyticsDatum[] plottable = report.NodeKinds.Concat(report.WidthHistogram)
            .Concat(report.WaveTicks).ToArray();
        bool canLog = plottable.Length > 0 && plottable.All(x => x.Value > 0);

        return VStack(12,
            StudioVisuals.ViewHeader("Engineering Analytics",
                "Read-only, source-aware observations from one admitted publication",
                StudioDisplayStatus.StructuralOnly),
            TextBlock("Snapshot " + WorkbenchPreview.Text(report.Source.Graph.SnapshotId, 96) +
                " · project " + WorkbenchPreview.Text(report.Source.Project.ProjectId, 96)),
            TextBlock("Trust: STRUCTURAL ONLY / UNQUALIFIED · counts, charts and deltas are NOT verification."),
            TextBlock("Declared source-map completeness: " +
                WorkbenchPreview.Text(report.Source.SourceMap?.Completeness ?? "NotDeclared", 128)),
            TextBlock("Target / PDK / corner / constraint set: NotPublished in the workspace metric API."),
            HStack(8,
                Button("Linear axis", () => setLog(false)).IsEnabled(log)
                    .AutomationName("Use linear count axis"),
                Button("Log10(1+x) axis", () => setLog(true)).IsEnabled(!log && canLog)
                    .AutomationName("Use log count axis; only positive observed counts"),
                TextBlock(log ? "Axis: log10(1+x) · raw table unchanged" :
                    "Axis: linear · no log transform")),
            TextBlock("Data availability matrix").Bold(),
            ForEach(report.Availability, row =>
                Card(VStack(4,
                    TextBlock(row.Name + " · " + row.State).Bold(),
                    TextBlock(row.Explanation),
                    row.Origin is null ? TextBlock("NoData · no artifact link available") :
                        Button("Artifact " + row.Origin.Id + " · view provenance",
                            () => SelectKey("availability:" + row.Name))
                            .AutomationName("Inspect " + row.Name + " artifact")
                )).WithKey("available:" + row.Name)),
            TextBlock("Observed KPI · exact source on selection").Bold(),
            HStack(8,
                Kpi("Nodes", report.GraphOrigin is null ? null : report.Source.Graph.Nodes.Count,
                    "nodes", report.GraphOrigin, "availability:HWIR"),
                Kpi("Edges", report.GraphOrigin is null ? null : report.Source.Graph.Edges.Count,
                    "edges", report.GraphOrigin, "availability:HWIR")),
            HStack(8,
                Kpi("Source symbols", report.InventoryOrigin is null ? null :
                    report.Source.SourceInventory?.Symbols.Count, "symbols", report.InventoryOrigin,
                    "availability:Source"),
                Kpi("VCD transitions in preview", report.WaveOrigin is null ? null :
                    report.Source.Timeline?.Transitions.Count, "transitions", report.WaveOrigin,
                    "availability:Waveform")),
            Chart("Published HWIR node-kind distribution", report.NodeKinds,
                "No admitted graph or node-kind observations.", "Node kinds"),
            Chart("Published numeric signal-width histogram · bins in bits", report.WidthHistogram,
                "No positive numeric Width fields were published in graph nodes.",
                "Widths · each row counts nodes in the stated bit range"),
            TextBlock("Width coverage: " +
                report.WidthHistogram.Sum(x => x.Value) + " numeric widths; " +
                report.WidthsWithoutPublishedNumericValue +
                " eligible signal-bearing nodes without positive numeric Width. Bins: 1, 2–8, 9–16, 17–32, 33–64, 65–128, 129–1024, 1025–1048576."),
            Card(VStack(6,
                TextBlock("Diagnostics severity distribution").Bold(),
                StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "NoData · unstructured findings",
                    "StudioWorkspaceSession.Diagnostics is string[] without imported severity fields. " +
                    "Inferring Error/Warning from text would fabricate classification."),
                TextBlock("Raw diagnostic messages: " + report.Source.Diagnostics.Count +
                    " · not classified or counted as severity."))),
            Card(VStack(8,
                TextBlock("Published source inventory · grouped read-only table").Bold(),
                report.InventoryOrigin is null ?
                    StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "NoData",
                        "No digest-inspected source inventory available.") :
                    VStack(7,
                        TextBlock("Symbols | declarations | declared dependency references · " +
                            "observed inventory, not compiler completeness"),
                        TextBlock("Source groups " + report.SourceRows.Count +
                            " loaded (maximum 80); hidden groups " + report.SourceRowGroupsHidden),
                        HStack(6,
                            Button("Previous source rows",
                                () => setSourcePage(Math.Max(0, currentSourcePage - 1)))
                                .IsEnabled(currentSourcePage > 0)
                                .AutomationName("Previous source inventory table page"),
                            Button("Next source rows",
                                () => setSourcePage(Math.Min(lastSourcePage, currentSourcePage + 1)))
                                .IsEnabled(currentSourcePage < lastSourcePage)
                                .AutomationName("Next source inventory table page"),
                            TextBlock("Page " + (currentSourcePage + 1) + " / " +
                                (lastSourcePage + 1))),
                        ForEach(report.SourceRows.Skip(currentSourcePage * 16).Take(16), row =>
                            Button(WorkbenchPreview.Text(row.Assembly, 100) + " | " +
                                row.Symbols + " | " + row.Declarations + " | " +
                                row.DeclaredDependencies + " | artifact " + row.Origin.Id,
                                () => SelectKey("source:" + row.Assembly))
                                .AutomationName("Inspect source inventory " +
                                    WorkbenchPreview.Text(row.Assembly, 100))
                                .WithKey("source:" + row.Assembly))))),
            Chart("Observed VCD transition timeline · published ticks only", report.WaveTicks,
                "No published VCD transition timestamps in the loaded snapshot.",
                "Tick buckets"),
            TextBlock("VCD coverage: " + report.WaveTicks.Sum(x => x.Value) +
                " transitions binned; " + report.WaveEventsNotBinned +
                " preview transitions not binned (limit 20,000); " +
                (report.WavePreviewTruncated ? "upstream timeline truncated" :
                    "no upstream truncation declared") +
                ". Each bucket is a UI-derived tick-range aggregate; no wall-clock time inferred."),
            Card(VStack(8,
                TextBlock("Cross-snapshot structural count deltas · UX15 admitted pair").Bold(),
                structuralDeltas.Count == 0 ? VStack(5,
                    StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                        "NoData / NotComparable",
                        "Pin this current accepted session in UX15 and admit a second " +
                        "publication. After main refresh, an old pair is stale for analytics."),
                    TextBlock("No implicit latest/previous and no raw counts from a stale pair.")) :
                    VStack(6,
                        TextBlock("Primary source: " + WorkbenchPreview.Text(pair!.Primary!.ProjectPath, 256) +
                            " · snapshot " + WorkbenchPreview.Text(pair.Primary.Graph.SnapshotId, 96)),
                        TextBlock("Comparison source: " + WorkbenchPreview.Text(pair.Comparison!.ProjectPath, 256) +
                            " · snapshot " + WorkbenchPreview.Text(pair.Comparison.Graph.SnapshotId, 96)),
                        TextBlock("Comparison authority: UX15 two validated captures; byte integrity only. " +
                            "Target/PDK/Liberty/corner/constraints: NotPublished; not physical metrics."),
                        TextBlock(pair.Report!.ScopeReason),
                        TextBlock("Table fallback · primary | comparison | UI-derived Δ | unit").Bold(),
                        ForEach(structuralDeltas, row =>
                            Button(row.Metric + " | " + row.Primary + " | " +
                                row.Comparison + " | " + (row.Delta > 0 ? "+" : "") + row.Delta +
                                " | " + row.Unit + " | NOT VERIFIED",
                                () => SelectKey("paired:" + row.Metric))
                                .AutomationName("Inspect structural delta " + row.Metric)
                                .WithKey("paired:" + row.Metric)),
                        TextBlock("A count delta is not semantic equivalence or root cause. " +
                            "Artifact-count origin is the manifest inventory; session API exposes no manifest SHA.")),
                Button("Open UX15 independent publication comparison",
                    () => Props.OpenComparison?.Invoke())
                    .IsEnabled(Props.OpenComparison is not null)
                    .AutomationName("Open independent publication comparison"))),
            Card(VStack(5,
                TextBlock("Timing slack distribution").Bold(),
                StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "NoData · path measurements unavailable",
                    "The current workspace does not publish a typed timing-path array with individual slack and units."),
                TextBlock("Physical report WNS/TNS scalars are not a path distribution; corner cannot be inferred."))),
            Card(VStack(5,
                TextBlock("PPA scatter / power / area").Bold(),
                StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "NoData · comparable runs unavailable",
                    "No validated run array with target, PDK, corner, constraints and matching metric units is attached."),
                TextBlock("Do not substitute missing measurements with zero or invoke power/EDA analysis."))),
            Card(VStack(7,
                TextBlock("Provenance drill-down · read-only").Bold(),
                origin is null
                    ? TextBlock(selectedDelta is not null
                        ? "Manifest inventory delta: exact manifest SHA is unavailable in session API; " +
                          "see the two accepted UX15 publication paths above."
                        : "Choose an available chart/table datum or artifact link.") :
                    VStack(4,
                        TextBlock(WorkbenchPreview.Text(sourceDescription, 256) ?? ""),
                        TextBlock("Artifact ID: " + WorkbenchPreview.Text(origin.Id, 256)),
                        TextBlock("Kind: " + origin.Kind),
                        TextBlock("Path: " + WorkbenchPreview.Text(origin.RelativePath, 1024)),
                        TextBlock("Inspected SHA-256: " + origin.Sha256),
                        TextBlock(origin.HasDeclaredDigest
                            ? "Manifest digest matched · byte integrity only"
                            : "Observed bytes only · no manifest digest declared"),
                        TextBlock("Snapshot: " + WorkbenchPreview.Text(report.Source.Graph.SnapshotId, 128)),
                        TextBlock("Target/corner/PDK: NotPublished · no independent verification"),
                        selectedDelta is { ComparisonOrigin: { } other } ?
                            TextBlock("Comparison artifact: " + WorkbenchPreview.Text(other.Id, 200) +
                                " | " + WorkbenchPreview.Text(other.RelativePath, 300) +
                                " | inspected SHA-256 " + other.Sha256) :
                            TextBlock("Single-snapshot aggregate; no comparison artifact."),
                        TextBlock("Line-level semantic cross-link unavailable for this aggregate; " +
                            "no inferred source ↔ physical mapping.")))),
            TextBlock("Method: graph node kinds count published nodes; width bins accept positive integer" +
                " bit widths only; source counts group published symbols; VCD bins sample at most 20,000" +
                " published transitions. No cross-run aggregation or external execution.").Opacity(0.7));
    }
}
