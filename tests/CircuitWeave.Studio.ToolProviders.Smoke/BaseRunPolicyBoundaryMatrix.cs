using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;
using Refusal = CircuitWeave.Studio.Integration.StudioCSharpHlsRunPolicyRefusal;

// BASE F0.1c: test-local deterministic mutations, NOT a new wire corpus or
// policy writer. Existing cross-repository bytes and refusal tests stay intact.
// These exact categories are Studio observations; paired review is separate.
internal static class BaseRunPolicyBoundaryMatrix
{
    internal static void Run()
    {
        int cases = 0;
        var pins = new (string Mode, string Session, string Result)[]
        {
            ("Prototype", "d18a92dffef149c9d9ded9d57abf98c4f1ad7719d387cb6f6a2e05556e30e840",
                "8a5ae75e6b6561d8190b96cce980078e4154e76b2e6b98f45533816ac62f3932"),
            ("Engineering", "ff10abccc6d3d21cacd507382fb77fc22d99a4331808a0bac49d92dc62942998",
                "babbb5775403d4f1cd9b37ae3e0b4c0f9305d6cb243fc9b0e644e30f27c4015c"),
            ("Qualification", "9ee59db3305d6640c89e4e4ec75f48337bd3a5fb95fbe719e13bc0e32f7cc9ec",
                "c7805a69ad3a3b2dd3511ed420628467ecb3e03198c83d3225e37e8dff063a0e")
        };
        foreach (var (mode, sessionPin, resultPin) in pins)
        {
            byte[] sessionBytes = Load(mode, "session", sessionPin);
            byte[] resultBytes = Load(mode, "result", resultPin);
            var expected = new StudioCSharpHlsRunPolicySession(
                mode == "Prototype" ? "policy-smoke-run" : "policy-smoke-" + mode.ToLowerInvariant(),
                mode, new string(mode == "Prototype" ? 'a' : mode == "Engineering" ? 'b' : 'c', 64),
                "policy-smoke-producer" + (mode == "Prototype" ? "" : "-" + mode.ToLowerInvariant()),
                "scalar-static-root-v1");

            void Receipt(string name, byte[] bytes, Refusal? wanted, bool accepted, Refusal? observed,
                bool coherent)
            {
                string wantedText = wanted?.ToString() ?? "Accepted";
                string actualText = observed?.ToString() ?? (accepted ? "Accepted" : "MissingRefusal");
                string line = $"BASE_POLICY_VECTOR mode={mode} case={name} bytes={bytes.Length} sha256={Sha(bytes)} expected={wantedText} observed={actualText}";
                Console.WriteLine(line);
                if (accepted != (wanted is null) || observed != wanted || !coherent)
                    throw new InvalidOperationException("Run-policy boundary mismatch: " + line);
                cases++;
            }

            void Session(string name, byte[] bytes, Refusal? wanted = null,
                StudioCSharpHlsRunPolicySession? identity = null)
            {
                bool accepted = CSharpHlsRunPolicyReader.TryReadSession(bytes, mode, out var value, out var refusal);
                Receipt("session/" + name, bytes, wanted, accepted, refusal,
                    wanted is null ? value == (identity ?? expected) : value is null);
            }

            void Result(string name, byte[] bytes, Refusal? wanted = null,
                StudioCSharpHlsRunPolicySession? identity = null,
                Func<StudioCSharpHlsRunPolicyResult, bool>? inspect = null)
            {
                var bound = identity ?? expected;
                bool accepted = CSharpHlsRunPolicyReader.TryReadResult(bytes, bound, out var value, out var refusal);
                Receipt("result/" + name, bytes, wanted, accepted, refusal, wanted is null
                    ? value is not null && value.Session == bound && value.EffectiveMode == mode &&
                      value.Disposition == "CandidateOnly" && (inspect is null || inspect(value))
                    : value is null);
            }

            Session("pinned", sessionBytes);
            Result("pinned", resultBytes);
            foreach (int length in new[] { 65_535, 65_536, 65_537 })
            {
                Session("bytes-" + length, Pad(sessionBytes, length),
                    length > 65_536 ? Refusal.InvalidSessionEnvelope : null);
                Result("bytes-" + length, Pad(resultBytes, length),
                    length > 65_536 ? Refusal.InvalidResultEnvelope : null);
            }

            // Mutate one identity dimension at a time; positive results must
            // echo the independently constructed corresponding expected session.
            foreach (string field in new[] { "runId", "producerId", "semanticProfile" })
            {
                foreach (int length in new[] { 255, 256, 257 })
                {
                    string text = new('x', length);
                    var identity = field switch
                    {
                        "runId" => expected with { RunId = text },
                        "producerId" => expected with { ProducerId = text },
                        _ => expected with { SemanticProfile = text }
                    };
                    Session(field + "-length-" + length, Edit(sessionBytes, o => o[field] = text),
                        length == 257 ? Refusal.InvalidSessionEnvelope : null, identity);
                    if (length <= 256)
                        Result(field + "-length-" + length, Edit(resultBytes, o => o[field] = text),
                            identity: identity);
                }
                foreach (var (label, value) in InvalidText())
                    Session(field + "-" + label, Edit(sessionBytes, o => o[field] = value?.DeepClone()),
                        Refusal.InvalidSessionEnvelope);
            }

            // Invalid mode strings are refused. Current Studio classification
            // differs from HB for some malformed string tokens; do not claim
            // cross-reader category agreement until the owners review it.
            foreach (var (label, value) in InvalidEnum(mode))
            {
                Refusal sessionRefusal = value is JsonValue scalar && scalar.TryGetValue<string>(out _)
                    ? Refusal.SessionModeMismatch : Refusal.InvalidSessionEnvelope;
                Refusal resultRefusal = sessionRefusal == Refusal.SessionModeMismatch
                    ? Refusal.EffectiveModeMismatch : Refusal.InvalidResultEnvelope;
                Session("requestedMode-" + label, Edit(sessionBytes, o => o["requestedMode"] = value?.DeepClone()),
                    sessionRefusal);
                Result("effectiveMode-" + label, Edit(resultBytes, o => o["effectiveMode"] = value?.DeepClone()),
                    resultRefusal);
            }

            string otherMode = mode == "Prototype" ? "Engineering" : "Prototype";
            Session("other-valid-mode", Edit(sessionBytes, o => o["requestedMode"] = otherMode),
                Refusal.SessionModeMismatch);
            Result("other-effective-mode", Edit(resultBytes, o => o["effectiveMode"] = otherMode),
                Refusal.EffectiveModeMismatch);
            foreach (var (field, value) in new (string, string)[]
                {
                    ("runId", "other-run"), ("requestedMode", otherMode),
                    ("snapshotSha256", new string('d', 64)), ("producerId", "other-producer"),
                    ("semanticProfile", "other-profile")
                })
                Result("identity-" + field, Edit(resultBytes, o => o[field] = value), Refusal.ResultSessionMismatch);
            Result("promotion", Edit(resultBytes, o => o["disposition"] = "Verified"), Refusal.AdmissionPromotion);

            foreach (string field in new[] { "checks", "stageResults" })
            {
                bool checks = field == "checks";
                foreach (int count in new[] { 127, 128, 129 })
                    Result(field + "-rows-" + count, Edit(resultBytes, o => o[field] = Rows(checks, count)),
                        count == 129 ? Refusal.InvalidResultEnvelope : null,
                        inspect: value => (checks ? value.Checks.Count : value.StageResults.Count) == count);
                foreach (int length in new[] { 255, 256, 257 })
                {
                    string id = new('i', length);
                    Result(field + "-id-length-" + length, Edit(resultBytes, o => FirstRow(o, field)["id"] = id),
                        length == 257 ? Refusal.InvalidResultEnvelope : null,
                        inspect: value => (checks ? value.Checks.Single().Id : value.StageResults.Single().Id) == id);
                }
                foreach (var (label, value) in InvalidText())
                    Result(field + "-id-" + label, Edit(resultBytes, o => FirstRow(o, field)["id"] = value?.DeepClone()),
                        Refusal.InvalidResultEnvelope);
                Result(field + "-duplicate-id", Edit(resultBytes, o =>
                {
                    var rows = new JsonArray();
                    rows.Add(Row(checks, "duplicate"));
                    rows.Add(Row(checks, "duplicate"));
                    o[field] = rows;
                }), Refusal.InvalidResultEnvelope);
                foreach (var (label, value) in InvalidEnum(checks ? "Passed" : "NotRun"))
                    Result(field + "-outcome-" + label,
                        Edit(resultBytes, o => FirstRow(o, field)["outcome"] = value?.DeepClone()),
                        Refusal.InvalidResultEnvelope);
            }
            Result("both-arrays-at-limit", Edit(resultBytes, o =>
            {
                o["checks"] = Rows(true, 128);
                o["stageResults"] = Rows(false, 128);
            }), inspect: value => value.Checks.Count == 128 && value.StageResults.Count == 128);

            foreach (var (label, value) in InvalidEnum("Semantic"))
                Result("checks-reason-" + label, Edit(resultBytes, o => FirstRow(o, "checks")["reason"] = value?.DeepClone()),
                    Refusal.InvalidResultEnvelope);
            foreach (string reason in new[] { "RequiredInput", "Semantic", "Integrity", "Schema", "Isolation", "Provenance", "Qualification" })
            {
                bool allowed = mode != "Qualification" && reason is ("Provenance" or "Qualification");
                Result("warning-" + reason, Edit(resultBytes, o =>
                {
                    FirstRow(o, "checks")["reason"] = reason;
                    FirstRow(o, "checks")["outcome"] = "Warning";
                }), allowed ? null : Refusal.InvalidResultEnvelope,
                    inspect: value => value.Checks.Single().Reason == reason && value.Checks.Single().Outcome == "Warning");
            }
            foreach (string outcome in new[] { "NotRun", "Passed", "Refused", "Failed", "Cancelled", "Timeout" })
                Result("stage-outcome-" + outcome, Edit(resultBytes, o => FirstRow(o, "stageResults")["outcome"] = outcome),
                    inspect: value => value.StageResults.Single().Outcome == outcome);

            // Closed v1 envelopes cannot legitimately reach depth 7 or 8.
            // Separate JSON-depth controls from shape refusal; do not claim
            // that a schema-invalid depth-8 object is a positive policy.
            foreach (int depth in new[] { 7, 8, 9 })
            {
                byte[] nestedSession = Edit(sessionBytes, o => o["runId"] = Nest(depth - 1));
                byte[] nestedResult = Edit(resultBytes, o => o["checks"] = Nest(depth - 1));
                RequireJsonDepthControl(nestedSession, depth <= 8);
                RequireJsonDepthControl(nestedResult, depth <= 8);
                Session("wrong-shape-depth-" + depth, nestedSession, Refusal.InvalidSessionEnvelope);
                Result("wrong-shape-depth-" + depth, nestedResult, Refusal.InvalidResultEnvelope);
            }
        }
        Console.WriteLine($"PASS managed BaseRunPolicyBoundaryMatrix: {cases} Studio reader cases; paired execution not established.");
    }

