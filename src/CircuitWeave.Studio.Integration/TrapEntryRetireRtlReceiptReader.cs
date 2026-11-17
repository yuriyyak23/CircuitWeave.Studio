using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer-reported combinational trap-entry projection receipt.</summary>
public sealed record StudioTrapEntryRetireRtlReceipt(
    string ReceiptSha256,
    string MlirSha256,
    string RtlSha256,
    string VectorsSha256,
    string Status,
    string ClaimLevel,
    string Module,
    int Rows,
    int Mismatches,
    string Scope,
    string Qualification);

/// <summary>
/// Reads only one exact trap-entry receipt and the three manifest-bound input artifacts.
/// Path-bearing source/tool/simulation metadata and sibling runtime artifacts are never projected.
/// </summary>
public sealed class TrapEntryRetireRtlReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-trap-entry-retire";
    public const string ReceiptArtifactId = "trap-entry-rtl-receipt";

    private const string Snapshot = "c64ebdc7c67ce6960b648d7d809e1dab7f3dc0a5352864de3513018119e76344";
    private const string Schema = "circuitweave.trap-carrier-comb-rtl-receipt/v1";
    private const string Scope = "CIRCT-emitted combinational TrapEntryEvent projection; does not model retirement state, pipeline timing, stalls, replay, or hardware equivalence";
    private const string Module = "processor_trap_entry_retire_projection";
    private const string ClaimLevel = "CombinationalProjectionOnly";
    private const string Status = "PASS_VECTOR_CHECK";
    private const int ReceiptBytes = 5303;
    private const int RtlBytes = 19458;
    private const int MlirBytes = 6242;
    private const int VectorsBytes = 2716;

    private static readonly string[] ProfileArtifactIds = [
        "captured-sources", "dot", "hwir", "source-inventory", "source-map", "trap-entry-hwir",
        "trap-entry-mlir", "trap-entry-rtl-log", "trap-entry-rtl-observations", ReceiptArtifactId,
        "trap-entry-rtl-testbench", "trap-entry-rtl-vectors", "trap-entry-runtime-active-trace",
        "trap-entry-runtime-comparison", "trap-entry-runtime-golden-trace", "trap-entry-systemverilog",
        "trap-entry-vectors"];

    private const string Qualification =
        "UNQUALIFIED; StructuralOnly; Formal NotRun. The four-row, zero-mismatch result is producer-reported combinational data, not retirement, pipeline, source, runtime, or hardware equivalence.";

    public StudioTrapEntryRetireRtlReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != ProfileArtifactIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(ProfileArtifactIds))
            throw new InvalidDataException("Unsupported trap-entry receipt manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
            if (!artifact.RelativePath.Replace('\\', '/').StartsWith("snapshots/" + Snapshot + "/", StringComparison.Ordinal))
                throw new InvalidDataException("Trap-entry receipt profile references another snapshot.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Trap-entry artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != ReceiptBytes)
            throw new InvalidDataException("Trap-entry receipt has an unexpected byte length.");

        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId,
            StudioArtifactKind.CandidateRunProvenance, "trap-carrier-rtl-receipt.json", ReceiptBytes);
        string receiptSha = Hash(receiptBytes.Span);
        Link(receipt, receiptSha, ReceiptBytes);

        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 10, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Trap-entry receipt root must be an object.");

        // This exact key check recognizes path-bearing producer metadata without reading its values.
        Exact(root, "schema", "status", "claimLevel", "clockResetStallClaim", "scope", "module", "rows",
            "mismatches", "ports", "inputs", "sourcePins", "artifacts", "tools", "simulationOutput");
        if (Text(root, "schema", 128) != Schema || Text(root, "status", 64) != Status ||
            Text(root, "claimLevel", 64) != ClaimLevel || Boolean(root, "clockResetStallClaim") ||
            Text(root, "scope", 256) != Scope || Text(root, "module", 128) != Module ||
            Integer(root, "rows", 4, 4) != 4 || Integer(root, "mismatches", 0, 0) != 0)
            throw new InvalidDataException("Trap-entry receipt claims are outside the surveyed profile.");

        JsonElement inputs = Object(root, "inputs");
        Exact(inputs, "mlirSha256", "rtlSha256", "vectorsSha256");
        string mlirSha = Digest(inputs, "mlirSha256");
        string rtlSha = Digest(inputs, "rtlSha256");
        string vectorsSha = Digest(inputs, "vectorsSha256");
        Link(One(inspections, "trap-entry-systemverilog", StudioArtifactKind.SystemVerilog,
            "trap-entry-projection.sv", RtlBytes), rtlSha);
        Link(One(inspections, "trap-entry-mlir", StudioArtifactKind.Mlir,
            "trap-entry-projection.mlir", MlirBytes), mlirSha);
        Link(One(inspections, "trap-entry-vectors", StudioArtifactKind.CandidateRunProvenance,
            "trap-entry-event-vectors.jsonl", VectorsBytes), vectorsSha);
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptSha, mlirSha, rtlSha, vectorsSha, Status, ClaimLevel, Module, 4, 0, Scope, Qualification);
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string fileName, int size)
    {
        StudioArtifactInspection[] matches = rows.Where(row => row.Artifact.Id == id).ToArray();
        return matches.Length == 1 && matches[0].Artifact.Kind == kind &&
            Path.GetFileName(matches[0].Artifact.RelativePath) == fileName &&
            matches[0].Artifact.ByteLength == size
            ? matches[0]
            : throw new InvalidDataException("Missing or incorrectly typed trap-entry artifact: " + id);
    }

    private static void Link(StudioArtifactInspection artifact, string expectedSha, int? expectedSize = null)
    {
        if (!artifact.HasDeclaredDigest || artifact.Artifact.ByteLength != artifact.ActualSize ||
            expectedSize is not null && artifact.ActualSize != expectedSize ||
            !Same(artifact.Artifact.Sha256, expectedSha) || !Same(artifact.ActualSha256, expectedSha))
            throw new InvalidDataException("Trap-entry artifact is not manifest-bound: " + artifact.Artifact.Id);
    }

    private static JsonElement Object(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object
            ? value : throw new InvalidDataException("Invalid trap-entry JSON object: " + name);

    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new HashSet<string>(names, StringComparer.Ordinal);
        HashSet<string> actual = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!expected.Contains(property.Name) || !actual.Add(property.Name))
                throw new InvalidDataException("Unknown or duplicate trap-entry receipt field.");
        if (actual.Count != expected.Count)
            throw new InvalidDataException("Incomplete trap-entry receipt field set.");
    }

    private static string Text(JsonElement obj, string name, int max) =>
        obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl)
            ? text : throw new InvalidDataException("Invalid trap-entry receipt field: " + name);

    private static bool Boolean(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement value) &&
        (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            ? value.GetBoolean() : throw new InvalidDataException("Invalid trap-entry receipt field: " + name);

    private static int Integer(JsonElement obj, string name, int min, int max) =>
        obj.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) && number >= min && number <= max
            ? number : throw new InvalidDataException("Trap-entry receipt value outside bounds: " + name);

    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        return value.Length == 64 && value.All(char.IsAsciiHexDigit)
            ? value.ToLowerInvariant()
            : throw new InvalidDataException("Invalid trap-entry SHA-256 field: " + name);
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
