using System.Security.Cryptography;

namespace CircuitWeave.Studio.Integration;

// Wire vocabulary from Core ADR-0023, not a local semantic policy resolver.
public enum StudioCSharpHlsValidationMode { Prototype, Engineering, Qualification }
public enum StudioRunPolicyRouteStatus { LegacyStrictRouteSupported, PolicyPublicationUnavailable, InvalidRequestedMode }
public enum StudioRunPolicyPairRefusal { InvalidRequestedMode, SessionRefused, SessionIdentityMismatch, ResultRefused }
public enum StudioRunPolicyReason { RequiredInput, Semantic, Integrity, Schema, Isolation, Provenance, Qualification }
public enum StudioRunPolicyCheckOutcome { Passed, Warning, Refused, NotRun }
public enum StudioRunPolicyStageOutcome { NotRun, Passed, Refused, Failed, Cancelled, Timeout }

public sealed class StudioRunPolicyRouteRefusedException(StudioRunPolicyRouteStatus status)
    : InvalidOperationException("Explicit C# HLS policy route refused: " + status + ". No fallback.")
{
    public StudioRunPolicyRouteStatus Status { get; } = status;
}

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
            throw new StudioRunPolicyRouteRefusedException(status);
    }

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
        StudioCSharpHlsRunPolicySession session;
        try { session = CSharpHlsRunPolicyReader.ReadSession(sessionBytes, requestedMode.ToString()); }
        catch (InvalidDataException)
        { refusal = StudioRunPolicyPairRefusal.SessionRefused; return false; }
        if (session != expectedSession)
        { refusal = StudioRunPolicyPairRefusal.SessionIdentityMismatch; return false; }
        try
        {
            StudioCSharpHlsRunPolicyResult result = CSharpHlsRunPolicyReader.ReadResult(
                resultBytes, session, requestedMode.ToString());
            // The closed reader already checked exact names (not numeric or
            // case-folded enums), mode echo, disposition and array bounds.
            pair = new(session, requestedMode, Enum.Parse<StudioCSharpHlsValidationMode>(result.EffectiveMode),
                Convert.ToHexStringLower(SHA256.HashData(sessionBytes)),
                Convert.ToHexStringLower(SHA256.HashData(resultBytes)),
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
