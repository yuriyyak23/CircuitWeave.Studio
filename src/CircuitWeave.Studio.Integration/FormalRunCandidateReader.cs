using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>A producer-declared formal run candidate, kept explicitly unqualified.</summary>
public sealed record StudioFormalRunCandidate(string ArtifactId, string ReceiptSha256,
    string ToolId, string ToolVersion, string ProofScopeId, string ClaimedStatus,
    string ReportArtifactId, string ReportSha256, int WitnessCount,
    string Qualification);

/// <summary>Reads inert formal receipts and verifies their exact manifest artifact links.</summary>
public sealed class FormalRunCandidateReader
{
    public const string Schema = "cwstudio.formal-run-candidate/v1";
    private const int MaximumReceiptBytes = 128 * 1024;

    public StudioFormalRunCandidate Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, StudioArtifactInspection receipt,
        ReadOnlyMemory<byte> bytes, ReadOnlyMemory<byte> reportBytes,
        StudioPublishedBuildState? buildState = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        ArgumentNullException.ThrowIfNull(receipt);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.SchemaVersion != StudioContractVersions.Project ||
            receipt.Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            !receipt.HasDeclaredDigest || bytes.Length is 0 or > MaximumReceiptBytes ||
            bytes.Length != receipt.ActualSize || receipt.Artifact.ByteLength != bytes.Length ||
            !Same(Hash(bytes.Span), receipt.ActualSha256) || !Same(Hash(bytes.Span), receipt.Artifact.Sha256))
            throw new InvalidDataException("Formal run receipt is not a bounded, manifest-bound candidate artifact.");

        using JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { MaxDepth = 12, AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        RejectDuplicateProperties(root, cancellationToken);
        string declaredTool = Text(root, "toolId", 16);
        string[] receiptFields = ["schemaVersion", "projectId", "buildId", "toolId", "toolVersion",
            "toolExecutableSha256", "proofScopeId", "mode", "engine", "topModule",
            "propertySetSha256", "propertyIds", "assumptionIds", "claimedStatus", "exitCode",
            "sourceDigest", "bindingsLockDigest", "hwirDigest", "targetDigest", "toolchainDigest",
            "referenceRtlArtifacts", "implementationRtlArtifacts", "reportArtifactId", "reportSha256",
            "reportByteLength", "witnesses", "disposition"];
        ExactWithOptional(root, declaredTool == "mcy" ? receiptFields.Append("mutationSuiteSha256").ToArray() : receiptFields,
            optional: declaredTool == "mcy" ? [] : ["mutationSuiteSha256"]);
        string schema = Text(root, "schemaVersion", 64);
        if (schema != Schema || Text(root, "disposition", 64) != "candidateUnqualified" ||
            Text(root, "projectId", 256) != project.ProjectId)
            throw new InvalidDataException("Unsupported, mismatched, or trust-raising formal run receipt.");

        string buildId = Text(root, "buildId", 256);
        string tool = Text(root, "toolId", 16);
        if (tool is not ("sby" or "eqy" or "mcy"))
            throw new InvalidDataException("Unsupported formal tool identity.");
        string version = Text(root, "toolVersion", 96);
        Digest(root, "toolExecutableSha256");
        string scope = Text(root, "proofScopeId", 256);
        if (receipt.Artifact.Id != $"ext14-formal-{tool}-{scope}" ||
            !string.Equals(Path.GetFileName(receipt.Artifact.RelativePath), $"ext14-formal-run-{tool}-{scope}.json",
                StringComparison.Ordinal))
            throw new InvalidDataException("Formal receipt manifest identity differs from its tool and scope.");
        _ = Text(root, "mode", 96); _ = Text(root, "engine", 96);
        _ = Text(root, "topModule", 256);
        Digest(root, "propertySetSha256");
        UniqueTextArray(root, "propertyIds", 1024, 256, allowEmpty: false, cancellationToken);
        UniqueTextArray(root, "assumptionIds", 1024, 256, allowEmpty: true, cancellationToken);
        if (tool == "mcy") Digest(root, "mutationSuiteSha256");
        else if (root.TryGetProperty("mutationSuiteSha256", out JsonElement mutation) && mutation.ValueKind != JsonValueKind.Null)
            Digest(root, "mutationSuiteSha256");
        string status = Text(root, "claimedStatus", 64);
        if (!root.TryGetProperty("exitCode", out JsonElement exit) || !exit.TryGetInt32(out _))
            throw new InvalidDataException("Invalid formal tool exit code declaration.");

        string sourceDigest = Digest(root, "sourceDigest");
        string lockDigest = Digest(root, "bindingsLockDigest");
        string hwirDigest = Digest(root, "hwirDigest");
        string toolchainDigest = Digest(root, "toolchainDigest");
        if (buildState is null)
            throw new InvalidDataException("Formal candidate requires a readable producer build-state sidecar.");
        if (buildState.ProjectId != project.ProjectId ||
            buildState.BuildId != buildId || !Same(buildState.SourceDigest, sourceDigest) ||
            !Same(buildState.BindingsLockDigest, lockDigest) || !Same(buildState.HwirDigest, hwirDigest) ||
            !Same(buildState.ToolchainDigest, toolchainDigest))
            throw new InvalidDataException("Formal receipt compile identity differs from unindexed producer build-state metadata.");
        StudioArtifactInspection[] locks = inspections.Where(item => item.Artifact.Kind == StudioArtifactKind.ToolchainLock).ToArray();
        if (locks.Length > 0 && (locks.Length != 1 || !locks[0].HasDeclaredDigest ||
            !Same(locks[0].ActualSha256, lockDigest)))
            throw new InvalidDataException("Formal receipt bindings-lock digest differs from the published lock bytes.");
        Digest(root, "targetDigest");
        MatchRtlArray(root, "referenceRtlArtifacts", inspections, cancellationToken);
        MatchRtlArray(root, "implementationRtlArtifacts", inspections, cancellationToken);

        string reportId = Text(root, "reportArtifactId", 256);
        string reportHash = Digest(root, "reportSha256");
        long reportLength = Count(root, "reportByteLength", 1, 32L * 1024 * 1024);
        MatchArtifact(inspections, reportId, StudioArtifactKind.VerificationReport, reportHash, reportLength);
        if (reportBytes.Length != reportLength || !Same(Hash(reportBytes.Span), reportHash))
            throw new InvalidDataException("Formal report bytes do not match the receipt pin.");
        using (JsonDocument reportDocument = JsonDocument.Parse(reportBytes,
                   new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false,
                       CommentHandling = JsonCommentHandling.Disallow }))
        {
            JsonElement reportRoot = reportDocument.RootElement;
            RejectDuplicateProperties(reportRoot, cancellationToken);
            if (Text(reportRoot, "toolId", 16) != tool ||
                Text(reportRoot, "proofScopeId", 256) != scope)
                throw new InvalidDataException("Formal report declares a different tool or proof scope.");
        }
        JsonElement witnesses = Required(root, "witnesses");
        if (witnesses.ValueKind != JsonValueKind.Array || witnesses.GetArrayLength() > 1024)
            throw new InvalidDataException("Formal witness list exceeds its bound.");
        HashSet<string> witnessIds = new(StringComparer.Ordinal);
        foreach (JsonElement witness in witnesses.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            Exact(witness, "artifactId", "sha256", "byteLength", "propertyId");
            string id = Text(witness, "artifactId", 256);
            if (!witnessIds.Add(id)) throw new InvalidDataException("Duplicate formal witness artifact.");
            string hash = Digest(witness, "sha256");
            long length = Count(witness, "byteLength", 1, 32L * 1024 * 1024);
            string propertyId = Text(witness, "propertyId", 256);
            JsonElement propertyIds = root.GetProperty("propertyIds");
            if (!propertyIds.EnumerateArray().Any(item => item.GetString() == propertyId))
                throw new InvalidDataException("Formal witness property is outside the candidate property set.");
            StudioArtifactInspection witnessArtifact = inspections.SingleOrDefault(item => item.Artifact.Id == id)
                ?? throw new InvalidDataException("Formal witness artifact is absent from the snapshot.");
            if (witnessArtifact.Artifact.Kind is not (StudioArtifactKind.VcdWaveform or StudioArtifactKind.FstWaveform))
                throw new InvalidDataException("Formal witness must be an indexed waveform artifact.");
            MatchArtifact(inspections, id, null, hash, length);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(receipt.Artifact.Id, receipt.ActualSha256, tool, version, scope,
            status, reportId, reportHash, witnesses.GetArrayLength(),
            "UNQUALIFIED producer-declared formal candidate; artifact bytes are manifest-bound; " +
            "selected compile digests are cross-checked only against unindexed producer build-state. " +
            "Producer status, tool identity and proof scope are not independently attested; StructuralOnly; Formal NotRun.");
    }

    private static void MatchRtlArray(JsonElement root, string property,
        IReadOnlyList<StudioArtifactInspection> inspections, CancellationToken token)
    {
        JsonElement array = Required(root, property);
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() is < 1 or > 16)
            throw new InvalidDataException("Formal RTL artifact list is outside its bound: " + property);
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (JsonElement item in array.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            Exact(item, "artifactId", "sha256");
            string id = Text(item, "artifactId", 256);
            if (!ids.Add(id)) throw new InvalidDataException("Duplicate formal RTL artifact link.");
            MatchArtifact(inspections, id, StudioArtifactKind.SystemVerilog, Digest(item, "sha256"), null);
        }
    }

    private static void MatchArtifact(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind? kind, string digest, long? length)
    {
        StudioArtifactInspection[] matches = inspections.Where(x => x.Artifact.Id == id).ToArray();
        if (matches.Length != 1 || kind.HasValue && matches[0].Artifact.Kind != kind.Value ||
            !matches[0].HasDeclaredDigest || !Same(matches[0].Artifact.Sha256, digest) ||
            !Same(matches[0].ActualSha256, digest) || length.HasValue &&
            (matches[0].ActualSize != length || matches[0].Artifact.ByteLength != length))
            throw new InvalidDataException("Formal receipt artifact link does not match unique manifest bytes: " + id);
    }

    private static void UniqueTextArray(JsonElement root, string name, int maxItems, int maxText,
        bool allowEmpty, CancellationToken token)
    {
        JsonElement array = Required(root, name);
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > maxItems ||
            !allowEmpty && array.GetArrayLength() == 0)
            throw new InvalidDataException("Formal receipt list is outside its bound: " + name);
        HashSet<string> values = new(StringComparer.Ordinal);
        foreach (JsonElement item in array.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: > 0 } value ||
                value.Length > maxText || value.Any(char.IsControl) || !values.Add(value))
                throw new InvalidDataException("Invalid or duplicate formal receipt entry: " + name);
        }
    }

    private static void RejectDuplicateProperties(JsonElement element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate formal receipt property.");
                RejectDuplicateProperties(property.Value, token);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement value in element.EnumerateArray()) RejectDuplicateProperties(value, token);
    }

    private static void Exact(JsonElement root, params string[] names) => ExactWithOptional(root, names);

    private static void ExactWithOptional(JsonElement root, string[] names, string[]? optional = null)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Formal receipt must be a JSON object.");
        optional ??= [];
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (!found.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal) &&
                !optional.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate formal receipt property.");
        if (names.Any(name => !found.Contains(name)))
            throw new InvalidDataException("Formal receipt property set is incomplete.");
    }

    private static JsonElement Required(JsonElement root, string name) => root.TryGetProperty(name, out JsonElement value)
        ? value : throw new InvalidDataException("Missing formal receipt property: " + name);
    private static string Text(JsonElement root, string name, int max)
    {
        JsonElement value = Required(root, name);
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text ||
            text.Length > max || text.Any(char.IsControl)) throw new InvalidDataException("Invalid formal receipt text: " + name);
        return text;
    }
    private static string Digest(JsonElement root, string name)
    {
        string value = Text(root, name, 64);
        if (value.Length != 64 || value.Any(c => !Uri.IsHexDigit(c))) throw new InvalidDataException("Invalid formal receipt SHA-256: " + name);
        return value.ToLowerInvariant();
    }
    private static long Count(JsonElement root, string name, long min, long max)
    {
        JsonElement value = Required(root, name);
        if (!value.TryGetInt64(out long count) || count < min || count > max) throw new InvalidDataException("Invalid formal receipt length: " + name);
        return count;
    }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
