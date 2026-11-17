using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record MainToolbarProps(Action Open, Action Refresh,
    Action<WorkbenchView> Navigate, bool HasProject, bool Loading, string ProjectTitle);

internal sealed class MainToolbar : Component<MainToolbarProps>
{
    public override Element Render() => Border(HStack(12,
        Button("Open…", Props.Open).IsEnabled(!Props.Loading)
            .AutomationName("Open CircuitWeave publication"),
        Button("Refresh", Props.Refresh).IsEnabled(Props.HasProject && !Props.Loading)
            .AutomationName("Revalidate current publication"),
        Button("Overview", () => Props.Navigate(WorkbenchView.Overview)),
        TextBlock(UiSafetyPolicy.Preview(Props.ProjectTitle, 64)).Bold(),
        TextBlock(Props.Loading ? "Validating publication…" :
            Props.HasProject ? "Read-only snapshot" : "No project").Opacity(0.7)
    ).Padding(8)).Background(Theme.LayerFill);
}

