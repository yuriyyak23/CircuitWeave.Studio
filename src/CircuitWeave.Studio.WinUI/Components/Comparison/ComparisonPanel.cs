using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.Comparison;

internal sealed record ComparisonPanelProps(
    ComparisonPair Pair, string CandidatePath, Action<string> SetCandidatePath,
    bool Busy, string Status, Action PinPrimary, Action BrowseComparison,
    Action LoadComparison, Action CancelComparison, Action Swap, Action Reset,
    Action CopySummary, Action<bool, string, bool, long> Select,
    Action<bool, string, long> SelectCode);

/// <summary>
/// Bounded, accessible, read-only side-by-side view. The expensive projection
/// is prepared after loader admission, never in Reactor Render.
/// </summary>
internal sealed class ComparisonPanel : Component<ComparisonPanelProps>
{
    private sealed record CodeEntry(string Id, string? Text, string? UnavailableReason,
        string Sha256, bool HasDeclaredDigest);

    public override Element Render()
    {
        (string kind, Action<string>? setKind) = UseState("All");
        (string status, Action<string>? setStatus) = UseState("All");
        (int page, Action<int>? setPage) = UseState(0);
        (string codeKind, Action<string>? setCodeKind) = UseState("SystemVerilog");
        (string artifactKind, Action<string>? setArtifactKind) = UseState("All");
        bool horizontal = UseBreakpoint(1100);
        string[] artifactKinds = ["All", .. Enum.GetNames<StudioArtifactKind>()];
        ComparisonPair pair = Props.Pair;
        ComparisonReport? report = pair.Report;
        ComparisonEntry[] rows = report?.Entries
            .Where(e => (kind == "All" || e.Kind == kind) &&
                (status == "All" || e.Status == status) &&
                (artifactKind == "All" || (e.Kind == "Artifact" &&
                    e.Identity.StartsWith(artifactKind + ":", StringComparison.Ordinal))))
            .ToArray() ?? [];
        int lastPage = Math.Max(0, (rows.Length - 1) / ComparisonProjection.PageSize);
        int current = Math.Clamp(page, 0, lastPage);
        long revision = pair.Revision;

        Element Side(string title, StudioWorkspaceSession? s, string? warning, string? selected) =>
            Card(VStack(5,
                TextBlock(title).Bold().FontSize(17),
                s is null ? TextBlock("No independently accepted session. NOT RUN") :
                    TextBlock(WorkbenchPreview.Text(ComparisonProjection.Provenance(s), 4096)),
                warning is null ? TextBlock("Captured immutable snapshot · no auto replacement") :
                    TextBlock("STALE WARNING: " + WorkbenchPreview.Text(warning, 400)),
                TextBlock("Selection: " + (selected ?? "None (independent focus)"))
            )).Padding(12);

        Element Preview(StudioWorkspaceSession? s, string title, bool onPrimary)
        {
            if (s is null) return Side(title, null, null, null);

            // The loader already bounds these decoded artifact previews to eight.
            // Selection is retained in ComparisonPair so swap moves the selected
            // artifact together with its originating immutable publication.
            CodeEntry[] candidates = codeKind == "SystemVerilog"
                ? (s.RtlPreviews?.Take(8)
                    .Select(p => new CodeEntry(p.ArtifactId, p.Text, p.UnavailableReason,
                        p.Sha256, p.HasDeclaredDigest)).ToArray() ?? [])
                : (s.MlirPreviews?.Take(8)
                    .Select(p => new CodeEntry(p.ArtifactId, p.Text, p.UnavailableReason,
                        p.Sha256, p.HasDeclaredDigest)).ToArray() ?? []);
            string[] ids = candidates.Select(p => p.Id).ToArray();
            string? pinnedId = onPrimary ? pair.PrimaryCodeArtifactId : pair.ComparisonCodeArtifactId;
            int choice = Math.Max(0, Array.IndexOf(ids, pinnedId));
            CodeEntry? selected = candidates.Length == 0 ? null : candidates[choice];
            string? text = selected?.Text ??
                (codeKind == "SystemVerilog" && candidates.Length == 0 ? s.RtlText : null);
            string descriptor = selected?.Id ??
                (codeKind == "SystemVerilog" ? s.RtlArtifactPath ?? "No RTL" : "No MLIR");
            string typedId = (codeKind == "SystemVerilog" ? "SystemVerilog:" : "Mlir:") + descriptor;
            bool admittedPair = report?.Entries.Any(e => e.Kind == "Artifact" &&
                e.Identity == typedId && (e.Status is "Changed" or "Unchanged")) == true;
            return Card(VStack(6,
                TextBlock(title + " · " + descriptor).Bold(),
                ids.Length == 0
                    ? TextBlock("No selectable admitted code preview in this publication")
                    : ComboBox(ids, choice, index =>
                        Props.SelectCode(onPrimary, ids[Math.Clamp(index, 0, ids.Length - 1)], revision))
                        .AutomationName(title + " select independently admitted " + codeKind + " artifact"),
                TextBlock(selected is null ? "No selected inspected artifact digest" :
                    (selected.HasDeclaredDigest ? "Declared SHA-256: " : "UNPINNED observed SHA-256: ") +
                    selected.Sha256),
                TextBlock(admittedPair
                    ? "Same type and scoped manifest artifact ID exists on both sides; byte changes only."
                    : "UNPAIRED: decoded text is from an independent artifact; no exact correspondence established."),
                text is null
                    ? TextBlock("Unavailable / Unsupported: " +
                        (selected?.UnavailableReason ?? "No captured decoded text for this publication"))
                    : ScrollView(TextBlock(WorkbenchPreview.Text(text, 4096))
                            .FontFamily("Consolas").FontSize(12).AutomationName(title + " read-only decoded " + codeKind))
                        .Height(220),
                TextBlock("Decoded preview only · not byte-perfect and not semantic equivalence.")
                    .FontSize(11)
            )).Padding(10);
        }

        Element Row(ComparisonEntry e, int index) =>
            Card(VStack(4,
                TextBlock(e.Kind + " · " + e.Status + " · " + WorkbenchPreview.Text(e.Identity, 200))
                    .Bold().AutomationName("Change " + e.Kind + " " + e.Status),
                HStack(10,
                    TextBlock("PRIMARY: " + WorkbenchPreview.Text(e.Primary, 240)),
                    TextBlock("COMPARISON: " + WorkbenchPreview.Text(e.Comparison, 240))),
                e.Kind == "Node"
                    ? HStack(8,
                        Button("Select primary", () => Props.Select(true, e.PrimaryNodeId!, false, revision))
                            .AutomationName("Select primary node " + e.Identity)
                            .IsEnabled(e.PrimaryNodeId is not null),
                        Button("Select comparison", () => Props.Select(false, e.ComparisonNodeId!, false, revision))
                            .AutomationName("Select comparison node " + e.Identity)
                            .IsEnabled(e.ComparisonNodeId is not null),
                        Button("Select exact pair", () => Props.Select(true, e.PrimaryNodeId!, true, revision))
                            .AutomationName("Select exact source identity pair " + e.Identity)
                            .IsEnabled(!pair.IsStale && e.PrimaryNodeId is not null &&
                                e.ComparisonNodeId is not null &&
                                e.Status is "Changed" or "Unchanged"))
                    : TextBlock("No accepted node navigation for this artifact kind.")
            )).WithKey("comparison-row-" + index);

        return ScrollView(VStack(14,
            TextBlock("UX15 · Independent publication comparison").Bold().FontSize(25),
            TextBlock("UI-DERIVED / NOT VERIFIED. The Workbench never claims equivalence, source-to-physical causality or signoff."),
            HStack(8,
                Button("1 · Pin current validated project as primary", Props.PinPrimary)
                    .AutomationName("Pin current accepted publication as primary"),
                Button("Swap sides", Props.Swap).IsEnabled(report is not null),
                Button("Reset comparison", Props.Reset).IsEnabled(pair.Primary is not null)),
            VStack(8,
                TextBox(Props.CandidatePath, Props.SetCandidatePath, placeholderText: "Comparison studio.project.json")
                    .Width(horizontal ? 520 : 280).AutomationName("Comparison project manifest path"),
                HStack(8,
                    Button("Browse comparison…", Props.BrowseComparison)
                        .AutomationName("Choose comparison manifest with file picker"),
                    Button("2 · Validate and compare", Props.LoadComparison)
                        .IsEnabled(pair.Primary is not null && pair.PrimaryWarning is null && !Props.Busy),
                    Button("Cancel comparison load", Props.CancelComparison).IsEnabled(Props.Busy))),
            TextBlock(WorkbenchPreview.Text(Props.Status, 640)),
            Props.Busy ? TextBlock("Loading comparison separately; accepted pair remains visible") : Empty(),
            horizontal
                ? HStack(12,
                    Side("PRIMARY · independently accepted", pair.Primary, pair.PrimaryWarning, pair.PrimaryNodeId),
                    Side("COMPARISON · independently accepted", pair.Comparison, pair.ComparisonWarning, pair.ComparisonNodeId))
                : VStack(12,
                    Side("PRIMARY · independently accepted", pair.Primary, pair.PrimaryWarning, pair.PrimaryNodeId),
                    Side("COMPARISON · independently accepted", pair.Comparison, pair.ComparisonWarning, pair.ComparisonNodeId)),
            report is null
                ? StudioVisuals.EmptyState(StudioDisplayStatus.NotRun,
                    "Comparison not admitted", "Pin a primary, choose a second manifest, then validate through the normal loader.")
                : VStack(12,
                    Subtitle("Structural overview — counts are independently reported"),
                    HStack(12,
                        Card(VStack(4, TextBlock("PRIMARY"),
                            TextBlock($"Modules {report.PrimaryModules} · Nodes {report.PrimaryNodes} · Edges {report.PrimaryEdges} · Artifacts {report.PrimaryArtifacts}"))),
                        Card(VStack(4, TextBlock("COMPARISON"),
                            TextBlock($"Modules {report.ComparisonModules} · Nodes {report.ComparisonNodes} · Edges {report.ComparisonEdges} · Artifacts {report.ComparisonArtifacts}")))),
                    TextBlock($"UI-derived Δ modules {report.ComparisonModules - report.PrimaryModules:+#;-#;0}; nodes {report.ComparisonNodes - report.PrimaryNodes:+#;-#;0}; edges {report.ComparisonEdges - report.PrimaryEdges:+#;-#;0}; artifacts {report.ComparisonArtifacts - report.PrimaryArtifacts:+#;-#;0}. Not behavioral change."),
                    TextBlock("Scope: " + report.ScopeReason),
                    TextBlock("PPA: " + report.PpaReason),
                    report.OverBudget ? TextBlock("OverBudget: raw counts only; no detailed comparison.") : Empty(),
                    Subtitle("Side-by-side published code"),
                    HStack(8,
                        Button("SystemVerilog", () => setCodeKind("SystemVerilog"))
                            .AutomationName("Show two SystemVerilog decoded previews"),
                        Button("MLIR", () => setCodeKind("MLIR"))
                            .AutomationName("Show two MLIR decoded previews"),
                        TextBlock("Current kind: " + codeKind)),
                    horizontal
                        ? HStack(12, Preview(pair.Primary, "PRIMARY", true), Preview(pair.Comparison, "COMPARISON", false))
                        : VStack(12, Preview(pair.Primary, "PRIMARY", true), Preview(pair.Comparison, "COMPARISON", false)),
                    Subtitle("Unified structural and artifact change list"),
                    HStack(8,
                        TextBlock("Kind"),
                        ForEach(new[] { "All", "Node", "Edge", "Artifact" }, value =>
                            Button(value, () => { setKind(value); setPage(0); })
                                .AutomationName("Filter comparison kind " + value)
                                .WithKey("kind-" + value))),
                    HStack(8,
                        TextBlock("Artifact type"),
                        ComboBox(artifactKinds, Math.Max(0, Array.IndexOf(artifactKinds, artifactKind)),
                            selectedIndex =>
                            {
                                setArtifactKind(artifactKinds[Math.Clamp(selectedIndex, 0, artifactKinds.Length - 1)]);
                                setPage(0);
                            }).AutomationName("Filter by exact artifact kind")),
                    HStack(8,
                        TextBlock("Status"),
                        ForEach(new[] { "All", "Changed", "Unchanged", "Added", "Removed", "Unmapped", "Ambiguous" },
                            value => Button(value, () => { setStatus(value); setPage(0); })
                                .AutomationName("Filter comparison status " + value)
                                .WithKey("status-" + value))),
                    TextBlock("Filter: " + kind + " / " + artifactKind + " / " + status + ". " + rows.Length +
                        " records. Unmapped is not evidence that hardware was removed."),
                    HStack(8,
                        Button("Previous page", () => setPage(Math.Max(0, current - 1)))
                            .AutomationName("Previous comparison change page").IsEnabled(current > 0),
                        TextBlock("Page " + (current + 1) + " / " + (lastPage + 1) +
                            " · maximum " + ComparisonProjection.PageSize + " rows mounted"),
                        Button("Next page", () => setPage(Math.Min(lastPage, current + 1)))
                            .AutomationName("Next comparison change page").IsEnabled(current < lastPage)),
                    rows.Length == 0 ? TextBlock("No entries under these filters; no matches were invented.") :
                        VStack(6, ForEach(rows.Select((entry, index) => (entry, index))
                            .Skip(current * ComparisonProjection.PageSize).Take(ComparisonProjection.PageSize),
                            item => Row(item.entry, item.index))),
                    Button("Copy explicit read-only comparison summary", Props.CopySummary)
                        .AutomationName("Copy UI-derived comparison summary to clipboard"),
                    TextBlock("Summary is only copied when requested. It includes source identities and SHA values; review before sharing.")),
            TextBlock("Legacy Architecture, HWIR, Sources, Waveforms, Verification and Tools remain accessible in the existing workspace navigation.")
                .Opacity(0.7)
        ).Padding(20));
    }
}
