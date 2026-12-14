using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Graph;

/// <summary>
/// Read-only, deterministic UI coordinates over *published* HWIR graph data.
/// Never infer connectivity from names, geometry, module membership or labels.
/// This file is also linked into the WinUI-local, platform-neutral UX04 smoke project.
/// </summary>
internal static class HwirGraphProjection
{
    public const int MaxVisibleNodes = 56;
    public const int MaxVisibleEdges = 96;
    public const int MaxIssuePreview = 80;
    public const int MaxFocusVisits = 4096;

    internal enum GroupBy { Module, Kind, Instance }
    internal enum FocusDirection { Both, Incoming, Outgoing }

    internal sealed record Issue(int Ordinal, string EdgeId, string FromId, string ToId, string Reason);
    // Search returns exact published IDs, never an unqualified name-based
    // relationship or an ambiguous duplicated identity.
    internal sealed record SearchHit(
        StudioGraphNode? Node, int Position, int Count, bool Wrapped, bool ExactId);

    internal sealed record PlacedNode(StudioGraphNode Node, string Group, double X, double Y);
    // Presentation metadata only: no wire-schema, admission or proof meaning.
    internal enum LayoutEdgeRole
    {
        Unclassified, Structural, SignalDependency, RegisterInput, VisibleCycle,
        Clock, Reset, Protocol, Unknown, OutsideRankGraph
    }

    internal sealed record PlacedEdge(StudioGraphEdge Edge, PlacedNode From, PlacedNode To)
    {
        public LayoutEdgeRole Role { get; init; }
    }

    internal static string DescribeRole(LayoutEdgeRole role) => role switch
    {
        LayoutEdgeRole.Structural => "Structural",
        LayoutEdgeRole.SignalDependency => "Signal dependency",
        LayoutEdgeRole.RegisterInput => "Register input (state boundary)",
        LayoutEdgeRole.VisibleCycle => "Visible rank-cycle edge",
        LayoutEdgeRole.Clock => "Clock",
        LayoutEdgeRole.Reset => "Reset",
        LayoutEdgeRole.Protocol => "Protocol",
        LayoutEdgeRole.Unknown => "Unknown",
        LayoutEdgeRole.OutsideRankGraph => "Outside signal rank graph",
        _ => "Not arranged"
    };

    internal static string EdgeMarker(LayoutEdgeRole role) => role switch
    {
        LayoutEdgeRole.RegisterInput => "R",
        LayoutEdgeRole.VisibleCycle => "C",
        _ => "›"
    };
    internal sealed record Slice(
        IReadOnlyList<PlacedNode> Nodes, IReadOnlyList<PlacedEdge> Edges,
        int MatchedNodes, int MatchedEdges, bool Truncated, bool FocusTruncated)
    {
        // New paging metadata is a non-positional member: keep the legacy
        // six-value constructor and Deconstruct contract source-compatible.
        public int WindowStart { get; init; }
    }

    internal sealed class Index
    {
        private readonly StudioGraphNode[] _uniqueNodes;
        private readonly Dictionary<string, StudioGraphNode> _byId;
        private readonly Dictionary<string, List<StudioGraphEdge>> _incident;
        private readonly StudioGraphEdge[] _validEdges;
        private readonly Issue[] _issues;
        private readonly Dictionary<GroupBy, (string Group, int Count)[]> _outlines;
        private readonly Dictionary<GroupBy, StudioGraphNode[]> _orderedNodes;

        public string SnapshotId { get; }
        public int PublishedNodeCount { get; }
        public int PublishedEdgeCount { get; }
        public int IssueCount { get; }
        public int ValidEdgeCount => _validEdges.Length;
        public IReadOnlyList<Issue> Issues => _issues;

