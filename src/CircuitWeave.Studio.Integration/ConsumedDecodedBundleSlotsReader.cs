using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer observations for the consumed decoded-bundle slots candidate.</summary>
public sealed record StudioConsumedDecodedBundleSlotsSummary(
    string ReceiptSha256, string RtlSha256, string OracleSha256, string VectorsSha256,
    string HwirPreviewFileSha256, string HwirSemanticDigest, int OracleVectors,
    int ManifestBoundReceiptArtifactHashes, int UnboundReceiptArtifactHashes,
    int SourceHashClaims, string Status, string SimulationClaim, string FactBoundary,
    string Qualification);

/// <summary>Reads one exact manifest-bound receipt; its simulation/status fields confer no authority.</summary>
public sealed class ConsumedDecodedBundleSlotsReader
{
    public const string SupportedProjectId = "hybridcpu-consumed-decoded-bundle-slots-v1";
    public const string ReceiptArtifactId = "consumed-slots-receipt";
    public const string RtlArtifactId = "consumed-slots-rtl";
    public const string OracleArtifactId = "consumed-slots-oracle";
    public const string VectorsArtifactId = "consumed-slots-vectors";
    private const string Snapshot = "573405c27129e7f869a9185eea3827a247f2c270b2b7dd28d3763904ddc75d56";
    private const int MaximumReceiptBytes = 16 * 1024;
    private const string Schema = "circuitweave.processor-consumed-decoded-bundle-slots/v1";
    private const string StatusClaim = "RTL_SIMULATION_PASS_SOURCE_FACTS_ONLY";
    private const string SimulationClaim = "Icarus comparison against dynamically compiled Roslyn-extracted Processor methods; zero-output mutant detected.";
    private const string FactBoundary = "Packet lanes and current foreground transport descriptors are explicit independent inputs. No proof that they originate from the same live Processor cycle.";
    private static readonly string[] ProfileArtifactIds = [
        "captured-sources", "consumed-slots-oracle", "consumed-slots-receipt", "consumed-slots-rtl",
        "consumed-slots-vectors", "dot", "hwir", "source-dependencies", "source-inventory", "source-map"];
    private static readonly string[] SourceHashNames = [
        "CPU_Core.PipelineExecution.StageFlow.cs", "CPU_Core.PipelineExecution.Materialization.cs",
        "RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs", "RuntimeClusterAdmissionPreparation.IssuePacketLane.cs",
        "DecodedBundleDescriptor.cs"];
    private static readonly string[] ReceiptArtifactNames = [
        "consumed-slots.hwir.json", "consumed-slots.mlir", "source-hashes.txt", "consumed-slots.sv",
        "oracle.jsonl", "vectors.mem", "consumed_slots_tb.sv", "rtl-simulation.log", "rtl-compile.log",
        "mutant-simulation.log", "mutant-compile.log", "consumed_slots_zero_output_mutant.sv"];
    private const int ManifestBoundReceiptArtifactHashCount = 3;

