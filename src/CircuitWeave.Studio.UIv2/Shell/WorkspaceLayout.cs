using CircuitWeave.Studio.UIv2.DesignSystem;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record WorkspaceLayoutProps(
    Element Menu, Element Toolbar, Element Explorer, Element Documents,
    Element Inspector, Element Output, Element Status,
    bool ShowExplorer, bool ShowInspector, bool ShowOutput,
    Action<object, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs> PreviewKeyDown);

/// <summary>Conventional desktop IDE layout; no extra nested ActivityBar/breadcrumb toolbar.</summary>
internal sealed class WorkspaceLayout : Component<WorkspaceLayoutProps>
{
    public override Element Render()
    {
        Element content = Grid(
            columns: [
                GridSize.Px(Props.ShowExplorer ? UiTokens.ExplorerWidth : 0),
                GridSize.Star(),
                GridSize.Px(Props.ShowInspector ? UiTokens.InspectorWidth : 0)
            ],
            rows: [GridSize.Star()],
            Props.ShowExplorer ? Border(Props.Explorer).Background(Theme.CardBackground)
                .Grid(row:0,column:0) : Empty(),
            Props.Documents.Grid(row:0,column:1),
            Props.ShowInspector ? Border(Props.Inspector).Background(Theme.CardBackground)
                .Grid(row:0,column:2) : Empty()
        );

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto,GridSize.Auto,GridSize.Star(),
                GridSize.Px(Props.ShowOutput ? UiTokens.BottomHeight : 0),GridSize.Auto],
            Props.Menu.Grid(row:0,column:0),
            Props.Toolbar.Grid(row:1,column:0),
            content.Grid(row:2,column:0),
            Props.ShowOutput ? Border(Props.Output).Background(Theme.CardBackground)
                .Grid(row:3,column:0) : Empty(),
            Props.Status.Grid(row:4,column:0)
        ).OnPreviewKeyDown(Props.PreviewKeyDown);
    }
}

