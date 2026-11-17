using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record MainMenuProps(
    Action Open, Action Refresh, Action Cancel, Action<WorkbenchView> Navigate,
    Action ToggleExplorer, Action ToggleInspector, Action ToggleOutput,
    Action CloseActive, bool HasProject, bool Loading,
    Action QuickOpen, Action CommandPalette,
    Action NextRecent, Action PreviousRecent, Action ReturnRecent,
    Action Back, Action Forward, Action Settings, UiLanguage Language);

/// <summary>Actual WinUI/Reactor MenuBar; no menu ever replaces the document view.</summary>
internal sealed class MainMenuBar : Component<MainMenuProps>
{
    public override Element Render()
    {
        string T(string en, string ru) => UiStrings.Label(en, ru, Props.Language);
        return MenuBar(
        Menu(T("File", "Файл"),
            MenuItem(T("Open publication…", "Открыть публикацию…"), Props.Open),
            MenuItem(T("Refresh validated publication", "Обновить проверенную публикацию"), Props.Refresh),
            MenuItem(T("Cancel loading", "Отменить загрузку"), Props.Cancel),
            MenuSeparator(),
            MenuItem(T("Project Overview", "Обзор проекта"), () => Props.Navigate(WorkbenchView.Overview)),
            MenuSeparator(),
            MenuItem(UiStrings.Settings(Props.Language), Props.Settings)),
        Menu(T("Edit", "Правка"),
            MenuItem("Quick Open · Ctrl+P", Props.QuickOpen),
            MenuItem("UI Commands · Ctrl+Shift+P", Props.CommandPalette),
            MenuSeparator(),
            MenuItem("Find / inspect source", () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("Browse diagnostics", () => Props.Navigate(WorkbenchView.Diagnostics))),
        Menu(T("View", "Вид"),
            MenuItem("Project Explorer", Props.ToggleExplorer),
            MenuItem("Inspector", Props.ToggleInspector),
            MenuItem("Output / Diagnostics", Props.ToggleOutput),
            MenuItem(UiStrings.Settings(Props.Language), Props.Settings)),
        Menu("Project",
            MenuItem("Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem("Published artifacts", () => Props.Navigate(WorkbenchView.Diagnostics))),
        Menu("Stages",
            MenuItem("01 · C# Sources", () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("02 · Bindings & IP", () => Props.Navigate(WorkbenchView.Bindings)),
            MenuItem("03 · HWIR", () => Props.Navigate(WorkbenchView.Hwir)),
            MenuItem("04 · Optimization", () => Props.Navigate(WorkbenchView.Optimization)),
            MenuItem("05 · SystemVerilog", () => Props.Navigate(WorkbenchView.Rtl)),
            MenuItem("06 · Simulation", () => Props.Navigate(WorkbenchView.Simulation)),
            MenuItem("07 · Verification", () => Props.Navigate(WorkbenchView.Verification)),
            MenuItem("08 · Physical Design", () => Props.Navigate(WorkbenchView.Physical))),
        Menu(T("Tools", "Инструменты"),
            MenuItem("Tool Center · read-only inventory", () => Props.Navigate(WorkbenchView.Tools)),
            MenuItem(T("Setup / inspect local profile…", "Настройка / просмотр профиля…"), Props.Settings)),
        Menu("Window",
            MenuItem("Next recent document · Ctrl+Tab", Props.NextRecent),
            MenuItem("Previous recent document · Ctrl+Shift+Tab", Props.PreviousRecent),
            MenuItem("Return to recent document", Props.ReturnRecent),
            MenuItem("Back · Alt+Left", Props.Back),
            MenuItem("Forward · Alt+Right", Props.Forward),
            MenuItem("Close active document · Ctrl+W", Props.CloseActive),
            MenuSeparator(),
            MenuItem("Project Overview", () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem("Show/hide Explorer", Props.ToggleExplorer),
            MenuItem("Show/hide Inspector", Props.ToggleInspector)),
        Menu(T("Help", "Справка"),
            MenuItem("UIv2 status and limits", () => Props.Navigate(WorkbenchView.Diagnostics)),
            MenuItem(T("Welcome & setup guide", "Введение и мастер настройки"), Props.Settings))
        );
    }
}