    private static (string Label, JsonNode? Value)[] InvalidText() =>
    [
        ("empty", JsonValue.Create("")),
        ("space-only", JsonValue.Create(" ")),
        ("leading-space", JsonValue.Create(" x")),
        ("trailing-space", JsonValue.Create("x ")),
        ("numeric-token", JsonValue.Create(1)),
        ("null", null)
    ];

    private static (string Label, JsonNode? Value)[] InvalidEnum(string valid) =>
    [
        ("numeric-token", JsonValue.Create(1)),
        ("numeric-string", JsonValue.Create("1")),
        ("empty", JsonValue.Create("")),
        ("leading-space", JsonValue.Create(" " + valid)),
        ("trailing-space", JsonValue.Create(valid + " ")),
        ("wrong-case", JsonValue.Create(valid.ToLowerInvariant())),
        ("null", null)
    ];

    private static JsonObject Row(bool checks, string id) => checks
        ? new JsonObject { ["id"] = id, ["reason"] = "Semantic", ["outcome"] = "Passed" }
        : new JsonObject { ["id"] = id, ["outcome"] = "NotRun" };

    private static JsonArray Rows(bool checks, int count) =>
        new(Enumerable.Range(0, count).Select(i => (JsonNode)Row(checks,
            "row-" + i.ToString(CultureInfo.InvariantCulture))).ToArray());

