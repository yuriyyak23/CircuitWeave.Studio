using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record ProjectExplorerProps(StudioWorkspaceSession? Session,
    Action<WorkbenchView> Open, Action<string> SelectNode, string? SelectedNode,
    bool ShowGraphNodes, Action Hide);

internal sealed class ProjectExplorerPanel : Component<ProjectExplorerProps>
{
    public override Element Render() => VStack(6,
        HStack(5, TextBlock("PROJECT EXPLORER").Bold().FontSize(13).Padding(8),
            Button("×", Props.Hide).AutomationName("Hide Project Explorer")
                .ToolTip("Hide Project Explorer. Reopen it from View.")),
        Props.Session is null
            ? TextBlock("Open a publication to browse artifacts.").Padding(12)
            : ScrollView(VStack(5,
                TextBlock("Stages").Bold().Padding(6),
                ForEach(StageCatalog.All, stage =>
                    Button($"{(int)stage.Id:00}  {stage.Title}", () => Props.Open(stage.View))
                        .WithKey(stage.Id.ToString())),
                Props.ShowGraphNodes ? VStack(4,
                    TextBlock("Graph nodes · first 40").Bold().Padding(6),
                    ForEach(Props.Session.Graph.Nodes.Take(40), node =>
                        Button((Props.SelectedNode == node.Id ? "● " : "  ") +
                            UiSafetyPolicy.Preview(node.DisplayName, 68),
                            () => Props.SelectNode(node.Id))
                            .AutomationName("Select published node " +
                                UiSafetyPolicy.Preview(node.Id, 120))
                            .WithKey(node.Id))) : Empty()
            ).Padding(8))
    );
}

