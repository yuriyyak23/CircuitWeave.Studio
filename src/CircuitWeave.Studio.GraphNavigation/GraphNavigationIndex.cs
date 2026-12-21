using System.Collections.Immutable;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.GraphNavigation;

/// <summary>Immutable, display-only node projection. ModuleId is the producer's unmodified owner hint.</summary>
public readonly record struct GraphNavNode(
    string Id, string DisplayName, StudioGraphNodeKind Kind, string? ModuleId);

/// <summary>Edge kind and endpoints are copied verbatim; no clock/reset/data reinterpretation.</summary>
public readonly record struct GraphNavEdge(
    string Id, string FromId, string ToId, StudioGraphEdgeKind Kind, string? Label);

public enum GraphEndpoint { From, To }

public sealed record GraphPage<T>(ImmutableArray<T> Items, int Offset, int TotalCount)
{
    public bool HasMore => Offset + Items.Length < TotalCount;
}

/// <summary>
/// A bounded, deterministic graph index with CSR child and incident-edge adjacency.
/// Does not load, execute or infer anything from source, HWIR or provider metadata.
/// </summary>
public sealed class GraphNavigationIndex
{
    public const int MaximumNodes = 200_000;
    public const int MaximumEdges = 600_000;
    public const int MaximumPageSize = 512;
    public const int MaximumLabelLength = 4_096;
    private const int MaximumIdLength = 512;

    private readonly ImmutableArray<GraphNavNode> _nodes;
    private readonly ImmutableArray<GraphNavEdge> _edges;
    private readonly Dictionary<string, int> _nodeLookup;
    private readonly Dictionary<string, int> _edgeLookup;
    private readonly int[] _parents;
    private readonly int[] _roots;
    private readonly int[] _childOffsets;
    private readonly int[] _childIndices;
    private readonly int[] _incidentOffsets;
    private readonly int[] _incidentIndices;
    private readonly int[] _edgeFrom;
    private readonly int[] _edgeTo;

    public string SnapshotId { get; }
    public string TopModuleId { get; }
    public int NodeCount => _nodes.Length;
    public int EdgeCount => _edges.Length;
    public int RootCount => _roots.Length;

    /// <summary>Structural validation is not evidence authority; never return VerifiedEvidence.</summary>
    public StudioDocumentTrust EffectiveTrust { get; }

    private GraphNavigationIndex(
        string snapshotId, string topModuleId, StudioDocumentTrust effectiveTrust,
        ImmutableArray<GraphNavNode> nodes, ImmutableArray<GraphNavEdge> edges,
        Dictionary<string, int> nodeLookup, Dictionary<string, int> edgeLookup,
        int[] parents, int[] roots, int[] childOffsets, int[] childIndices,
        int[] incidentOffsets, int[] incidentIndices, int[] edgeFrom, int[] edgeTo)
    {
        SnapshotId = snapshotId;
        TopModuleId = topModuleId;
        EffectiveTrust = effectiveTrust;
        _nodes = nodes;
        _edges = edges;
        _nodeLookup = nodeLookup;
        _edgeLookup = edgeLookup;
        _parents = parents;
        _roots = roots;
        _childOffsets = childOffsets;
        _childIndices = childIndices;
        _incidentOffsets = incidentOffsets;
        _incidentIndices = incidentIndices;
        _edgeFrom = edgeFrom;
        _edgeTo = edgeTo;
    }

