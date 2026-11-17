using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Producer-declared summary of the memory logical-event candidate; not a hardware result.</summary>
public sealed record StudioMemoryLogicalEventCandidate(
    string ArtifactSha256,
    string Disposition,
    string TimeBasis,
    bool PhysicalCyclesEstablished,
    string SourceCaptureSha256,
    string SourceInventorySha256,
    string SourceDependencySha256,
    string SourcePairSha256,
    string HwirSemanticSha256,
    int Nodes,
    int EventHorizon,
    int OutstandingCapacity,
    IReadOnlyList<string> ExcludedClaims,
    string Qualification);

/// <summary>
/// Reads one exact, optional producer candidate summary as bounded inert data.
/// Manifest binding authenticates only receipt bytes. Source digests are declarations,
/// and the HWIR semantic digest is not an artifact file pin.
/// </summary>
public sealed class MemoryLogicalEventCandidateReader
{
    public const string SupportedProjectId = "hybridcpu-memory-logical-event";
    public const string ArtifactId = "memory-logical-event-candidate";
    private const int MaximumBytes = 4 * 1024;
    private const string Schema = "circuitweave.logical-event-candidate/v1";
    private static readonly string[] Excluded =
    [
        "physicalClock", "reset", "stall", "simultaneousArbitration",
        "physicalRamTiming", "cpuEquivalence"
    ];

    public StudioMemoryLogicalEventCandidate Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId ||
            project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported memory logical-event project.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Memory logical-event artifacts are not a unique projection of the loaded manifest.");

        StudioArtifactInspection artifact = One(inspections, ArtifactId,
            StudioArtifactKind.CandidateRunProvenance, "memory-logical-event-candidate.json");
        if (!artifact.HasDeclaredDigest || bytes.Length is 0 or > MaximumBytes ||
            artifact.ActualSize != bytes.Length || artifact.Artifact.ByteLength != bytes.Length)
            throw new InvalidDataException("Memory logical-event candidate is outside its manifest-bound byte profile.");
        string actualSha = Convert.ToHexString(SHA256.HashData(bytes.Span)).ToLowerInvariant();
        if (!Same(actualSha, artifact.Artifact.Sha256) || !Same(actualSha, artifact.ActualSha256))
            throw new InvalidDataException("Memory logical-event candidate bytes do not match the manifest digest.");

        using JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 3 });
        JsonElement root = document.RootElement;
        Exact(root, "schema", "disposition", "timeBasis", "physicalCyclesEstablished",
            "sourceCaptureSha256", "sourceInventorySha256", "sourceDependencySha256",
            "sourcePairSha256", "hwirSha256", "nodes", "eventHorizon", "outstandingCapacity", "excludedClaims");
        if (Text(root, "schema", 128) != Schema ||
            Text(root, "disposition", 64) != "producerObservedUnqualified" ||
            Text(root, "timeBasis", 64) != "serializedLogicalEventOrder" ||
            !root.TryGetProperty("physicalCyclesEstablished", out JsonElement cycles) ||
            cycles.ValueKind != JsonValueKind.False)
            throw new InvalidDataException("Unsupported or trust-raising memory logical-event profile.");

        string capture = Digest(root, "sourceCaptureSha256");
        string inventory = Digest(root, "sourceInventorySha256");
        string dependencies = Digest(root, "sourceDependencySha256");
        string pair = Digest(root, "sourcePairSha256");
        string hwir = Digest(root, "hwirSha256");
        MatchDeclaredArtifact(inspections, "captured-sources", StudioArtifactKind.CapturedSources, capture);
        MatchDeclaredArtifact(inspections, "source-inventory", StudioArtifactKind.SourceInventory, inventory);
        MatchDeclaredArtifact(inspections, "source-dependencies", StudioArtifactKind.SourceDependencies, dependencies);

        int nodes = Count(root, "nodes", 1, 1_000_000);
        int horizon = Count(root, "eventHorizon", 1, 1_000_000);
        int capacity = Count(root, "outstandingCapacity", 1, 65_536);
        JsonElement excludedElement = root.GetProperty("excludedClaims");
        if (excludedElement.ValueKind != JsonValueKind.Array || excludedElement.GetArrayLength() != Excluded.Length)
            throw new InvalidDataException("Memory logical-event claim exclusions are incomplete.");
        string[] excluded = new string[Excluded.Length];
        for (int i = 0; i < Excluded.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            JsonElement value = excludedElement[i];
            if (value.ValueKind != JsonValueKind.String || value.GetString() != Excluded[i])
                throw new InvalidDataException("Unsupported or trust-raising memory logical-event exclusions.");
            excluded[i] = Excluded[i];
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(actualSha, "producerObservedUnqualified", "serializedLogicalEventOrder", false,
            capture, inventory, dependencies, pair, hwir, nodes, horizon, capacity,
            Array.AsReadOnly(excluded),
            "UNQUALIFIED producer declaration; source identity is unauthenticated; HWIR digest is semantic metadata, not a file pin; StructuralOnly; Formal NotRun; physical timing, RTL and CPU equivalence are not established.");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind, string filename)
    {
        StudioArtifactInspection[] matches = inspections.Where(item => item.Artifact.Id == id).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != kind ||
            !string.Equals(Path.GetFileName(matches[0].Artifact.RelativePath), filename, StringComparison.Ordinal))
            throw new InvalidDataException("Missing or incorrectly typed memory logical-event artifact: " + id);
        return matches[0];
    }

    private static void MatchDeclaredArtifact(IReadOnlyList<StudioArtifactInspection> inspections,
        string id, StudioArtifactKind kind, string digest)
    {
        StudioArtifactInspection[] matches = inspections.Where(item => item.Artifact.Id == id).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != kind ||
            !matches[0].HasDeclaredDigest || !Same(matches[0].Artifact.Sha256, digest))
            throw new InvalidDataException("Memory logical-event receipt source digest does not match its manifest declaration: " + id);
    }

    private static void Exact(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected memory logical-event object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate memory logical-event property.");
        if (seen.Count != names.Length || names.Any(name => !seen.Contains(name)))
            throw new InvalidDataException("Memory logical-event property set is incomplete.");
    }

    private static string Text(JsonElement root, string name, int maximum)
    {
        if (!root.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text || text.Length > maximum || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid memory logical-event text: " + name);
        return text;
    }

    private static string Digest(JsonElement root, string name)
    {
        string value = Text(root, name, 64);
        if (value.Length != 64 || value.Any(character => !Uri.IsHexDigit(character)))
            throw new InvalidDataException("Invalid memory logical-event digest: " + name);
        return value.ToLowerInvariant();
    }

    private static int Count(JsonElement root, string name, int min, int max)
    {
        if (!root.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int count) || count < min || count > max)
            throw new InvalidDataException("Memory logical-event count is outside its bound: " + name);
        return count;
    }

    private static bool Same(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
