using CircuitWeave.Studio.Presentation.External;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>
/// Standalone Reactor surface, not wired to WorkbenchContent until the allowlist is extended.
/// Event callbacks are supplied by trusted host code; none is invoked from Render.
/// </summary>
internal sealed record ExternalToolCapabilitiesPanelProps(
    ExternalPanelScreen Screen,
    Action<string, long> ApproveOnce,
    Action<string> Revoke,
    Action<string, bool> SetDisabled,
    Action<string, long> RunApproved,
    Action Cancel,
    Action Refresh);

internal sealed class ExternalToolCapabilitiesPanel : Component<ExternalToolCapabilitiesPanelProps>
{
    public override Element Render() =>
        ScrollView(VStack(12,
            TextBlock("External tool capabilities").Bold().FontSize(20),
            TextBlock("Read-only host registry projection · no tool starts on project open"),
            TextBlock(Props.Screen.TrustNotice),
            Button("Refresh installed tools (hash-only)", Props.Refresh)
                .AutomationName("Recheck pinned local binary SHA-256 without launching a process"),
            Button("Cancel active external operation", Props.Cancel)
                .AutomationName("Cancel current approved external tool operation"),
            ForEach(Props.Screen.Rows, row =>
                Card(VStack(6,
                    TextBlock(row.DisplayTitle).Bold().FontSize(16),
                    TextBlock("Provider: " + row.ProviderId + " · " + row.Availability),
                    TextBlock("Pinned version: " + (row.VersionPin ?? "not configured")),
                    TextBlock("SHA-256: " + (row.ExecutableSha256 ?? "not configured")),
                    TextBlock("Consent: " + row.Consent +
                        (row.Running ? " · running" : " · idle")),
                    TextBlock("Viewer: NOT INTEGRATED · no renderer advertised"),
                    TextBlock(row.Diagnostic),
                    HStack(6,
                        Button("Approve once", () => Props.ApproveOnce(row.CapabilityId, row.Revision))
                            .IsEnabled(row.Availability == ExternalPanelAvailability.Available &&
                                       row.Consent != ExternalPanelConsent.ApprovedOnce &&
                                       !row.Running)
                            .AutomationName("Approve one bounded invocation of " + row.DisplayTitle),
                        Button("Run approved action", () => Props.RunApproved(row.CapabilityId, row.Revision))
                            .IsEnabled(row.Availability == ExternalPanelAvailability.Available &&
                                       row.Consent == ExternalPanelConsent.ApprovedOnce &&
                                       !row.Running)
                            .AutomationName("Explicitly launch already approved " + row.DisplayTitle),
                        Button("Revoke", () => Props.Revoke(row.CapabilityId))
                            .IsEnabled(row.Consent == ExternalPanelConsent.ApprovedOnce || row.Running)
                            .AutomationName("Revoke approval for " + row.DisplayTitle),
                        Button(row.Consent == ExternalPanelConsent.Disabled ? "Enable" : "Disable",
                            () => Props.SetDisabled(row.CapabilityId,
                                row.Consent != ExternalPanelConsent.Disabled))
                            .AutomationName("Toggle local tool disable state for " + row.DisplayTitle)
                    )
                )).WithKey(row.PanelId))
        ).Padding(16));
}
