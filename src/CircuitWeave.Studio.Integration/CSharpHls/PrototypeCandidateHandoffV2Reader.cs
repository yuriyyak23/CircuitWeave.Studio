using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// A read-only view of the Core Prototype handoff. This reader verifies the
/// bounded transport and source-binding identity only. It does not expose a
/// design graph, revalidate candidate semantics, or establish canonical HWIR.
/// </summary>
public sealed record PrototypeCandidateHandoffViewV2(
    string Status,
    string CandidateDesignDigest,
    string CandidatePayloadSha256,
    string SourceSnapshotSha256,
    string RequestSha256,
    string ProducerIdentity,
    string SourceRevision,
    string CanonicalHwirStatus,
    string SourcePath,
    string DeclaringType,
    string MethodSignature,
    string SourceFileSha256,
    string SelectedSymbolSha256,
    string RoslynSymbolSha256,
    string SemanticValidation);

/// <summary>Caller-owned identity expected from the request and captured source.</summary>
public sealed record PrototypeCandidateHandoffExpectationV2(
    string RequestSha256,
    string SourceSnapshotSha256,
    string SourcePath,
    string DeclaringType,
    string MethodSignature,
    string SourceFileSha256,
    string SelectedSymbolSha256);

public static class PrototypeCandidateHandoffV2Reader
{
    public const string Schema = "circuitweave.hwir-prototype-handoff/v2";
    private const string PayloadSchema = "circuitweave.hwir-prototype-payload/v1";
    private const string PayloadEncoding = "hwir-v0.1-candidate-json/base64";
    private const string BindingSchema = "circuitweave.hwir-prototype-candidate-binding/v2";
    private const string SymbolDomain = "CircuitWeave/HWIR/prototype-owned-symbol/v1\n";
    private const int MaxEnvelopeBytes = 12 * 1024 * 1024;
    private const int MaxPayloadBytes = 8 * 1024 * 1024 + 4096;
    private const int MaxBindingBytes = 16 * 1024;

