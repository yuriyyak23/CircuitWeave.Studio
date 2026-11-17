using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record DocumentTabProps(
    DocumentWorkspace Workspace, Element ActiveContent, Element? SecondaryContent,
    Action<WorkbenchView> Activate, Action<WorkbenchView> Close,
    Action<ArtifactDocumentIdentity> ActivateArtifact,
    Action<ArtifactDocumentIdentity> CloseArtifact,
    Action<ArtifactDocumentIdentity> TogglePin,
    Action<ArtifactDocumentIdentity, int> MoveArtifact,
    Action ToggleSplit, Action<ArtifactDocumentIdentity> ShowSecondary);

/// <summary>One native TabView for existing stages and separately SHA-bound artifacts.</summary>
internal sealed class DocumentTabHost : Component<DocumentTabProps>
{
    private ArtifactDocumentIdentity? _draggedArtifact;

    public override Element Render()
    {
        DocumentWorkspace docs = Props.Workspace;
        ArtifactTabState artifacts = docs.Artifacts;
        var (tabRef, focusTabs) = this.UseElementFocus();
        // Restore a keyboard target after a selected tab is changed or restored.
        // Native UIA/keyboard behavior remains a separate Windows acceptance gate.
        UseEffect(() => focusTabs(),
            docs.Revision, docs.Active.ToString(), docs.ActiveArtifact?.ToString() ?? "");

        TabViewItemData[] stages = docs.Tabs.Select(view =>
            Tab(StageCatalog.Label(view),
                docs.ActiveArtifact is null && view == docs.Active
                    ? Props.ActiveContent
                    : TextBlock("Inactive stage").Padding(12)) with
            {
                IsClosable = view != WorkbenchView.Overview
            }).ToArray();
        TabViewItemData[] opened = artifacts.Tabs.Select(tab =>
            Tab(tab.Key.ArtifactId.Length <= 36 ? tab.Key.ArtifactId + " · " + tab.Key.ViewKind :
                    tab.Key.ArtifactId[..36] + "… · " + tab.Key.ViewKind,
                docs.ActiveArtifact == tab.Key
                    ? Props.ActiveContent : TextBlock("Inactive artifact").Padding(12)) with
            {
                IsClosable = !tab.Pinned
            }).ToArray();
        int selected = docs.ActiveArtifact is { } key
            ? docs.Tabs.Count + artifacts.Tabs.ToList().FindIndex(t => t.Key == key)
            : docs.Tabs.ToList().IndexOf(docs.Active);

        Element tabView = (TabView([.. stages, .. opened]) with
        {
            SelectedIndex = Math.Max(0, selected),
            CanDragTabs = true,
            CanReorderTabs = true,
            AllowDropTabs = false,
            OnSelectedIndexChanged = i =>
            {
                if (_draggedArtifact is not null) return;
                if (i >= 0 && i < docs.Tabs.Count) Props.Activate(docs.Tabs[i]);
                else if (i >= docs.Tabs.Count && i < docs.Tabs.Count + artifacts.Tabs.Count)
                    Props.ActivateArtifact(artifacts.Tabs[i - docs.Tabs.Count].Key);
            },
            OnTabCloseRequested = i =>
            {
                if (i >= 0 && i < docs.Tabs.Count) Props.Close(docs.Tabs[i]);
                else if (i >= docs.Tabs.Count && i < docs.Tabs.Count + artifacts.Tabs.Count)
                    Props.CloseArtifact(artifacts.Tabs[i - docs.Tabs.Count].Key);
            },
            OnTabDragStarting = i =>
            {
                _draggedArtifact = i >= docs.Tabs.Count &&
                    i < docs.Tabs.Count + artifacts.Tabs.Count
                    ? artifacts.Tabs[i - docs.Tabs.Count].Key : null;
            },
            OnTabDragCompleted = (i, outside) =>
            {
                ArtifactDocumentIdentity? dragged = _draggedArtifact;
                _draggedArtifact = null;
                if (!outside && dragged is not null && i >= docs.Tabs.Count &&
                    i < docs.Tabs.Count + artifacts.Tabs.Count)
                    Props.MoveArtifact(dragged, i - docs.Tabs.Count);
            }
        }).VAlign(VerticalAlignment.Stretch).AutomationName("Engineering document tabs")
            .Ref(tabRef);

        Element actions = HStack(7,
            docs.ActiveArtifact is { } current
                ? Button(artifacts.Tabs.FirstOrDefault(t => t.Key == current)?.Pinned == true
                    ? "Unpin artifact" : "Pin artifact", () => Props.TogglePin(current))
                    .AutomationName("Pin or unpin exact artifact tab")
                : Empty(),
            Button(artifacts.Split ? "Close split" : "Split document",
                Props.ToggleSplit).AutomationName("Toggle independent artifact split"),
            artifacts.Tabs.Count < 2
                ? Empty()
                : ScrollView(HStack(4,
                    ForEach(artifacts.Tabs.Where(t => t.Key != docs.ActiveArtifact),
                        t => Button("Secondary: " + t.Key.ArtifactId,
                            () => Props.ShowSecondary(t.Key))
                            .AutomationName("Show secondary artifact " + t.Key.ArtifactId)
                            .WithKey(t.Key.ToString()))
                )).Height(40)
        ).Padding(4);

        Element contents = artifacts.Split && Props.SecondaryContent is not null
            ? Grid(columns: [GridSize.Star(), GridSize.Star()],
                rows: [GridSize.Star()],
                tabView.Grid(row: 0, column: 0),
                Border(ScrollView(VStack(5,
                    TextBlock("SECONDARY · independent selection").Bold().FontSize(12),
                    Props.SecondaryContent
                ))).Grid(row: 0, column: 1))
            : tabView;
        return Grid(rows: [GridSize.Auto, GridSize.Star()],
            columns: [GridSize.Star()],
            actions.Grid(row: 0, column: 0),
            contents.Grid(row: 1, column: 0));
    }
}
