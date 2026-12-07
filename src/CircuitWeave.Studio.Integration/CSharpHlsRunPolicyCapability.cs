namespace CircuitWeave.Studio.Integration;

/// <summary>Proposed local presentation scope, NOT a new wire schema or list of
/// supported values. Each string is an exact opaque identifier; only Core can
/// establish semantic/execution-model/target support. One scope describes one stage/tool.</summary>
public sealed record StudioRunPolicyCapabilityScope(
    StudioCSharpHlsValidationMode Mode, string SemanticProfile, string ExecutionModel,
    string Target, string StageId, string ToolId, string ToolVersion, string PolicySchema,
    string CaptureProtocol, string HostProtocol);

/// <summary>Independently selected expectations for the full capture/producer/tool
/// diagnostic scope. Each digest retains its existing host domain; this record
/// does not define a digest aggregate or prove any bytes. Missing capture/runtime
/// pins remain unavailable here; a future approved route may define narrower applicability.</summary>
public sealed record StudioRunPolicyCapabilityPins(
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string ProducerIdentitySha256,
    string CaptureRuntimeLockSha256, string SystemIdentitySha256, string ToolSha256);

/// <summary>Untrusted passive configuration/observation only. RecheckAfter is a
/// freshness hint for the observation, NOT a trusted approval expiry or run grant.
/// This type never asserts installation, support, isolation or authorization.</summary>
public sealed record StudioRunPolicyPassiveCapability(
    StudioRunPolicyCapabilityScope Scope, StudioRunPolicyCapabilityPins Pins,
    DateTimeOffset ObservedAt, DateTimeOffset RecheckAfter);

public enum StudioRunPolicyCapabilityDiagnostic
{
    LegacyRouteOnly,
    InvalidRequestedMode,
    ScopeNotSelected,
    InvalidScope,
    UnsupportedPolicySchema,
    ExpectedPinsUnavailable,
    PassiveObservationUnavailable,
    InvalidPassiveObservation,
    ScopeMismatch,
    RuntimePinsMismatch,
    ObservationNotCurrent,
    PassiveMatchUnapproved
}

/// <summary>Read-only preflight for a requested route. RouteStatus is the existing
/// unconditional route guard, not an installed/approved capability flag.
/// Diagnostic describes the passive observation; it cannot represent an approved
/// capability, a run grant, an accepted publication or a release/rollout decision.</summary>
public sealed class StudioRunPolicyCapabilityAssessment
{
    internal StudioRunPolicyCapabilityAssessment(StudioRunPolicyRouteStatus routeStatus,
        StudioRunPolicyCapabilityDiagnostic diagnostic)
    {
        RouteStatus = routeStatus;
        Diagnostic = diagnostic;
    }

    public StudioRunPolicyRouteStatus RouteStatus { get; }
    public StudioRunPolicyCapabilityDiagnostic Diagnostic { get; }
}

/// <summary>Pure D-only diagnostic seam for SHELL. No discovery, file or process
/// access, receipt parsing, approval factory, clock access, or admission.
/// </summary>
public static class CSharpHlsRunPolicyCapability
{
    /// <summary>Compare a passive observation against independently selected
    /// expectations as of the supplied time. Exact current matches still refuse
    /// every explicit mode; callers must retain RequireAvailableRoute before
    /// host/preview/approval/process. Never infer an effective mode from this view.</summary>
    public static StudioRunPolicyCapabilityAssessment Assess(
        StudioCSharpHlsValidationMode? requestedMode, StudioRunPolicyCapabilityScope? scope,
        StudioRunPolicyCapabilityPins? expectedPins, StudioRunPolicyPassiveCapability? observation,
        DateTimeOffset now)
    {
        StudioRunPolicyRouteStatus route = CSharpHlsRunPolicyCompatibility.AssessRoute(requestedMode);
        if (route == StudioRunPolicyRouteStatus.LegacyStrictRouteSupported)
        {
            // Omission with explicit policy data is not a valid legacy intent.
            if (scope is not null || expectedPins is not null || observation is not null)
                return new(StudioRunPolicyRouteStatus.InvalidRequestedMode,
                    StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode);
            return new(route, StudioRunPolicyCapabilityDiagnostic.LegacyRouteOnly);
        }
        if (route == StudioRunPolicyRouteStatus.InvalidRequestedMode)
            return new(route, StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode);
        if (scope is null)
            return new(route, StudioRunPolicyCapabilityDiagnostic.ScopeNotSelected);
        if (!ValidScope(scope) || scope.Mode != requestedMode)
            return new(route, StudioRunPolicyCapabilityDiagnostic.InvalidScope);
        if (scope.PolicySchema != CSharpHlsRunPolicyReader.Schema)
            return new(route, StudioRunPolicyCapabilityDiagnostic.UnsupportedPolicySchema);
        if (!ValidPins(expectedPins))
            return new(route, StudioRunPolicyCapabilityDiagnostic.ExpectedPinsUnavailable);
        if (observation is null)
            return new(route, StudioRunPolicyCapabilityDiagnostic.PassiveObservationUnavailable);
        if (!ValidScope(observation.Scope) || !ValidPins(observation.Pins))
            return new(route, StudioRunPolicyCapabilityDiagnostic.InvalidPassiveObservation);
        if (observation.Scope.PolicySchema != CSharpHlsRunPolicyReader.Schema)
            return new(route, StudioRunPolicyCapabilityDiagnostic.UnsupportedPolicySchema);
        if (observation.Scope != scope)
            return new(route, StudioRunPolicyCapabilityDiagnostic.ScopeMismatch);
        if (observation.Pins != expectedPins)
            return new(route, StudioRunPolicyCapabilityDiagnostic.RuntimePinsMismatch);
        if (observation.RecheckAfter <= observation.ObservedAt || observation.ObservedAt > now ||
            now >= observation.RecheckAfter)
            return new(route, StudioRunPolicyCapabilityDiagnostic.ObservationNotCurrent);

        // Equality and freshness do not establish trust or an approved exact-pair
        // contract. There is deliberately no Approved or Available branch.
        return new(route, StudioRunPolicyCapabilityDiagnostic.PassiveMatchUnapproved);
    }

    internal static bool ValidScope(StudioRunPolicyCapabilityScope? scope) =>
        scope is not null && Enum.IsDefined(scope.Mode) &&
        Text(scope.SemanticProfile) && Text(scope.ExecutionModel) && Text(scope.Target) &&
        Text(scope.StageId) && Text(scope.ToolId) && Text(scope.ToolVersion) &&
        Text(scope.PolicySchema) && Text(scope.CaptureProtocol) && Text(scope.HostProtocol);

    internal static bool ValidPins(StudioRunPolicyCapabilityPins? pins) =>
        pins is not null && Sha(pins.ProducerImageSha256) && Sha(pins.ProducerSourceSnapshotSha256) &&
        Sha(pins.ProducerIdentitySha256) && Sha(pins.CaptureRuntimeLockSha256) &&
        Sha(pins.SystemIdentitySha256) && Sha(pins.ToolSha256);

    internal static bool Text(string? value) => value is { Length: > 0 and <= 256 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    private static bool Sha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
