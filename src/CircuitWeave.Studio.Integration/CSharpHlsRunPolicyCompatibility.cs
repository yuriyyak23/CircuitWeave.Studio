using System.Text.Json;
using System.Security.Cryptography;
using System.Collections.ObjectModel;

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

/// <summary>Independently supplied pins for the Core applied-run/v1 envelope.</summary>
public sealed record StudioAppliedRunPinsV1(string RunId, string ProducerId, string SemanticProfile,
    StudioCSharpHlsValidationMode Mode, string RequestSha256, string SnapshotSha256,
    string SessionSha256, string IsolationReceiptSha256, string CompilationSha256,
    string InventorySha256, string DesignSetSha256, string? SessionLockSha256,
    string? IndependentDecisionSha256, string PolicySha256, string ResultSha256);

public sealed record StudioAppliedRunV1(string RunId, string ProducerId, string SemanticProfile,
    StudioCSharpHlsValidationMode Mode, string RequestSha256, string SnapshotSha256,
    string SessionSha256, string PolicySha256, string IsolationReceiptSha256,
    string ResultSha256, string CompilationSha256, string InventorySha256,
    string DesignSetSha256, string? SessionLockSha256, string? IndependentDecisionSha256);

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
    /// <summary>Reads the proposed six-document v2 publication against pins supplied by a trusted host.</summary>
    public static bool TryReadAppliedRunV2(StudioAppliedRunV2Documents documents, string admittedWorkspaceManifestSha256,
        StudioAppliedRunV2ExpectedContext expected, CancellationToken cancellationToken,
        out StudioAppliedRunV2? appliedRun) =>
        CSharpHlsAppliedRunV2Reader.TryRead(documents, admittedWorkspaceManifestSha256,
            expected, cancellationToken, out appliedRun);

    /// <summary>Reads the exact applied-run artifact selected by an independently verified inventory.
    /// A matching artifact pin still requires separate publication and authority admission.</summary>
    public static bool TryReadAppliedRunV1(ReadOnlySpan<byte> bytes, string expectedArtifactSha256,
        ReadOnlySpan<byte> sessionBytes, ReadOnlySpan<byte> resultBytes, StudioRunPolicyRequestPins requestPins,
        StudioAppliedRunPinsV1 pins, out StudioAppliedRunV1? appliedRun)
    {
        appliedRun = null;
        if (bytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes || !IsLowerSha256(expectedArtifactSha256))
            return false;
        byte[] owned = bytes.ToArray();
        return Convert.ToHexStringLower(SHA256.HashData(owned)) == expectedArtifactSha256 &&
            TryReadAppliedRunV1(owned, sessionBytes, resultBytes, requestPins, pins, out appliedRun);
    }

    /// <summary>Reads Core applied-run/v1 against separately pinned inputs. A successful read
    /// is an observation only and does not enable explicit routes.</summary>
    public static bool TryReadAppliedRunV1(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> sessionBytes,
        ReadOnlySpan<byte> resultBytes, StudioRunPolicyRequestPins requestPins, StudioAppliedRunPinsV1 pins,
        out StudioAppliedRunV1? appliedRun)
    {
        appliedRun = null;
        ArgumentNullException.ThrowIfNull(pins);
        if (bytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes ||
            sessionBytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes ||
            resultBytes.Length is < 1 or > CSharpHlsRunPolicyReader.MaximumBytes ||
            !TryGetExpectedSession(pins.Mode, requestPins, out StudioCSharpHlsRunPolicySession? expected) ||
            expected is null || requestPins.RequestSha256 != pins.RequestSha256 ||
            expected.SnapshotSha256 != pins.SnapshotSha256 || expected.RunId != pins.RunId ||
            expected.ProducerId != pins.ProducerId || expected.SemanticProfile != pins.SemanticProfile ||
            requestPins.SessionBytesSha256 != pins.SessionSha256)
            return false;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes.ToArray(),
                new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            string[] fields = ["schema", "runId", "producerId", "semanticProfile", "requestedMode", "effectiveMode",
                "requestSha256", "snapshotSha256", "sessionSha256", "policySha256", "isolationReceiptSha256",
                "resultSha256", "compilationSha256", "inventorySha256", "designSetSha256", "sessionLockSha256",
                "independentDecisionSha256"];
            if (root.ValueKind != JsonValueKind.Object ||
                !root.EnumerateObject().Select(property => property.Name).SequenceEqual(fields) ||
                root.GetProperty("schema").GetString() != "circuitweave.csharp-hls-applied-run/v1")
                return false;
            string mode = pins.Mode.ToString();
            bool Pin(string name, string expected) => root.GetProperty(name).GetString() == expected &&
                CSharpHlsRunPolicyCompatibility.IsLowerSha256(expected);
            bool OptionalPin(string name, string? expected, bool required)
            {
                JsonElement value = root.GetProperty(name);
                return expected is null ? !required && value.ValueKind == JsonValueKind.Null :
                    CSharpHlsRunPolicyCompatibility.IsLowerSha256(expected) && value.ValueKind == JsonValueKind.String &&
                    value.GetString() == expected;
            }
            if (root.GetProperty("runId").GetString() != pins.RunId ||
                root.GetProperty("producerId").GetString() != pins.ProducerId ||
                root.GetProperty("semanticProfile").GetString() != pins.SemanticProfile ||
                root.GetProperty("requestedMode").GetString() != mode || root.GetProperty("effectiveMode").GetString() != mode ||
                !Pin("requestSha256", pins.RequestSha256) || !Pin("snapshotSha256", pins.SnapshotSha256) ||
                !Pin("sessionSha256", pins.SessionSha256) || !Pin("policySha256", pins.PolicySha256) ||
                !Pin("isolationReceiptSha256", pins.IsolationReceiptSha256) || !Pin("resultSha256", pins.ResultSha256) ||
                !Pin("compilationSha256", pins.CompilationSha256) || !Pin("inventorySha256", pins.InventorySha256) ||
                !Pin("designSetSha256", pins.DesignSetSha256) ||
                !OptionalPin("sessionLockSha256", pins.SessionLockSha256, pins.Mode != StudioCSharpHlsValidationMode.Prototype) ||
                !OptionalPin("independentDecisionSha256", pins.IndependentDecisionSha256, pins.Mode == StudioCSharpHlsValidationMode.Qualification))
                return false;
            if (!TryReadRequestBoundPair(sessionBytes, resultBytes, pins.Mode, requestPins, out StudioRunPolicyPair? pair, out _) ||
                pair is null || pair.ResultBytesSha256 != pins.ResultSha256 ||
                pair.ReportedMode != pins.Mode || !MatchesAppliedDecision(pair, pins.PolicySha256))
                return false;
            appliedRun = new(pins.RunId, pins.ProducerId, pins.SemanticProfile, pins.Mode, pins.RequestSha256,
                pins.SnapshotSha256, pins.SessionSha256, pins.PolicySha256, pins.IsolationReceiptSha256,
                pins.ResultSha256, pins.CompilationSha256, pins.InventorySha256, pins.DesignSetSha256,
                pins.SessionLockSha256, pins.IndependentDecisionSha256);
            return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static bool MatchesAppliedDecision(StudioRunPolicyPair pair, string expectedPolicySha256)
    {
        string[] required = ["compile-inputs", "byte-identity", "isolation", "root-ownership", "hwir-legality"];
        if (pair.RequestedMode != StudioCSharpHlsValidationMode.Prototype)
            required = [.. required, "engineering-session-lock"];
        if (pair.RequestedMode == StudioCSharpHlsValidationMode.Qualification)
            required = [.. required, "independent-qualification"];
        if (!required.All(id => pair.Checks.Any(check => check.Id == id && check.Outcome == StudioRunPolicyCheckOutcome.Passed)) ||
            !pair.Checks.Select(check => check.Id).SequenceEqual(pair.Checks.Select(check => check.Id).Order(StringComparer.Ordinal)) ||
            pair.Checks.Any(check => check.Outcome != StudioRunPolicyCheckOutcome.Passed &&
                !(pair.RequestedMode == StudioCSharpHlsValidationMode.Prototype &&
                  check.Outcome == StudioRunPolicyCheckOutcome.Warning &&
                  check.Reason is StudioRunPolicyReason.Provenance or StudioRunPolicyReason.Qualification)) ||
            !pair.Stages.Any(stage => stage is { Id: "Hwir", Outcome: StudioRunPolicyStageOutcome.Passed }) ||
            pair.Stages.Any(stage => stage.Outcome is not (StudioRunPolicyStageOutcome.Passed or StudioRunPolicyStageOutcome.NotRun)))
            return false;

        StudioCSharpHlsRunPolicySession session = pair.Session;
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-policy-decision/v1",
            mode = pair.RequestedMode.ToString(),
            session.RunId,
            session.SnapshotSha256,
            session.ProducerId,
            session.SemanticProfile,
            required = required.Order(StringComparer.Ordinal).ToArray(),
            checks = pair.Checks.Select(check => new { check.Id, reason = check.Reason.ToString(), outcome = check.Outcome.ToString() }).ToArray()
        });
        return canonical.Length <= CSharpHlsRunPolicyReader.MaximumBytes &&
            Convert.ToHexStringLower(SHA256.HashData(canonical)) == expectedPolicySha256;
    }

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

        // Core TryResolveBound requires registered check identities and reasons.
        // This verifies the wire vocabulary only. It never evaluates permission.
        static string? ExpectedReason(string id) => id switch
        {
            "compile-inputs" => "RequiredInput",
            "byte-identity" or "request-sha256" => "Integrity",
            "isolation" or "process-isolation" => "Isolation",
            "typed-semantics" or "root-ownership" or "hwir-legality" => "Semantic",
            "engineering-session-lock" or "independent-provenance" => "Provenance",
            "independent-qualification" or "qualification" => "Qualification",
            _ => null
        };
        if (observed!.Checks.Any(check => ExpectedReason(check.Id) != check.Reason.ToString()))
        { refusal = StudioRunPolicyPairRefusal.ResultRefused; return false; }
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
    public string? ResultSha256 { get; private init; }
    public string? SemanticProfile { get; private init; }
    public IReadOnlyList<string> MissingAuthorities { get; private init; } = [];
    public string RunId => "csharp-hls-produce-v1-" + RequestSha256;
    public string? PublicationSha256 => null;
    public IReadOnlyList<StudioRunPolicyCheck> Checks { get; private init; } = [];
    public IReadOnlyList<StudioRunPolicyStage> Stages { get; private init; } = [];
    public string PublicationOutcome => "NotRun";
    public string VerificationOutcome => "NotRun";
    // Both refusal-v1 and refusal-v3 are emitted only by the policy gate that
    // returns before any compilation stage. This is a reader projection and is
    // intentionally absent from the exact refusal wire documents.
    public string CompilationOutcome => "NotRun";

    internal bool SameRefusal(StudioPolicyRefusal other) =>
        MissingAuthorities.SequenceEqual(other.MissingAuthorities, StringComparer.Ordinal) &&
        Checks.SequenceEqual(other.Checks) && Stages.SequenceEqual(other.Stages) &&
        this == (other with { MissingAuthorities = MissingAuthorities, Checks = Checks, Stages = Stages });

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

        if (envelope.ValueKind == JsonValueKind.Object && envelope.TryGetProperty("schema", out JsonElement v3Schema) &&
            v3Schema.ValueEquals("circuitweave.csharp-hls-policy-refusal/v3"))
            return ReadV3(envelope, expectedRequest, image, source);
        if (envelope.ValueKind != JsonValueKind.Object || !envelope.TryGetProperty("schema", out JsonElement schema) ||
            schema.ValueKind != JsonValueKind.String ||
            schema.GetString() is not ("circuitweave.csharp-hls-policy-refusal/v1" or "circuitweave.csharp-hls-policy-refusal/v2"))
            throw new InvalidDataException("Unsupported policy refusal schema.");
        bool v2 = schema.ValueEquals("circuitweave.csharp-hls-policy-refusal/v2");
        if (v2) Fields(envelope, "schema", "attempt", "sessionSha256", "attemptSha256", "selection", "refusal");
        JsonElement refusal = v2 ? envelope.GetProperty("refusal") : envelope;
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
            refusal.GetProperty("semanticProfile").GetString() is not { Length: > 0 and <= 256 } profile ||
            profile != profile.Trim())
            throw new InvalidDataException("Policy refusal differs from the producer or request.");
        StudioCSharpHlsValidationMode mode = refusal.GetProperty("requestedMode").GetString() switch
        {
            "Prototype" => StudioCSharpHlsValidationMode.Prototype,
            "Engineering" => StudioCSharpHlsValidationMode.Engineering,
            "Qualification" => StudioCSharpHlsValidationMode.Qualification,
            _ => throw new InvalidDataException("Unknown refused mode.")
        };
        string reason = PublicationBlocker(mode);
        if (!refusal.GetProperty("reasonCode").ValueEquals(reason))
            throw new InvalidDataException("Unexpected policy refusal reason.");
        JsonElement checks = refusal.GetProperty("checks");
        SortedDictionary<string, string> rows = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["byte-identity"] = "Integrity", ["compile-inputs"] = "RequiredInput",
            ["hwir-legality"] = "Semantic", ["isolation"] = "Isolation",
            ["request-sha256"] = "Integrity", ["root-ownership"] = "Semantic"
        };
        if (mode != StudioCSharpHlsValidationMode.Prototype) rows.Add("engineering-session-lock", "Provenance");
        if (mode == StudioCSharpHlsValidationMode.Qualification) rows.Add("independent-qualification", "Qualification");
        if (checks.GetArrayLength() != rows.Count) throw new InvalidDataException("Incomplete policy checks.");
        int index = 0;
        foreach ((string? id, string? category) in rows)
        {
            JsonElement row = checks[index++];
            Fields(row, "id", "reason", "outcome");
            if (!row.GetProperty("id").ValueEquals(id) || !row.GetProperty("reason").ValueEquals(category) ||
                !row.GetProperty("outcome").ValueEquals(id == "request-sha256" ? "Passed" : "NotRun"))
                throw new InvalidDataException("Unsupported policy check or evidence claim.");
        }
        // v1/v2 carry only the digest. Reconstruct Core's canonical wire
        // representation from validated fields, without evaluating policy.
        RequireDecisionDigest(refusal, rows.Keys.Where(id => id != "request-sha256"), policy);
        ReadOnlyCollection<StudioRunPolicyCheck> parsedChecks = Array.AsReadOnly(checks.EnumerateArray().Select(row => new StudioRunPolicyCheck(
            row.GetProperty("id").GetString()!,
            Enum.Parse<StudioRunPolicyReason>(row.GetProperty("reason").GetString()!),
            Enum.Parse<StudioRunPolicyCheckOutcome>(row.GetProperty("outcome").GetString()!))).ToArray());
        if (!v2) return new(mode, reason, request, snapshot, null, null, null) { PolicySha256 = policy, Checks = parsedChecks };
        string session = Digest(envelope, "sessionSha256"), pin = Digest(envelope, "attemptSha256");
        Guid attempt = envelope.GetProperty("attempt").GetGuid();
        JsonElement selection = envelope.GetProperty("selection");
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
        return new(mode, reason, request, snapshot, attempt, session, pin) { PolicySha256 = policy, Checks = parsedChecks };
    }

    private static void RequireDecisionDigest(JsonElement refusal, IEnumerable<string> required, string expected)
    {
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-policy-decision/v1",
            mode = refusal.GetProperty("requestedMode").GetString(),
            RunId = refusal.GetProperty("runId").GetString(),
            SnapshotSha256 = refusal.GetProperty("snapshotSha256").GetString(),
            ProducerId = refusal.GetProperty("producerId").GetString(),
            SemanticProfile = refusal.GetProperty("semanticProfile").GetString(),
            required = required.Order(StringComparer.Ordinal).ToArray(),
            checks = refusal.GetProperty("checks").EnumerateArray().Select(row => new
            {
                Id = row.GetProperty("id").GetString(),
                reason = row.GetProperty("reason").GetString(),
                outcome = row.GetProperty("outcome").GetString()
            }).OrderBy(row => row.Id, StringComparer.Ordinal).ToArray()
        });
        if (Convert.ToHexStringLower(SHA256.HashData(canonical)) != expected)
            throw new InvalidDataException("Policy digest differs from the canonical Core decision.");
    }

    private static StudioPolicyRefusal ReadV3(JsonElement e, string expectedRequest, string image, string source)
    {
        static void Fields(JsonElement v, params string[] names)
        {
            if (v.ValueKind != JsonValueKind.Object || v.EnumerateObject().Count() != names.Length ||
                names.Any(n => !v.TryGetProperty(n, out _)))
                throw new InvalidDataException("Unexpected policy v3 fields.");
        }
        static string Text(JsonElement v, string key) =>
            v.GetProperty(key).GetString() is { Length: > 0 and <= 256 } s && s == s.Trim()
                ? s : throw new InvalidDataException("Invalid policy v3 text.");
        static string Pin(JsonElement v, string key)
        {
            string s = Text(v, key);
            return CSharpHlsRunPolicyCompatibility.IsLowerSha256(s) ? s :
                throw new InvalidDataException("Invalid policy v3 digest.");
        }
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static byte[] Decode(JsonElement v, string key)
        {
            const int maximumBytes = CSharpHlsRunPolicyReader.MaximumBytes;
            string? encoded = v.GetProperty(key).GetString();
            if (encoded is null || encoded.Length < 4 || encoded.Length > 4 * ((maximumBytes + 2) / 3))
                throw new InvalidDataException("Policy canonical bytes exceed their bounds.");
            try
            {
                byte[] bytes = Convert.FromBase64String(encoded);
                if (bytes.Length is < 1 or > maximumBytes || Convert.ToBase64String(bytes) != encoded)
                    throw new InvalidDataException("Invalid policy canonical byte encoding.");
                return bytes;
            }
            catch (FormatException ex) { throw new InvalidDataException("Invalid policy canonical bytes.", ex); }
        }
        Fields(e, "schema", "status", "code", "requestedMode", "effectiveMode", "runId", "sessionSha256",
            "attempt", "attemptSha256", "requestSha256", "snapshotSha256", "producerId", "semanticProfile",
            "policySha256", "resultSha256", "canonicalResultBase64", "independentReceipts",
            "canonicalDecisionBase64", "decision", "reasonCode", "checks", "stageResults", "missingAuthorities",
            "selection", "publication", "verification", "publicationSha256", "manifestSha256", "receiptSha256");
        string request = Pin(e, "requestSha256"), snapshot = Pin(e, "snapshotSha256"),
            policy = Pin(e, "policySha256"), session = Pin(e, "sessionSha256"),
            attemptPin = Pin(e, "attemptSha256"), resultPin = Pin(e, "resultSha256");
        string profile = Text(e, "semanticProfile"), producer = Text(e, "producerId"), run = Text(e, "runId");
        StudioCSharpHlsValidationMode mode = Text(e, "requestedMode") switch
        {
            "Prototype" => StudioCSharpHlsValidationMode.Prototype,
            "Engineering" => StudioCSharpHlsValidationMode.Engineering,
            "Qualification" => StudioCSharpHlsValidationMode.Qualification,
            _ => throw new InvalidDataException("Unknown policy mode.")
        };
        Guid attempt = e.GetProperty("attempt").GetGuid();
        string reason = PublicationBlocker(mode);
        if (attempt == Guid.Empty || !string.Equals(request, expectedRequest, StringComparison.OrdinalIgnoreCase) ||
            run != "csharp-hls-produce-v1-" + request ||
            producer != $"csharp-hls-produce-v1:{image.ToLowerInvariant()}:{source.ToLowerInvariant()}" ||
            Text(e, "status") != "Refused" || Text(e, "decision") != "Refused" || Text(e, "code") != "CWHLS2010" ||
            Text(e, "reasonCode") != reason || Text(e, "publication") != "NotRun" || Text(e, "verification") != "NotRun" ||
            new[] { "effectiveMode", "publicationSha256", "manifestSha256", "receiptSha256" }
                .Any(key => e.GetProperty(key).ValueKind != JsonValueKind.Null) ||
            e.GetProperty("independentReceipts").GetArrayLength() != 0)
            throw new InvalidDataException("Unsupported policy v3 disposition or identity.");
        JsonElement selection = e.GetProperty("selection");
        string[] keys = ["architecture", "unit", "temporalUnit", "operatorBudget", "maximumEdges", "maximumII",
            "resume", "resumeSchedule", "forwarding", "packedState", "prototypeProfile", "prototypeRun",
            "schedule", "format", "terminal"];
        Fields(selection, keys);
        if (!selection.EnumerateObject().Select(p => p.Name).SequenceEqual(keys) ||
            string.IsNullOrWhiteSpace(selection.GetProperty("architecture").GetString()) ||
            selection.EnumerateObject().Any(p => p.Value.ValueKind != JsonValueKind.Null &&
                (p.Value.ValueKind != JsonValueKind.String || p.Value.GetString()!.Length > 32768)))
            throw new InvalidDataException("Invalid policy selection.");
        byte[] attemptBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-policy-attempt/v1", attempt, sessionSha256 = session,
            policySha256 = policy, requestSha256 = request, snapshotSha256 = snapshot, selection
        });
        if (Hash(attemptBytes) != attemptPin) throw new InvalidDataException("Policy attempt digest mismatch.");
        byte[] resultBytes = Decode(e, "canonicalResultBase64");
        if (Hash(resultBytes) != resultPin) throw new InvalidDataException("Policy result digest mismatch.");
        using JsonDocument result = JsonDocument.Parse(resultBytes, new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement r = result.RootElement;
        Fields(r, "schema", "attemptSha256", "policySha256", "status", "code", "reasonCode", "requestedMode",
            "effectiveMode", "publication", "verification", "manifestSha256");
        if (Text(r, "schema") != "circuitweave.csharp-hls-policy-result/v1" || Pin(r, "attemptSha256") != attemptPin ||
            Pin(r, "policySha256") != policy || Text(r, "status") != "Refused" || Text(r, "code") != "CWHLS2010" ||
            Text(r, "reasonCode") != reason || Text(r, "requestedMode") != mode.ToString() ||
            Text(r, "publication") != "NotRun" || Text(r, "verification") != "NotRun" ||
            r.GetProperty("effectiveMode").ValueKind != JsonValueKind.Null ||
            r.GetProperty("manifestSha256").ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("Policy result differs from refusal.");
        byte[] decisionBytes = Decode(e, "canonicalDecisionBase64");
        if (Hash(decisionBytes) != policy) throw new InvalidDataException("Policy decision digest mismatch.");
        using JsonDocument decision = JsonDocument.Parse(decisionBytes, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
        JsonElement d = decision.RootElement;
        Fields(d, "schema", "mode", "RunId", "SnapshotSha256", "ProducerId", "SemanticProfile", "required", "checks");
        if (Text(d, "schema") != "circuitweave.csharp-hls-policy-decision/v1" || Text(d, "mode") != mode.ToString() ||
            Text(d, "RunId") != run || Text(d, "SnapshotSha256") != snapshot ||
            Text(d, "ProducerId") != producer || Text(d, "SemanticProfile") != profile)
            throw new InvalidDataException("Policy decision differs from refusal.");
        string[] required = mode switch
        {
            StudioCSharpHlsValidationMode.Prototype => ["compile-inputs", "byte-identity", "isolation", "root-ownership", "hwir-legality"],
            StudioCSharpHlsValidationMode.Engineering => ["compile-inputs", "byte-identity", "isolation", "root-ownership", "hwir-legality", "engineering-session-lock"],
            _ => ["compile-inputs", "byte-identity", "isolation", "root-ownership", "hwir-legality", "engineering-session-lock", "independent-qualification"]
        };
        string?[] reportedRequired = d.GetProperty("required").EnumerateArray().Select(x => x.GetString()).ToArray();
        if (!reportedRequired.SequenceEqual(required.Order(StringComparer.Ordinal)))
            throw new InvalidDataException("Policy required checks differ from the wire contract.");
        JsonElement canonicalChecks = d.GetProperty("checks");
        JsonElement wireChecks = e.GetProperty("checks");
        if (canonicalChecks.ValueKind != JsonValueKind.Array || wireChecks.ValueKind != JsonValueKind.Array ||
            canonicalChecks.GetArrayLength() > 128 || wireChecks.GetArrayLength() > 128 ||
            canonicalChecks.GetArrayLength() != wireChecks.GetArrayLength())
            throw new InvalidDataException("Policy check arrays differ.");
        for (int i = 0; i < wireChecks.GetArrayLength(); i++)
        {
            JsonElement a = canonicalChecks[i]; JsonElement b = wireChecks[i];
            Fields(a, "Id", "reason", "outcome");
            Fields(b, "id", "reason", "outcome");
            if (Text(a, "Id") != Text(b, "id") || Text(a, "reason") != Text(b, "reason") ||
                Text(a, "outcome") != Text(b, "outcome"))
                throw new InvalidDataException("Policy check arrays differ.");
        }
        JsonElement checks = e.GetProperty("checks");
        if (checks.ValueKind != JsonValueKind.Array || checks.GetArrayLength() > 128)
            throw new InvalidDataException("Invalid policy checks.");
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement check in checks.EnumerateArray())
        {
            Fields(check, "id", "reason", "outcome");
            string id = Text(check, "id"), category = Text(check, "reason"), outcome = Text(check, "outcome");
            string? expectedReason = id switch
            {
                "compile-inputs" => "RequiredInput",
                "byte-identity" or "request-sha256" => "Integrity",
                "isolation" or "process-isolation" => "Isolation",
                "typed-semantics" or "root-ownership" or "hwir-legality" => "Semantic",
                "engineering-session-lock" or "independent-provenance" => "Provenance",
                "independent-qualification" or "qualification" => "Qualification",
                _ => null
            };
            if (!ids.Add(id) || category != expectedReason || outcome != (id == "request-sha256" ? "Passed" : "NotRun"))
                throw new InvalidDataException("Unsupported policy check.");
        }
        if (!ids.SetEquals(required.Concat(["request-sha256", "typed-semantics", "process-isolation", "independent-provenance"])))
            throw new InvalidDataException("Unexpected policy refusal check inventory.");
        RequireDecisionDigest(e, required, policy);
        JsonElement stages = e.GetProperty("stageResults");
        string[] stageIds = ["Semantic", "Bir", "Architecture", "Schedule", "Hwir", "Rtl"];
        if (stages.ValueKind != JsonValueKind.Array || stages.GetArrayLength() != stageIds.Length)
            throw new InvalidDataException("Invalid policy stages.");
        int n = 0;
        foreach (JsonElement stage in stages.EnumerateArray())
        {
            Fields(stage, "id", "outcome");
            if (Text(stage, "id") != stageIds[n++] || Text(stage, "outcome") != "NotRun")
                throw new InvalidDataException("Unexpected policy stage evidence.");
        }
        string[] expectedMissing = mode switch
        {
            StudioCSharpHlsValidationMode.Prototype => ["ExecutionIsolationReceiptUnavailable"],
            StudioCSharpHlsValidationMode.Engineering => ["ExecutionIsolationReceiptUnavailable", "SessionLockUnavailable"],
            _ => ["ExecutionIsolationReceiptUnavailable", "SessionLockUnavailable", "IndependentQualificationEvidenceUnavailable"]
        };
        JsonElement missingElement = e.GetProperty("missingAuthorities");
        if (missingElement.ValueKind != JsonValueKind.Array || missingElement.GetArrayLength() != expectedMissing.Length)
            throw new InvalidDataException("Unexpected missing authority count.");
        string[] missing = missingElement.EnumerateArray().Select(x => x.GetString()!).ToArray();
        if (!missing.SequenceEqual(expectedMissing)) throw new InvalidDataException("Unexpected missing authorities.");
        return new(mode, reason, request, snapshot, attempt, session, attemptPin)
        { PolicySha256 = policy, ResultSha256 = resultPin, SemanticProfile = profile,
          MissingAuthorities = Array.AsReadOnly(missing),
          Checks = Array.AsReadOnly(checks.EnumerateArray().Select(row => new StudioRunPolicyCheck(
              Text(row, "id"), Enum.Parse<StudioRunPolicyReason>(Text(row, "reason")),
              Enum.Parse<StudioRunPolicyCheckOutcome>(Text(row, "outcome")))).ToArray()),
          Stages = Array.AsReadOnly(stages.EnumerateArray().Select(row => new StudioRunPolicyStage(
              Text(row, "id"), Enum.Parse<StudioRunPolicyStageOutcome>(Text(row, "outcome")))).ToArray()) };
    }
}
