using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Panels;

/// <summary>Bounded raw published observations; never a connectivity or source proof.</summary>
internal static class ObjectInspectorProjection
{
    internal const int VisibleEdgeLimit = 16;

    internal sealed record Facts(StudioGraphNode? Node, bool Ambiguous,
        StudioGraphEdge[] Edges)
    {
        internal string? HierarchyStatus { get; init; }
        internal string[] HierarchyRows { get; init; } = [];
        internal int HierarchyRowCount { get; init; }
    }

    private const int HierarchyRowLimit = 256;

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
        var facts = new Facts(selected, false, incident.ToArray());
        if (selected.Kind is not (StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance or
            StudioGraphNodeKind.IpBlock or StudioGraphNodeKind.Channel)) return facts;
        if (graph.Hierarchy is not { } hierarchy)
            return facts;

        var byPath = new Dictionary<string, StudioHierarchyInstance>(StringComparer.Ordinal);
        foreach (var instance in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            if (!byPath.TryAdd(instance.InstancePathId, instance))
                return facts with { HierarchyStatus = "Hierarchy unavailable · duplicate occurrence path." };
        }
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var instance in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            bool matches = selected.Kind switch
            {
                StudioGraphNodeKind.Module => selected.Id == $"module:{instance.ModuleId}",
                StudioGraphNodeKind.Instance or StudioGraphNodeKind.IpBlock =>
                    instance.ParentInstancePathId is { } parent && byPath.TryGetValue(parent, out var owner) &&
                    selected.Id == $"instance:{owner.ModuleId}:{instance.InstanceId}",
                _ => false
            };
            if (matches) paths.Add(instance.InstancePathId);
        }
        var channelPaths = new HashSet<string>(StringComparer.Ordinal);
        if (selected.Kind == StudioGraphNodeKind.Channel)
            foreach (var channel in hierarchy.Channels)
            {
                token.ThrowIfCancellationRequested();
                if (byPath.TryGetValue(channel.InstancePathId, out var instance) &&
                    selected.Id == channel.LogicalNodeId)
                    channelPaths.Add(channel.InstancePathId);
            }
        var rows = new List<string>();
        int count = 0;
        void Add(string row)
        {
            count++;
            if (rows.Count < HierarchyRowLimit) rows.Add(row);
        }
        foreach (var instance in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            if (!paths.Contains(instance.InstancePathId)) continue;
            Add($"Occurrence {instance.InstancePathId} · parent {instance.ParentInstancePathId ?? "top"} · module {instance.ModuleId} · instance {instance.InstanceId ?? "top"}" +
                (instance.IpBindingId is { } ip ? $" · external IP binding {ip} · implementation unavailable" : ""));
        }
        foreach (var binding in hierarchy.PortBindings)
        {
            token.ThrowIfCancellationRequested();
            if (!paths.Contains(binding.InstancePathId) &&
                !(selected.Kind == StudioGraphNodeKind.Module && paths.Contains(binding.ParentInstancePathId))) continue;
            Add($"Port {binding.ParentInstancePathId} / {binding.ParentSignalId} → {binding.InstancePathId} / {binding.PortId} · " +
                $"{binding.Disposition} · {binding.Direction ?? "unavailable"} · width {binding.Width?.ToString() ?? "unavailable"} · " +
                $"{binding.Signedness ?? "unavailable"} · four-state {binding.FourState?.ToString() ?? "unavailable"} · {binding.SignalKind ?? "unavailable"}");
        }
        foreach (var channel in hierarchy.Channels)
        {
            token.ThrowIfCancellationRequested();
            if (selected.Kind == StudioGraphNodeKind.Channel
                ? !channelPaths.Contains(channel.InstancePathId) ||
                    !byPath.TryGetValue(channel.InstancePathId, out var instance) ||
                    selected.Id != channel.LogicalNodeId
                : !paths.Contains(channel.InstancePathId)) continue;
            Add($"Channel {channel.InstancePathId} / {channel.LogicalNodeId} · valid {channel.ValidSignalId} · ready {channel.ReadySignalId} · " +
                $"clock {channel.ClockDomain} · payload {channel.PayloadWidth} · {channel.Signedness} · four-state {channel.FourState}");
        }
        return facts with { HierarchyStatus = $"Scope {hierarchy.Scope} · top {hierarchy.TopInstancePathId}" +
            (selected.Kind == StudioGraphNodeKind.IpBlock ? " · external implementation contract unavailable" : "") +
            (count == 0 ? " · no published occurrence for this selection" : ""),
            HierarchyRows = rows.ToArray(), HierarchyRowCount = count };
    }
}
