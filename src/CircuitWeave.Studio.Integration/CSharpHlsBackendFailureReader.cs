using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public enum StudioCSharpHlsFailureSnapshotBinding { ReportedOnly, MatchedExpected }

/// <summary>A bounded diagnostic observation of a Core backend failure. Digests are identifiers only.</summary>
public sealed record StudioCSharpHlsBackendFailure(
    Guid Invocation,
    string RequestSha256,
    string SnapshotSha256,
    string? HwirSha256,
    string? CheckpointSha256,
    IReadOnlyList<string> DiagnosticSummary,
    string Publication,
    string Verification)
{
    public StudioCSharpHlsFailureSnapshotBinding SnapshotBinding { get; init; }
}

/// <summary>Reads ClockedFailure stdout after the CLI reports its expected non-zero backend-failure exit.</summary>
public static class CSharpHlsBackendFailureReader
{
    public const int MaximumBytes = 128 * 1024;
    private const string ExpectedCode = "CWHLS2018";
    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "status", "code", "diagnostics", "snapshotDigest", "requestSha256", "invocation",
        "hwirSha256", "checkpointSha256", "publication", "verification"
    };

    public static StudioCSharpHlsBackendFailure? TryRead(int exitCode, ReadOnlyMemory<byte> stdout,
        string requestSha256, string? snapshotSha256)
    {
        if (exitCode != 2 || stdout.Length is < 1 or > MaximumBytes ||
            !Digest(requestSha256) || snapshotSha256 is not null && !Digest(snapshotSha256)) return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(stdout, new JsonDocumentOptions
            { AllowDuplicateProperties = false, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 16 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !ExactFields(root) ||
                !Text(root, "status", 32, out string status) || status != "BackendFailed" ||
                !Text(root, "code", 32, out string code) || code != ExpectedCode ||
                !Text(root, "requestSha256", 64, out string request) || !Digest(request) ||
                !Text(root, "snapshotDigest", 64, out string snapshot) || !Digest(snapshot) ||
                !GuidValue(root, "invocation", out Guid invocation) || invocation == Guid.Empty ||
                !NullableDigest(root, "hwirSha256", out string? hwir) ||
                !NullableDigest(root, "checkpointSha256", out string? checkpoint) ||
                !Text(root, "publication", 32, out string publication) || publication != "NotRun" ||
                !Text(root, "verification", 32, out string verification) || verification != "NotRun" ||
                !root.TryGetProperty("diagnostics", out JsonElement diagnostics) || diagnostics.ValueKind != JsonValueKind.Array || diagnostics.GetArrayLength() > 256 ||
                !Fixed(request, requestSha256) || snapshotSha256 is not null && !Fixed(snapshot, snapshotSha256)) return null;

            List<string> summary = [];
            foreach (JsonElement item in diagnostics.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("Message", out JsonElement message) ||
                    message.ValueKind != JsonValueKind.String || message.GetString() is not { Length: <= 512 } value)
                    return null;
                summary.Add(value);
            }
            return new(invocation, request, snapshot, hwir, checkpoint, summary.AsReadOnly(), publication, verification)
            {
                SnapshotBinding = snapshotSha256 is null ? StudioCSharpHlsFailureSnapshotBinding.ReportedOnly :
                    StudioCSharpHlsFailureSnapshotBinding.MatchedExpected
            };
        }
        catch (JsonException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    private static bool ExactFields(JsonElement root)
    {
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (!Fields.Contains(property.Name) || !found.Add(property.Name)) return false;
        return found.SetEquals(Fields);
    }

    private static bool Text(JsonElement root, string name, int maximum, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(name, out JsonElement item) || item.ValueKind != JsonValueKind.String ||
            item.GetString() is not { Length: > 0 } text || text.Length > maximum) return false;
        value = text;
        return true;
    }

    private static bool GuidValue(JsonElement root, string name, out Guid value)
    {
        value = default;
        return root.TryGetProperty(name, out JsonElement item) && item.ValueKind == JsonValueKind.String &&
            Guid.TryParseExact(item.GetString(), "D", out value);
    }

    private static bool NullableDigest(JsonElement root, string name, out string? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out JsonElement item)) return true;
        if (item.ValueKind == JsonValueKind.Null) return true;
        if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } text || !Digest(text)) return false;
        value = text;
        return true;
    }

    private static bool Digest(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static bool Fixed(string actual, string expected) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(expected));
}
