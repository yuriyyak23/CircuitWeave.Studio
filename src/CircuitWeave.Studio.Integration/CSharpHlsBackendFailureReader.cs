using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public enum StudioCSharpHlsFailureSnapshotBinding { ReportedOnly, MatchedExpected }

public sealed record StudioCSharpHlsPartialStage(string Stage, string CheckpointSha256);
public sealed record StudioCSharpHlsPartialArtifacts(string Schema, StudioCSharpHlsPartialStage Bir,
    StudioCSharpHlsPartialStage Architecture, StudioCSharpHlsPartialStage Hwir,
    string ArtifactId, string ArtifactSha256);

/// <summary>A bounded Core backend failure observation. Reported artifact digests do not grant artifact access.</summary>
public sealed record StudioCSharpHlsBackendFailure(Guid Invocation, string RequestSha256,
    string SnapshotSha256, string? HwirSha256, string? CheckpointSha256,
    IReadOnlyList<string> DiagnosticSummary, string Publication, string Verification)
{
    public StudioCSharpHlsFailureSnapshotBinding SnapshotBinding { get; init; }
    public StudioCSharpHlsPartialArtifacts? PartialStages { get; init; }
    public string? FailedSelection { get; init; }
    public int EnvelopeVersion { get; init; }
}

/// <summary>Reads the two published field sets of Core ClockedFailure from bounded producer stdout.</summary>
public static class CSharpHlsBackendFailureReader
{
    public const int MaximumBytes = 128 * 1024;
    private const string ExpectedCode = "CWHLS2018";
    private const string PartialSchema = "circuitweave.partial-ram-stages/v1";
    private static readonly HashSet<string> LegacyFields = new(StringComparer.Ordinal)
    {
        "status", "code", "diagnostics", "snapshotDigest", "requestSha256", "invocation",
        "hwirSha256", "checkpointSha256", "publication", "verification"
    };
    private static readonly HashSet<string> CurrentFields = new(LegacyFields, StringComparer.Ordinal)
    {
        "partialStages", "failedSelection"
    };

    public static StudioCSharpHlsBackendFailure? TryRead(int exitCode, ReadOnlyMemory<byte> stdout,
        string requestSha256, string? snapshotSha256)
        => exitCode == 2 ? ReadFailurePayload(stdout, requestSha256, snapshotSha256) : null;

