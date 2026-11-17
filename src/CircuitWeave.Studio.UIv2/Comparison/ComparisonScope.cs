namespace CircuitWeave.Studio.UIv2.Comparison;

/// <summary>UI-only captured pair; no name-based cross-snapshot equivalence.</summary>
public sealed record SnapshotSide(string ProjectId, string ManifestPath,
    string GraphDigest, long AcceptedRevision);

public sealed record ComparisonScope(SnapshotSide Left, SnapshotSide Right)
{
    public bool SameExactGraph =>
        Left.ProjectId == Right.ProjectId &&
        Left.GraphDigest.Equals(Right.GraphDigest, StringComparison.OrdinalIgnoreCase);

    public bool IsCurrent(long leftRevision, long rightRevision) =>
        Left.AcceptedRevision == leftRevision && Right.AcceptedRevision == rightRevision;
}

