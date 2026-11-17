using CircuitWeave.Studio.UIv2.Integrations;
using CircuitWeave.Studio.UIv2.Pages;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>Read-only capability map. No local profile inspection, approval or executable host.</summary>
internal sealed class ToolCenterWorkspacePage : Component<SessionPageProps>
{
    public override Element Render() => VStack(6,
        WorkspaceChrome.Header("Tool Center", "Capabilities & external handoff planning", Props.Stale),
        TextBlock("Not inspected · no tool launch authorized in UIv2").Padding(10).Bold(),
        ScrollView(VStack(5,
            ForEach(ToolRouteCatalog.All, t =>
                HStack(12,
                    TextBlock(t.Name).Width(195).Bold(),
                    TextBlock(t.Stages).Width(200),
                    TextBlock(t.Policy).Opacity(0.7))
                .Padding(8).WithKey(t.Id)),
            WorkspaceChrome.Disclaimer()
        ).Padding(12))
    );
}

