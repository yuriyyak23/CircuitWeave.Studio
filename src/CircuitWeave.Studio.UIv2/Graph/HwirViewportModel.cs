using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Graph;

/// <summary>Data-only, bounded node/edge slice; coordinates are not inferred.</summary>
public sealed record HwirViewportModel(
    IReadOnlyList<StudioGraphNode> Nodes,
    IReadOnlyList<StudioGraphEdge> Edges,
    int TotalNodes, int TotalEdges, bool Truncated)
{
    public static HwirViewportModel From(StudioGraphSnapshot graph, int maxNodes = 120)
    {
        ArgumentNullException.ThrowIfNull(graph);
        maxNodes = Math.Clamp(maxNodes, 1, 500);
        StudioGraphNode[] nodes = graph.Nodes.Take(maxNodes).ToArray();
        HashSet<string> ids = nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        StudioGraphEdge[] edges = graph.Edges
            .Where(e => ids.Contains(e.FromId) && ids.Contains(e.ToId))
            .Take(maxNodes * 4).ToArray();
        return new(nodes, edges, graph.Nodes.Count, graph.Edges.Count,
            nodes.Length != graph.Nodes.Count || edges.Length != graph.Edges.Count);
    }
}

