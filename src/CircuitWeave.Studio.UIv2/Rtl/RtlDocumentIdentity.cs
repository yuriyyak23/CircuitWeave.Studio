namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>No unqualified candidate RTL is ever promoted to accepted hardware by a tab.</summary>
public sealed record RtlDocumentIdentity(
    string ProjectId, long Revision, string ArtifactId,
    string Sha256, bool ReadOnly = true)
{
    public bool HasExactIdentity(string projectId, long revision, string sha256) =>
        ProjectId == projectId && Revision == revision &&
        Sha256.Equals(sha256, StringComparison.OrdinalIgnoreCase);
}

