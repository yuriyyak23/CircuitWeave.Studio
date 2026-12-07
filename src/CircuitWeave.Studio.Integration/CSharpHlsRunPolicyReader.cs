using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioCSharpHlsRunPolicySession(string RunId, string RequestedMode,
    string SnapshotSha256, string ProducerId, string SemanticProfile);

public sealed record StudioCSharpHlsRunPolicyCheck(string Id, string Reason, string Outcome);

public sealed record StudioCSharpHlsRunPolicyStage(string Id, string Outcome);

public sealed record StudioCSharpHlsRunPolicyResult(StudioCSharpHlsRunPolicySession Session,
    string EffectiveMode, string Disposition, IReadOnlyList<StudioCSharpHlsRunPolicyCheck> Checks,
    IReadOnlyList<StudioCSharpHlsRunPolicyStage> StageResults);

/// <summary>Stable refusal categories aligned with Core's policy-v1 reader.</summary>
public enum StudioCSharpHlsRunPolicyRefusal
{
    InvalidRequestedMode,
    InvalidSessionEnvelope,
    SessionModeMismatch,
    InvalidResultEnvelope,
    ResultSessionMismatch,
    EffectiveModeMismatch,
    AdmissionPromotion
}

/// <summary>Reads the proposed ADR-0023 policy fixture without enabling a production host route.</summary>
public static class CSharpHlsRunPolicyReader
{
    public const string Schema = "circuitweave.csharp-hls-run-policy/v1";
    public const int MaximumBytes = 64 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static readonly HashSet<string> Modes = new(StringComparer.Ordinal)
    {
        "Prototype", "Engineering", "Qualification"
    };

    private static readonly HashSet<string> Reasons = new(StringComparer.Ordinal)
    {
        "RequiredInput", "Semantic", "Integrity", "Schema", "Isolation", "Provenance", "Qualification"
    };

    private static readonly HashSet<string> CheckOutcomes = new(StringComparer.Ordinal)
    {
        "Passed", "Warning", "Refused", "NotRun"
    };

    private static readonly HashSet<string> StageOutcomes = new(StringComparer.Ordinal)
    {
        "NotRun", "Passed", "Refused", "Failed", "Cancelled", "Timeout"
    };

    /// <summary>Reads a policy session and reports a stable Core-compatible refusal category.</summary>
    public static bool TryReadSession(ReadOnlySpan<byte> bytes, string explicitRequestedMode,
        out StudioCSharpHlsRunPolicySession? session, out StudioCSharpHlsRunPolicyRefusal? refusal)
    {
        session = null;
        refusal = null;
        if (!Modes.Contains(explicitRequestedMode))
        { refusal = StudioCSharpHlsRunPolicyRefusal.InvalidRequestedMode; return false; }
        if (bytes.Length is < 1 or > MaximumBytes)
        { refusal = StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope; return false; }
        // Both validation and refusal classification inspect the same bounded input.
        byte[] frozen = bytes.ToArray();
        try
        {
            session = ReadSession(frozen, explicitRequestedMode);
            return true;
        }
        catch (InvalidDataException)
        {
            refusal = SessionRefusal(frozen, explicitRequestedMode);
            return false;
        }
    }

    /// <summary>Reads a policy result bound to the session and reports a stable refusal category.</summary>
    public static bool TryReadResult(ReadOnlySpan<byte> bytes, StudioCSharpHlsRunPolicySession expectedSession,
        out StudioCSharpHlsRunPolicyResult? result, out StudioCSharpHlsRunPolicyRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(expectedSession);
        result = null;
        refusal = null;
        if (bytes.Length is < 1 or > MaximumBytes)
        { refusal = StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope; return false; }
        byte[] frozen = bytes.ToArray();
        try
        {
            result = ReadResult(frozen, expectedSession);
            return true;
        }
        catch (InvalidDataException)
        {
            refusal = ResultRefusal(frozen, expectedSession);
            return false;
        }
    }

    private static StudioCSharpHlsRunPolicyRefusal SessionRefusal(ReadOnlySpan<byte> bytes,
        string explicitRequestedMode)
    {
        if (!Modes.Contains(explicitRequestedMode)) return StudioCSharpHlsRunPolicyRefusal.InvalidRequestedMode;
        if (bytes.Length is < 1 or > MaximumBytes)
            return StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope;
        try
        {
            using JsonDocument document = Parse(bytes);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope;
            if (root.TryGetProperty("requestedMode", out JsonElement mode) &&
                mode.ValueKind == JsonValueKind.String && mode.GetString() != explicitRequestedMode)
                return StudioCSharpHlsRunPolicyRefusal.SessionModeMismatch;
        }
        catch (InvalidDataException) { }
        return StudioCSharpHlsRunPolicyRefusal.InvalidSessionEnvelope;
    }

