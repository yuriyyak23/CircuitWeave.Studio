using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

/// <summary>Hashes for the exact scripts and provenance that formed an experimental OpenROAD run.</summary>
public sealed record OpenRoadExecutionRecipeV1(
    string RunProvenanceSha256,
    string YosysScriptSha256,
    string AbcWrapperSha256)
{
    public const string SchemaId = "circuitweave.openroad-execution-recipe/v1";
    public const int MaximumBytes = 4096;
    [JsonPropertyOrder(-1)] public string Schema => SchemaId;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 2
    };

    public byte[] Encode()
    {
        Validate();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(this, Options);
        return bytes.Length <= MaximumBytes ? bytes :
            throw new InvalidDataException("OpenROAD execution recipe exceeds its byte limit.");
    }

    public static OpenRoadExecutionRecipeV1 Read(ReadOnlyMemory<byte> bytes, string expectedSha256)
    {
        RequireHash(expectedSha256);
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("OpenROAD execution recipe is empty or exceeds its byte limit.");
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes.Span), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("OpenROAD execution recipe digest mismatch.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 2, AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out JsonElement schema) ||
                schema.ValueKind != JsonValueKind.String || !schema.ValueEquals(SchemaId))
                throw new InvalidDataException("Unsupported OpenROAD execution recipe.");
            OpenRoadExecutionRecipeV1 value = root.Deserialize<OpenRoadExecutionRecipeV1>(Options) ??
                throw new InvalidDataException("Missing OpenROAD execution recipe.");
            value.Validate();
            return value;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid OpenROAD execution recipe JSON.", error);
        }
    }

    private void Validate()
    {
        RequireHash(RunProvenanceSha256);
        RequireHash(YosysScriptSha256);
        RequireHash(AbcWrapperSha256);
    }

    private static void RequireHash(string? value)
    {
        if (value is not { Length: 64 } || !value.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Invalid OpenROAD execution recipe digest.");
    }
}
