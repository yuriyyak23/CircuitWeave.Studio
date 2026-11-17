using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded producer-reported SMT duplicate-retry crosscheck.</summary>
public sealed record StudioSmtDuplicateRetryCrosscheck(
    string ReceiptSha256, string Status, int Vectors, string Oracle, string Scope, string Qualification);

/// <summary>Reads only the exact small crosscheck receipt; graph, source and compiler siblings are ignored.</summary>
public sealed class SmtDuplicateRetryCrosscheckReader
{
    public const string SupportedProjectId = "hybridcpu-smt-duplicate-retry";
    public const string ReceiptArtifactId = "smt-duplicate-retry-crosscheck";
    private const string Snapshot = "fa39e4119fa5df9a736826b6fe9ef2842693f855b508089b7d0a92804c4fd7f0";
    private const string Status = "passed";
    private const int ReceiptBytes = 433;
    private const int Vectors = 256;
    private const string Oracle = "independent attempt-state equations over all boolean input combinations";
    private const string Scope = "Fixed source-guarded TypedSlotEnabled branch; abstract class admission/lane outcomes; first commit clears candidate and makes duplicate skip; failure preserves candidate for retry; budget and rejection effects gated by reached attempt. Not full policy/temporal/RTL/Golden equivalence.";
    private const string ReceiptSha256 = "46037f0c96d7c7ac3c48563df9ebe62c09dea8696c1366184c6495543fd19c1a";
    private const string Qualification = "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported abstract attempt-state crosscheck only; not full policy, temporal, RTL, Golden equivalence, or proof.";
    private static readonly IReadOnlyDictionary<string, (StudioArtifactKind Kind, string File, int Size)> Profile =
        new Dictionary<string, (StudioArtifactKind, string, int)>(StringComparer.Ordinal)
        {
            ["dot"] = (StudioArtifactKind.DotGraph, "graph.dot", 18645),
            ["hwir"] = (StudioArtifactKind.HardwareIr, "hwir-preview.json", 41895),
            ["smt-duplicate-retry-captured-sources"] = (StudioArtifactKind.CapturedSources, "smt-duplicate-retry-captured-sources.json", 125666),
            [ReceiptArtifactId] = (StudioArtifactKind.CandidateRunProvenance, "smt-duplicate-retry-crosscheck.json", ReceiptBytes),
            ["smt-duplicate-retry-mlir"] = (StudioArtifactKind.Mlir, "smt-duplicate-retry.mlir", 2861),
            ["smt-duplicate-retry-source-capture-index"] = (StudioArtifactKind.CandidateRunProvenance, "smt-duplicate-retry-source-capture-index.json", 553),
            ["smt-duplicate-retry-source-inventory"] = (StudioArtifactKind.SourceInventory, "smt-duplicate-retry-source-inventory.json", 2928),
            ["smt-duplicate-retry-source-pins"] = (StudioArtifactKind.CandidateRunProvenance, "smt-duplicate-retry-source-pins.json", 1208),
            ["source-map"] = (StudioArtifactKind.SourceMap, "source-map.json", 25225)
        };

    public StudioSmtDuplicateRetryCrosscheck Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != Profile.Count ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(Profile.Keys))
            throw new InvalidDataException("Unsupported SMT duplicate-retry manifest profile.");
        foreach (StudioArtifactReference artifact in project.Artifacts)
        {
            if (!Profile.TryGetValue(artifact.Id, out (StudioArtifactKind Kind, string File, int Size) expected) || artifact.Kind != expected.Kind ||
                artifact.ByteLength != expected.Size || artifact.RelativePath.Replace('\\', '/') !=
                    "snapshots/" + Snapshot + "/" + expected.File)
                throw new InvalidDataException("SMT duplicate-retry artifact profile mismatch.");
        }
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("SMT duplicate-retry artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != ReceiptBytes) throw new InvalidDataException("SMT duplicate-retry receipt has an unexpected byte length.");
        string actualHash = Hash(receiptBytes.Span);
        StudioArtifactInspection[] rows = inspections.Where(i => i.Artifact.Id == ReceiptArtifactId).ToArray();
        if (rows.Length != 1 || !rows[0].HasDeclaredDigest || rows[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            rows[0].Artifact.ByteLength != ReceiptBytes || rows[0].ActualSize != ReceiptBytes ||
            !Same(rows[0].Artifact.Sha256, ReceiptSha256) || !Same(rows[0].ActualSha256, ReceiptSha256) || !Same(actualHash, ReceiptSha256))
            throw new InvalidDataException("SMT duplicate-retry receipt is not the surveyed manifest-bound file.");
        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 4, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("SMT duplicate-retry receipt root must be an object.");
        Exact(root, "vectors", "oracle", "status", "scope");
        if (Integer(root, "vectors") != Vectors || Text(root, "oracle", 128) != Oracle ||
            Text(root, "status", 16) != Status || Text(root, "scope", 512) != Scope)
            throw new InvalidDataException("SMT duplicate-retry receipt claims are outside the surveyed profile.");
        cancellationToken.ThrowIfCancellationRequested();
        return new(ReceiptSha256, Status, Vectors, Oracle, Scope, Qualification);
    }

    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!expected.Contains(property.Name) || !actual.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate SMT duplicate-retry receipt field.");
        if (actual.Count != expected.Count) throw new InvalidDataException("Incomplete SMT duplicate-retry receipt field set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl)
        ? text : throw new InvalidDataException("Invalid SMT duplicate-retry field: " + name);
    private static int Integer(JsonElement obj, string name) => obj.TryGetProperty(name, out JsonElement value) &&
        value.TryGetInt32(out int number) && number == Vectors ? number : throw new InvalidDataException("SMT duplicate-retry vector count outside bounds.");
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