    public static PrototypeCandidateHandoffViewV2 Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxEnvelopeBytes) throw Refuse("Envelope size is outside bounds.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = doc.RootElement;
            RequireObject(root, 6, "handoff");
            string schema = String(root, "schema");
            string status = String(root, "status");
            string payloadSha = String(root, "candidatePayloadSha256");
            string bindingSha = String(root, "sourceBindingSha256");
            byte[] payloadBytes = DecodeBase64(String(root, "candidatePayloadBase64"), MaxPayloadBytes, "candidate payload");
            byte[] bindingBytes = DecodeBase64(String(root, "sourceBindingBase64"), MaxBindingBytes, "source binding");
            if (schema != Schema || status != "CandidateOnly" || !Digest(payloadSha) || !Digest(bindingSha) ||
                Sha256(payloadBytes) != payloadSha || Sha256(bindingBytes) != bindingSha)
                throw Refuse("Handoff schema, status, or digest binding is invalid.");
            if (!SerializeHandoff(schema, status, payloadSha, bindingSha,
                    Convert.ToBase64String(payloadBytes), Convert.ToBase64String(bindingBytes)).AsSpan().SequenceEqual(bytes))
                throw Refuse("Handoff is not canonical JSON.");

            (string CandidateDigest, string PayloadSha) payload = ReadPayload(payloadBytes);
            (string CandidateDigest, string SourceSnapshotSha, string RequestSha, string Producer, string SourcePath, string DeclaringType, string MethodSignature, string SourceFileSha, string SelectedSymbolSha, string RoslynSymbolSha) binding = ReadBinding(bindingBytes);
            if (payload.CandidateDigest != binding.CandidateDigest)
                throw Refuse("Candidate payload and source binding identities differ.");

            return new("CandidateOnly", payload.CandidateDigest, payload.PayloadSha,
                binding.SourceSnapshotSha, binding.RequestSha, binding.Producer, "NotEstablished", "NotRun",
                binding.SourcePath, binding.DeclaringType, binding.MethodSignature, binding.SourceFileSha,
                binding.SelectedSymbolSha, binding.RoslynSymbolSha, "NotPerformedByStudio");
        }
        catch (InvalidDataException) { throw; }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException or OverflowException)
        {
            throw Refuse("Malformed candidate handoff: " + e.Message);
        }
    }

    public static PrototypeCandidateHandoffViewV2 Read(ReadOnlySpan<byte> bytes,
        PrototypeCandidateHandoffExpectationV2 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!Digest(expected.RequestSha256) || !Digest(expected.SourceSnapshotSha256) ||
            !Digest(expected.SourceFileSha256) || !Digest(expected.SelectedSymbolSha256))
            throw Refuse("Expected request, snapshot, source, and symbol pins must be SHA-256 digests.");
        PrototypeCandidateHandoffViewV2 view = Read(bytes);
        if (view.RequestSha256 != expected.RequestSha256 ||
            view.SourceSnapshotSha256 != expected.SourceSnapshotSha256 ||
            view.SourcePath != expected.SourcePath || view.DeclaringType != expected.DeclaringType ||
            view.MethodSignature != expected.MethodSignature ||
            view.SourceFileSha256 != expected.SourceFileSha256 ||
            view.SelectedSymbolSha256 != expected.SelectedSymbolSha256)
            throw Refuse("Candidate handoff does not match the caller-owned request and source identity.");
        return view;
    }

    private static (string CandidateDigest, string PayloadSha) ReadPayload(byte[] bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4 });
        JsonElement root = doc.RootElement;
        RequireObject(root, 7, "candidate payload");
        string schema = String(root, "schema"), status = String(root, "status");
        string encoding = String(root, "payloadEncoding"), candidateDigest = String(root, "candidateDesignDigest");
        string payloadSha = String(root, "payloadSha256"), sourceRevision = String(root, "sourceRevision");
        byte[] designBytes = DecodeBase64(String(root, "payloadBase64"), 8 * 1024 * 1024, "design payload");
        if (schema != PayloadSchema || status != "CandidateOnly" || encoding != PayloadEncoding ||
            sourceRevision != "NotEstablished" || !Digest(candidateDigest) || !Digest(payloadSha) || Sha256(designBytes) != payloadSha)
            throw Refuse("Candidate payload identity, status, encoding, or digest is invalid.");
        if (!SerializePayload(schema, status, encoding, candidateDigest, payloadSha, sourceRevision,
                Convert.ToBase64String(designBytes)).AsSpan().SequenceEqual(bytes))
            throw Refuse("Candidate payload envelope is not canonical JSON.");
        return (candidateDigest, payloadSha);
    }

    private static (string CandidateDigest, string SourceSnapshotSha, string RequestSha, string Producer,
        string SourcePath, string DeclaringType, string MethodSignature, string SourceFileSha,
        string SelectedSymbolSha, string RoslynSymbolSha) ReadBinding(byte[] bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4 });
        JsonElement root = doc.RootElement;
        RequireObject(root, 14, "source binding");
        string schema = String(root, "schema"), status = String(root, "status");
        string candidateDigest = String(root, "candidateDesignDigest");
        string sourceSnapshot = String(root, "sourceSnapshotSha256"), request = String(root, "requestSha256");
        string producer = String(root, "producerIdentity"), sourceRevision = String(root, "sourceRevision");
        string hwirStatus = String(root, "canonicalHwirStatus"), sourcePath = String(root, "sourcePath");
        string declaringType = String(root, "declaringType"), method = String(root, "methodSignature");
        string sourceFileSha = String(root, "sourceFileSha256"), selectedSymbolSha = String(root, "selectedSymbolSha256");
        string roslynSymbolSha = String(root, "roslynSymbolSha256");
        if (schema != BindingSchema || status != "CandidateOnly" || sourceRevision != "NotEstablished" || hwirStatus != "NotRun" ||
            !Digest(candidateDigest) || !Digest(sourceSnapshot) || !Digest(request) || !Digest(sourceFileSha) ||
            !Digest(selectedSymbolSha) || !(roslynSymbolSha == "NotEstablished" || Digest(roslynSymbolSha)) ||
            !Text(producer, 512) || producer.Any(char.IsControl) || !Text(sourcePath, 2048) ||
            !Text(declaringType, 1024) || !Text(method, 2048))
            throw Refuse("Source binding identity or non-promotable status is invalid.");
        string symbolInput = SymbolDomain + string.Join("\n", sourcePath, declaringType, method, sourceFileSha);
        string expectedSymbol = Sha256(Encoding.UTF8.GetBytes(symbolInput));
        if (expectedSymbol != selectedSymbolSha) throw Refuse("Selected symbol digest does not bind source identity.");
        if (!SerializeBinding(schema, status, candidateDigest, sourceSnapshot, request, producer, sourceRevision,
                hwirStatus, sourcePath, declaringType, method, sourceFileSha, selectedSymbolSha, roslynSymbolSha)
            .AsSpan().SequenceEqual(bytes))
            throw Refuse("Source binding is not canonical JSON.");
        return (candidateDigest, sourceSnapshot, request, producer, sourcePath, declaringType, method,
            sourceFileSha, selectedSymbolSha, roslynSymbolSha);
    }

    private static void RequireObject(JsonElement value, int count, string label)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != count)
            throw Refuse($"{label} must contain exactly {count} properties.");
    }

    private static string String(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) &&
        item.ValueKind == JsonValueKind.String ? item.GetString()! : throw Refuse($"Missing or invalid {name}.");

    private static byte[] DecodeBase64(string text, int maxBytes, string label)
    {
        if (string.IsNullOrEmpty(text) || text.Length > ((long)maxBytes + 2) / 3 * 4)
            throw Refuse($"{label} is outside bounds.");
        byte[] value = Convert.FromBase64String(text);
        if (value.Length == 0 || value.Length > maxBytes || Convert.ToBase64String(value) != text)
            throw Refuse($"{label} encoding or size is invalid.");
        return value;
    }

    private static byte[] SerializeHandoff(string schema, string status, string payloadSha, string bindingSha,
        string payload, string binding) => Write(w => { w.WriteStartObject(); w.WriteString("schema", schema); w.WriteString("status", status); w.WriteString("candidatePayloadSha256", payloadSha); w.WriteString("sourceBindingSha256", bindingSha); w.WriteString("candidatePayloadBase64", payload); w.WriteString("sourceBindingBase64", binding); w.WriteEndObject(); });
    private static byte[] SerializePayload(string schema, string status, string encoding, string candidateDigest,
        string payloadSha, string sourceRevision, string payload) => Write(w => { w.WriteStartObject(); w.WriteString("schema", schema); w.WriteString("status", status); w.WriteString("payloadEncoding", encoding); w.WriteString("candidateDesignDigest", candidateDigest); w.WriteString("payloadSha256", payloadSha); w.WriteString("sourceRevision", sourceRevision); w.WriteString("payloadBase64", payload); w.WriteEndObject(); });
    private static byte[] SerializeBinding(string schema, string status, string candidateDigest, string sourceSnapshot,
        string request, string producer, string sourceRevision, string hwirStatus, string sourcePath,
        string declaringType, string method, string sourceFileSha, string selectedSymbolSha, string roslynSymbolSha) =>
        Write(w => { w.WriteStartObject(); w.WriteString("schema", schema); w.WriteString("status", status); w.WriteString("candidateDesignDigest", candidateDigest); w.WriteString("sourceSnapshotSha256", sourceSnapshot); w.WriteString("requestSha256", request); w.WriteString("producerIdentity", producer); w.WriteString("sourceRevision", sourceRevision); w.WriteString("canonicalHwirStatus", hwirStatus); w.WriteString("sourcePath", sourcePath); w.WriteString("declaringType", declaringType); w.WriteString("methodSignature", method); w.WriteString("sourceFileSha256", sourceFileSha); w.WriteString("selectedSymbolSha256", selectedSymbolSha); w.WriteString("roslynSymbolSha256", roslynSymbolSha); w.WriteEndObject(); });
    private static byte[] Write(Action<Utf8JsonWriter> write) { using MemoryStream stream = new MemoryStream(); using (Utf8JsonWriter writer = new Utf8JsonWriter(stream)) write(writer); return stream.ToArray(); }
    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Digest(string value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Text(string value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
    private static InvalidDataException Refuse(string message) => new(message);
}