    private static StudioCSharpHlsRunPolicyRefusal ResultRefusal(ReadOnlySpan<byte> bytes,
        StudioCSharpHlsRunPolicySession expectedSession)
    {
        if (bytes.Length is < 1 or > MaximumBytes)
            return StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope;
        try
        {
            using JsonDocument document = Parse(bytes);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope;
            else
            {
                if (root.TryGetProperty("effectiveMode", out JsonElement effective) &&
                    effective.ValueKind == JsonValueKind.String && effective.GetString() != expectedSession.RequestedMode)
                    return StudioCSharpHlsRunPolicyRefusal.EffectiveModeMismatch;
                if (root.TryGetProperty("disposition", out JsonElement disposition) &&
                    disposition.ValueKind == JsonValueKind.String && disposition.GetString() != "CandidateOnly")
                    return StudioCSharpHlsRunPolicyRefusal.AdmissionPromotion;
                if (Different(root, "runId", expectedSession.RunId) ||
                    Different(root, "requestedMode", expectedSession.RequestedMode) ||
                    Different(root, "snapshotSha256", expectedSession.SnapshotSha256) ||
                    Different(root, "producerId", expectedSession.ProducerId) ||
                    Different(root, "semanticProfile", expectedSession.SemanticProfile))
                    return StudioCSharpHlsRunPolicyRefusal.ResultSessionMismatch;
            }
        }
        catch (InvalidDataException) { }
        return StudioCSharpHlsRunPolicyRefusal.InvalidResultEnvelope;
    }

    private static bool Different(JsonElement root, string name, string expected) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() != expected;

    public static StudioCSharpHlsRunPolicySession ReadSession(ReadOnlySpan<byte> bytes,
        string explicitRequestedMode)
    {
        if (!Modes.Contains(explicitRequestedMode))
            throw new InvalidDataException("Caller requested an unsupported C# HLS validation mode.");

        using JsonDocument document = Parse(bytes);
        JsonElement root = document.RootElement;
        RequireObject(root, ["schemaVersion", "runId", "requestedMode", "snapshotSha256", "producerId", "semanticProfile"]);
        if (Text(root, "schemaVersion") != Schema)
            throw new InvalidDataException("C# HLS run-policy session schema is unsupported.");

        string requestedMode = Text(root, "requestedMode");
        string snapshotSha256 = Text(root, "snapshotSha256");
        if (!Modes.Contains(requestedMode) || requestedMode != explicitRequestedMode)
            throw new InvalidDataException("C# HLS requested mode differs from the explicit host request.");
        if (!IsLowerSha256(snapshotSha256))
            throw new InvalidDataException("C# HLS run-policy snapshot SHA-256 must be lowercase hexadecimal.");

        return new StudioCSharpHlsRunPolicySession(Text(root, "runId"), requestedMode,
            snapshotSha256, Text(root, "producerId"), Text(root, "semanticProfile"));
    }

    public static StudioCSharpHlsRunPolicyResult ReadResult(ReadOnlySpan<byte> bytes,
        StudioCSharpHlsRunPolicySession expectedSession)
    {
        ArgumentNullException.ThrowIfNull(expectedSession);
        using JsonDocument document = Parse(bytes);
        JsonElement root = document.RootElement;
        RequireObject(root, ["schemaVersion", "runId", "requestedMode", "effectiveMode", "snapshotSha256",
            "producerId", "semanticProfile", "disposition", "checks", "stageResults"]);
        if (Text(root, "schemaVersion") != Schema)
            throw new InvalidDataException("C# HLS run-policy result schema is unsupported.");

        StudioCSharpHlsRunPolicySession session = new(Text(root, "runId"), Text(root, "requestedMode"),
            Text(root, "snapshotSha256"), Text(root, "producerId"), Text(root, "semanticProfile"));
        string effectiveMode = Text(root, "effectiveMode");
        if (!IsLowerSha256(session.SnapshotSha256))
            throw new InvalidDataException("C# HLS run-policy result snapshot SHA-256 must be lowercase hexadecimal.");
        if (session != expectedSession || !Modes.Contains(effectiveMode) || effectiveMode != expectedSession.RequestedMode)
            throw new InvalidDataException("C# HLS run-policy result session or effective mode does not match the host request.");
        if (Text(root, "disposition") != "CandidateOnly")
            throw new InvalidDataException("C# HLS run-policy result cannot promote candidate disposition.");

        StudioCSharpHlsRunPolicyCheck[] checks = ReadChecks(root.GetProperty("checks"), effectiveMode);
        StudioCSharpHlsRunPolicyStage[] stages = ReadStages(root.GetProperty("stageResults"));
        return new StudioCSharpHlsRunPolicyResult(session, effectiveMode, "CandidateOnly",
            Array.AsReadOnly(checks), Array.AsReadOnly(stages));
    }

