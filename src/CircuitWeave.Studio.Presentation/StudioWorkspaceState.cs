using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Presentation;

public enum StudioPanel
{
    Hierarchy, HardwareIr, RtlSchematic, Waveforms,
    Verification, GoldenSource, Diagnostics, Settings
}

public sealed record StudioWorkspaceState(
    string? ProjectPath, StudioGraphSnapshot? Graph,
    StudioPanel ActivePanel, StudioSelection Selection,
    StudioVerificationSummary? Verification,
    string? ErrorMessage)
{
    public static StudioWorkspaceState Empty { get; } = new(
        null, null, StudioPanel.Hierarchy, new(null, null, null), null, null);
}

public sealed class StudioWorkspaceController
{
    public StudioWorkspaceState State { get; private set; } = StudioWorkspaceState.Empty;

    public void OpenPreview(StudioGraphSnapshot graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        State = State with
        {
            Graph = graph, Selection = new(null, null, null),
            ActivePanel = StudioPanel.Hierarchy, ErrorMessage = null
        };
    }

    public void SelectNode(string? nodeId)
    {
        if (nodeId is not null &&
            State.Graph?.Nodes.Any(n => n.Id == nodeId) != true)
            throw new ArgumentException("Node does not exist in the active graph.", nameof(nodeId));
        State = State with { Selection = State.Selection with { NodeId = nodeId } };
    }

    public void Activate(StudioPanel panel) =>
        State = State with { ActivePanel = panel };

    public void SetError(string message) =>
        State = State with { ErrorMessage = message };
}
