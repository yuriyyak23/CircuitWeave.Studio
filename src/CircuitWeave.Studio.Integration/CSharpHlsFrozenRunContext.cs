using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Local correlation to the caller's existing operation ticket, not a
/// new ticket issuer. SHELL must still check its actual ownership/current gate.
/// Selection strings are opaque exact identities, not paths to be opened or
/// a supported semantic vocabulary.</summary>
public sealed record StudioRunSelectionIdentity(
    int OperationEpoch, CancellationToken OperationToken, string ProjectId, string ProjectNodeId,
    string TargetFramework, string Configuration, string SemanticRoot, string SemanticSignature,
    string IntentId);

/// <summary>Additional independently pinned local input identities. Null receipt
/// means absent, not validated or inapplicable. Applicability and authority are
/// external decisions. Capture, semantic context, firtool runtime and receipts
/// keep their existing separate digest domains; no new wire field.</summary>
public sealed record StudioRunCapturePins(
    string RequestSchema, string CaptureSha256, string SemanticContextSha256,
    string FirtoolRuntimeIdentitySha256, string? ProjectCaptureReceiptSha256 = null,
    string? GeneratorRouteReceiptSha256 = null);

public enum StudioFrozenRunRefusal
{
    InvalidRequestedMode, InvalidSelection, OperationCancelled, InvalidScope,
    UnsupportedPolicySchema, InvalidRuntimePins, InvalidRequestPins,
    InvalidCapturePins, InconsistentPins, OperationMismatch, SelectionMismatch,
    ScopeMismatch, RuntimePinsMismatch, RequestPinsMismatch, CapturePinsMismatch,
    RequestBytesMismatch, SnapshotBytesMismatch, SessionBytesMismatch, SessionRefused
}

/// <summary>Identity-only D-stage context for an explicit policy request. No
/// execution grant, approved capability, accepted result, effective mode, replay
/// lock or publication. Does not own bytes, process handles or UI lifecycle.
/// Only the current caller-owned operation and verified actual inputs can be
/// compared; this local comparison never replaces owner approval/read-at-use.</summary>
public sealed class StudioCSharpHlsFrozenRunContext
{
    private StudioCSharpHlsFrozenRunContext(StudioRunSelectionIdentity selection,
        StudioRunPolicyCapabilityScope scope, StudioRunPolicyCapabilityPins runtimePins,
        StudioRunPolicyRequestPins requestPins, StudioRunCapturePins capturePins,
        StudioCSharpHlsRunPolicySession expectedSession)
    {
        Selection = selection;
        Scope = scope;
        RuntimePins = runtimePins;
        RequestPins = requestPins;
        CapturePins = capturePins;
        ExpectedSession = expectedSession;
    }

    public StudioRunSelectionIdentity Selection { get; }
    public StudioRunPolicyCapabilityScope Scope { get; }
    public StudioRunPolicyCapabilityPins RuntimePins { get; }
    public StudioRunPolicyRequestPins RequestPins { get; }
    public StudioRunCapturePins CapturePins { get; }
    public StudioCSharpHlsRunPolicySession ExpectedSession { get; }
    public StudioCSharpHlsValidationMode RequestedMode => Scope.Mode;
    public StudioRunPolicyRouteStatus RouteStatus => CSharpHlsRunPolicyCompatibility.AssessRoute(RequestedMode);

