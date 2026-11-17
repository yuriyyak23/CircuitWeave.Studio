// SPDX-License-Identifier: GPL-3.0-only
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Accessibility;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record TraceabilityExplorerProps(
    TraceabilityProjection? Projection, StudioWorkspaceSession? Workspace,
    string? SelectedNodeId, Action<string> Select, long SnapshotRevision,
    string? SnapshotWarning, bool HighContrast = false,
    Action<string, long>? NavigateBoundPanel = null);

/// <summary>Displays ONLY current accepted published source-map edges, never inferred RTL/physical links.</summary>
internal sealed class TraceabilityExplorer : Component<TraceabilityExplorerProps>
{
    public override Element Render()
    {
        (int filter, Action<int> setFilter) = UseState(0);
        (int grouping, Action<int> setGrouping) = UseState(0);
        (string query, Action<string> setQuery) = UseState("");
        (int page, Action<int> setPage) = UseState(0);
        (string? chosen, Action<string?> setChosen) = UseState<string?>(null);
        (bool originVisible, Action<bool> setOriginVisible) = UseState(false);
        (bool relatedVisible, Action<bool> setRelatedVisible) = UseState(false);
        (string? originExcerpt, Action<string?> setOriginExcerpt) = UseState<string?>(null);
        (CodeArtifact? originDocument, Action<CodeArtifact?> setOriginDocument) =
            UseState<CodeArtifact?>(null);
        (string originReason, Action<string> setOriginReason) = UseState("NotAvailable");
        (TraceabilityProjection? baseline, Action<TraceabilityProjection?> setBaseline) =
            UseState<TraceabilityProjection?>(null);
        TraceabilityProjection? index = Props.Projection;
        bool stale = Props.SnapshotWarning is not null;
        // A revision is part of every interaction key. An old component event is also
        // rejected by WorkbenchNavigation.SelectNode's expectedSnapshotRevision.
        string scope = Props.SnapshotRevision + "|" + (index?.Identity ?? "NotAvailable");
        // Namespace-like symbol grouping is a presentation heuristic ONLY; it never joins edges.
        string SourcePrefix(TraceabilityRelationRow row)
        {
            string? symbol = row.Mapping?.Source.Symbol;
            if (string.IsNullOrEmpty(symbol)) return "NotAvailable source prefix";
            int prefix = symbol.IndexOf(':');
            string rest = prefix >= 0 ? symbol[(prefix + 1)..] : symbol;
            int lastDot = rest.LastIndexOf('.');
            return lastDot > 0 ? rest[..lastDot] : "NotAvailable source prefix";
        }
        string Group(TraceabilityRelationRow row) => grouping switch
        {
            1 => SourcePrefix(row),
            2 => row.ModuleId ?? "NotAvailable module",
            3 => row.SourceFile,
            _ => row.Assembly
        };
        TraceabilityRelationRow[] filtered = UseMemo(() => (index?.Rows ?? Array.Empty<TraceabilityRelationRow>()).Where(row =>
                (filter == 0 || filter == 1 && row.Status == TraceabilityRelationStatus.Unmapped ||
                 filter == 2 && row.Status == TraceabilityRelationStatus.Ambiguous) &&
                (query.Length == 0 || row.GraphNodeId?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
                 row.SourceFile.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 row.SourceSymbol.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 row.SourceDigest.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(Group, StringComparer.Ordinal).ThenBy(r => r.Key, StringComparer.Ordinal).ToArray(),
            new object[] { index, filter, grouping, query });
        if (index is null || Props.Workspace is null ||
            index.ProjectId != Props.Workspace.Project.ProjectId ||
            index.GraphSnapshotId != Props.Workspace.Graph.SnapshotId ||
            (index.SourceMapSha256 is { } sha &&
             !Props.Workspace.Artifacts.Any(a => a.Artifact.Kind ==
                 CircuitWeave.Studio.Contracts.StudioArtifactKind.SourceMap &&
                 a.HasDeclaredDigest && a.ActualSha256 == sha)))
            return VStack(8, TextBlock("Traceability Explorer · NotAvailable / Stale").Bold(),
                TextBlock("No matching accepted projection; current workspace, graph or mapping digest differs. No cross-probe."));
        const int pageSize = 32; // bounded rendered controls even within the legacy outer ScrollView
        int last = Math.Max(0, (filtered.Length - 1) / pageSize);
        int current = Math.Clamp(page, 0, last);
        TraceabilityRelationRow[] visible = filtered.Skip(current * pageSize).Take(pageSize).ToArray();
        TraceabilityRelationRow? selected = index.Rows.FirstOrDefault(row =>
            chosen == scope + "|" + row.Key);
        // When a user arrives through F12, the selected accepted graph node
        // reveals a source definition only when all current source-map guards
        // admit the exact same single published row.
        selected ??= Ux14ExactDefinition.Resolve(index, Props.Workspace,
            Props.SelectedNodeId, stale);
        // No local selection is transferred to another SnapshotRevision.
        bool exact = selected?.Status == TraceabilityRelationStatus.ExactPublished && !stale;
        void Choose(TraceabilityRelationRow row)
        {
            setChosen(scope + "|" + row.Key);
            setOriginVisible(false);
            setRelatedVisible(false);
            setOriginExcerpt(null);
            setOriginDocument(null);
            setOriginReason("NotAvailable");
            if (row.Status == TraceabilityRelationStatus.ExactPublished && !stale &&
                row.GraphNodeId is { } id)
                Props.Select(id);
        }
        void ShowOrigin()
        {
            if (!exact || selected?.Mapping is null) return;
            // Both readers use accepted in-memory source only. Missing or ambiguous
            // capture may still allow viewing published path/line, never opening disk.
            setOriginExcerpt(CapturedNodeSource.Excerpt(Props.Workspace, selected.Mapping.Source));
            CodeArtifact? admitted = TraceabilitySourceDocument.Resolve(
                Props.Workspace, selected.Mapping.Source, out string reason);
            setOriginDocument(admitted);
            setOriginReason(reason);
            setOriginVisible(true);
        }
        void ShowRelated()
        {
            if (!exact) return;
            setRelatedVisible(true);
        }
        void ShowGraph()
        {
            if (!exact || selected?.GraphNodeId is not { } id ||
                Props.NavigateBoundPanel is null) return;
            Props.Select(id);
            Props.NavigateBoundPanel("HWIR Graph", Props.SnapshotRevision);
        }
        TraceabilityRelationRow[] related = exact && selected is not null
            ? index.Rows.Where(r => r.Status == TraceabilityRelationStatus.ExactPublished &&
                r.SameOrigin(selected)).Take(33).ToArray()
            : Array.Empty<TraceabilityRelationRow>();
        TraceabilityMappingDifference? delta = baseline is null
            ? null : TraceabilityProjection.Compare(baseline, index);
        return ScrollView(VStack(12,
            TextBlock("Traceability Explorer · exact published relationships only").Bold().FontSize(20),
            TextBlock("Source → HWIR is structural source-map correspondence, NOT a compiler or formal proof. " +
                "Candidate RTL labels are NOT exact net identities. Physical mappings are NotAvailable."),
            stale ? Card(TextBlock("STALE: " + Props.SnapshotWarning +
                " · cross-probe actions disabled; previous capture remains read-only.")) : VStack(),
            Component<TraceabilityCoveragePanel, TraceabilityCoverageProps>(new(index, stale)),
            Card(VStack(8,
                TextBlock("Source / HWIR / RTL / Physical relation table").Bold(),
                HStack(8,
                    ComboBox(["All", "Unmapped only", "Ambiguous only"], filter, value => {
                        setFilter(value); setPage(0); }).Header("Status filter")
                        .AutomationName("Traceability status filter"),
                    ComboBox(["Assembly", "Symbol prefix (display-only)", "HWIR module", "Source file"], grouping, value => {
                        setGrouping(value); setPage(0); }).Header("Group by")
                        .AutomationName("Traceability grouping")),
                TextBox(query, value => {
                        setQuery(value.Length <= 128 ? value : value[..128]);
                        setPage(0);
                    }, placeholderText: "Find source location, exact ID or digest")
                    .AutomationName("Filter traceability rows"),
                TextBlock($"Showing {Math.Min(current * pageSize + 1, filtered.Length)}–{Math.Min((current + 1) * pageSize, filtered.Length)} of {filtered.Length} · page {current + 1}/{last + 1}. " +
                    "Finite 32-row page; not an unbounded ListView."),
                HStack(8,
                    Button("Previous relations", () => setPage(Math.Max(0, current - 1)))
                        .IsEnabled(current > 0).AutomationName("Previous traceability page"),
                    Button("Next relations", () => setPage(Math.Min(last, current + 1)))
                        .IsEnabled(current < last).AutomationName("Next traceability page")),
                Component<TraceabilityRelationTable, TraceabilityRelationTableProps>(
                    new(visible, Group, Choose, scope, chosen, stale))
            )),
            Component<TraceabilityDetailPanel, TraceabilityDetailProps>(
                new(index, selected, Props.Workspace, exact, originVisible, originExcerpt,
                    originDocument, originReason, Props.SnapshotRevision, Props.HighContrast,
                    relatedVisible, related, ShowOrigin, ShowRelated, ShowGraph,
                    Props.NavigateBoundPanel is not null, Choose)),
            Card(VStack(7,
                TextBlock("UI-only diff of two captured mapping sets").Bold(),
                TextBlock("Capture baseline retains an immutable UI projection; after a successful reload " +
                    "compare identities. No semantic equivalence, timing or RTL proof is implied."),
                Button("Capture current mapping set as baseline", () => setBaseline(index))
                    .IsEnabled(!stale).AutomationName("Capture current source map UI baseline"),
                baseline is null ? TextBlock("Baseline NotAvailable") :
                    VStack(5,
                        TextBlock("Baseline: " + baseline.Identity),
                        TextBlock("Current: " + index.Identity),
                        TextBlock($"Added correspondence identities: {delta!.Added} · Removed: {delta.Removed}"),
                        TextBlock(delta.ProjectChanged ? "Different project identities · NOT COMPARABLE; this is a UI-only inventory difference." : "Same project ID; UI-only comparison is NOT evidence of equivalence."),
                        TextBlock("Source-map artifact SHA changed: " + delta.SourceMapShaChanged + " · default HWIR SHA changed: " + delta.HwirShaChanged + " · byte changes do not imply relation or hardware equivalence."),
                        TextBlock("At most 16 changed correspondence identities from each side are displayed below."),
                        ForEach(delta.AddedKeys, (key) =>
                            TextBlock("+ " + WorkbenchPreview.Text(key, 256))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).WithKey("+" + key)),
                        ForEach(delta.RemovedKeys, (key) =>
                            TextBlock("− " + WorkbenchPreview.Text(key, 256))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).WithKey("-" + key)))
            ))));
    }
}

