using CircuitWeave.Studio.UIv2.Commands;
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
        bool Enabled(StudioCommandId command) =>
            CommandPaletteIndex.IsPresentationEnabled(command, Props.HasProject, Props.Loading);
        return MenuBar(
        Menu(T("File", "Файл"),
            MenuItem(T("Open publication…", "Открыть публикацию…"), Props.Open),
            MenuItem(T("Open Studio solution…", "Открыть решение Studio…"), Props.OpenSolution),
            (MenuItem(T("Save Studio solution as…", "Сохранить решение Studio как…"), Props.SaveSolution)
                with { IsEnabled = Props.HasProject && !Props.Loading }),
            (MenuItem(T("Import C# Solution / Project (draft)…", "Импорт C# решения / проекта (черновик)…"), () => Props.HardwareSourceExport?.Invoke())
                with { IsEnabled = Props.HardwareSourceExport is not null }),
            MenuItem(T("Import C# Template… (local)", "Импорт шаблона C#… (локально)"), Props.ImportTemplate),
            (MenuItem(T("Refresh validated publication", "Обновить проверенную публикацию"), Props.Refresh)
                with { IsEnabled = Enabled(StudioCommandId.RefreshPublication) }),
            (MenuItem(T("Cancel loading", "Отменить загрузку"), Props.Cancel)
                with { IsEnabled = Enabled(StudioCommandId.CancelLoad) }),
            MenuSeparator(),
            MenuItem(T("Project Overview", "Обзор проекта"), () => Props.Navigate(WorkbenchView.Overview)),
            MenuSeparator(),
            MenuItem(UiStrings.Settings(Props.Language), Props.OpenSetup)),
        Menu(T("Edit", "Правка"),
            MenuItem(T("Quick Open · Ctrl+P", "Быстрое открытие · Ctrl+P"), Props.QuickOpen),
            MenuItem(T("UI Commands · Ctrl+Shift+P", "Команды интерфейса · Ctrl+Shift+P"), Props.CommandPalette),
            MenuSeparator(),
            MenuItem(T("Find / inspect source", "Найти / просмотреть исходники"), () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem(T("Browse diagnostics / analytics", "Просмотреть диагностику / аналитику"), () => Props.Navigate(WorkbenchView.Diagnostics)),
            (MenuItem(T("Exact source definition · F12 (HWIR only)", "Точное определение в исходниках · F12 (только HWIR)"), Props.ExactDefinition)
                with { IsEnabled = Props.CanExactDefinition })),
        Menu(T("View", "Вид"),
            MenuItem(T("Project Explorer", "Обозреватель проекта"), Props.ToggleExplorer),
            MenuItem(T("Inspector", "Инспектор объектов"), Props.ToggleInspector),
            MenuItem(T("Output / Diagnostics", "Вывод / диагностика"), Props.ToggleOutput),
            MenuSeparator(),
            MenuItem(T("Save UI layout", "Сохранить компоновку"), Props.SaveLayout),
            MenuItem(T("Restore UI layout", "Восстановить компоновку"), Props.RestoreLayout),
            MenuItem(T("Reset UI layout", "Сбросить компоновку"), Props.ResetLayout),
            MenuItem(UiStrings.Settings(Props.Language), Props.OpenSetup)),
        Menu(T("Project", "Проект"),
            MenuItem(T("Overview", "Обзор"), () => Props.Navigate(WorkbenchView.Overview)),
            (MenuItem(T("Export Hardware Sources (draft)…", "Экспорт аппаратных исходников (черновик)…"), () => Props.HardwareSourceExport?.Invoke())
                with { IsEnabled = Props.HardwareSourceExport is not null }),
            MenuItem(T("Published artifacts", "Опубликованные артефакты"), () => Props.Navigate(WorkbenchView.Diagnostics)),
            MenuItem(T("Compare publications · read-only", "Сравнить публикации · только чтение"), () => Props.Navigate(WorkbenchView.Comparison))),
        Menu(T("Stages", "Этапы"),
            MenuItem("01 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Sources, Props.Language), () => Props.Navigate(WorkbenchView.Sources)),
            MenuItem("02 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Bindings, Props.Language), () => Props.Navigate(WorkbenchView.Bindings)),
            MenuItem("03 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Hwir, Props.Language), () => Props.Navigate(WorkbenchView.Hwir)),
            MenuItem("04 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Optimization, Props.Language), () => Props.Navigate(WorkbenchView.Optimization)),
            MenuItem("05 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Rtl, Props.Language), () => Props.Navigate(WorkbenchView.Rtl)),
            MenuItem("06 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Simulation, Props.Language), () => Props.Navigate(WorkbenchView.Simulation)),
            MenuItem("07 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Verification, Props.Language), () => Props.Navigate(WorkbenchView.Verification)),
            MenuItem("08 · " + CommandPaletteIndex.RouteLabel(WorkbenchView.Physical, Props.Language), () => Props.Navigate(WorkbenchView.Physical))),
        Menu(T("Tools", "Инструменты"),
            MenuItem(T("Tool Center · passive profile inspector", "Центр инструментов · пассивный просмотр профиля"), () => Props.Navigate(WorkbenchView.Tools)),
            MenuItem(T("Setup / inspect local tools…", "Настройка / просмотр инструментов…"), Props.OpenSetup)),
        Menu(T("Window", "Окно"),
            MenuItem(T("Next recent document · Ctrl+Tab", "Следующий недавний документ · Ctrl+Tab"), Props.NextRecent),
            MenuItem(T("Previous recent document · Ctrl+Shift+Tab", "Предыдущий недавний документ · Ctrl+Shift+Tab"), Props.PreviousRecent),
            MenuItem(T("Return to recent document", "Вернуться к недавнему документу"), Props.ReturnRecent),
            MenuItem(T("Back · Alt+Left", "Назад · Alt+Left"), Props.Back),
            MenuItem(T("Forward · Alt+Right", "Вперёд · Alt+Right"), Props.Forward),
            MenuItem(T("Close active document · Ctrl+W", "Закрыть активный документ · Ctrl+W"), Props.CloseActive),
            MenuItem(T("Reopen last closed artifact", "Открыть последний закрытый артефакт"), Props.ReopenClosedArtifact),
            MenuItem(T("Toggle artifact split", "Переключить разделение артефактов"), Props.ToggleSplit),
            MenuSeparator(),
            MenuItem(T("Project Overview", "Обзор проекта"), () => Props.Navigate(WorkbenchView.Overview)),
            MenuItem(T("Show/hide Explorer", "Показать / скрыть обозреватель"), Props.ToggleExplorer),
            MenuItem(T("Show/hide Inspector", "Показать / скрыть инспектор"), Props.ToggleInspector)),
        Menu(T("Help", "Справка"),
            MenuItem(T("UIv2 status and limits", "Состояние и ограничения UIv2"), () => Props.Navigate(WorkbenchView.Diagnostics)),
            MenuItem(T("Welcome & setup", "Введение и настройка"), Props.OpenSetup))
        );
    }
}

