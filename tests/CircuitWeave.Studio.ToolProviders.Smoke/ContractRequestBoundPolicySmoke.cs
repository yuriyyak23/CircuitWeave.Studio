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
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute(null) ==
            StudioRunPolicyRouteStatus.LegacyStrictRouteSupported, "legacy omission preserved");
        Check(CSharpHlsRunPolicyCompatibility.AssessRoute((StudioCSharpHlsValidationMode)99) ==
            StudioRunPolicyRouteStatus.InvalidRequestedMode, "invalid mode cannot fall back");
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
