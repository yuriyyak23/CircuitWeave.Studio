using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Commands;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;
using Windows.Foundation;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record WorkspaceLayoutProps(
    Element Menu, Element Explorer, Element Documents,
    Element Inspector, Element Output, Element Status,
    UiLayoutState Layout,
    Element Palette, bool PaletteVisible, Action<WorkspaceShortcut> Shortcut,
    Action<UiLayoutState> SetLayout, ElementTheme RequestedTheme, UiLanguage Language,
    Element? Toolbar = null);

/// <summary>Conventional desktop IDE layout: one menu, one toolbar and one document host.</summary>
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
            Point position = args.GetCurrentPoint(null).Position;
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

        void OnKeyDown(object sender, KeyRoutedEventArgs args)
        {
            int step = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                & CoreVirtualKeyStates.Down) != 0 ? 32 : 8;
            bool horizontal = pane == UiLayoutPane.Output;
            int delta = args.Key switch
            {
                VirtualKey.Left when !horizontal => -step,
                VirtualKey.Right when !horizontal => step,
                VirtualKey.Up when horizontal => -step,
                VirtualKey.Down when horizontal => step,
                _ => 0
            };
            bool min = args.Key == VirtualKey.Home;
            bool max = args.Key == VirtualKey.End;
            if (delta == 0 && !min && !max) return;
            if (pane is UiLayoutPane.Inspector or UiLayoutPane.Output) delta = -delta;
            UiLayoutState next = Props.Layout.ResizePaneByKeyboard(pane, delta, min, max);
            if (next != Props.Layout) Props.SetLayout(next);
            args.Handled = true;
        }

        double minimum = pane switch
        {
            UiLayoutPane.Explorer => 200,
            UiLayoutPane.Inspector => 220,
            _ => 96
        };
        double maximum = pane == UiLayoutPane.Output ? 400 : 480;
        return Border(Empty()).Background(Theme.DividerStroke).IsTabStop(true)
            .AutomationName(WorkspaceLayoutUiStrings.ResizeAutomationName(pane, Props.Language))
            .Semantics(role: "slider", value: $"{size} DIP",
                rangeValue: size, rangeMin: minimum, rangeMax: maximum)
            .HelpText(WorkspaceLayoutUiStrings.ResizeHelpText(pane, Props.Language))
            .OnKeyDown(OnKeyDown)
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
        (double viewportWidth, Action<double> setViewportWidth) = UseState(double.PositiveInfinity);
        (UiLayoutPane? narrowSelection, Action<UiLayoutPane?> setNarrowSelection) = UseState<UiLayoutPane?>(null);
        bool narrow = WorkspaceViewportProjection.IsNarrow(viewportWidth);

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
        bool explorerVisible = WorkspaceViewportProjection.IsPaneVisible(
            UiLayoutPane.Explorer, viewportWidth, layout, narrowSelection);
        bool inspectorVisible = WorkspaceViewportProjection.IsPaneVisible(
            UiLayoutPane.Inspector, viewportWidth, layout, narrowSelection);
        bool outputVisible = !narrow && layout.OutputVisible;

        Element narrowPaneTabs = narrow
            ? VStack(3,
                TextBlock(WorkspaceLayoutUiStrings.NarrowModeHelp(Props.Language))
                    .FontSize(11).AutomationName(WorkspaceLayoutUiStrings.NarrowModeHelp(Props.Language)),
                HStack(4, new UiLayoutPane?[] { null, UiLayoutPane.Explorer, UiLayoutPane.Inspector, UiLayoutPane.Output }
                    .Select(pane => Button((narrowSelection == pane ? "✓ " : "") +
                            WorkspaceLayoutUiStrings.NarrowPaneName(pane, Props.Language),
                        () => setNarrowSelection(pane))
                        .AutomationName(WorkspaceLayoutUiStrings.NarrowPaneAutomationName(
                            pane, narrowSelection == pane, Props.Language))
                        .WithKey(pane?.ToString() ?? "Documents"))
                    .ToArray())
            ).Padding(4)
            : Empty();

        Element center = narrowSelection switch
        {
            UiLayoutPane.Explorer when narrow => Props.Explorer,
            UiLayoutPane.Inspector when narrow => Props.Inspector,
            UiLayoutPane.Output when narrow => Props.Output,
            _ => Props.Documents
        };

        Element content = Grid(
            columns: [
                GridSize.Px(explorerVisible && !narrow ? layout.ExplorerWidth : 0),
                GridSize.Px(explorerVisible && !narrow ? HandleSize : 0),
                GridSize.Star(),
                GridSize.Px(inspectorVisible && !narrow ? HandleSize : 0),
                GridSize.Px(inspectorVisible && !narrow ? layout.InspectorWidth : 0)
            ],
            rows: [GridSize.Star()],
            explorerVisible && !narrow ? Border(Props.Explorer).Background(Theme.CardBackground)
                .Grid(row:0,column:0) : Empty(),
            explorerVisible && !narrow ? ResizeHandle(UiLayoutPane.Explorer, layout.ExplorerWidth)
                .Grid(row:0,column:1) : Empty(),
            center.Grid(row:0,column:2),
            inspectorVisible && !narrow ? ResizeHandle(UiLayoutPane.Inspector, layout.InspectorWidth)
                .Grid(row:0,column:3) : Empty(),
            inspectorVisible && !narrow ? Border(Props.Inspector).Background(Theme.CardBackground)
                .Grid(row:0,column:4) : Empty()
        );

        Element responsiveContent = narrow
            ? Grid(columns: [GridSize.Star()], rows: [GridSize.Auto, GridSize.Star()],
                narrowPaneTabs.Grid(row: 0, column: 0),
                content.Grid(row: 1, column: 0))
            : content;

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto,GridSize.Auto,GridSize.Auto,GridSize.Star(),
                GridSize.Px(outputVisible ? HandleSize : 0),
                GridSize.Px(outputVisible ? layout.OutputHeight : 0),GridSize.Auto],
            Props.Menu.Grid(row:0,column:0),
            Props.Toolbar is { } toolbar ? toolbar.Grid(row:1,column:0) : Empty(),
            Props.PaletteVisible ? Props.Palette.Grid(row:2,column:0) : Empty(),
            responsiveContent.Grid(row:3,column:0),
            outputVisible ? ResizeHandle(UiLayoutPane.Output, layout.OutputHeight)
                .Grid(row:4,column:0) : Empty(),
            outputVisible ? Border(Props.Output).Background(Theme.CardBackground)
                .Grid(row:5,column:0) : Empty(),
            Props.Status.Grid(row:6,column:0)
        ).RequestedTheme(Props.RequestedTheme)
            .Background(Theme.SolidBackground)
            .OnPreviewKeyDown(OnPreviewShortcut)
            .OnSizeChanged((_, args) =>
            {
                double nextWidth = args.NewSize.Width;
                if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                    setViewportWidth(nextWidth);
            });
    }
}

