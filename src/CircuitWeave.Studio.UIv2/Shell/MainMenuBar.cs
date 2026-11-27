using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record MainMenuProps(
    Action Open, Action ImportTemplate, Action Refresh, Action Cancel, Action<WorkbenchView> Navigate,
    Action ToggleExplorer, Action ToggleInspector, Action ToggleOutput,
    Action CloseActive, bool HasProject, bool Loading,
    Action QuickOpen, Action CommandPalette,
    Action NextRecent, Action PreviousRecent, Action ReturnRecent,
    Action Back, Action Forward,
    Action ExactDefinition, bool CanExactDefinition,
    Action SaveLayout, Action RestoreLayout, Action ResetLayout,
    Action ToggleSplit, Action ReopenClosedArtifact,
    Action OpenSetup, UiLanguage Language, Action OpenSolution, Action SaveSolution, Action? HardwareSourceExport = null);

/// <summary>Actual WinUI/Reactor MenuBar; no menu ever replaces the document view.</summary>
internal sealed class MainMenuBar : Component<MainMenuProps>
{
    public override Element Render()
    {
        string T(string en, string ru) => UiStrings.Label(en, ru, Props.Language);
        return MenuBar(
        Menu(T("File", "Файл"),
            MenuItem(T("Open publication…", "Открыть публикацию…"), Props.Open),
            MenuItem(T("Open Studio solution…", "Открыть решение Studio…"), Props.OpenSolution),
            (MenuItem(T("Save Studio solution as…", "Сохранить решение Studio как…"), Props.SaveSolution)
                with { IsEnabled = Props.HasProject && !Props.Loading }),
            MenuItem(T("Import C# Solution / Project (draft)…", "Импорт C# решения / проекта (черновик)…"), () => Props.HardwareSourceExport?.Invoke()),
            MenuItem("Import C# Template… (local)", Props.ImportTemplate),
            MenuItem("Refresh validated publication", Props.Refresh),
            MenuItem("Cancel loading", Props.Cancel),
            MenuSeparator(),
            MenuItem("Project Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuSeparator(),
            MenuItem(UiStrings.Settings(Props.Language), Props.OpenSetup)),
        Menu(T("Edit", "Правка"),
            MenuItem("Quick Open · Ctrl+P", Props.QuickOpen),
            MenuItem("UI Commands · Ctrl+Shift+P", Props.CommandPalette),
            MenuSeparator(),
            MenuItem("Find / inspect source", () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("Browse diagnostics / analytics", () => Props.Navigate(WorkbenchView.Diagnostics)),
            (MenuItem("Exact source definition · F12 (HWIR only)", Props.ExactDefinition)
                with { IsEnabled = Props.CanExactDefinition })),
        Menu(T("View", "Вид"),
            MenuItem("Project Explorer", Props.ToggleExplorer),
            MenuItem("Inspector", Props.ToggleInspector),
            MenuItem("Output / Diagnostics", Props.ToggleOutput),
            MenuSeparator(),
            MenuItem("Save UI layout", Props.SaveLayout),
            MenuItem("Restore UI layout", Props.RestoreLayout),
            MenuItem("Reset UI layout", Props.ResetLayout),
            MenuItem(UiStrings.Settings(Props.Language), Props.OpenSetup)),
        Menu(T("Project", "Проект"),
            MenuItem("Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem(T("Export Hardware Sources (draft)…", "Экспорт аппаратных исходников (черновик)…"), () => Props.HardwareSourceExport?.Invoke()),
            MenuItem("Published artifacts", () => Props.Navigate(WorkbenchView.Diagnostics)),
            MenuItem("Compare publications · read-only", () => Props.Navigate(WorkbenchView.Comparison))),
        Menu(T("Stages", "Этапы"),
            MenuItem("01 · C# Sources", () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("02 · Bindings & IP", () => Props.Navigate(WorkbenchView.Bindings)),
            MenuItem("03 · HWIR", () => Props.Navigate(WorkbenchView.Hwir)),
            MenuItem("04 · Optimization", () => Props.Navigate(WorkbenchView.Optimization)),
            MenuItem("05 · SystemVerilog", () => Props.Navigate(WorkbenchView.Rtl)),
            MenuItem("06 · Simulation", () => Props.Navigate(WorkbenchView.Simulation)),
            MenuItem("07 · Verification", () => Props.Navigate(WorkbenchView.Verification)),
            MenuItem("08 · Physical Design", () => Props.Navigate(WorkbenchView.Physical))),
        Menu(T("Tools", "Инструменты"),
            MenuItem("Tool Center · passive profile inspector", () => Props.Navigate(WorkbenchView.Tools)),
            MenuItem(T("Setup / inspect local tools…", "Настройка / просмотр инструментов…"), Props.OpenSetup)),
        Menu(T("Window", "Окно"),
            MenuItem("Next recent document · Ctrl+Tab", Props.NextRecent),
            MenuItem("Previous recent document · Ctrl+Shift+Tab", Props.PreviousRecent),
            MenuItem("Return to recent document", Props.ReturnRecent),
            MenuItem("Back · Alt+Left", Props.Back),
            MenuItem("Forward · Alt+Right", Props.Forward),
            MenuItem("Close active document · Ctrl+W", Props.CloseActive),
            MenuItem("Reopen last closed artifact", Props.ReopenClosedArtifact),
            MenuItem("Toggle artifact split", Props.ToggleSplit),
            MenuSeparator(),
            MenuItem("Project Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem("Show/hide Explorer", Props.ToggleExplorer),
            MenuItem("Show/hide Inspector", Props.ToggleInspector)),
        Menu(T("Help", "Справка"),
            MenuItem("UIv2 status and limits", () => Props.Navigate(WorkbenchView.Diagnostics)),
            MenuItem(T("Welcome & setup", "Введение и настройка"), Props.OpenSetup))
        );
    }
}

