namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>
/// Read-only display identity. A view selection is never permission to compile or
/// independently verify RTL. Snapshot revision changes invalidate all selections.
/// </summary>
public sealed record RtlDocumentIdentity(
    string ProjectId, long Revision, string ArtifactId,
    string Sha256, bool ReadOnly = true, string ViewKind = "Code")
{
    public bool HasExactIdentity(string projectId, long revision, string sha256) =>
        ProjectId == projectId && Revision == revision &&
        Sha256.Equals(sha256, StringComparison.OrdinalIgnoreCase);

    public bool HasExactIdentity(string projectId, long revision, string artifactId,
        string sha256, string viewKind) =>
        ReadOnly && Revision == revision &&
        string.Equals(ProjectId, projectId, StringComparison.Ordinal) &&
        string.Equals(ArtifactId, artifactId, StringComparison.Ordinal) &&
        string.Equals(Sha256, sha256, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(ViewKind, viewKind, StringComparison.Ordinal);
}
