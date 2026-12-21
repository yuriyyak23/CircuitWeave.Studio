using System.Globalization;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Analytics;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>Diagnostics and a table-first, read-only engineering analytics subview.</summary>
internal sealed class DiagnosticsWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        (int section, Action<int>? setSection) = UseState(0);
        (AnalyticsCountSelection? selection, Action<AnalyticsCountSelection?>? setSelection) =
            UseState<AnalyticsCountSelection?>(null);
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        bool stale = Props.Stale;
        EngineeringAnalyticsSnapshot analytics = UseMemo(
            () => EngineeringAnalyticsProjection.Build(session, revision, stale),
            new object?[] { session, revision, stale });
        AnalyticsCount? selected = selection?.IsCurrent(Props.Session, Props.Revision, Props.Stale) == true &&
            analytics.IsCurrent(Props.Session, Props.Revision, Props.Stale)
            ? analytics.Rows.FirstOrDefault(x => x.Key == selection!.Key) : null;

        Element analyticsView = Props.Session is null || Props.Stale
            ? WorkspaceChrome.Empty("Analytics · " + analytics.State,
                "Open a current accepted publication. Stale counts are never displayed.")
            : ScrollView(VStack(8,
                TextBlock("Engineering Analytics · UI-derived / Unqualified")
                    .Bold().FontSize(18),
                TextBlock("Counts describe the published snapshot, not hardware performance, verification coverage or PPA signoff.")
                    .FontSize(12),
                HStack(9,
                    TextBlock("SOURCE / METRIC").Width(265).Bold(),
                    TextBlock("VALUE").Width(110).Bold(),
                    TextBlock("STATUS / UNITS").Bold()),
                ForEach(analytics.Rows, metric =>
                    Button(HStack(9,
                        TextBlock(UiSafetyPolicy.Preview(metric.Group + " / " + metric.Label, 100))
                            .Width(265),
                        TextBlock(metric.Value?.ToString("N0", CultureInfo.InvariantCulture) ?? "NoData")
                            .Width(110),
                        TextBlock(UiSafetyPolicy.Preview(metric.Availability + " · " +
                            metric.Unit, 125)).FontSize(11)),
                        () =>
                        {
                            if (analytics.IsCurrent(Props.Session, Props.Revision, Props.Stale))
                                setSelection?.Invoke(new AnalyticsCountSelection(
                                    session!, revision, metric.Key));
                        })
                        .AutomationName("Inspect analytics provenance for " + metric.Label)
                        .WithKey(metric.Key)),
                selected is null
                    ? TextBlock("Select a metric row to inspect its method and artifact identity.")
                        .FontSize(12).Opacity(0.7)
                    : Border(VStack(5,
                        TextBlock("Exact provenance · " + selected.Label).Bold(),
                        WorkspaceChrome.Line("Method", selected.Method),
                        WorkspaceChrome.Line("Availability", selected.Availability),
                        WorkspaceChrome.Line("Artifact ID",
                            selected.Origin?.ArtifactId ?? "NoData / session text only"),
                        WorkspaceChrome.Line("Kind", selected.Origin?.Kind),
                        WorkspaceChrome.Line("SHA-256", selected.Origin?.Sha256),
                        WorkspaceChrome.Line("Byte length",
                            selected.Origin?.ByteLength.ToString(CultureInfo.InvariantCulture)),
                        WorkspaceChrome.Line("Relative path", selected.Origin?.RelativePath))
                    .Padding(8)).Background(Theme.CardBackground),
                TextBlock("Comparison: Blocked / NoData · no independently admitted two-session pair. Structural count equality is not semantic equivalence.")
                    .FontSize(12),
                WorkspaceChrome.Disclaimer()).Padding(10));

        Element diagnosticsView = Props.Session is null
            ? WorkspaceChrome.Empty("No project", "Open an existing studio.project.json.")
            : ScrollView(VStack(6,
                TextBlock($"Inspected artifacts: {Props.Session.Artifacts.Count}"),
                TextBlock($"HWIR nodes: {Props.Session.Graph.Nodes.Count}"),
                TextBlock($"HWIR edges: {Props.Session.Graph.Edges.Count}"),
                TextBlock("Diagnostics (bounded to 100):").Bold(),
                ForEach(Props.Session.Diagnostics.Take(100), (d, i) =>
                    TextBlock(UiSafetyPolicy.Preview(d, 420))
                        .Padding(5).WithKey(i.ToString())),
                WorkspaceChrome.Disclaimer()
            ).Padding(10));

        return VStack(8,
            WorkspaceChrome.Header("Diagnostics / Engineering Analytics",
                "Read-only publication inspection · no EDA launch", Props.Stale),
            ComboBox(new[] { "Diagnostics", "Engineering Analytics" },
                Math.Clamp(section, 0, 1), i => setSection?.Invoke(i))
                .Width(220).AutomationName("Select Diagnostics or Engineering Analytics"),
            section == 1 ? analyticsView : diagnosticsView);
    }
}
