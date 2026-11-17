// Optional read-only UI contracts. No tool invocation or verification authority here.
namespace CircuitWeave.Studio.Presentation.External;

/// <summary>Only trusted host code constructs these; project metadata cannot register panels.</summary>
public sealed record ExternalToolPanelDescriptor(string PanelId, string CapabilityId,
    string DisplayTitle, string? RequiredArtifactRole, string? RequiredFormatVersion,
    string? RequiredWorkspaceCapability = null);

public interface IExternalToolPanelDescriptors
{
    IReadOnlyList<ExternalToolPanelDescriptor> DescribePanels();
}

public enum ExternalPanelAvailability { Unsupported, NotInstalled, Blocked, Available }
public enum ExternalPanelConsent { None, ApprovedOnce, Revoked, Disabled }

/// <summary>Materialized from trusted host inspection, never from workspace JSON.</summary>
public sealed record ExternalPanelCapabilityRow(
    string CapabilityId, string ProviderId, ExternalPanelAvailability Availability,
    ExternalPanelConsent Consent, string? VersionPin, string? ExecutableSha256,
    bool Running, long Revision, string Diagnostic);

public sealed record ExternalPanelRow(
    string PanelId, string CapabilityId, string DisplayTitle, string ProviderId,
    ExternalPanelAvailability Availability, ExternalPanelConsent Consent,
    string? VersionPin, string? ExecutableSha256, bool Running, long Revision,
    string Diagnostic, bool ViewerIntegrated);

/// <summary>No "ready" viewer without an independently integrated viewer implementation.</summary>
public sealed record ExternalPanelScreen(IReadOnlyList<ExternalPanelRow> Rows,
    string TrustNotice = "Tool availability is not verification; external results remain UNQUALIFIED.");
