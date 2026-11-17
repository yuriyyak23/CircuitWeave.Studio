using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Manifest-bound producer crosscheck data; it is not an SMT execution or proof.</summary>
public sealed record StudioSmtAssistRankReachabilitySummary(
    string ReceiptSha256, int Vectors, string Status, string Oracle, string Scope,
    string Qualification);

/// <summary>Reads only the exact pinned semantic crosscheck receipt as bounded data.</summary>
public sealed class SmtAssistRankReachabilityReader
{
    public const string SupportedProjectId = "hybridcpu-smt-assist-rank-reachability";
    public const string ArtifactId = "smt-assist-semantic-crosscheck";
    private const string SnapshotPrefix = "snapshots/0a48d60848282cfc8f8bfd7969fe122f126b0d8303f7798ac90f619e7e8ff2ee/";
    private const int MaximumBytes = 16 * 1024;
    private const string Oracle = "separately coded Assist entry/quota/owner-guard equation";
    private const string Scope = "source-pinned three early returns and AssistBundleQuota=1; prior rank commit bits are abstract inputs constrained to zero or one-hot when loop entry is open; candidate admission outcomes are not modeled";
    private static readonly string[] ArtifactIds = [
        "dot", "hwir", "smt-assist-capture-index", "smt-assist-captured-sources",
        "smt-assist-rank-reachability-mlir", ArtifactId, "smt-assist-source-inventory",
        "smt-assist-source-pins", "source-map"];
    private static readonly string[] ReceiptFields = ["vectors", "status", "oracle", "scope"];

    public StudioSmtAssistRankReachabilitySummary Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != ArtifactIds.Length ||
            !project.Artifacts.Select(a => a.Id).Order(StringComparer.Ordinal)
                .SequenceEqual(ArtifactIds.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            project.Artifacts.Any(a => !a.RelativePath.StartsWith(SnapshotPrefix, StringComparison.Ordinal)))
            throw new InvalidDataException("Unsupported SMT Assist rank-reachability manifest profile.");
        if (project.Artifacts.Count != inspections.Count || inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("SMT Assist artifacts are not a unique manifest projection.");
        if (receiptBytes.Length is 0 or > MaximumBytes)
            throw new InvalidDataException("SMT Assist crosscheck receipt exceeds byte bound.");

        StudioArtifactInspection[] matches = inspections.Where(i => i.Artifact.Id == ArtifactId).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            Path.GetFileName(matches[0].Artifact.RelativePath) != "smt-assist-rank-reachability-semantic-crosscheck.json")
            throw new InvalidDataException("SMT Assist crosscheck artifact is missing or incorrectly typed.");
        StudioArtifactInspection receipt = matches[0];
        string sha = Convert.ToHexString(SHA256.HashData(receiptBytes.Span)).ToLowerInvariant();
        if (!receipt.HasDeclaredDigest || receipt.Artifact.ByteLength != receiptBytes.Length ||
            receipt.ActualSize != receiptBytes.Length || !Same(receipt.Artifact.Sha256, sha) || !Same(receipt.ActualSha256, sha))
            throw new InvalidDataException("SMT Assist crosscheck is not bound to manifest bytes.");

        using JsonDocument document = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions {
            MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected SMT crosscheck object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
            if (!seen.Add(property.Name) || !ReceiptFields.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate SMT crosscheck property.");
        if (seen.Count != ReceiptFields.Length) throw new InvalidDataException("SMT crosscheck property set incomplete.");

        int vectors = Integer(root, "vectors", 396, 396);
        string status = Text(root, "status", 32);
        string oracle = Text(root, "oracle", 256);
        string scope = Text(root, "scope", 512);
        if (status != "passed" || oracle != Oracle || scope != Scope)
            throw new InvalidDataException("SMT Assist crosscheck values are outside the surveyed profile.");
        cancellationToken.ThrowIfCancellationRequested();
        return new(sha, vectors, "passed (producer-reported)", oracle, scope,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; no SMT solver execution or proof is published.");
    }

    private static string Text(JsonElement obj, string name, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > max || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid SMT crosscheck text: " + name);
        return text;
    }
    private static int Integer(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int number) || number < min || number > max)
            throw new InvalidDataException("SMT crosscheck value outside bounds: " + name);
        return number;
    }
    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
