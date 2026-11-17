using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class HwirWorkspacePage : Component<HwirPageProps>
{
    public override Element Render()
    {
        var graph = Props.Session?.Graph;
        return VStack(7,
            WorkspaceChrome.Header("HWIR", "Published modules, nodes and exact graph edges", Props.Stale),
            graph is null
                ? WorkspaceChrome.Empty("No graph", "Open a validated publication.")
                : VStack(9,
                    HStack(12,
                        TextBlock($"Nodes: {graph.Nodes.Count}").Bold(),
                        TextBlock($"Edges: {graph.Edges.Count}").Bold(),
                        TextBlock("Table / hierarchy preview · Graphviz layout via external provider").Opacity(0.7)),
                    TextBlock("Nodes · bounded to 100 rows").Bold(),
                    ScrollView(VStack(4,
                        ForEach(graph.Nodes.Take(100), node =>
                            Button(HStack(12,
                                TextBlock(Props.SelectedId == node.Id ? "●" : "○"),
                                TextBlock(UiSafetyPolicy.Preview(node.DisplayName, 120)).Width(340),
                                TextBlock(node.Kind.ToString()).Opacity(0.65)),
                                () => Props.SelectNode(node.Id))
                                .AutomationName("Inspect graph node " +
                                    UiSafetyPolicy.Preview(node.Id, 120))
                                .WithKey(node.Id))
                    )).Height(350),
                    WorkspaceChrome.Disclaimer()
                ).Padding(12)
        );
    }
}

