using System.Globalization;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.EvidenceExplorer;

// This is a local, untrusted metadata projection, NOT an attestation schema or proof verifier.
public enum EvidenceDisposition { NotRun, Unqualified, Blocked }
public enum EvidenceNodeState { Missing, Declared, Mismatched, Invalid, Unanchored }

public sealed record EvidenceInspectionContext(
    DateTimeOffset EvaluatedAtUtc,
    string? ExpectedTarget = null,
    string? ExpectedSmtContext = null,
    string? SourceDigest = null,
    string? BindingsLockDigest = null,
    string? HwirDigest = null,
    string? RtlDigest = null,
    string? TargetDigest = null,
    string? ToolchainDigest = null)
{
    // Expectations come from the caller's independently selected snapshot, not from report JSON.
    // Init-only additions preserve the existing public positional constructor.
    public string? EvidenceDigest { get; init; }
    public string? ExpectedDesign { get; init; }
    public string? ExpectedOracle { get; init; }
    public IReadOnlyList<string>? ExpectedProperties { get; init; }
    public long? ExpectedCycleStart { get; init; }
    public long? ExpectedCycleEnd { get; init; }
}

public sealed record EvidenceProvenanceNode(
    string Id, string Label, string? DeclaredDigest, string? ExpectedDigest, EvidenceNodeState State);

public sealed record EvidenceProvenanceLink(string FromId, string ToId);
public sealed record EvidenceAuditDiagnostic(string Code, string Message, bool Blocks);

public sealed record EvidenceDeclaredScope(
    string? Design, string? Target, string? SmtContext, string? Oracle,
    IReadOnlyList<string> Properties, long? CycleStart, long? CycleEnd);

public sealed record EvidenceInspectionResult(
    EvidenceDisposition Disposition, StudioDocumentTrust Trust,
    string? ReportId, string? DeclaredStatus, DateTimeOffset? CreatedUtc,
    string? ToolchainName, DateTimeOffset? ToolchainExpiresUtc,
    EvidenceDeclaredScope Scope, IReadOnlyList<EvidenceProvenanceNode> Nodes,
    IReadOnlyList<EvidenceProvenanceLink> Links, IReadOnlyList<EvidenceAuditDiagnostic> Diagnostics);

