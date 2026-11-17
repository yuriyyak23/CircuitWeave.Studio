using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.WinUI.Accessibility;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Windows.System;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Shell;

internal sealed record EngineeringShellProps(
    WorkbenchNavigation Navigation,
    ShellLayoutState Layout,
    bool Wide,
    bool CanFocus,
    string ViewTitle,
    string ProjectTitle,
    string TrustLabel,
    string? SnapshotWarning,
    bool Busy,
    Element Toolbar,
    Element Explorer,
    Element Document,
    Element FocusDocument,
    Element Inspector,
    Element Status,
    Action<string> Activate,
    Action ShowTools,
    Action ShowViews,
    Action<string> ShowSystemMenu,
    Action<ShellPreset> SetPreset,
    Action<ShellLayoutState> SetLayout,
    Action<ShellLayoutState> CommitLayout,
    bool Russian = false);

/// <summary>
/// The Activity Bar chooses existing views; it never reads a manifest or invokes
/// any ToolProvider. Physical has no existing Workbench view and stays disabled.
/// </summary>
internal sealed record ActivityBarProps(Action<string> Activate, Action ShowTools, bool Russian = false);

internal sealed class ActivityBar : Component<ActivityBarProps>
{
    public override Element Render() =>
        Border(ScrollView(VStack(5,
            Button(Ux14ShellText.Label("Project", "Проект", Props.Russian), () => Props.Activate("Architecture"))
                .AutomationName("Project: Architecture").Height(40),
            Button(Ux14ShellText.Label("Design", "Схема", Props.Russian), () => Props.Activate("HWIR Graph"))
                .AutomationName("Design: HWIR Graph").Height(40),
            Button(Ux14ShellText.Label("Sources", "Исходники", Props.Russian), () => Props.Activate("Source Map"))
                .AutomationName("Sources: Source Map").Height(40),
            Button(Ux14ShellText.Label("RTL", "RTL", Props.Russian), () => Props.Activate("SystemVerilog"))
                .AutomationName("RTL: SystemVerilog").Height(40),
            Button(Ux14ShellText.Label("Simulation", "Сигналы", Props.Russian), () => Props.Activate("Waveforms"))
                .AutomationName("Simulation: Waveforms").Height(40),
            Button(Ux14ShellText.Label("Verification", "Верификация", Props.Russian), () => Props.Activate("Verification"))
                .AutomationName("Verification: existing evidence view").Height(40),
            Button(Ux14ShellText.Label("Physical", "Физика", Props.Russian), () => { })
                .AutomationName("Physical: unavailable; no admitted physical view")
                .ToolTip("Unavailable: no supported physical view in the current Workbench")
                .IsEnabled(false).Height(40),
            Button(Ux14ShellText.Label("Tools", "Инструменты", Props.Russian), Props.ShowTools)
                .AutomationName("Tools: view capabilities, no automatic execution").Height(40)
        ).Padding(6))).Background(Theme.LayerFill);
}

internal sealed record WorkspaceHeaderProps(
    WorkbenchNavigation Navigation,
    ShellLayoutState Layout,
    string Title,
    string ProjectTitle,
    long Revision,
    string TrustLabel,
    string? Warning,
    bool CanFocus,
    bool Wide,
    string NarrowZone,
    Action<string> ShowNarrowZone,
    Action<string> Activate,
    Action ShowViews,
    Action<ShellPreset> Preset,
    Action<ShellLayoutState> Commit);

