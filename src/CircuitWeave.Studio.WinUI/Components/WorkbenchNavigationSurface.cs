using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using CircuitWeave.Studio.WinUI.Accessibility;
using Microsoft.UI.Reactor.Core;
using Windows.System;
using Windows.UI.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal static class WorkbenchPaletteCommands
{
    internal const string ToolCenterCode = "@tools";
    private const string ToolCenterLabel = "Open Tools · Tool Center · no automatic launch";

    internal static (string Label, string Code)[] Search(
        IReadOnlyList<string> viewNames, string query)
    {
        IEnumerable<(string, string)> commands = viewNames.Select(name => ("Open view: " + name, name)).Concat(new[]
        {
            (ToolCenterLabel, ToolCenterCode),
            ("Back in navigation", "@back"), ("Forward in navigation", "@forward"),
            ("Next recent tab", "@next"), ("Previous recent tab", "@previous"),
            ("Toggle split view", "@split"), ("Pin/unpin active tab", "@pin"),
            ("Favorite/unfavorite active tab", "@favorite"),
            ("Move active tab left", "@left"), ("Move active tab right", "@right"),
            ("Close active tab", "@close")
        });
        return commands.Where(c => c.Item1.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(15).Select(c => (c.Item1, c.Item2)).ToArray();
    }

    internal static bool DispatchToolCenter(string code, Action openToolCenter)
    {
        if (!string.Equals(code, ToolCenterCode, StringComparison.Ordinal)) return false;
        openToolCenter();
        return true;
    }
}

internal sealed record WorkbenchNavigationSurfaceProps(
    WorkbenchNavigation Navigation,
    WorkbenchDocuments Documents,
    bool PaletteOpen,
    Action<bool> SetPaletteOpen,
    Element Content,
    StudioWorkspaceSession? Workspace,
    bool IsStale,
    string ProjectTitle,
    string? ModuleLabel,
    string? ObjectLabel,
    bool HasExactModule,
    Func<string, string> Availability,
    IReadOnlyList<WorkbenchDocumentKey> ArtifactCandidates,
    Action<string> Navigate,
    Action<WorkbenchDocumentKey> Activate,
    Action<WorkbenchDocumentKey> OpenArtifact,
    Action<WorkbenchDocumentKey> Close,
    Action<WorkbenchDocumentKey> TogglePin,
    Action<WorkbenchDocumentKey, int> Move,
    Action<WorkbenchDocumentKey, int> MoveToIndex,
    Action ToggleSplit,
    Action<WorkbenchDocumentKey> ShowSecondary,
    Action<bool> CycleMru,
    Action GoBack,
    Action GoForward,
    Action<WorkbenchDocumentKey> ToggleFavorite,
    Action<string> BreadcrumbClick,
    Action OpenToolCenter,
    bool Russian = false);

/// <summary>
/// Native Reactor NavigationView/TabView/BreadcrumbBar backed by an epoch-checked
/// WinUI-only projection. Legacy button bar remains available as a fallback.
/// No tool provider, file path, process, URL or proof operation can be dispatched.
/// </summary>
internal sealed class WorkbenchNavigationSurface : Component<WorkbenchNavigationSurfaceProps>
{
    // Native TabView drag callbacks preserve the source key across a drop.
    // This is UI-only state, never interpreted as a path or drag file payload.
    private WorkbenchDocumentKey? _draggedKey;

    public override Element Render()
    {
        bool paletteOpen = Props.PaletteOpen;
        Action<bool> setPaletteOpen = Props.SetPaletteOpen;
        (string? query, Action<string>? setQuery) = UseState("");
        (int highlight, Action<int>? setHighlight) = UseState(0);
        (bool showArtifacts, Action<bool>? setShowArtifacts) = UseState(false);
        WorkbenchDocuments d = Props.Documents;
        WorkbenchDocumentKey current = d.Active;
        string V(string name) => Ux14ShellText.Panel(name, Props.Russian);
        string L(string en, string ru) => Ux14ShellText.Label(en, ru, Props.Russian);
        IReadOnlyList<string> names = WorkbenchNavigation.AvailablePanels;
        (string Label, string Code)[] commands = WorkbenchPaletteCommands.Search(names, query);
        int safeHighlight = commands.Length == 0 ? 0 : Math.Clamp(highlight, 0, commands.Length - 1);

        void Execute(string code)
        {
            if (WorkbenchPaletteCommands.DispatchToolCenter(code, Props.OpenToolCenter))
            {
                setPaletteOpen(false);
                setQuery("");
                setHighlight(0);
                return;
            }
            switch (code)
            {
                case "@back": Props.GoBack(); break;
                case "@forward": Props.GoForward(); break;
                case "@next": Props.CycleMru(false); break;
                case "@previous": Props.CycleMru(true); break;
                case "@split": Props.ToggleSplit(); break;
                case "@pin": Props.TogglePin(current); break;
                case "@favorite": Props.ToggleFavorite(current); break;
                case "@left": Props.Move(current, -1); break;
                case "@right": Props.Move(current, 1); break;
                case "@close": Props.Close(current); break;
                default:
                    if (names.Contains(code, StringComparer.Ordinal))
                        Props.Navigate(code);
                    break;
            }
            setPaletteOpen(false);
            setQuery("");
            setHighlight(0);
        }

        void KeyDown(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
            bool shift = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Shift) & CoreVirtualKeyStates.Down) != 0;
            bool alt = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Menu) & CoreVirtualKeyStates.Down) != 0;
            if (e.Key == VirtualKey.Escape && paletteOpen)
            {
                setPaletteOpen(false);
                e.Handled = true;
            }
            else if (ctrl && e.Key == VirtualKey.K)
            {
                setPaletteOpen(!paletteOpen);
                setHighlight(0);
                e.Handled = true;
            }
            else if (ctrl && e.Key == VirtualKey.Tab)
            {
                Props.CycleMru(shift);
                e.Handled = true;
            }
            else if (alt && e.Key == VirtualKey.Left)
            {
                Props.GoBack();
                e.Handled = true;
            }
            else if (alt && e.Key == VirtualKey.Right)
            {
                Props.GoForward();
                e.Handled = true;
            }
            else if (paletteOpen && e.Key == VirtualKey.Down && commands.Length > 0)
            {
                setHighlight((safeHighlight + 1) % commands.Length);
                e.Handled = true;
            }
            else if (paletteOpen && e.Key == VirtualKey.Up && commands.Length > 0)
            {
                setHighlight((safeHighlight + commands.Length - 1) % commands.Length);
                e.Handled = true;
            }
            else if (paletteOpen && e.Key == VirtualKey.Enter && commands.Length > 0)
            {
                Execute(commands[safeHighlight].Item2);
                e.Handled = true;
            }
        }

        TabViewItemData[] tabItems = d.Tabs.Select(tab => Tab(
            (tab.Pinned ? L("Pinned · ", "Закреплено · ") : "") + V(tab.Key.ViewKind) +
            (tab.Key.ArtifactId is null ? "" : " · " + tab.Key.ArtifactId),
            tab.Key == current
                ? tab.Key.ArtifactId is not null
                    ? Component<WorkbenchArtifactDocumentPanel, WorkbenchArtifactDocumentProps>(
                        new(tab.Key, Props.Workspace, Props.IsStale))
                    : Grid(
                        columns: [GridSize.Star()],
                        rows: [GridSize.Px(32), GridSize.Star()],
                        TextBlock(L("View · ", "Представление · ") + Props.Availability(tab.Key.ViewKind) +
                            " · UI-only, NOT VERIFIED")
                            .AutomationName("Document availability " + tab.Key.ViewKind)
                            .Grid(row: 0, column: 0),
                        Props.Content.Grid(row: 1, column: 0))
                : Empty()) with
            {
                IsClosable = !tab.Pinned
            }).ToArray();
        int selected = d.Tabs.ToList().FindIndex(t => t.Key == current);
        Element tabs = (TabView(tabItems) with
        {
            SelectedIndex = Math.Max(0, selected),
            CanDragTabs = true,
            CanReorderTabs = true,
            AllowDropTabs = false,
            OnSelectedIndexChanged = index =>
            {
                // WinUI can temporarily reorder native items during drag. The
                // model remains authoritative until TabDragCompleted commits.
                if (_draggedKey is null && index >= 0 && index < d.Tabs.Count)
                    Props.Activate(d.Tabs[index].Key);
            },
            OnTabCloseRequested = index =>
            {
                if (index >= 0 && index < d.Tabs.Count)
                    Props.Close(d.Tabs[index].Key);
            },
            OnTabDragStarting = index =>
            {
                _draggedKey = index >= 0 && index < d.Tabs.Count
                    ? d.Tabs[index].Key : null;
            },
            OnTabDragCompleted = (index, wasOutside) =>
            {
                WorkbenchDocumentKey? dragged = _draggedKey;
                _draggedKey = null;
                // Complete inside this TabView only; never tear out or launch.
                if (!wasOutside && dragged is not null &&
                    index >= 0 && index < d.Tabs.Count)
                    Props.MoveToIndex(dragged, index);
            }
        }).VAlign(Microsoft.UI.Xaml.VerticalAlignment.Stretch)
            .AutomationName("Published document tabs");

        BreadcrumbBarItemData[] trail = new[]
        {
            Breadcrumb(L("Project: ", "Проект: ") + Props.ProjectTitle, "project"),
            Breadcrumb(L("Module: ", "Модуль: ") + (Props.ModuleLabel ?? "Unmapped"), "module"),
            Breadcrumb(L("Object: ", "Объект: ") + (Props.ObjectLabel ?? "None"), "object"),
            Breadcrumb(L("View: ", "Представление: ") + V(current.ViewKind), "view")
        };
        Element breadcrumb = BreadcrumbBar(trail, item =>
        {
            if (item.Tag is string tag) Props.BreadcrumbClick(tag);
        }).AutomationName("Project module object view breadcrumbs");

        Element actions = HStack(5,
            Button("←", Props.GoBack).IsEnabled(d.Back.Count > 0).AutomationName("Navigate back"),
            Button("→", Props.GoForward).IsEnabled(d.Forward.Count > 0).AutomationName("Navigate forward"),
            Button(L("Commands (Ctrl+K)", "Команды (Ctrl+K)"), () => setPaletteOpen(!paletteOpen))
                .AutomationName(L("Open local UI command palette Control K", "Открыть палитру команд интерфейса Ctrl+K")),
            Button(d.Tabs.Any(t => t.Key == current && t.Pinned) ? "Unpin" : "Pin",
                () => Props.TogglePin(current)).AutomationName("Pin or unpin active document"),
            Button("◀", () => Props.Move(current, -1)).AutomationName("Move active tab left; keyboard alternative to drag reorder"),
            Button("▶", () => Props.Move(current, 1)).AutomationName("Move active tab right; keyboard alternative to drag reorder"),
            Button(d.IsSplit ? "Unsplit" : "Split", Props.ToggleSplit)
                .IsEnabled(d.IsSplit || d.Tabs.Count > 1)
                .AutomationName("Toggle two independent workspace views"),
            Button(d.Favorites.Contains(current) ? "★ Favorite" : "☆ Favorite",
                () => Props.ToggleFavorite(current)).AutomationName("Favorite current view"),
            Button(d.Favorites.Any(k => k.ViewKind == current.ViewKind &&
                    k.SelectionId == Props.Navigation.SelectedNodeId && k.SelectionId is not null)
                    ? "★ Object" : "☆ Object",
                () => Props.ToggleFavorite(current with { SelectionId = Props.Navigation.SelectedNodeId }))
                .IsEnabled(Props.Navigation.SelectedNodeId is not null)
                .AutomationName("Favorite selected graph object by exact snapshot node ID"),
            Button("Artifacts", () => setShowArtifacts(!showArtifacts))
                .AutomationName("Choose an inspected artifact for a new document"));

        Element palette = paletteOpen
            ? Border(VStack(5,
                TextBlock("Command Palette · UI actions only · Esc to close").Bold(),
                TextBox(query, s => { setQuery(s); setHighlight(0); },
                    placeholderText: L("Search views, tools and navigation actions",
                        "Поиск представлений, инструментов и действий навигации"))
                    .AutomationName(L("Search views, tools and navigation actions",
                        "Поиск представлений, инструментов и действий навигации")),
                commands.Length == 0 ? TextBlock("No matching command") : Empty(),
                ForEach(commands.Select((c, i) => (c, i)), x =>
                    Button((safeHighlight == x.i ? "› " : "") + x.c.Item1,
                        () => Execute(x.c.Item2)).WithKey(x.c.Item2))
            ).Padding(10)).Background(Theme.CardBackground)
                .AutomationName("Local command palette")
            : Empty();

        Element bookmarks = d.Favorites.Count == 0 && d.Recent.Count == 0
            ? Empty()
            : HStack(6,
                TextBlock("Favorites / Recent").FontSize(11),
                ForEach(d.Favorites.Take(3), key =>
                    Button("★ " + key.ViewKind +
                        (key.SelectionId is null ? "" : " · object " + key.SelectionId),
                        () => Props.Activate(key))
                        .WithKey("fav-" + key.UiKey)),
                ForEach(d.Recent.Take(3), key =>
                    Button(key.ViewKind, () => Props.Activate(key)).WithKey("recent-" + key.UiKey)));
        Element secondaryPicker = !d.IsSplit ? Empty() : HStack(6,
            TextBlock("Right pane · independent scroll").FontSize(11),
            ForEach(d.Tabs.Where(t => t.Key != current).Take(8), tab =>
                Button((d.Secondary == tab.Key ? "● " : "") + tab.Key.ViewKind +
                    (tab.Key.ArtifactId is null ? "" : " · " + tab.Key.ArtifactId),
                    () => Props.ShowSecondary(tab.Key))
                    .AutomationName("Select right pane " + tab.Key.ViewKind)
                    .WithKey("secondary-" + tab.Key.UiKey)));

        Element artifacts = showArtifacts
            ? Border(VStack(5,
                TextBlock("Inspected artifacts · exact digest, UI-only tabs").Bold(),
                Props.ArtifactCandidates.Count == 0
                    ? TextBlock("No compatible admitted artifacts · NoData") : Empty(),
                ForEach(Props.ArtifactCandidates.Take(12), key =>
                    Button(key.ViewKind + " · " + key.ArtifactId + " · StructuralOnly",
                        () => { Props.OpenArtifact(key); setShowArtifacts(false); })
                        .AutomationName("Open inspected artifact " + key.ArtifactId)
                        .WithKey(key.UiKey))
            ).Padding(8)).Background(Theme.CardBackground) : Empty();

        GridElement inner = Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Px(88), GridSize.Auto, GridSize.Star()],
            VStack(4, breadcrumb, ScrollView(actions)).Grid(row: 0, column: 0),
            VStack(4, palette, artifacts, bookmarks, secondaryPicker).Grid(row: 1, column: 0),
            tabs.Grid(row: 2, column: 0));

        NavigationViewItemData[] navItems = new[]
        {
            NavItem(L("Structure", "Структура"), tag: "group-structure") with
            {
                Children = [
                    NavItem(V("Architecture") + " · " + Props.Availability("Architecture"), tag: "Architecture"),
                    NavItem(V("HWIR Graph") + " · " + Props.Availability("HWIR Graph"), tag: "HWIR Graph"),
                    NavItem(V("Source Map") + " · " + Props.Availability("Source Map"), tag: "Source Map"),
                    NavItem(V("SystemVerilog") + " · " + Props.Availability("SystemVerilog"), tag: "SystemVerilog")
                ]
            },
            NavItem(L("Execution observations", "Наблюдения"), tag: "group-observations") with
            {
                Children = [
                    NavItem(V("Waveforms") + " · " + Props.Availability("Waveforms"), tag: "Waveforms"),
                    NavItem(V("Retire Traces") + " · " + Props.Availability("Retire Traces"), tag: "Retire Traces"),
                    NavItem(V("CPU Inspector") + " · " + Props.Availability("CPU Inspector"), tag: "CPU Inspector")
                ]
            },
            NavItem(L("Evidence and setup", "Свидетельства и настройка"), tag: "group-evidence") with
            {
                Children = [
                    NavItem(V("Verification") + " · " + Props.Availability("Verification"), tag: "Verification"),
                    NavItem(V("IP Providers") + " · " + Props.Availability("IP Providers"), tag: "IP Providers"),
                    NavItem(V("Diagnostics") + " · " + Props.Availability("Diagnostics"), tag: "Diagnostics"),
                    NavItem(V("Settings") + " · " + Props.Availability("Settings"), tag: "Settings")
                ]
            }
        };
        // Settings is an explicit one-of-eleven view. Suppress the native
        // built-in Settings item, whose reserved tag otherwise does nothing.
        return (NavigationView(navItems, inner) with
        {
            SelectedTag = current.ViewKind,
            IsSettingsVisible = false,
            IsBackButtonVisible =
                Microsoft.UI.Xaml.Controls.NavigationViewBackButtonVisible.Collapsed
        })
            .SelectedTagChanged(tag =>
            {
                if (tag is not null && names.Contains(tag, StringComparer.Ordinal))
                    Props.Navigate(tag);
            })
            .OnPreviewKeyDown(KeyDown)
            .AutomationName(L("Engineering navigation, keyboard shortcuts and document workspace",
                "Инженерная навигация, горячие клавиши и документы"));
    }
}
