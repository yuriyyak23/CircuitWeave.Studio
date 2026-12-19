using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// A read-only view over one exact Core run. This is candidate provenance only:
/// it contains no admitted design graph or HWIR/RTL artifact.
/// </summary>
public sealed record StudioCSharpHlsCandidatePublicationV1(
    string Schema,
    string RunId,
    string Status,
    string RunManifestSha256,
    string RequestSha256,
    string SourceInventorySha256,
    string CandidateHandoffSha256,
    string CandidatePayloadSha256,
    string CandidateDesignDigest,
    string SourceSnapshotSha256,
    string ProducerIdentity,
    string SourcePath,
    string DeclaringType,
    string MethodSignature,
    string SourceFileSha256,
    string SelectedSymbolSha256,
    string SourceRevision,
    string CanonicalHwirStatus,
    string RtlStatus,
    string RtlMapping,
    string GraphAdmission);

/// <summary>Caller-owned exact-run and owned-source pins required to read a candidate projection.</summary>
public sealed record StudioCSharpHlsCandidatePublicationExpectationV1(
    string RunId,
    string RunManifestSha256,
    string RequestSha256,
    string CandidateHandoffSha256,
    string SourceSnapshotSha256,
    string SourcePath,
    string DeclaringType,
    string MethodSignature,
    string SourceFileSha256,
    string SelectedSymbolSha256);

/// <summary>
/// Joins the bounded run manifest, typed Roslyn request/result, Csc source inventory,
/// and Core handoff. It never interprets the opaque candidate payload as HWIR.
/// </summary>
public static class CSharpHlsCandidatePublicationReaderV1
{
    public const string Schema = "circuitweave.studio.csharp-hls-candidate-publication/v1";
    public const string RunManifestSchema = "circuitweave.8080-captured-run/v7";
    public const string CscInputCaptureSchema = "circuitweave.8080-csc-input-capture/v1";
    public const string RoslynResultSchema = "circuitweave.8080-roslyn-candidate-result/v2";
    public const int MaximumRunManifestBytes = 2 * 1024 * 1024;
    public const int MaximumRequestBytes = 2 * 1024 * 1024;
    public const int MaximumCscInputCaptureBytes = 4 * 1024 * 1024;
    public const int MaximumRoslynResultBytes = 2 * 1024 * 1024;

