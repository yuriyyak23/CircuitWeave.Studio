using CircuitWeave.Studio.UIv2.Integrations;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Settings;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record ToolCenterProps(
    CircuitWeave.Studio.Integration.StudioWorkspaceSession? Session, bool Stale,
    PassiveSetupInspection Inspection, Action Inspect, Action OpenSetup);

/// <summary>Shared passive profile summary, not runtime qualification or executable host.</summary>
internal sealed class ToolCenterWorkspacePage : Component<ToolCenterProps>
{
    public override Element Render() => VStack(6,
        WorkspaceChrome.Header("Tool Center", "Capabilities & external handoff planning", Props.Stale),
        TextBlock(Props.Inspection.Status + " · no tool launch authorized in UIv2").Padding(10).Bold(),
        HStack(8,
            Button("Passive inspect local profile", Props.Inspect)
                .AutomationName("Inspect profile without launching external tools"),
            Button("Settings & Setup", Props.OpenSetup).AutomationName("Open setup wizard")),
        TextBlock("Downloaded " + Props.Inspection.Downloaded + " · Declared " +
            Props.Inspection.Declared + " · Configured " + Props.Inspection.Configured +
            " · Inspected " + Props.Inspection.ProfileInspected + " · Approved NO"),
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