        private Index(StudioGraphSnapshot graph, StudioGraphNode[] nodes,
            Dictionary<string, StudioGraphNode> byId,
            Dictionary<string, List<StudioGraphEdge>> incident,
            StudioGraphEdge[] validEdges, Issue[] issues, int issueCount,
            CancellationToken cancellationToken)
        {
            SnapshotId = graph.SnapshotId;
            PublishedNodeCount = graph.Nodes.Count;
            PublishedEdgeCount = graph.Edges.Count;
            _uniqueNodes = nodes;
            _byId = byId;
            _incident = incident;
            _validEdges = validEdges;
            _issues = issues;
            IssueCount = issueCount;
            _outlines = new();
            _orderedNodes = new();
            foreach (GroupBy mode in Enum.GetValues<GroupBy>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Created once outside Render during background index admission.
                _orderedNodes[mode] = _uniqueNodes.OrderBy(n => Group(n, mode), StringComparer.Ordinal)
                    .ThenBy(n => n.Id, StringComparer.Ordinal).ToArray();
                _outlines[mode] = _orderedNodes[mode].GroupBy(n => Group(n, mode), StringComparer.Ordinal)
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => (group.Key, group.Count())).ToArray();
            }
        }

        public static Index Create(StudioGraphSnapshot graph, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(graph);
            cancellationToken.ThrowIfCancellationRequested();
            // The importer normally admits typed snapshots. A corrupted or
            // programmatically constructed one must fail before legacy fallback
            // or rendering can use it as if its identity were established.
            if (string.IsNullOrWhiteSpace(graph.SnapshotId) ||
                graph.Nodes is null || graph.Edges is null)
                throw new ArgumentException("HWIR snapshot identity or node/edge collections are missing.", nameof(graph));
            // Duplicate IDs are ambiguous: neither endpoint may be drawn as a resolved wire.
            Dictionary<string, int> nodeMultiplicity = new(StringComparer.Ordinal);
            foreach (StudioGraphNode node in graph.Nodes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (node is null || node.DisplayName is null || !Enum.IsDefined(node.Kind))
                    throw new ArgumentException("Null node, unknown kind or missing display name in HWIR graph.", nameof(graph));
                if (!string.IsNullOrWhiteSpace(node.Id))
                    nodeMultiplicity[node.Id] = nodeMultiplicity.GetValueOrDefault(node.Id) + 1;
            }

            StudioGraphNode[] nodes = graph.Nodes
                .Where(n => !string.IsNullOrWhiteSpace(n.Id) && nodeMultiplicity[n.Id] == 1)
                .OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
            Dictionary<string, StudioGraphNode> byId =
                nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);

