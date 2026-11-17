using CircuitWeave.Studio.UIv2.Pages;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class PhysicalWorkspacePage : Component<SessionPageProps>
{
    public override Element Render() => VStack(10,
        WorkspaceChrome.Header("Physical Design", "Physical reports require separate admitted, provenance-bound data", Props.Stale),
        WorkspaceChrome.Empty("No qualified physical report in UIv2",
            "OpenROAD / OpenSTA and timing/PPA data remain external-tool/report workflows. " +
            "Their presence in an installer catalog is not a completed physical run."),
        WorkspaceChrome.Disclaimer()
    );
}

