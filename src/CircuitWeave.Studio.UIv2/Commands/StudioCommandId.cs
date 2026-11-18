using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Commands;

public enum StudioCommandId
{
    OpenPublication, RefreshPublication, CancelLoad, OpenOverview,
    ToggleExplorer, ToggleInspector, ToggleOutput, CloseDocument,
    Find, QuickOpen, OpenToolCenter, InspectDiagnostics, OpenSettings
}

/// <summary>Only display/navigation commands are defined; no EDA execution dispatch.</summary>
public static class StudioCommandDescriptions
{
    public static string Name(StudioCommandId id, UiLanguage language = UiLanguage.English) => id switch
    {
        StudioCommandId.OpenPublication => UiStrings.Label("Open publication", "Открыть публикацию", language),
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
        StudioCommandId.InspectDiagnostics => UiStrings.Label("Inspect Diagnostics", "Показать диагностику", language),
        StudioCommandId.OpenSettings => UiStrings.Label("Settings & Setup", "Настройки и мастер", language),
        _ => "Unknown command"
    };
}

