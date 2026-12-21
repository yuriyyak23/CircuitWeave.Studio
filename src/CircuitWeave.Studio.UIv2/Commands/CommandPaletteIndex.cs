using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Commands;

/// <summary>Bounded routes and allowlisted native UI commands; never file/EDA search.</summary>
public static class CommandPaletteIndex
{
    public const int VisibleResultLimit = 8;

    public static IReadOnlyList<WorkbenchView> Find(string query) => Find(query, UiLanguage.English);

    public static IReadOnlyList<WorkbenchView> Find(string query, UiLanguage language)
    {
        if (query is { Length: > 128 }) return [];
        string needle = (query ?? "").Trim();
        return Enum.GetValues<WorkbenchView>()
            .Where(view => view != WorkbenchView.ImportTemplate && view != WorkbenchView.Settings &&
                (RouteLabel(view, language).Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                 StageCatalog.Label(view).Contains(needle, StringComparison.OrdinalIgnoreCase)))
            .Take(15).ToArray();
    }

    public static string RouteLabel(WorkbenchView view, UiLanguage language) =>
        language != UiLanguage.Russian ? StageCatalog.Label(view) : view switch
        {
            WorkbenchView.Overview => UiStrings.Overview(language),
            WorkbenchView.Tools => "Центр инструментов",
            WorkbenchView.Diagnostics => "Диагностика",
            WorkbenchView.Comparison => "Сравнение публикаций",
            _ => StageCatalog.IsStage(view)
                ? OverviewUiStrings.StageTitle(StageCatalog.For(view).Id, language)
                : StageCatalog.Label(view)
        };

    public static IReadOnlyList<StudioCommandId> FindCommands(string query, UiLanguage language = UiLanguage.English)
    {
        if (query is { Length: > 128 }) return [];
        string needle = (query ?? "").Trim();
        return Allowed.Where(cmd =>
                StudioCommandDescriptions.Name(cmd, language).Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                StudioCommandDescriptions.Name(cmd).Contains(needle, StringComparison.OrdinalIgnoreCase))
            .Take(12).ToArray();
    }

    public static IReadOnlyList<StudioCommandId> FindVisibleCommands(string query,
        UiLanguage language = UiLanguage.English) =>
        FindCommands(query, language).Take(VisibleResultLimit).ToArray();

    /// <summary>Presentation only; live runtime guards remain authoritative.
    /// Open remains available for the existing load supersession route.</summary>
    public static bool IsPresentationEnabled(StudioCommandId command, bool hasProject, bool loading) =>
        Allowed.Contains(command) && (command switch
        {
            StudioCommandId.RefreshPublication => hasProject && !loading,
            StudioCommandId.CancelLoad => loading,
            _ => true
        });

    // Enter and buttons use the same bounded visible result set and predicate.
    public static StudioCommandId? FirstEnabledVisibleCommand(IReadOnlyList<StudioCommandId> commands,
        bool hasProject, bool loading)
    {
        foreach (StudioCommandId command in commands.Take(VisibleResultLimit))
            if (IsPresentationEnabled(command, hasProject, loading)) return command;
        return null;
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