    public StudioConsumedDecodedBundleSlotsSummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != ProfileArtifactIds.Length ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(ProfileArtifactIds))
            throw new InvalidDataException("Unsupported consumed decoded-bundle slots manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
        {
            string relative = artifact.RelativePath.Replace('\\', '/');
            if (!relative.StartsWith("snapshots/" + Snapshot + "/", StringComparison.Ordinal))
                throw new InvalidDataException("Consumed decoded-bundle slots profile references another snapshot.");
        }
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Consumed decoded-bundle slots artifacts are not a unique manifest projection.");
        if (receiptBytes.Length is 0 or > MaximumReceiptBytes)
            throw new InvalidDataException("Consumed decoded-bundle slots receipt exceeds byte bound.");

        StudioArtifactInspection receiptRow = One(inspections, ReceiptArtifactId,
            StudioArtifactKind.CandidateRunProvenance, "simulation-receipt.json");
        string receiptSha = Hash(receiptBytes.Span);
        if (!Bound(receiptRow, receiptSha, receiptBytes.Length))
            throw new InvalidDataException("Consumed decoded-bundle slots receipt is not manifest-bound.");

        using JsonDocument document = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions {
            MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        Exact(root, "schema", "status", "modelCommit", "golden", "sourceHashes", "oracleVectors",
            "independentSimulation", "factBoundary", "hwirDigest", "artifacts");
        if (Text(root, "schema", 128) != Schema || Text(root, "status", 64) != StatusClaim ||
            Integer(root, "oracleVectors", 4240, 4240) != 4240 ||
            Text(root, "independentSimulation", 512) != SimulationClaim ||
            Text(root, "factBoundary", 512) != FactBoundary)
            throw new InvalidDataException("Consumed decoded-bundle slots receipt values are outside surveyed profile.");
        Hex(Text(root, "modelCommit", 40), 40);
        Hex(Text(root, "golden", 40), 40);
        string semanticHwirDigest = Digest(root, "hwirDigest");

        JsonElement sourceHashes = Object(root, "sourceHashes");
        Exact(sourceHashes, SourceHashNames);
        foreach (string name in SourceHashNames) _ = Digest(sourceHashes, name);

        JsonElement artifactHashes = Object(root, "artifacts");
        Exact(artifactHashes, ReceiptArtifactNames);
        foreach (string name in ReceiptArtifactNames) _ = Digest(artifactHashes, name);

        StudioArtifactInspection rtl = One(inspections, RtlArtifactId, StudioArtifactKind.SystemVerilog, "consumed-slots.sv");
        StudioArtifactInspection oracle = One(inspections, OracleArtifactId, StudioArtifactKind.CandidateRunProvenance, "oracle.jsonl");
        StudioArtifactInspection vectors = One(inspections, VectorsArtifactId, StudioArtifactKind.CandidateRunProvenance, "oracle-vectors.mem");
        StudioArtifactInspection hwir = One(inspections, "hwir", StudioArtifactKind.HardwareIr, "hwir-preview.json");
        string rtlSha = Link(rtl, Digest(artifactHashes, "consumed-slots.sv"));
        string oracleSha = Link(oracle, Digest(artifactHashes, "oracle.jsonl"));
        string vectorsSha = Link(vectors, Digest(artifactHashes, "vectors.mem"));
        if (!hwir.HasDeclaredDigest || hwir.Artifact.ByteLength != hwir.ActualSize || !IsDigest(hwir.Artifact.Sha256) ||
            !Same(hwir.Artifact.Sha256, hwir.ActualSha256))
            throw new InvalidDataException("Consumed decoded-bundle slots HWIR preview is not manifest-bound.");
        cancellationToken.ThrowIfCancellationRequested();

        return new(receiptSha, rtlSha, oracleSha, vectorsSha, hwir.Artifact.Sha256!.ToLowerInvariant(),
            semanticHwirDigest, 4240, ManifestBoundReceiptArtifactHashCount,
            ReceiptArtifactNames.Length - ManifestBoundReceiptArtifactHashCount, SourceHashNames.Length,
            StatusClaim + " (producer-reported)", SimulationClaim, FactBoundary,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; packet lanes and current transport descriptors are independent inputs, not proven same-cycle state. Receipt hashes for testbench/log/mutant and other nonmanifest files are not artifact links; HWIR semantic digest is not preview-file SHA.");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> rows, string id,
        StudioArtifactKind kind, string filename)
    {
        StudioArtifactInspection[] found = rows.Where(row => row.Artifact.Id == id).ToArray();
        if (found.Length != 1 || found[0].Artifact.Kind != kind ||
            Path.GetFileName(found[0].Artifact.RelativePath) != filename)
            throw new InvalidDataException("Missing or incorrectly typed consumed decoded-bundle slots artifact: " + id);
        return found[0];
    }

    private static bool Bound(StudioArtifactInspection row, string actualSha, long length) =>
        row.HasDeclaredDigest && row.Artifact.ByteLength == length && row.ActualSize == length &&
        Same(row.Artifact.Sha256, actualSha) && Same(row.ActualSha256, actualSha);

    private static string Link(StudioArtifactInspection row, string expected) =>
        row.HasDeclaredDigest && row.Artifact.ByteLength == row.ActualSize &&
        Same(row.Artifact.Sha256, expected) && Same(row.ActualSha256, expected)
            ? expected.ToLowerInvariant()
            : throw new InvalidDataException("Consumed decoded-bundle slots output does not match manifest bytes: " + row.Artifact.Id);

    private static JsonElement Object(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object
            ? value : throw new InvalidDataException("Invalid consumed decoded-bundle slots object: " + name);

    private static void Exact(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected consumed decoded-bundle slots JSON object.");
        HashSet<string> expected = new(names, StringComparer.Ordinal), seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!expected.Contains(property.Name) || !seen.Add(property.Name))
                throw new InvalidDataException("Unknown or duplicate consumed decoded-bundle slots property.");
        if (seen.Count != expected.Count) throw new InvalidDataException("Consumed decoded-bundle slots property set is incomplete.");
    }

    private static string Text(JsonElement obj, string name, int max) =>
        obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl)
            ? text : throw new InvalidDataException("Invalid consumed decoded-bundle slots field: " + name);

    private static int Integer(JsonElement obj, string name, int min, int max) =>
        obj.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) && number >= min && number <= max
            ? number : throw new InvalidDataException("Consumed decoded-bundle slots value outside bounds: " + name);

    private static string Digest(JsonElement obj, string name)
    {
        string value = Text(obj, name, 64);
        if (!IsDigest(value)) throw new InvalidDataException("Invalid consumed decoded-bundle slots digest: " + name);
        return value.ToLowerInvariant();
    }

    private static void Hex(string value, int length)
    {
        if (value.Length != length || value.Any(c => !char.IsAsciiHexDigit(c)))
            throw new InvalidDataException("Invalid consumed decoded-bundle slots identity digest.");
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool IsDigest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
