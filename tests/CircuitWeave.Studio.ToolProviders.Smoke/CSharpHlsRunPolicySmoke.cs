using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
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
        Check(Convert.ToHexStringLower(SHA256.HashData(sessionBytes)) ==
              "d18a92dffef149c9d9ded9d57abf98c4f1ad7719d387cb6f6a2e05556e30e840" &&
              Convert.ToHexStringLower(SHA256.HashData(resultBytes)) ==
              "8a5ae75e6b6561d8190b96cce980078e4154e76b2e6b98f45533816ac62f3932",
            "shared Core/Studio/HB run-policy v1 fixture bytes are exact");
        StudioCSharpHlsRunPolicyResult result = CSharpHlsRunPolicyReader.ReadResult(resultBytes, session, "Prototype");
        CheckSharedNegativeSessionVectors();
        CheckSharedNegativeResultVectors(session);
        string duplicateSessionWithModeMismatch = System.Text.Encoding.UTF8.GetString(sessionBytes).Replace(
            "\"requestedMode\":\"Prototype\"",
            "\"requestedMode\":\"Engineering\",\"requestedMode\":\"Prototype\"",
            StringComparison.Ordinal);
        Check(!CSharpHlsRunPolicyReader.TryReadSession(Encoding(duplicateSessionWithModeMismatch), "Prototype",
                  out _, out StudioCSharpHlsRunPolicyRefusal? duplicateSessionRefusal) &&
              duplicateSessionRefusal == StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope,
            "duplicate session member takes precedence over a mode mismatch");
        string duplicateResultWithSessionMismatch = System.Text.Encoding.UTF8.GetString(resultBytes).Replace(
            "\"producerId\":\"policy-smoke-producer\"",
            "\"producerId\":\"policy-smoke-producer\",\"producerId\":\"other-producer\"",
            StringComparison.Ordinal);
        Check(!CSharpHlsRunPolicyReader.TryReadResult(Encoding(duplicateResultWithSessionMismatch), session,
                  out _, out StudioCSharpHlsRunPolicyRefusal? duplicateResultRefusal) &&
              duplicateResultRefusal == StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope,
            "duplicate result member takes precedence over a session mismatch");
        Check(!CSharpHlsRunPolicyReader.TryReadSession(Encoding("[]"), "Prototype", out _,
                  out StudioCSharpHlsRunPolicyRefusal? nonObjectSessionRefusal) &&
              nonObjectSessionRefusal == StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope &&
              !CSharpHlsRunPolicyReader.TryReadResult(Encoding("[]"), session, out _,
                  out StudioCSharpHlsRunPolicyRefusal? nonObjectResultRefusal) &&
              nonObjectResultRefusal == StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope,
            "non-object JSON roots map to invalid-envelope refusal categories");
        CheckSharedBoundaryVectors(session);
        byte[] exactMaximumResult = PadJsonTo(resultBytes, CSharpHlsRunPolicyReader.MaximumBytes);
        Check(CSharpHlsRunPolicyReader.ReadResult(exactMaximumResult, session, "Prototype").Session == session,
            "result payload at the 64 KiB limit is accepted");
        RefuseResult(PadJsonTo(resultBytes, CSharpHlsRunPolicyReader.MaximumBytes + 1), session,
            "result payload one byte above 64 KiB is refused");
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
        string deepSession = System.Text.Encoding.UTF8.GetString(sessionBytes).Replace("}",
            ",\"nested\":[[[[[[[[0]]]]]]]]}", StringComparison.Ordinal);
        RefuseSession(Encoding(deepSession), "Prototype", "JSON depth above eight is refused");
        RefuseSession(new byte[CSharpHlsRunPolicyReader.MaximumBytes + 1], "Prototype",
            "oversized session payload is refused");
        StudioCSharpHlsRunPolicySession maximumTextSession = CSharpHlsRunPolicyReader.ReadSession(
            Serialize(Session() with { RunId = new string('r', 256) }), "Prototype");
        Check(maximumTextSession.RunId.Length == 256, "256-character text is accepted at the limit");
        RefuseSession(Serialize(Session() with { RunId = new string('r', 257) }), "Prototype",
            "257-character text is refused");
        RefuseSession(Serialize(Session() with { RunId = "   " }), "Prototype",
            "whitespace-only text is refused");
        byte[] exactMaximumSession = PadJsonTo(Serialize(Session()), CSharpHlsRunPolicyReader.MaximumBytes);
        Check(CSharpHlsRunPolicyReader.ReadSession(exactMaximumSession, "Prototype").RunId == "policy-smoke-run",
            "payload at the 64 KiB limit is accepted");
        RefuseSession(PadJsonTo(Serialize(Session()), CSharpHlsRunPolicyReader.MaximumBytes + 1), "Prototype",
            "payload one byte above 64 KiB is refused");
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
        Check(CSharpHlsRunPolicyReader.ReadResult(Serialize(Result() with
        {
            Checks = Enumerable.Range(0, 128).Select(index => new CheckDto("check-" + index,
                "Semantic", "Passed")).ToArray()
        }), session).Checks.Count == 128, "128 check rows are accepted at the limit");
        RefuseResult(Serialize(Result() with
        {
            Checks = Enumerable.Range(0, 129).Select(index => new CheckDto("check-" + index,
                "Semantic", "Passed")).ToArray()
        }), session, "129 check rows are refused");
        Check(CSharpHlsRunPolicyReader.ReadResult(Serialize(Result() with
        {
            StageResults = Enumerable.Range(0, 128).Select(index => new StageDto("stage-" + index,
                "NotRun")).ToArray()
        }), session).StageResults.Count == 128, "128 stage rows are accepted at the limit");
        RefuseResult(Serialize(Result() with
        {
            StageResults = Enumerable.Range(0, 129).Select(index => new StageDto("stage-" + index,
                "NotRun")).ToArray()
        }), session, "129 stage rows are refused");

        StudioCSharpHlsRunPolicySession engineering = CheckSharedModeFixture(
            "Engineering", "engineering",
            "FF10ABCCC6D3D21CACD507382FB77FC22D99A4331808A0BAC49D92DC62942998",
            "BABBB5775403D4F1CD9B37AE3E0B4C0F9305D6CB243FC9B0E644E30F27C4015C");
        StudioCSharpHlsRunPolicySession qualificationFixture = CheckSharedModeFixture(
            "Qualification", "qualification",
            "9EE59DB3305D6640C89E4E4EC75F48337BD3A5FB95FBE719E13BC0E32F7CC9EC",
            "C7805A69AD3A3B2DD3511ED420628467ECB3E03198C83D3225E37E8DFF063A0E");
        byte[] engineeringResultBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "csharp-hls-run-policy-v1-result-engineering.json"));
        byte[] qualificationResultBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "csharp-hls-run-policy-v1-result-qualification.json"));
        StudioCSharpHlsRunPolicyResult engineeringResult = CSharpHlsRunPolicyReader.ReadResult(
            engineeringResultBytes, engineering, "Engineering");
        Check(engineeringResult.EffectiveMode == "Engineering" && engineeringResult.Disposition == "CandidateOnly" &&
              engineeringResult.Checks.Single().Reason == "Provenance" &&
              engineeringResult.Checks.Single().Outcome == "Warning",
            "shared Engineering warning remains CandidateOnly");
        StudioCSharpHlsRunPolicyResult qualificationResult = CSharpHlsRunPolicyReader.ReadResult(
            qualificationResultBytes, qualificationFixture, "Qualification");
        Check(qualificationResult.EffectiveMode == "Qualification" &&
              qualificationResult.Disposition == "CandidateOnly" &&
              qualificationResult.Checks.Single().Outcome == "Refused",
            "shared Qualification refusal does not promote disposition");
        JsonObject qualificationWarning = JsonNode.Parse(qualificationResultBytes)!.AsObject();
        qualificationWarning["checks"]![0]!["outcome"] = "Warning";
        RefuseResult(Encoding(qualificationWarning.ToJsonString()), qualificationFixture,
            "Qualification warning mutation is refused");
        JsonObject promotedQualification = JsonNode.Parse(qualificationResultBytes)!.AsObject();
        promotedQualification["disposition"] = "Verified";
        RefuseResult(Encoding(promotedQualification.ToJsonString()), qualificationFixture,
            "Qualification result cannot promote CandidateOnly disposition");
        RefuseResult(engineeringResultBytes, qualificationFixture,
            "Engineering result cannot satisfy a Qualification session");

        StudioCSharpHlsRunPolicySession qualification = CSharpHlsRunPolicyReader.ReadSession(
            Serialize(Session() with { RequestedMode = "Qualification" }), "Qualification");
        RefuseResult(Serialize(Result() with
        {
            RequestedMode = "Qualification",
            EffectiveMode = "Qualification",
            Checks = [new("origin", "Provenance", "Warning")]
        }), qualification, "Qualification cannot accept a warning");

        Console.WriteLine("PASS proposed C# HLS opt-in mode transport and handshake: exact argv pairs, positive result, existing refusal checks, five shared session and seven shared result refusal vectors, and shared limit boundary vectors.");
    }

    private static void CheckSharedNegativeSessionVectors()
    {
        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "compat-negative");
        (string Name, int Length, string Sha256, StudioCSharpHlsRunPolicyRefusal Refusal)[] vectors =
        [
            ("session-unknown-version.json", 277, "858264875946A6894DFA308D847AE6AB81973DFB57E6BEBD6F7410017343B477", StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope),
            ("session-duplicate-run-id.json", 302, "2BE3F3D600F69F7B1F1FF8458AB8C4E531D915A345A8EBB634F8E932C6D26E07", StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope),
            ("session-unknown-field.json", 292, "9288C51F020BD4968581EB7CAE87107C675A5FFE6CFD0E236CFC7530A243AB3B", StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope),
            ("session-mode-mismatch.json", 277, "6BD468BE3CDB9C7436A26057CD6E73F0214657459B68B74F6E88AB8C4EE87509", StudioCSharpHlsRunPolicyRefusal.SessionModeMismatch),
            ("session-malformed-snapshot-digest.json", 275, "0293E517F95C2AC78C2079839145C4E8528A72E66E544868024794E0AC1F1394", StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope)
        ];
        foreach ((string name, int expectedLength, string expectedSha, StudioCSharpHlsRunPolicyRefusal expectedRefusal) in vectors)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(fixtureRoot, name));
            Check(bytes.Length == expectedLength &&
                  Convert.ToHexString(SHA256.HashData(bytes)) == expectedSha,
                "shared session refusal vector bytes match the cross-repository length and SHA-256: " + name);
            Check(!CSharpHlsRunPolicyReader.TryReadSession(bytes, "Prototype", out _, out
                      StudioCSharpHlsRunPolicyRefusal? refusal) && refusal == expectedRefusal,
                "shared Core/HB session refusal category matches: " + name);
        }
    }

    private static void CheckSharedNegativeResultVectors(StudioCSharpHlsRunPolicySession session)
    {
        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "compat-negative");
        (string Name, string Sha256, StudioCSharpHlsRunPolicyRefusal Refusal)[] vectors =
        [
            ("result-snapshot-mismatch.json", "814df7033c354a75bab062d1bfaa2cdb324795762cd513686588ef872232463c", StudioCSharpHlsRunPolicyRefusal.ResultSessionMismatch),
            ("result-producer-mismatch.json", "31133095b08f81796912b8273743c3b847839670defe477b6ef9dbc65207e1e7", StudioCSharpHlsRunPolicyRefusal.ResultSessionMismatch),
            ("result-effective-mode-mismatch.json", "106f7eb637357a5e7d4ed82983b0de11c0b9fb84d56925f165095d51c1f720dd", StudioCSharpHlsRunPolicyRefusal.EffectiveModeMismatch),
            ("result-unknown-version.json", "f80b50c95b46d22f921040c3cc81b3abcf17483810acbbba1353ff16c270c90c", StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope),
            ("result-duplicate-member.json", "6a15c358bdbb68c179e40818a4a79454161384f0abc4a65774827a258785c422", StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope),
            ("result-status-promotion.json", "71cbcc853aca9927cc15a3890d832d9ba5c57068e7c7cd3956c6b75b1c3aad17", StudioCSharpHlsRunPolicyRefusal.AdmissionPromotion),
            ("result-unknown-field.json", "47696a2be1173664d83383de8b3f6a13be403f9545c1d029dac1ee9df6c5727a", StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope)
        ];
        foreach ((string name, string expectedSha, StudioCSharpHlsRunPolicyRefusal expectedRefusal) in vectors)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(fixtureRoot, name));
            Check(Convert.ToHexStringLower(SHA256.HashData(bytes)) == expectedSha,
                "shared refusal vector bytes match the cross-repository SHA pin: " + name);
            Check(!CSharpHlsRunPolicyReader.TryReadResult(bytes, session, out _, out
                      StudioCSharpHlsRunPolicyRefusal? refusal) && refusal == expectedRefusal,
                "shared Core/HB result refusal category matches: " + name);
        }
    }

    private static void CheckSharedBoundaryVectors(StudioCSharpHlsRunPolicySession session)
    {
        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "compat-boundary");
        (string Name, int Length, string Sha256, bool IsSession, bool Accepted)[] vectors =
        [
            ("session-minus-one.json", 65_535, "5b80ab3afb21c658bf2e887ad4e8a47982fcd414caa2c06c54899dec277943c5", true, true),
            ("session-limit.json", 65_536, "98b3e95f55c5b0386bdf4e36c8b1679f829168f042ce9398cef363a239599836", true, true),
            ("session-plus-one.json", 65_537, "e561a13ba174dc57edd2605b697f48ca5bc74b3852307a10d4fe8862e673eaa8", true, false),
            ("result-minus-one.json", 65_535, "1a95329fa47e1c942fb5c567db5cba6809e20f808c2a6a2ae0b79f0f3abaffe5", false, true),
            ("result-limit.json", 65_536, "84a9b9b4f337abd28612e7f10016bfbda5c4ba169b13100e89762053b189af9f", false, true),
            ("result-plus-one.json", 65_537, "3f9a68d71c35b890c1eedc53be7f14a1dce9b941c20069f6ae7177800a32d2c6", false, false)
        ];
        foreach ((string name, int expectedLength, string expectedSha, bool isSession, bool accepted) in vectors)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(fixtureRoot, name));
            Check(bytes.Length == expectedLength &&
                  Convert.ToHexStringLower(SHA256.HashData(bytes)) == expectedSha,
                "shared limit-boundary fixture has the exact length and SHA-256: " + name);
            if (isSession)
            {
                bool parsed = true;
                try { _ = CSharpHlsRunPolicyReader.ReadSession(bytes, "Prototype"); }
                catch (InvalidDataException) { parsed = false; }
                Check(parsed == accepted, "session limit boundary result matches contract: " + name);
            }
            else if (accepted)
            {
                Check(CSharpHlsRunPolicyReader.ReadResult(bytes, session, "Prototype").Session == session,
                    "result limit boundary is accepted against the shared Prototype session: " + name);
            }
            else
            {
                RefuseResult(bytes, session, "result limit boundary is refused: " + name);
            }
        }
    }

    private static StudioCSharpHlsRunPolicySession CheckSharedModeFixture(string mode, string suffix,
        string expectedSessionSha256, string expectedResultSha256)
    {
        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        byte[] sessionBytes = File.ReadAllBytes(Path.Combine(fixtureRoot,
            "csharp-hls-run-policy-v1-session-" + suffix.ToLowerInvariant() + ".json"));
        byte[] resultBytes = File.ReadAllBytes(Path.Combine(fixtureRoot,
            "csharp-hls-run-policy-v1-result-" + suffix.ToLowerInvariant() + ".json"));
        Check(Convert.ToHexStringLower(SHA256.HashData(sessionBytes)) == expectedSessionSha256.ToLowerInvariant() &&
              Convert.ToHexStringLower(SHA256.HashData(resultBytes)) == expectedResultSha256.ToLowerInvariant(),
            "shared Core/Studio/HB " + mode + " fixture bytes are exact");
        StudioCSharpHlsRunPolicySession session = CSharpHlsRunPolicyReader.ReadSession(sessionBytes, mode);
        StudioCSharpHlsRunPolicyResult result = CSharpHlsRunPolicyReader.ReadResult(resultBytes, session, mode);
        Check(result.Session == session && result.EffectiveMode == mode && result.Disposition == "CandidateOnly",
            "shared " + mode + " fixture preserves explicit requested/effective mode without status promotion");
        return session;
    }

    private static StudioCSharpHlsRunPolicySession Session() => new("policy-smoke-run", "Prototype", SnapshotSha,
        "policy-smoke-producer", "scalar-static-root-v1");

    private static ResultDto Result() => new("policy-smoke-run", "Prototype", "Prototype", SnapshotSha,
        "policy-smoke-producer", "scalar-static-root-v1", "CandidateOnly",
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

    private static byte[] PadJsonTo(byte[] bytes, int length)
    {
        if (bytes.Length > length) throw new ArgumentOutOfRangeException(nameof(length));
        int originalLength = bytes.Length;
        Array.Resize(ref bytes, length);
        Array.Fill(bytes, (byte)' ', originalLength, length - originalLength);
        return bytes;
    }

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
