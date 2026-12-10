using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>A bounded, read-only view of a V2 Prototype bundle. It makes no admission or mapping claim.</summary>
public sealed record StudioPrototypeProjectBundleV2(
    string Qualification, string RequestedMode, string EffectiveMode, string RunId,
    string RequestSha256, string CscCaptureSha256, string CandidateHandoffSha256,
    string ProducerId, string ProducerSha256, string SourceRevision,
    string SourcePath, string SourceSha256, string DeclaringType, string MethodSignature,
    string SymbolSha256, string TopModule, string CanonicalHwirSha256,
    string CandidateDesignDigest, string RtlTopModule, string EmitterReceiptSha256,
    string ProfileSha256, string RtlPath, string RtlFormat, long RtlByteLength,
    string RtlSha256, byte[] RtlBytes, string SourceToRtl);

/// <summary>Caller-owned exact-run and emitter pins. Bundle self-assertions are not trust anchors.</summary>
public sealed record StudioPrototypeProjectBundleExpectationV2(
    string RunId, string RequestSha256, string CscCaptureSha256, string CandidateHandoffSha256,
    string ProducerId, string ProducerSha256, string SourcePath, string SourceSha256,
    string DeclaringType, string MethodSignature, string SymbolSha256,
    string TopModule, string CanonicalHwirSha256, string CandidateDesignDigest,
    string RtlTopModule, string EmitterReceiptSha256, string ProfileSha256,
    string RtlPath, string RtlSha256);

/// <summary>
/// Verifies closed V2 transport fields, exact caller pins, bounded embedded bytes and their digests.
/// It does not semantically validate HWIR/RTL, establish emitter trust, or map Source to RTL.
/// </summary>
public static class CSharpHlsPrototypeProjectBundleReaderV2
{
    public const string Schema = "circuitweave.hwir-prototype-project-bundle/v2";
    public const int MaximumBundleBytes = 16 * 1024 * 1024;
    private const int MaximumSources = 4096;
    private const int MaximumSourceBytes = 2 * 1024 * 1024;
    private const int MaximumHwirBytes = 8 * 1024 * 1024;
    private const int MaximumRtlBytes = 2 * 1024 * 1024;

