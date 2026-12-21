using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

// Raw slices of the caller-owned stable buffer; no reserialization or semantic admission.
internal static class CSharpHlsTransitionEnvelopeBytes
{
    internal const string Schema = "circuitweave.csharp-hls-transition-request/v1";
    internal static (ReadOnlyMemory<byte> Scalar, ReadOnlyMemory<byte> Contract, string ScalarSha256) Read(
        ReadOnlyMemory<byte> bytes)
    {
        Utf8JsonReader reader = new Utf8JsonReader(bytes.Span, new JsonReaderOptions { MaxDepth = 17 });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject ||
            !Next(ref reader, "schemaVersion") || reader.TokenType != JsonTokenType.String ||
            !reader.ValueTextEquals(Schema) || !Next(ref reader, "transition") ||
            reader.TokenType != JsonTokenType.StartObject)
            throw new InvalidDataException("Malformed explicit transition envelope.");
        int contractStart = checked((int)reader.TokenStartIndex);
        reader.Skip();
        int contractLength = checked((int)reader.BytesConsumed - contractStart);
        if (contractLength > 16 * 1024 ||
            !Next(ref reader, "requestSha256") || reader.TokenType != JsonTokenType.String)
            throw new InvalidDataException("Explicit transition contract or scalar pin is invalid.");
        string? pin = reader.GetString();
        if (pin is not { Length: 64 } || !pin.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ||
            !Next(ref reader, "request") || reader.TokenType != JsonTokenType.StartObject)
            throw new InvalidDataException("Missing pinned scalar request.");
        int start = checked((int)reader.TokenStartIndex);
        reader.Skip();
        int length = checked((int)reader.BytesConsumed - start);
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndObject || reader.Read())
            throw new InvalidDataException("Unexpected explicit transition envelope fields.");
        ReadOnlyMemory<byte> inner = bytes.Slice(start, length);
        if (Convert.ToHexStringLower(SHA256.HashData(inner.Span)) != pin)
            throw new InvalidDataException("Explicit transition inner request byte pin mismatch.");
        return (inner, bytes.Slice(contractStart, contractLength), pin);
    }

    private static bool Next(ref Utf8JsonReader reader, string name) =>
        reader.Read() && reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals(name) && reader.Read();
}