    /// <summary>Checks that a result echoes the explicit mode requested by the host.</summary>
    public static StudioCSharpHlsRunPolicyResult ReadResult(ReadOnlySpan<byte> bytes,
        StudioCSharpHlsRunPolicySession expectedSession, string explicitRequestedMode)
    {
        ArgumentNullException.ThrowIfNull(expectedSession);
        if (!Modes.Contains(explicitRequestedMode) ||
            !string.Equals(expectedSession.RequestedMode, explicitRequestedMode, StringComparison.Ordinal))
            throw new InvalidDataException("C# HLS session differs from the explicit host mode request.");

        StudioCSharpHlsRunPolicyResult result = ReadResult(bytes, expectedSession);
        if (!string.Equals(result.EffectiveMode, explicitRequestedMode, StringComparison.Ordinal))
            throw new InvalidDataException("C# HLS producer effective mode differs from the explicit host request.");
        return result;
    }

    private static JsonDocument Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("C# HLS run-policy payload is empty or exceeds 64 KiB.");
        byte[] frozen = bytes.ToArray();
        JsonDocument document;
        try
        {
            // JsonDocument may defer decoding string tokens; refuse malformed raw
            // UTF-8 before interpreting any field or classifying a mismatch.
            _ = StrictUtf8.GetCharCount(frozen);
            document = JsonDocument.Parse(frozen, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("C# HLS run-policy payload is malformed JSON.", exception);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("C# HLS run-policy payload is malformed UTF-8.", exception);
        }

        try
        {
            CheckMembersAndStrings(document.RootElement);
            return document;
        }
        catch (InvalidOperationException exception)
        {
            // Deferred JSON property/string decoding (e.g. lone escaped
            // surrogate) can throw here, not in JsonDocument.Parse.
            document.Dispose();
            throw new InvalidDataException("C# HLS run-policy payload contains malformed JSON text.", exception);
        }
        catch (EncoderFallbackException exception)
        {
            document.Dispose();
            throw new InvalidDataException("C# HLS run-policy payload contains malformed Unicode.", exception);
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    private static void CheckMembersAndStrings(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                string name = property.Name;
                _ = StrictUtf8.GetByteCount(name);
                if (!names.Add(name))
                    throw new InvalidDataException("C# HLS run-policy payload contains a duplicate member.");
                CheckMembersAndStrings(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray()) CheckMembersAndStrings(item);
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            // Materialize every string, even in an unknown field, before any
            // field-level diagnostic can obscure malformed envelope data.
            _ = StrictUtf8.GetByteCount(element.GetString()!);
        }
    }

    private static void RequireObject(JsonElement element, string[] members)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("C# HLS run-policy object is invalid.");
        HashSet<string> expected = new(members, StringComparer.Ordinal);
        HashSet<string> actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject()) actual.Add(property.Name);
        if (!actual.SetEquals(expected))
            throw new InvalidDataException("C# HLS run-policy object has missing or unknown members.");
    }

    private static string Text(JsonElement element, string name)
    {
        JsonElement value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text ||
            text != text.Trim() || text.Length > 256)
            throw new InvalidDataException("C# HLS run-policy member is not a bounded nonempty string: " + name);
        return text;
    }

    private static StudioCSharpHlsRunPolicyCheck[] ReadChecks(JsonElement element, string effectiveMode)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > 128)
            throw new InvalidDataException("C# HLS run-policy checks must be a bounded array.");
        List<StudioCSharpHlsRunPolicyCheck> checks = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (JsonElement item in element.EnumerateArray())
        {
            RequireObject(item, ["id", "reason", "outcome"]);
            string id = Text(item, "id");
            string reason = Text(item, "reason");
            string outcome = Text(item, "outcome");
            if (!ids.Add(id) || !Reasons.Contains(reason) || !CheckOutcomes.Contains(outcome) ||
                outcome == "Warning" && (reason is not ("Provenance" or "Qualification") || effectiveMode == "Qualification"))
                throw new InvalidDataException("C# HLS run-policy check is duplicated or has an invalid reason/outcome.");
            checks.Add(new(id, reason, outcome));
        }
        return checks.ToArray();
    }

    private static StudioCSharpHlsRunPolicyStage[] ReadStages(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > 128)
            throw new InvalidDataException("C# HLS run-policy stage results must be a bounded array.");
        List<StudioCSharpHlsRunPolicyStage> stages = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (JsonElement item in element.EnumerateArray())
        {
            RequireObject(item, ["id", "outcome"]);
            string id = Text(item, "id");
            string outcome = Text(item, "outcome");
            if (!ids.Add(id) || !StageOutcomes.Contains(outcome))
                throw new InvalidDataException("C# HLS run-policy stage is duplicated or has an invalid outcome.");
            stages.Add(new(id, outcome));
        }
        return stages.ToArray();
    }

    private static bool IsLowerSha256(string value) => value.Length == 64 &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
}
