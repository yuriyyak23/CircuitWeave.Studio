using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded manifest-linked receipt for one combinational page-fault delivery projection.</summary>
public sealed record StudioPageFaultDeliveryRtlReceipt(string ReceiptSha256, string VectorsSha256,
    string CandidateRtlSha256, string HwirSha256, string MlirSha256, int VectorCount,
    int RuntimeDerivedVectors, string CandidateClaim, string MutantClaim, string IcarusVersion,
    string VvpVersion, string Scope, string Qualification);

/// <summary>Reads only the exact RTL receipt profile; sibling runtime/source artifacts are never interpreted.</summary>
public sealed class PageFaultDeliveryRtlReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-pagefault-delivery";
    public const string ReceiptArtifactId = "rtl-receipt";
    private const string Snapshot = "7ea3c7f2d6485ad648dffe0970f7ce89b1ebc95658be770a2c1707c1cc143dcd";
    private const string Schema = "circuitweave.processor-page-fault-delivery-rtl-check/v1";
    private const string Scope = "Combinational delivery branch projection after a source-resolved winner; inputs are helper/runtime facts. Not arbitration, cycle timing, clock/reset, architectural CSR/mtvec, or sequential equivalence.";

    public StudioPageFaultDeliveryRtlReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != 14 ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals([
                "active-runtime-trace", "captured-sources", "golden-runtime-trace", "dot", "hwir", "page-fault-delivery-mlir",
                "page-fault-delivery-systemverilog", "rtl-mutant", ReceiptArtifactId, "runtime-comparison",
                "source-inventory-disposition", "source-inventory", "source-map", "vectors"]))
            throw new InvalidDataException("Unsupported page-fault delivery manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
            if (!artifact.RelativePath.Replace('\\', '/').StartsWith("snapshots/" + Snapshot + "/", StringComparison.Ordinal))
                throw new InvalidDataException("Page-fault delivery profile references another snapshot.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Page-fault delivery artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != 1067) throw new InvalidDataException("Page-fault delivery receipt has an unexpected byte length.");
        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance, "rtl-receipt.json", 1067);
        string receiptHash = Hash(receiptBytes.Span);
        Link(receipt, receiptHash, receiptBytes.Length);

        using JsonDocument document = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Page-fault delivery receipt root must be an object.");
        Exact(root, "schema", "vectorsSha256", "candidateRtlSha256", "hwirSha256", "mlirSha256", "vectorCount", "runtimeDerivedVectors", "candidate", "candidateOutput", "dualMemWinnerAddress", "dualMemThrownAddress", "mutant", "mutantFailure", "toolchain", "scope");
        if (Text(root, "schema", 128) != Schema || Text(root, "scope", 512) != Scope ||
            Text(root, "candidate", 32) != "PASS" || Text(root, "candidateOutput", 64) != "PASS vectors=6" ||
            Text(root, "mutant", 32) != "DETECTED" || Integer(root, "vectorCount", 6, 6) != 6 ||
            Integer(root, "runtimeDerivedVectors", 3, 3) != 3 || Integer(root, "dualMemWinnerAddress", 0, 65535) != 49232 ||
            Integer(root, "dualMemThrownAddress", 0, 65535) != 49408 ||
            Text(root, "mutantFailure", 256) != "Icarus rejected the winner-payload substitution at a differential output assertion.")
            throw new InvalidDataException("Page-fault delivery receipt claims are outside the surveyed profile.");
        JsonElement toolchain = Object(root, "toolchain"); Exact(toolchain, "iverilog", "vvp");
        string iverilog = Text(toolchain, "iverilog", 128), vvp = Text(toolchain, "vvp", 128);
        if (iverilog != "Icarus Verilog 14.0-devel" || vvp != "Icarus vvp 14.0-devel")
            throw new InvalidDataException("Page-fault delivery toolchain claims are outside the surveyed profile.");
        string vectorsHash = Digest(root, "vectorsSha256"), rtlHash = Digest(root, "candidateRtlSha256");
        string hwirHash = Digest(root, "hwirSha256"), mlirHash = Digest(root, "mlirSha256");
        Link(One(inspections, "vectors", StudioArtifactKind.CandidateRunProvenance, "vectors.jsonl", 1834), vectorsHash);
        Link(One(inspections, "page-fault-delivery-systemverilog", StudioArtifactKind.SystemVerilog, "page-fault-delivery.sv", 5141), rtlHash);
        StudioArtifactInspection hwir = One(inspections, "hwir", StudioArtifactKind.HardwareIr, "hwir-preview.json", 21111);
        StudioArtifactInspection mlir = One(inspections, "page-fault-delivery-mlir", StudioArtifactKind.Mlir, "page-fault-delivery.mlir", 2148);
        Link(hwir, hwirHash); Link(mlir, mlirHash);
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptHash, vectorsHash, rtlHash, hwirHash, mlirHash, 6, 3, "PASS (producer-reported)", "DETECTED (producer-reported)", iverilog, vvp, Scope,
            "UNQUALIFIED; StructuralOnly; Formal NotRun. Receipt links only vectors, candidate RTL, HWIR preview and MLIR. No source/runtime attestation; no arbitration/cycle/sequential equivalence claim. runtime-comparison, source inventory and captured-sources excluded.");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id, StudioArtifactKind kind, string name, long size)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind && Path.GetFileName(found[0].Artifact.RelativePath) == name && found[0].Artifact.ByteLength == size
            ? found[0] : throw new InvalidDataException("Missing or incorrectly typed page-fault delivery artifact: " + id);
    }
    private static void Link(StudioArtifactInspection row, string expected, long? size = null)
    {
        if (!row.HasDeclaredDigest || row.Artifact.ByteLength != row.ActualSize || (size is not null && row.ActualSize != size) ||
            !Same(row.Artifact.Sha256, expected) || !Same(row.ActualSha256, expected))
            throw new InvalidDataException("Page-fault delivery output is not manifest-bound: " + row.Artifact.Id);
    }
    private static JsonElement Object(JsonElement root, string name) => root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Object ? e : throw new InvalidDataException("Invalid page-fault delivery object: " + name);
    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject()) if (!expected.Contains(property.Name) || !seen.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate page-fault delivery property.");
        if (seen.Count != expected.Count) throw new InvalidDataException("Incomplete page-fault delivery property set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.String && e.GetString() is { Length: > 0 } value && value.Length <= max && !value.Any(char.IsControl) ? value : throw new InvalidDataException("Invalid page-fault delivery field: " + name);
    private static int Integer(JsonElement obj, string name, int min, int max) => obj.TryGetProperty(name, out JsonElement e) && e.TryGetInt32(out int value) && value >= min && value <= max ? value : throw new InvalidDataException("Page-fault delivery value outside bounds: " + name);
    private static string Digest(JsonElement obj, string name) { string value = Text(obj, name, 64); return value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : throw new InvalidDataException("Invalid page-fault delivery digest: " + name); }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