    public static StudioCSharpHlsCandidatePublicationV1 Read(
        ReadOnlyMemory<byte> runManifestBytes,
        ReadOnlyMemory<byte> requestBytes,
        ReadOnlyMemory<byte> cscInputCaptureBytes,
        ReadOnlyMemory<byte> roslynResultBytes,
        ReadOnlyMemory<byte> candidateHandoffBytes,
        StudioCSharpHlsCandidatePublicationExpectationV1 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Bound(runManifestBytes, MaximumRunManifestBytes, "run manifest");
        Bound(requestBytes, MaximumRequestBytes, "Roslyn request");
        Bound(cscInputCaptureBytes, MaximumCscInputCaptureBytes, "Csc input capture");
        Bound(roslynResultBytes, MaximumRoslynResultBytes, "Roslyn result");
        Bound(candidateHandoffBytes, 12 * 1024 * 1024, "candidate handoff");
        ValidateExpected(expected);

        // ReadOnlyMemory may still be backed by caller-owned mutable storage.
        // Hash and parse the same private bounded copies.
        runManifestBytes = runManifestBytes.ToArray();
        requestBytes = requestBytes.ToArray();
        cscInputCaptureBytes = cscInputCaptureBytes.ToArray();
        roslynResultBytes = roslynResultBytes.ToArray();
        candidateHandoffBytes = candidateHandoffBytes.ToArray();

        string manifestSha = Sha256(runManifestBytes.Span);
        string requestSha = Sha256(requestBytes.Span);
        string cscInputsSha = Sha256(cscInputCaptureBytes.Span);
        string resultSha = Sha256(roslynResultBytes.Span);
        string handoffSha = Sha256(candidateHandoffBytes.Span);
        RequireEqual(manifestSha, expected.RunManifestSha256, "run manifest pin differs from caller-owned identity");
        RequireEqual(requestSha, expected.RequestSha256, "request pin differs from caller-owned identity");
        RequireEqual(handoffSha, expected.CandidateHandoffSha256, "handoff pin differs from caller-owned identity");

        using JsonDocument manifestDocument = Parse(runManifestBytes, "run manifest");
        using JsonDocument requestDocument = Parse(requestBytes, "Roslyn request");
        using JsonDocument captureDocument = Parse(cscInputCaptureBytes, "Csc input capture");
        using JsonDocument resultDocument = Parse(roslynResultBytes, "Roslyn result");
        JsonElement manifest = manifestDocument.RootElement;
        JsonElement request = requestDocument.RootElement;
        JsonElement capture = captureDocument.RootElement;
        JsonElement result = resultDocument.RootElement;
        Object(manifest, "run manifest"); Object(request, "Roslyn request");
        Object(capture, "Csc input capture"); Object(result, "Roslyn result");

        if (Text(manifest, "schema") != RunManifestSchema || Text(manifest, "runId") != expected.RunId)
            throw Refuse("Run manifest version or run identity differs from the exact candidate request.");
        Link(manifest, "cscInputs", "csc-inputs/csc-input-capture.json", cscInputsSha);
        Link(manifest, "roslynResult", "roslyn-result.json", resultSha);
        Link(manifest, "candidateHandoff", "candidate-handoff.json", handoffSha);
        JsonElement manifestHandoff = Property(manifest, "candidateHandoff");
        if (Integer(manifestHandoff, "bytes") != candidateHandoffBytes.Length ||
            Text(manifestHandoff, "status") != "CandidateOnly" ||
            Text(manifestHandoff, "canonicalHwirStatus") != "NotRun" ||
            Text(manifestHandoff, "sourceRevision") != "NotEstablished")
            throw Refuse("Run manifest promotes or misstates the candidate handoff status.");

        if (Text(capture, "schema") != CscInputCaptureSchema)
            throw Refuse("Csc input capture schema version is unsupported.");
        RequireEqual(Text(capture, "projectSha256"), Text(Property(manifest, "project"), "sha256"),
            "Csc input capture project differs from the run manifest");
        RequireSourceInventory(capture, expected);

        if (Text(result, "schema") != RoslynResultSchema || !Boolean(result, "candidateOnly") ||
            Text(result, "candidateStatus") != "CandidateOnly" ||
            Text(result, "canonicalHwirStatus") != "NotRun" ||
            Text(result, "sourceRevision") != "NotEstablished")
            throw Refuse("Roslyn result is not a non-promotable CandidateOnly result.");
        RequireEqual(Text(result, "requestSha256"), requestSha, "Roslyn result request digest differs");
        JsonElement resultHandoff = Property(result, "candidateHandoff");
        Link(result, "candidateHandoff", "candidate-handoff.json", handoffSha);
        if (Text(resultHandoff, "schema") != PrototypeCandidateHandoffV2Reader.Schema ||
            Integer(resultHandoff, "bytes") != candidateHandoffBytes.Length ||
            Text(resultHandoff, "status") != "CandidateOnly" ||
            Text(resultHandoff, "canonicalHwirStatus") != "NotRun" ||
            Text(resultHandoff, "sourceRevision") != "NotEstablished")
            throw Refuse("Roslyn result handoff link has an unsupported version or promoted status.");

        RequireRequestRoot(request, expected);
        PrototypeCandidateHandoffViewV2 handoff = PrototypeCandidateHandoffV2Reader.Read(
            candidateHandoffBytes.Span,
            new(expected.RequestSha256, expected.SourceSnapshotSha256, expected.SourcePath,
                expected.DeclaringType, expected.MethodSignature, expected.SourceFileSha256,
                expected.SelectedSymbolSha256));
        RequireEqual(Text(result, "candidateDesignDigest"), handoff.CandidateDesignDigest,
            "Core handoff candidate digest differs from the Roslyn result");
        return new(Schema, expected.RunId, "CandidateOnly", manifestSha, requestSha, cscInputsSha, handoffSha,
            handoff.CandidatePayloadSha256, handoff.CandidateDesignDigest, handoff.SourceSnapshotSha256,
            handoff.ProducerIdentity, handoff.SourcePath, handoff.DeclaringType, handoff.MethodSignature,
            handoff.SourceFileSha256, handoff.SelectedSymbolSha256, "NotEstablished", "NotRun", "NotRun",
            "Unmapped", "NotPerformed");
    }

    private static void RequireSourceInventory(JsonElement capture,
        StudioCSharpHlsCandidatePublicationExpectationV1 expected)
    {
        JsonElement sources = Property(capture, "sourceInputs");
        if (sources.ValueKind != JsonValueKind.Array || sources.GetArrayLength() is < 1 or > 4096)
            throw Refuse("Csc source inventory is absent or outside bounds.");
        int matches = 0;
        foreach (JsonElement source in sources.EnumerateArray())
        {
            Object(source, "Csc source inventory row");
            string path = Text(source, "Path");
            string digest = Digest(Text(source, "Sha256"));
            long length = Integer(source, "bytes");
            if (length <= 0) throw Refuse("Csc source inventory contains an empty source row.");
            if (!string.Equals(path, expected.SourcePath, StringComparison.Ordinal)) continue;
            matches++;
            RequireEqual(digest, expected.SourceFileSha256,
                "owned source digest differs from the Csc source inventory");
        }
        if (matches != 1) throw Refuse("Owned source path is not unique in the Csc source inventory.");
    }

    private static void RequireRequestRoot(JsonElement request,
        StudioCSharpHlsCandidatePublicationExpectationV1 expected)
    {
        string symbol = expected.DeclaringType + "." + expected.MethodSignature;
        RequireArrayContains(request, "SourcePaths", expected.SourcePath);
        RequireArrayContains(request, "OwnedBodyReferences", symbol);
        RequireArrayContains(request, "RootSelectors", symbol);
        _ = Digest(Text(request, "SourceInputsDigest"));
    }

