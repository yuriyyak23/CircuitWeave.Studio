namespace CircuitWeave.Studio.UIv2.State;

internal enum UiLayoutPane { Explorer, Inspector, Output }

/// <summary>Local presentation preferences only; never part of compiler evidence.</summary>
public sealed record UiLayoutState(
    bool ExplorerVisible = true,
    bool InspectorVisible = false,
    bool OutputVisible = false,
    int ExplorerWidth = 252,
    int InspectorWidth = 292,
    int OutputHeight = 152)
{
    private const int ExplorerMin = 200;
    private const int InspectorMin = 220;
    private const int SidePaneMax = 480;
    private const int OutputMin = 96;
    private const int OutputMax = 400;

    internal UiLayoutState ResizePane(UiLayoutPane pane, double startSize, double pointerDelta)
    {
        if (!double.IsFinite(startSize) || !double.IsFinite(pointerDelta))
            return this;
        double requested = startSize + (pane == UiLayoutPane.Explorer ? pointerDelta : -pointerDelta);
        return pane switch
        {
            UiLayoutPane.Explorer when ExplorerVisible =>
                this with { ExplorerWidth = (int)Math.Round(Math.Clamp(requested, ExplorerMin, SidePaneMax)) },
            UiLayoutPane.Inspector when InspectorVisible =>
                this with { InspectorWidth = (int)Math.Round(Math.Clamp(requested, InspectorMin, SidePaneMax)) },
            UiLayoutPane.Output when OutputVisible =>
                this with { OutputHeight = (int)Math.Round(Math.Clamp(requested, OutputMin, OutputMax)) },
            _ => this
        };
    }

    public UiLayoutState Normalize() => this with
    {
        ExplorerWidth = Math.Clamp(ExplorerWidth, ExplorerMin, SidePaneMax),
        InspectorWidth = Math.Clamp(InspectorWidth, InspectorMin, SidePaneMax),
        OutputHeight = Math.Clamp(OutputHeight, OutputMin, OutputMax)
    };
}

