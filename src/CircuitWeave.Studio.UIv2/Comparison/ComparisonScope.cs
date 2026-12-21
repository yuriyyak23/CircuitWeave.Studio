using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;

namespace CircuitWeave.Studio.UIv2.Comparison;

/// <summary>
/// A pinned, independently admitted loader session. Revision is a UI ticket,
/// not producer provenance or a permission to reopen the manifest path.
/// </summary>
public sealed record SnapshotSide(StudioWorkspaceSession Session, long AcceptedRevision)
{
    public string ProjectId => Session.Project.ProjectId;

    public bool IsCurrent(StudioWorkspaceSession? active, long revision) =>
        ReferenceEquals(Session, active) && revision == AcceptedRevision;
}

/// <summary>
/// Same inspected graph bytes never imply cross-publication node identity.
/// The consumer does not yet admit a complete unique source-map relation.
/// </summary>
public sealed record ComparisonScope(SnapshotSide Left, SnapshotSide Right)
{
    public bool SameExactGraphBytes
    {
        get
        {
            (HwirGraphCapture? a, string _) = HwirGraphCapture.Inspect(Left.Session, Left.AcceptedRevision);
            (HwirGraphCapture? b, string _) = HwirGraphCapture.Inspect(Right.Session, Right.AcceptedRevision);
            return a is not null && b is not null &&
                ExactGraph(side: Left, capture: a) && ExactGraph(side: Right, capture: b) &&
                string.Equals(a.ProjectId, b.ProjectId, StringComparison.Ordinal) &&
                string.Equals(a.ArtifactId, b.ArtifactId, StringComparison.Ordinal) &&
                string.Equals(a.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase) &&
                a.Size == b.Size;
        }
    }

    private static bool ExactGraph(SnapshotSide side, HwirGraphCapture capture)
    {
        StudioArtifactInspection[] matches = side.Session.Artifacts.Where(x =>
            x.Artifact.Id == capture.ArtifactId &&
            x.ActualSize == capture.Size &&
            string.Equals(x.ActualSha256, capture.Sha256, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        return matches.Length == 1 &&
            matches[0].HasDeclaredDigest &&
            matches[0].Artifact.ByteLength == capture.Size &&
            string.Equals(matches[0].Artifact.Sha256, capture.Sha256,
                StringComparison.OrdinalIgnoreCase);
    }

    public bool CanPairGraphObjects => false;
}

/// <summary>Immutable UI-only pins. A failed/cancelled secondary admission never mutates this pair.</summary>
public sealed record ComparisonPair(SnapshotSide? Primary, SnapshotSide? Secondary)
{
    public static ComparisonPair Empty { get; } = new(null, null);

    public ComparisonPair PinPrimary(StudioWorkspaceSession admitted, long revision) =>
        new(new SnapshotSide(admitted, revision), null);

    public ComparisonPair AcceptSecondary(StudioWorkspaceSession admitted, long revision) =>
        Primary is null ? this : this with { Secondary = new SnapshotSide(admitted, revision) };

    public ComparisonPair Swap() => Primary is not null && Secondary is not null
        ? new(Secondary, Primary) : this;

    public ComparisonPair Reset() => Empty;
}