internal sealed record TraceabilityCoverageProps(TraceabilityProjection Index, bool Stale);
internal sealed class TraceabilityCoveragePanel : Component<TraceabilityCoverageProps>
{
    public override Element Render()
    {
        TraceabilityProjection index = Props.Index;
        int ambiguous = index.Rows.Count(r => r.Status == TraceabilityRelationStatus.Ambiguous);
        int unmapped = index.Rows.Count(r => r.Status == TraceabilityRelationStatus.Unmapped);
        return Card(VStack(6,
            TextBlock("Coverage · accepted snapshot only").Bold(),
            TextBlock("Project " + index.ProjectId + " · graph " + index.GraphSnapshotId),
            TextBlock("Source-map SHA-256: " + (index.SourceMapSha256 ?? "NotAvailable · no declared/inspected matching digest")),
            TextBlock("HWIR artifact SHA-256: " + (index.HwirArtifactSha256 ?? "NotAvailable · independently admitted bytes not present")),
            TextBlock($"Exact published rows: {index.ExactCount} · Ambiguous: {ambiguous} · Unmapped: {unmapped}"),
            TextBlock($"Related assembly partitions observed: {index.PartitionCount} · published completeness: {index.Completeness}"),
            TextBlock("Coverage Unknown: producer denominator and excluded partitions are not published in this API."),
            TextBlock(Props.Stale ? "STALE · no cross-probe" :
                "STRUCTURAL ONLY · independent verification NotRun")));
    }
}

