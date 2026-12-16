using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>
/// Read-only display identity. A view selection is never permission to compile or
/// independently verify RTL. Snapshot revision changes invalidate all selections.
/// </summary>
public sealed record RtlDocumentIdentity(
    string ProjectId, long Revision, string ArtifactId,
    string Sha256, bool ReadOnly = true, string ViewKind = "Code")
{
    // Root context participates in record equality. The positional identity
    // and artifact-only lookup overloads remain source-compatible; those
    // overloads locate bytes in an already scoped inventory, not a root.
    // These are retained producer pins, not proof of HDL equivalence.
    public string? SelectedRootId { get; init; }
    public string? ProducerTop { get; init; }
    public string? HwirArtifactId { get; init; }
    public string? HwirSha256 { get; init; }
    public string? CanonicalHwirSha256 { get; init; }
    // Publication context distinguishes the same root/pins across frozen
    // producer snapshots. Null remains the legacy unscoped inspection identity.
    public string? DesignIndexSchema { get; init; }
    public string? SnapshotSha256 { get; init; }
    public string? CompanionSha256 { get; init; }
    public string? PublicationManifestSha256 { get; init; }
    // Retained reader result, not a local semantic mapping or navigation grant.
    // Including both fields in record equality retires stale mapping selections.
    public string? ReportedMappingStatus { get; init; }
    public StudioCSharpHlsRtlLocation? RetainedExactLocation { get; init; }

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
