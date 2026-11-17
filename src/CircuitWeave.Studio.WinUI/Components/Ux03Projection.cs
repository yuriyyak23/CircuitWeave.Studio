using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>UI identity; never persisted to published artifacts. Revision is the accepted Workbench revision.</summary>
internal sealed record Ux03Selection(long Revision, string Kind, string Id);

internal sealed record Ux03Row(StudioGraphNode Node, int Depth, int Children, bool SearchMatch);
internal sealed record Ux03JsonProperty(string Key, string Value);

/// <summary>
/// Immutable, bounded navigation projection constructed from an accepted graph off the UI dispatcher.
/// ModuleId is the *only* parent relation used; names and targetModule properties never infer hierarchy.
/// Duplicated IDs are excluded from addressable nodes and reported as ambiguous.
/// </summary>
internal sealed class Ux03Projection
{
    private readonly Dictionary<string, StudioGraphNode> _nodes;
    private readonly Dictionary<string, string> _parents;
    private readonly Dictionary<string, StudioGraphNode[]> _children;
    private readonly StudioGraphNode[] _roots;
    private readonly StudioGraphNode[] _ordered;
    private readonly Dictionary<string, StudioGraphEdge[]> _structuralEdges;
    private readonly Dictionary<string, StudioImportedSourceMapping> _canonicalOrigins;
    private readonly Dictionary<string, int> _publishedSourceCounts;
    private readonly StudioWorkspaceSession? _acceptedWorkspace;