internal sealed record TraceabilityRelationTableProps(
    IReadOnlyList<TraceabilityRelationRow> Rows, Func<TraceabilityRelationRow, string> Group,
    Action<TraceabilityRelationRow> Choose, string Scope, string? Chosen, bool Stale);
internal sealed class TraceabilityRelationTable : Component<TraceabilityRelationTableProps>
{
    public override Element Render() =>
        Props.Rows.Count == 0 ? TextBlock("No rows for this filter. No relation has been inferred.") :
            VStack(6,
                Grid(columns: [GridSize.Star(), GridSize.Star(), GridSize.Star(), GridSize.Star()],
                    rows: [GridSize.Auto],
                    TextBlock("Source").Bold().Grid(row: 0, column: 0),
                    TextBlock("HWIR").Bold().Grid(row: 0, column: 1),
                    TextBlock("RTL").Bold().Grid(row: 0, column: 2),
                    TextBlock("Physical").Bold().Grid(row: 0, column: 3)),
                ForEach(Props.Rows, row =>
                    Border(VStack(5,
                        TextBlock("Group: " + Props.Group(row)).Bold(),
                        Grid(columns: [GridSize.Star(), GridSize.Star(), GridSize.Star(), GridSize.Star()],
                            rows: [GridSize.Auto],
                            TextBlock("Source: " + WorkbenchPreview.Text(row.SourceSymbol, 96) +
                                " @ " + WorkbenchPreview.Text(row.SourceFile, 96))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 0),
                            TextBlock("HWIR: " + WorkbenchPreview.Text(row.PublishedHwirId, 96))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 1),
                            TextBlock("RTL: " + (row.Mapping?.RtlSignal is null
                                ? "NotAvailable" : "Candidate hint · NOT EXACT"))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 2),
                            TextBlock("Physical: NotAvailable · NO RELATION")
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Grid(row: 0, column: 3)),
                        TextBlock(row.StatusText + " · " + row.Reason)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        Button((Props.Chosen == Props.Scope + "|" + row.Key ? "Selected · " : "") +
                            "Inspect published row", () => Props.Choose(row))
                            .AutomationName("Inspect traceability row " + row.Key)
                    )).Padding(9).Background(Theme.LayerFill).WithKey(row.Key)));
}

