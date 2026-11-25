using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Graph;

/// <summary>
/// Identity of the exact admitted HWIR bytes used for a read-only UI projection.
/// A canonical scheduler HWIR can replace the default preview in the loader;
/// its inspected file SHA is distinct from the domain-separated canonical digest.
/// </summary>
public sealed record HwirGraphCapture(
    string ProjectId, long Revision, string ArtifactId, string Sha256,
    long Size, StudioGraphSnapshot Graph)
{
    public const string ViewKind = "HWIR/graph";

    public static (HwirGraphCapture? Capture, string Reason) Inspect(
        StudioWorkspaceSession? session, long revision)
    {
        if (session is null)
            return (null, "NoProject: open an accepted studio.project.json.");
        if (revision < 0 || session.Graph is null ||
            session.Graph.SchemaVersion != StudioContractVersions.Graph ||
            session.Graph.Nodes is null || session.Graph.Edges is null)
            return (null, "Unsupported: missing or incompatible graph contract.");
        if (session.Graph.Nodes.Count > 250_000 || session.Graph.Edges.Count > 500_000)
            return (null, "Blocked: graph exceeds the bounded indexing budget.");
        if (string.IsNullOrWhiteSpace(session.Graph.TopModuleId) ||
            session.Graph.Nodes.Count(n => n.Id == session.Graph.TopModuleId &&
                n.Kind == StudioGraphNodeKind.Module) != 1)
            return (null, "Unsupported: TopModule is absent or ambiguous.");

        // The loader's canonical override is a separate inspected artifact,
        // never the preview's SHA and never inferred from a module display name.
        bool canonical = session.SchedulerCallProvenance?.CanonicalHwirDigestMatched == true;
        string? artifactId = canonical ? "scheduler-canonical-hwir"
            : session.Project.DefaultGraphArtifactId;
        StudioArtifactKind expectedKind = canonical
            ? StudioArtifactKind.CandidateRunProvenance
            : StudioArtifactKind.HardwareIr;
        StudioArtifactInspection[] matches = session.Artifacts
            .Where(a => a.Artifact.Id == artifactId)
            .Take(2)
            .ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != expectedKind ||
            session.Project.Artifacts.Count(a => a.Id == artifactId) != 1 ||
            session.Project.Artifacts.Count(a => a == matches[0].Artifact) != 1)
            return (null, "NoArtifact: graph has no unique exact manifest-bound publication identity.");
        StudioArtifactInspection item = matches[0];
        if (!item.HasDeclaredDigest || !HexSha(item.ActualSha256) ||
            item.Artifact.ByteLength is not long size || size <= 0 ||
            size != item.ActualSize || item.ActualSize > 32L * 1024 * 1024 ||
            !HexSha(item.Artifact.Sha256) ||
            !string.Equals(item.Artifact.Sha256, item.ActualSha256,
                StringComparison.OrdinalIgnoreCase))
            return (null, "Stale: graph artifact SHA-256 or size is invalid.");

        return (new(session.Project.ProjectId, revision, item.Artifact.Id,
            item.ActualSha256.ToLowerInvariant(), item.ActualSize, session.Graph),
            "Inspected · StructuralOnly · independent evidence NotRun.");
    }

    public bool IsCurrent(StudioWorkspaceSession? session, long revision)
    {
        (HwirGraphCapture? current, string _) = Inspect(session, revision);
        return current is not null &&
            ReferenceEquals(current.Graph, Graph) &&
            current.Revision == Revision &&
            string.Equals(current.ProjectId, ProjectId, StringComparison.Ordinal) &&
            string.Equals(current.ArtifactId, ArtifactId, StringComparison.Ordinal) &&
            string.Equals(current.Sha256, Sha256, StringComparison.OrdinalIgnoreCase) &&
            current.Size == Size;
    }

    private static bool HexSha(string? sha) =>
        sha is { Length: 64 } && sha.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
