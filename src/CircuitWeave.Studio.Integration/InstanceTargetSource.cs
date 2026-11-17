using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Resolves only an explicitly linked, uniquely mapped instance target.</summary>
public static class InstanceTargetSource
{
    public static StudioSourceLocation? Resolve(StudioGraphSnapshot graph, StudioImportedSourceMap? map, string? instanceId)
    {
        if (map is null || instanceId is null ||
            graph.Nodes.Count(n => n.Id == instanceId && n.Kind == StudioGraphNodeKind.Instance) != 1)
            return null;
        string[] targets = graph.Edges.Where(e => e.FromId == instanceId && e.Kind == StudioGraphEdgeKind.Instantiates)
            .Select(e => e.ToId).Distinct(StringComparer.Ordinal).ToArray();
        if (targets.Length != 1 || graph.Nodes.Count(n => n.Id == targets[0] && n.Kind == StudioGraphNodeKind.Module) != 1)
            return null;
        StudioImportedSourceMapping[] mappings = map.Mappings.Where(m => m.GraphNodeId == targets[0]).ToArray();
        return mappings.Length == 1 ? mappings[0].Source : null;
    }
}
