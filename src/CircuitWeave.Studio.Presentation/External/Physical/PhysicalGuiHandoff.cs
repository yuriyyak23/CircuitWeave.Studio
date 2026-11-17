// SPDX-License-Identifier: GPL-3.0-only
// EXT13: fail-closed GUI policy until a secure native input broker is integrated.
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Presentation.External.Physical;

public enum PhysicalGuiTool { KLayout, OpenRoad }

/// <summary>
/// Trusted-host configuration only. Never deserialize from a project/report.
/// NativeInputSha256 refers to an independently pinned DB/layout file, NOT the report text.
/// </summary>
public sealed record PhysicalGuiProfile(
    PhysicalGuiTool Gui, string ToolId, string ActionId, string Permission,
    string VersionPin, string ExecutableSha256,
    string TargetId, string SnapshotSha256, string ConstraintsSha256,
    string ReportSha256, string NativeInputSha256,
    string TrustedWorkingDirectory, IReadOnlyList<string> ExactArguments,
    TimeSpan Timeout);

public sealed record PhysicalGuiHandoffOutcome(
    bool InvocationAttempted, bool VerifiedEvidence, string Diagnostic,
    StudioToolResult? Receipt = null);

public static class PhysicalGuiHandoff
{
    /// <summary>
    /// Policy validation ONLY. This method never approves or launches a process: the current
    /// API only receives a claimed native file SHA-256, not an authenticated, immutable
    /// OS handle tied to the exact file a GUI would open. That prerequisite is unavailable
    /// inside EXT13's allowlist. A future trusted WinUI integration must supply a secure
    /// native input broker and use the existing ApprovedToolBridge (not a new executor).
    /// In particular, never call this from file-open events or untrusted report metadata.
    /// </summary>
    public static Task<PhysicalGuiHandoffOutcome> LaunchFromUserGestureAsync(
        PhysicalReportView selectedReport, PhysicalGuiProfile hostProfile,
        string explicitlyConfirmedTargetId, string? independentlyHashedNativeInputSha256,
        bool consentGivenInNativeUi,
        Action<StudioToolRequest, string, string> approveOnce,
        IStudioToolExecutor executor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedReport);
        ArgumentNullException.ThrowIfNull(hostProfile);
        ArgumentNullException.ThrowIfNull(approveOnce);
        ArgumentNullException.ThrowIfNull(executor);
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult(Blocked("GUI handoff cancelled"));
        if (!consentGivenInNativeUi)
            return Task.FromResult(Blocked("Explicit GUI launch consent denied"));
        // Make one immutable argv snapshot before checks; host collections might be
        // mutable. The registry still validates precisely these same arguments.
        string[]? arguments = hostProfile.ExactArguments?.ToArray();
        if (selectedReport.Identity.TargetId != explicitlyConfirmedTargetId ||
            selectedReport.Identity.TargetId != hostProfile.TargetId ||
            selectedReport.Identity.SnapshotSha256 != hostProfile.SnapshotSha256 ||
            selectedReport.Identity.ConstraintsSha256 != hostProfile.ConstraintsSha256 ||
            !Same(selectedReport.Identity.ReportSha256, hostProfile.ReportSha256) ||
            !IsSha(hostProfile.NativeInputSha256) ||
            !IsSha(independentlyHashedNativeInputSha256) ||
            !Same(hostProfile.NativeInputSha256, independentlyHashedNativeInputSha256!) ||
            !IsSha(hostProfile.ExecutableSha256) ||
            !IsSha(hostProfile.SnapshotSha256) || !IsSha(hostProfile.ConstraintsSha256) ||
            string.IsNullOrWhiteSpace(hostProfile.VersionPin) ||
            hostProfile.VersionPin.Length > 64 ||
            hostProfile.Permission != "studio.tools.execute" ||
            string.IsNullOrWhiteSpace(hostProfile.ActionId) ||
            (hostProfile.Timeout <= TimeSpan.Zero || hostProfile.Timeout > TimeSpan.FromMinutes(5)) ||
            (string.IsNullOrWhiteSpace(hostProfile.TrustedWorkingDirectory) ||
             !Path.IsPathFullyQualified(hostProfile.TrustedWorkingDirectory)) ||
            !Enum.IsDefined(hostProfile.Gui) ||
            hostProfile.ToolId != (hostProfile.Gui == PhysicalGuiTool.KLayout ? "klayout" : "openroad") ||
            arguments is null || arguments.Length > 32)
            return Task.FromResult(Blocked("Target, input, version or approved GUI profile mismatch"));

        // Reject URL/URI, control and browser/script-injection arguments at this boundary.
        // A native GUI still runs with its own privileges, so only trusted fixed arguments
        // from the existing provider registry are ever acceptable.
        if (arguments.Any(a => a is null || a.Length > 2048 ||
            a.Any(char.IsControl) ||
            a.Contains("://", StringComparison.Ordinal) ||
            a.Contains("javascript:", StringComparison.OrdinalIgnoreCase) ||
            a.Contains("data:", StringComparison.OrdinalIgnoreCase) ||
            a.Contains("file:", StringComparison.OrdinalIgnoreCase) ||
            a.Contains("http:", StringComparison.OrdinalIgnoreCase) ||
            a.Contains("https:", StringComparison.OrdinalIgnoreCase)))
            return Task.FromResult(Blocked("URL/URI/control injection in GUI argv"));

        // The digest above is a caller's assertion. No native DB handle, OS reparse/
        // hardlink inspection, atomic handle-to-GUI transfer, or authorized native
        // path binding is present. Even an approved binary could open a different file
        // via its argv or scripts. Never grant one-use approval or invoke the executor.
        // A later host-level implementation requires a separately reviewed security gate.
        return Task.FromResult(Blocked(
            "Native GUI disabled: secure handle-pinned input broker and host UI integration unavailable"));
    }

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(Uri.IsHexDigit);
    private static bool Same(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static PhysicalGuiHandoffOutcome Blocked(string reason) =>
        new(false, false, "Blocked: " + reason);
}