    public static GraphNavigationIndex Create(
        StudioGraphSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        if (snapshot.SchemaVersion != StudioContractVersions.Graph)
            throw new InvalidDataException("Unsupported graph schema; expected cwstudio.graph/v1.");
        CheckId(snapshot.SnapshotId, "SnapshotId");
        CheckId(snapshot.TopModuleId, "TopModuleId");
        if (!Enum.IsDefined(snapshot.Trust))
            throw new InvalidDataException("Undefined graph trust kind.");
        if (snapshot.Nodes is null || snapshot.Edges is null)
            throw new InvalidDataException("Nodes and edges are required.");
        // Check counts before enumerating untrusted collections (including 500k+ pressure inputs).
        if (snapshot.Nodes.Count > MaximumNodes || snapshot.Edges.Count > MaximumEdges)
            throw new InvalidDataException("Graph exceeds navigation node/edge capacity.");
        GraphNavNode[] nodes = new GraphNavNode[snapshot.Nodes.Count];
        for (var i = 0; i < nodes.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            StudioGraphNode source = snapshot.Nodes[i]
                ?? throw new InvalidDataException("Null graph node.");
            CheckId(source.Id, "Node ID");
            if (!Enum.IsDefined(source.Kind))
                throw new InvalidDataException("Undefined graph node kind: " + source.Id);
            CheckLabel(source.DisplayName, "Node display name");
            if (source.ModuleId is not null) CheckId(source.ModuleId, "ModuleId");
            nodes[i] = new(source.Id, source.DisplayName, source.Kind, source.ModuleId);
        }
        Array.Sort(nodes, static (a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, int> lookup = new Dictionary<string, int>(nodes.Length, StringComparer.Ordinal);
        for (var i = 0; i < nodes.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            if (!lookup.TryAdd(nodes[i].Id, i))
                throw new InvalidDataException("Duplicate graph node ID: " + nodes[i].Id);
        }
        if (!lookup.TryGetValue(snapshot.TopModuleId, out var top) ||
            nodes[top].Kind != StudioGraphNodeKind.Module)
            throw new InvalidDataException("TopModuleId must identify a module node.");

        GraphNavEdge[] edges = new GraphNavEdge[snapshot.Edges.Count];
        for (var i = 0; i < edges.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            StudioGraphEdge source = snapshot.Edges[i]
                ?? throw new InvalidDataException("Null graph edge.");
            CheckId(source.Id, "Edge ID");
            if (!Enum.IsDefined(source.Kind))
                throw new InvalidDataException("Undefined graph edge kind: " + source.Id);
            CheckId(source.FromId, "FromId");
            CheckId(source.ToId, "ToId");
            if (source.Label is not null) CheckLabel(source.Label, "Edge label");
            edges[i] = new(source.Id, source.FromId, source.ToId, source.Kind, source.Label);
        }
        Array.Sort(edges, static (a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, int> edgeLookup = new Dictionary<string, int>(edges.Length, StringComparer.Ordinal);
        var from = new int[edges.Length];
        var to = new int[edges.Length];
        for (var i = 0; i < edges.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            GraphNavEdge edge = edges[i];
            if (!edgeLookup.TryAdd(edge.Id, i))
                throw new InvalidDataException("Duplicate graph edge ID: " + edge.Id);
            if (!lookup.TryGetValue(edge.FromId, out from[i]) ||
                !lookup.TryGetValue(edge.ToId, out to[i]))
                throw new InvalidDataException("Graph edge has missing endpoint: " + edge.Id);
        }

        var parents = new int[nodes.Length];
        Array.Fill(parents, -1);
        for (var i = 0; i < nodes.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            if (nodes[i].ModuleId is not { } ownerHint) continue;
            var direct = lookup.TryGetValue(ownerHint, out var exact) ? exact : -1;
            var prefixed = lookup.TryGetValue("module:" + ownerHint, out var alias) ? alias : -1;
            if (direct >= 0 && prefixed >= 0 && direct != prefixed)
                throw new InvalidDataException("Ambiguous ModuleId: " + ownerHint);
            var owner = direct >= 0 ? direct : prefixed;
            if (owner < 0 || nodes[owner].Kind != StudioGraphNodeKind.Module)
                throw new InvalidDataException("Missing module owner: " + ownerHint);
            parents[i] = owner;
        }

        // Instantiates has two distinct directional uses in v1:
        // Module -> owned child (optional ownership hint), or
        // Instance -> Module (reference to a definition, never a tree child).
        // Never silently ignore an explicit ownership link that conflicts with ModuleId.
        for (var i = 0; i < edges.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            if (edges[i].Kind != StudioGraphEdgeKind.Instantiates) continue;
            GraphNavNode source = nodes[from[i]];
            GraphNavNode destination = nodes[to[i]];
            if (from[i] == to[i] || source.Kind is not
                (StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance))
                throw new InvalidDataException("Invalid instantiation source or self-reference: " + edges[i].Id);
            if (source.Kind == StudioGraphNodeKind.Instance)
            {
                // A versioned graph may use a typed IP block as an external definition.
                // It remains a cross-edge, not a module-cycle dependency or a tree owner.
                if (destination.Kind is not (StudioGraphNodeKind.Module or StudioGraphNodeKind.IpBlock))
                    throw new InvalidDataException("Instance reference must target a module or IP block: " + edges[i].Id);
                continue;
            }
            if (to[i] == top)
                throw new InvalidDataException("Top module cannot be an instantiated child.");
            if (parents[to[i]] >= 0 && parents[to[i]] != from[i])
                throw new InvalidDataException("Explicit instantiation conflicts with ModuleId ownership: " + edges[i].Id);
            parents[to[i]] = from[i];
        }
        if (parents[top] >= 0)
            throw new InvalidDataException("Top module cannot have a parent.");

        // Iterative parent-chain validation avoids recursion on adversarial deep graphs.
        var marks = new byte[nodes.Length];
        List<int> path = new List<int>();
        for (var i = 0; i < nodes.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            if (marks[i] != 0) continue;
            path.Clear();
            var cursor = i;
            while (cursor >= 0 && marks[cursor] == 0)
            {
                CheckCancellation(cancellationToken, path.Count);
                marks[cursor] = 1;
                path.Add(cursor);
                cursor = parents[cursor];
            }
            if (cursor >= 0 && marks[cursor] == 1)
                throw new InvalidDataException("Cyclic graph containment.");
            foreach (var index in path) marks[index] = 2;
        }

        // Reject recursive module instantiation references even though these references
        // are not expanded as tree children. This is a structural guard, not HWIR proof.
        List<int>?[] references = new List<int>?[nodes.Length];
        var indegrees = new int[nodes.Length];
        Dictionary<int, int> instanceTargets = new Dictionary<int, int>();
        for (var i = 0; i < edges.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            if (edges[i].Kind != StudioGraphEdgeKind.Instantiates ||
                nodes[from[i]].Kind != StudioGraphNodeKind.Instance ||
                nodes[to[i]].Kind != StudioGraphNodeKind.Module)
                continue;
            if (instanceTargets.TryGetValue(from[i], out var previousTarget))
            {
                if (previousTarget != to[i])
                    throw new InvalidDataException("Instance references multiple module definitions: " + nodes[from[i]].Id);
                continue; // Duplicate reference edges cannot manufacture a cycle.
            }
            instanceTargets.Add(from[i], to[i]);
            var moduleOwner = parents[from[i]];
            if (moduleOwner < 0 || nodes[moduleOwner].Kind != StudioGraphNodeKind.Module)
                throw new InvalidDataException("Instance reference lacks a module owner.");
            (references[moduleOwner] ??= new List<int>()).Add(to[i]);
            indegrees[to[i]]++;
        }
        Queue<int> queue = new Queue<int>();
        var moduleCount = 0;
        for (var i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].Kind != StudioGraphNodeKind.Module) continue;
            moduleCount++;
            if (indegrees[i] == 0) queue.Enqueue(i);
        }
        var visitedModules = 0;
        while (queue.Count > 0)
        {
            CheckCancellation(cancellationToken, visitedModules++);
            var current = queue.Dequeue();
            if (references[current] is not { } destinations) continue;
            foreach (var target in destinations)
                if (--indegrees[target] == 0) queue.Enqueue(target);
        }
        if (visitedModules != moduleCount)
            throw new InvalidDataException("Cyclic module instance references.");

        // CSR child index: exactly N slots for owners, sorted by stable node ID.
        var childOffsets = new int[nodes.Length + 1];
        List<int> roots = new List<int>();
        for (var i = 0; i < nodes.Length; i++)
        {
            if (parents[i] < 0) roots.Add(i);
            else childOffsets[parents[i] + 1]++;
        }
        for (var i = 1; i < childOffsets.Length; i++)
            childOffsets[i] += childOffsets[i - 1];
        var childCursor = (int[])childOffsets.Clone();
        var childIndices = new int[nodes.Length - roots.Count];
        for (var i = 0; i < nodes.Length; i++)
            if (parents[i] >= 0)
                childIndices[childCursor[parents[i]]++] = i;

        // Incident edges are also indexed (self-loops are returned once).
        var incidentOffsets = new int[nodes.Length + 1];
        for (var i = 0; i < edges.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            incidentOffsets[from[i] + 1]++;
            if (to[i] != from[i]) incidentOffsets[to[i] + 1]++;
        }
        for (var i = 1; i < incidentOffsets.Length; i++)
            incidentOffsets[i] += incidentOffsets[i - 1];
        var incidentIndices = new int[incidentOffsets[^1]];
        var incidentCursor = (int[])incidentOffsets.Clone();
        for (var i = 0; i < edges.Length; i++)
        {
            CheckCancellation(cancellationToken, i);
            incidentIndices[incidentCursor[from[i]]++] = i;
            if (to[i] != from[i]) incidentIndices[incidentCursor[to[i]]++] = i;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new GraphNavigationIndex(
            snapshot.SnapshotId, snapshot.TopModuleId,
            snapshot.Trust == StudioDocumentTrust.Untrusted
                ? StudioDocumentTrust.Untrusted : StudioDocumentTrust.StructuralOnly,
            ImmutableArray.CreateRange(nodes), ImmutableArray.CreateRange(edges),
            lookup, edgeLookup, parents, roots.ToArray(), childOffsets, childIndices,
            incidentOffsets, incidentIndices, from, to);
    }

    public bool TryGetNode(string? nodeId, out GraphNavNode node)
    {
        if (nodeId is not null && _nodeLookup.TryGetValue(nodeId, out var index))
        {
            node = _nodes[index];
            return true;
        }
        node = default;
        return false;
    }

    public GraphNavNode GetNode(string nodeId) => _nodes[RequireNode(nodeId)];

    public bool TryGetEdge(string? edgeId, out GraphNavEdge edge)
    {
        if (edgeId is not null && _edgeLookup.TryGetValue(edgeId, out var index))
        {
            edge = _edges[index];
            return true;
        }
        edge = default;
        return false;
    }

    public GraphNavNode ResolveEndpoint(string edgeId, GraphEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(edgeId);
        if (!_edgeLookup.TryGetValue(edgeId, out var index))
            throw new KeyNotFoundException("Unknown edge ID: " + edgeId);
        return _nodes[endpoint switch
        {
            GraphEndpoint.From => _edgeFrom[index],
            GraphEndpoint.To => _edgeTo[index],
            _ => throw new ArgumentOutOfRangeException(nameof(endpoint))
        }];
    }

    public string? GetParentId(string nodeId)
    {
        var parent = _parents[RequireNode(nodeId)];
        return parent < 0 ? null : _nodes[parent].Id;
    }

    /// <summary>Breadcrumbs from tree root to the exact selected node ID.</summary>
    public ImmutableArray<string> GetPath(string nodeId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<string> chain = new List<string>();
        for (var index = RequireNode(nodeId); index >= 0; index = _parents[index])
        {
            CheckCancellation(cancellationToken, chain.Count);
            chain.Add(_nodes[index].Id);
        }
        chain.Reverse();
        return ImmutableArray.CreateRange(chain);
    }

    public GraphPage<GraphNavNode> GetRoots(
        int offset = 0, int take = 100, CancellationToken cancellationToken = default) =>
        PageNodes(_roots, 0, _roots.Length, offset, take, cancellationToken);

    public GraphPage<GraphNavNode> GetChildren(
        string parentId, int offset = 0, int take = 100,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parent = RequireNode(parentId);
        return PageNodes(_childIndices, _childOffsets[parent],
            _childOffsets[parent + 1] - _childOffsets[parent], offset, take, cancellationToken);
    }

    /// <summary>Indexed incident-edge navigation with an optional exact edge-kind filter.</summary>
    public GraphPage<GraphNavEdge> GetIncidentEdges(
        string nodeId, int offset = 0, int take = 100,
        StudioGraphEdgeKind? kind = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var node = RequireNode(nodeId);
        CheckPage(offset, take);
        if (kind is { } filterKind && !Enum.IsDefined(filterKind))
            throw new ArgumentOutOfRangeException(nameof(kind));
        var start = _incidentOffsets[node];
        var length = _incidentOffsets[node + 1] - start;
        if (kind is null)
        {
            var count = Math.Min(take, Math.Max(0, length - offset));
            ImmutableArray<GraphNavEdge>.Builder result = ImmutableArray.CreateBuilder<GraphNavEdge>(count);
            for (var i = 0; i < count; i++)
            {
                CheckCancellation(cancellationToken, i);
                result.Add(_edges[_incidentIndices[start + offset + i]]);
            }
            return new(result.MoveToImmutable(), offset, length);
        }
        return FilterEdges(start, length, offset, take,
            edgeIndex => _edges[edgeIndex].Kind == kind, cancellationToken);
    }

    /// <summary>
    /// Cross edges exclude a direct parent->child Instantiates ownership link.
    /// Original edge categories and identifiers remain unchanged.
    /// </summary>
    public GraphPage<GraphNavEdge> GetCrossEdges(
        string nodeId, int offset = 0, int take = 100,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var node = RequireNode(nodeId);
        CheckPage(offset, take);
        return FilterEdges(_incidentOffsets[node],
            _incidentOffsets[node + 1] - _incidentOffsets[node],
            offset, take, edgeIndex =>
                _edges[edgeIndex].Kind != StudioGraphEdgeKind.Instantiates ||
                _parents[_edgeTo[edgeIndex]] != _edgeFrom[edgeIndex],
            cancellationToken);
    }

    private GraphPage<GraphNavEdge> FilterEdges(
        int start, int length, int offset, int take, Func<int, bool> accept,
        CancellationToken cancellationToken)
    {
        ImmutableArray<GraphNavEdge>.Builder result = ImmutableArray.CreateBuilder<GraphNavEdge>();
        var total = 0;
        for (var i = 0; i < length; i++)
        {
            CheckCancellation(cancellationToken, i);
            var edgeIndex = _incidentIndices[start + i];
            if (!accept(edgeIndex)) continue;
            if (total >= offset && result.Count < take) result.Add(_edges[edgeIndex]);
            total++;
        }
        return new(result.ToImmutable(), offset, total);
    }

    private GraphPage<GraphNavNode> PageNodes(
        int[] indexes, int start, int length, int offset, int take,
        CancellationToken cancellationToken)
    {
        CheckPage(offset, take);
        cancellationToken.ThrowIfCancellationRequested();
        var count = Math.Min(take, Math.Max(0, length - offset));
        ImmutableArray<GraphNavNode>.Builder builder = ImmutableArray.CreateBuilder<GraphNavNode>(count);
        for (var i = 0; i < count; i++)
        {
            CheckCancellation(cancellationToken, i);
            builder.Add(_nodes[indexes[start + offset + i]]);
        }
        return new(builder.MoveToImmutable(), offset, length);
    }

    internal int RootAt(int position) => _roots[position];
    internal int ChildAt(int parent, int position) => _childIndices[_childOffsets[parent] + position];
    internal int ChildCountAt(int parent) => _childOffsets[parent + 1] - _childOffsets[parent];
    internal GraphNavNode NodeAt(int index) => _nodes[index];

    private int RequireNode(string nodeId)
    {
        ArgumentNullException.ThrowIfNull(nodeId);
        return _nodeLookup.TryGetValue(nodeId, out var index) ? index
            : throw new KeyNotFoundException("Unknown graph node ID: " + nodeId);
    }

    private static void CheckId(string? id, string field)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > MaximumIdLength ||
            id.Any(c => char.IsControl(c) || c == '\uFFFD'))
            throw new InvalidDataException(field + " must be 1..512 nonblank, non-control characters.");
    }

    private static void CheckLabel(string? label, string field)
    {
        if (label is null || label.Length > MaximumLabelLength)
            throw new InvalidDataException(field + " exceeds the 4096-character limit.");
    }

    internal static void CheckPage(int offset, int take)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        if (take < 1 || take > MaximumPageSize) throw new ArgumentOutOfRangeException(nameof(take));
    }

    internal static void CheckCancellation(CancellationToken cancellationToken, int index)
    {
        if ((index & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
    }
}
