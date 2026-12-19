using System.Text.Json;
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
    : InvalidOperationException($"CWHLS2010 · local preflight · requestedMode={requested} · effectiveMode=null · publication NotRun · verification NotRun · {status} · " + (requested switch
    {
        StudioCSharpHlsValidationMode.Prototype => "Core lacks the execution-bound isolation receipt required for policy publication.",
        StudioCSharpHlsValidationMode.Engineering => "Core has no Engineering session/result publication route.",
        StudioCSharpHlsValidationMode.Qualification => "Core lacks a Qualification publication route and independent evidence.",
        _ => "No approved route for this validation mode."
    }))
{
    public StudioCSharpHlsValidationMode? RequestedMode { get; } = requested;
    public StudioRunPolicyRouteStatus Status { get; } = status;
    public StudioCSharpHlsValidationMode? EffectiveMode => null;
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
        ReportedMode = effectiveMode;
        SessionBytesSha256 = sessionBytesSha256;
        ResultBytesSha256 = resultBytesSha256;
        Checks = checks;
        Stages = stages;
    }

    public StudioCSharpHlsRunPolicySession Session { get; }
    public StudioCSharpHlsValidationMode RequestedMode { get; }
    // v1 echoes a mode even without an invocation. Keep that echo available
    // for consistency checks without treating it as an applied mode.
    public StudioCSharpHlsValidationMode ReportedMode { get; }
    public StudioCSharpHlsValidationMode? EffectiveMode => null;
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
    // Populate only when an explicit production publication route is connected.
    public static IReadOnlyList<StudioCSharpHlsValidationMode> ConnectedExplicitModes { get; } =
        Array.AsReadOnly(Array.Empty<StudioCSharpHlsValidationMode>());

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

