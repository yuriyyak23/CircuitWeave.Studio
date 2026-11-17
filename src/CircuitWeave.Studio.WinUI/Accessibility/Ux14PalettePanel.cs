using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Windows.System;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Accessibility;

internal enum Ux14PanelMode { QuickOpen, Commands, Find }

internal sealed record Ux14PaletteProps(
    Ux14PanelMode Mode,
    bool Russian,
    StudioGraphSnapshot Graph,
    string ActiveTab,
    Action<string> Activate,
    Action<string> Select,
    Action OpenProjectPicker,
    Action OpenSettings,
    Action ToggleExplorer,
    Action ToggleInspector,
    Action Close);

/// <summary>
/// Bounded keyboard-first shell panel, never a filesystem search, command
/// executor or implicit tool invocation. All navigation uses existing panels.
/// </summary>
internal sealed class Ux14PalettePanel : Component<Ux14PaletteProps>
{
    public override Element Render()
    {
        (string query, Action<string> setQuery) = UseState("");
        (Microsoft.UI.Reactor.Input.ElementRef? searchRef, Action? requestFocus) = this.UseElementFocus();
        UseEffect(() =>
        {
            setQuery("");
            requestFocus();
        }, Props.Mode);

        string L(string en, string ru) => Ux14ShellText.Label(en, ru, Props.Russian);
        bool MatchesCommand(string en, string ru) =>
            string.IsNullOrWhiteSpace(query) ||
            en.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            ru.Contains(query, StringComparison.OrdinalIgnoreCase);
        bool canFind = Props.ActiveTab is "Architecture" or "HWIR Graph";
        string[] panels = WorkbenchNavigation.AvailablePanels
            .Where(p => Ux14ShellText.Panel(p, Props.Russian).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        p.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(WorkbenchNavigation.AvailablePanels.Count).ToArray();
        StudioGraphNode[] nodes = Props.Mode == Ux14PanelMode.Find && canFind
            ? Props.Graph.Nodes.Where(n => n.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.Kind.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
                .Take(40).ToArray()
            : Array.Empty<StudioGraphNode>();

        void OnSearchKey(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            if (args.Key != VirtualKey.Enter) return;
            if (Props.Mode == Ux14PanelMode.QuickOpen && panels.Length > 0)
            {
                Props.Activate(panels[0]);
                args.Handled = true;
            }
            else if (Props.Mode == Ux14PanelMode.Find && nodes.Length > 0)
            {
                Props.Select(nodes[0].Id);
                Props.Close();
                args.Handled = true;
            }
        }

        return ScrollView(VStack(12,
            StudioVisuals.ViewHeader(
                Props.Mode switch
                {
                    Ux14PanelMode.QuickOpen => L("Quick Open — published views", "Быстрый переход — опубликованные представления"),
                    Ux14PanelMode.Commands => L("Command Palette — UI actions", "Палитра команд — действия интерфейса"),
                    _ => L("Find — accepted graph", "Поиск — принятый граф")
                },
                L("Read-only UI actions; no native process or file scan", "Только действия интерфейса; без запуска процессов и сканирования файлов"),
                StudioDisplayStatus.StructuralOnly, Props.Russian),
            TextBox(query, setQuery,
                placeholderText: Props.Mode switch
                {
                    Ux14PanelMode.Find => L("Node name, kind or exact ID", "Имя узла, тип или точный ID"),
                    Ux14PanelMode.QuickOpen => L("Search available views", "Поиск представления"),
                    _ => L("Filter UI commands", "Фильтр команд")
                })
                .AutomationName(L("Search available actions", "Поиск доступных действий"))
                .HelpText(L("Enter activates the first match. Tab moves through results. Escape closes.",
                    "Enter выбирает первый результат. Tab переходит по результатам. Escape закрывает."))
                .OnKeyDown(OnSearchKey).Ref(searchRef).MinHeight(40),
            Props.Mode == Ux14PanelMode.QuickOpen ? VStack(8,
                Button(L("Choose published studio.project.json using file picker…", "Выбрать опубликованный studio.project.json через диалог…"),
                    Props.OpenProjectPicker)
                    .AutomationName(L("Choose project using native file picker", "Выбрать проект через системный диалог"))
                    .MinHeight(40),
                ForEach(panels, name => Button(Ux14ShellText.Panel(name, Props.Russian),
                        () => Props.Activate(name))
                    .AutomationName(L("Open view: ", "Открыть представление: ") +
                        Ux14ShellText.Panel(name, Props.Russian))
                    .MinHeight(40).WithKey(name)),
                panels.Length == 0 ? StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                    L("No matching views", "Нет подходящих представлений"),
                    L("Only known Studio views are searchable; no filesystem indexing.",
                      "Доступны только известные представления Studio; файлы не индексируются.")) : Empty()
            ) : Empty(),
            Props.Mode == Ux14PanelMode.Commands ? VStack(8,
                MatchesCommand("Open project", "Открыть проект")
                    ? Button(L("Open project…", "Открыть проект…"), Props.OpenProjectPicker).MinHeight(40)
                        .AutomationName(L("Open project picker", "Диалог выбора проекта"))
                    : Empty(),
                MatchesCommand("Settings", "Настройки")
                    ? Button(L("Settings", "Настройки"), Props.OpenSettings).MinHeight(40)
                        .AutomationName(L("Open Studio settings", "Открыть настройки Studio"))
                    : Empty(),
                MatchesCommand("Toggle Project Explorer", "Показать или скрыть проводник")
                    ? Button(L("Toggle Project Explorer", "Показать или скрыть проводник"), Props.ToggleExplorer)
                        .MinHeight(40).AutomationName(L("Toggle Project Explorer visibility", "Изменить видимость проводника"))
                    : Empty(),
                MatchesCommand("Toggle Inspector", "Показать или скрыть инспектор")
                    ? Button(L("Toggle Inspector", "Показать или скрыть инспектор"), Props.ToggleInspector)
                        .MinHeight(40).AutomationName(L("Toggle inspector visibility", "Изменить видимость инспектора"))
                    : Empty(),
                TextBlock(L("These are UI-only commands; tool execution requires its own explicit consent.",
                    "Это только команды интерфейса; запуск инструмента требует отдельного согласия."))
                    .AutomationName(L("No external tool execution", "Без запуска внешних инструментов"))
            ) : Empty(),
            Props.Mode == Ux14PanelMode.Find ? VStack(8,
                canFind ? TextBlock(L("Up to 40 matching nodes from the accepted snapshot; structural only.",
                    "Не более 40 узлов принятого снимка; только структура."))
                    : StudioVisuals.EmptyState(StudioDisplayStatus.Unsupported,
                        L("Find is not available in this view", "Поиск недоступен в этом представлении"),
                        L("Use the view's own search control; no cross-artifact mapping is inferred.",
                          "Используйте поиск внутри представления; связи артефактов не угадываются.")),
                ForEach(nodes, node => Button(node.DisplayName + " · " + node.Kind + " · " + node.Id,
                        () => { Props.Select(node.Id); Props.Close(); })
                    .AutomationName(L("Select read-only graph node: ", "Выбрать узел графа только для чтения: ") +
                        node.DisplayName + " · " + node.Kind + " · ID " + node.Id +
                        L(" · structural only, no verification claim", " · только структура, не подтверждено"))
                    .MinHeight(40).WithKey(node.Id)),
                canFind && nodes.Length == 0 ? StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                    L("No matching nodes", "Узлы не найдены"),
                    L("No result is synthesized from names.", "Результаты не создаются по предположениям.")) : Empty()
            ) : Empty(),
            Button(L("Close (Escape)", "Закрыть (Escape)"), Props.Close)
                .AutomationName(L("Close quick panel and return to workspace",
                    "Закрыть панель и вернуться в рабочее пространство")).MinHeight(40)
        ).Padding(16));
    }
}
