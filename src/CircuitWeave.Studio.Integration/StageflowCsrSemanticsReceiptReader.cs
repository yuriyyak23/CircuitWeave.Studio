using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Unqualified producer-reported CSR/StageFlow software cross-check metadata.</summary>
public sealed record StudioStageflowCsrSemanticsReceipt(string ReceiptSha256, string Status,
    int VectorCount, int RegisteredAddressCount, int AddressInputCount, int PrivilegeValueCount,
    int OperationCount, int StateVariantCount, int IntegratedCallEventCaseCount,
    string Qualification, string SourceInventorySha256, string CaptureIndexSha256,
    string CaptureReceiptSha256);

/// <summary>Reads one exact StageFlow CSR publication as bounded inert data; it does not validate semantic truth.</summary>
public sealed class StageflowCsrSemanticsReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-stageflow-cycle-csr";
    public const string SemanticsArtifactId = "stageflow-cycle-csr-semantic-crosscheck";
    public const string SourceInventoryArtifactId = "stageflow-cycle-csr-source-inventory";
    public const string CaptureIndexArtifactId = "stageflow-cycle-csr-capture-index";
    public const string CaptureReceiptArtifactId = "stageflow-cycle-csr-capture-receipt";
    private const int MaximumSemanticsBytes = 16 * 1024;
    private const int MaximumCaptureIndexBytes = 16 * 1024;
    private const int MaximumCaptureReceiptBytes = 4 * 1024;
    private const int MaximumSourceInventoryBytes = 32 * 1024;
    private const string SemanticsSchema = "circuitweave.csr-hwir-software-semantics-crosscheck/v1";
    private const string CaptureIndexSchema = "circuitweave.csr-source-capture-index/v1";
    private const string CaptureReceiptSchema = "circuitweave.stageflow-csr-source-capture-receipt/v1";
    private const string SourceInventorySchema = "circuitweave.source-coverage-index/v1";
    private const string ExpectedScope = "combinational one-event outputs and next-value muxes; no reservation timing, exception runtime, physical memory, clock, reset, RTL or Golden equivalence";

    public StudioStageflowCsrSemanticsReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlyMemory<byte> semanticsBytes, ReadOnlyMemory<byte> captureIndexBytes,
        ReadOnlyMemory<byte> captureReceiptBytes, ReadOnlyMemory<byte> sourceInventoryBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported StageFlow CSR project.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("StageFlow CSR artifacts are not a unique projection of the loaded manifest.");

        StudioArtifactInspection semanticsArtifact = One(inspections, SemanticsArtifactId, StudioArtifactKind.CandidateRunProvenance);
        StudioArtifactInspection captureIndexArtifact = One(inspections, CaptureIndexArtifactId, StudioArtifactKind.CandidateRunProvenance);
        StudioArtifactInspection captureReceiptArtifact = One(inspections, CaptureReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance);
        StudioArtifactInspection sourceInventoryArtifact = One(inspections, SourceInventoryArtifactId, StudioArtifactKind.SourceInventory);
        CheckBytes(semanticsArtifact, semanticsBytes, MaximumSemanticsBytes);
        CheckBytes(captureIndexArtifact, captureIndexBytes, MaximumCaptureIndexBytes);
        CheckBytes(captureReceiptArtifact, captureReceiptBytes, MaximumCaptureReceiptBytes);
        CheckBytes(sourceInventoryArtifact, sourceInventoryBytes, MaximumSourceInventoryBytes);
        cancellationToken.ThrowIfCancellationRequested();

        using JsonDocument semanticsDoc = Parse(semanticsBytes);
        using JsonDocument indexDoc = Parse(captureIndexBytes);
        using JsonDocument captureReceiptDoc = Parse(captureReceiptBytes);
        using JsonDocument inventoryDoc = Parse(sourceInventoryBytes);
        JsonElement semantics = semanticsDoc.RootElement;
        JsonElement index = indexDoc.RootElement;
        JsonElement captureReceipt = captureReceiptDoc.RootElement;
        JsonElement inventory = inventoryDoc.RootElement;

        Exact(semantics, "schema", "status", "comparison", "vectors", "registeredAddresses", "addressInputs",
            "privilegeValues", "operations", "stateVariants", "integratedCallEventVectors", "integratedCallEventResult", "scope");
        if (Text(semantics, "schema", 128) != SemanticsSchema || Text(semantics, "status", 32) != "passed" ||
            Text(semantics, "comparison", 256) != "independent HWIR interpreter vs separately coded CsrFile dictionary/policy oracle" ||
            Text(semantics, "integratedCallEventResult", 256) != "passed for body gate, pipeline enable, abstract reservation success/failure and ulong wrap boundary" ||
            Text(semantics, "scope", 512) != ExpectedScope)
            throw new InvalidDataException("Unsupported or trust-raising StageFlow CSR semantic cross-check declaration.");

        int vectors = Count(semantics, "vectors", 1, 100_000);
        int registeredAddresses = Count(semantics, "registeredAddresses", 1, 4096);
        int addressInputs = Count(semantics, "addressInputs", registeredAddresses, 8192);
        int privileges = Count(semantics, "privilegeValues", 1, 256);
        int operations = Count(semantics, "operations", 1, 64);
        int variants = Count(semantics, "stateVariants", 1, 64);
        int callCases = Count(semantics, "integratedCallEventVectors", 1, 100_000);
        if (callCases > vectors)
            throw new InvalidDataException("StageFlow CSR integrated call-event count exceeds the declared vector total.");

        Exact(index, "schema", "status", "baseCommit", "scope", "files");
        if (Text(index, "schema", 128) != CaptureIndexSchema ||
            Text(index, "status", 64) != "seven-listed-source-files-hash-checked" ||
            Text(index, "scope", 256) != "Seven active source files used by CSR/StageFlow projection only; not project or symbol closure.")
            throw new InvalidDataException("Unsupported StageFlow CSR source capture index.");
        string baseCommit = Text(index, "baseCommit", 40);
        if (baseCommit.Length != 40 || !IsHex(baseCommit)) throw new InvalidDataException("Invalid StageFlow CSR capture base commit.");
        JsonElement files = index.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() != 7)
            throw new InvalidDataException("StageFlow CSR capture index must contain exactly seven file entries.");
        Dictionary<string, (string AbsolutePath, string Sha, int Length)> indexedSources = new Dictionary<string, (string AbsolutePath, string Sha, int Length)>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement file in files.EnumerateArray())
        {
            Exact(file, "path", "relativePath", "sha256", "length");
            string path = Text(file, "path", 2048);
            string relative = NormalizeRelativePath(Text(file, "relativePath", 512));
            string absolute = NormalizeAbsolutePath(path);
            if (!absolute.EndsWith("/" + relative, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("StageFlow CSR capture-index source path does not match its relative path.");
            if (!indexedSources.TryAdd(relative, (absolute, Hash(file, "sha256"), Count(file, "length", 1, 1_000_000))))
                throw new InvalidDataException("StageFlow CSR capture index contains duplicate normalized source paths.");
        }

        Exact(captureReceipt, "schema", "sourceInventorySha256", "sourceSetDigest", "checkedFiles", "sourceInventoryStatus");
        if (Text(captureReceipt, "schema", 128) != CaptureReceiptSchema ||
            Text(captureReceipt, "sourceInventoryStatus", 64) != "partial excerpt-only" ||
            Count(captureReceipt, "checkedFiles", 1, 7) != 7)
            throw new InvalidDataException("Unsupported StageFlow CSR capture receipt.");
        string inventorySha = Hash(captureReceipt, "sourceInventorySha256");
        RequireDigest(inventorySha, sourceInventoryArtifact.ActualSha256, "source-inventory");
        _ = Hash(captureReceipt, "sourceSetDigest"); // Producer-declared set identity; no source authenticity is inferred.

        Exact(inventory, "schema", "disposition", "project", "configuration", "semanticReportSha256", "symbols", "captureVerification", "capturedSourceFiles");
        if (Text(inventory, "schema", 128) != SourceInventorySchema ||
            Text(inventory, "disposition", 64) != "incomplete-unqualified" ||
            Text(inventory, "configuration", 64) != "Debug")
            throw new InvalidDataException("Unsupported StageFlow CSR source inventory profile.");
        string semanticReportSha = Hash(inventory, "semanticReportSha256");
        RequireDigest(semanticReportSha, semanticsArtifact.ActualSha256, "semantic-crosscheck");

        JsonElement verification = inventory.GetProperty("captureVerification");
        Exact(verification, "schema", "status", "semanticReportSha256", "sourceCaptureSha256", "projectGraphSha256", "scope", "checkedFiles", "rootProject");
        if (Text(verification, "schema", 128) != "circuitweave.source-capture-check/v1" ||
            Text(verification, "status", 64) != "producer-reported-listed-inputs-match" ||
            Text(verification, "scope", 256) != "Seven hash-checked source files used by CSR/StageFlow projection; not project closure or complete source inventory." ||
            Text(verification, "rootProject", 64) != "not-captured" ||
            Count(verification, "checkedFiles", 1, 7) != 7 ||
            !Same(Hash(verification, "semanticReportSha256"), semanticReportSha) ||
            !Same(Hash(verification, "sourceCaptureSha256"), Hash(captureReceipt, "sourceSetDigest")))
            throw new InvalidDataException("StageFlow CSR inventory capture cross-reference mismatch.");
        _ = Hash(verification, "projectGraphSha256"); // Unbound producer claim.

        JsonElement captured = inventory.GetProperty("capturedSourceFiles");
        if (captured.ValueKind != JsonValueKind.Array || captured.GetArrayLength() != indexedSources.Count)
            throw new InvalidDataException("StageFlow CSR inventory source-file list does not match its capture index.");
        HashSet<string> seenInventoryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int matchedInventorySources = 0;
        foreach (JsonElement file in captured.EnumerateArray())
        {
            Exact(file, "path", "sha256", "length");
            string absolute = NormalizeAbsolutePath(Text(file, "path", 2048)); // Never surfaced.
            if (!seenInventoryPaths.Add(absolute))
                throw new InvalidDataException("StageFlow CSR source inventory contains duplicate normalized paths.");
            KeyValuePair<string, (string AbsolutePath, string Sha, int Length)>[] matches = indexedSources
                .Where(item => absolute.EndsWith("/" + item.Key, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || !Same(absolute, matches[0].Value.AbsolutePath) ||
                !Same(Hash(file, "sha256"), matches[0].Value.Sha) ||
                Count(file, "length", 1, 1_000_000) != matches[0].Value.Length)
                throw new InvalidDataException("StageFlow CSR inventory source path, digest and size do not match the capture index.");
            matchedInventorySources++;
        }
        if (matchedInventorySources != indexedSources.Count)
            throw new InvalidDataException("StageFlow CSR source inventory does not cover every unique capture-index path.");

        return new(semanticsArtifact.ActualSha256.ToLowerInvariant(), "passed (producer-reported)", vectors,
            registeredAddresses, addressInputs, privileges, operations, variants, callCases,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; no RTL, timing, reset, Golden or hardware equivalence claim",
            sourceInventoryArtifact.ActualSha256.ToLowerInvariant(), captureIndexArtifact.ActualSha256.ToLowerInvariant(),
            captureReceiptArtifact.ActualSha256.ToLowerInvariant());
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 12 });

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> inspections, string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] found = inspections.Where(x => x.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind)
            throw new InvalidDataException("Missing or incorrectly typed StageFlow CSR artifact: " + id);
        return found[0];
    }

    private static void CheckBytes(StudioArtifactInspection artifact, ReadOnlyMemory<byte> bytes, int maximum)
    {
        if (bytes.Length is 0 || bytes.Length > maximum || !artifact.HasDeclaredDigest || artifact.ActualSize != bytes.Length ||
            artifact.Artifact.ByteLength != artifact.ActualSize || !Same(artifact.Artifact.Sha256, artifact.ActualSha256) ||
            !Same(Convert.ToHexString(SHA256.HashData(bytes.Span)), artifact.ActualSha256))
            throw new InvalidDataException("StageFlow CSR bytes do not match their bounded manifest pin: " + artifact.Artifact.Id);
    }

    private static void RequireDigest(string declared, string actual, string field)
    { if (!Same(declared, actual)) throw new InvalidDataException("StageFlow CSR " + field + " digest does not bind to manifest bytes."); }

    private static void Exact(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected StageFlow CSR receipt object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty p in value.EnumerateObject())
            if (!seen.Add(p.Name) || !names.Contains(p.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate StageFlow CSR receipt property.");
        if (seen.Count != names.Length || names.Any(n => !seen.Contains(n)))
            throw new InvalidDataException("StageFlow CSR receipt property set is incomplete.");
    }

    private static string Text(JsonElement parent, string name, int maximum)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > maximum || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid StageFlow CSR text: " + name);
        return text;
    }

    private static string Hash(JsonElement parent, string name)
    { string value = Text(parent, name, 64); if (value.Length != 64 || !IsHex(value)) throw new InvalidDataException("Invalid StageFlow CSR digest: " + name); return value; }
    private static int Count(JsonElement parent, string name, int min, int max)
    { if (!parent.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int n) || n < min || n > max) throw new InvalidDataException("Invalid StageFlow CSR count: " + name); return n; }
    private static bool IsHex(string value) => value.All(Uri.IsHexDigit);
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeRelativePath(string path)
    {
        if (Path.IsPathRooted(path) || path.Contains('\\') || path.Contains(':') || path.Contains('\0'))
            throw new InvalidDataException("Invalid StageFlow CSR relative source path.");
        string[] segments = path.Split('/');
        if (segments.Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Invalid StageFlow CSR relative source path.");
        return string.Join('/', segments);
    }

    private static string NormalizeAbsolutePath(string path)
    {
        if (!Path.IsPathRooted(path) || path.Contains('\0'))
            throw new InvalidDataException("Invalid StageFlow CSR absolute source path.");
        string normalized = path.Replace('\\', '/').TrimEnd('/');
        string[] segments = normalized.Split('/');
        if (segments.Any(part => part is "." or ".."))
            throw new InvalidDataException("Invalid StageFlow CSR absolute source path.");
        return normalized;
    }
}
