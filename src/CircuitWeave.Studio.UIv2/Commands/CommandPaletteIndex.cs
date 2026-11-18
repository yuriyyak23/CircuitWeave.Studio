using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Commands;

/// <summary>Bounded routes and allowlisted native UI commands; never file/EDA search.</summary>
public static class CommandPaletteIndex
{
    public static IReadOnlyList<WorkbenchView> Find(string query)
    {
        string needle = (query ?? "").Trim();
        if (needle.Length > 128) return [];
        return Enum.GetValues<WorkbenchView>()
            .Where(view => view != WorkbenchView.ImportTemplate && view != WorkbenchView.Settings &&
                StageCatalog.Label(view).Contains(needle,
                StringComparison.OrdinalIgnoreCase))
            .Take(15).ToArray();
    }

    public static IReadOnlyList<StudioCommandId> FindCommands(string query, UiLanguage language = UiLanguage.English)
    {
        string needle = (query ?? "").Trim();
        if (needle.Length > 128) return [];
        return Allowed.Where(cmd => StudioCommandDescriptions.Name(cmd, language).Contains(
                needle, StringComparison.OrdinalIgnoreCase))
            .Take(12).ToArray();
    }

    // Deliberately omit Find (view-local search), QuickOpen (mode switch) and
    // any native tool operation. Commands must be explicitly mapped in StudioRoot.
    private static readonly StudioCommandId[] Allowed =
    [
        StudioCommandId.OpenPublication,
        StudioCommandId.RefreshPublication,
        StudioCommandId.CancelLoad,
        StudioCommandId.OpenOverview,
        StudioCommandId.ToggleExplorer,
        StudioCommandId.ToggleInspector,
        StudioCommandId.ToggleOutput,
        StudioCommandId.CloseDocument,
        StudioCommandId.OpenToolCenter,
        StudioCommandId.InspectDiagnostics,
        StudioCommandId.OpenSettings
    ];
}
