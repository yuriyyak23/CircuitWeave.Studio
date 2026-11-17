using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class SourceWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        var source = Props.Session?.SourceInventory;
        return VStack(6,
            WorkspaceChrome.Header("C# Sources", "Published Roslyn / HardwareBridge inventory", Props.Stale),
            Props.Session is null
                ? WorkspaceChrome.Empty("No project", "Open an accepted publication.")
                : source is null
                    ? WorkspaceChrome.Empty("No source inventory", "This publication has no admitted C# source facts.")
                    : ScrollView(VStack(5,
                        TextBlock("Symbols · first 80").Bold().Padding(8),
                        ForEach(source.Symbols.Take(80), symbol =>
                            HStack(8,
                                TextBlock(UiSafetyPolicy.Preview(symbol.Symbol, 190)).Width(460),
                                TextBlock(symbol.Kind).Opacity(0.7)
                            ).Padding(6).WithKey(symbol.Symbol)),
                        WorkspaceChrome.Disclaimer()
                    ).Padding(12))
        );
    }
}

