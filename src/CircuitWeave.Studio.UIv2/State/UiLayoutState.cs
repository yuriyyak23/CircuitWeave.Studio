namespace CircuitWeave.Studio.UIv2.State;

internal enum UiLayoutPane { Explorer, Inspector, Output }

internal static class WorkspaceViewportProjection
{
    internal const double NarrowWidthDip = 960;

    internal static bool IsNarrow(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < NarrowWidthDip;

    internal static bool IsPaneVisible(UiLayoutPane pane, double widthDip,
        UiLayoutState savedLayout, UiLayoutPane? narrowSelection)
    {
        if (IsNarrow(widthDip))
            return narrowSelection == pane;

        return pane switch
        {
            UiLayoutPane.Explorer => savedLayout.ExplorerVisible,
            UiLayoutPane.Inspector => savedLayout.InspectorVisible,
            UiLayoutPane.Output => savedLayout.OutputVisible,
            _ => false
        };
    }

}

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

    internal UiLayoutState ResizePaneByKeyboard(UiLayoutPane pane, int delta, bool toMinimum = false, bool toMaximum = false)
    {
        int current = pane switch
        {
            UiLayoutPane.Explorer => ExplorerWidth,
            UiLayoutPane.Inspector => InspectorWidth,
            UiLayoutPane.Output => OutputHeight,
            _ => 0
        };
        int min = pane switch
        {
            UiLayoutPane.Explorer => ExplorerMin,
            UiLayoutPane.Inspector => InspectorMin,
            UiLayoutPane.Output => OutputMin,
            _ => 0
        };
        int max = pane == UiLayoutPane.Output ? OutputMax : SidePaneMax;
        if (pane == UiLayoutPane.Explorer && !ExplorerVisible ||
            pane == UiLayoutPane.Inspector && !InspectorVisible ||
            pane == UiLayoutPane.Output && !OutputVisible)
            return this;

        int requested = toMinimum ? min : toMaximum ? max : (int)Math.Clamp((long)current + delta, min, max);
        return pane switch
        {
            UiLayoutPane.Explorer => this with { ExplorerWidth = requested },
            UiLayoutPane.Inspector => this with { InspectorWidth = requested },
            UiLayoutPane.Output => this with { OutputHeight = requested },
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

