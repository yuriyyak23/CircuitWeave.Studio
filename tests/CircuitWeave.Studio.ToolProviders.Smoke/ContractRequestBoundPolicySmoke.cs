using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

// Isolated synthetic reader cases; no production discovery or shared fixture mutation.
// BASE owns registering Run() in the existing smoke entry point.
internal static class ContractRequestBoundPolicySmoke
{
    private static readonly string Request = new('a', 64);
    private static readonly string Snapshot = new('b', 64);
    private static readonly string Image = new('c', 64);
    private static readonly string Source = new('d', 64);
    private const string Profile = "pure-scalar-v1";

    public static void Run()
    {
        foreach (StudioCSharpHlsValidationMode mode in Enum.GetValues<StudioCSharpHlsValidationMode>())
        {
            byte[] session = Session(mode);
            byte[] result = Result(mode);
            StudioRunPolicyRequestPins pins = new(Request, Snapshot, Image, Source, Profile, Sha(session));
            Check(CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, result, mode, pins,
                out StudioRunPolicyPair? pair, out StudioRunPolicyPairRefusal? refusal) &&
                refusal is null && pair is not null && pair.RequestedMode == mode &&
                pair.EffectiveMode == mode && pair.SessionBytesSha256 == Sha(session) &&
                pair.ResultBytesSha256 == Sha(result) && pair.Disposition == "CandidateOnly" &&
                pair.Stages.Single().Outcome == StudioRunPolicyStageOutcome.NotRun &&
                pair.Checks.Single().Outcome == StudioRunPolicyCheckOutcome.Refused,
                "read-only pair preserves refused check and NotRun, never establishes admission");
            Check(CSharpHlsRunPolicyCompatibility.AssessRoute(mode) ==
                StudioRunPolicyRouteStatus.PolicyPublicationUnavailable, "valid pair does not enable route");
            bool blocked = false;
            try { CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(mode); }
            catch (StudioRunPolicyRouteRefusedException e)
            { blocked = e.Status == StudioRunPolicyRouteStatus.PolicyPublicationUnavailable; }
            Check(blocked, "explicit route remains refused");

            Refuse(session, result, mode, pins with { RequestSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { SnapshotSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { ProducerImageSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { ProducerSourceSnapshotSha256 = new('e', 64) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { SemanticProfile = "other-profile" },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, result, mode, pins with { RequestSha256 = Request.ToUpperInvariant() },
                StudioRunPolicyPairRefusal.InvalidExpectedPins);
            Refuse(session, result, mode, pins with { SessionBytesSha256 = "bad" },
                StudioRunPolicyPairRefusal.InvalidExpectedPins);
            Refuse(session, result, mode, null, StudioRunPolicyPairRefusal.InvalidExpectedPins);

            byte[] padded = [.. session, (byte)' '];
            Refuse(padded, result, mode, pins, StudioRunPolicyPairRefusal.SessionBytesMismatch);
            byte[] forgedSession = Session(mode, new('e', 64));
            byte[] forgedResult = Result(mode, new('e', 64));
            Refuse(forgedSession, forgedResult, mode, pins with { SessionBytesSha256 = Sha(forgedSession) },
                StudioRunPolicyPairRefusal.SessionIdentityMismatch);
            Refuse(session, forgedResult, mode, pins, StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, effective: "prototype"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, schema: "circuitweave.csharp-hls-run-policy/v0"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, schema: "circuitweave.csharp-hls-run-policy/v2"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Result(mode, disposition: "Verified"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, Encoding.UTF8.GetBytes("{"), mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], result, mode, pins,
                StudioRunPolicyPairRefusal.SessionRefused);
            Refuse(session, new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], mode, pins,
                StudioRunPolicyPairRefusal.ResultRefused);
            Refuse(session, result, (StudioCSharpHlsValidationMode)99, pins,
                StudioRunPolicyPairRefusal.InvalidRequestedMode);
        }
        CheckMalformedTextAndRefusalBounds();
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute(null) ==
            StudioRunPolicyRouteStatus.LegacyStrictRouteSupported, "legacy omission preserved");
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute((StudioCSharpHlsValidationMode)99) ==
            StudioRunPolicyRouteStatus.InvalidRequestedMode, "invalid mode cannot fall back");
    }

