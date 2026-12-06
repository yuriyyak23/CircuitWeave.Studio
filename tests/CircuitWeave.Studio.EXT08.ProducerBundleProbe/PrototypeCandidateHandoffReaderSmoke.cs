using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;

internal static class PrototypeCandidateHandoffReaderSmoke
{
    private const string Candidate = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Domain = "CircuitWeave/HWIR/prototype-owned-symbol/v1\n";

    public static void Run()
    {
        byte[] valid = Fixture();
        var view = PrototypeCandidateHandoffV2Reader.Read(valid);
        Check(view.Status == "CandidateOnly" && view.CanonicalHwirStatus == "NotRun" &&
            view.SourceRevision == "NotEstablished" && view.SemanticValidation == "NotPerformedByStudio",
            "read-only CandidateOnly projection");
        Check(view.MethodSignature == "System.Byte GetLow(System.UInt16)" && view.SourcePath == "emu8080.Core/Utils.cs",
            "exact selected source identity");
        var expected = Expectation();
        var expectedView = PrototypeCandidateHandoffV2Reader.Read(valid, expected);
        Check(expectedView.RequestSha256 == expected.RequestSha256 &&
            expectedView.SourceSnapshotSha256 == expected.SourceSnapshotSha256,
            "caller-supplied request and snapshot identity");
        ThrowsExpected(valid, expected with { RequestSha256 = new string('3', 64) }, "request mismatch");
        ThrowsExpected(valid, expected with { SourceSnapshotSha256 = new string('4', 64) }, "snapshot mismatch");
        ThrowsExpected(valid, expected with { SourcePath = "emu8080.Core/Other.cs" }, "source path mismatch");
        ThrowsExpected(valid, expected with { DeclaringType = "emu8080.Core.Other" }, "declaring type mismatch");
        ThrowsExpected(valid, expected with { SourceFileSha256 = new string('6', 64) }, "source file mismatch");
        ThrowsExpected(valid, expected with { SelectedSymbolSha256 = new string('5', 64) }, "selected-symbol mismatch");
        ThrowsExpected(valid, expected with { MethodSignature = "System.Byte GetHigh(System.UInt16)" },
            "selected method mismatch");

        Throws(Fixture(status: "Engineering"), "status promotion");
        Throws(Fixture(schema: "circuitweave.hwir-prototype-handoff/v3"), "unknown handoff version");
        Throws(Fixture(bindingCandidate: new string('b', 64)), "candidate/binding mismatch");
        Throws(MutatePayload(valid, payload => payload["schema"] = "circuitweave.hwir-prototype-payload/v2"), "malformed nested payload schema");
        Throws(MutatePayload(valid, payload => payload["payloadSha256"] = new string('f', 64)), "nested payload digest mismatch");
        Throws(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(valid).Replace("\"status\":\"CandidateOnly\"", "\"status\":\"CandidateOnly\",\"status\":\"Engineering\"", StringComparison.Ordinal)), "duplicate field");
        Throws(valid.Concat(new byte[12 * 1024 * 1024]).ToArray(), "oversized envelope");
        Console.WriteLine("Prototype candidate handoff reader: valid projection and refusal vectors passed.");
    }

    private static byte[] Fixture(string schema = "circuitweave.hwir-prototype-handoff/v2", string status = "CandidateOnly",
        string? bindingCandidate = null)
    {
        byte[] design = Encoding.UTF8.GetBytes("opaque-candidate-bytes");
        string payloadSha = Hash(design);
        string candidatePayload = Json(w => { w.WriteStartObject(); w.WriteString("schema", "circuitweave.hwir-prototype-payload/v1"); w.WriteString("status", "CandidateOnly"); w.WriteString("payloadEncoding", "hwir-v0.1-candidate-json/base64"); w.WriteString("candidateDesignDigest", Candidate); w.WriteString("payloadSha256", payloadSha); w.WriteString("sourceRevision", "NotEstablished"); w.WriteString("payloadBase64", Convert.ToBase64String(design)); w.WriteEndObject(); });
        string fileSha = Hash(Encoding.UTF8.GetBytes("source"));
        const string path = "emu8080.Core/Utils.cs", type = "emu8080.Core.Utils", method = "System.Byte GetLow(System.UInt16)";
        string symbolSha = Hash(Encoding.UTF8.GetBytes(Domain + string.Join("\n", path, type, method, fileSha)));
        string binding = Json(w => { w.WriteStartObject(); w.WriteString("schema", "circuitweave.hwir-prototype-candidate-binding/v2"); w.WriteString("status", "CandidateOnly"); w.WriteString("candidateDesignDigest", bindingCandidate ?? Candidate); w.WriteString("sourceSnapshotSha256", new string('1', 64)); w.WriteString("requestSha256", new string('2', 64)); w.WriteString("producerIdentity", "core-test-producer"); w.WriteString("sourceRevision", "NotEstablished"); w.WriteString("canonicalHwirStatus", "NotRun"); w.WriteString("sourcePath", path); w.WriteString("declaringType", type); w.WriteString("methodSignature", method); w.WriteString("sourceFileSha256", fileSha); w.WriteString("selectedSymbolSha256", symbolSha); w.WriteString("roslynSymbolSha256", "NotEstablished"); w.WriteEndObject(); });
        byte[] payloadBytes = Encoding.UTF8.GetBytes(candidatePayload), bindingBytes = Encoding.UTF8.GetBytes(binding);
        return Encoding.UTF8.GetBytes(Json(w => { w.WriteStartObject(); w.WriteString("schema", schema); w.WriteString("status", status); w.WriteString("candidatePayloadSha256", Hash(payloadBytes)); w.WriteString("sourceBindingSha256", Hash(bindingBytes)); w.WriteString("candidatePayloadBase64", Convert.ToBase64String(payloadBytes)); w.WriteString("sourceBindingBase64", Convert.ToBase64String(bindingBytes)); w.WriteEndObject(); }));
    }

    private static PrototypeCandidateHandoffExpectationV2 Expectation()
    {
        const string path = "emu8080.Core/Utils.cs", type = "emu8080.Core.Utils";
        const string method = "System.Byte GetLow(System.UInt16)";
        string fileSha = Hash(Encoding.UTF8.GetBytes("source"));
        string symbolSha = Hash(Encoding.UTF8.GetBytes(Domain + string.Join("\n", path, type, method, fileSha)));
        return new PrototypeCandidateHandoffExpectationV2(new string('2', 64), new string('1', 64),
            path, type, method, fileSha, symbolSha);
    }

    private static string Json(Action<Utf8JsonWriter> write) { using var stream = new MemoryStream(); using (var writer = new Utf8JsonWriter(stream)) write(writer); return Encoding.UTF8.GetString(stream.ToArray()); }
    private static byte[] MutatePayload(byte[] envelopeBytes, Action<JsonObject> mutate)
    {
        var envelope = JsonNode.Parse(envelopeBytes)!.AsObject();
        var payloadBytes = Convert.FromBase64String(envelope["candidatePayloadBase64"]!.GetValue<string>());
        var payload = JsonNode.Parse(payloadBytes)!.AsObject();
        mutate(payload);
        payloadBytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
        envelope["candidatePayloadBase64"] = Convert.ToBase64String(payloadBytes);
        envelope["candidatePayloadSha256"] = Hash(payloadBytes);
        return Encoding.UTF8.GetBytes(envelope.ToJsonString());
    }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Throws(byte[] bytes, string label) { try { _ = PrototypeCandidateHandoffV2Reader.Read(bytes); throw new Exception("Expected refusal: " + label); } catch (InvalidDataException) { } }
    private static void ThrowsExpected(byte[] bytes, PrototypeCandidateHandoffExpectationV2 expected, string label) { try { _ = PrototypeCandidateHandoffV2Reader.Read(bytes, expected); throw new Exception("Expected refusal: " + label); } catch (InvalidDataException) { } }
    private static void Check(bool value, string label) { if (!value) throw new Exception("Failed: " + label); }
}
