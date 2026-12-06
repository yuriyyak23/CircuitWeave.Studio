using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record StatusBarProps(string Project, long Revision, bool HasProject,
    bool Loading, string Message, string? RunPolicyLabel = null);

internal sealed class StatusBar : Component<StatusBarProps>
{
    public override Element Render() => Border(HStack(16,
        TextBlock(Props.HasProject ? UiSafetyPolicy.Preview(Props.Project, 40) : "No project")
            .FontSize(12),
        TextBlock(Props.HasProject ? $"Snapshot {Props.Revision}" : "—").FontSize(12),
        TextBlock(Props.HasProject ? "Structural only · not verified" : "No publication")
            .FontSize(12),
        Props.RunPolicyLabel is { } label ? TextBlock(label).FontSize(12) : Empty(),
        TextBlock(Props.Loading ? "Loading" : UiSafetyPolicy.Preview(Props.Message, 140))
            .FontSize(12).Opacity(0.65)
    ).Padding(6)).Background(Theme.LayerFill);
}