    public static StudioPrototypeProjectBundleV2 Read(ReadOnlyMemory<byte> bytes,
        StudioPrototypeProjectBundleExpectationV2 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (bytes.Length is < 1 or > MaximumBundleBytes) throw Refuse("Bundle is outside byte bounds.");
        ValidatePins(expected);
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 12 });
            JsonElement root = document.RootElement;
            Exact(root, "schema", "qualification", "requestedMode", "effectiveMode", "run", "sourceRevision",
                "sourceInventory", "selectedDeclaration", "designSet", "rtl", "sourceToRtl");
            if (Text(root, "schema") != Schema || Text(root, "qualification") != "CandidateOnly" ||
                Text(root, "requestedMode") != "Prototype" || Text(root, "effectiveMode") != "Prototype" ||
                Text(root, "sourceRevision") != "NotEstablished" || Text(root, "sourceToRtl") != "Unmapped")
                throw Refuse("Unsupported schema, mode, qualification, source revision, or source mapping.");

            JsonElement run = Get(root, "run");
            Exact(run, "runId", "requestSha256", "cscCaptureSha256", "candidateHandoffSha256", "producerId", "producerSha256");
            Equal(Text(run, "runId"), expected.RunId, "run id");
            Equal(Hash(run, "requestSha256"), expected.RequestSha256, "request SHA-256");
            Equal(Hash(run, "cscCaptureSha256"), expected.CscCaptureSha256, "Csc capture SHA-256");
            Equal(Hash(run, "candidateHandoffSha256"), expected.CandidateHandoffSha256, "handoff SHA-256");
            Equal(Text(run, "producerId"), expected.ProducerId, "producer identity");
            Equal(Hash(run, "producerSha256"), expected.ProducerSha256, "producer SHA-256");

            JsonElement inventory = Get(root, "sourceInventory");
            Exact(inventory, "files");
            JsonElement sources = Get(inventory, "files");
            if (sources.ValueKind != JsonValueKind.Array || sources.GetArrayLength() is < 1 or > MaximumSources)
                throw Refuse("Source inventory is absent or outside bounds.");
            int matchedSources = 0;
            foreach (JsonElement source in sources.EnumerateArray())
            {
                Exact(source, "path", "byteLength", "sha256", "contentBase64");
                string path = Text(source, "path");
                byte[] content = Decode(Text(source, "contentBase64"), MaximumSourceBytes, "source");
                if (Integer(source, "byteLength") != content.Length || Hash(content) != Hash(source, "sha256"))
                    throw Refuse("Source inventory length or digest differs from its bytes.");
                if (path == expected.SourcePath)
                {
                    matchedSources++;
                    Equal(Hash(content), expected.SourceSha256, "owned source bytes");
                }
            }
            if (matchedSources != 1) throw Refuse("Expected owned source is not unique in the inventory.");

            JsonElement declaration = Get(root, "selectedDeclaration");
            Exact(declaration, "sourcePath", "sourceSha256", "declaringType", "methodSignature", "symbolSha256", "rootModule");
            Equal(SafePath(Text(declaration, "sourcePath")), expected.SourcePath, "declaration source path");
            Equal(Hash(declaration, "sourceSha256"), expected.SourceSha256, "declaration source SHA-256");
            Equal(Text(declaration, "declaringType"), expected.DeclaringType, "owned type");
            Equal(Text(declaration, "methodSignature"), expected.MethodSignature, "owned method");
            Equal(Hash(declaration, "symbolSha256"), expected.SymbolSha256, "owned symbol SHA-256");
            Equal(Text(declaration, "rootModule"), expected.TopModule, "root module");

            JsonElement design = Get(root, "designSet");
            Exact(design, "topModule", "innerHwirBase64", "rawHwirSha256", "canonicalHwirSha256", "candidateDesignDigest", "candidatePayloadBase64");
            Equal(Text(design, "topModule"), expected.TopModule, "design top");
            byte[] hwir = Decode(Text(design, "innerHwirBase64"), MaximumHwirBytes, "HWIR");
            Equal(Hash(hwir), Hash(design, "rawHwirSha256"), "raw HWIR SHA-256");
            Equal(Hash(design, "canonicalHwirSha256"), expected.CanonicalHwirSha256, "canonical HWIR SHA-256");
            Equal(Hash(design, "candidateDesignDigest"), expected.CandidateDesignDigest, "candidate design digest");
            _ = Decode(Text(design, "candidatePayloadBase64"), MaximumHwirBytes, "candidate payload");

            JsonElement rtl = Get(root, "rtl");
            Exact(rtl, "status", "topModule", "emitterReceiptSha256", "profileSha256", "files");
            if (Text(rtl, "status") != "CandidateOnly") throw Refuse("RTL status is not CandidateOnly.");
            Equal(Text(rtl, "topModule"), expected.RtlTopModule, "RTL top");
            Equal(Text(rtl, "topModule"), expected.TopModule, "RTL/design top consistency");
            Equal(Hash(rtl, "emitterReceiptSha256"), expected.EmitterReceiptSha256, "emitter receipt pin");
            Equal(Hash(rtl, "profileSha256"), expected.ProfileSha256, "emitter profile pin");
            JsonElement files = Get(rtl, "files");
            if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() != 1)
                throw Refuse("Exactly one bounded RTL file is required.");
            JsonElement file = files[0];
            Exact(file, "path", "format", "topModule", "byteLength", "sha256", "contentBase64");
            string rtlPath = SafePath(Text(file, "path"));
            Equal(rtlPath, expected.RtlPath, "RTL path");
            string format = Text(file, "format");
            if (format != "systemverilog") throw Refuse("RTL format is unsupported.");
            string rtlTop = Text(file, "topModule");
            Equal(rtlTop, expected.RtlTopModule, "RTL file top");
            byte[] rtlBytes = Decode(Text(file, "contentBase64"), MaximumRtlBytes, "RTL");
            if (Integer(file, "byteLength") != rtlBytes.Length) throw Refuse("RTL byte length differs from its content.");
            string rtlSha = Hash(rtlBytes);
            Equal(rtlSha, Hash(file, "sha256"), "RTL content SHA-256");
            Equal(rtlSha, expected.RtlSha256, "caller-pinned RTL SHA-256");

            return new("CandidateOnly", "Prototype", "Prototype", expected.RunId,
                expected.RequestSha256, expected.CscCaptureSha256, expected.CandidateHandoffSha256,
                expected.ProducerId, expected.ProducerSha256, "NotEstablished", expected.SourcePath,
                expected.SourceSha256, expected.DeclaringType, expected.MethodSignature, expected.SymbolSha256,
                expected.TopModule, expected.CanonicalHwirSha256, expected.CandidateDesignDigest,
                expected.RtlTopModule, expected.EmitterReceiptSha256, expected.ProfileSha256,
                rtlPath, format, rtlBytes.Length, rtlSha, rtlBytes, "Unmapped");
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is JsonException or FormatException or OverflowException or ArgumentException)
        { throw Refuse("Malformed Prototype project bundle: " + ex.Message); }
    }

    private static void ValidatePins(StudioPrototypeProjectBundleExpectationV2 p)
    {
        foreach (string value in new[] { p.RequestSha256, p.CscCaptureSha256, p.CandidateHandoffSha256,
            p.ProducerSha256, p.SourceSha256, p.SymbolSha256, p.CanonicalHwirSha256,
            p.CandidateDesignDigest, p.EmitterReceiptSha256, p.ProfileSha256, p.RtlSha256 }) _ = Digest(value);
        if (string.IsNullOrWhiteSpace(p.RunId) || string.IsNullOrWhiteSpace(p.ProducerId) ||
            string.IsNullOrWhiteSpace(p.DeclaringType) || string.IsNullOrWhiteSpace(p.MethodSignature) ||
            string.IsNullOrWhiteSpace(p.TopModule) || string.IsNullOrWhiteSpace(p.RtlTopModule))
            throw Refuse("Caller-owned identity pins are incomplete.");
        _ = SafePath(p.SourcePath); _ = SafePath(p.RtlPath);
    }

    private static void Exact(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Count() != names.Length ||
            element.EnumerateObject().Select(x => x.Name).Distinct(StringComparer.Ordinal).Count() != names.Length ||
            names.Any(name => !element.TryGetProperty(name, out _)))
            throw Refuse("JSON object has missing, duplicate, or unknown fields.");
    }
    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value)
        ? value : throw Refuse("Missing property " + name + ".");
    private static string Text(JsonElement parent, string name)
    {
        JsonElement value = Get(parent, name);
        if (value.ValueKind != JsonValueKind.String) throw Refuse("Invalid text property " + name + ".");
        string? text = value.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096 || text.Any(char.IsControl)) throw Refuse("Invalid text property " + name + ".");
        return text;
    }
    private static long Integer(JsonElement parent, string name) => Get(parent, name).TryGetInt64(out long value) && value >= 0
        ? value : throw Refuse("Invalid integer property " + name + ".");
    private static string Hash(JsonElement parent, string name) => Digest(Text(parent, name));
    private static string Digest(string value) => value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
        ? value : throw Refuse("Invalid SHA-256 digest.");
    private static byte[] Decode(string value, int max, string role)
    {
        if (value.Length == 0 || value.Length > ((long)max + 2) / 3 * 4) throw Refuse(role + " exceeds byte bound.");
        byte[] data = Convert.FromBase64String(value);
        if (data.Length == 0 || data.Length > max || Convert.ToBase64String(data) != value) throw Refuse(role + " base64 is invalid or outside bounds.");
        return data;
    }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Equal(string actual, string expected, string label)
    { if (!string.Equals(actual, expected, StringComparison.Ordinal)) throw Refuse("Pinned " + label + " differs."); }
    private static string SafePath(string path)
    {
        if (path.Length is < 1 or > 4096 || Path.IsPathRooted(path) || path.Contains('\\') || path.Any(char.IsControl) ||
            path.Split('/').Any(s => s.Length == 0 || s is "." or ".." || s.Contains(':'))) throw Refuse("Unsafe relative path.");
        return path;
    }
    private static InvalidDataException Refuse(string message) => new(message);
}
