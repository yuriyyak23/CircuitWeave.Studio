namespace CircuitWeave.Studio.UIv2.Commands;

public enum StudioCommandId
{
    OpenPublication, RefreshPublication, CancelLoad, OpenOverview,
    ToggleExplorer, ToggleInspector, ToggleOutput, CloseDocument,
    Find, QuickOpen, OpenToolCenter, InspectDiagnostics
}

/// <summary>Only display/navigation commands are defined; no EDA execution dispatch.</summary>
public static class StudioCommandDescriptions
{
    public static string Name(StudioCommandId id) => id switch
    {
        StudioCommandId.OpenPublication => "Open publication",
        StudioCommandId.RefreshPublication => "Refresh publication",
        StudioCommandId.CancelLoad => "Cancel loading",
        StudioCommandId.OpenOverview => "Project Overview",
        StudioCommandId.ToggleExplorer => "Show/hide Explorer",
        StudioCommandId.ToggleInspector => "Show/hide Inspector",
        StudioCommandId.ToggleOutput => "Show/hide Output",
        StudioCommandId.CloseDocument => "Close document",
        StudioCommandId.Find => "Find",
        StudioCommandId.QuickOpen => "Quick Open",
        StudioCommandId.OpenToolCenter => "Open Tool Center",
        StudioCommandId.InspectDiagnostics => "Inspect Diagnostics",
        _ => "Unknown command"
    };
}

