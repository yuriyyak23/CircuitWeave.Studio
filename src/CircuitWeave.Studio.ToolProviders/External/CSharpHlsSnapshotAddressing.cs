using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Splits the exact root snapshot payload into a digest addressed Core wire envelope.</summary>
internal static class CSharpHlsSnapshotAddressing
{
    private const string Schema = "circuitweave.snapshot-addressed-request/v1";
    private const int MaximumEnvelopeBytes = 5 * 1024 * 1024;
    private const int MaximumContextBytes = 3 * 1024 * 1024;

    internal static bool TrySplit(byte[] original, string requestSha256, out byte[] portableRequest,
        out byte[] snapshotBytes) =>
        TrySplit(original, requestSha256, out portableRequest, out snapshotBytes, out _);

    internal static bool TrySplit(byte[] original, string requestSha256, out byte[] portableRequest,
        out byte[] snapshotBytes, out string? graphSha256)
    {
        graphSha256 = null;
        portableRequest = original;
        snapshotBytes = [];
        // Utf8JsonReader provides byte offsets so whitespace, escapes and property order outside the
        // snapshot remain byte-for-byte identical in the portable request.
        Utf8JsonReader reader = new(original, new JsonReaderOptions { MaxDepth = 64 });
        bool found = false;
        long start = 0, end = 0;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1 ||
                !reader.ValueTextEquals("snapshot")) continue;
            if (found || !reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                throw new InvalidDataException("Snapshot addressed request has a duplicate or invalid snapshot field.");
            found = true;
            start = reader.TokenStartIndex;
            reader.Skip();
            if (reader.TokenType != JsonTokenType.EndObject)
                throw new InvalidDataException("Snapshot addressed request has an incomplete snapshot object.");
            end = reader.BytesConsumed;
        }
        if (!found) return false;
        if (end <= start || end - start > int.MaxValue)
            throw new InvalidDataException("Snapshot addressed request has no bounded root snapshot object.");
        if (original.LongLength - (end - start) > MaximumContextBytes) return false;
        snapshotBytes = original.AsSpan((int)start, (int)(end - start)).ToArray();
        byte[] prefix = original.AsSpan(0, (int)start).ToArray();
        byte[] suffix = original.AsSpan((int)end).ToArray();
        graphSha256 = Convert.ToHexString(SHA256.HashData(snapshotBytes)).ToLowerInvariant();
        using MemoryStream output = new();
        using (Utf8JsonWriter writer = new(output))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", Schema);
            writer.WriteString("requestSha256", requestSha256.ToLowerInvariant());
            writer.WriteString("graphSha256", graphSha256);
            writer.WriteNumber("graphBytes", snapshotBytes.Length);
            writer.WriteBase64String("prefix", prefix);
            writer.WriteBase64String("suffix", suffix);
            writer.WriteEndObject();
        }
        if (output.Length > MaximumEnvelopeBytes)
            throw new InvalidDataException("Snapshot addressed request envelope exceeds its 5 MiB bound.");
        portableRequest = output.ToArray();
        return true;
    }
}