            Dictionary<string, int> edgeMultiplicity = new(StringComparer.Ordinal);
            foreach (StudioGraphEdge edge in graph.Edges)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (edge is null || !Enum.IsDefined(edge.Kind))
                    throw new ArgumentException("Null edge or unknown edge kind in HWIR graph.", nameof(graph));
                if (!string.IsNullOrWhiteSpace(edge.Id))
                    edgeMultiplicity[edge.Id] = edgeMultiplicity.GetValueOrDefault(edge.Id) + 1;
            }

            List<StudioGraphEdge> valid = new();
            List<Issue> issuePreview = new();
            int issueCount = 0;
            void AddIssue(StudioGraphEdge e, string reason)
            {
                issueCount++;
                if (issuePreview.Count < MaxIssuePreview)
                    issuePreview.Add(new Issue(issueCount, e.Id, e.FromId, e.ToId, reason));
            }

            foreach (StudioGraphEdge edge in graph.Edges)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(edge.Id) || edgeMultiplicity[edge.Id] != 1)
                    AddIssue(edge, "Ambiguous or empty edge identity");
                else if (string.IsNullOrWhiteSpace(edge.FromId) ||
                         string.IsNullOrWhiteSpace(edge.ToId))
                    AddIssue(edge, "Missing endpoint identity");
                else if (nodeMultiplicity.GetValueOrDefault(edge.FromId) > 1 ||
                         nodeMultiplicity.GetValueOrDefault(edge.ToId) > 1)
                    AddIssue(edge, "Ambiguous endpoint: duplicate node identity");
                else if (!byId.ContainsKey(edge.FromId) || !byId.ContainsKey(edge.ToId))
                    AddIssue(edge, "Unresolved endpoint: not in published node set");
                else
                    valid.Add(edge);
            }

            StudioGraphEdge[] validEdges = valid.OrderBy(e => e.Id, StringComparer.Ordinal).ToArray();
            Dictionary<string, List<StudioGraphEdge>> incident = new(StringComparer.Ordinal);
            foreach (StudioGraphEdge edge in validEdges)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!incident.TryGetValue(edge.FromId, out List<StudioGraphEdge>? from))
                    incident[edge.FromId] = from = new List<StudioGraphEdge>();
                from.Add(edge);
                if (edge.ToId != edge.FromId)
                {
                    if (!incident.TryGetValue(edge.ToId, out List<StudioGraphEdge>? to))
                        incident[edge.ToId] = to = new List<StudioGraphEdge>();
                    to.Add(edge);
                }
            }

            return new Index(graph, nodes, byId, incident, validEdges,
                issuePreview.OrderBy(x => x.EdgeId, StringComparer.Ordinal).ThenBy(x => x.Ordinal).ToArray(),
                issueCount, cancellationToken);
        }

        public StudioGraphNode? Find(string? id) =>
            id is not null && _byId.TryGetValue(id, out StudioGraphNode? node) ? node : null;

        public StudioGraphNode? Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;
            string text = query.Trim();
            return _uniqueNodes.FirstOrDefault(n => string.Equals(n.Id, text, StringComparison.Ordinal)) ??
                _uniqueNodes.FirstOrDefault(n => n.Id.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                    n.DisplayName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                    n.Kind.ToString().Contains(text, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Bounded-memory, cancellable navigation across the already admitted
        /// unique-ID index. Exact case-sensitive ID wins. Partial ID, display
        /// name and node kind matches are browsed in stable ordinal ID order.
        /// A duplicate published ID is never searchable because Index.Create
        /// quarantined it before building _uniqueNodes.
        /// </summary>
        public SearchHit FindMatch(string? query, string? afterId = null,
            bool reverse = false, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(query))
                return new(null, 0, 0, false, false);

            string needle = query.Trim();
            if (_byId.TryGetValue(needle, out StudioGraphNode? exact))
                return new(exact, 1, 1, false, true);

            StudioGraphNode? first = null, last = null, following = null;
            int count = 0, followingPosition = 0;
            int scanned = 0;
            foreach (StudioGraphNode node in _uniqueNodes)
            {
                if ((scanned++ & 255) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                if (!node.Id.Contains(needle, StringComparison.OrdinalIgnoreCase) &&
                    !node.DisplayName.Contains(needle, StringComparison.OrdinalIgnoreCase) &&
                    !node.Kind.ToString().Contains(needle, StringComparison.OrdinalIgnoreCase))
                    continue;
                count++;
                first ??= node;
                last = node;
                if (afterId is null)
                {
                    // Find begins at the first match, Previous begins at last.
                    if (!reverse && following is null)
                    {
                        following = node;
                        followingPosition = count;
                    }
                    else if (reverse)
                    {
                        following = node;
                        followingPosition = count;
                    }
                }
                else
                {
                    int order = string.CompareOrdinal(node.Id, afterId);
                    if ((!reverse && order > 0 && following is null) ||
                        (reverse && order < 0))
                    {
                        following = node;
                        followingPosition = count;
                    }
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (count == 0) return new(null, 0, 0, false, false);
            if (following is not null)
                return new(following, followingPosition, count, false, false);
            // Wrap is explicit; never manufacture a matching node.
            return reverse
                ? new(last, count, count, afterId is not null, false)
                : new(first, 1, count, afterId is not null, false);
        }

        public (int Incoming, int Outgoing) Fan(string? id)
        {
            if (id is null || !_incident.TryGetValue(id, out List<StudioGraphEdge>? edges)) return (0, 0);
            return (edges.Count(e => e.ToId == id), edges.Count(e => e.FromId == id));
        }

        public static string Group(StudioGraphNode n, GroupBy groupBy) => groupBy switch
        {
            GroupBy.Kind => n.Kind.ToString(),
            GroupBy.Module => string.IsNullOrWhiteSpace(n.ModuleId)
                ? (n.Kind == StudioGraphNodeKind.Module ? n.Id : "(unscoped module)")
                : n.ModuleId,
            // There is no parent InstanceId in StudioGraphNode: do NOT infer one
            // from a module/name match. Group real instances individually; others unknown.
            GroupBy.Instance => n.Kind == StudioGraphNodeKind.Instance
                ? n.Id : "(no published parent instance)",
            _ => "(unscoped)"
        };

        public Slice Project(string? selectedId, string? query, GroupBy groupBy,
            IReadOnlySet<string> collapsed, int depth, bool focus,
            bool selectedEdgesOnly, string? groupFilter = null,
            FocusDirection direction = FocusDirection.Both,
            Func<StudioGraphNode, bool>? nodeFilter = null,
            StudioGraphEdgeKind? edgeKindFilter = null,
            CancellationToken cancellationToken = default, int windowOffset = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HashSet<string>? reachable = null;
            bool focusTruncated = false;
            if (focus)
            {
                reachable = new HashSet<string>(StringComparer.Ordinal);
                if (selectedId is not null && _byId.ContainsKey(selectedId))
                {
                    Queue<(string Id, int Depth)> queue = new();
                    queue.Enqueue((selectedId, 0));
                    reachable.Add(selectedId);
                    while (queue.Count > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        (string? id, int level) = queue.Dequeue();
                        if (level >= Math.Clamp(depth, 0, 3) ||
                            !_incident.TryGetValue(id, out List<StudioGraphEdge>? edges)) continue;
                        foreach (StudioGraphEdge e in edges)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (direction == FocusDirection.Incoming && e.ToId != id) continue;
                            if (direction == FocusDirection.Outgoing && e.FromId != id) continue;
                            string next = e.FromId == id ? e.ToId : e.FromId;
                            if (reachable.Contains(next)) continue;
                            if (reachable.Count >= MaxFocusVisits)
                            {
                                focusTruncated = true;
                                break;
                            }
                            reachable.Add(next);
                            queue.Enqueue((next, level + 1));
                        }
                        if (focusTruncated) break;
                    }
                }
            }

            // Check cancellation on candidates, not only matches: a narrow or
            // empty filter may otherwise traverse the admitted graph unchecked.
            IEnumerable<StudioGraphNode> filtered = _orderedNodes[groupBy].Where(n =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return true;
            });
            if (nodeFilter is not null) filtered = filtered.Where(nodeFilter);
            if (reachable is not null) filtered = filtered.Where(n => reachable.Contains(n.Id));
            if (!string.IsNullOrWhiteSpace(query))
            {
                string q = query.Trim();
                filtered = filtered.Where(n => n.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    n.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    n.Kind.ToString().Contains(q, StringComparison.OrdinalIgnoreCase));
            }
            if (groupFilter is not null)
                filtered = filtered.Where(n => string.Equals(Group(n, groupBy), groupFilter, StringComparison.Ordinal));
            filtered = filtered.Where(n => !collapsed.Contains(Group(n, groupBy)));
            // A local focus must keep the selected exact published ID in the
            // FIRST bounded window even if >56 fan-in IDs precede it.
            // Focus traversal is already capped at MaxFocusVisits (4096),
            // so this stable ordering is explicitly bounded and reversible.
            if (focus && selectedId is not null)
                filtered = filtered.OrderBy(n => n.Id == selectedId ? 0 : 1);
            // Count matching unique published IDs without building an unbounded
            // UI list. Pagination starts at a multiple of the native node budget.
            // Index and project callers perform this scan on a cancellable worker.
            int totalMatches = 0;
            int requestedStart = Math.Max(0, windowOffset) /
                MaxVisibleNodes * MaxVisibleNodes;
            List<StudioGraphNode> window = new(MaxVisibleNodes);
            // Keep at most one preceding page to clamp without re-enumerating filters.
            List<StudioGraphNode> previousWindow = new(MaxVisibleNodes);
            foreach (StudioGraphNode node in filtered)
            {
                if ((totalMatches & 255) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                if (totalMatches < requestedStart)
                {
                    if (totalMatches % MaxVisibleNodes == 0) previousWindow.Clear();
                    previousWindow.Add(node);
                }
                else if (window.Count < MaxVisibleNodes)
                    window.Add(node);
                totalMatches++;
            }
            cancellationToken.ThrowIfCancellationRequested();
            int lastStart = totalMatches == 0 ? 0 :
                ((totalMatches - 1) / MaxVisibleNodes) * MaxVisibleNodes;
            int actualStart = Math.Min(requestedStart, lastStart);
            // A scope/filter change may leave the old offset past the final
            // page. Clamp to the real last window, rather than showing
            // a misleading empty diagram despite available published nodes.
            if (actualStart != requestedStart)
                window = previousWindow;
            StudioGraphNode[] visible = window.ToArray();
            PlacedNode[] placed = visible.Select((n, i) =>
                new PlacedNode(n, Group(n, groupBy), 24 + (i % 4) * 214,
                    24 + (i / 4) * 84)).ToArray();
            Dictionary<string, PlacedNode> positions = placed.ToDictionary(n => n.Node.Id, StringComparer.Ordinal);
            List<PlacedEdge> links = new();
            int matchedEdges = 0;
            // Bound the *drawn* connections, not the declared graph: no invented endpoints.
            foreach (StudioGraphEdge edge in _validEdges)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (edgeKindFilter is not null && edge.Kind != edgeKindFilter) continue;
                if (!positions.TryGetValue(edge.FromId, out PlacedNode? from) ||
                    !positions.TryGetValue(edge.ToId, out PlacedNode? to)) continue;
                if (selectedEdgesOnly && (selectedId is null ||
                    (edge.FromId != selectedId && edge.ToId != selectedId))) continue;
                matchedEdges++;
                if (links.Count < MaxVisibleEdges)
                    links.Add(new PlacedEdge(edge, from, to));
            }
            return new Slice(placed, links, totalMatches,
                matchedEdges, totalMatches > MaxVisibleNodes ||
                    matchedEdges > MaxVisibleEdges || focusTruncated,
                focusTruncated) { WindowStart = actualStart };
        }

        // Count unique published incident edges. A self-loop must not be counted
        // twice when deciding whether an inspector preview was truncated.
        public int IncidentEdgeCount(string? id) =>
            id is not null && _incident.TryGetValue(id, out List<StudioGraphEdge>? edges) ? edges.Count : 0;

        public IReadOnlyList<StudioGraphEdge> SelectedEdges(string? id, int limit = 16) =>
            id is not null && _incident.TryGetValue(id, out List<StudioGraphEdge>? edges)
                ? edges.Take(Math.Clamp(limit, 0, 128)).ToArray()
                : Array.Empty<StudioGraphEdge>();

        // Complete navigable outline is indexed off-thread. Paging materializes
        // at most 24 rows in the UI, including when there are >256 distinct groups.
        public int GroupCount(GroupBy grouping) =>
            _outlines.TryGetValue(grouping, out (string Group, int Count)[]? rows) ? rows.Length : 0;

        public IReadOnlyList<(string Group, int Count)> GroupOutline(GroupBy grouping,
            int skip = 0, int take = 24) =>
            _outlines.TryGetValue(grouping, out (string Group, int Count)[]? rows)
                ? rows.Skip(Math.Clamp(skip, 0, rows.Length))
                    .Take(Math.Clamp(take, 0, 24)).ToArray()
                : Array.Empty<(string Group, int Count)>();

        public int UniqueNodeCount => _uniqueNodes.Length;
    }
}