internal sealed record TraceabilityDetailProps(
    TraceabilityProjection Index, TraceabilityRelationRow? Row, StudioWorkspaceSession Workspace,
    bool Exact, bool OriginVisible, string? OriginExcerpt,
    CodeArtifact? OriginDocument, string OriginReason, long SnapshotRevision, bool HighContrast,
    bool RelatedVisible, IReadOnlyList<TraceabilityRelationRow> Related,
    Action ShowOrigin, Action ShowRelated, Action ShowGraph, bool CanNavigateHwir,
    Action<TraceabilityRelationRow> Choose);
internal sealed class TraceabilityDetailPanel : Component<TraceabilityDetailProps>
{
    public override Element Render()
    {
        (string clipboardStatus, Action<string> setClipboardStatus) = UseState("");
        TraceabilityRelationRow? row = Props.Row;
        if (row is null)
            return Card(VStack(4, TextBlock("Selected relationship / provenance").Bold(),
                TextBlock("Select a row above; stale or ambiguous relations cannot cross-probe.")));
        string provenance = string.Join("\n",
            "Status: " + row.StatusText, "Reason: " + row.Reason,
            "Graph node: " + (row.GraphNodeId ?? "NotAvailable"),
            "Graph snapshot: " + Props.Index.GraphSnapshotId,
            "Project snapshot: " + Props.Index.ProjectId,
            "Source-map artifact SHA-256: " + (row.SourceMapSha256 ?? "NotAvailable"),
            "HWIR artifact SHA-256: " + (Props.Index.HwirArtifactSha256 ?? "NotAvailable"),
            "Source identity SHA-256: " + row.SourceDigest,
            "Source repository: " + (row.Mapping?.Source.Repository ?? "NotAvailable"),
            "Source commit: " + (row.Mapping?.Source.Commit ?? "NotAvailable"),
            "Source path: " + row.SourceFile,
            "Source line/column: " + (row.Mapping?.Source.Line?.ToString() ?? "NotAvailable") +
                ":" + (row.Mapping?.Source.Column?.ToString() ?? "NotAvailable"),
            "Assembly: " + row.Assembly, "Role: " + (row.Mapping?.Role ?? "NotAvailable"),
            "HWIR graph node: " + row.PublishedHwirId, "Module scope: " + (row.ModuleId ?? "NotAvailable"),
            "HWIR producer hint (not joined): " + row.HwirHint,
            "RTL candidate hint: " + row.RtlHint,
            "External mapping provenance SHA: NotAvailable",
            "External semantic scope SHA: NotAvailable",
            "Physical mapping provenance: NotAvailable",
            "Independent proof: NotRun / Unqualified");
        void Copy()
        {
            try
            {
                DataPackage package = new Windows.ApplicationModel.DataTransfer.DataPackage();
                package.SetText(provenance);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
                setClipboardStatus("Provenance copied by explicit user action (not hardware evidence).");
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            { setClipboardStatus("Clipboard unavailable; no data changed."); }
        }
        return Card(VStack(7,
            TextBlock("Selected relationship · provenance and breadcrumbs").Bold(),
            TextBlock(row.StatusText),
            TextBlock("Breadcrumbs: source → published HWIR node; RTL/external hops explicitly unavailable"),
            HStack(7,
                Button("Source · captured", Props.ShowOrigin)
                    .IsEnabled(Props.Exact && row.Mapping?.Source.Line is > 0 &&
                        row.Mapping?.Source.Column is > 0)
                    .AutomationName("Breadcrumb to accepted captured source"),
                Button("HWIR Graph · exact node", Props.ShowGraph)
                    .IsEnabled(Props.Exact && Props.CanNavigateHwir && row.GraphNodeId is not null)
                    .AutomationName("Breadcrumb to exact HWIR graph node"),
                Button("RTL · NotAvailable", () => { }).IsEnabled(false),
                Button("External · NotAvailable", () => { }).IsEnabled(false)),
            HStack(7,
                Button("Show Origin", Props.ShowOrigin).IsEnabled(Props.Exact &&
                    row.Mapping?.Source.Line is > 0 && row.Mapping.Source.Column is > 0)
                    .AutomationName("Show accepted captured source origin"),
                Button("Show Related Nodes", Props.ShowRelated).IsEnabled(Props.Exact)
                    .AutomationName("Show exact same-source related graph nodes"),
                Button("Copy full provenance", Copy).AutomationName("Copy published mapping provenance")),
            TextBlock(clipboardStatus),
            TextBlock(provenance).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            Props.OriginVisible ? VStack(6,
                TextBlock("Accepted captured source position · no live file opened").Bold(),
                TextBlock(Props.OriginExcerpt ?? "NotAvailable: captured source / unique location absent.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                TextBlock(Props.OriginReason),
                Props.Exact && Props.OriginDocument is { } document &&
                    row.Mapping?.Source.Line is int sourceLine
                    ? Component<CodeDocumentView, CodeDocumentViewProps>(new(
                        document, Array.Empty<CodePublishedPosition>(), null,
                        Props.SnapshotRevision, false, Props.HighContrast, InitialLine: sourceLine))
                        .WithKey("ux06-origin:" + Props.SnapshotRevision + ":" +
                            row.Key + ":" + document.Key + ":" + sourceLine)
                    : TextBlock("Full source viewer NotAvailable; no missing file is opened.")
            ) : VStack(),
            Props.RelatedVisible ? VStack(4,
                TextBlock("Bounded same-source published relation set (not transitive)").Bold(),
                TextBlock(Props.Related.Count > 32 ? "Only first 32 related nodes shown; truncated." :
                    Props.Related.Count + " exact published graph nodes in this source identity."),
                ForEach(Props.Related.Take(32), related =>
                    Button(related.GraphNodeId ?? "NotAvailable", () => Props.Choose(related))
                        .AutomationName("Select related exact graph node " + related.GraphNodeId)
                        .WithKey(related.Key))) : VStack(),
            TextBlock("External source-to-net / net-to-signal / witness-to-signal: NotAvailable. " +
                "The accepted workspace does not publish admitted ExternalSelectionAnchor and producer relation manifests; " +
                "ExactExternalSelectionMapper cannot be safely initialized from a name or RTL hint.")
        ));
    }
}