/// <summary>Core stderr observation only. Session and selection are reported, never an execution grant.</summary>
public sealed record StudioPolicyRefusal(StudioCSharpHlsValidationMode RequestedMode, string ReasonCode,
    string RequestSha256, string SnapshotSha256, Guid? Attempt, string? SessionSha256, string? AttemptSha256)
{
    public StudioCSharpHlsValidationMode? EffectiveMode => null;
    public string? PolicySha256 { get; private init; }

    // Core RefuseUnestablishedPolicyAsync. A preflight explanation alone is never a producer receipt.
    public static string PublicationBlocker(StudioCSharpHlsValidationMode mode) => mode switch
    {
        StudioCSharpHlsValidationMode.Prototype => "ExecutionIsolationReceiptUnavailable",
        StudioCSharpHlsValidationMode.Engineering => "SessionLockUnavailable",
        StudioCSharpHlsValidationMode.Qualification => "IndependentQualificationEvidenceUnavailable",
        _ => throw new InvalidDataException("Unknown policy mode.")
    };

    public static StudioPolicyRefusal Read(JsonElement envelope, string expectedRequest, string image, string source)
    {
        static void Fields(JsonElement value, params string[] names)
        {
            if (value.ValueKind != JsonValueKind.Object ||
                value.EnumerateObject().Count() != names.Length || names.Any(n => !value.TryGetProperty(n, out _)))
                throw new InvalidDataException("Unexpected policy refusal fields.");
        }
        static string Digest(JsonElement value, string name) =>
            value.GetProperty(name).GetString() is { Length: 64 } pin && pin.All(char.IsAsciiHexDigitLower)
                ? pin : throw new InvalidDataException("Invalid policy refusal digest.");

        if (envelope.ValueKind != JsonValueKind.Object || !envelope.TryGetProperty("schema", out var schema) ||
            schema.ValueKind != JsonValueKind.String ||
            schema.GetString() is not ("circuitweave.csharp-hls-policy-refusal/v1" or "circuitweave.csharp-hls-policy-refusal/v2"))
            throw new InvalidDataException("Unsupported policy refusal schema.");
        bool v2 = schema.ValueEquals("circuitweave.csharp-hls-policy-refusal/v2");
        if (v2) Fields(envelope, "schema", "attempt", "sessionSha256", "attemptSha256", "selection", "refusal");
        var refusal = v2 ? envelope.GetProperty("refusal") : envelope;
        Fields(refusal, "schema", "status", "code", "requestedMode", "effectiveMode", "reasonCode",
            "runId", "requestSha256", "snapshotSha256", "producerId", "semanticProfile", "policySha256",
            "checks", "publication", "verification");
        string request = Digest(refusal, "requestSha256"), snapshot = Digest(refusal, "snapshotSha256");
        string policy = Digest(refusal, "policySha256");
        if (!refusal.GetProperty("schema").ValueEquals("circuitweave.csharp-hls-policy-refusal/v1") ||
            !refusal.GetProperty("status").ValueEquals("Refused") || !refusal.GetProperty("code").ValueEquals("CWHLS2010") ||
            refusal.GetProperty("effectiveMode").ValueKind != JsonValueKind.Null ||
            !refusal.GetProperty("publication").ValueEquals("NotRun") || !refusal.GetProperty("verification").ValueEquals("NotRun") ||
            !string.Equals(request, expectedRequest, StringComparison.OrdinalIgnoreCase) ||
            !refusal.GetProperty("runId").ValueEquals("csharp-hls-produce-v1-" + request) ||
            !refusal.GetProperty("producerId").ValueEquals($"csharp-hls-produce-v1:{image.ToLowerInvariant()}:{source.ToLowerInvariant()}") ||
            refusal.GetProperty("semanticProfile").GetString() is not { Length: > 0 and <= 128 })
            throw new InvalidDataException("Policy refusal differs from the producer or request.");
        var mode = refusal.GetProperty("requestedMode").GetString() switch
        {
            "Prototype" => StudioCSharpHlsValidationMode.Prototype,
            "Engineering" => StudioCSharpHlsValidationMode.Engineering,
            "Qualification" => StudioCSharpHlsValidationMode.Qualification,
            _ => throw new InvalidDataException("Unknown refused mode.")
        };
        string reason = PublicationBlocker(mode);
        if (!refusal.GetProperty("reasonCode").ValueEquals(reason))
            throw new InvalidDataException("Unexpected policy refusal reason.");
        var checks = refusal.GetProperty("checks");
        var rows = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["byte-identity"] = "Integrity", ["compile-inputs"] = "RequiredInput",
            ["hwir-legality"] = "Semantic", ["isolation"] = "Isolation",
            ["request-sha256"] = "Integrity", ["root-ownership"] = "Semantic"
        };
        if (mode != StudioCSharpHlsValidationMode.Prototype) rows.Add("engineering-session-lock", "Provenance");
        if (mode == StudioCSharpHlsValidationMode.Qualification) rows.Add("independent-qualification", "Qualification");
        if (checks.GetArrayLength() != rows.Count) throw new InvalidDataException("Incomplete policy checks.");
        int index = 0;
        foreach (var (id, category) in rows)
        {
            var row = checks[index++];
            Fields(row, "id", "reason", "outcome");
            if (!row.GetProperty("id").ValueEquals(id) || !row.GetProperty("reason").ValueEquals(category) ||
                !row.GetProperty("outcome").ValueEquals(id == "request-sha256" ? "Passed" : "NotRun"))
                throw new InvalidDataException("Unsupported policy check or evidence claim.");
        }
        if (!v2) return new(mode, reason, request, snapshot, null, null, null) { PolicySha256 = policy };
        string session = Digest(envelope, "sessionSha256"), pin = Digest(envelope, "attemptSha256");
        Guid attempt = envelope.GetProperty("attempt").GetGuid();
        var selection = envelope.GetProperty("selection");
        string[] keys = ["architecture", "unit", "temporalUnit", "operatorBudget", "maximumEdges", "maximumII",
            "resume", "resumeSchedule", "forwarding", "packedState", "prototypeProfile", "prototypeRun",
            "schedule", "format", "terminal"];
        Fields(selection, keys);
        if (attempt == Guid.Empty || string.IsNullOrWhiteSpace(selection.GetProperty("architecture").GetString()) ||
            !selection.EnumerateObject().Select(p => p.Name).SequenceEqual(keys) ||
            selection.EnumerateObject().Any(p => p.Value.ValueKind != JsonValueKind.Null &&
                (p.Value.ValueKind != JsonValueKind.String || p.Value.GetString()!.Length > 32768)))
            throw new InvalidDataException("Invalid policy attempt selection.");
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-policy-attempt/v1", attempt, sessionSha256 = session,
            policySha256 = policy, requestSha256 = request, snapshotSha256 = snapshot, selection
        });
        if (Convert.ToHexStringLower(SHA256.HashData(canonical)) != pin)
            throw new InvalidDataException("Policy attempt digest mismatch.");
        return new(mode, reason, request, snapshot, attempt, session, pin) { PolicySha256 = policy };
    }
}
