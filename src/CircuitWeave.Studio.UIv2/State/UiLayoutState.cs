namespace CircuitWeave.Studio.UIv2.State;

/// <summary>Local presentation preferences only; never part of compiler evidence.</summary>
public sealed record UiLayoutState(
    bool ExplorerVisible = true,
    bool InspectorVisible = false,
    bool OutputVisible = false,
    int ExplorerWidth = 252,
    int InspectorWidth = 292,
    int OutputHeight = 152)
{
    public UiLayoutState Normalize() => this with
    {
        ExplorerWidth = Math.Clamp(ExplorerWidth, 200, 480),
        InspectorWidth = Math.Clamp(InspectorWidth, 220, 480),
        OutputHeight = Math.Clamp(OutputHeight, 96, 400)
    };
}