    private static void CheckMalformedTextAndRefusalBounds()
    {
        const StudioCSharpHlsValidationMode mode = StudioCSharpHlsValidationMode.Prototype;
        byte[] session = Session(mode);
        byte[] result = Result(mode);
        StudioRunPolicyRequestPins pins = new(Request, Snapshot, Image, Source, Profile, Sha(session));
        StudioCSharpHlsRunPolicySession expected = CSharpHlsRunPolicyReader.ReadSession(session, "Prototype");

        foreach (byte[] malformed in new[]
        {
            InvalidUtf8(session, Profile, [0xC0, 0xAF]), // overlong encoding
            InvalidUtf8(session, "semanticProfile", [0xED, 0xA0, 0x80]), // UTF-8 surrogate
            Mutate(session, Profile, @"\uD800"),
            Mutate(session, "semanticProfile", @"\uDC00"),
            Mutate(session, Profile, @"\uD800\u0041"),
            AppendMember(Mutate(session, "\"requestedMode\":\"Prototype\"", "\"requestedMode\":\"Engineering\""),
                "\"nested\":" + new string('[', 9) + "0" + new string(']', 9)),
            AppendMember(session, "\"run\\u0049d\":\"duplicate\"")
        })
        {
            Check(!CSharpHlsRunPolicyReader.TryReadSession(malformed, "Prototype", out var read, out var refusal) &&
                  read is null && refusal == StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope,
                "malformed session returns invalid-envelope refusal");
            ExpectInvalidData(() => CSharpHlsRunPolicyReader.ReadSession(malformed, "Prototype"));
            Refuse(malformed, result, mode, pins with { SessionBytesSha256 = Sha(malformed) },
                StudioRunPolicyPairRefusal.SessionRefused);
        }

        foreach (byte[] malformed in new[]
        {
            InvalidUtf8(result, "compile-inputs", [0xF4, 0x90, 0x80, 0x80]), // out of Unicode range
            InvalidUtf8(result, "semanticProfile", [0x80]), // stray continuation
            Mutate(result, "compile-inputs", @"\uDC00"),
            Mutate(result, "outcome", @"\uD800"),
            Mutate(result, "compile-inputs", @"\uD800\u0041"),
            AppendMember(Mutate(result, "\"effectiveMode\":\"Prototype\"", "\"effectiveMode\":\"Engineering\""),
                "\"nested\":" + new string('[', 9) + "0" + new string(']', 9)),
            AppendMember(result, "\"run\\u0049d\":\"duplicate\""),
            AppendMember(Mutate(result, "\"effectiveMode\":\"Prototype\"", "\"effectiveMode\":\"Engineering\""),
                "\"unknown\":\"\\uD800\"")
        })
        {
            Check(!CSharpHlsRunPolicyReader.TryReadResult(malformed, expected, out var read, out var refusal) &&
                  read is null && refusal == StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope,
                "malformed result returns invalid-envelope refusal");
            ExpectInvalidData(() => CSharpHlsRunPolicyReader.ReadResult(malformed, expected));
            Refuse(session, malformed, mode, pins, StudioRunPolicyPairRefusal.ResultRefused);
        }

        // Direct result readers also enforce the existing snapshot digest grammar,
        // even when a caller constructs the expected session rather than reading it.
        byte[] badDigest = Mutate(result, Snapshot, Snapshot.ToUpperInvariant());
        var badExpected = expected with { SnapshotSha256 = Snapshot.ToUpperInvariant() };
        Check(!CSharpHlsRunPolicyReader.TryReadResult(badDigest, badExpected, out var invalid, out var invalidRefusal) &&
              invalid is null && invalidRefusal == StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope,
            "result cannot echo a malformed caller-supplied snapshot digest");

        byte[] validUnicode = Mutate(result, "compile-inputs", @"check-\uD83D\uDE00-\uFFFD");
        Check(CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, validUnicode, mode, pins,
                  out var pair, out var pairRefusal) && pairRefusal is null &&
              pair!.Checks.Single().Id == "check-\U0001F600-\uFFFD" &&
              pair.ResultBytesSha256 == Sha(validUnicode),
            "valid supplementary scalar and actual replacement character are not malformed text");
        Check(!CSharpHlsRunPolicyReader.TryReadResult(Result(mode, effective: "Engineering"), expected,
                  out _, out var mismatch) && mismatch == StudioCSharpHlsRunPolicyRefusal.EffectiveModeMismatch,
            "well-formed mode mismatch retains existing typed refusal");
    }

    private static byte[] Mutate(byte[] bytes, string marker, string replacement)
    {
        string text = Encoding.UTF8.GetString(bytes);
        Check(text.Contains(marker, StringComparison.Ordinal), "mutation marker is present");
        return Encoding.UTF8.GetBytes(text.Replace(marker, replacement, StringComparison.Ordinal));
    }

    private static byte[] AppendMember(byte[] bytes, string member)
    {
        string text = Encoding.UTF8.GetString(bytes);
        Check(text.EndsWith('}'), "fixture is an object");
        return Encoding.UTF8.GetBytes(text[..^1] + "," + member + "}");
    }

    private static byte[] InvalidUtf8(byte[] bytes, string marker, byte[] invalid)
    {
        string text = Encoding.UTF8.GetString(bytes);
        int index = text.IndexOf(marker, StringComparison.Ordinal);
        Check(index >= 0, "invalid UTF-8 mutation marker is present");
        return [.. Encoding.UTF8.GetBytes(text[..index]), .. invalid,
            .. Encoding.UTF8.GetBytes(text[(index + marker.Length)..])];
    }

    private static void ExpectInvalidData(Action read)
    {
        try { read(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("direct reader must refuse malformed input with InvalidDataException");
    }

    private static byte[] Session(StudioCSharpHlsValidationMode mode, string? request = null) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = CSharpHlsRunPolicyReader.Schema,
            runId = "csharp-hls-produce-v1-" + (request ?? Request),
            requestedMode = mode.ToString(), snapshotSha256 = Snapshot,
            producerId = "csharp-hls-produce-v1:" + Image + ":" + Source, semanticProfile = Profile
        });

    private static byte[] Result(StudioCSharpHlsValidationMode mode, string? request = null,
        string? effective = null, string? schema = null, string disposition = "CandidateOnly") =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = schema ?? CSharpHlsRunPolicyReader.Schema,
            runId = "csharp-hls-produce-v1-" + (request ?? Request),
            requestedMode = mode.ToString(), effectiveMode = effective ?? mode.ToString(),
            snapshotSha256 = Snapshot, producerId = "csharp-hls-produce-v1:" + Image + ":" + Source,
            semanticProfile = Profile, disposition,
            checks = new[] { new { id = "compile-inputs", reason = "RequiredInput", outcome = "Refused" } },
            stageResults = new[] { new { id = "rtl", outcome = "NotRun" } }
        });

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Refuse(byte[] session, byte[] result, StudioCSharpHlsValidationMode mode,
        StudioRunPolicyRequestPins? pins, StudioRunPolicyPairRefusal expected) =>
        Check(!CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair(session, result, mode, pins,
            out StudioRunPolicyPair? pair, out StudioRunPolicyPairRefusal? refusal) &&
            pair is null && refusal == expected, "expected refusal: " + expected);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
