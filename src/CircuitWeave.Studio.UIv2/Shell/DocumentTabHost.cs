using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
    private (StageTabKey? Stage, ArtifactDocumentIdentity? Artifact, int Index)? _lastFocusIdentity;
    private bool _focusPending = true;
    private bool _initialActivationAttempted;
    private Microsoft.UI.Xaml.Controls.TabViewItem? _pendingFocusTab;
    private Microsoft.UI.Xaml.RoutedEventHandler? _pendingFocusLoadedHandler;

    public override Element Render()
    {
        DocumentWorkspace docs = Props.Workspace;
        ArtifactTabState artifacts = docs.Artifacts;
        (long generation, Action<long> setGeneration) = UseState(0L);
        (int viewportWidth, Action<int> setViewportWidth) = UseState(0);
        (int preferredSplit, Action<int> setPreferredSplit) = UseState(DocumentSplitViewport.DefaultPercent);
        DocumentSplitViewport.Layout splitLayout = DocumentSplitViewport.Resolve(viewportWidth, preferredSplit);
        bool showSplit = splitLayout.Fits;
        bool isWindowActive = UseIsActive();
        ElementRef<TabView> tabRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TabView>();
        bool CanUseNativeIndex() => _drag is null && generation == _tabStripGeneration &&
            ReferenceEquals(docs, Props.Workspace);
        bool CanFocus(long request, int selectedIndex) =>
            isWindowActive && request == Volatile.Read(ref _focusRequestGeneration) &&
            generation == _tabStripGeneration && _drag is null &&
            string.Equals(Props.Workspace.ProjectId, docs.ProjectId, StringComparison.Ordinal) &&
            Props.Workspace.Revision == docs.Revision &&
            docs.ActiveArtifact is not null && Props.Workspace.ActiveArtifact == docs.ActiveArtifact &&
            Props.Workspace.SelectedTabIndex == selectedIndex;

        async Task FocusSelectedAsync(long request, int selectedIndex)
        {
            if (!CanFocus(request, selectedIndex) ||
                tabRef.Current is not { } tabView ||
                tabView.TabItems.ElementAtOrDefault(selectedIndex)
                    is not Microsoft.UI.Xaml.Controls.TabViewItem focusTarget) return;
            if (!focusTarget.IsLoaded)
            {
                Microsoft.UI.Xaml.Controls.TabViewItem unloadedTab = focusTarget;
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
                    if (CanFocus(request, selectedIndex))
                        _ = FocusSelectedAsync(request, selectedIndex);
                };
                _pendingFocusTab = unloadedTab;
                _pendingFocusLoadedHandler = loadedHandler;
                unloadedTab.Loaded += loadedHandler;
                return;
            }
            if (!tabView.IsLoaded || tabView.XamlRoot is null) return;
            Microsoft.UI.Xaml.Input.FocusMovementResult result;
            try
            {
                result = await Microsoft.UI.Xaml.Input.FocusManager.TryFocusAsync(
                    focusTarget, Microsoft.UI.Xaml.FocusState.Programmatic);
            }
            catch (Exception ex) when (ex is InvalidOperationException or
                System.Runtime.InteropServices.COMException)
            {
                return; // Native target can be retired while focus is in flight.
            }
            if (!CanFocus(request, selectedIndex) || !ReferenceEquals(tabRef.Current, tabView) ||
                !tabView.IsLoaded || tabView.XamlRoot is null) return;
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
                if (!CanFocus(request, selectedIndex)) return;
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (CanFocus(request, selectedIndex)) _ = FocusSelectedAsync(request, selectedIndex);
                });
            });
        }

        (StageTabKey? Stage, ArtifactDocumentIdentity? Artifact, int Index) focusIdentity =
            (docs.ActiveArtifact is null ? docs.KeyFor(docs.Active) : null,
                docs.ActiveArtifact, docs.SelectedTabIndex);

        // Keep a failed focus request pending until the owning window is active
        // again. Selection changes request focus; ordinary window restoration
        // does not steal focus after the initial activation retry has completed.
        UseEffect(() =>
        {
            long request = Interlocked.Increment(ref _focusRequestGeneration);
            bool selectionChanged = !_lastFocusIdentity.HasValue ||
                _lastFocusIdentity.Value != focusIdentity;
            if (selectionChanged)
            {
                _lastFocusIdentity = focusIdentity;
                _focusPending = true;
            }
            bool initialActivation = isWindowActive && !_initialActivationAttempted;
            if (initialActivation) _initialActivationAttempted = true;
            // Stage pages own focus. Never move it to the generic shell pane.
            if (isWindowActive && (_focusPending || selectionChanged || initialActivation) &&
                docs.ActiveArtifact is not null)
                QueueFocus(request, docs.SelectedTabIndex);
            return () =>
            {
                // Invalidate queued, Loaded and post-await callbacks on effect
                // replacement/unmount; a native focus already in flight is not cancellable.
                Interlocked.Increment(ref _focusRequestGeneration);
                CancelPendingFocusWait();
            };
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
                (WorkbenchView? Stage, ArtifactDocumentIdentity? Artifact) target = docs.TabAt(i);
                if (target.Stage is { } stage) Props.Activate(stage);
                else if (target.Artifact is { } artifact) Props.ActivateArtifact(artifact);
            },
            OnTabCloseRequested = i =>
            {
                if (!CanUseNativeIndex()) return;
                (WorkbenchView? Stage, ArtifactDocumentIdentity? Artifact) target = docs.TabAt(i);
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
                (ArtifactDocumentIdentity Key, int Index)? move = drag.Workspace.ResolveArtifactDrop(Props.Workspace,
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
                    ? "Unpin artifact" : "Pin artifact", () =>
                    {
                        if (CanUseNativeIndex()) Props.TogglePin(current);
                    })
                    .AutomationName("Pin or unpin exact artifact tab")
                : Empty(),
            artifacts.Tabs.Count < 2
                ? Empty()
                : ScrollView(HStack(4,
                    ForEach(artifacts.Tabs.Where(t => t.Key != docs.ActiveArtifact),
                        t => Button("Secondary: " + t.Key.ArtifactId,
                            () =>
                            {
                                if (CanUseNativeIndex()) Props.ShowSecondary(t.Key);
                            })
                            .AutomationName("Show secondary artifact " + t.Key.ArtifactId)
                            .WithKey(t.Key.ToString()))
                )).Height(40)
        ).Padding(4);

        // WinUI selects the header immediately. Keep the document out of its
        // ContentPresenter so a selection does not swap in an unmounted body.
        Element primary = Props.ActiveContent.WithKey(docs.ActiveArtifact is { } active
            ? "artifact:" + active
            : "stage:" + docs.Active);
        void ResizeSplit(int percent)
        {
            if (!CanUseNativeIndex() || Props.SecondaryContent is null || !showSplit) return;
            setPreferredSplit(Math.Clamp(percent, splitLayout.MinimumPercent, splitLayout.MaximumPercent));
        }

        Element contents = Props.SecondaryContent is not null
            ? Grid(columns: [showSplit ? GridSize.Px(splitLayout.PrimaryWidth) : GridSize.Star(),
                    showSplit ? GridSize.Star() : GridSize.Px(0)],
                rows: [GridSize.Star()],
                primary.Grid(row: 0, column: 0),
                (showSplit ? Border(ScrollView(VStack(5,
                    TextBlock("SECONDARY · independent selection").Bold().FontSize(12),
                    Props.SecondaryContent
                ))) : Empty()).Grid(row: 0, column: 1))
            : primary;
        Element splitControls = Props.SecondaryContent is null ? Empty() :
            !showSplit ? TextBlock("Split retained · widen document area to show both panes.")
                .TextWrapping(TextWrapping.Wrap).Padding(4) :
            HStack(6,
                Button("−", () => ResizeSplit(splitLayout.EffectivePercent - DocumentSplitViewport.StepPercent))
                    .IsEnabled(splitLayout.EffectivePercent > splitLayout.MinimumPercent)
                    .AutomationName("Decrease primary document width"),
                TextBlock($"Primary {splitLayout.EffectivePercent}%"),
                Button("+", () => ResizeSplit(splitLayout.EffectivePercent + DocumentSplitViewport.StepPercent))
                    .IsEnabled(splitLayout.EffectivePercent < splitLayout.MaximumPercent)
                    .AutomationName("Increase primary document width"),
                Button("Equal", () => ResizeSplit(DocumentSplitViewport.DefaultPercent))
                    .AutomationName("Reset document split to equal widths")).Padding(4);
        return Grid(columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Auto, GridSize.Auto, GridSize.Star()],
            actions.Grid(row: 1, column: 0),
            splitControls.Grid(row: 2, column: 0),
            Grid(columns: [GridSize.Star(), GridSize.Auto], rows: [GridSize.Auto],
                tabView.Grid(row: 0, column: 0),
                Button("\uE8A7", () =>
                {
                    if (CanUseNativeIndex()) Props.ToggleSplit();
                })
                    .FontFamily(new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"))
                    .ToolTip(Props.SecondaryContent is null ? "Split document" : "Close split")
                    .AutomationName(Props.SecondaryContent is null ? "Split document" : "Close split")
                    .Grid(row: 0, column: 1)).Grid(row: 0, column: 0),
            contents.Grid(row: 3, column: 0))
            .OnSizeChanged((_, args) =>
            {
                // Measure the document host after the shell's side panes take their space.
                // Leave the selected documents in the workspace model.
                int width = DocumentSplitViewport.Measure(args.NewSize.Width);
                if (width != viewportWidth)
                    setViewportWidth(width);
            });
    }
}
