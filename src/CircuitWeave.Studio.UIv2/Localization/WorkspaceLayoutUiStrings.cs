using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Localization;

/// <summary>UI-owned names and keyboard help for the workspace resize handles.</summary>
internal static class WorkspaceLayoutUiStrings
{
    public static string NarrowPaneName(UiLayoutPane? pane, UiLanguage language) =>
        language == UiLanguage.Russian
            ? pane switch
            {
                null => "Документ",
                UiLayoutPane.Explorer => "Проект",
                UiLayoutPane.Inspector => "Инспектор",
                UiLayoutPane.Output => "Вывод",
                _ => "Документ"
            }
            : pane switch
            {
                null => "Document",
                UiLayoutPane.Explorer => "Project",
                UiLayoutPane.Inspector => "Inspector",
                UiLayoutPane.Output => "Output",
                _ => "Document"
            };

    public static string NarrowPaneAutomationName(UiLayoutPane? pane, bool selected, UiLanguage language)
    {
        string name = NarrowPaneName(pane, language);
        if (!selected) return name;
        return language == UiLanguage.Russian
            ? "Текущая панель: " + name
            : "Current pane: " + name;
    }

    public static string NarrowModeHelp(UiLanguage language) => language == UiLanguage.Russian
        ? "Узкое окно: выберите одну рабочую панель; сохранённая раскладка восстановится при расширении окна."
        : "Narrow window: select one workspace pane; the saved layout returns when the window widens.";

    public static string ResizeAutomationName(UiLayoutPane pane, UiLanguage language) =>
        language == UiLanguage.Russian
            ? pane switch
            {
                UiLayoutPane.Explorer => "Изменить ширину обозревателя проекта",
                UiLayoutPane.Inspector => "Изменить ширину инспектора объектов",
                UiLayoutPane.Output => "Изменить высоту панели вывода",
                _ => "Изменить размер панели"
            }
            : pane switch
            {
                UiLayoutPane.Explorer => "Resize Project Explorer width",
                UiLayoutPane.Inspector => "Resize Object Inspector width",
                UiLayoutPane.Output => "Resize Output panel height",
                _ => "Resize workspace pane"
            };

    public static string ResizeHelpText(UiLayoutPane pane, UiLanguage language)
    {
        bool vertical = pane == UiLayoutPane.Output;
        if (language != UiLanguage.Russian)
            return vertical
                ? "Use Up or Down to resize; Ctrl changes by 32 DIP; Home and End set the limits."
                : "Use Left or Right to resize; Ctrl changes by 32 DIP; Home and End set the limits.";

        return vertical
            ? "Используйте стрелки вверх и вниз для изменения размера; Ctrl меняет шаг на 32 DIP; Home и End задают границы."
            : "Используйте стрелки влево и вправо для изменения размера; Ctrl меняет шаг на 32 DIP; Home и End задают границы.";
    }
}
