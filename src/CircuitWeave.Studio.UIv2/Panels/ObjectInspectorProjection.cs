using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Panels;

/// <summary>Bounded raw published observations; never a connectivity or source proof.</summary>
internal static class ObjectInspectorProjection
{
    internal const int VisibleEdgeLimit = 16;
    internal readonly record struct HierarchyRow(StudioHierarchyInstance? Instance,
        StudioHierarchyPortBinding? Port, StudioHierarchyChannel? Channel)
    {
        internal StudioHierarchyPortBinding? ValidBinding { get; init; }
        internal StudioHierarchyPortBinding? ReadyBinding { get; init; }
        internal string? SelectedParentPath { get; init; }

        internal string Describe() => (Instance, Port, Channel) switch
        {
            ({ } instance, _, _) =>
                $"Occurrence {instance.InstancePathId} · parent {instance.ParentInstancePathId ?? "top"} · module {instance.ModuleId} · instance {instance.InstanceId ?? "top"}" +
                (instance.IpBindingId is { } ip ? $" · external IP binding {ip} · implementation unavailable" : ""),
            (_, { } binding, _) =>
                $"Port {PortConnection(binding)} · " +
                $"{binding.Disposition} · {binding.Direction ?? "unavailable"} · width {binding.Width?.ToString() ?? "unavailable"} · " +
                $"{binding.Signedness ?? "unavailable"} · four-state {binding.FourState?.ToString() ?? "unavailable"} · {binding.SignalKind ?? "unavailable"}",
            (_, _, { } channel) =>
                $"Channel {channel.InstancePathId} / {channel.LogicalNodeId} · valid {channel.ValidSignalId} · ready {channel.ReadySignalId} · " +
                $"clock {channel.ClockDomain} · payload {channel.PayloadWidth} · {channel.Signedness} · four-state {channel.FourState}" +
                (ValidBinding is { } valid ? $"\nValid binding · {PortConnection(valid)}" : "") +
                (ReadyBinding is { } ready ? $"\nReady binding · {PortConnection(ready)}" : ""),
            _ => "Hierarchy row unavailable"
        };

        private static string PortConnection(StudioHierarchyPortBinding binding)
        {
            string parent = $"{binding.ParentInstancePathId} / {binding.ParentSignalId}";
            string child = $"{binding.InstancePathId} / {binding.PortId}";
            return (binding.Disposition, binding.Direction) switch
            {
                ("Bound", "Input") => $"{parent} → {child}",
                ("Bound", "Output") => $"{child} → {parent}",
                _ => $"{parent} · {child}"
            };
        }
    }

    internal sealed record Facts(StudioGraphNode? Node, bool Ambiguous,
        StudioGraphEdge[] Edges)
    {
        internal string? HierarchyStatus { get; init; }
        internal IReadOnlyList<HierarchyRow> HierarchyRows { get; init; } = [];
        internal IReadOnlyDictionary<string, IReadOnlyList<int>>? OccurrenceRows { get; init; }
        internal IReadOnlyList<FixedMappingRow> FixedMappings { get; init; } = [];
    }

    internal static IReadOnlyList<FixedMappingRow> ReadFixedMappings(StudioWorkspaceSession session,
        StudioGraphNode node, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        token.ThrowIfCancellationRequested();
        StudioGraphSnapshot graph = session.Graph;
        FixedMappingObservation? mapping = session.ScheduledCandidate?.Lineage?.FixedMapping;
        if (mapping is null || graph.SchemaVersion != StudioContractVersions.GraphV2 ||
            graph.Hierarchy is not { } hierarchy || graph.Provenance?.HwirDigest is not { } graphHwir ||
            mapping.MaterializedHwirSha256 is not { } materializedHwir ||
            !string.Equals(graphHwir, materializedHwir, StringComparison.Ordinal) ||
            !string.Equals(graph.TopModuleId, $"module:{node.ModuleId}", StringComparison.Ordinal))
            return [];

        string? topPath = null;
        int topCount = 0;
        foreach (StudioHierarchyInstance instance in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            if (instance.ParentInstancePathId is null && instance.ModuleId == node.ModuleId)
            {
                topCount++;
                topPath = instance.InstancePathId;
            }
        }
        if (topCount != 1 || topPath is null || hierarchy.TopInstancePathId != topPath ||
            mapping.MaterializedInstancePathId != topPath)
            return [];

        List<FixedMappingRow> rows = new List<FixedMappingRow>(VisibleEdgeLimit + 1);
        foreach (FixedMappingRow? row in mapping.Rows)
        {
            token.ThrowIfCancellationRequested();
            if (row is null || row.PhysicalNodeId is not { Length: > 0 } physicalNode ||
                row.InstancePathId != topPath ||
                node.Id != $"hwir:{node.ModuleId}:{physicalNode}") continue;
            rows.Add(row);
            if (rows.Count > VisibleEdgeLimit) break;
        }
        return rows.AsReadOnly();
    }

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
        Facts facts = new Facts(selected, false, incident.ToArray());
        if (graph.Hierarchy is not { } hierarchy)
            return facts;