/// <summary>Context actions stay next to the active view, not in the Activity Bar.</summary>
internal sealed class WorkspaceHeader : Component<WorkspaceHeaderProps>
{
    public override Element Render()
    {
        ShellLayoutState state = Props.Layout;
        Element actions = ScrollView(HStack(6,
            TextBlock(Props.Title).Bold().FontSize(16),
            TextBlock(Props.ProjectTitle).FontSize(12),
            TextBlock("Snapshot revision " + Props.Revision).FontSize(12),
            TextBlock(Props.TrustLabel).FontSize(12).Opacity(0.8),
            Props.Warning is null ? Empty() :
                TextBlock("STALE · previous accepted snapshot").FontSize(12),
            Props.Wide || state.Focused ? Empty() :
                Button(Props.NarrowZone == "document" ? "Document ✓" : "Document",
                    () => Props.ShowNarrowZone("document"))
                    .AutomationName("Show document workspace"),
            Props.Wide || state.Focused ? Empty() :
                Button(Props.NarrowZone == "explorer" ? "Explorer ✓" : "Explorer",
                    () => Props.ShowNarrowZone("explorer"))
                    .AutomationName("Show compact Explorer").IsEnabled(state.ExplorerVisible),
            Props.Wide || state.Focused ? Empty() :
                Button(Props.NarrowZone == "inspector" ? "Inspector ✓" : "Inspector",
                    () => Props.ShowNarrowZone("inspector"))
                    .AutomationName("Show compact Inspector").IsEnabled(state.InspectorVisible),
            state.Focused
                ? Button("Exit focus", () => Props.Commit(state.Restore()))
                    .AutomationName("Exit fullscreen focus mode")
                : Props.CanFocus
                    ? Button("Focus", () => Props.Commit(state.EnterFocus()))
                        .AutomationName("Focus active HWIR, RTL or waveform view")
                    : Empty(),
            state.Focused ? Empty() :
                Button(state.ExplorerVisible ? "Hide Explorer" : "Show Explorer",
                    () => Props.Commit(state with { ExplorerVisible = !state.ExplorerVisible }))
                    .AutomationName("Toggle Explorer panel"),
            state.Focused ? Empty() :
                Button(state.InspectorVisible ? "Hide Inspector" : "Show Inspector",
                    () => Props.Commit(state with { InspectorVisible = !state.InspectorVisible }))
                    .AutomationName("Toggle Inspector panel"),
            state.Focused ? Empty() :
                Button(state.BottomVisible ? "Hide Bottom" : "Show Bottom",
                    () => Props.Commit(state with { BottomVisible = !state.BottomVisible }))
                    .AutomationName("Toggle bottom diagnostics panel"),
            state.Focused ? Empty() :
                Button("Views", Props.ShowViews).AutomationName("Open other existing views")
        ).Padding(6));

        return Border(VStack(2,
            ScrollView(HStack(5,
                TextBlock("Layout:").FontSize(12),
                Button("Explore", () => Props.Preset(ShellPreset.Explore)),
                Button("Debug", () => Props.Preset(ShellPreset.Debug)),
                Button("Waveform", () => Props.Preset(ShellPreset.Waveform)),
                Button("Verification", () => Props.Preset(ShellPreset.Verification)),
                Button("Fullscreen", () => Props.Preset(ShellPreset.Fullscreen))
                    .IsEnabled(Props.CanFocus || state.Focused),
                Button("Restore", () => Props.Commit(state.Restore()))
                    .AutomationName("Restore previous layout"),
                Button("Save sizes", () => Props.Commit(state))
                    .IsEnabled(!state.Focused)
                    .AutomationName("Save Explorer Inspector and bottom panel sizes to local UI preferences")
            )),
            actions
        )).Background(Theme.CardBackground);
    }
}

internal sealed record ContextInspectorHostProps(Element Content);
internal sealed class ContextInspectorHost : Component<ContextInspectorHostProps>
{
    public override Element Render() => Border(Grid(
        columns: [GridSize.Star()],
        rows: [GridSize.Px(28), GridSize.Star()],
        // UX03 can select source/artifact identities independently of the
        // legacy graph-node selection. The hosted inspector owns the exact
        // selection/provenance statement; the shell must not infer one here.
        TextBlock("INSPECTOR · read-only accepted snapshot")
            .Bold().FontSize(12).Padding(6)
            .Grid(row: 0, column: 0),
        // Do not measure the WorkbenchInspector ScrollView through a VStack
        // (StackPanel would pass infinite height to the child).
        Props.Content.Grid(row: 1, column: 0)
    )).Background(Theme.CardBackground);
}

internal sealed record BottomPanelHostProps(
    long Revision, string? Warning, bool Busy, string? SelectedNode, string TrustLabel,
    double Height, Action<double> Resize, Action ShowInspector);
internal sealed class BottomPanelHost : Component<BottomPanelHostProps>
{
    public override Element Render() => Border(ScrollView(VStack(5,
        HStack(8,
            TextBlock("SESSION / DIAGNOSTICS").Bold().FontSize(12),
            TextBlock("Accepted snapshot revision " + Props.Revision).FontSize(12),
            TextBlock(Props.TrustLabel).FontSize(12),
            Button("Inspector", Props.ShowInspector)
                .AutomationName("Inspect selected admitted object").Height(40),
            Slider(Props.Height, ShellLayoutState.MinBottom, ShellLayoutState.MaxBottom,
                Props.Resize).Width(120).AutomationName("Bottom diagnostics panel height")),
        TextBlock(Props.Warning ??
            (Props.Busy ? "Reading candidate; previous accepted snapshot stays visible." :
            "Read-only shell · no independent verification inferred.")).FontSize(12),
        TextBlock(Props.SelectedNode is null
            ? "Legacy graph-node selection: unavailable"
            : "Legacy graph-node selection: revision scoped; see Inspector").FontSize(12)
    ).Padding(6))).Background(Theme.LayerFill);
}

