using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer-reported SMT legality guard-plane crosscheck.</summary>
public sealed record StudioSmtLegalityGuardPlaneCrosscheck(
    string ReceiptSha256, string Status, int Vectors, string Oracle, string Scope, string Qualification);

/// <summary>Reads only the exact bounded crosscheck receipt; tool/source sibling metadata is ignored.</summary>
public sealed class SmtLegalityGuardPlaneCrosscheckReader
{
    public const string SupportedProjectId = "hybridcpu-smt-legality-guard-plane";
    public const string ReceiptArtifactId = "smt-legality-guard-plane-crosscheck";
    private const string Snapshot = "5267d270e8e2cc158dbdd862db7ef89b97dd1e75a751ef9df15f65df96f73e9f";
    private const string Schema = "circuitweave.smt-legality-guard-plane-crosscheck/v1";
    private const string Status = "passed";
    private const string Oracle = "independently coded C# guard equations against evaluated HWIR";
    private const string Scope = "boundary precedence; known-owner context mismatch; kernel/domain certificate behavior; replay-vs-structural certificate selection gates; certificate allow result is supplied input";
    private const int ReceiptBytes = 388;
    private const int Vectors = 12_288;
    private const string Qualification = "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported guard-equation crosscheck only; not C#-to-HWIR/RTL equivalence, proof, runtime wiring, or Processor verification. The certificate allow result is a supplied input.";
    private static readonly IReadOnlyDictionary<string, (StudioArtifactKind Kind, string File, int Size)> Profile =
        new Dictionary<string, (StudioArtifactKind, string, int)>(StringComparer.Ordinal)
        {
            ["dot"] = (StudioArtifactKind.DotGraph, "graph.dot", 22_369),
            ["hwir"] = (StudioArtifactKind.HardwareIr, "hwir-preview.json", 45_272),
            ["smt-legality-guard-plane-capture-index"] = (StudioArtifactKind.CandidateRunProvenance, "smt-legality-guard-plane-source-capture-index.json", 1_137),
            ["smt-legality-guard-plane-captured-sources"] = (StudioArtifactKind.CapturedSources, "smt-legality-guard-plane-captured-sources.json", 21_111),
            [ReceiptArtifactId] = (StudioArtifactKind.CandidateRunProvenance, "smt-legality-guard-plane-semantic-crosscheck.json", ReceiptBytes),
            ["smt-legality-guard-plane-firtool-version"] = (StudioArtifactKind.CandidateRunProvenance, "firtool-version.txt", 91),
            ["smt-legality-guard-plane-iverilog-version"] = (StudioArtifactKind.CandidateRunProvenance, "iverilog-version.txt", 3_294),
            ["smt-legality-guard-plane-mlir"] = (StudioArtifactKind.Mlir, "smt-legality-guard-plane.mlir", 3_330),
            ["smt-legality-guard-plane-rtl"] = (StudioArtifactKind.SystemVerilog, "smt-legality-guard-plane.sv", 6_579),
            ["smt-legality-guard-plane-sim-log"] = (StudioArtifactKind.CandidateRunProvenance, "vvp-simulation.log", 214),
            ["smt-legality-guard-plane-simulation"] = (StudioArtifactKind.CandidateRunProvenance, "smt-legality-guard-plane-simulation-receipt.json", 2_471),
            ["smt-legality-guard-plane-source-inventory"] = (StudioArtifactKind.SourceInventory, "smt-legality-guard-plane-source-inventory.json", 5_062),
            ["smt-legality-guard-plane-source-pins"] = (StudioArtifactKind.CandidateRunProvenance, "smt-legality-guard-plane-source-pins.json", 1_715),
            ["smt-legality-guard-plane-testbench"] = (StudioArtifactKind.SystemVerilog, "smt-legality-guard-plane.tb.sv", 6_378_088),
            ["smt-legality-guard-plane-tool-hashes"] = (StudioArtifactKind.CandidateRunProvenance, "tool-hashes.txt", 362),
            ["source-map"] = (StudioArtifactKind.SourceMap, "source-map.json", 27_884)
        };

    public StudioSmtLegalityGuardPlaneCrosscheck Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != Profile.Count ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(Profile.Keys))
            throw new InvalidDataException("Unsupported SMT legality guard-plane manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
        {
            if (!Profile.TryGetValue(artifact.Id, out (StudioArtifactKind Kind, string File, int Size) expected) || artifact.Kind != expected.Kind ||
                artifact.ByteLength != expected.Size || artifact.RelativePath.Replace('\\', '/') !=
                    "snapshots/" + Snapshot + "/" + expected.File)
                throw new InvalidDataException("SMT legality guard-plane artifact profile mismatch.");
        }
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("SMT legality guard-plane artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != ReceiptBytes) throw new InvalidDataException("SMT legality guard-plane receipt has an unexpected byte length.");
        StudioArtifactInspection[] rows = inspections.Where(i => i.Artifact.Id == ReceiptArtifactId).ToArray();
        if (rows.Length != 1 || !rows[0].HasDeclaredDigest || rows[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            rows[0].Artifact.ByteLength != ReceiptBytes || rows[0].ActualSize != ReceiptBytes ||
            !string.Equals(rows[0].Artifact.Sha256, Hash(receiptBytes.Span), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(rows[0].ActualSha256, Hash(receiptBytes.Span), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SMT legality guard-plane receipt is not manifest-bound.");
        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 6, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("SMT legality guard-plane receipt root must be an object.");
        Exact(root, "schema", "status", "vectors", "oracle", "scope");
        if (Text(root, "schema", 96) != Schema || Text(root, "status", 32) != Status ||
            Integer(root, "vectors", Vectors, Vectors) != Vectors || Text(root, "oracle", 128) != Oracle ||
            Text(root, "scope", 256) != Scope)
            throw new InvalidDataException("SMT legality guard-plane receipt claims are outside the surveyed profile.");
        cancellationToken.ThrowIfCancellationRequested();
        return new(Hash(receiptBytes.Span), Status, Vectors, Oracle, Scope, Qualification);
    }

    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject()) if (!expected.Contains(property.Name) || !actual.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate SMT legality guard-plane receipt field.");
        if (actual.Count != expected.Count) throw new InvalidDataException("Incomplete SMT legality guard-plane receipt field set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl) ? text : throw new InvalidDataException("Invalid SMT legality guard-plane field: " + name);
    private static int Integer(JsonElement obj, string name, int min, int max) => obj.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) && number >= min && number <= max ? number : throw new InvalidDataException("SMT legality guard-plane vector count outside bounds.");
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
