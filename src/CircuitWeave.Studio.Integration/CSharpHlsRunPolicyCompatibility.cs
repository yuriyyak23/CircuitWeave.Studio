using System.Security.Cryptography;

namespace CircuitWeave.Studio.Integration;

// Wire vocabulary from Core ADR-0023, not a local semantic policy resolver.
public enum StudioCSharpHlsValidationMode { Prototype, Engineering, Qualification }
public enum StudioRunPolicyRouteStatus { LegacyStrictRouteSupported, PolicyPublicationUnavailable, InvalidRequestedMode }
public enum StudioRunPolicyPairRefusal { InvalidRequestedMode, SessionRefused, SessionIdentityMismatch, ResultRefused, InvalidExpectedPins, SessionBytesMismatch }
public enum StudioRunPolicyReason { RequiredInput, Semantic, Integrity, Schema, Isolation, Provenance, Qualification }
public enum StudioRunPolicyCheckOutcome { Passed, Warning, Refused, NotRun }
public enum StudioRunPolicyStageOutcome { NotRun, Passed, Refused, Failed, Cancelled, Timeout }

public sealed class StudioRunPolicyRouteRefusedException(StudioRunPolicyRouteStatus status,
    StudioCSharpHlsValidationMode? requested = null)
    : InvalidOperationException($"C# HLS · {requested} · {status} · " + (requested switch
    {
        StudioCSharpHlsValidationMode.Prototype => "Core lacks the execution-bound isolation receipt required for policy publication.",
        StudioCSharpHlsValidationMode.Engineering => "Core has no Engineering session/result publication route.",
        StudioCSharpHlsValidationMode.Qualification => "Core lacks a Qualification publication route and independent evidence.",
        _ => "No approved route for this validation mode."
    }))
{
    public StudioCSharpHlsValidationMode? RequestedMode { get; } = requested;
    public StudioRunPolicyRouteStatus Status { get; } = status;
}

/// <summary>Caller-owned frozen identity inputs for the existing proposed Core v1
/// sidecar reader. SHA-256 values are lowercase raw-byte digests (the producer
/// source snapshot pin uses Core's existing domain). Not an approval, capability,
/// wire envelope, or proof that the caller actually verified those bytes.</summary>
public sealed record StudioRunPolicyRequestPins(
    string RequestSha256, string SnapshotSha256, string ProducerImageSha256,
    string ProducerSourceSnapshotSha256, string SemanticProfile, string SessionBytesSha256);

public sealed record StudioRunPolicyCheck(string Id, StudioRunPolicyReason Reason, StudioRunPolicyCheckOutcome Outcome);
public sealed record StudioRunPolicyStage(string Id, StudioRunPolicyStageOutcome Outcome);

/// <summary>Validated sidecar pair only. Raw byte digests are observations, not
/// independent pins or evidence of binding to a manifest or accepted workspace.</summary>
public sealed class StudioRunPolicyPair
{
    internal StudioRunPolicyPair(StudioCSharpHlsRunPolicySession session,
        StudioCSharpHlsValidationMode requestedMode, StudioCSharpHlsValidationMode effectiveMode,
        string sessionBytesSha256, string resultBytesSha256,
        IReadOnlyList<StudioRunPolicyCheck> checks, IReadOnlyList<StudioRunPolicyStage> stages)
    {
        Session = session;
        RequestedMode = requestedMode;
        EffectiveMode = effectiveMode;
        SessionBytesSha256 = sessionBytesSha256;
        ResultBytesSha256 = resultBytesSha256;
        Checks = checks;
        Stages = stages;
    }

    public StudioCSharpHlsRunPolicySession Session { get; }
    public StudioCSharpHlsValidationMode RequestedMode { get; }
    public StudioCSharpHlsValidationMode EffectiveMode { get; }
    public string SessionBytesSha256 { get; }
    public string ResultBytesSha256 { get; }
    public IReadOnlyList<StudioRunPolicyCheck> Checks { get; }
    public IReadOnlyList<StudioRunPolicyStage> Stages { get; }
    public string SchemaVersion => CSharpHlsRunPolicyReader.Schema;
    public string Disposition => "CandidateOnly";
}

/// <summary>Consumer-first ADR-0023 boundary. The current Core production route
/// refuses all policy options (CWHLS2010) until atomic publication binding exists.
/// Neither a valid fixture nor a local profile enables that route.</summary>
public static class CSharpHlsRunPolicyCompatibility
{
    // Null means the existing strict command, not Qualification and not a
    // default Prototype. Explicit new-mode requests must never reach legacy.
    public static StudioRunPolicyRouteStatus AssessRoute(StudioCSharpHlsValidationMode? requestedMode) =>
        requestedMode is null ? StudioRunPolicyRouteStatus.LegacyStrictRouteSupported :
        !Enum.IsDefined(requestedMode.Value) ? StudioRunPolicyRouteStatus.InvalidRequestedMode :
        StudioRunPolicyRouteStatus.PolicyPublicationUnavailable;

    public static void RequireAvailableRoute(StudioCSharpHlsValidationMode? requestedMode)
    {
        StudioRunPolicyRouteStatus status = AssessRoute(requestedMode);
        if (status != StudioRunPolicyRouteStatus.LegacyStrictRouteSupported)
            throw new StudioRunPolicyRouteRefusedException(status, requestedMode);
    }

