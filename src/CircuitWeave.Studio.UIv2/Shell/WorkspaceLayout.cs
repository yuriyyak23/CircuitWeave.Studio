using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Commands;
using Microsoft.UI.Input;
using Windows.System;
using Windows.UI.Core;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record WorkspaceLayoutProps(
    Element Menu, Element Toolbar, Element Explorer, Element Documents,
    Element Inspector, Element Output, Element Status,
    UiLayoutState Layout,
    Element Palette, bool PaletteVisible, Action<WorkspaceShortcut> Shortcut);

/// <summary>Conventional desktop IDE layout; no extra nested ActivityBar/breadcrumb toolbar.</summary>
internal sealed class WorkspaceLayout : Component<WorkspaceLayoutProps>
{
    public override Element Render()
    {
        void OnPreviewShortcut(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            bool ctrl = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                & CoreVirtualKeyStates.Down) != 0;
            bool shift = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                & CoreVirtualKeyStates.Down) != 0;
            bool alt = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu)
                & CoreVirtualKeyStates.Down) != 0;
            WorkspaceShortcut shortcut = WorkspaceShortcutIndex.Resolve(
                args.Key.ToString(), ctrl, shift, alt);
            if (shortcut == WorkspaceShortcut.None ||
                shortcut == WorkspaceShortcut.DismissPalette && !Props.PaletteVisible)
                return;
            Props.Shortcut(shortcut);
            args.Handled = true;
        }

        Element content = Grid(
            columns: [
                GridSize.Px(Props.Layout.ExplorerVisible ? Props.Layout.Normalize().ExplorerWidth : 0),
                GridSize.Star(),
                GridSize.Px(Props.Layout.InspectorVisible ? Props.Layout.Normalize().InspectorWidth : 0)
            ],
            rows: [GridSize.Star()],
            Props.Layout.ExplorerVisible ? Border(Props.Explorer).Background(Theme.CardBackground)
                .Grid(row:0,column:0) : Empty(),
            Props.Documents.Grid(row:0,column:1),
            Props.Layout.InspectorVisible ? Border(Props.Inspector).Background(Theme.CardBackground)
                .Grid(row:0,column:2) : Empty()
        );

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto,GridSize.Auto,GridSize.Auto,GridSize.Star(),
                GridSize.Px(Props.Layout.OutputVisible ? Props.Layout.Normalize().OutputHeight : 0),GridSize.Auto],
            Props.Menu.Grid(row:0,column:0),
            Props.Toolbar.Grid(row:1,column:0),
            Props.PaletteVisible ? Props.Palette.Grid(row:2,column:0) : Empty(),
            content.Grid(row:3,column:0),
            Props.Layout.OutputVisible ? Border(Props.Output).Background(Theme.CardBackground)
                .Grid(row:4,column:0) : Empty(),
            Props.Status.Grid(row:5,column:0)
        ).OnPreviewKeyDown(OnPreviewShortcut);
    }
}