    // A Core SDK receipt carries an outcome and payload, without a CLI exit code.
    public static StudioCSharpHlsBackendFailure? ReadFailurePayload(ReadOnlyMemory<byte> stdout,
        string requestSha256, string? snapshotSha256)
    {
        if (stdout.Length is < 1 or > MaximumBytes || !Digest(requestSha256) ||
            snapshotSha256 is not null && !Digest(snapshotSha256)) return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(stdout, new JsonDocumentOptions
            { AllowDuplicateProperties = false, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 16 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Text(root, "status", 32, out string status) || status != "BackendFailed" ||
                !Text(root, "code", 32, out string code) || code != ExpectedCode ||
                !Text(root, "requestSha256", 64, out string request) || !Digest(request) ||
                !Text(root, "snapshotDigest", 64, out string snapshot) || !Digest(snapshot) ||
                !GuidValue(root, "invocation", out Guid invocation) || invocation == Guid.Empty ||
                !NullableDigest(root, "hwirSha256", out string? hwir) ||
                !NullableDigest(root, "checkpointSha256", out string? checkpoint) ||
                !Text(root, "publication", 32, out string publication) || publication != "NotRun" ||
                !Text(root, "verification", 32, out string verification) || verification != "NotRun" ||
                !root.TryGetProperty("diagnostics", out JsonElement diagnostics) || diagnostics.ValueKind != JsonValueKind.Array ||
                diagnostics.GetArrayLength() > 256 || !Fixed(request, requestSha256) ||
                snapshotSha256 is not null && !Fixed(snapshot, snapshotSha256)) return null;

            bool current = ExactFields(root, CurrentFields);
            if (!current && !ExactFields(root, LegacyFields)) return null;
            StudioCSharpHlsPartialArtifacts? partial = null;
            string? failedSelection = null;
            if (current)
            {
                if (!TryPartial(root.GetProperty("partialStages"), out partial) ||
                    !NullableText(root.GetProperty("failedSelection"), 64, out failedSelection) ||
                    failedSelection is not null && (partial is null ||
                        failedSelection is not ("dedicated" or "add,mul" or "mul3") &&
                        StudioRamChannelCapacity.Parse(failedSelection) is null)) return null;
            }
            if (partial is not null && (!Fixed(partial.ArtifactSha256, hwir ?? string.Empty) ||
                !Fixed(partial.Hwir.CheckpointSha256, checkpoint ?? string.Empty))) return null;

            List<string> summary = [];
            foreach (JsonElement item in diagnostics.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("Message", out JsonElement field) ||
                    field.ValueKind != JsonValueKind.String || field.GetString() is not { Length: <= 512 } message)
                    return null;
                summary.Add(message);
            }
            return new(invocation, request, snapshot, hwir, checkpoint, summary.AsReadOnly(), publication, verification)
            {
                SnapshotBinding = snapshotSha256 is null ? StudioCSharpHlsFailureSnapshotBinding.ReportedOnly :
                    StudioCSharpHlsFailureSnapshotBinding.MatchedExpected,
                PartialStages = partial, FailedSelection = failedSelection, EnvelopeVersion = current ? 2 : 1
            };
        }
        catch (JsonException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    private static bool TryPartial(JsonElement value, out StudioCSharpHlsPartialArtifacts? partial)
    {
        partial = null;
        if (value.ValueKind == JsonValueKind.Null) return true;
        if (value.ValueKind != JsonValueKind.Object ||
            !ExactFields(value, new HashSet<string>(["schema", "bir", "architecture", "hwir", "artifactId", "artifactSha256"], StringComparer.Ordinal)) ||
            !Text(value, "schema", 64, out string schema) || schema != PartialSchema ||
            !ReadStage(value, "bir", "Bir", out StudioCSharpHlsPartialStage? bir) ||
            !ReadStage(value, "architecture", "Architecture", out StudioCSharpHlsPartialStage? architecture) ||
            !ReadStage(value, "hwir", "Hwir", out StudioCSharpHlsPartialStage? hwir) ||
            !Text(value, "artifactId", 64, out string artifactId) || artifactId != "transition-design" ||
            !Text(value, "artifactSha256", 64, out string artifactSha) || !Digest(artifactSha)) return false;
        if (Fixed(bir!.CheckpointSha256, architecture!.CheckpointSha256) ||
            Fixed(bir.CheckpointSha256, hwir!.CheckpointSha256) ||
            Fixed(architecture.CheckpointSha256, hwir.CheckpointSha256)) return false;
        partial = new(schema, bir!, architecture!, hwir!, artifactId, artifactSha);
        return true;
    }

    private static bool ReadStage(JsonElement parent, string property, string expectedStage, out StudioCSharpHlsPartialStage? stage)
    {
        stage = null;
        if (!parent.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Object ||
            !ExactFields(value, new HashSet<string>(["stage", "checkpointSha256"], StringComparer.Ordinal)) ||
            !Text(value, "stage", 32, out string name) || name != expectedStage ||
            !Text(value, "checkpointSha256", 64, out string digest) || !Digest(digest)) return false;
        stage = new(name, digest);
        return true;
    }

    private static bool ExactFields(JsonElement root, HashSet<string> expected)
    {
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (!expected.Contains(property.Name) || !found.Add(property.Name)) return false;
        return found.SetEquals(expected);
    }
    private static bool Text(JsonElement root, string name, int maximum, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(name, out JsonElement item) || item.ValueKind != JsonValueKind.String ||
            item.GetString() is not { Length: > 0 } text || text.Length > maximum || text.Any(char.IsControl)) return false;
        value = text; return true;
    }
    private static bool NullableText(JsonElement item, int maximum, out string? value)
    {
        value = null;
        if (item.ValueKind == JsonValueKind.Null) return true;
        if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } text || text.Length > maximum || text.Any(char.IsControl)) return false;
        value = text; return true;
    }
    private static bool GuidValue(JsonElement root, string name, out Guid value)
    {
        value = default;
        return root.TryGetProperty(name, out JsonElement item) && item.ValueKind == JsonValueKind.String && Guid.TryParseExact(item.GetString(), "D", out value);
    }
    private static bool NullableDigest(JsonElement root, string name, out string? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out JsonElement item) || item.ValueKind == JsonValueKind.Null) return true;
        if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } text || !Digest(text)) return false;
        value = text; return true;
    }
    private static bool Digest(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static bool Fixed(string actual, string expected) => Digest(actual) && Digest(expected) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(expected));
}
