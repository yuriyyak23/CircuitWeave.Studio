using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class DiagnosticsWorkspacePage : Component<SessionPageProps>
{
    public override Element Render() => VStack(8,
        WorkspaceChrome.Header("Diagnostics", "Publication inspection and UIv2 limits", Props.Stale),
        TextBlock("Current publication: " +
            UiSafetyPolicy.Preview(Props.Session?.Project.Title, 160)).Bold().Padding(8),
        Props.Session is null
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
            ).Padding(10))
    );
}

