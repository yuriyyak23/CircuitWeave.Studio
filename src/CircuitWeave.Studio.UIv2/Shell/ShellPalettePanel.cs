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
        var (searchRef, focusSearch) = this.UseElementFocus();
        UseEffect(() => focusSearch(), Props.Mode);

        IReadOnlyList<WorkbenchView> routes = Props.Mode == ShellPaletteMode.QuickOpen
            ? CommandPaletteIndex.Find(Props.Query) : [];
        IReadOnlyList<StudioCommandId> commands = Props.Mode == ShellPaletteMode.Commands
            ? CommandPaletteIndex.FindCommands(Props.Query, Props.Language) : [];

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
                else if (Props.Mode == ShellPaletteMode.Commands && commands.Count != 0)
                {
                    Props.Execute(commands[0]);
                    args.Handled = true;
                }
            }
        }

        return Border(VStack(7,
            HStack(8,
                TextBlock(Props.Mode == ShellPaletteMode.QuickOpen
                    ? "Quick Open · published workspaces" : "UI Commands · read-only shell")
                    .Bold().FontSize(15),
                Button("Close (Esc)", Props.Close).AutomationName("Close quick navigation")
            ),
            TextBox(Props.Query,
                value => Props.SetQuery(value.Length > 128 ? value[..128] : value),
                placeholderText: Props.Mode == ShellPaletteMode.QuickOpen
                    ? "Search stage or utility view" : "Search permitted Studio UI action")
                .MinHeight(35)
                .AutomationName("Search quick navigation; Enter selects first match")
                .HelpText("Only existing Studio views and approved UI actions are searchable; no file or process search.")
                .OnKeyDown(EnterFirst).Ref(searchRef),
            ScrollView(VStack(3,
                Props.Mode == ShellPaletteMode.QuickOpen
                    ? ForEach(routes.Take(8), view =>
                        Button(StageCatalog.Label(view), () => Props.Navigate(view))
                            .AutomationName("Open read-only workspace " + StageCatalog.Label(view))
                            .WithKey(view.ToString()))
                    : ForEach(commands.Take(8), cmd =>
                        Button(StudioCommandDescriptions.Name(cmd, Props.Language), () => Props.Execute(cmd))
                            .IsEnabled(cmd != StudioCommandId.RefreshPublication ||
                                       Props.HasProject && !Props.Loading)
                            .AutomationName("Perform UI action " + StudioCommandDescriptions.Name(cmd))
                            .WithKey(cmd.ToString())),
                routes.Count == 0 && commands.Count == 0
                    ? TextBlock("No matching UI routes or commands. No source files or tool binaries were searched.")
                        .FontSize(12).Opacity(0.7)
                    : Empty()
            )).Height(160),
            TextBlock("Navigation only · published data remains unqualified · no implicit EDA launch")
                .FontSize(11).Opacity(0.7)
        ).Padding(9)).Background(Theme.CardBackground)
            .AutomationName("Studio quick navigation panel");
    }
}