    /// <summary>Freeze independently selected identity after capture and request
    /// preparation, not before actual inputs exist. Byte spans must be stable for
    /// the call (caller owns their storage). snapshotBytes are the exact Core
    /// snapshot digest-domain bytes, never a reserialization guessed by Studio.
    /// No schema/semantic validation of request or snapshot is performed here.
    /// No bytes are retained. Even success keeps explicit route refused.</summary>
    public static bool TryFreeze(StudioCSharpHlsValidationMode? requestedMode,
        StudioRunSelectionIdentity? selection, StudioRunPolicyCapabilityScope? scope,
        StudioRunPolicyCapabilityPins? runtimePins, StudioRunPolicyRequestPins? requestPins,
        StudioRunCapturePins? capturePins, ReadOnlySpan<byte> requestBytes,
        ReadOnlySpan<byte> snapshotBytes, ReadOnlySpan<byte> sessionBytes,
        out StudioCSharpHlsFrozenRunContext? context, out StudioFrozenRunRefusal? refusal)
    {
        context = null;
        refusal = Validate(requestedMode, selection, scope, runtimePins, requestPins,
            capturePins, out StudioCSharpHlsRunPolicySession? expectedSession);
        if (refusal is not null) return false;
        StudioCSharpHlsFrozenRunContext candidate = new(selection!, scope!, runtimePins!,
            requestPins!, capturePins!, expectedSession!);
        refusal = candidate.CheckInputBytes(requestBytes, snapshotBytes, sessionBytes);
        if (refusal is not null) return false;
        context = candidate;
        return true;
    }

    /// <summary>Compare current independently supplied identities against this
    /// frozen context. An exact match means equality only, not current ticket
    /// ownership, supported scope, approval, launch or output admission.
    /// Recheck actual bytes separately using CheckInputBytes.</summary>
    public StudioFrozenRunRefusal? RecheckIdentity(StudioCSharpHlsValidationMode? requestedMode,
        StudioRunSelectionIdentity? selection, StudioRunPolicyCapabilityScope? scope,
        StudioRunPolicyCapabilityPins? runtimePins, StudioRunPolicyRequestPins? requestPins,
        StudioRunCapturePins? capturePins)
    {
        if (Selection.OperationToken.IsCancellationRequested)
            return StudioFrozenRunRefusal.OperationCancelled;
        StudioFrozenRunRefusal? invalid = Validate(requestedMode, selection, scope, runtimePins,
            requestPins, capturePins, out _);
        if (invalid is not null) return invalid;
        if (Selection.OperationEpoch != selection!.OperationEpoch ||
            Selection.OperationToken != selection.OperationToken)
            return StudioFrozenRunRefusal.OperationMismatch;
        if (Selection != selection) return StudioFrozenRunRefusal.SelectionMismatch;
        if (Scope != scope) return StudioFrozenRunRefusal.ScopeMismatch;
        if (RuntimePins != runtimePins) return StudioFrozenRunRefusal.RuntimePinsMismatch;
        if (RequestPins != requestPins) return StudioFrozenRunRefusal.RequestPinsMismatch;
        if (CapturePins != capturePins) return StudioFrozenRunRefusal.CapturePinsMismatch;
        return Selection.OperationToken.IsCancellationRequested ? StudioFrozenRunRefusal.OperationCancelled : null;
    }

