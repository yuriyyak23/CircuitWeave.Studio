using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

public static partial class CSharpHlsProducerHost
{
    // A manifest SHA, a stage key and the digest of the serialized BIR boundary
    // have separate meanings. Core still validates the semantic prefix on resume.
    internal sealed record RamBirPins(IReadOnlyList<CSharpHlsStageKey> Keys, string BoundarySha256);

    internal static RamBirPins? InspectRamBir(ReadOnlyMemory<byte> bytes, bool discovery = false)
    {
        if (bytes.Length is < 1 or > 64 * 1024 * 1024)
            throw new InvalidDataException("RAM checkpoint exceeds the manifest bound.");
        using var document = JsonDocument.Parse(bytes, PartialStageJson);
        var entry = document.RootElement;
        if (entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Count() != 4 ||
            entry.GetProperty("Schema").GetString() != "circuitweave.compiler-stage-manifest/v1")
            throw new InvalidDataException("Unsupported RAM checkpoint manifest.");
        var graph = entry.GetProperty("Graph");
        var keys = graph.GetProperty("Keys");
        if (graph.EnumerateObject().Count() != 1 || keys.ValueKind != JsonValueKind.Array || keys.GetArrayLength() < 1)
            throw new InvalidDataException("Invalid RAM checkpoint graph.");
        if (discovery && (keys.GetArrayLength() != 2 || keys[1].GetProperty("Step").GetInt32() != 1))
            return null;
        var stages = ReadMemoryBirStageKeys(keys, "Step", "Digest", "Dependencies");
        if (keys.EnumerateArray().Any(k => k.EnumerateObject().Count() != 3) ||
            stages.Any(k => !k.Sha256.All(char.IsAsciiHexDigitLower)) || stages[0].Sha256 == stages[1].Sha256)
            throw new InvalidDataException("Invalid RAM checkpoint stage identity.");
        const int maxPayload = 8 * 1024 * 1024;
        var encoded = entry.GetProperty("Payload");
        if (encoded.ValueKind != JsonValueKind.String || encoded.GetString()!.Length > (maxPayload + 2) / 3 * 4)
            throw new InvalidDataException("RAM BIR payload exceeds the Core bound.");
        byte[] payload = ReadPinnedPayload(encoded, entry.GetProperty("PayloadSha256").GetString() ?? "");
        if (payload.Length > maxPayload) throw new InvalidDataException("Oversized RAM BIR payload.");
        using var materialization = JsonDocument.Parse(payload, PartialStageJson);
        var row = materialization.RootElement;
        if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("Schema", out var schema) ||
            schema.GetString() is not ("circuitweave.memory-materialization-input/v1" or
                "circuitweave.memory-materialization-input/v2" or "circuitweave.memory-semantic-input/v1"))
        {
            if (discovery) return null;
            throw new InvalidDataException("Unsupported RAM BIR payload schema.");
        }
        if (row.EnumerateObject().Count() != 6 || !row.GetProperty("Boundary").TryGetBytesFromBase64(out var boundary) ||
            boundary.Length == 0 || row.GetProperty("Origin").ValueKind != JsonValueKind.Object ||
            row.GetProperty("OrderedInputPorts").GetArrayLength() > 128 ||
            !row.TryGetProperty("MaximumEnabledEdges", out var bound) ||
            bound.ValueKind != JsonValueKind.Null && bound.GetInt32() is < 1 or > 65536 ||
            !row.TryGetProperty("CanonicalHwirDigest", out var canonical) ||
            (schema.GetString() == "circuitweave.memory-materialization-input/v1"
                ? canonical.GetString() is not { Length: 64 } digest || !digest.All(char.IsAsciiHexDigitLower)
                : canonical.ValueKind != JsonValueKind.Null) ||
            schema.GetString() == "circuitweave.memory-semantic-input/v1" && bound.ValueKind == JsonValueKind.Null)
            throw new InvalidDataException("Incomplete RAM BIR evidence.");
        return new(stages, Convert.ToHexStringLower(SHA256.HashData(boundary)));
    }
}