public static class EvidenceMetadataExplorer
{
    public const string MetadataSchema = "cwstudio.evidence-metadata/v1";
    public const int MaxReportBytes = 256 * 1024;
    private const int MaxJsonDepth = 16;
    private static readonly string[] UtcTimestampFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"
    ];

    private static readonly (string Id, string Label, string JsonName)[] Chain =
    [
        ("source", "Source", "sourceDigest"),
        ("bindingsLock", "Bindings lock", "bindingsLockDigest"),
        ("hwir", "HWIR", "hwirDigest"),
        ("rtl", "RTL", "rtlDigest"),
        ("target", "Target", "targetDigest"),
        ("toolchain", "Toolchain", "toolchainDigest"),
        ("evidence", "Evidence", "evidenceDigest")
    ];

    private static readonly EvidenceProvenanceLink[] ChainLinks =
    [
        new("source", "bindingsLock"),
        new("bindingsLock", "hwir"),
        new("hwir", "rtl"),
        new("rtl", "evidence"),
        new("target", "evidence"),
        new("toolchain", "evidence")
    ];

    /// <summary>Reads data only; neither this API nor its callers may upgrade document trust from its result.</summary>
    public static EvidenceInspectionResult Inspect(
        ReadOnlyMemory<byte> utf8Json, EvidenceInspectionContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        if (utf8Json.IsEmpty)
            return Empty(EvidenceDisposition.NotRun, "NotRun", "No verification report supplied.", false);
        if (utf8Json.Length > MaxReportBytes)
            return Empty(EvidenceDisposition.Blocked, "ReportTooLarge", "Report exceeds 256 KiB.", true);

        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8Json, new JsonDocumentOptions
            {
                MaxDepth = MaxJsonDepth,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            cancellationToken.ThrowIfCancellationRequested();
            ValidateTree(document.RootElement, cancellationToken);
            JsonElement root = document.RootElement;
            RequireObject(root, "report");
            AllowOnly(root, "schemaVersion", "reportId", "declaredStatus", "createdUtc",
                "scope", "provenance", "toolchain", "claimedSignature");

            if (Text(root, "schemaVersion") != MetadataSchema)
                return Empty(EvidenceDisposition.Blocked, "UnknownSchema",
                    "Unsupported or missing evidence metadata schema.", true);

            List<EvidenceAuditDiagnostic> issues = new List<EvidenceAuditDiagnostic>();
            string? reportId = Text(root, "reportId");
            string? claim = Text(root, "declaredStatus");
            DateTimeOffset? created = Date(root, "createdUtc");
            if (string.IsNullOrWhiteSpace(reportId)) Add(issues, "MissingReportId", "Report ID is missing.");
            if (!created.HasValue) Add(issues, "MissingTimestamp", "Report creation timestamp is missing.");
            else if (created.Value > context.EvaluatedAtUtc)
                Add(issues, "FutureTimestamp", "Report timestamp is later than the evaluation time.");

            JsonElement? scopeJson = Object(root, "scope");
            EvidenceDeclaredScope scope = ReadScope(scopeJson, context, issues);
            JsonElement? toolJson = Object(root, "toolchain");
            if (toolJson.HasValue)
                AllowOnly(toolJson.Value, "name", "expiresUtc");
            string? toolName = toolJson.HasValue ? Text(toolJson.Value, "name") : null;
            DateTimeOffset? toolExpiry = toolJson.HasValue ? Date(toolJson.Value, "expiresUtc") : null;
            if (string.IsNullOrWhiteSpace(toolName))
                Add(issues, "MissingToolchain", "Toolchain name is missing.");
            if (!toolExpiry.HasValue)
                Add(issues, "MissingToolchainExpiry", "Toolchain expiry timestamp is missing.");
            else if (toolExpiry.Value <= context.EvaluatedAtUtc)
                Add(issues, "ExpiredToolchain", "Declared toolchain validity has expired.");

            JsonElement? provenance = Object(root, "provenance");
            if (provenance.HasValue)
                AllowOnly(provenance.Value, "sourceDigest", "bindingsLockDigest",
                    "hwirDigest", "rtlDigest", "targetDigest", "toolchainDigest", "evidenceDigest");

            Dictionary<string, string?> anchors = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["source"] = context.SourceDigest,
                ["bindingsLock"] = context.BindingsLockDigest,
                ["hwir"] = context.HwirDigest,
                ["rtl"] = context.RtlDigest,
                ["target"] = context.TargetDigest,
                ["toolchain"] = context.ToolchainDigest,
                ["evidence"] = context.EvidenceDigest
            };
            List<EvidenceProvenanceNode> nodes = new List<EvidenceProvenanceNode>(Chain.Length);
            foreach ((string? id, string? label, string? jsonName) in Chain)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? declared = provenance.HasValue ? Text(provenance.Value, jsonName) : null;
                string? anchor = anchors[id];
                EvidenceNodeState state;
                if (string.IsNullOrWhiteSpace(declared))
                {
                    Add(issues, "MissingDigest:" + id, label + " digest is missing.");
                    state = EvidenceNodeState.Missing;
                }
                else if (!ValidDigest(declared))
                {
                    Add(issues, "InvalidDigest:" + id, label + " digest must be 64 hexadecimal characters.");
                    state = EvidenceNodeState.Invalid;
                }
                else if (string.IsNullOrWhiteSpace(anchor))
                {
                    Add(issues, "MissingAnchor:" + id, label + " has no independent digest anchor.");
                    state = EvidenceNodeState.Unanchored;
                }
                else if (!ValidDigest(anchor))
                {
                    Add(issues, "InvalidAnchor:" + id, label + " expected digest is malformed.");
                    state = EvidenceNodeState.Unanchored;
                }
                else if (!string.Equals(declared, anchor, StringComparison.OrdinalIgnoreCase))
                {
                    Add(issues, "DigestMismatch:" + id, label + " digest does not match its expected artifact anchor.");
                    state = EvidenceNodeState.Mismatched;
                }
                else
                {
                    // Even when hashes match, this remains an untrusted metadata claim, not proof.
                    state = EvidenceNodeState.Declared;
                }
                nodes.Add(new EvidenceProvenanceNode(id, label, declared, anchor, state));
            }

            JsonElement? signature = Object(root, "claimedSignature");
            if (signature.HasValue)
            {
                AllowOnly(signature.Value, "signer", "signature");
                _ = Text(signature.Value, "signer");
                _ = Text(signature.Value, "signature");
                issues.Add(new("UntrustedSignature",
                    "Signature is self-declared metadata; no independent authority was consulted.", false));
            }
            if (string.IsNullOrWhiteSpace(claim))
                Add(issues, "MissingDeclaredStatus", "The report does not declare an evidence status.");
            else if (new[] { "Failed", "Blocked", "NotRun", "Unknown" }
                         .Contains(claim, StringComparer.OrdinalIgnoreCase))
                Add(issues, "DeclaredNonPass",
                    "The report declares a failed, blocked or non-run result; it cannot be presented as unqualified evidence.");
            else if (new[] { "Verified", "Passed" }
                         .Contains(claim, StringComparer.OrdinalIgnoreCase))
                issues.Add(new("UntrustedVerdict",
                    "The report's declared verdict is not an independent verification result.", false));
            else if (!string.Equals(claim, "Unqualified", StringComparison.OrdinalIgnoreCase))
                Add(issues, "UnsupportedDeclaredStatus", "Unknown declared evidence status.");

            if (!issues.Any(x => x.Blocks))
                issues.Add(new("NoIndependentVerifier",
                    "No reviewed independent evidence authority is configured; proof is UNQUALIFIED.", false));
            return new EvidenceInspectionResult(
                issues.Any(x => x.Blocks) ? EvidenceDisposition.Blocked : EvidenceDisposition.Unqualified,
                StudioDocumentTrust.Untrusted, reportId, claim, created, toolName, toolExpiry,
                scope, nodes.AsReadOnly(), Array.AsReadOnly(ChainLinks.ToArray()),
                issues.AsReadOnly());
        }
        catch (JsonException)
        {
            return Empty(EvidenceDisposition.Blocked, "MalformedMetadata",
                "Malformed, duplicate, unsupported or wrongly typed evidence metadata.", true);
        }
    }

    public static async Task<EvidenceInspectionResult> InspectAsync(
        Stream stream, EvidenceInspectionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        using MemoryStream buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = await stream.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (count == 0) break;
                if (buffer.Length + count > MaxReportBytes)
                    return Empty(EvidenceDisposition.Blocked, "ReportTooLarge", "Report exceeds 256 KiB.", true);
                buffer.Write(chunk, 0, count);
            }
        }
        catch (IOException)
        {
            return Empty(EvidenceDisposition.Blocked, "ReadFailed", "Unable to read evidence report.", true);
        }
        return Inspect(buffer.ToArray(), context, cancellationToken);
    }

    private static EvidenceDeclaredScope ReadScope(
        JsonElement? value, EvidenceInspectionContext context, List<EvidenceAuditDiagnostic> issues)
    {
        if (!value.HasValue)
        {
            Add(issues, "MissingScope", "Exact verification scope is missing.");
            return new(null, null, null, null, Array.Empty<string>(), null, null);
        }
        JsonElement item = value.Value;
        AllowOnly(item, "design", "target", "smtContext", "oracle", "properties", "cycleStart", "cycleEnd");
        string? design = Text(item, "design"), target = Text(item, "target");
        string? smt = Text(item, "smtContext"), oracle = Text(item, "oracle");
        long? start = Integer(item, "cycleStart"), end = Integer(item, "cycleEnd");
        List<string> properties = new List<string>();
        if (item.TryGetProperty("properties", out JsonElement list) && list.ValueKind != JsonValueKind.Null)
        {
            if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > 128)
                throw new JsonException("Invalid properties");
            foreach (JsonElement element in list.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.String) throw new JsonException("Invalid property");
                string name = element.GetString()!;
                if (string.IsNullOrWhiteSpace(name) || properties.Contains(name, StringComparer.Ordinal))
                    throw new JsonException("Empty or repeated property");
                properties.Add(name);
            }
        }
        if (string.IsNullOrWhiteSpace(design) || string.IsNullOrWhiteSpace(target) ||
            string.IsNullOrWhiteSpace(smt) || properties.Count == 0 ||
            !start.HasValue || !end.HasValue || start < 0 || end < start)
            Add(issues, "IncompleteScope", "Design, target, SMT context, property set and valid cycle bounds are required.");
        if (string.IsNullOrWhiteSpace(oracle))
            Add(issues, "MissingOracle", "An oracle identifier is not declared.");
        if (string.IsNullOrWhiteSpace(context.ExpectedTarget))
            Add(issues, "UnanchoredTarget", "No independently selected target was supplied by the caller.");
        else if (target is not null && !string.Equals(context.ExpectedTarget, target, StringComparison.Ordinal))
            Add(issues, "TargetMismatch", "Declared target differs from the selected target.");
        if (string.IsNullOrWhiteSpace(context.ExpectedSmtContext))
            Add(issues, "UnanchoredSmtContext", "No independently selected SMT context was supplied by the caller.");
        else if (smt is not null && !string.Equals(context.ExpectedSmtContext, smt, StringComparison.Ordinal))
            Add(issues, "SmtContextMismatch", "Declared SMT context differs from the selected context.");

        if (string.IsNullOrWhiteSpace(context.ExpectedDesign))
            Add(issues, "UnanchoredDesign", "No independently selected design was supplied.");
        else if (design is not null && !string.Equals(context.ExpectedDesign, design, StringComparison.Ordinal))
            Add(issues, "DesignMismatch", "Declared design differs from the selected design.");

        if (string.IsNullOrWhiteSpace(context.ExpectedOracle))
            Add(issues, "UnanchoredOracle", "No independently selected oracle identifier was supplied.");
        else if (oracle is not null && !string.Equals(context.ExpectedOracle, oracle, StringComparison.Ordinal))
            Add(issues, "OracleMismatch", "Declared oracle differs from the selected oracle.");

        if (context.ExpectedProperties is not { Count: > 0 } selected ||
            selected.Any(string.IsNullOrWhiteSpace) ||
            selected.Distinct(StringComparer.Ordinal).Count() != selected.Count)
            Add(issues, "UnanchoredProperties", "No valid independently selected proof property set was supplied.");
        else if (!new HashSet<string>(selected, StringComparer.Ordinal).SetEquals(properties))
            Add(issues, "ProofPropertiesMismatch", "Declared proof property set differs from the selected set.");

        if (!context.ExpectedCycleStart.HasValue || !context.ExpectedCycleEnd.HasValue ||
            context.ExpectedCycleStart < 0 || context.ExpectedCycleEnd < context.ExpectedCycleStart)
            Add(issues, "UnanchoredCycleBounds", "No valid independently selected cycle interval was supplied.");
        else if (start != context.ExpectedCycleStart || end != context.ExpectedCycleEnd)
            Add(issues, "CycleScopeMismatch", "Declared proof cycle interval differs from the selected interval.");

        return new(design, target, smt, oracle, properties.AsReadOnly(), start, end);
    }

    private static EvidenceInspectionResult Empty(
        EvidenceDisposition disposition, string code, string message, bool blocks)
    {
        EvidenceProvenanceNode[] nodes = Chain.Select(x => new EvidenceProvenanceNode(
            x.Id, x.Label, null, null, EvidenceNodeState.Missing)).ToArray();
        return new(disposition, StudioDocumentTrust.Untrusted,
            null, null, null, null, null,
            new(null, null, null, null, Array.Empty<string>(), null, null),
            Array.AsReadOnly(nodes), Array.AsReadOnly(ChainLinks.ToArray()),
            Array.AsReadOnly(new[] { new EvidenceAuditDiagnostic(code, message, blocks) }));
    }

    private static void ValidateTree(JsonElement element, CancellationToken token, int depth = 0)
    {
        token.ThrowIfCancellationRequested();
        if (depth > MaxJsonDepth) throw new JsonException("Too deep");
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name.Length > 128 || !names.Add(property.Name))
                    throw new JsonException("Duplicate or oversized property");
                ValidateTree(property.Value, token, depth + 1);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray()) ValidateTree(child, token, depth + 1);
        }
        else if (element.ValueKind == JsonValueKind.String && element.GetString()!.Length > 4096)
            throw new JsonException("Oversized string");
    }

    private static JsonElement? Object(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return null;
        RequireObject(value, name);
        return value;
    }

    private static void RequireObject(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new JsonException(name + " must be an object");
    }

    private static void AllowOnly(JsonElement value, params string[] allowed)
    {
        foreach (JsonProperty property in value.EnumerateObject())
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
                throw new JsonException("Unknown property");
    }

    private static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.String) throw new JsonException("Expected string");
        return value.GetString();
    }

    private static long? Integer(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long n))
            throw new JsonException("Expected signed 64-bit integer");
        return n;
    }

    private static DateTimeOffset? Date(JsonElement element, string name)
    {
        string? text = Text(element, name);
        if (text is null) return null;
        if (!DateTimeOffset.TryParseExact(text, UtcTimestampFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset parsed))
            throw new JsonException("Expected ISO-8601 UTC timestamp with a trailing Z");
        return parsed;
    }

    private static bool ValidDigest(string text) =>
        text.Length == 64 && text.All(c =>
            (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));

    private static void Add(List<EvidenceAuditDiagnostic> issues, string code, string message) =>
        issues.Add(new(code, message, true));
}
