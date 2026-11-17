using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class RtlWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        string? code = Props.Session?.RtlText;
        return VStack(6,
            WorkspaceChrome.Header("SystemVerilog", "Read-only RTL document · candidate, not accepted proof", Props.Stale),
            string.IsNullOrWhiteSpace(code)
                ? WorkspaceChrome.Empty("No RTL text", "No admitted SystemVerilog text is published for this workspace.")
                : VStack(5,
                    TextBlock("Read-only decoded preview · first 12,000 chars").FontSize(12).Opacity(0.65),
                    Border(ScrollView(
                        TextBlock(UiSafetyPolicy.Preview(code, 12_000)).FontFamily("Cascadia Mono")
                            .FontSize(13).Padding(12)
                    )).Background(Theme.CardBackground),
                    WorkspaceChrome.Disclaimer()
                )
        );
    }
}

