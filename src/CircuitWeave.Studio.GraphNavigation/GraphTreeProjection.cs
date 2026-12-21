using System.Collections.Immutable;

namespace CircuitWeave.Studio.GraphNavigation;

public readonly record struct GraphTreeRow(
    GraphNavNode Node, int Depth, int ChildCount, bool Expanded,
    bool Selected, bool Highlighted, bool Focused);

/// <summary>
/// Lazy hierarchical expansion and bounded row windows. Contains integer node indexes,
/// not one UI element (or one duplicated node object) per graph vertex.
/// </summary>
public sealed class GraphTreeProjection
{
    public const int MaximumDepth = 256;

    private readonly GraphNavigationIndex _index;
    private readonly ImmutableHashSet<string> _expanded;
    private readonly ImmutableArray<int> _visible;
    private readonly ImmutableArray<int> _depths;

    public int VisibleCount => _visible.Length;
    public int ExpandedCount => _expanded.Count;
    public string SnapshotId => _index.SnapshotId;

    private GraphTreeProjection(
        GraphNavigationIndex index, ImmutableHashSet<string> expanded,
        ImmutableArray<int> visible, ImmutableArray<int> depths)
    {
        _index = index;
        _expanded = expanded;
        _visible = visible;
        _depths = depths;
    }

    public static GraphTreeProjection Create(
        GraphNavigationIndex index, IEnumerable<string>? expandedNodeIds = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        cancellationToken.ThrowIfCancellationRequested();
        ImmutableHashSet<string>.Builder builder = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        if (expandedNodeIds is not null)
        {
            var position = 0;
            foreach (var id in expandedNodeIds)
            {
                GraphNavigationIndex.CheckCancellation(cancellationToken, position);
                if (position++ >= GraphNavigationIndex.MaximumNodes)
                    throw new InvalidDataException("Expansion requests exceed navigation capacity.");
                if (!index.TryGetNode(id, out _))
                    throw new KeyNotFoundException("Unknown expansion node: " + id);
                builder.Add(id);
                if (builder.Count > GraphNavigationIndex.MaximumNodes)
                    throw new InvalidDataException("Too many expanded graph nodes.");
            }
        }
        ImmutableHashSet<string> expanded = builder.ToImmutable();
        List<int> visible = new List<int>();
        List<int> depths = new List<int>();
        Stack<(int Index, int Depth)> stack = new Stack<(int Index, int Depth)>();
        for (var i = index.RootCount - 1; i >= 0; i--)
            stack.Push((index.RootAt(i), 0));
        var iterations = 0;
        while (stack.Count > 0)
        {
            GraphNavigationIndex.CheckCancellation(cancellationToken, iterations++);
            (int node, int depth) = stack.Pop();
            if (depth > MaximumDepth)
                throw new InvalidDataException("Expanded graph depth exceeds 256.");
            visible.Add(node);
            depths.Add(depth);
            if (!expanded.Contains(index.NodeAt(node).Id)) continue;
            var count = index.ChildCountAt(node);
            for (var i = count - 1; i >= 0; i--)
                stack.Push((index.ChildAt(node, i), depth + 1));
        }
        return new(index, expanded, ImmutableArray.CreateRange(visible),
            ImmutableArray.CreateRange(depths));
    }

    /// <summary>Rebuild only when expansion changes; scrolling reads O(window size).</summary>
    public GraphTreeProjection SetExpanded(
        string nodeId, bool expand, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_index.TryGetNode(nodeId, out _))
            throw new KeyNotFoundException("Unknown expansion node: " + nodeId);
        ImmutableHashSet<string> updated = expand ? _expanded.Add(nodeId) : _expanded.Remove(nodeId);
        return ReferenceEquals(updated, _expanded) ? this
            : Create(_index, updated, cancellationToken);
    }

    public bool IsExpanded(string nodeId) => _expanded.Contains(nodeId);

    /// <summary>
    /// Materializes at most MaximumPageSize row DTOs regardless of total graph size.
    /// State changes do not rebuild the hierarchy projection.
    /// </summary>
    public GraphPage<GraphTreeRow> GetWindow(
        int offset, int take, GraphNavigationState? state = null,
        CancellationToken cancellationToken = default)
    {
        GraphNavigationIndex.CheckPage(offset, take);
        if (state is not null && !state.IsBoundTo(_index))
            throw new InvalidOperationException("Selection state belongs to another graph index; call Rebind.");
        cancellationToken.ThrowIfCancellationRequested();
        var count = Math.Min(take, Math.Max(0, _visible.Length - offset));
        ImmutableArray<GraphTreeRow>.Builder rows = ImmutableArray.CreateBuilder<GraphTreeRow>(count);
        for (var i = 0; i < count; i++)
        {
            GraphNavigationIndex.CheckCancellation(cancellationToken, i);
            var index = _visible[offset + i];
            GraphNavNode node = _index.NodeAt(index);
            rows.Add(new(node, _depths[offset + i],
                _index.ChildCountAt(index), _expanded.Contains(node.Id),
                state?.SelectedNodeId == node.Id,
                state?.HighlightedGraphNodeId == node.Id,
                state?.FocusNodeId == node.Id));
        }
        return new(rows.MoveToImmutable(), offset, _visible.Length);
    }

    /// <summary>
    /// Returns -1 when the node exists but is hidden behind a collapsed ancestor.
    /// Exact ID lookup only; labels are never used to match nodes or RTL nets.
    /// </summary>
    public int FindVisibleRow(string nodeId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_index.TryGetNode(nodeId, out _)) return -1;
        for (var i = 0; i < _visible.Length; i++)
        {
            GraphNavigationIndex.CheckCancellation(cancellationToken, i);
            if (string.Equals(_index.NodeAt(_visible[i]).Id, nodeId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }
}
