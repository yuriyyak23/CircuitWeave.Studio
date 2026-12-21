using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Windows.System;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal enum ShellPaletteMode { Closed, QuickOpen, Commands }

internal sealed record ShellPaletteProps(
    ShellPaletteMode Mode,
    string Query,
    Action<string> SetQuery,
    Action<WorkbenchView> Navigate,
    Action<StudioCommandId> Execute,
    Action Close,
    bool HasProject,
    bool Loading,
    UiLanguage Language);

/// <summary>Bounded allowlisted UI routes/commands; no arbitrary project or tool commands.</summary>
internal sealed class ShellPalettePanel : Component<ShellPaletteProps>
{
    public override Element Render()
    {
        (Microsoft.UI.Reactor.Input.ElementRef? searchRef, Action? focusSearch) = this.UseElementFocus();
        UseEffect(() => focusSearch(), Props.Mode);

        string T(string en, string ru) => UiStrings.Label(en, ru, Props.Language);
        IReadOnlyList<WorkbenchView> routes = Props.Mode == ShellPaletteMode.QuickOpen
            ? CommandPaletteIndex.Find(Props.Query, Props.Language)
                .Take(CommandPaletteIndex.VisibleResultLimit).ToArray() : [];
        IReadOnlyList<StudioCommandId> commands = Props.Mode == ShellPaletteMode.Commands
            ? CommandPaletteIndex.FindVisibleCommands(Props.Query, Props.Language) : [];

        bool Enabled(StudioCommandId command) =>
            CommandPaletteIndex.IsPresentationEnabled(command, Props.HasProject, Props.Loading);

        void ExecuteIfEnabled(StudioCommandId command)
        {
            if (Enabled(command)) Props.Execute(command);
        }

        void EnterFirst(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            if (args.Key == VirtualKey.Escape)
            {
                Props.Close();
                args.Handled = true;
            }
            else if (args.Key == VirtualKey.Enter)
            {
                if (Props.Mode == ShellPaletteMode.QuickOpen && routes.Count != 0)
                {
                    Props.Navigate(routes[0]);
                    args.Handled = true;
                }
                else if (Props.Mode == ShellPaletteMode.Commands)
                {
                    StudioCommandId? first = CommandPaletteIndex.FirstEnabledVisibleCommand(
                        commands, Props.HasProject, Props.Loading);
                    if (first is { } command) ExecuteIfEnabled(command);
                    args.Handled = true;
                }
            }
        }

        return Border(VStack(7,
            HStack(8,
                TextBlock(Props.Mode == ShellPaletteMode.QuickOpen
                    ? T("Quick Open · published workspaces", "Быстрое открытие · опубликованные области") : T("UI Commands · read-only shell", "Команды интерфейса · только чтение"))
                    .Bold().FontSize(15),
                Button(T("Close (Esc)", "Закрыть (Esc)"), Props.Close).AutomationName(T("Close quick navigation", "Закрыть быструю навигацию"))
            ),
            TextBox(Props.Query,
                value => Props.SetQuery(value.Length > 128 ? value[..128] : value),
                placeholderText: Props.Mode == ShellPaletteMode.QuickOpen
                    ? T("Search stage or utility view", "Найти этап или служебную область") : T("Search permitted Studio UI action", "Найти доступную команду Studio"))
                .MinHeight(35)
                .AutomationName(T("Search quick navigation; Enter selects first match", "Поиск быстрой навигации; Enter выбирает первый доступный результат"))
                .HelpText(T("Enter selects the first enabled visible match. Only existing Studio views and UI actions are searchable; no file or process search.", "Enter выбирает первый доступный видимый результат. Поиск только по областям и командам Studio, без поиска файлов или процессов."))
                .OnKeyDown(EnterFirst).Ref(searchRef),
            ScrollView(VStack(3,
                Props.Mode == ShellPaletteMode.QuickOpen
                    ? ForEach(routes, view =>
                        Button(CommandPaletteIndex.RouteLabel(view, Props.Language), () => Props.Navigate(view))
                            .AutomationName(T("Open read-only workspace ", "Открыть область только для чтения ") +
                                CommandPaletteIndex.RouteLabel(view, Props.Language))
                            .WithKey(view.ToString()))
                    : ForEach(commands, cmd =>
                        Button(StudioCommandDescriptions.Name(cmd, Props.Language), () => ExecuteIfEnabled(cmd))
                            .IsEnabled(Enabled(cmd))
                            .AutomationName(T("Perform UI action ", "Выполнить команду интерфейса ") +
                                StudioCommandDescriptions.Name(cmd, Props.Language))
                            .WithKey(cmd.ToString())),
                routes.Count == 0 && commands.Count == 0
                    ? TextBlock(T("No matching UI routes or commands. No source files or tool binaries were searched.", "Нет подходящих областей или команд. Поиск исходников и инструментов не выполнялся."))
                        .FontSize(12).Opacity(0.7)
                    : Empty()
            )).Height(160),
            TextBlock(T("Navigation only · published data remains unqualified · no implicit EDA launch", "Только навигация · данные не квалифицированы · без неявного запуска EDA"))
                .FontSize(11).Opacity(0.7)
        ).Padding(9)).Background(Theme.CardBackground)
            .AutomationName(T("Studio quick navigation panel", "Панель быстрой навигации Studio"));
    }
}
