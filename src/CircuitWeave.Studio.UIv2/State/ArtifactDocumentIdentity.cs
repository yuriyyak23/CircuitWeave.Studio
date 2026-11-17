namespace CircuitWeave.Studio.UIv2.State;

/// <summary>
/// Never reconstruct an artifact from a name, path similarity or stale UI tab.
/// </summary>
public sealed record ArtifactDocumentIdentity(
    string ProjectId, long Revision, string ArtifactId, string Sha256)
{
    public bool IsCurrent(string projectId, long revision, string artifactId, string sha256) =>
        Revision == revision &&
        string.Equals(ProjectId, projectId, StringComparison.Ordinal) &&
        string.Equals(ArtifactId, artifactId, StringComparison.Ordinal) &&
        string.Equals(Sha256, sha256, StringComparison.OrdinalIgnoreCase);
}

