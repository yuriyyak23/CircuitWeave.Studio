using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Contracts;

public sealed record StudioNopReaderReadyExpectationV1(Guid AttemptId, string OwnerId, string CustodyId);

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
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes.ToArray());
            JsonElement root = document.RootElement;
            if (!root.TryGetProperty("schemaVersion", out JsonElement schema) || schema.GetString() != Schema)
            { refusal = "F00-SCHEMA"; return false; }
            Guid attempt = root.GetProperty("attemptId").GetGuid();
            string owner = root.GetProperty("ownerId").GetString() ?? string.Empty;
            string custody = root.GetProperty("custodyId").GetString() ?? string.Empty;
            if (attempt == Guid.Empty || string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(custody) ||
                attempt != expected.AttemptId || owner != expected.OwnerId || custody != expected.CustodyId)
            { refusal = "F00-CONTEXT-MISMATCH"; return false; }
            if (root.GetProperty("canScheduleSta").GetBoolean() || root.GetProperty("canMaterializeHwir").GetBoolean())
            { refusal = "F00-CAPABILITY-FLAG"; return false; }
            byte[] canonical = root.GetProperty("canonicalBytes").Deserialize<byte[]>() ?? [];
            string canonicalSha = root.GetProperty("canonicalSha256").GetString() ?? string.Empty;
            if (canonical.Length == 0 || !Matches(canonical, canonicalSha))
            { refusal = "F00-CANONICAL-PIN"; return false; }
            List<StudioNopReaderReadySourcePinV1> pins = [];
            foreach (JsonElement pin in root.GetProperty("sourcePins").EnumerateArray())
            {
                byte[] source = pin.GetProperty("bytes").Deserialize<byte[]>() ?? [];
                string path = pin.GetProperty("path").GetString() ?? string.Empty;
                string sha = pin.GetProperty("sha256").GetString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(path) || source.Length == 0 || !Matches(source, sha))
                { refusal = "F00-SOURCE-PIN"; return false; }
                pins.Add(new(path, source, sha));
            }
            if (pins.Count == 0) { refusal = "F00-SOURCE-PIN"; return false; }
            string? refusalCode = root.TryGetProperty("refusalCode", out JsonElement code) ? code.GetString() : null;
            string? refusalReason = root.TryGetProperty("refusalReason", out JsonElement reason) ? reason.GetString() : null;
            if ((refusalCode is null) != (refusalReason is null)) { refusal = "F00-REFUSAL-METADATA"; return false; }
            candidate = new(attempt, owner, custody, pins, canonical, canonicalSha, refusalCode, refusalReason);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        { refusal = "F00-MALFORMED"; return false; }
    }

    private static bool Matches(ReadOnlySpan<byte> bytes, string digest) =>
        digest.Length == 64 && digest == Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
