using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer-reported vector-segment lifecycle RTL receipt.</summary>
public sealed record StudioVectorSegmentReadRtlReceipt(
    string ReceiptSha256, string DesignHwirSha256, string MlirSha256, string LifecycleHwirSha256,
    string RtlSha256, string VectorsSha256, string TestbenchSha256, string SimulationLogSha256,
    string Status, string Comparison, int Vectors, int InputPorts, int OutputPorts, string Qualification);

/// <summary>
/// Reads only the exact lifecycle RTL receipt and manifest metadata for its declared outputs.
/// Tool, simulation-output, runtime, source-map and semantic-report claims are never resolved.
/// </summary>
public sealed class VectorSegmentReadRtlReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-vector-segment-read-v1";
    public const string ReceiptArtifactId = "vector-segment-rtl-receipt";
    private const string Snapshot = "ecd6ca3c7bd84bcc57769b22e1f164248d36659f119a8f51d8593a029a4a1264";
    private const string Schema = "circuitweave.vector-segment-read-rtl-receipt/v1";
    private const string Status = "PASS_STRUCTURAL_LIFECYCLE_RTL_VS_INDEPENDENT_ORACLE";
    private const string Comparison = "CIRCT emitted combinational lifecycle projection vs independently generated software-oracle event vectors; no active/Golden runtime comparison or physical sequential controller";
    private const int ReceiptBytes = 2515;
    private const int VectorsBytes = 10_151_923;
    private const int LifecycleHwirBytes = 606_401;
    private const int MlirBytes = 40_999;
    private const int RtlBytes = 73_877;
    private const int TestbenchBytes = 24_291;
    private const int PublishedHwirBytes = 981_822;
    private static readonly string[] ProfileIds = [
        "dot", "hwir", "source-map", "vector-segment-active-runtime-test-log", "vector-segment-active-runtime-trace",
        "vector-segment-admission-hwir", "vector-segment-capture-index", "vector-segment-captured-sources",
        "vector-segment-golden-runtime-test-log", "vector-segment-golden-runtime-trace", "vector-segment-independent-oracle",
        "vector-segment-lifecycle-hwir", "vector-segment-lifecycle-mlir", "vector-segment-lifecycle-rtl",
        ReceiptArtifactId, "vector-segment-rtl-testbench", "vector-segment-rtl-vectors", "vector-segment-runtime-comparison",
        "vector-segment-semantic-report-reference", "vector-segment-source-inventory"];
    private static readonly IReadOnlyDictionary<string, (StudioArtifactKind Kind, string File)> ProfileArtifacts =
        new Dictionary<string, (StudioArtifactKind, string)>(StringComparer.Ordinal)
        {
            ["dot"] = (StudioArtifactKind.DotGraph, "graph.dot"),
            ["hwir"] = (StudioArtifactKind.HardwareIr, "hwir-preview.json"),
            ["source-map"] = (StudioArtifactKind.SourceMap, "source-map.json"),
            ["vector-segment-active-runtime-test-log"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-active-runtime-test.log"),
            ["vector-segment-active-runtime-trace"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-active-runtime-trace.json"),
            ["vector-segment-admission-hwir"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-read-admission.hwir.json"),
            ["vector-segment-capture-index"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-capture-index.json"),
            ["vector-segment-captured-sources"] = (StudioArtifactKind.CapturedSources, "vector-segment-captured-sources.json"),
            ["vector-segment-golden-runtime-test-log"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-golden-runtime-test.log"),
            ["vector-segment-golden-runtime-trace"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-golden-runtime-trace.json"),
            ["vector-segment-independent-oracle"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-receipt.json"),
            ["vector-segment-lifecycle-hwir"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-read-lifecycle.hwir.json"),
            ["vector-segment-lifecycle-mlir"] = (StudioArtifactKind.Mlir, "vector-segment-read-lifecycle.mlir"),
            ["vector-segment-lifecycle-rtl"] = (StudioArtifactKind.SystemVerilog, "vector-segment-read-lifecycle.sv"),
            [ReceiptArtifactId] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-read-rtl-receipt.json"),
            ["vector-segment-rtl-testbench"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-read-lifecycle.tb.sv"),
            ["vector-segment-rtl-vectors"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-read-rtl-vectors.jsonl"),
            ["vector-segment-runtime-comparison"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-runtime-comparison.json"),
            ["vector-segment-semantic-report-reference"] = (StudioArtifactKind.CandidateRunProvenance, "vector-segment-semantic-report-reference.json"),
            ["vector-segment-source-inventory"] = (StudioArtifactKind.SourceInventory, "vector-segment-source-inventory.json")
        };
    private const string Qualification = "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported comparison of a combinational lifecycle projection against independent software-oracle event vectors; not C#-to-RTL, active/Golden runtime, sequential-controller, or Processor equivalence.";

    public StudioVectorSegmentReadRtlReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != ProfileIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(ProfileIds))
            throw new InvalidDataException("Unsupported vector-segment RTL receipt manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
            if (!ProfileArtifacts.TryGetValue(artifact.Id, out (StudioArtifactKind Kind, string File) expected) || artifact.Kind != expected.Kind ||
                artifact.RelativePath.Replace('\\', '/') != "snapshots/" + Snapshot + "/" + expected.File)
                throw new InvalidDataException("Vector-segment RTL receipt profile references another snapshot.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Vector-segment artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != ReceiptBytes) throw new InvalidDataException("Vector-segment receipt has an unexpected byte length.");
        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance,
            "vector-segment-read-rtl-receipt.json", ReceiptBytes);
        string receiptSha = Hash(receiptBytes.Span);
        Link(receipt, receiptSha, ReceiptBytes);
        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Vector-segment receipt root must be an object.");
        Exact(root, "schema", "status", "trust", "vectors", "inputPorts", "outputPorts", "comparison",
            "designHwirSha256", "artifacts", "tools", "simulationOutput");
        if (Text(root, "schema", 96) != Schema || Text(root, "status", 96) != Status ||
            Text(root, "trust", 32) != "StructuralOnly" || Text(root, "comparison", 512) != Comparison ||
            Integer(root, "vectors", 4096, 4096) != 4096 || Integer(root, "inputPorts", 65, 65) != 65 ||
            Integer(root, "outputPorts", 70, 70) != 70)
            throw new InvalidDataException("Vector-segment receipt claims are outside the surveyed profile.");
        string designHwir = Digest(root, "designHwirSha256");
        JsonElement artifacts = Object(root, "artifacts");
        Exact(artifacts, "vector-segment-read-lifecycle.mlir", "vector-segment-read-lifecycle.hwir.json",
            "vector-segment-read-lifecycle.sv", "vector-segment-read-rtl-vectors.jsonl",
            "vector-segment-read-rtl-vectors.rtl.hex", "vector-segment-read-lifecycle.tb.sv",
            "vector-segment-read-lifecycle.vvp", "vector-segment-read-lifecycle.log");
        string mlir = Digest(artifacts, "vector-segment-read-lifecycle.mlir");
        string lifecycleHwir = Digest(artifacts, "vector-segment-read-lifecycle.hwir.json");
        string rtl = Digest(artifacts, "vector-segment-read-lifecycle.sv");
        string vectors = Digest(artifacts, "vector-segment-read-rtl-vectors.jsonl");
        string testbench = Digest(artifacts, "vector-segment-read-lifecycle.tb.sv");
        string log = Digest(artifacts, "vector-segment-read-lifecycle.log");
        if (!Same(designHwir, lifecycleHwir)) throw new InvalidDataException("Vector-segment HWIR claim is internally inconsistent.");
        Link(One(inspections, "vector-segment-lifecycle-mlir", StudioArtifactKind.Mlir,
            "vector-segment-read-lifecycle.mlir", MlirBytes), mlir, MlirBytes);
        Link(One(inspections, "vector-segment-lifecycle-hwir", StudioArtifactKind.CandidateRunProvenance,
            "vector-segment-read-lifecycle.hwir.json", LifecycleHwirBytes), lifecycleHwir, LifecycleHwirBytes);
        Link(One(inspections, "vector-segment-lifecycle-rtl", StudioArtifactKind.SystemVerilog,
            "vector-segment-read-lifecycle.sv", RtlBytes), rtl, RtlBytes);
        Link(One(inspections, "vector-segment-rtl-vectors", StudioArtifactKind.CandidateRunProvenance,
            "vector-segment-read-rtl-vectors.jsonl", VectorsBytes), vectors, VectorsBytes);
        Link(One(inspections, "vector-segment-rtl-testbench", StudioArtifactKind.CandidateRunProvenance,
            "vector-segment-read-lifecycle.tb.sv", TestbenchBytes), testbench, TestbenchBytes);
        // hwir-preview.json is a separate aggregate publication and does not match the lifecycle digest.
        _ = One(inspections, "hwir", StudioArtifactKind.HardwareIr, "hwir-preview.json", PublishedHwirBytes);
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptSha, designHwir, mlir, lifecycleHwir, rtl, vectors, testbench, log,
            Status, Comparison, 4096, 65, 70, Qualification);
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string fileName, int size)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind && Path.GetFileName(found[0].Artifact.RelativePath) == fileName &&
            found[0].Artifact.ByteLength == size ? found[0] : throw new InvalidDataException("Missing or incorrectly typed vector-segment artifact: " + id);
    }
    private static void Link(StudioArtifactInspection artifact, string sha, int size)
    {
        if (!artifact.HasDeclaredDigest || artifact.Artifact.ByteLength != size || artifact.ActualSize != size ||
            !Same(artifact.Artifact.Sha256, sha) || !Same(artifact.ActualSha256, sha))
            throw new InvalidDataException("Vector-segment artifact is not manifest-bound: " + artifact.Artifact.Id);
    }
    private static JsonElement Object(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object ? value : throw new InvalidDataException("Invalid vector-segment JSON object: " + name);
    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject()) if (!expected.Contains(property.Name) || !actual.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate vector-segment receipt field.");
        if (actual.Count != expected.Count) throw new InvalidDataException("Incomplete vector-segment receipt field set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl) ? text : throw new InvalidDataException("Invalid vector-segment receipt field: " + name);
    private static int Integer(JsonElement obj, string name, int min, int max) => obj.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) && number >= min && number <= max ? number : throw new InvalidDataException("Vector-segment receipt value outside bounds: " + name);
    private static string Digest(JsonElement obj, string name) { string value = Text(obj, name, 64); return value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : throw new InvalidDataException("Invalid vector-segment SHA-256 field: " + name); }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
