using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded summary of one producer-reported SMT nomination-repeat candidate.</summary>
public sealed record StudioSmtNominationRepeatCandidate(
    string ReceiptSha256, string Status, int SourceCount, string Scope, string Qualification);

/// <summary>
/// Reads only the exact small admission-candidate receipt. Its source path/digest claims are
/// deliberately never surfaced or associated with the project's graph/IR artifacts.
/// </summary>
public sealed class SmtNominationRepeatCandidateReader
{
    public const string SupportedProjectId = "hybridcpu-smt-nomination-repeat";
    public const string ReceiptArtifactId = "admission-candidate";
    private const string Snapshot = "665a17aebcb5385ed9ae4c976a5e328a6ecdc725d1682a8f5d70b4a13d5185cc";
    private const int ReceiptLength = 1702;
    private const string ReceiptSha256 = "2dfb20618ca284144541eaef5ff9e579f352d02017d981702aa8743936766c61";
    private const string Schema = "circuitweave.admission-decision-candidate/v1";
    private const string Status = "unqualified";
    private const string Scope = "VT-aware admission suppresses repeats after commit; legality and other state remain external.";
    private const string Qualification = "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported admission candidate only; legality and other state remain external; no RTL, temporal, or Golden equivalence or proof.";

    private sealed record ArtifactPin(StudioArtifactKind Kind, string FileName, long Length, string Sha256);
    private static readonly IReadOnlyDictionary<string, ArtifactPin> Profile =
        new Dictionary<string, ArtifactPin>(StringComparer.Ordinal)
        {
            [ReceiptArtifactId] = new(StudioArtifactKind.CandidateRunProvenance, "admission-candidate.json", ReceiptLength, ReceiptSha256),
            ["captured-sources"] = new(StudioArtifactKind.CapturedSources, "captured-sources.json", 13828516, "ce554c1568698e8f34666d82c42dcf5b2fc9cdfeda1ecaba53b9324762c40c2d"),
            ["dot"] = new(StudioArtifactKind.DotGraph, "graph.dot", 2034944, "7eebdf90e509a7bdd16cb850a9306fa915929af3a75961b498b1bd1683f8dfac"),
            ["hierarchy-mlir"] = new(StudioArtifactKind.Mlir, "hierarchy.mlir", 313062, "949584d88c1012fbb096c039c0878b371356495d47dd3d687fa8156b3485753a"),
            ["hwir"] = new(StudioArtifactKind.HardwareIr, "hwir-preview.json", 3844761, "55fd4da8e8e89cc0fe1316f1007f159e5f8b278840e041f832a8d979808b02f9"),
            ["source-dependencies"] = new(StudioArtifactKind.SourceDependencies, "source-dependencies.json", 7513763, "1555f2baa1895743ee9b780e4ff83b6a85704dc2bffd7dd217f9dc694445c406"),
            ["source-inventory"] = new(StudioArtifactKind.SourceInventory, "source-inventory.json", 27582315, "bf707351eed6d0905352c3d1a4a658504d5ee22615761365fe67060ed79a4018"),
            ["source-map"] = new(StudioArtifactKind.SourceMap, "source-map.json", 2389936, "ba7e414c8a66353e5f1b9c9ba5b14d5b73e342cf5b798337a0c4446fde5efccd")
        };

    public StudioSmtNominationRepeatCandidate Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != Profile.Count ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(Profile.Keys))
            throw new InvalidDataException("Unsupported SMT nomination-repeat manifest profile.");

        foreach (StudioArtifactReference artifact in project.Artifacts)
        {
            if (!Profile.TryGetValue(artifact.Id, out ArtifactPin? pin) || artifact.Kind != pin.Kind ||
                artifact.ByteLength != pin.Length || !Same(artifact.Sha256, pin.Sha256) ||
                artifact.RelativePath.Replace('\\', '/') != "snapshots/" + Snapshot + "/" + pin.FileName)
                throw new InvalidDataException("SMT nomination-repeat artifact profile mismatch.");
        }
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("SMT nomination-repeat artifacts are not a unique manifest projection.");
        if (receiptBytes.Length != ReceiptLength || !Same(Hash(receiptBytes.Span), ReceiptSha256))
            throw new InvalidDataException("SMT nomination-repeat receipt bytes are stale or outside the surveyed profile.");

        StudioArtifactInspection[] receiptRows = inspections.Where(i => i.Artifact.Id == ReceiptArtifactId).ToArray();
        if (receiptRows.Length != 1 || !receiptRows[0].HasDeclaredDigest || receiptRows[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            receiptRows[0].Artifact.ByteLength != ReceiptLength || receiptRows[0].ActualSize != ReceiptLength ||
            !Same(receiptRows[0].Artifact.Sha256, ReceiptSha256) || !Same(receiptRows[0].ActualSha256, ReceiptSha256))
            throw new InvalidDataException("SMT nomination-repeat receipt is not the surveyed manifest-bound file.");

        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 5, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("SMT nomination-repeat receipt root must be an object.");
        Exact(root, "schema", "status", "sourceInputs", "scope");
        if (Text(root, "schema", 64) != Schema || Text(root, "status", 24) != Status || Text(root, "scope", 160) != Scope)
            throw new InvalidDataException("SMT nomination-repeat receipt claims are outside the surveyed profile.");
        ValidateSourceInputs(root);
        cancellationToken.ThrowIfCancellationRequested();
        return new(ReceiptSha256, Status, 7, Scope, Qualification);
    }

    private static void ValidateSourceInputs(JsonElement root)
    {
        if (!root.TryGetProperty("sourceInputs", out JsonElement inputs) || inputs.ValueKind != JsonValueKind.Array || inputs.GetArrayLength() != 7)
            throw new InvalidDataException("SMT nomination-repeat source input count is outside the surveyed profile.");
        foreach (JsonElement input in inputs.EnumerateArray())
        {
            if (input.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid SMT nomination-repeat source input.");
            Exact(input, "path", "sha256");
            string path = Text(input, "path", 1024);
            string digest = Text(input, "sha256", 64);
            if (!Path.IsPathFullyQualified(path) || digest.Length != 64 || !digest.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("Invalid SMT nomination-repeat source input metadata.");
        }
    }

    private static void Exact(JsonElement obj, params string[] names)
    {
        HashSet<string> expected = new(names, StringComparer.Ordinal), actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!expected.Contains(property.Name) || !actual.Add(property.Name)) throw new InvalidDataException("Unknown or duplicate SMT nomination-repeat field.");
        if (actual.Count != expected.Count) throw new InvalidDataException("Incomplete SMT nomination-repeat field set.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl)
        ? text : throw new InvalidDataException("Invalid SMT nomination-repeat field: " + name);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
