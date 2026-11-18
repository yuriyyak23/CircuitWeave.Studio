using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Commands;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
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
    Element Palette, bool PaletteVisible, Action<WorkspaceShortcut> Shortcut,
    Action<UiLayoutState> SetLayout, ElementTheme RequestedTheme);

/// <summary>Conventional desktop IDE layout; no extra nested ActivityBar/breadcrumb toolbar.</summary>
internal sealed class WorkspaceLayout : Component<WorkspaceLayoutProps>
{
    private const int HandleSize = 8;
    private sealed record PaneDrag(UIElement Handle, uint PointerId, double Origin, int Size);
    private PaneDrag? _drag;

    private Element ResizeHandle(UiLayoutPane pane, int size)
    {
        double Coordinate(PointerRoutedEventArgs args)
        {
            // Root coordinates are DIPs and stay fixed while the divider moves.
            var position = args.GetCurrentPoint(null).Position;
            return pane == UiLayoutPane.Output ? position.Y : position.X;
        }

        bool OwnsPointer(object sender, PointerRoutedEventArgs args) =>
            _drag is { } drag && ReferenceEquals(drag.Handle, sender) &&
            drag.PointerId == args.Pointer.PointerId;

        void Move(object sender, PointerRoutedEventArgs args)
        {
            if (!OwnsPointer(sender, args) || _drag is not { } drag ||
                drag.Handle.PointerCaptures?.Any(pointer => pointer.PointerId == drag.PointerId) != true)
                return;
            UiLayoutState layout = Props.Layout;
            UiLayoutState next = layout.ResizePane(pane, drag.Size, Coordinate(args) - drag.Origin);
            if (next != layout)
                Props.SetLayout(next);
            args.Handled = true;
        }

        void End(object sender, PointerRoutedEventArgs args)
        {
            if (!OwnsPointer(sender, args))
                return;
            _drag = null;
            ((UIElement)sender).ReleasePointerCapture(args.Pointer);
            args.Handled = true;
        }

        return Border(Empty()).Background(Theme.DividerStroke)
            .AutomationName($"Resize {pane}")
            .OnPointerPressed((sender, args) =>
            {
                if (sender is not UIElement handle ||
                    !args.GetCurrentPoint(null).Properties.IsLeftButtonPressed)
                    return;
                if (_drag is { } active &&
                    active.Handle.PointerCaptures?.Any(pointer => pointer.PointerId == active.PointerId) == true)
                    return;
                if (!handle.CapturePointer(args.Pointer))
                    return;
                _drag = new(handle, args.Pointer.PointerId, Coordinate(args), size);
                args.Handled = true;
            })
            .OnPointerMoved(Move)
            .OnPointerReleased((sender, args) => { Move(sender, args); End(sender, args); })
            .OnPointerCanceled(End)
            .OnPointerCaptureLost((sender, args) =>
            {
                if (OwnsPointer(sender, args))
                    _drag = null;
            });
    }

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

        UiLayoutState layout = Props.Layout.Normalize();
        Element content = Grid(
            columns: [
                GridSize.Px(layout.ExplorerVisible ? layout.ExplorerWidth : 0),
                GridSize.Px(layout.ExplorerVisible ? HandleSize : 0),
                GridSize.Star(),
                GridSize.Px(layout.InspectorVisible ? HandleSize : 0),
                GridSize.Px(layout.InspectorVisible ? layout.InspectorWidth : 0)
            ],
            rows: [GridSize.Star()],
            layout.ExplorerVisible ? Border(Props.Explorer).Background(Theme.CardBackground)
                .Grid(row:0,column:0) : Empty(),
            layout.ExplorerVisible ? ResizeHandle(UiLayoutPane.Explorer, layout.ExplorerWidth)
                .Grid(row:0,column:1) : Empty(),
            Props.Documents.Grid(row:0,column:2),
            layout.InspectorVisible ? ResizeHandle(UiLayoutPane.Inspector, layout.InspectorWidth)
                .Grid(row:0,column:3) : Empty(),
            layout.InspectorVisible ? Border(Props.Inspector).Background(Theme.CardBackground)
                .Grid(row:0,column:4) : Empty()
        );

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto,GridSize.Auto,GridSize.Auto,GridSize.Star(),
                GridSize.Px(layout.OutputVisible ? HandleSize : 0),
                GridSize.Px(layout.OutputVisible ? layout.OutputHeight : 0),GridSize.Auto],
            Props.Menu.Grid(row:0,column:0),
            Props.Toolbar.Grid(row:1,column:0),
            Props.PaletteVisible ? Props.Palette.Grid(row:2,column:0) : Empty(),
            content.Grid(row:3,column:0),
            layout.OutputVisible ? ResizeHandle(UiLayoutPane.Output, layout.OutputHeight)
                .Grid(row:4,column:0) : Empty(),
            layout.OutputVisible ? Border(Props.Output).Background(Theme.CardBackground)
                .Grid(row:5,column:0) : Empty(),
            Props.Status.Grid(row:6,column:0)
        ).RequestedTheme(Props.RequestedTheme)
            .Background(Theme.SolidBackground)
            .OnPreviewKeyDown(OnPreviewShortcut);
    }
}

