using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>Bounded typed authoring contracts; never a binding resolver or proof UI.</summary>
internal sealed class BindingsWorkspacePage : Component<BindingsPageProps>
{
    public override Element Render()
    {
        var (query, setQuery) = UseState("");
        var (filter, setFilter) = UseState("All");
        var (sort, setSort) = UseState("Source");
        var (page, setPage) = UseState(0);

        var snapshot = Props.Matrix;
        var session = Props.Session;
        if (session is null)
            return VStack(8,
                WorkspaceChrome.Header("Bindings & IP", "Read-only contract inspection", false),
                WorkspaceChrome.Empty("No project", "Open a validated studio.project.json."));

        if (Props.Stale)
            return VStack(8,
                WorkspaceChrome.Header("Bindings & IP", "Previous accepted revision", true),
                WorkspaceChrome.Empty("STALE · inspect disabled",
                    "Refresh/revalidate the exact project before inspecting binding identities."));

        if (snapshot is null || snapshot.Availability != BindingMatrixAvailability.Inspected)
        {
            // Preserve the original S02 artifact-list fallback when the typed
            // reader cannot inspect this publication. IDs do not imply resolution.
            var accepted = session.Artifacts.Where(a =>
                a.Artifact.Kind == CircuitWeave.Studio.Contracts.StudioArtifactKind.HardwareBindings)
                .Take(20).ToArray();
            return VStack(8,
                WorkspaceChrome.Header("Bindings & IP", "Accepted manifest / lock projection", false),
                WorkspaceChrome.Empty(snapshot?.Availability.ToString() ?? "NotRun",
                    UiSafetyPolicy.Preview(snapshot?.Detail ??
                        "Binding inspection has not completed.", 350)),
                TextBlock("Admitted artifact IDs (fallback only; NOT qualified)").Bold().Padding(8),
                ForEach(accepted, artifact =>
                    HStack(10,
                        TextBlock(UiSafetyPolicy.Preview(artifact.Artifact.Id, 180)).Width(280),
                        TextBlock(artifact.HasDeclaredDigest
                            ? "Declared SHA; independently unqualified"
                            : "No declared SHA; independently unqualified")
                    ).Padding(5).WithKey(artifact.Artifact.Id)),
                Button("Tool Center (passive)", () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName("Open read only Tool Center"));
        }

        var rows = snapshot.Rows;
        int matches = BindingMatrixProjection.Count(rows, query, filter);
        int pages = Math.Max(1, (matches + BindingMatrixProjection.PageSize - 1) /
            BindingMatrixProjection.PageSize);
        int currentPage = Math.Clamp(page, 0, pages - 1);
        var visible = BindingMatrixProjection.Filter(rows, query, filter, sort, currentPage);
        BindingMatrixRow? selected = Props.Selected?.Resolve(snapshot, Props.Revision);

        void Choose(BindingMatrixRow row) =>
            Props.Select(new BindingRowSelection(new ArtifactDocumentIdentity(
                snapshot.ProjectId, Props.Revision, row.ManifestArtifactId,
                row.ManifestSha256), row.BindingId));

        Element Cell(string value, int width) =>
            TextBlock(UiSafetyPolicy.Preview(value, 120))
                .Width(width).FontSize(12);

        Element Heading(string value, int width) =>
            TextBlock(value).Bold().Width(width).FontSize(12);

        return VStack(5,
            WorkspaceChrome.Header("Bindings & IP", "Contract Matrix · producer authoring intent only", false),
            HStack(6,
                TextBox(query, text =>
                {
                    setQuery(text.Length > BindingMatrixProjection.MaxQuery
                        ? text[..BindingMatrixProjection.MaxQuery] : text);
                    setPage(0);
                }, placeholderText: "Find exact binding ID, source or provider")
                    .Width(270).AutomationName("Search binding contracts"),
                Button("All", () => { setFilter("All"); setPage(0); }),
                Button("Proposed", () => { setFilter("Proposed"); setPage(0); }),
                Button("Blocked", () => { setFilter("Blocked"); setPage(0); }),
                Button("Unknown", () => { setFilter("Unknown"); setPage(0); }),
                Button("Qualified", () => { setFilter("Qualified"); setPage(0); }),
                Button("Sort: " + sort, () =>
                {
                    setSort(sort == "Source" ? "Provider" :
                        sort == "Provider" ? "Resolution" : "Source");
                    setPage(0);
                }).AutomationName("Cycle binding sort order")
            ).Padding(6),
            HStack(12,
                TextBlock($"{matches} / {rows.Count} · filter {filter} · page {currentPage + 1}/{pages}").Bold(),
                TextBlock(snapshot.Detail).FontSize(12).Opacity(0.7),
                Button("Sources (manual)", () => Props.Navigate(WorkbenchView.Sources))
                    .AutomationName("Open Sources without inferred cross probe"),
                Button("HWIR (manual)", () => Props.Navigate(WorkbenchView.Hwir))
                    .AutomationName("Open HWIR without inferred cross probe"),
                Button("Tool Center", () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName("Open passive Tool Center")
            ).Padding(6),
            Border(ScrollView(VStack(2,
                HStack(9,
                    Heading("Source symbol / instance", 240),
                    Heading("Binding target", 125),
                    Heading("Provider / version", 150),
                    Heading("Ports / interface", 160),
                    Heading("Clock / reset", 140),
                    Heading("Latency / protocol", 140),
                    Heading("Lock SHA-256", 112),
                    Heading("Resolution", 100),
                    Heading("Qualification", 98)
                ).Padding(7),
                ForEach(visible, row =>
                    Button(HStack(9,
                        Cell(row.Source, 240),
                        Cell(row.Target, 125),
                        Cell(row.Provider, 150),
                        Cell(row.Interface, 160),
                        Cell(row.ClockReset, 140),
                        Cell(row.Timing, 140),
                        Cell(snapshot.LockSha256 is null
                            ? "Not published" : snapshot.LockSha256[..12] + "…", 112),
                        Cell(row.Resolution.ToString(), 100),
                        Cell(row.Qualification, 98)
                    ).Padding(3), () => Choose(row))
                        .AutomationName("Inspect binding " +
                            UiSafetyPolicy.Preview(row.BindingId, 100) +
                            " · " + row.Resolution)
                        .WithKey(row.ManifestArtifactId + "|" + row.BindingId)),
                visible.Count == 0
                    ? TextBlock(filter == "Qualified"
                        ? "No independently qualified binding evidence is admitted. Qualified remains empty."
                        : "No binding rows match this filter.").Padding(10)
                    : TextBlock(selected is null
                        ? "Select a contract row to inspect the exact lock and source identity."
                        : "Selected: " + UiSafetyPolicy.Preview(selected.BindingId, 120) +
                            " · see Inspector for reason code and provenance.").Padding(8)
            ).Padding(6)).Height(420)).Background(Theme.CardBackground),
            HStack(12,
                Button("Previous", () => setPage(Math.Max(0, currentPage - 1)))
                    .IsEnabled(currentPage > 0).AutomationName("Previous contract matrix page"),
                Button("Next", () => setPage(Math.Min(pages - 1, currentPage + 1)))
                    .IsEnabled(currentPage < pages - 1).AutomationName("Next contract matrix page"),
                TextBlock("35 rows/page · bounded; no script, resolver or tool execution")
                    .FontSize(11).Opacity(0.7)
            ).Padding(6),
            TextBlock(snapshot.Diagnostics.Count == 0
                ? "Diagnostics: none published by reader (not a proof result)"
                : "Reader diagnostics: " + snapshot.Diagnostics.Count +
                    " · " + UiSafetyPolicy.Preview(snapshot.Diagnostics[0], 180))
                .FontSize(11).Opacity(0.75).Padding(6)
        );
    }
}
