using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Contracts;

public sealed record StudioNopReaderReadyExpectationV1(Guid AttemptId, string OwnerId, string CustodyId)
{
    // Supply both for an independently pinned import. Context-only imports stay CandidateOnly.
    public string? CanonicalSha256 { get; init; }
    public IReadOnlyDictionary<string, string>? SourcePathPins { get; init; }
}

public sealed record StudioNopReaderReadySourcePinV1(string Path, byte[] Bytes, string Sha256);

public sealed record StudioNopReaderReadyCandidateV1(
    Guid AttemptId, string OwnerId, string CustodyId,
    IReadOnlyList<StudioNopReaderReadySourcePinV1> SourcePins,
    byte[] CanonicalBytes, string CanonicalSha256,
    string? RefusalCode, string? RefusalReason)
{
    public bool CandidateOnly => true;
    public bool CapabilityAvailable => false;
}

public static class StudioNopReaderReadyExportBoundaryV1
{
    public const string Schema = "cw.nop-reader-ready/v1";

    // CWFG-C1-F00-WIRE, cw.nop-reader-ready/v1. Byte arrays use JSON base64.
    private const int ArtifactLimit = 16 * 1024 * 1024;
    private const int EnvelopeLimit = 96 * 1024 * 1024;
    private sealed record SourcePin(string Path, byte[] Bytes, string Sha256);
    private sealed record Wire(string SchemaVersion, Guid AttemptId, string OwnerId, string CustodyId,
        SourcePin[] SourcePins, byte[] CanonicalBytes, string CanonicalSha256,
        bool CanScheduleSta, bool CanMaterializeHwir, string? RefusalCode, string? RefusalReason);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 16
    };

    private static bool ValidText(string? value) =>
        value is { Length: <= 4096 } && !string.IsNullOrWhiteSpace(value) && !value.Contains('\0');

    private static bool ValidPath(string path) =>
        ValidText(path) && !path.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(segment => segment is not ("" or "." or ".."));

    private static bool Matches(byte[] bytes, string digest) =>
        bytes is { Length: > 0 and <= ArtifactLimit } &&
        Convert.ToHexStringLower(SHA256.HashData(bytes)) == digest;

    // Bound the collection before the serializer allocates an array or decodes its contents.
    private static Wire ReadWire(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > EnvelopeLimit) throw new JsonException("Invalid envelope size.");
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 16 });
        int pins = 0;
        bool inPins = false;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.String && reader.ValueSpan.Length > 4 * ((ArtifactLimit + 2) / 3))
                throw new JsonException("Encoded value exceeds the artifact limit.");
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                if (reader.CurrentDepth != 1) throw new JsonException("Unexpected array.");
                inPins = true;
            }
            else if (reader.TokenType == JsonTokenType.EndArray) inPins = false;
            else if (inPins && reader.CurrentDepth == 2 && reader.TokenType != JsonTokenType.EndObject &&
                (reader.TokenType != JsonTokenType.StartObject || ++pins > 3))
                throw new JsonException("Expected up to three source objects.");
        }
        return JsonSerializer.Deserialize<Wire>(bytes, Options) ?? throw new JsonException("Empty export.");
    }

    private static bool ValidSources(SourcePin[] pins, IReadOnlyDictionary<string, string>? expected)
    {
        if (pins is not { Length: >= 1 and <= 3 } || expected is not null && expected.Count != pins.Length)
            return false;
        string? previous = null;
        foreach (var pin in pins)
        {
            if (pin is null || !ValidPath(pin.Path) || string.CompareOrdinal(previous, pin.Path) >= 0 ||
                !Matches(pin.Bytes, pin.Sha256) ||
                expected is not null && !expected.Any(pair => pair.Key == pin.Path && pair.Value == pin.Sha256))
                return false;
            previous = pin.Path;
        }
        return true;
    }

    private static bool ValidRefusal(Wire wire) =>
        wire.RefusalCode is null && wire.RefusalReason is null ||
        ValidText(wire.RefusalCode) && ValidText(wire.RefusalReason);

    public static bool TryRead(ReadOnlyMemory<byte> bytes,
        StudioNopReaderReadyExpectationV1? expected,
        out StudioNopReaderReadyCandidateV1? candidate,
        out string? refusal)
    {
        candidate = null;
        refusal = null;
        if (expected is null || expected.AttemptId == Guid.Empty ||
            string.IsNullOrWhiteSpace(expected.OwnerId) || string.IsNullOrWhiteSpace(expected.CustodyId))
        { refusal = "F00-EXPECTED-CONTEXT"; return false; }
        if ((expected.CanonicalSha256 is null) != (expected.SourcePathPins is null))
        { refusal = "F00-EXPECTED-PINS"; return false; }
        try
        {
            var wire = ReadWire(bytes.Span);
            if (wire.SchemaVersion != Schema)
            { refusal = "F00-SCHEMA"; return false; }
            if (!ValidText(wire.OwnerId) || !ValidText(wire.CustodyId) ||
                wire.AttemptId != expected.AttemptId || wire.OwnerId != expected.OwnerId ||
                wire.CustodyId != expected.CustodyId)
            { refusal = "F00-CONTEXT-MISMATCH"; return false; }
            if (wire.CanScheduleSta || wire.CanMaterializeHwir)
            { refusal = "F00-CAPABILITY-FLAG"; return false; }
            if (!Matches(wire.CanonicalBytes, wire.CanonicalSha256) ||
                expected.CanonicalSha256 is not null && wire.CanonicalSha256 != expected.CanonicalSha256)
            { refusal = "F00-CANONICAL-PIN"; return false; }
            if (!ValidSources(wire.SourcePins, expected.SourcePathPins))
            { refusal = "F00-SOURCE-PIN"; return false; }
            if (!ValidRefusal(wire))
            { refusal = "F00-REFUSAL-METADATA"; return false; }
            if (!bytes.Span.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(wire, Options)))
            { refusal = "F00-NONCANONICAL"; return false; }
            var pins = wire.SourcePins.Select(pin =>
                new StudioNopReaderReadySourcePinV1(pin.Path, pin.Bytes, pin.Sha256)).ToArray();
            candidate = new(wire.AttemptId, wire.OwnerId, wire.CustodyId, Array.AsReadOnly(pins),
                wire.CanonicalBytes, wire.CanonicalSha256, wire.RefusalCode, wire.RefusalReason);
            return true;
        }
        catch (JsonException)
        { refusal = "F00-MALFORMED"; return false; }
    }
}
