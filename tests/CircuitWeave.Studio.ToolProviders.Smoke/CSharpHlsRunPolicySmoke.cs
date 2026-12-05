using System.Text.Json;
using CircuitWeave.Studio.Integration;

internal static class CSharpHlsRunPolicySmoke
{
    private const string Schema = CSharpHlsRunPolicyReader.Schema;
    private const string SnapshotSha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static void Run()
    {
        byte[] sessionBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "csharp-hls-run-policy-v1-session-prototype.json"));
        StudioCSharpHlsRunPolicySession session = CSharpHlsRunPolicyReader.ReadSession(sessionBytes, "Prototype");
        byte[] resultBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "csharp-hls-run-policy-v1-result-prototype.json"));
        StudioCSharpHlsRunPolicyResult result = CSharpHlsRunPolicyReader.ReadResult(resultBytes, session, "Prototype");
        IReadOnlyList<string> optInArguments = CSharpHlsRunPolicyTransportV1.BuildArguments("Prototype",
            "run-policy-session.json", "run-policy-result.json");
        Check(optInArguments.SequenceEqual(["--validation-mode", "Prototype", "--run-policy-session",
                "run-policy-session.json", "--run-policy-result", "run-policy-result.json"]),
            "opt-in host transport emits the exact mode and sidecar option/value pairs");
        StudioCSharpHlsRunPolicyResult transportedResult = CSharpHlsRunPolicyTransportV1.ReadResult(
            resultBytes, session, "Prototype");
        Check(transportedResult.Session == result.Session && transportedResult.EffectiveMode == result.EffectiveMode &&
              transportedResult.Disposition == result.Disposition,
            "opt-in transport accepts only the reader-validated effective mode echo");
        RefuseModeArguments("prototype", "run-policy-session.json", "run-policy-result.json",
            "mode argument construction is exact and case-sensitive");
        RefuseModeArguments("", "run-policy-session.json", "run-policy-result.json",
            "mode argument construction rejects implicit/empty mode");
        RefuseModeArguments("Prototype", " ", "run-policy-result.json",
            "run-policy-session path must be explicit");
        Check(result.Session == session && result.EffectiveMode == "Prototype" &&
              result.Disposition == "CandidateOnly" && result.Checks.Single().Outcome == "Warning" &&
              result.StageResults.Single().Outcome == "NotRun",
            "proposed host request/producer result pair round-trips with scoped warning and NotRun state");
        bool hostMismatchRefused = false;
        try { _ = CSharpHlsRunPolicyReader.ReadResult(resultBytes, session, "Engineering"); }
        catch (InvalidDataException) { hostMismatchRefused = true; }
        Check(hostMismatchRefused, "host mode mismatch is refused");

        RefuseSession(Serialize(Session() with { RequestedMode = "Engineering" }), "Prototype",
            "requested mode mismatch is refused");
        RefuseSession(Serialize(Session() with { RequestedMode = "Prototype;Qualification" }), "Prototype",
            "unknown requested mode is refused");
        RefuseSession(Serialize(Session() with { SnapshotSha256 = SnapshotSha.ToUpperInvariant() }), "Prototype",
            "uppercase snapshot digest is refused");
        RefuseSession(Encoding("""{"schemaVersion":"circuitweave.csharp-hls-run-policy/v1","runId":"a","runId":"b","requestedMode":"Prototype","snapshotSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","producerId":"core","semanticProfile":"pure-scalar-v1"}"""), "Prototype",
            "duplicate session member is refused");
        RefuseSession(Encoding("""{"schemaVersion":"circuitweave.csharp-hls-run-policy/v1","runId":"a","requestedMode":"Prototype","snapshotSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","producerId":"core","semanticProfile":"pure-scalar-v1","fallbackMode":"Engineering"}"""), "Prototype",
            "unknown session member that could imply fallback is refused");
        RefuseSession(new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], "Prototype",
            "oversized session payload is refused");
        RefuseSession(sessionBytes, "prototype",
            "host mode spelling is exact and case-sensitive");

        RefuseResult(Serialize(Result() with { EffectiveMode = "Qualification" }), session,
            "effective mode mismatch is refused");
        RefuseResult(Serialize(Result() with { RunId = "other-run" }), session,
            "result from another run is refused");
        RefuseResult(Serialize(Result() with { Disposition = "Verified" }), session,
            "producer cannot promote the candidate disposition");
        RefuseResult(Serialize(Result() with
        {
            Checks = [new("compile-inputs", "Integrity", "Warning")]
        }), session, "integrity warning is refused");
        RefuseResult(Serialize(Result() with
        {
            Checks = [new("compile-inputs", "Provenance", "Passed"), new("compile-inputs", "Provenance", "Warning")]
        }), session, "duplicate check ID is refused");
        RefuseResult(Serialize(Result() with
        {
            StageResults = [new("rtl", "NotRun"), new("rtl", "Passed")]
        }), session, "duplicate stage ID is refused");

        StudioCSharpHlsRunPolicySession qualification = CSharpHlsRunPolicyReader.ReadSession(
            Serialize(Session() with { RequestedMode = "Qualification" }), "Qualification");
        RefuseResult(Serialize(Result() with
        {
            RequestedMode = "Qualification",
            EffectiveMode = "Qualification",
            Checks = [new("origin", "Provenance", "Warning")]
        }), qualification, "Qualification cannot accept a warning");

        Console.WriteLine("PASS proposed C# HLS opt-in mode transport and handshake: exact argv pairs, positive result, and 17 refusal checks.");
    }

    private static StudioCSharpHlsRunPolicySession Session() => new("run-1", "Prototype", SnapshotSha,
        "core-dev", "pure-scalar-v1");

    private static ResultDto Result() => new("run-1", "Prototype", "Prototype", SnapshotSha,
        "core-dev", "pure-scalar-v1", "CandidateOnly",
        [new("sdk-origin", "Provenance", "Warning")], [new("rtl", "NotRun")]);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("C# HLS run-policy smoke failed: " + message);
    }

    private static byte[] Serialize(StudioCSharpHlsRunPolicySession session) => JsonSerializer.SerializeToUtf8Bytes(
        new SessionDto(Schema, session.RunId, session.RequestedMode, session.SnapshotSha256,
            session.ProducerId, session.SemanticProfile), JsonOptions);

    private static byte[] Serialize(ResultDto result) => JsonSerializer.SerializeToUtf8Bytes(
        new ResultEnvelopeDto(Schema, result.RunId, result.RequestedMode, result.EffectiveMode,
            result.SnapshotSha256, result.ProducerId, result.SemanticProfile, result.Disposition,
            result.Checks, result.StageResults), JsonOptions);

    private static void RefuseSession(byte[] bytes, string mode, string message)
    {
        bool refused = false;
        try { _ = CSharpHlsRunPolicyReader.ReadSession(bytes, mode); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new InvalidOperationException("Accepted invalid policy session: " + message);
    }

    private static void RefuseResult(byte[] bytes, StudioCSharpHlsRunPolicySession session, string message)
    {
        bool refused = false;
        try { _ = CSharpHlsRunPolicyReader.ReadResult(bytes, session); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new InvalidOperationException("Accepted invalid policy result: " + message);
    }

    private static void RefuseModeArguments(string mode, string sessionPath, string resultPath, string message)
    {
        bool refused = false;
        try { _ = CSharpHlsRunPolicyTransportV1.BuildArguments(mode, sessionPath, resultPath); }
        catch (ArgumentException) { refused = true; }
        if (!refused) throw new InvalidOperationException("Accepted invalid C# HLS mode argument: " + message);
    }

    private static byte[] Encoding(string value) => System.Text.Encoding.UTF8.GetBytes(value);

    private sealed record SessionDto(string SchemaVersion, string RunId, string RequestedMode,
        string SnapshotSha256, string ProducerId, string SemanticProfile);

    private sealed record CheckDto(string Id, string Reason, string Outcome);

    private sealed record StageDto(string Id, string Outcome);

    private sealed record ResultDto(string RunId, string RequestedMode, string EffectiveMode,
        string SnapshotSha256, string ProducerId, string SemanticProfile, string Disposition,
        CheckDto[] Checks, StageDto[] StageResults);

    private sealed record ResultEnvelopeDto(string SchemaVersion, string RunId, string RequestedMode,
        string EffectiveMode, string SnapshotSha256, string ProducerId, string SemanticProfile,
        string Disposition, CheckDto[] Checks, StageDto[] StageResults);
}
