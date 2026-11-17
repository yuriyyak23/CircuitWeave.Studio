using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded manifest-linked receipt for one exact stage-aware fault-winner RTL projection.</summary>
public sealed record StudioStageAwareFaultWinnerRtlReceipt(string ReceiptSha256, string VectorsSha256,
    string CandidateRtlSha256, string HwirSha256, string MlirSha256, int VectorCount,
    int RuntimeDerivedVectors, string CandidateClaim, string MutantClaim, string IcarusVersion,
    string VvpVersion, string Scope, string Qualification);

/// <summary>Reads only the exact stage-aware winner receipt; sibling source/runtime artifacts are excluded.</summary>
public sealed class StageAwareFaultWinnerRtlReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-stage-aware-fault-winner";
    public const string ReceiptArtifactId = "rtl-receipt";
    private const string Snapshot = "e19d2a055306722c2ce4eea667e4159a2262b039b76548b3014ba197fb3a6238";
    private const string Schema = "circuitweave.processor-stage-aware-fault-winner-rtl-check/v1";
    private const string Scope = "Combinational stage winner arbitration from materialized lane facts. No clock/reset/stall/replay or downstream trap equivalence.";

    public StudioStageAwareFaultWinnerRtlReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        string[] profileIds = ["captured-sources", "dot", "hwir", "rtl-mutant", ReceiptArtifactId,
            "source-inventory-disposition", "source-inventory", "source-map", "winner-mlir",
            "winner-systemverilog", "vectors"];
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != profileIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(profileIds))
            throw new InvalidDataException("Unsupported stage-aware fault-winner manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
            if (!artifact.RelativePath.Replace('\\', '/').StartsWith("snapshots/" + Snapshot + "/", StringComparison.Ordinal))
                throw new InvalidDataException("Stage-aware fault-winner profile references another snapshot.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Stage-aware fault-winner artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != 952)
            throw new InvalidDataException("Stage-aware fault-winner receipt has an unexpected byte length.");

        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId,
            StudioArtifactKind.CandidateRunProvenance, "rtl-receipt.json", 952);
        string receiptHash = Hash(receiptBytes.Span);
        Link(receipt, receiptHash, receiptBytes.Length);
        using JsonDocument document = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions {
            MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Stage-aware fault-winner receipt root must be an object.");
        Exact(root, "schema", "hwirSha256", "mlirSha256", "candidateRtlSha256", "vectorsSha256",
            "vectorCount", "runtimeDerivedVectors", "candidate", "candidateOutput", "mutant",
            "mutantFailure", "toolchain", "scope");
        if (Text(root, "schema", 128) != Schema || Text(root, "scope", 256) != Scope ||
            Text(root, "candidate", 32) != "PASS" || Text(root, "candidateOutput", 64) != "PASS vectors=268" ||
            Text(root, "mutant", 32) != "DETECTED" ||
            Text(root, "mutantFailure", 256) != "Equal slot keys incorrectly replaced the earlier physical lane; directed tie vector rejected mutant." ||
            Integer(root, "vectorCount", 268, 268) != 268 || Integer(root, "runtimeDerivedVectors", 3, 3) != 3)
            throw new InvalidDataException("Stage-aware fault-winner receipt claims are outside the surveyed profile.");
        JsonElement toolchain = Object(root, "toolchain");
        Exact(toolchain, "iverilog", "vvp");
        string iverilog = Text(toolchain, "iverilog", 128), vvp = Text(toolchain, "vvp", 128);
        if (iverilog != "Icarus Verilog 14.0-devel" || vvp != "Icarus vvp 14.0-devel")
            throw new InvalidDataException("Stage-aware fault-winner toolchain claims are outside the surveyed profile.");

        string hwirHash = Digest(root, "hwirSha256"), mlirHash = Digest(root, "mlirSha256"),
            rtlHash = Digest(root, "candidateRtlSha256"), vectorsHash = Digest(root, "vectorsSha256");
        Link(One(inspections, "vectors", StudioArtifactKind.CandidateRunProvenance, "vectors.jsonl", 463317), vectorsHash);
        Link(One(inspections, "winner-systemverilog", StudioArtifactKind.SystemVerilog,
            "stage-aware-fault-winner.sv", 66282), rtlHash);
        Link(One(inspections, "hwir", StudioArtifactKind.HardwareIr, "hwir-preview.json", 623007), hwirHash);
        Link(One(inspections, "winner-mlir", StudioArtifactKind.Mlir,
            "stage-aware-fault-winner.mlir", 54115), mlirHash);
        cancellationToken.ThrowIfCancellationRequested();
        return new(receiptHash, vectorsHash, rtlHash, hwirHash, mlirHash, 268, 3,
            "PASS (producer-reported)", "DETECTED (producer-reported)", iverilog, vvp, Scope,
            "UNQUALIFIED; StructuralOnly; Formal NotRun. Receipt links only vectors, candidate RTL, HWIR preview and MLIR. No source/tool attestation; no clock/reset/stall/replay or downstream trap equivalence. Captured sources, source inventory/map/disposition and rtl-mutant are excluded.");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string name, long size)
    {
        StudioArtifactInspection[] found = rows.Where(r => r.Artifact.Id == id).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind &&
            Path.GetFileName(found[0].Artifact.RelativePath) == name && found[0].Artifact.ByteLength == size
            ? found[0] : throw new InvalidDataException("Missing or incorrectly typed stage-aware fault-winner artifact: " + id);
    }

    private static void Link(StudioArtifactInspection row, string expected, long? size = null)
    {
        if (!row.HasDeclaredDigest || row.Artifact.ByteLength != row.ActualSize ||
            size is not null && row.ActualSize != size || !Same(row.Artifact.Sha256, expected) ||
            !Same(row.ActualSha256, expected))
            throw new InvalidDataException("Stage-aware fault-winner output is not manifest-bound: " + row.Artifact.Id);
    }

    private static JsonElement Object(JsonElement root, string name) => root.TryGetProperty(name, out JsonElement e) &&
        e.ValueKind == JsonValueKind.Object ? e : throw new InvalidDataException("Invalid stage-aware fault-winner object: " + name);

    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!expected.Contains(property.Name) || !seen.Add(property.Name))
                throw new InvalidDataException("Unknown or duplicate stage-aware fault-winner property.");
        if (seen.Count != expected.Count) throw new InvalidDataException("Incomplete stage-aware fault-winner property set.");
    }

    private static string Text(JsonElement obj, string name, int max) =>
        obj.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.String &&
        e.GetString() is { Length: > 0 } value && value.Length <= max && !value.Any(char.IsControl)
            ? value : throw new InvalidDataException("Invalid stage-aware fault-winner field: " + name);

    private static int Integer(JsonElement obj, string name, int min, int max) =>
        obj.TryGetProperty(name, out JsonElement e) && e.TryGetInt32(out int value) && value >= min && value <= max
            ? value : throw new InvalidDataException("Stage-aware fault-winner value outside bounds: " + name);

    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        return value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() :
            throw new InvalidDataException("Invalid stage-aware fault-winner digest: " + name);
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
