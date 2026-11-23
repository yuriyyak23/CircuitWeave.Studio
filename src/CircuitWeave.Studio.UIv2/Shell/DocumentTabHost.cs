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

/// <summary>Native document strip with a model-driven content region.</summary>
internal sealed class DocumentTabHost : Component<DocumentTabProps>
{
    private (DocumentWorkspace Workspace, int SourceIndex)? _drag;
    private long _tabStripGeneration;
    private long _focusRequestGeneration;
    private string? _lastFocusIdentity;
    private bool _focusPending = true;
    private bool _initialActivationAttempted;
    private Microsoft.UI.Xaml.Controls.TabViewItem? _pendingFocusTab;
    private Microsoft.UI.Xaml.RoutedEventHandler? _pendingFocusLoadedHandler;

    public override Element Render()
    {
        DocumentWorkspace docs = Props.Workspace;
        ArtifactTabState artifacts = docs.Artifacts;
        (long generation, Action<long> setGeneration) = UseState(0L);
        (bool showSplit, Action<bool> setShowSplit) = UseState(false);
        bool isWindowActive = UseIsActive();
        var tabRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TabView>();
        bool CanUseNativeIndex() => _drag is null && generation == _tabStripGeneration &&
            ReferenceEquals(docs, Props.Workspace);
        async Task FocusSelectedAsync(long request, int selectedIndex)
        {
            if (request != Volatile.Read(ref _focusRequestGeneration) ||
                tabRef.Current is not { } tabView) return;

            Microsoft.UI.Xaml.DependencyObject focusTarget =
                tabView.TabItems.ElementAtOrDefault(selectedIndex)
                    is Microsoft.UI.Xaml.Controls.TabViewItem selectedTab
                        ? selectedTab : tabView;
            if (focusTarget is Microsoft.UI.Xaml.Controls.TabViewItem unloadedTab &&
                !unloadedTab.IsLoaded)
            {
                CancelPendingFocusWait();
                Microsoft.UI.Xaml.RoutedEventHandler? loadedHandler = null;
                loadedHandler = (_, _) =>
                {
                    unloadedTab.Loaded -= loadedHandler;
                    if (ReferenceEquals(_pendingFocusLoadedHandler, loadedHandler))
                    {
                        _pendingFocusTab = null;
                        _pendingFocusLoadedHandler = null;
                    }
                    if (request == Volatile.Read(ref _focusRequestGeneration))
                        _ = FocusSelectedAsync(request, selectedIndex);
                };
                _pendingFocusTab = unloadedTab;
                _pendingFocusLoadedHandler = loadedHandler;
                unloadedTab.Loaded += loadedHandler;
                return;
            }
            Microsoft.UI.Xaml.Input.FocusMovementResult result =
                await Microsoft.UI.Xaml.Input.FocusManager.TryFocusAsync(
                    focusTarget, Microsoft.UI.Xaml.FocusState.Programmatic);
            if (request != Volatile.Read(ref _focusRequestGeneration)) return;
            // Succeeded means the target can receive focus; it does not prove
            // that the native focused element actually moved. In particular,
            // focusing the TabView itself reports a generic root pane to UIA.
            // Keep the request pending when the selected header did not become
            // the real focus target so the active document can own restoration.
            Microsoft.UI.Xaml.DependencyObject? focused =
                Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(tabView.XamlRoot)
                    as Microsoft.UI.Xaml.DependencyObject;
            if (result.Succeeded && IsWithin(focusTarget, focused))
                _focusPending = false;
        }
        static bool IsWithin(Microsoft.UI.Xaml.DependencyObject expected,
            Microsoft.UI.Xaml.DependencyObject? focused)
        {
            for (Microsoft.UI.Xaml.DependencyObject? current = focused; current is not null;
                current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
                if (ReferenceEquals(current, expected)) return true;
            return false;
        }
        void CancelPendingFocusWait()
        {
            if (_pendingFocusTab is { } pendingTab &&
                _pendingFocusLoadedHandler is { } loadedHandler)
                pendingTab.Loaded -= loadedHandler;
            _pendingFocusTab = null;
            _pendingFocusLoadedHandler = null;
        }
        void QueueFocus(long request, int selectedIndex)
        {
            CancelPendingFocusWait();
            ReactorApp.UIDispatcher?.TryEnqueue(() =>
            {
                if (request != Volatile.Read(ref _focusRequestGeneration)) return;
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    _ = FocusSelectedAsync(request, selectedIndex));
            });
        }

        string focusIdentity = $"{docs.Active}:{docs.ActiveArtifact}:{docs.SelectedTabIndex}";

        // Keep a failed focus request pending until the owning window is active
        // again. Selection changes request focus; ordinary window restoration
        // does not steal focus after the initial activation retry has completed.
        UseEffect(() =>
        {
            long request = Interlocked.Increment(ref _focusRequestGeneration);
            bool selectionChanged = !string.Equals(_lastFocusIdentity, focusIdentity,
                StringComparison.Ordinal);
            if (selectionChanged)
            {
                _lastFocusIdentity = focusIdentity;
                _focusPending = true;
            }
            bool initialActivation = isWindowActive && !_initialActivationAttempted;
            if (initialActivation) _initialActivationAttempted = true;
            if (!isWindowActive || (!_focusPending && !selectionChanged && !initialActivation))
                return;

            // Stage pages own their focus restoration. Moving focus back to
            // the TabView here overrides page-level targets and reports the
            // generic shell pane to UIA (notably for Project Overview).
            if (docs.ActiveArtifact is null) return;

            QueueFocus(request, docs.SelectedTabIndex);
        },
            focusIdentity, generation, isWindowActive);

        TabViewItemData[] stages = docs.Tabs.Select(view =>
            Tab(StageCatalog.Label(view), Empty()) with
            {
                IsClosable = view != WorkbenchView.Overview
            }).ToArray();
        TabViewItemData[] opened = artifacts.Tabs.Select(tab =>
            Tab(tab.Key.ArtifactId.Length <= 36 ? tab.Key.ArtifactId + " · " + tab.Key.ViewKind :
                    tab.Key.ArtifactId[..36] + "… · " + tab.Key.ViewKind,
                Empty()) with
            {
                IsClosable = !tab.Pinned
            }).ToArray();
        int selected = docs.SelectedTabIndex;

        Element tabView = (TabView([.. stages, .. opened]) with
        {
            SelectedIndex = selected,
            CanDragTabs = true,
            CanReorderTabs = true,
            AllowDropTabs = false,
            OnSelectedIndexChanged = i =>
            {
                if (!CanUseNativeIndex() || i == selected) return;
                var target = docs.TabAt(i);
                if (target.Stage is { } stage) Props.Activate(stage);
                else if (target.Artifact is { } artifact) Props.ActivateArtifact(artifact);
            },
            OnTabCloseRequested = i =>
            {
                if (!CanUseNativeIndex()) return;
                var target = docs.TabAt(i);
                if (target.Stage is { } stage) Props.Close(stage);
                else if (target.Artifact is { } artifact) Props.CloseArtifact(artifact);
            },
            OnTabDragStarting = i =>
            {
                if (CanUseNativeIndex()) _drag = (docs, i);
            },
            OnTabDragCompleted = (i, outside) =>
            {
                if (generation != _tabStripGeneration || _drag is not { } drag) return;
                var move = drag.Workspace.ResolveArtifactDrop(Props.Workspace,
                    drag.SourceIndex, i, outside);
                _drag = null;

                // WinUI can reorder its own items before it reports completion.
                // Rebuild the strip from the model and reject callbacks from its old items.
                setGeneration(++_tabStripGeneration);
                if (move is { } target) Props.MoveArtifact(target.Key, target.Index);
            }
        }).VAlign(VerticalAlignment.Top).IsTabStop(true)
            .AutomationName("Engineering document tabs")
            .Ref(tabRef).WithKey("document-tab-strip:" + generation);

        Element actions = HStack(7,
            docs.ActiveArtifact is { } current
                ? Button(artifacts.Tabs.FirstOrDefault(t => t.Key == current)?.Pinned == true
                    ? "Unpin artifact" : "Pin artifact", () => Props.TogglePin(current))
                    .AutomationName("Pin or unpin exact artifact tab")
                : Empty(),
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

        // WinUI selects the header immediately. Keep the document out of its
        // ContentPresenter so a selection does not swap in an unmounted body.
        Element primary = Props.ActiveContent.WithKey(docs.ActiveArtifact is { } active
            ? "artifact:" + active
            : "stage:" + docs.Active);
        Element contents = Props.SecondaryContent is not null
            ? Grid(columns: [GridSize.Star(), showSplit ? GridSize.Star() : GridSize.Px(0)],
                rows: [GridSize.Star()],
                primary.Grid(row: 0, column: 0),
                (showSplit ? Border(ScrollView(VStack(5,
                    TextBlock("SECONDARY · independent selection").Bold().FontSize(12),
                    Props.SecondaryContent
                ))) : Empty()).Grid(row: 0, column: 1))
            : primary;
        return Grid(columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Auto, GridSize.Star()],
            actions.Grid(row: 1, column: 0),
            Grid(columns: [GridSize.Star(), GridSize.Auto], rows: [GridSize.Auto],
                tabView.Grid(row: 0, column: 0),
                Button("\uE8A7", Props.ToggleSplit)
                    .FontFamily(new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"))
                    .ToolTip(Props.SecondaryContent is null ? "Split document" : "Close split")
                    .AutomationName(Props.SecondaryContent is null ? "Split document" : "Close split")
                    .Grid(row: 0, column: 1)).Grid(row: 0, column: 0),
            contents.Grid(row: 2, column: 0))
            .OnSizeChanged((_, args) =>
            {
                // Measure the document host after the shell's side panes take their space.
                // Leave the selected documents in the workspace model.
                bool fits = args.NewSize.Width >= 760;
                if (fits != showSplit)
                    setShowSplit(fits);
            });
    }
}
