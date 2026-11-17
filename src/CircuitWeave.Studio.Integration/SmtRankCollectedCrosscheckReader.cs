using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Producer-declared bounded summary for the SMT rank-collected software cross-check.</summary>
public sealed record StudioSmtRankCollectedCrosscheck(
    string ArtifactSha256, int ProducerVectors, string ProducerOracle,
    string ProducerStatus, string ProducerScope, string Qualification);

/// <summary>
/// Reads only the exact manifest-pinned semantic cross-check artifact. It deliberately
/// ignores the project's stale simulation receipt, source inventory and tool declarations.
/// </summary>
public sealed class SmtRankCollectedCrosscheckReader
{
    public const string SupportedProjectId = "hybridcpu-smt-rank-collected";
    public const string ArtifactId = "smt-rank-tail-semantic-crosscheck";
    private const int MaximumBytes = 2048;
    private const int MaximumDepth = 4;

    public StudioSmtRankCollectedCrosscheck Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId ||
            project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported SMT rank-collected project.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("SMT cross-check artifacts are not a unique projection of the loaded manifest.");

        StudioArtifactInspection artifact = inspections.SingleOrDefault(item =>
            item.Artifact.Id == ArtifactId &&
            item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance &&
            Path.GetFileName(item.Artifact.RelativePath) == "smt-rank-tail-semantic-crosscheck.json")
            ?? throw new InvalidDataException("SMT semantic cross-check artifact is unavailable.");
        if (!artifact.HasDeclaredDigest || artifact.Artifact.ByteLength != bytes.Length ||
            artifact.ActualSize != bytes.Length || bytes.Length is 0 or > MaximumBytes)
            throw new InvalidDataException("SMT semantic cross-check bytes do not match the bounded manifest artifact.");
        byte[] digest = SHA256.HashData(bytes.Span);
        string actualSha = Convert.ToHexString(digest).ToLowerInvariant();
        if (!string.Equals(actualSha, artifact.Artifact.Sha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(actualSha, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SMT semantic cross-check digest is stale or mismatched.");

        ReadOnlyMemory<byte> json = bytes.Length >= 3 && bytes.Span[0] == 0xEF &&
            bytes.Span[1] == 0xBB && bytes.Span[2] == 0xBF ? bytes[3..] : bytes;
        using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = MaximumDepth });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("SMT semantic cross-check must be an object.");
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate SMT semantic cross-check property.");
        }
        if (!names.SetEquals(["vectors", "oracle", "status", "scope"]))
            throw new InvalidDataException("Unsupported SMT semantic cross-check property set.");
        JsonElement vectors = root.GetProperty("vectors");
        if (vectors.ValueKind != JsonValueKind.Number || !vectors.TryGetInt32(out int vectorCount) ||
            vectorCount is < 1 or > 10_000)
            throw new InvalidDataException("SMT semantic cross-check vector count is outside its bound.");
        string oracle = BoundedText(root.GetProperty("oracle"), 512, "oracle");
        string status = BoundedText(root.GetProperty("status"), 32, "status");
        string scope = BoundedText(root.GetProperty("scope"), 1536, "scope");
        return new(actualSha, vectorCount, oracle, status, scope,
            "Producer-declared software cross-check; UNQUALIFIED; source authenticity, RTL, C# ↔ HWIR ↔ RTL, Golden and formal equivalence are not established.");
    }

    private static string BoundedText(JsonElement element, int maxLength, string name)
    {
        if (element.ValueKind != JsonValueKind.String || element.GetString() is not { } value ||
            value.Length is 0 || value.Length > maxLength || value.Any(char.IsControl))
            throw new InvalidDataException("SMT semantic cross-check " + name + " is invalid or oversized.");
        return value;
    }
}