    private Ux03Projection(StudioGraphSnapshot graph, Dictionary<string, StudioGraphNode> nodes,
        Dictionary<string, string> parents, Dictionary<string, StudioGraphNode[]> children,
        StudioGraphNode[] roots, int duplicates, StudioWorkspaceSession? workspace)
    {
        Graph = graph;
        _acceptedWorkspace = workspace;
        _structuralEdges = graph.Edges
            .Where(e => nodes.ContainsKey(e.FromId) && nodes.ContainsKey(e.ToId))
            .SelectMany(e => e.FromId == e.ToId
                ? new[] { new KeyValuePair<string, StudioGraphEdge>(e.FromId, e) }
                : new[] {
                    new KeyValuePair<string, StudioGraphEdge>(e.FromId, e),
                    new KeyValuePair<string, StudioGraphEdge>(e.ToId, e)
                })
            .GroupBy(e => e.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Value).Take(256).ToArray(),
                StringComparer.Ordinal);
        _canonicalOrigins = new Dictionary<string, StudioImportedSourceMapping>(StringComparer.Ordinal);
        _publishedSourceCounts = workspace?.SourceMap?.Mappings
            .GroupBy(m => m.GraphNodeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => Math.Min(2, g.Count()), StringComparer.Ordinal)
            ?? new Dictionary<string, int>(StringComparer.Ordinal);
        // The loader already validated every source-map identity against canonical origins
        // when CanonicalHwirDigestMatched is true. Never reinterpret the per-origin digest
        // as the graph's unrelated aggregate SourceDigest.
        if (workspace?.SchedulerCallProvenance?.CanonicalHwirDigestMatched == true &&
            workspace.SourceMap is { } sourceMap &&
            string.Equals(sourceMap.SnapshotId, workspace.Project.ProjectId, StringComparison.Ordinal))
        {
            foreach (IGrouping<string, StudioImportedSourceMapping> group in sourceMap.Mappings.GroupBy(m => m.GraphNodeId, StringComparer.Ordinal))
                if (group.Count() == 1 && nodes.ContainsKey(group.Key) &&
                    !string.IsNullOrWhiteSpace(group.First().SourceIdentityDigest))
                    _canonicalOrigins.Add(group.Key, group.Single());
        }
        _nodes = nodes;
        _parents = parents;
        _children = children;
        _roots = roots;
        _ordered = nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
        AmbiguousNodeIds = duplicates;
    }

    internal StudioGraphSnapshot Graph { get; }
    internal bool BelongsTo(StudioWorkspaceSession? workspace) =>
        workspace is not null && ReferenceEquals(_acceptedWorkspace, workspace) &&
        ReferenceEquals(Graph, workspace.Graph);
    internal int AmbiguousNodeIds { get; }
    internal int AddressableCount => _nodes.Count;
    internal IEnumerable<StudioGraphNode> Nodes => _nodes.Values;
    internal bool Contains(string? id) => id is not null && _nodes.ContainsKey(id);
    internal StudioGraphNode? Get(string? id) =>
        id is not null && _nodes.TryGetValue(id, out StudioGraphNode? node) ? node : null;
    internal int ChildCount(string id) => _children.TryGetValue(id, out StudioGraphNode[]? children) ? children.Length : 0;
    internal string? Parent(string id) => _parents.GetValueOrDefault(id);
    internal string? Top => Get(Graph.TopModuleId) is { Kind: StudioGraphNodeKind.Module }
        ? Graph.TopModuleId : null;

    internal static Ux03Projection Build(StudioWorkspaceSession workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        return BuildCore(workspace.Graph, workspace);
    }

    // Graph-only fixtures contain no loader-accepted canonical mapping evidence.
    internal static Ux03Projection Build(StudioGraphSnapshot graph) => BuildCore(graph, null);

    private static Ux03Projection BuildCore(StudioGraphSnapshot graph, StudioWorkspaceSession? workspace)
    {
        ArgumentNullException.ThrowIfNull(graph);
        IGrouping<string, StudioGraphNode>[] groups = graph.Nodes.GroupBy(n => n.Id, StringComparer.Ordinal).ToArray();
        Dictionary<string, StudioGraphNode> nodes = groups.Where(g => g.Key is { Length: > 0 } && g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
        Dictionary<string, string> parent = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (StudioGraphNode? node in nodes.Values)
        {
            // A declared ModuleId points to a unique, actually present module; no heuristic links.
            if (node.ModuleId is not { Length: > 0 } candidate) continue;
            // HwirGraphImport publishes module IDs as "module:<raw id>" while
            // child.ModuleId stores the raw producer id. This is an explicit
            // importer contract, NOT a name, prefix-search, or casefold guess.
            string canonical = candidate.StartsWith("module:", StringComparison.Ordinal)
                ? candidate : "module:" + candidate;
            string resolved = nodes.ContainsKey(candidate) ? candidate : canonical;
            if (resolved != node.Id && nodes.TryGetValue(resolved, out StudioGraphNode? container) &&
                container.Kind == StudioGraphNodeKind.Module)
                parent.Add(node.Id, resolved);
        }
        // Corrupt parent cycles have no canonical ancestry. Break their links, not invent a root.
        foreach (string? id in parent.Keys.ToArray())
        {
            HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal) { id };
            string current = id;
            while (parent.TryGetValue(current, out string? next))
            {
                if (!visited.Add(next))
                {
                    parent.Remove(id);
                    break;
                }
                current = next;
            }
        }
        Dictionary<string, StudioGraphNode[]> children = parent.GroupBy(p => p.Value, StringComparer.Ordinal).ToDictionary(
            g => g.Key,
            g => g.Select(p => nodes[p.Key]).OrderBy(n => n.DisplayName, StringComparer.Ordinal)
                .ThenBy(n => n.Id, StringComparer.Ordinal).ToArray(),
            StringComparer.Ordinal);
        StudioGraphNode[] roots = nodes.Values.Where(n => !parent.ContainsKey(n.Id))
            .OrderBy(n => n.Id == graph.TopModuleId ? 0 : 1)
            .ThenBy(n => n.DisplayName, StringComparer.Ordinal)
            .ThenBy(n => n.Id, StringComparer.Ordinal).ToArray();
        return new(graph, nodes, parent, children, roots, groups.Count(g => g.Count() != 1), workspace);
    }

    /// <summary>Materialize only expanded paths; never produce more than maxRows UI row descriptors.</summary>
    internal IReadOnlyList<Ux03Row> Visible(IReadOnlySet<string> expanded, string? search,
        string? kind, int maxRows = 4096)
    {
        if (maxRows < 1) throw new ArgumentOutOfRangeException(nameof(maxRows));
        bool TypeMatch(StudioGraphNode n) => kind is null || kind == "All" ||
            (kind == "Port" && n.Kind is StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort) ||
            (kind == "State" && n.Kind is StudioGraphNodeKind.Channel or StudioGraphNodeKind.ClockDomain or StudioGraphNodeKind.IpBlock) ||
            string.Equals(n.Kind.ToString(), kind, StringComparison.Ordinal);
        bool TextMatch(StudioGraphNode n) => string.IsNullOrWhiteSpace(search) ||
            n.Id.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            n.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase);
        List<Ux03Row> rows = new List<Ux03Row>(Math.Min(maxRows, 256));
        if (!string.IsNullOrWhiteSpace(search) || kind is not (null or "All"))
        {
            // Reveal exact ID first; a substring query must not hide it behind the 4096 cap.
            if (search is { Length: > 0 } && _nodes.TryGetValue(search, out StudioGraphNode? exact) && TypeMatch(exact))
                rows.Add(new(exact, 0, ChildCount(exact.Id), true));
            // Search is an explicit result view, not a guessed new tree topology.
            foreach (StudioGraphNode n in _ordered)
            {
                if (n.Id != search && TypeMatch(n) && TextMatch(n))
                    rows.Add(new(n, 0, ChildCount(n.Id), true));
                if (rows.Count == maxRows) break;
            }
            return rows;
        }

        Stack<(StudioGraphNode Node, int Depth)> stack = new Stack<(StudioGraphNode Node, int Depth)>();
        for (int i = _roots.Length - 1; i >= 0; i--) stack.Push((_roots[i], 0));
        HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
        while (stack.Count > 0 && rows.Count < maxRows)
        {
            (StudioGraphNode? node, int depth) = stack.Pop();
            if (!visited.Add(node.Id)) continue;
            int count = ChildCount(node.Id);
            rows.Add(new(node, depth, count, false));
            if (expanded.Contains(node.Id) && depth < 32 && _children.TryGetValue(node.Id, out StudioGraphNode[]? children))
                for (int i = children.Length - 1; i >= 0; i--) stack.Push((children[i], depth + 1));
        }
        return rows;
    }

    internal IReadOnlyList<string> Ancestors(string id)
    {
        List<string> result = new List<string>();
        HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal) { id };
        while (_parents.TryGetValue(id, out string? parent) && visited.Add(parent))
        {
            result.Add(parent);
            id = parent;
        }
        result.Reverse();
        return result;
    }

    internal IReadOnlyList<StudioGraphEdge> StructuralEdges(string id) =>
        _structuralEdges.TryGetValue(id, out StudioGraphEdge[]? edges) ? edges : Array.Empty<StudioGraphEdge>();

    /// <summary>
    /// A canonical-source association is allowed only for the very same accepted loader
    /// session and graph. The loader must have checked each map origin against the
    /// digest-matched canonical HWIR origin table. This is still not functional proof.
    /// </summary>
    internal StudioImportedSourceMapping? ExactSource(StudioWorkspaceSession workspace, string id)
    {
        if (!ReferenceEquals(_acceptedWorkspace, workspace) ||
            !ReferenceEquals(Graph, workspace.Graph) ||
            !Contains(id))
            return null;
        return _canonicalOrigins.GetValueOrDefault(id);
    }

    internal string MappingStatus(StudioWorkspaceSession workspace, string id)
    {
        if (!Contains(id)) return "UNAVAILABLE: missing or ambiguous graph identity";
        if (!ReferenceEquals(_acceptedWorkspace, workspace))
            return "STALE: another accepted workspace revision";
        if (workspace.SourceMap is not { } map)
            return "UNMAPPED: no source-map artifact";
        if (map.SnapshotId != workspace.Project.ProjectId)
            return "STALE: source-map project identity mismatch";
        int count = _publishedSourceCounts.GetValueOrDefault(id);
        if (count > 1) return "AMBIGUOUS: multiple source mappings";
        if (count == 0) return "UNMAPPED: no published source relation";
        return ExactSource(workspace, id) is null
            ? "BLOCKED: producer mapping has no canonical origin validation"
            : "EXACT CANONICAL ORIGIN · producer association · STRUCTURAL ONLY / NOT VERIFIED";
    }

    internal static string JsonProperties(StudioGraphNode node, int limit = 8192)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (limit < 256) throw new ArgumentOutOfRangeException(nameof(limit));
        // A capped UI-derived JSON document, *not* a copy of published JSON bytes.
        // Represent each entry independently: shortening two long source keys must
        // never silently merge distinct imported values into one dictionary key.
        IReadOnlyDictionary<string, string>? properties = node.Properties;
        List<Ux03JsonProperty> fields = (properties ?? new Dictionary<string, string>())
            .Take(16)
            .Select(p => new Ux03JsonProperty(
                WorkbenchPreview.Text(p.Key, 96), WorkbenchPreview.Text(p.Value, 256)))
            .ToList();
        bool truncatedField = properties?.Take(16)
            .Any(p => p.Key.Length > 96 || p.Value.Length > 256) == true;
        string Serialize() => JsonSerializer.Serialize(new
        {
            View = "UI-derived property projection; NOT published JSON or hardware evidence",
            SourceProperties = properties?.Count,
            ShownProperties = fields.Count,
            Truncated = truncatedField || properties is { Count: > 16 } ||
                        (properties is not null && fields.Count < properties.Count),
            Fields = fields
        }, new JsonSerializerOptions { WriteIndented = true });
        string text = Serialize();
        while (text.Length > limit && fields.Count > 0)
        {
            fields.RemoveAt(fields.Count - 1);
            text = Serialize();
        }
        return text.Length <= limit ? text : "{\"View\":\"UI-derived; size limit exceeded\",\"Truncated\":true}";
    }
}

