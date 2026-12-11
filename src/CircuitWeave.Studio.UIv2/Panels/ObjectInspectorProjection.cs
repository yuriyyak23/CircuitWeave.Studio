using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Panels;

/// <summary>Bounded raw published observations; never a connectivity or source proof.</summary>
internal static class ObjectInspectorProjection
{
    internal const int VisibleEdgeLimit = 16;

    internal sealed record Facts(StudioGraphNode? Node, bool Ambiguous,
        StudioGraphEdge[] Edges);

    internal static Facts Read(StudioGraphSnapshot? graph, string? nodeId,
        bool stale, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (stale || graph is null || string.IsNullOrWhiteSpace(nodeId))
            return new(null, false, []);

        StudioGraphNode? selected = null;
        foreach (StudioGraphNode node in graph.Nodes)
        {
            token.ThrowIfCancellationRequested();
            if (node is null || !string.Equals(node.Id, nodeId, StringComparison.Ordinal))
                continue;
            if (selected is not null) return new(null, true, []);
            selected = node;
        }
        if (selected is null || !Enum.IsDefined(selected.Kind)) return new(null, false, []);

        List<StudioGraphEdge> incident = new(VisibleEdgeLimit + 1);
        foreach (StudioGraphEdge edge in graph.Edges)
        {
            token.ThrowIfCancellationRequested();
            if (edge is null || (edge.FromId != nodeId && edge.ToId != nodeId)) continue;
            // Keep raw observations (including repeated edge IDs); the view uses
            // an ordinal key rather than treating an edge ID as a unique identity.
            incident.Add(edge);
            if (incident.Count > VisibleEdgeLimit) break;
        }
        token.ThrowIfCancellationRequested();
        return new(selected, false, incident.ToArray());
    }
}