    /// <summary>Diagnostic raw-byte identity check; no file opens or retained
    /// byte buffers. Call with independently captured stable actual bytes.
    /// Request/snapshot budget reuses the existing request inspection bound.
    /// Session parsing and hashing share the same bounded private bytes.
    /// A matching policy pair may only be read by the existing diagnostic reader.</summary>
    public StudioFrozenRunRefusal? CheckInputBytes(ReadOnlySpan<byte> requestBytes,
        ReadOnlySpan<byte> snapshotBytes, ReadOnlySpan<byte> sessionBytes)
    {
        if (Selection.OperationToken.IsCancellationRequested)
            return StudioFrozenRunRefusal.OperationCancelled;
        if (!MatchesBytes(requestBytes, RequestPins.RequestSha256))
            return StudioFrozenRunRefusal.RequestBytesMismatch;
        if (!MatchesBytes(snapshotBytes, RequestPins.SnapshotSha256))
            return StudioFrozenRunRefusal.SnapshotBytesMismatch;
        if (sessionBytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes)
            return StudioFrozenRunRefusal.SessionRefused;
        byte[] frozenSession = sessionBytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(frozenSession)) != RequestPins.SessionBytesSha256)
            return StudioFrozenRunRefusal.SessionBytesMismatch;
        try
        {
            if (CSharpHlsRunPolicyReader.ReadSession(frozenSession, RequestedMode.ToString()) != ExpectedSession)
                return StudioFrozenRunRefusal.SessionRefused;
        }
        catch (InvalidDataException) { return StudioFrozenRunRefusal.SessionRefused; }
        return Selection.OperationToken.IsCancellationRequested ? StudioFrozenRunRefusal.OperationCancelled : null;
    }

    /// <summary>
    /// Correlate already-admitted manifest artifacts with an independently pinned run.
    /// This diagnostic cannot grant a route or substitute for producer atomic publication evidence.
    /// Artifact identifiers come from the external binding, never from a filename convention.
    /// </summary>
    public StudioRunPolicyPair ReadPublicationPolicy(StudioWorkspaceSession workspace,
        StudioRunPolicyPublicationPins pins, StudioRunSelectionIdentity currentSelection,
        ReadOnlySpan<byte> requestBytes, ReadOnlySpan<byte> snapshotBytes)
    {
        Selection.OperationToken.ThrowIfCancellationRequested();
        if (currentSelection != Selection || pins.RunId != ExpectedSession.RunId ||
            pins.RequestedMode != RequestedMode || pins.AppliedMode != RequestedMode ||
            !CSharpHlsRunPolicyCompatibility.IsLowerSha256(pins.ManifestSha256) ||
            !CSharpHlsRunPolicyCompatibility.IsLowerSha256(pins.ResultBytesSha256) ||
            !string.Equals(workspace.ProjectManifestSha256, pins.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
            workspace.ArtifactSetCoherence != StudioArtifactSetCoherence.Pinned ||
            pins.SessionArtifactId == pins.ResultArtifactId)
            throw new InvalidDataException("Run, mode or publication identity differs from the frozen policy request.");

        byte[] ReadArtifact(string id, string digest)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("Missing policy artifact identity.");
            StudioArtifactInspection[] matches = workspace.Artifacts.Where(a => a.Artifact.Id == id).Take(2).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("Missing or ambiguous policy artifact.");
            return CSharpHlsVerifiedPublicationArtifact.Read(workspace, matches[0],
                CSharpHlsRunPolicyReader.MaximumBytes, digest);
        }

        if (!MatchesBytes(requestBytes, RequestPins.RequestSha256) ||
            !MatchesBytes(snapshotBytes, RequestPins.SnapshotSha256))
            throw new InvalidDataException("Policy input bytes differ from the frozen request or snapshot.");
        Selection.OperationToken.ThrowIfCancellationRequested();
        byte[] session = ReadArtifact(pins.SessionArtifactId, RequestPins.SessionBytesSha256);
        byte[] result = ReadArtifact(pins.ResultArtifactId, pins.ResultBytesSha256);
        // The pair reader already checks the exact session digest, mode and expected identity.
        if (!CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, result, RequestedMode,
                RequestPins, out StudioRunPolicyPair? pair, out _) || pair is null || pair.Session != ExpectedSession ||
            pair.ReportedMode != pins.AppliedMode || pair.ResultBytesSha256 != pins.ResultBytesSha256)
            throw new InvalidDataException("Policy sidecars differ from the pinned run or requested mode.");
        Selection.OperationToken.ThrowIfCancellationRequested();
        return pair;
    }

    /// <summary>Correlates a producer observation to independently supplied launch pins.
    /// No current Core schema grants publication. A matching diagnostic stays blocked.</summary>
    public StudioRunPolicyRouteStatus InspectAttempt(StudioPolicyAttemptIdentity expected,
        StudioPolicyAttemptObservation observed, StudioRunSelectionIdentity current,
        ReadOnlySpan<byte> resultBytes)
    {
        Selection.OperationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(observed);
        static bool Sha(string? pin) => CSharpHlsRunPolicyCompatibility.IsLowerSha256(pin);
        if (resultBytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes)
            throw new InvalidDataException("Policy response exceeds the diagnostic reader bound.");
        byte[] frozen = resultBytes.ToArray();
        if (current != Selection || observed.Identity != expected || !MatchesBytes(frozen, expected.ResultSha256) ||
            expected.RunId != ExpectedSession.RunId || expected.Attempt == Guid.Empty ||
            string.IsNullOrWhiteSpace(expected.InvocationId) || expected.InvocationId.Length > 256 ||
            expected.InvocationId.Any(char.IsControl) ||
            expected.RequestedMode != RequestedMode || expected.Request != RequestPins ||
            !Sha(expected.PolicySha256) || !Sha(expected.ResultSha256) ||
            expected.ManifestSha256 is not null && !Sha(expected.ManifestSha256) ||
            observed.ReportedEffectiveMode is { } reported && reported != RequestedMode ||
            observed.IndependentReceiptPins.IsDefault || observed.IndependentReceiptPins.Length > 64 ||
            observed.IndependentReceiptPins.Any(pin => !Sha(pin)) ||
            observed.IndependentReceiptPins.Distinct(StringComparer.Ordinal).Count() != observed.IndependentReceiptPins.Length)
            throw new InvalidDataException("Policy attempt, invocation or producer pins differ from the frozen request.");

        // Only the existing diagnostic readers can construct a meaningful
        // observation today. A new success schema requires a producer-owned reader.
        using JsonDocument document = System.Text.Json.JsonDocument.Parse(frozen,
            new System.Text.Json.JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false });
        StudioPolicyRefusal parsed = StudioPolicyRefusal.Read(document.RootElement, RequestPins.RequestSha256,
            RequestPins.ProducerImageSha256, RequestPins.ProducerSourceSnapshotSha256);
        if (parsed.SemanticProfile is { } profile && profile != RequestPins.SemanticProfile)
            throw new InvalidDataException("Policy refusal semantic profile differs from the frozen request.");
        if (observed is not { Decision: "Refused", ReportedEffectiveMode: null,
                Identity.ManifestSha256: null, Refusal: { } refusal, Pair: null } ||
            observed.IndependentReceiptPins.Length != 0 ||
            !parsed.SameRefusal(refusal) || parsed.Attempt is null || parsed.SemanticProfile is null &&
                !document.RootElement.GetProperty("refusal").GetProperty("semanticProfile").ValueEquals(RequestPins.SemanticProfile) ||
            refusal.RequestedMode != RequestedMode || refusal.RequestSha256 != RequestPins.RequestSha256 ||
            refusal.SnapshotSha256 != RequestPins.SnapshotSha256 || refusal.Attempt != expected.Attempt ||
            refusal.SessionSha256 != RequestPins.SessionBytesSha256 || refusal.PolicySha256 != expected.PolicySha256 ||
            !Sha(refusal.AttemptSha256))
            throw new InvalidDataException("Unsupported or unbound run policy observation.");
        Selection.OperationToken.ThrowIfCancellationRequested();
        return StudioRunPolicyRouteStatus.PolicyPublicationUnavailable;
    }

    private static StudioFrozenRunRefusal? Validate(StudioCSharpHlsValidationMode? mode,
        StudioRunSelectionIdentity? selection, StudioRunPolicyCapabilityScope? scope,
        StudioRunPolicyCapabilityPins? runtime, StudioRunPolicyRequestPins? request,
        StudioRunCapturePins? capture, out StudioCSharpHlsRunPolicySession? expected)
    {
        expected = null;
        if (mode is null || !Enum.IsDefined(mode.Value)) return StudioFrozenRunRefusal.InvalidRequestedMode;
        if (selection is null || selection.OperationEpoch <= 0 || !selection.OperationToken.CanBeCanceled ||
            !CSharpHlsRunPolicyCapability.Text(selection.ProjectId) ||
            !CSharpHlsRunPolicyCapability.Text(selection.ProjectNodeId) ||
            !CSharpHlsRunPolicyCapability.Text(selection.TargetFramework) ||
            !CSharpHlsRunPolicyCapability.Text(selection.Configuration) ||
            !CSharpHlsRunPolicyCapability.Text(selection.SemanticRoot) ||
            !CSharpHlsRunPolicyCapability.Text(selection.SemanticSignature) ||
            !CSharpHlsRunPolicyCapability.Text(selection.IntentId))
            return StudioFrozenRunRefusal.InvalidSelection;
        if (selection.OperationToken.IsCancellationRequested) return StudioFrozenRunRefusal.OperationCancelled;
        if (!CSharpHlsRunPolicyCapability.ValidScope(scope) || scope!.Mode != mode.Value)
            return StudioFrozenRunRefusal.InvalidScope;
        if (scope.PolicySchema != CSharpHlsRunPolicyReader.Schema)
            return StudioFrozenRunRefusal.UnsupportedPolicySchema;
        if (!CSharpHlsRunPolicyCapability.ValidPins(runtime)) return StudioFrozenRunRefusal.InvalidRuntimePins;
        if (!CSharpHlsRunPolicyCompatibility.TryGetExpectedSession(mode.Value, request, out expected))
            return StudioFrozenRunRefusal.InvalidRequestPins;
        if (request!.SemanticProfile != scope.SemanticProfile ||
            request.ProducerImageSha256 != runtime!.ProducerImageSha256 ||
            request.ProducerSourceSnapshotSha256 != runtime.ProducerSourceSnapshotSha256)
            return StudioFrozenRunRefusal.InconsistentPins;
        if (capture is null || !CSharpHlsRunPolicyCapability.Text(capture.RequestSchema) ||
            !CSharpHlsRunPolicyCompatibility.IsLowerSha256(capture.CaptureSha256) ||
            !CSharpHlsRunPolicyCompatibility.IsLowerSha256(capture.SemanticContextSha256) ||
            !CSharpHlsRunPolicyCompatibility.IsLowerSha256(capture.FirtoolRuntimeIdentitySha256) ||
            (capture.ProjectCaptureReceiptSha256 is not null &&
                !CSharpHlsRunPolicyCompatibility.IsLowerSha256(capture.ProjectCaptureReceiptSha256)) ||
            (capture.GeneratorRouteReceiptSha256 is not null &&
                !CSharpHlsRunPolicyCompatibility.IsLowerSha256(capture.GeneratorRouteReceiptSha256)))
            return StudioFrozenRunRefusal.InvalidCapturePins;
        return null;
    }

    private static bool MatchesBytes(ReadOnlySpan<byte> bytes, string sha) =>
        bytes.Length is > 0 and <= StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes &&
        Convert.ToHexStringLower(SHA256.HashData(bytes)) == sha;
}

/// <summary>Caller-owned independent expectations only. No wire contract or admission authority.</summary>
public sealed record StudioRunPolicyPublicationPins(string RunId, StudioCSharpHlsValidationMode RequestedMode,
    StudioCSharpHlsValidationMode AppliedMode, string ManifestSha256, string SessionArtifactId,
    string ResultArtifactId, string ResultBytesSha256);

// Local adapter input, never serialized as a replacement Core wire contract.
public sealed record StudioPolicyAttemptIdentity(StudioRunPolicyRequestPins Request,
    string InvocationId, string RunId, Guid Attempt, StudioCSharpHlsValidationMode RequestedMode,
    string PolicySha256, string ResultSha256, string? ManifestSha256);

public sealed record StudioPolicyAttemptObservation(StudioPolicyAttemptIdentity Identity,
    string Decision, StudioCSharpHlsValidationMode? ReportedEffectiveMode,
    StudioPolicyRefusal? Refusal, StudioRunPolicyPair? Pair,
    System.Collections.Immutable.ImmutableArray<string> IndependentReceiptPins);
