using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Traceability;

/// <summary>Only exact published source-map node relations can enable source jumps.</summary>
public sealed record ExactSourceTarget(
    string GraphNodeId, string Repository, string Commit, string RelativePath,
    int? Line, int? Column);

public static class ExactSourceTargets
{
    public static ExactSourceTarget? Resolve(
        StudioWorkspaceSession session, string graphNodeId)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.Graph.Nodes.Any(n => n.Id == graphNodeId)) return null;
        StudioImportedSourceMapping[]? matches = session.SourceMap?.Mappings
            .Where(m => m.GraphNodeId == graphNodeId).Take(2).ToArray();
        if (matches is not { Length: 1 }) return null;
        StudioSourceLocation src = matches[0].Source;
        return new(graphNodeId, src.Repository, src.Commit, src.RelativePath, src.Line, src.Column);
    }
}