    private static JsonObject FirstRow(JsonObject root, string field) => root[field]![0]!.AsObject();

    private static JsonNode Nest(int arrays)
    {
        JsonNode node = JsonValue.Create(0)!;
        for (int i = 0; i < arrays; i++) node = new JsonArray(node);
        return node;
    }

    private static void RequireJsonDepthControl(byte[] bytes, bool expected)
    {
        bool parsed = true;
        try { using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 }); }
        catch (JsonException) { parsed = false; }
        if (parsed != expected)
            throw new InvalidOperationException("Invalid test-local JSON depth control.");
    }

    private static byte[] Load(string mode, string kind, string pin)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "csharp-hls-run-policy-v1-" + kind + "-" + mode.ToLowerInvariant() + ".json"));
        if (Sha(bytes) != pin)
            throw new InvalidOperationException("Pinned input changed before boundary mutation: " + mode + "/" + kind);
        return bytes;
    }

    private static byte[] Edit(byte[] bytes, Action<JsonObject> edit)
    {
        JsonObject root = JsonNode.Parse(bytes)!.AsObject();
        edit(root);
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    private static byte[] Pad(byte[] source, int length)
    {
        if (source.Length > length) throw new ArgumentOutOfRangeException(nameof(length));
        byte[] copy = new byte[length];
        source.CopyTo(copy, 0);
        copy.AsSpan(source.Length).Fill((byte)' ');
        return copy;
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
