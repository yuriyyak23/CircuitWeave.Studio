using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.State;

/// <summary>Five-part UI identity; never a pathname, tool request or proof claim.</summary>
public sealed record ArtifactDocumentIdentity(
    string ProjectId, long Revision, string ArtifactId, string Sha256,
    string ViewKind = "Artifact")
{
    public bool IsCurrent(string projectId, long revision, string artifactId, string sha256) =>
        Revision == revision &&
        string.Equals(ProjectId, projectId, StringComparison.Ordinal) &&
        string.Equals(ArtifactId, artifactId, StringComparison.Ordinal) &&
        string.Equals(Sha256, sha256, StringComparison.OrdinalIgnoreCase);

    public bool IsAdmitted(StudioWorkspaceSession? session, long revision)
    {
        if (session is null || revision < 1 || Revision != revision ||
            !string.Equals(ProjectId, session.Project.ProjectId, StringComparison.Ordinal) ||
            ArtifactId is not { Length: > 0 and <= 256 } ||
            Sha256 is not { Length: 64 } || !Sha256.All(char.IsAsciiHexDigit) ||
            !Enum.TryParse(ViewKind, false, out StudioArtifactKind kind) ||
            !Enum.IsDefined(kind))
            return false;

        // Require one declaration and one inspection with exactly the same ID,
        // kind, declared digest and byte length. Same-name or SHA-only joins fail.
        StudioArtifactReference[] declared = session.Project.Artifacts
            .Where(a => string.Equals(a.Id, ArtifactId, StringComparison.Ordinal))
            .Take(2).ToArray();
        StudioArtifactInspection[] admitted = session.Artifacts
            .Where(a => string.Equals(a.Artifact.Id, ArtifactId, StringComparison.Ordinal))
            .Take(2).ToArray();
        if (declared.Length != 1 || admitted.Length != 1) return false;
        StudioArtifactReference a = declared[0];
        StudioArtifactInspection x = admitted[0];
        return a.Kind == kind && x.Artifact == a && x.HasDeclaredDigest &&
            a.ByteLength is > 0 && x.ActualSize == a.ByteLength &&
            a.Sha256 is { Length: 64 } hash && hash.All(char.IsAsciiHexDigit) &&
            string.Equals(hash, Sha256, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.ActualSha256, Sha256, StringComparison.OrdinalIgnoreCase);
    }

    public static ArtifactDocumentIdentity? Capture(
        StudioWorkspaceSession? session, long revision, StudioArtifactInspection inspection)
    {
        if (session is null || inspection is null ||
            !session.Artifacts.Contains(inspection)) return null;
        ArtifactDocumentIdentity key = new ArtifactDocumentIdentity(session.Project.ProjectId,
            revision, inspection.Artifact.Id, inspection.ActualSha256.ToLowerInvariant(),
            inspection.Artifact.Kind.ToString());
        return key.IsAdmitted(session, revision) ? key : null;
    }
}