/// <summary>
/// Bounded fallback for optional Microsoft.UI.Reactor.Advanced DockManager.
/// Pan and native Slider provide a user-resizable finite Grid; no tear-off,
/// arbitrary persisted pane IDs, new routing, file I/O or execution authority.
/// </summary>
internal sealed class EngineeringShell : Component<EngineeringShellProps>
{
    private double _explorerDragStart;
    private double _inspectorDragStart;
    private long _lastExplorerFrame;
    private long _lastInspectorFrame;
    private const long MinPanFrameMilliseconds = 50;

    public override Element Render()
    {
        (string narrowZone, Action<string>? setNarrowZone) = UseState("document");
        string L(string en, string ru) => Ux14ShellText.Label(en, ru, Props.Russian);
        ShellLayoutState state = Props.Layout;
        string effectiveNarrowZone = narrowZone == "explorer" && !state.ExplorerVisible ||
            narrowZone == "inspector" && !state.InspectorVisible
            ? "document" : narrowZone;
        bool focus = state.Focused;
        void Navigate(string view)
        {
            setNarrowZone("document");
            Props.Activate(view);
        }
        void ShowInspector()
        {
            if (!state.InspectorVisible)
                Props.CommitLayout(state with { InspectorVisible = true });
            if (!Props.Wide) setNarrowZone("inspector");
        }

        Element header = Component<WorkspaceHeader, WorkspaceHeaderProps>(
            new(Props.Navigation, state, Props.ViewTitle, Props.ProjectTitle,
                Props.Navigation.SnapshotRevision, Props.TrustLabel,
                Props.SnapshotWarning, Props.CanFocus, Props.Wide, effectiveNarrowZone,
                setNarrowZone, Navigate, Props.ShowViews, Props.SetPreset, Props.CommitLayout));

        if (focus)
        {
            // Fullscreen is a UI focus surface, not a new WinUI window or EDA launch.
            return Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Auto, GridSize.Star()],
                header.MinHeight(96).Grid(row: 0, column: 0),
                Props.FocusDocument.Grid(row: 1, column: 0)
            ).Background(Theme.Ref("ApplicationPageBackgroundThemeBrush"))
             .OnPreviewKeyDown((_, e) =>
             {
                 // Tunnels before the read-only editor/graph can consume Escape.
                 if (e.Key == VirtualKey.Escape)
                 {
                     Props.CommitLayout(state.Restore());
                     e.Handled = true;
                 }
             });
        }

        Element explorer = state.ExplorerVisible
            ? Border(Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Px(24), GridSize.Px(36), GridSize.Star()],
                TextBlock(L("EXPLORER", "ПРОВОДНИК")).Bold().FontSize(12).Padding(6).Grid(row: 0, column: 0),
                Slider(state.ExplorerWidth, ShellLayoutState.MinSide,
                    ShellLayoutState.MaxSide,
                    width => Props.SetLayout(state.ResizeExplorer(width)))
                    .AutomationName("Explorer width in pixels").Grid(row: 1, column: 0),
                Props.Explorer.Grid(row: 2, column: 0)
            )).Background(Theme.CardBackground)
            : Empty();
        Element inspector = state.InspectorVisible
            ? Border(Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Px(24), GridSize.Px(36), GridSize.Star()],
                TextBlock(L("INSPECTOR", "ИНСПЕКТОР")).Bold().FontSize(12).Padding(6).Grid(row: 0, column: 0),
                Slider(state.InspectorWidth, ShellLayoutState.MinSide,
                    ShellLayoutState.MaxSide,
                    width => Props.SetLayout(state.ResizeInspector(width)))
                    .AutomationName("Inspector width in pixels").Grid(row: 1, column: 0),
                Component<ContextInspectorHost, ContextInspectorHostProps>(
                    new(Props.Inspector))
                    .Grid(row: 2, column: 0)
            )).Background(Theme.CardBackground)
            : Empty();

        // Pan gestures are cumulative; the beginning width is captured once,
        // not repeatedly added during renders. Slider is the keyboard/UIA peer.
        Element explorerSplitter = state.ExplorerVisible
            ? Border(TextBlock("⋮").Opacity(0.6))
                .Background(Theme.LayerFill)
                .ToolTip("Drag divider or adjust the Explorer width slider")
                .AccessibilityHidden()
                .OnPan(
                    onBegan: _ => { _explorerDragStart = state.ExplorerWidth; _lastExplorerFrame = 0; },
                    onChanged: g =>
                    {
                        // Never write layout preferences or render huge project
                        // lists at every native pointer event (limit to 20 Hz).
                        long now = Environment.TickCount64;
                        if (now - _lastExplorerFrame < MinPanFrameMilliseconds) return;
                        _lastExplorerFrame = now;
                        Props.SetLayout(state.ResizeExplorer(_explorerDragStart + g.Translation.X));
                    },
                    onEnded: g => Props.CommitLayout(state.ResizeExplorer(
                        _explorerDragStart + g.Translation.X)),
                    minimumDistance: 2.0)
            : Empty();
        Element inspectorSplitter = state.InspectorVisible
            ? Border(TextBlock("⋮").Opacity(0.6))
                .Background(Theme.LayerFill)
                .ToolTip("Drag divider or adjust the Inspector width slider")
                .AccessibilityHidden()
                .OnPan(
                    onBegan: _ => { _inspectorDragStart = state.InspectorWidth; _lastInspectorFrame = 0; },
                    onChanged: g =>
                    {
                        long now = Environment.TickCount64;
                        if (now - _lastInspectorFrame < MinPanFrameMilliseconds) return;
                        _lastInspectorFrame = now;
                        Props.SetLayout(state.ResizeInspector(_inspectorDragStart - g.Translation.X));
                    },
                    onEnded: g => Props.CommitLayout(state.ResizeInspector(
                        _inspectorDragStart - g.Translation.X)),
                    minimumDistance: 2.0)
            : Empty();

        Element panes = Props.Wide
            ? Grid(
                columns: [GridSize.Px(state.ExplorerVisible ? state.ExplorerWidth : 0),
                    GridSize.Px(state.ExplorerVisible ? 8 : 0), GridSize.Star(),
                    GridSize.Px(state.InspectorVisible ? 8 : 0),
                    GridSize.Px(state.InspectorVisible ? state.InspectorWidth : 0)],
                rows: [GridSize.Star()],
                explorer.Grid(row: 0, column: 0),
                explorerSplitter.Grid(row: 0, column: 1),
                Props.Document.Grid(row: 0, column: 2),
                inspectorSplitter.Grid(row: 0, column: 3),
                inspector.Grid(row: 0, column: 4))
            : Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Star()],
                (effectiveNarrowZone == "explorer" ? Props.Explorer :
                    effectiveNarrowZone == "inspector"
                        ? Component<ContextInspectorHost, ContextInspectorHostProps>(
                            new(Props.Inspector))
                        : Props.Document).Grid(row: 0, column: 0));

        Element bottom = state.BottomVisible
            ? Component<BottomPanelHost, BottomPanelHostProps>(
                new(Props.Navigation.SnapshotRevision, Props.SnapshotWarning,
                    Props.Busy, Props.Navigation.SelectedNodeId,
                    Props.TrustLabel, state.BottomHeight,
                    size => Props.SetLayout(state.ResizeBottom(size)), ShowInspector))
            : Empty();
        Element body = Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Star(),
                GridSize.Px(state.BottomVisible ? state.BottomHeight : 0)],
            header.MinHeight(96).Grid(row: 0, column: 0),
            panes.Grid(row: 1, column: 0),
            bottom.Grid(row: 2, column: 0));

        // The full baseline toolbar is wider than a 1024-DIP window. Compact
        // system actions stay reachable without squeezing the document pane.
        Element systemToolbar = Props.Wide ? Props.Toolbar :
            Border(ScrollView(HStack(8,
                TextBlock("CircuitWeave Studio").Bold().FontSize(17),
                Button(L("File", "Файл"), () => Props.ShowSystemMenu("menu-file"))
                    .AutomationName("File and project open commands"),
                Button(L("Edit", "Правка"), () => Props.ShowSystemMenu("menu-edit"))
                    .AutomationName("Edit and workspace settings menu"),
                Button(L("View", "Вид"), Props.ShowViews)
                    .AutomationName("Show all available Workbench views"),
                Button(L("Modules", "Модули"), () => Props.ShowSystemMenu("menu-modules")),
                Button(L("Tools", "Инструменты"), Props.ShowTools),
                Button(L("Help", "Справка"), () => Props.ShowSystemMenu("menu-help")),
                TextBlock(Props.Busy ? "Loading · accepted snapshot retained" :
                    "Read-only shell").FontSize(12)
            ).Padding(8))).Background(Theme.LayerFill);

        return Grid(
            columns: [GridSize.Px(100), GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
            systemToolbar.Grid(row: 0, column: 0, columnSpan: 2),
            Component<ActivityBar, ActivityBarProps>(
                new(Navigate, Props.ShowTools, Props.Russian)).Grid(row: 1, column: 0),
            body.Grid(row: 1, column: 1),
            Props.Status.Grid(row: 2, column: 0, columnSpan: 2)
        ).Background(Theme.Ref("ApplicationPageBackgroundThemeBrush"));
    }
}
