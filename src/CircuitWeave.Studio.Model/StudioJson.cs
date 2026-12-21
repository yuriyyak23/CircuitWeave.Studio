using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.Model;

/// <summary>
/// Strict wire-level admission of the two Studio v1 JSON documents. Schemas are
/// published for interoperability; this preflight is mandatory for untrusted bytes.
/// It deliberately does not admit HWIR, source maps, or verification evidence.
/// </summary>
public static class StudioJson
{
    public const int MaxProjectBytes = 4 * 1024 * 1024;
    public const int MaxGraphBytes = 16 * 1024 * 1024;
    public const int MaxDepth = 32;
    private const int MaxStringChars = 65_536;
    private const int MaxTokens = 2_000_000;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        JsonSerializerOptions options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            NumberHandling = JsonNumberHandling.Strict,
            WriteIndented = true,
            MaxDepth = MaxDepth,
            AllowTrailingCommas = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new ExactCamelCaseEnumConverterFactory());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    /// <summary>
    /// Validate raw UTF-8, duplicate decoded property names (including escaped
    /// names), nesting, field shapes, enum wire format and bounded strings before
    /// creating a DTO. Every rejection is atomic; callers receive no partial DTO.
    /// </summary>
    public static T DeserializeStrict<T>(ReadOnlyMemory<byte> utf8,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool project = typeof(T) == typeof(StudioProjectManifest);
        if (!project && typeof(T) != typeof(StudioGraphSnapshot))
            throw new NotSupportedException("Strict Studio JSON admission supports only project/v1 and graph/v1.");

        int limit = project ? MaxProjectBytes : MaxGraphBytes;
        if (utf8.Length == 0 || utf8.Length > limit)
            throw new JsonException($"Studio JSON must contain 1..{limit} bytes.");
        if (utf8.Span.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new JsonException("UTF-8 BOM is not permitted in Studio JSON.");
        try { StrictUtf8.GetCharCount(utf8.Span); }
        catch (DecoderFallbackException ex) { throw new JsonException("Invalid UTF-8.", ex); }

        try { ScanTokens(utf8.Span, cancellationToken); }
        catch (InvalidOperationException ex)
        {
            // Utf8JsonReader.GetString throws this for unpaired escaped UTF-16
            // surrogates; malformed input must never escape the load-result gate.
            throw new JsonException("Invalid escaped Unicode sequence.", ex);
        }
        using JsonDocument document = JsonDocument.Parse(utf8, new JsonDocumentOptions
        {
            MaxDepth = MaxDepth,
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow
        });
        cancellationToken.ThrowIfCancellationRequested();
        if (project) ValidateProjectShape(document.RootElement, cancellationToken);
        else ValidateGraphShape(document.RootElement, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return JsonSerializer.Deserialize<T>(utf8.Span, Options)
            ?? throw new JsonException("Studio JSON document is null.");
    }

    private static void ScanTokens(ReadOnlySpan<byte> utf8,
        CancellationToken cancellationToken)
    {
        Utf8JsonReader reader = new Utf8JsonReader(utf8, new JsonReaderOptions
        {
            MaxDepth = MaxDepth,
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow
        });
        Stack<HashSet<string>> objects = new Stack<HashSet<string>>();
        int tokens = 0;
        while (reader.Read())
        {
            if (++tokens > MaxTokens) throw new JsonException("JSON token budget exceeded.");
            if ((tokens & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    objects.Push(new HashSet<string>(StringComparer.Ordinal));
                    break;
                case JsonTokenType.EndObject:
                    objects.Pop();
                    break;
                case JsonTokenType.PropertyName:
                    string key = reader.GetString()!;
                    CheckText(key, 256, false, "JSON property name");
                    if (objects.Count == 0 || !objects.Peek().Add(key))
                        throw new JsonException("Duplicate decoded JSON property: " + key);
                    break;
                case JsonTokenType.String:
                    CheckText(reader.GetString()!, MaxStringChars, false, "JSON string");
                    break;
            }
        }
    }

    private static void ValidateProjectShape(JsonElement root,
        CancellationToken cancellationToken)
    {
        Fields(root, ["schemaVersion", "projectId", "title", "artifacts"],
            ["defaultGraphArtifactId"], "project");
        Version(root, StudioContractVersions.Project);
        RequiredString(root, "projectId", 256);
        RequiredString(root, "title", 4096);
        NullableString(root, "defaultGraphArtifactId", 256);
        JsonElement artifacts = Array(root, "artifacts", 10_000);
        int artifactCount = 0;
        foreach (JsonElement artifact in artifacts.EnumerateArray())
        {
            if ((++artifactCount & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            Fields(artifact, ["id", "kind", "relativePath"],
                ["sha256", "byteLength", "mediaType"], "artifact");
            RequiredString(artifact, "id", 256);
            RequiredString(artifact, "kind", 64);
            CheckEnum<StudioArtifactKind>(artifact.GetProperty("kind"));
            string path = RequiredString(artifact, "relativePath", 4096);
            if (!IsSafeRelativePath(path))
                throw new JsonException("Artifact path must be a simple relative local path.");
            string? sha = NullableString(artifact, "sha256", 64);
            if (sha is not null && (sha.Length != 64 ||
                sha.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
                throw new JsonException("Artifact sha256 must be 64 lowercase hex characters.");
            NullableInteger(artifact, "byteLength", 0, long.MaxValue);
            NullableString(artifact, "mediaType", 256);
            if ((path.StartsWith("snapshots/", StringComparison.Ordinal) ||
                 path.StartsWith("snapshots\\", StringComparison.Ordinal)) &&
                (sha is null || !HasNonNull(artifact, "byteLength")))
                throw new JsonException("Immutable snapshots require sha256 and byteLength.");
        }
    }

    private static void ValidateGraphShape(JsonElement root,
        CancellationToken cancellationToken)
    {
        string version = RequiredString(root, "schemaVersion", 64);
        bool hierarchy = version == StudioContractVersions.GraphV2;
        if (!hierarchy && version != StudioContractVersions.Graph)
            throw new JsonException("Unsupported graph schema.");
        Fields(root, hierarchy
                ? ["schemaVersion", "snapshotId", "topModuleId", "title", "nodes", "edges", "hierarchy"]
                : ["schemaVersion", "snapshotId", "topModuleId", "title", "nodes", "edges"],
            ["provenance", "trust", "notice"], "graph");
        if (hierarchy) ValidateHierarchyShape(root.GetProperty("hierarchy"), cancellationToken);
        RequiredString(root, "snapshotId", 256);
        RequiredString(root, "topModuleId", 256);
        RequiredString(root, "title", 4096);
        NullableString(root, "notice", 16_384);
        if (HasNonNull(root, "trust"))
            CheckEnum<StudioDocumentTrust>(root.GetProperty("trust"));
        else if (root.TryGetProperty("trust", out _))
            throw new JsonException("Graph trust cannot be null.");
        if (HasNonNull(root, "provenance"))
        {
            JsonElement provenance = root.GetProperty("provenance");
            Fields(provenance, [], ["sourceDigest", "bindingsLockDigest", "hwirDigest",
                "rtlDigest", "toolchainDigest", "verificationDigest"], "provenance");
            foreach (string? field in new[] { "sourceDigest", "bindingsLockDigest", "hwirDigest",
                         "rtlDigest", "toolchainDigest", "verificationDigest" })
                NullableString(provenance, field, 256);
        }

        JsonElement nodes = Array(root, "nodes", 500_000);
        int nodeCount = 0;
        foreach (JsonElement node in nodes.EnumerateArray())
        {
            if ((++nodeCount & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            Fields(node, ["id", "displayName", "kind"],
                ["moduleId", "width", "source", "properties"], "node");
            RequiredString(node, "id", 256);
            RequiredString(node, "displayName", 4096, allowEmpty: true);
            RequiredString(node, "kind", 64);
            CheckEnum<StudioGraphNodeKind>(node.GetProperty("kind"));
            NullableString(node, "moduleId", 256);
            NullableString(node, "width", 256);
            if (HasNonNull(node, "source"))
            {
                JsonElement source = node.GetProperty("source");
                Fields(source, ["repository", "commit", "relativePath"],
                    ["line", "column", "symbol"], "source");
                RequiredString(source, "repository", 4096);
                RequiredString(source, "commit", 256);
                RequiredString(source, "relativePath", 4096);
                NullableInteger(source, "line", 1, int.MaxValue);
                NullableInteger(source, "column", 1, int.MaxValue);
                NullableString(source, "symbol", 4096);
            }
            if (HasNonNull(node, "properties"))
            {
                JsonElement properties = node.GetProperty("properties");
                if (properties.ValueKind != JsonValueKind.Object ||
                    properties.EnumerateObject().Count() > 512)
                    throw new JsonException("Node properties must be a bounded string map.");
                foreach (JsonProperty pair in properties.EnumerateObject())
                    ExpectString(pair.Value, 4096, allowEmpty: true, "property value");
            }
        }
        JsonElement edges = Array(root, "edges", 1_500_000);
        int edgeCount = 0;
        foreach (JsonElement edge in edges.EnumerateArray())
        {
            if ((++edgeCount & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            Fields(edge, ["id", "fromId", "toId", "kind"], ["label"], "edge");
            RequiredString(edge, "id", 256);
            RequiredString(edge, "fromId", 256);
            RequiredString(edge, "toId", 256);
            RequiredString(edge, "kind", 64);
            CheckEnum<StudioGraphEdgeKind>(edge.GetProperty("kind"));
            NullableString(edge, "label", 4096);
        }
    }

    private static void ValidateHierarchyShape(JsonElement hierarchy, CancellationToken token)
    {
        Fields(hierarchy, ["scope", "topInstancePathId", "instances", "portBindings", "channels"], [], "hierarchy");
        RequiredString(hierarchy, "scope", 64);
        RequiredString(hierarchy, "topInstancePathId", 256);
        JsonElement instances = Array(hierarchy, "instances", 4096);
        JsonElement bindings = Array(hierarchy, "portBindings", 65536);
        JsonElement channels = Array(hierarchy, "channels", 65536);
        if (instances.GetArrayLength() == 0 || (long)bindings.GetArrayLength() + channels.GetArrayLength() > 65536)
            throw new JsonException("Graph hierarchy exceeds its occurrence or combined row limit.");
        foreach (JsonElement item in instances.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Fields(item, ["instancePathId", "moduleId"], ["parentInstancePathId", "instanceId", "ipBindingId"], "hierarchy instance");
            RequiredString(item, "instancePathId", 256);
            RequiredString(item, "moduleId", 256);
            foreach (string field in new[] { "parentInstancePathId", "instanceId", "ipBindingId" })
                NullableString(item, field, 256);
        }
        foreach (JsonElement item in bindings.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Fields(item, ["parentInstancePathId", "instancePathId", "portId", "parentSignalId", "disposition"],
                ["direction", "width", "signedness", "fourState", "signalKind"], "hierarchy port");
            foreach (string field in new[] { "parentInstancePathId", "instancePathId", "portId", "parentSignalId", "disposition" })
                RequiredString(item, field, 256);
            foreach (string field in new[] { "direction", "signedness", "signalKind" }) NullableString(item, field, 256);
            NullableInteger(item, "width", 1, 1_000_000);
            if (item.TryGetProperty("fourState", out JsonElement four) &&
                four.ValueKind is not (JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False))
                throw new JsonException("Invalid hierarchy port state.");
        }
        foreach (JsonElement item in channels.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Fields(item, ["instancePathId", "logicalNodeId", "validSignalId", "readySignalId", "clockDomain",
                "payloadWidth", "signedness", "fourState"], [], "hierarchy channel");
            foreach (string field in new[] { "instancePathId", "logicalNodeId", "validSignalId", "readySignalId", "clockDomain", "signedness" })
                RequiredString(item, field, 256);
            NullableInteger(item, "payloadWidth", 1, 1_000_000);
            if (item.GetProperty("payloadWidth").ValueKind != JsonValueKind.Number ||
                item.GetProperty("fourState").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new JsonException("Invalid hierarchy channel type.");
        }
    }

    private static void Fields(JsonElement value, string[] required, string[] optional, string type)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new JsonException(type + " must be an object.");
        foreach (JsonProperty field in value.EnumerateObject())
            if (!required.Contains(field.Name, StringComparer.Ordinal) &&
                !optional.Contains(field.Name, StringComparer.Ordinal))
                throw new JsonException("Unknown " + type + " property: " + field.Name);
        foreach (string name in required)
            if (!value.TryGetProperty(name, out _))
                throw new JsonException("Missing " + type + " property: " + name);
    }

    private static void Version(JsonElement root, string expected)
    {
        if (RequiredString(root, "schemaVersion", 64) != expected)
            throw new JsonException("Unsupported Studio schemaVersion (expected " + expected + ").");
    }

    private static JsonElement Array(JsonElement root, string name, int max)
    {
        JsonElement value = root.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > max)
            throw new JsonException(name + " is not an array within the limit.");
        return value;
    }

    private static bool HasNonNull(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement value) && value.ValueKind != JsonValueKind.Null;

    private static string RequiredString(JsonElement obj, string name, int max, bool allowEmpty = false) =>
        ExpectString(obj.GetProperty(name), max, allowEmpty, name);

    private static string ExpectString(JsonElement value, int max, bool allowEmpty, string name)
    {
        if (value.ValueKind != JsonValueKind.String)
            throw new JsonException(name + " must be a JSON string.");
        string s = value.GetString()!;
        CheckText(s, max, !allowEmpty, name);
        return s;
    }

    private static string? NullableString(JsonElement obj, string name, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return null;
        return ExpectString(value, max, allowEmpty: true, name);
    }

    private static void NullableInteger(JsonElement obj, string name, long min, long max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long number) ||
            number < min || number > max)
            throw new JsonException(name + " must be a bounded integer.");
    }

    private static void CheckEnum<TEnum>(JsonElement value) where TEnum : struct, Enum
    {
        if (value.ValueKind != JsonValueKind.String ||
            !ExactCamelCaseEnumConverter<TEnum>.IsDefinedWireValue(value.GetString()!))
            throw new JsonException("Unknown or non-string " + typeof(TEnum).Name + " enum.");
    }

    private static void CheckText(string value, int max, bool nonempty, string name)
    {
        if (value.Length > max || (nonempty && string.IsNullOrWhiteSpace(value)))
            throw new JsonException(name + " has an invalid length.");
        if (HasUnsafeUnicode(value))
            throw new JsonException(name + " contains an unsafe control or directionality character.");
    }

    // Reject UI-spoofing bidirectional overrides/isolates, invisible direction
    // marks and malformed/replacement characters without excluding harmless
    // producer descriptions containing tabs and newlines.
    internal static bool HasUnsafeUnicode(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    return true;
                i++; // A well-formed supplementary Unicode scalar.
                continue;
            }
            if (char.IsLowSurrogate(c) ||
                c is '\uFFFD' or '\u007F' or '\u200E' or '\u200F' or '\u061C' or
                    >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' ||
                (char.IsControl(c) && c is not ('\t' or '\r' or '\n')))
                return true;
        }
        return false;
    }

    internal static bool IsSafeRelativePath(string path)
    {
        // Share the OS-independent lexical contract of the separate S02
        // path hardening package. Metadata readers must not succeed for a
        // device name or ambiguous path that downstream consumers reject.
        try
        {
            ArtifactPathPolicy.ParseRelativePath(path);
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            return false;
        }
    }
}

internal sealed class ExactCamelCaseEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(ExactCamelCaseEnumConverter<>).MakeGenericType(typeToConvert))!;
}

internal sealed class ExactCamelCaseEnumConverter<TEnum> : JsonConverter<TEnum> where TEnum : struct, Enum
{
    private static readonly IReadOnlyDictionary<string, TEnum> Values =
        Enum.GetValues<TEnum>().ToDictionary(
            value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()),
            value => value, StringComparer.Ordinal);

    public static bool IsDefinedWireValue(string value) => Values.ContainsKey(value);

    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String ||
            !Values.TryGetValue(reader.GetString()!, out TEnum result))
            throw new JsonException("Enum must be a declared, exactly-cased wire string.");
        return result;
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        string name = JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
        if (!Values.ContainsKey(name))
            throw new JsonException("Undefined enum value cannot be serialized.");
        writer.WriteStringValue(name);
    }
}
