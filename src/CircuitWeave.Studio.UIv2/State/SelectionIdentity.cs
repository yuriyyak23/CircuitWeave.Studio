namespace CircuitWeave.Studio.UIv2.State;

/// <summary>
/// Selection is only meaningful for the exact project snapshot and admitted object ID.
/// </summary>
public sealed record SelectionIdentity(string ProjectId, long Revision, string NodeId)
{
    public bool IsCurrent(string projectId, long revision, IEnumerable<string> acceptedIds) =>
        string.Equals(ProjectId, projectId, StringComparison.Ordinal) &&
        Revision == revision &&
        acceptedIds.Contains(NodeId, StringComparer.Ordinal);
}