        Dictionary<string, StudioHierarchyInstance> byPath = new Dictionary<string, StudioHierarchyInstance>(StringComparer.Ordinal);
        foreach (StudioHierarchyInstance instance in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            if (!byPath.TryAdd(instance.InstancePathId, instance))
                return facts with { HierarchyStatus = "Hierarchy unavailable · duplicate occurrence path." };
        }
        HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioHierarchyInstance instance in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            bool matches = selected.Kind switch
            {
                StudioGraphNodeKind.Module => selected.Id == $"module:{instance.ModuleId}",
                StudioGraphNodeKind.Instance or StudioGraphNodeKind.IpBlock =>
                    instance.ParentInstancePathId is { } parent && byPath.TryGetValue(parent, out StudioHierarchyInstance? owner) &&
                    selected.Id == $"instance:{owner.ModuleId}:{instance.InstanceId}",
                _ => false
            };
            if (matches) paths.Add(instance.InstancePathId);
        }
        // Store references to the admitted, bounded hierarchy. Format only the
        // visible page on the UI thread.
        List<HierarchyRow> rows = new List<HierarchyRow>();
        foreach (StudioHierarchyInstance instance in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            if (!paths.Contains(instance.InstancePathId)) continue;
            rows.Add(new(instance, null, null));
        }
        // Only a published child port can cross this boundary. A reused module
        // has the same logical signal IDs but different parent signals per path.
        Dictionary<(string Path, string Port), StudioHierarchyPortBinding> boundPorts = new Dictionary<(string Path, string Port), StudioHierarchyPortBinding>();
        foreach (StudioHierarchyPortBinding binding in hierarchy.PortBindings)
        {
            token.ThrowIfCancellationRequested();
            if (hierarchy.Channels.Count != 0 && binding.Disposition == "Bound" &&
                !boundPorts.TryAdd((binding.InstancePathId, binding.PortId), binding))
                return facts with { HierarchyStatus = "Hierarchy unavailable · duplicate instance port." };
            bool parentSignal = byPath.TryGetValue(binding.ParentInstancePathId, out StudioHierarchyInstance? parent) &&
                parent.ModuleId == selected.ModuleId && binding.ParentSignalId == selected.Id &&
                selected.Kind is not (StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance or StudioGraphNodeKind.IpBlock);
            bool childPort = binding.Disposition == "Bound" &&
                selected.Kind is StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort &&
                byPath.TryGetValue(binding.InstancePathId, out StudioHierarchyInstance? child) && child.ModuleId == selected.ModuleId &&
                selected.Id == $"port:{child.ModuleId}:{binding.PortId}";
            if (!paths.Contains(binding.InstancePathId) && !parentSignal && !childPort &&
                !(selected.Kind == StudioGraphNodeKind.Module && paths.Contains(binding.ParentInstancePathId))) continue;
            rows.Add(new(null, binding, null));
        }
        foreach (StudioHierarchyChannel channel in hierarchy.Channels)
        {
            token.ThrowIfCancellationRequested();
            bool signal = byPath.TryGetValue(channel.InstancePathId, out StudioHierarchyInstance? owner) &&
                owner.ModuleId == selected.ModuleId &&
                (selected.Id == channel.LogicalNodeId || selected.Id == channel.ValidSignalId ||
                    selected.Id == channel.ReadySignalId);
            StudioHierarchyPortBinding? ControlBinding(string signalId)
            {
                if (owner is null || owner.IpBindingId is not null || owner.ParentInstancePathId is null) return null;
                string prefix = $"port:{owner.ModuleId}:";
                if (!signalId.StartsWith(prefix, StringComparison.Ordinal) ||
                    !boundPorts.TryGetValue((channel.InstancePathId, signalId[prefix.Length..]), out StudioHierarchyPortBinding? binding) ||
                    binding.ParentInstancePathId != owner.ParentInstancePathId) return null;
                return binding;
            }
            StudioHierarchyPortBinding? valid = ControlBinding(channel.ValidSignalId);
            StudioHierarchyPortBinding? ready = ControlBinding(channel.ReadySignalId);
            // Follow only the declared binding of this occurrence. Two instances
            // of the same child can have entirely different control signals.
            bool parentControl = owner?.ParentInstancePathId is { } parentPath &&
                byPath.TryGetValue(parentPath, out StudioHierarchyInstance? parent) &&
                parent.ModuleId == selected.ModuleId &&
                (valid?.ParentSignalId == selected.Id || ready?.ParentSignalId == selected.Id);
            if (!signal && !parentControl && !paths.Contains(channel.InstancePathId)) continue;
            rows.Add(new(null, null, channel)
            {
                ValidBinding = valid,
                ReadyBinding = ready,
                SelectedParentPath = parentControl ? owner!.ParentInstancePathId : null
            });
        }
        if (rows.Count == 0 && selected.Kind is not (StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance or
            StudioGraphNodeKind.IpBlock or StudioGraphNodeKind.Channel)) return facts;
        Dictionary<string, List<int>> index = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        void Include(string path, int ordinal)
        {
            if (!index.TryGetValue(path, out List<int>? positions)) index.Add(path, positions = []);
            positions.Add(ordinal);
        }
        for (int ordinal = 0; ordinal < rows.Count; ++ordinal)
        {
            token.ThrowIfCancellationRequested();
            HierarchyRow row = rows[ordinal];
            if (row.Instance is { } occurrence) Include(occurrence.InstancePathId, ordinal);
            if (row.Channel is { } channel)
            {
                Include(channel.InstancePathId, ordinal);
                if (row.SelectedParentPath is { } parentPath) Include(parentPath, ordinal);
            }
            if (row.Port is { } port)
            {
                Include(port.InstancePathId, ordinal);
                Include(port.ParentInstancePathId, ordinal);
            }
        }
        return facts with { HierarchyStatus = $"Scope {hierarchy.Scope} · top {hierarchy.TopInstancePathId}" +
            (selected.Kind == StudioGraphNodeKind.IpBlock ? " · external implementation contract unavailable" : "") +
            (rows.Count == 0 ? " · no published occurrence for this selection" : ""),
            HierarchyRows = rows.AsReadOnly(),
            OccurrenceRows = index.ToDictionary(pair => pair.Key,
                pair => (IReadOnlyList<int>)pair.Value.AsReadOnly(), StringComparer.Ordinal) };
    }
}
