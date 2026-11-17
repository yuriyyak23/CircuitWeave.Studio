using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Traceability;

/// <summary>Identity-bound UI destination, never a verified compiler/source relation.</summary>
public sealed record ExactSourceTarget(
    string ProjectId, long Revision, string GraphNodeId,
    string SourceMapArtifactId, string SourceMapSha256,
    string GraphArtifactId, string GraphSha256,
    string Repository, string Commit, string RelativePath, int Line, int? Column)
{
    public bool IsCurrent(StudioWorkspaceSession? session, long revision, bool stale) =>
        session is not null && Equals(ExactSourceTargets.Resolve(session, GraphNodeId, revision, stale));
}

public static class ExactSourceTargets
{
    /// <summary>F12 is unavailable unless a unique row and BOTH manifest-inspected artifacts match.</summary>
    public static ExactSourceTarget? Resolve(StudioWorkspaceSession session,
        string? graphNodeId, long revision, bool stale)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (stale || string.IsNullOrWhiteSpace(graphNodeId)) return null;
        TraceabilitySnapshot projection = TraceabilityProjector.Build(session, revision, stale);
        TraceRelationRow? row = projection.Exact(graphNodeId);
        if (row?.Mapping?.Source is not { Line: > 0 } src ||
            projection.SourceMapArtifactId is null || projection.SourceMapSha256 is null ||
            projection.GraphArtifactId is null || projection.GraphSha256 is null)
            return null;
        return new(session.Project.ProjectId, revision, graphNodeId,
            projection.SourceMapArtifactId, projection.SourceMapSha256,
            projection.GraphArtifactId, projection.GraphSha256,
            src.Repository, src.Commit, src.RelativePath, src.Line.Value, src.Column);
    }
}
