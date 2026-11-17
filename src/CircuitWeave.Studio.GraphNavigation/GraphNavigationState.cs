namespace CircuitWeave.Studio.GraphNavigation;

/// <summary>
/// Immutable view state. Only graph IDs travel between representations: never guess an
/// RTL/netlist signal, HDL path, or source symbol from a label or graph node name.
/// </summary>
public sealed class GraphNavigationState
{
    private readonly GraphNavigationIndex _index;

    // SnapshotId is metadata, not a unique data identity: a producer may reuse it
    // for changed graph contents. The immutable index reference is authoritative.
    public string SnapshotId => _index.SnapshotId;
    public string Representation { get; }
    public string? SelectedNodeId { get; }
    public string? HighlightedGraphNodeId { get; }
    public string? FocusNodeId { get; }
    public double Zoom { get; }

    /// <summary>No inferred RTL/HDL signal selection is ever returned by this data-side API.</summary>
    public string? InferredSignalId => null;

    private GraphNavigationState(
        GraphNavigationIndex index, string representation, string? selectedNodeId,
        string? highlightedGraphNodeId, string? focusNodeId, double zoom)
    {
        _index = index;
        Representation = representation;
        SelectedNodeId = selectedNodeId;
        HighlightedGraphNodeId = highlightedGraphNodeId;
        FocusNodeId = focusNodeId;
        Zoom = zoom;
    }

    public static GraphNavigationState Initial(
        GraphNavigationIndex index, string representation = "graph")
    {
        ArgumentNullException.ThrowIfNull(index);
        CheckRepresentation(representation);
        return new(index, representation, null, null, index.TopModuleId, 1d);
    }

    public GraphNavigationState Select(GraphNavigationIndex index, string? nodeId)
    {
        EnsureIndex(index);
        RequireExisting(index, nodeId);
        return new(_index, Representation, nodeId, nodeId, FocusNodeId, Zoom);
    }

    public GraphNavigationState Focus(GraphNavigationIndex index, string nodeId)
    {
        EnsureIndex(index);
        RequireExisting(index, nodeId);
        return new(_index, Representation, SelectedNodeId, HighlightedGraphNodeId,
            nodeId, Zoom);
    }

    public GraphNavigationState SetZoom(double zoom)
    {
        if (!double.IsFinite(zoom) || zoom < 0.05d || zoom > 16d)
            throw new ArgumentOutOfRangeException(nameof(zoom), "Zoom must be finite in [0.05, 16].");
        return new(_index, Representation, SelectedNodeId, HighlightedGraphNodeId,
            FocusNodeId, zoom);
    }

    /// <summary>Preserves exact graphNodeId on representation changes, never maps by name.</summary>
    public GraphNavigationState SwitchRepresentation(
        GraphNavigationIndex index, string representation)
    {
        EnsureIndex(index);
        CheckRepresentation(representation);
        return new(_index, representation, SelectedNodeId, HighlightedGraphNodeId,
            FocusNodeId, Zoom);
    }

    /// <summary>
    /// Safe switch to a new snapshot: retain IDs only when exact stable IDs still exist.
    /// Absence must yield an unmapped/null highlight, never a best-effort name match.
    /// </summary>
    public GraphNavigationState Rebind(
        GraphNavigationIndex next, string representation)
    {
        ArgumentNullException.ThrowIfNull(next);
        CheckRepresentation(representation);
        return new(next, representation,
            Existing(next, SelectedNodeId), Existing(next, HighlightedGraphNodeId),
            Existing(next, FocusNodeId) ?? next.TopModuleId, Zoom);
    }

    internal bool IsBoundTo(GraphNavigationIndex index) => ReferenceEquals(_index, index);

    private void EnsureIndex(GraphNavigationIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (!IsBoundTo(index))
            throw new InvalidOperationException("State belongs to a different graph index; call Rebind.");
    }

    private static string? Existing(GraphNavigationIndex index, string? id) =>
        index.TryGetNode(id, out _) ? id : null;

    private static void RequireExisting(GraphNavigationIndex index, string? id)
    {
        if (id is not null && !index.TryGetNode(id, out _))
            throw new KeyNotFoundException("Unknown graph node ID: " + id);
    }

    private static void CheckRepresentation(string representation)
    {
        if (string.IsNullOrWhiteSpace(representation) || representation.Length > 64)
            throw new ArgumentException("Representation requires a short nonblank identifier.",
                nameof(representation));
    }
}
