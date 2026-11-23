using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.State;

internal static class WorkspaceLayoutLocalizationSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Workspace layout localization smoke: " + name);
        }

        Check(WorkspaceLayoutUiStrings.ResizeAutomationName(UiLayoutPane.Explorer, UiLanguage.Russian) ==
                "Изменить ширину обозревателя проекта" &&
            WorkspaceLayoutUiStrings.ResizeAutomationName(UiLayoutPane.Explorer, UiLanguage.English) ==
                "Resize Project Explorer width" &&
            WorkspaceLayoutUiStrings.ResizeAutomationName(UiLayoutPane.Inspector, UiLanguage.Russian) ==
                "Изменить ширину инспектора объектов" &&
            WorkspaceLayoutUiStrings.ResizeAutomationName(UiLayoutPane.Output, UiLanguage.Russian) ==
                "Изменить высоту панели вывода",
            "resize handles have language-specific accessible names");

        Check(WorkspaceLayoutUiStrings.ResizeHelpText(UiLayoutPane.Explorer, UiLanguage.Russian).Contains("влево и вправо") &&
            WorkspaceLayoutUiStrings.ResizeHelpText(UiLayoutPane.Explorer, UiLanguage.Russian).Contains("32 DIP") &&
            WorkspaceLayoutUiStrings.ResizeHelpText(UiLayoutPane.Explorer, UiLanguage.Russian).Contains("Home и End"),
            "horizontal resize instructions expose keyboard steps and limits in Russian");

        Check(WorkspaceLayoutUiStrings.ResizeHelpText(UiLayoutPane.Output, UiLanguage.Russian).Contains("вверх и вниз") &&
            WorkspaceLayoutUiStrings.ResizeHelpText(UiLayoutPane.Output, UiLanguage.English).Contains("Up or Down") &&
            WorkspaceLayoutUiStrings.ResizeHelpText(UiLayoutPane.Output, UiLanguage.English).Contains("DIP"),
            "output resize directions and DIP unit are correct in both languages");

        var saved = new UiLayoutState(ExplorerVisible: true, InspectorVisible: true,
            OutputVisible: true, ExplorerWidth: 310, InspectorWidth: 340, OutputHeight: 180);
        Check(WorkspaceViewportProjection.IsNarrow(680) &&
            !WorkspaceViewportProjection.IsNarrow(WorkspaceViewportProjection.NarrowWidthDip) &&
            !WorkspaceViewportProjection.IsNarrow(double.NaN),
            "narrow viewport threshold is finite and deterministic");
        Check(!WorkspaceViewportProjection.IsPaneVisible(UiLayoutPane.Explorer, 680, saved, null) &&
            WorkspaceViewportProjection.IsPaneVisible(UiLayoutPane.Explorer, 680, saved, UiLayoutPane.Explorer) &&
            !WorkspaceViewportProjection.IsPaneVisible(UiLayoutPane.Inspector, 680, saved, UiLayoutPane.Explorer) &&
            WorkspaceViewportProjection.IsPaneVisible(UiLayoutPane.Inspector,
                WorkspaceViewportProjection.NarrowWidthDip, saved, null),
            "narrow workspace shows one requested pane and wide layout restores saved visibility");
        Check(saved.ExplorerVisible && saved.InspectorVisible && saved.OutputVisible &&
            saved.ExplorerWidth == 310 && saved.InspectorWidth == 340 && saved.OutputHeight == 180 &&
            WorkspaceLayoutUiStrings.NarrowPaneName(UiLayoutPane.Explorer, UiLanguage.Russian) == "Проект" &&
            WorkspaceLayoutUiStrings.NarrowPaneName(null, UiLanguage.English) == "Document" &&
            WorkspaceLayoutUiStrings.NarrowPaneAutomationName(UiLayoutPane.Output, true, UiLanguage.Russian) ==
                "Текущая панель: Вывод",
            "temporary responsive projection preserves saved pane preferences and labels controls");

        return checks;
    }
}