    /// <summary>Read-only projection of the proposed Core v1 request-bound pair.
    /// The caller must compute pins independently from its frozen inputs, not
    /// from returned sidecars. The session byte pin is an additional local check,
    /// not a new wire field. Success is diagnostic only: no capability, run grant,
    /// artifact/manifest/receipt binding, publication or qualification is implied.
    /// RequireAvailableRoute remains the unconditional production refusal.</summary>
    public static bool TryReadRequestBoundPair(ReadOnlySpan<byte> sessionBytes, ReadOnlySpan<byte> resultBytes,
        StudioCSharpHlsValidationMode requestedMode, StudioRunPolicyRequestPins? pins,
        out StudioRunPolicyPair? pair, out StudioRunPolicyPairRefusal? refusal)
    {
        pair = null;
        refusal = null;
        if (!Enum.IsDefined(requestedMode))
        { refusal = StudioRunPolicyPairRefusal.InvalidRequestedMode; return false; }
        if (!TryGetExpectedSession(requestedMode, pins, out StudioCSharpHlsRunPolicySession? expectedSession))
        { refusal = StudioRunPolicyPairRefusal.InvalidExpectedPins; return false; }
        if (!TryReadPair(sessionBytes, resultBytes, requestedMode, expectedSession!,
                out StudioRunPolicyPair? observed, out refusal))
            return false;

        if (observed!.SessionBytesSha256 != pins!.SessionBytesSha256)
        { refusal = StudioRunPolicyPairRefusal.SessionBytesMismatch; return false; }
        pair = observed;
        return true;
    }

    // Shared local identity construction; never a policy session writer or an approval.
    internal static bool TryGetExpectedSession(StudioCSharpHlsValidationMode requestedMode,
        StudioRunPolicyRequestPins? pins, out StudioCSharpHlsRunPolicySession? expected)
    {
        expected = null;
        if (!Enum.IsDefined(requestedMode) ||
            pins is null || !IsLowerSha256(pins.RequestSha256) || !IsLowerSha256(pins.SnapshotSha256) ||
            !IsLowerSha256(pins.ProducerImageSha256) || !IsLowerSha256(pins.ProducerSourceSnapshotSha256) ||
            !IsLowerSha256(pins.SessionBytesSha256) ||
            string.IsNullOrEmpty(pins.SemanticProfile) || pins.SemanticProfile.Length > 256 ||
            pins.SemanticProfile != pins.SemanticProfile.Trim())
            return false;

        // Mirrors the existing draft Core v1 identity conventions.
        expected = new("csharp-hls-produce-v1-" + pins.RequestSha256, requestedMode.ToString(),
            pins.SnapshotSha256, "csharp-hls-produce-v1:" + pins.ProducerImageSha256 + ":" +
            pins.ProducerSourceSnapshotSha256, pins.SemanticProfile);
        return true;
    }

    internal static bool IsLowerSha256(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>Use the existing bounded reader; caller supplies independent
    /// frozen expected session identity, never derive it from the result.
    /// No launch, publication admission, or qualification follows this return.</summary>
    public static bool TryReadPair(ReadOnlySpan<byte> sessionBytes, ReadOnlySpan<byte> resultBytes,
        StudioCSharpHlsValidationMode requestedMode, StudioCSharpHlsRunPolicySession expectedSession,
        out StudioRunPolicyPair? pair, out StudioRunPolicyPairRefusal? refusal)
    {
        pair = null;
        refusal = null;
        if (!Enum.IsDefined(requestedMode))
        { refusal = StudioRunPolicyPairRefusal.InvalidRequestedMode; return false; }
        if (sessionBytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes)
        { refusal = StudioRunPolicyPairRefusal.SessionRefused; return false; }
        // Parse and hash the same private bounded bytes, not a second read of
        // caller-owned backing storage. This is not a filesystem read-at-use proof.
        byte[] frozenSession = sessionBytes.ToArray();
        StudioCSharpHlsRunPolicySession session;
        try { session = CSharpHlsRunPolicyReader.ReadSession(frozenSession, requestedMode.ToString()); }
        catch (InvalidDataException)
        { refusal = StudioRunPolicyPairRefusal.SessionRefused; return false; }
        if (session != expectedSession)
        { refusal = StudioRunPolicyPairRefusal.SessionIdentityMismatch; return false; }
        if (resultBytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes)
        { refusal = StudioRunPolicyPairRefusal.ResultRefused; return false; }
        byte[] frozenResult = resultBytes.ToArray();
        try
        {
            StudioCSharpHlsRunPolicyResult result = CSharpHlsRunPolicyReader.ReadResult(
                frozenResult, session, requestedMode.ToString());
            // The closed reader already checked exact names (not numeric or
            // case-folded enums), mode echo, disposition and array bounds.
            pair = new(session, requestedMode, Enum.Parse<StudioCSharpHlsValidationMode>(result.EffectiveMode),
                Convert.ToHexStringLower(SHA256.HashData(frozenSession)),
                Convert.ToHexStringLower(SHA256.HashData(frozenResult)),
                Array.AsReadOnly(result.Checks.Select(x => new StudioRunPolicyCheck(x.Id,
                    Enum.Parse<StudioRunPolicyReason>(x.Reason), Enum.Parse<StudioRunPolicyCheckOutcome>(x.Outcome))).ToArray()),
                Array.AsReadOnly(result.StageResults.Select(x => new StudioRunPolicyStage(x.Id,
                    Enum.Parse<StudioRunPolicyStageOutcome>(x.Outcome))).ToArray()));
            return true;
        }
        catch (InvalidDataException)
        { refusal = StudioRunPolicyPairRefusal.ResultRefused; return false; }
    }
}
