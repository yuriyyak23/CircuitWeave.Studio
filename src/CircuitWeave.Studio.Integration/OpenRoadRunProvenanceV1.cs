using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record OpenRoadRunProvenanceV1(
    string ArtifactId, string Top, string SourceSha256, string MappedNetlistSha256,
    string YosysExecutableSha256, string YosysRuntimeIdentitySha256, string OpenRoadExecutableSha256,
    string OpenRoadRuntimeIdentitySha256, string OpenRoadLockSha256, string GuestDistributionSelector,
    string LibertySha256, string TechnologyLefSha256, string CellLefSha256, string ExperimentalSdcSha256,
    string OpenRoadRecipeSha256, string YosysStatisticsSha256, string OpenRoadMetricsSha256,
    string TimingReportSha256)
{
    public const string SchemaId = "circuitweave.openroad-run-provenance/v1";
    public const int MaximumBytes = 256 * 1024;
    [JsonPropertyOrder(-3)] public string Schema => SchemaId;
    [JsonPropertyOrder(-2)] public string Status => "EvidenceUnavailable";
    [JsonPropertyOrder(-1)] public string RunStatus => "CompletedUnqualified";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Web)
    {
        AllowDuplicateProperties = false,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 4
    };

    private void Validate()
    {
        foreach (string token in new[] { ArtifactId, Top, GuestDistributionSelector })
            if (string.IsNullOrWhiteSpace(token) || token.Length > 256 || token.Any(char.IsControl))
                throw new InvalidDataException("Invalid OpenROAD provenance identity.");
        if (!(char.IsAsciiLetter(Top[0]) || Top[0] == '_') ||
            Top.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new InvalidDataException("Invalid OpenROAD top.");
        foreach (string hash in new[] { SourceSha256, MappedNetlistSha256, YosysExecutableSha256,
            YosysRuntimeIdentitySha256, OpenRoadExecutableSha256, OpenRoadRuntimeIdentitySha256,
            OpenRoadLockSha256, LibertySha256, TechnologyLefSha256, CellLefSha256, ExperimentalSdcSha256,
            OpenRoadRecipeSha256, YosysStatisticsSha256, OpenRoadMetricsSha256, TimingReportSha256 })
            RequireHash(hash);
    }

    public byte[] Encode()
    {
        Validate();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(this, Options);
        return bytes.Length <= MaximumBytes ? bytes :
            throw new InvalidDataException("OpenROAD provenance exceeds its byte limit.");
    }

    public static OpenRoadRunProvenanceV1 Read(ReadOnlyMemory<byte> bytes, string expectedSha256)
    {
        RequireHash(expectedSha256);
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("OpenROAD provenance is empty or exceeds its byte limit.");
        byte[] owned = bytes.ToArray();
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(owned), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("OpenROAD provenance digest mismatch.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(owned, new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            static bool Match(JsonElement root, string key, string expected) =>
                root.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);
            if (root.ValueKind != JsonValueKind.Object || !Match(root, "schema", SchemaId) ||
                !Match(root, "status", "EvidenceUnavailable") || !Match(root, "runStatus", "CompletedUnqualified"))
                throw new InvalidDataException("Unsupported OpenROAD provenance.");
            OpenRoadRunProvenanceV1 value = root.Deserialize<OpenRoadRunProvenanceV1>(Options) ??
                throw new InvalidDataException("Missing OpenROAD provenance.");
            value.Validate();
            return value;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid OpenROAD provenance JSON.", error);
        }
    }

    private static void RequireHash(string? value)
    {
        if (value is not { Length: 64 } || !value.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Invalid OpenROAD provenance digest.");
    }
}