    private static void RequireArrayContains(JsonElement parent, string name, string expected)
    {
        JsonElement value = Property(parent, name);
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is < 1 or > 4096 ||
            value.EnumerateArray().Count(item => item.ValueKind == JsonValueKind.String &&
                string.Equals(item.GetString(), expected, StringComparison.Ordinal)) != 1)
            throw Refuse("Roslyn request does not uniquely bind the expected " + name + " entry.");
    }

    private static void Link(JsonElement parent, string name, string expectedPath, string digest)
    {
        JsonElement link = Property(parent, name);
        Object(link, name + " link");
        if (Text(link, "path") != expectedPath || !SafeRelativePath(Text(link, "path")) ||
            !EqualDigest(Digest(Text(link, "sha256")), digest))
            throw Refuse(name + " link path or digest differs from the exact run bundle.");
    }

    private static bool SafeRelativePath(string value) => value.Length is > 0 and <= 256 &&
        !Path.IsPathRooted(value) && !value.Contains('\\') && !value.Any(char.IsControl) &&
        value.Split('/').All(segment => segment.Length > 0 && segment is not ("." or "..") && !segment.Contains(':'));

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes, string role)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 }); }
        catch (JsonException ex) { throw Refuse(role + " JSON is malformed: " + ex.Message); }
        try { Unique(document.RootElement, 0); return document; }
        catch { document.Dispose(); throw; }
    }

    private static void Unique(JsonElement element, int depth)
    {
        if (depth > 32) throw Refuse("JSON nesting exceeds the candidate reader bound.");
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw Refuse("Duplicate JSON property: " + property.Name);
                Unique(property.Value, depth + 1);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray()) Unique(child, depth + 1);
    }

    private static void ValidateExpected(StudioCSharpHlsCandidatePublicationExpectationV1 value)
    {
        if (string.IsNullOrWhiteSpace(value.RunId) || value.RunId.Length > 128 || value.RunId.Any(char.IsControl) ||
            !SafeDigest(value.RunManifestSha256) || !SafeDigest(value.RequestSha256) ||
            !SafeDigest(value.CandidateHandoffSha256) || !SafeDigest(value.SourceSnapshotSha256) ||
            !SafeDigest(value.SourceFileSha256) || !SafeDigest(value.SelectedSymbolSha256) ||
            !SafeSourcePath(value.SourcePath) || string.IsNullOrWhiteSpace(value.DeclaringType) ||
            value.DeclaringType.Length > 1024 || value.DeclaringType.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(value.MethodSignature) || value.MethodSignature.Length > 2048 ||
            value.MethodSignature.Any(char.IsControl))
            throw Refuse("Caller-owned candidate identity pins are invalid.");
    }

    private static bool SafeSourcePath(string value) => value.Length is > 0 and <= 4096 &&
        !Path.IsPathRooted(value) && !value.Contains('\\') && !value.Any(char.IsControl) &&
        value.Split('/').All(segment => segment.Length > 0 && segment is not ("." or "..") && !segment.Contains(':'));

    private static void Bound(ReadOnlyMemory<byte> bytes, int max, string role)
    {
        if (bytes.Length is < 1 || bytes.Length > max) throw Refuse(role + " exceeds its byte bound.");
    }

    private static void Object(JsonElement value, string role)
    {
        if (value.ValueKind != JsonValueKind.Object) throw Refuse(role + " must be a JSON object.");
    }

    private static JsonElement Property(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out JsonElement result)) throw Refuse("Missing JSON property: " + name);
        return result;
    }

    private static string Text(JsonElement value, string name)
    {
        JsonElement property = Property(value, name);
        if (property.ValueKind != JsonValueKind.String)
            throw Refuse("Invalid JSON text property: " + name);
        string? text = property.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096 || text.Any(char.IsControl))
            throw Refuse("Invalid JSON text property: " + name);
        return text;
    }

    private static long Integer(JsonElement value, string name)
    {
        if (!Property(value, name).TryGetInt64(out long result)) throw Refuse("Invalid JSON integer property: " + name);
        return result;
    }

    private static bool Boolean(JsonElement value, string name)
    {
        JsonElement property = Property(value, name);
        if (property.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw Refuse("Invalid JSON Boolean property: " + name);
        return property.GetBoolean();
    }

    private static string Digest(string value)
    {
        if (!SafeDigest(value)) throw Refuse("Invalid SHA-256 digest.");
        return value.ToLowerInvariant();
    }

    private static bool SafeDigest(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool EqualDigest(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static void RequireEqual(string left, string right, string message)
    { if (!EqualDigest(left, right)) throw Refuse(message + "."); }
    private static InvalidDataException Refuse(string message) => new("Candidate publication refused: " + message);
}
