using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.WinUI.DesignSystem;
using CircuitWeave.Studio.WinUI.Components.Comparison;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record WorkbenchContentProps(
    string ActiveTab, StudioGraphSnapshot Graph, StudioWorkspaceSession? Workspace,
    string? SelectedNodeId, Action<string> Select, string RetireComparison, string? SnapshotWarning,
    StudioDensity Density, bool Ux00Pilot, long SnapshotRevision = 0, bool HighContrast = false, TraceabilityProjection? Traceability = null, StudioAppearance? Appearance = null, Ux08Snapshot? Ux08 = null, Action<StudioFormalReportArtifactSelection?>? OpenFormalReport = null, EngineeringAnalyticsReport? Analytics = null, ComparisonPair? AnalyticsComparison = null, Action? OpenAnalyticsComparison = null, Action<string, long>? NavigateBoundPanel = null, Action<StudioWaveformArtifactSelection?>? OpenWaveViewer = null, Action<long>? OpenToolCenter = null, bool WorkspaceBusy = false);

/// <summary>
/// Pure UI projection of an already-imported read-only snapshot. No file reads,
/// compiler calls or candidate trace comparison inside Render.
/// </summary>
internal sealed class WorkbenchContent : Component<WorkbenchContentProps>
{
    // Local rollback to legacy Verification/Diagnostics until Windows acceptance.
    internal const bool Ux09Enabled = true;

    public override Element Render()
    {
        (int architecturePage, Action<int>? setArchitecturePage) = UseState(0);
        (int sourceMapPage, Action<int>? setSourceMapPage) = UseState(0);
        IReadOnlySet<string> initialExpandedSourceGroups = UseMemo(
            () => new HashSet<string>(StringComparer.Ordinal), Array.Empty<object>());
        (IReadOnlySet<string> expandedSourceGroups, Action<IReadOnlySet<string>>? setExpandedSourceGroups) =
            UseState(initialExpandedSourceGroups);
        (int signalPage, Action<int>? setSignalPage) = UseState(0);
        // Selection is a UI-only observation. A new accepted session cannot
        // reuse an old signal selection, even with identical VCD code/name.
        (StudioWorkspaceSession? selectedWaveWorkspace, Action<StudioWorkspaceSession?>? setSelectedWaveWorkspace) =
            UseState<StudioWorkspaceSession?>(null);
        (string? selectedWaveKey, Action<string?>? setSelectedWaveKey) = UseState<string?>(null);
        (int transitionPage, Action<int>? setTransitionPage) = UseState(0);
        (int cpuPage, Action<int>? setCpuPage) = UseState(0);
        (bool codeLegacy, Action<bool> setCodeLegacy) = UseState(false);
        // UX08 uses finite-height native virtualized lists, never an unbounded
        // outer ScrollView. Keep the old cases below as a safe legacy fallback
        // until the off-dispatcher snapshot projection is available.
        bool ux08IsCurrent = Props.Ux08 is not null && Props.Workspace is not null &&
            string.Equals(Props.Ux08.ProjectIdentity,
                Props.Workspace.ProjectPath + "|" + Props.Workspace.Project.ProjectId +
                "|" + Props.SnapshotRevision, StringComparison.Ordinal) &&
            string.Equals(Props.Ux08.SnapshotId, Props.Graph.SnapshotId, StringComparison.Ordinal);
        if (ux08IsCurrent && (Props.ActiveTab is "CPU Inspector" or "Retire Traces"))
        {
            Element ux08Panel = Props.ActiveTab == "CPU Inspector"
                ? Component<Ux08ProcessorOverview, Ux08OverviewProps>(new(
                    Props.Ux08, Props.Workspace, Props.SnapshotWarning,
                    Props.SelectedNodeId, Props.Select)).WithKey(Props.Ux08.ProjectIdentity)
                : Component<Ux08RetireExplorer, Ux08RetireProps>(new(
                    Props.Ux08, Props.RetireComparison, Props.SnapshotWarning))
                    .WithKey(Props.Ux08.ProjectIdentity);
            return VStack(StudioDesignTokens.Space(Props.Density),
                Props.Ux00Pilot
                    ? StudioVisuals.ViewHeader(Props.ActiveTab,
                        WorkbenchPreview.Text(Props.Workspace?.ProjectPath, 144),
                        Props.SnapshotWarning is null ? StudioDisplayStatus.StructuralOnly :
                            StudioDisplayStatus.Stale)
                    : HStack(12, Title(Props.ActiveTab),
                        TextBlock("STRUCTURAL ONLY · UNQUALIFIED").Foreground(Theme.Accent)),
                ux08Panel,
                Body("Studio displays existing observations only. No simulator, tool process or proof authority.")
            ).Padding(StudioDesignTokens.ContentPadding(Props.Density));
        }

        if (Ux09Enabled && (Props.ActiveTab is "Verification" or "Diagnostics") && Props.Workspace is not null)
            return Component<VerificationDashboard, VerificationDashboardProps>(
                new(Props.Workspace, Props.SnapshotWarning, Props.SnapshotRevision,
                    Props.ActiveTab == "Diagnostics", Props.OpenFormalReport ?? (_ => { })))
                .WithKey("ux09:" + Props.Workspace.Project.ProjectId + ":" + Props.SnapshotRevision + ":" + Props.ActiveTab);
        // UX06 owns its bounded viewport and source-code viewer. Do not nest it
        // under the generic unbounded Workbench ScrollView.
        if (Props.ActiveTab == "Traceability")
            return Component<TraceabilityExplorer, TraceabilityExplorerProps>(
                new(Props.Traceability, Props.Workspace, Props.SelectedNodeId,
                    Props.Select, Props.SnapshotRevision, Props.SnapshotWarning,
                    Props.HighContrast, Props.NavigateBoundPanel))
                .WithKey("ux06:" + Props.SnapshotRevision);
        return ScrollView(VStack(StudioDesignTokens.Space(Props.Density),
            Props.Ux00Pilot
                ? StudioVisuals.ViewHeader(Props.ActiveTab,
                    WorkbenchPreview.Text(Props.Workspace?.ProjectPath, 144),
                    Props.SnapshotWarning is not null ? StudioDisplayStatus.Stale :
                    Props.Graph.Nodes.Count == 0 ? StudioDisplayStatus.NoArtifact :
                        StudioDisplayStatus.StructuralOnly)
                : HStack(12,
                    Title(Props.ActiveTab),
                    TextBlock("STRUCTURAL ONLY · UNQUALIFIED").Foreground(Theme.Accent)),
            Props.Ux00Pilot ? StudioVisuals.Status(StudioDisplayStatus.Unqualified) : VStack(),
            Props.SnapshotWarning is null ? VStack() : Card(VStack(4,
                StudioVisuals.Status(StudioDisplayStatus.Stale),
                Body(Props.SnapshotWarning))),
            RenderPanel(architecturePage, setArchitecturePage, sourceMapPage, setSourceMapPage, expandedSourceGroups, setExpandedSourceGroups,
                signalPage, setSignalPage, transitionPage, setTransitionPage, cpuPage, setCpuPage,
                codeLegacy, setCodeLegacy, selectedWaveWorkspace, setSelectedWaveWorkspace,
                selectedWaveKey, setSelectedWaveKey),
            Card(VStack(6,
                TextBlock("Data authority").Bold(),
                Body("Source binding, HWIR admission and independent verification belong to CircuitWeave."),
                Body("The Workbench reads artifacts; it never advances clocked hardware state.")
            ))
        ).Padding(StudioDesignTokens.ContentPadding(Props.Density)));
    }

    private Element RenderPanel(int architecturePage, Action<int> setArchitecturePage,
        int sourceMapPage, Action<int> setSourceMapPage, IReadOnlySet<string> expandedSourceGroups, Action<IReadOnlySet<string>>? setExpandedSourceGroups,
        int signalPage, Action<int> setSignalPage, int transitionPage, Action<int> setTransitionPage,
        int cpuPage, Action<int> setCpuPage,
        bool codeLegacy, Action<bool> setCodeLegacy,
        StudioWorkspaceSession? selectedWaveWorkspace,
        Action<StudioWorkspaceSession?>? setSelectedWaveWorkspace,
        string? selectedWaveKey, Action<string?>? setSelectedWaveKey)
    {
        StudioGraphSnapshot graph = Props.Graph;
        StudioWorkspaceSession? workspace = Props.Workspace;
        string? selected = Props.SelectedNodeId;
        Element MissingArtifact(string title, string detail) => VStack(8,
            StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, title, detail),
            StudioVisuals.Status(StudioDisplayStatus.NotRun));
        switch (Props.ActiveTab)
        {
            case "Engineering Analytics":
                return workspace is null
                    ? MissingArtifact("No published workspace", "NoData: load a validated studio.project.json first.")
                    : Component<EngineeringAnalyticsPanel, EngineeringAnalyticsPanelProps>(
                        new(workspace, Props.Analytics, Props.SnapshotWarning,
                            Props.AnalyticsComparison, Props.OpenAnalyticsComparison));
            case "Architecture":
                StudioGraphNode[] modules = graph.Nodes.Where(n => n.Kind is StudioGraphNodeKind.Module
                    or StudioGraphNodeKind.Instance).ToArray();
                const int pageSize = 80;
                int lastPage = Math.Max(0, (modules.Length - 1) / pageSize);
                int current = Math.Clamp(architecturePage, 0, lastPage);
                return VStack(12,
                    Subtitle(graph.Title),
                    Body(graph.Notice ?? "Structural graph"),
                    HStack(10,
                        Card(VStack(5, TextBlock("MODULES").Bold(),
                            Title(graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module).ToString()))),
                        Card(VStack(5, TextBlock("NODES").Bold(), Title(graph.Nodes.Count.ToString()))),
                        Card(VStack(5, TextBlock("EDGES").Bold(), Title(graph.Edges.Count.ToString()))),
                        Card(VStack(5, TextBlock("PROOF").Bold(), Title("NOT RUN")))
                    ),
                    StudioVisuals.SectionHeader("Published modules and instances",
                        modules.Length == 0 ? StudioDisplayStatus.NoArtifact : StudioDisplayStatus.StructuralOnly),
                    modules.Length == 0
                        ? StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                            "No published modules", "The accepted graph has no module or instance entries.")
                        : Empty(),
                    Body($"Modules and instances {Math.Min(current * pageSize + 1, modules.Length)}–{Math.Min((current + 1) * pageSize, modules.Length)} of {modules.Length}"),
                    Props.Ux00Pilot
                        ? StudioVisuals.ContextualToolbar("Architecture page",
                            Button("Previous", () => setArchitecturePage(Math.Max(0, current - 1)))
                                .IsEnabled(current > 0).AutomationName("Previous architecture page"),
                            Button("Next", () => setArchitecturePage(Math.Min(lastPage, current + 1)))
                                .IsEnabled(current < lastPage).AutomationName("Next architecture page"))
                        : HStack(8,
                            Button("Previous", () => setArchitecturePage(Math.Max(0, current - 1))).AutomationName("Previous architecture page"),
                            Button("Next", () => setArchitecturePage(Math.Min(lastPage, current + 1))).AutomationName("Next architecture page")),
                    ForEach(modules.Skip(current * pageSize).Take(pageSize), node =>
                        Props.Ux00Pilot
                            ? StudioVisuals.SelectedNodeAction(node.DisplayName + " [" + node.Kind + "]",
                                node.Id == selected, () => Props.Select(node.Id)).WithKey(node.Id)
                            : Button(node.DisplayName + "  [" + node.Kind + "]",
                                () => Props.Select(node.Id))
                                .AutomationName("Select architecture node " + node.DisplayName)
                                .WithKey(node.Id)),
                    TextBlock("Only source-derived modules/instances in the published graph are shown; " +
                        "this is not a complete HybridCPU-v2 datapath.")
                        .Opacity(0.65));
            case "HWIR Graph":
                return Component<HwirGraphCanvasPanel, HwirGraphPanelProps>(
                    new(graph, selected, Props.Select, Props.Density, Props.Ux00Pilot));
            case "Source Map":
                IReadOnlyList<StudioImportedSourceMapping>? mappings = workspace?.SourceMap?.Mappings;
                const int mapPageSize = 100;
                int mapCount = mappings?.Count ?? 0;
                int mapLastPage = Math.Max(0, (mapCount - 1) / mapPageSize);
                int mapPage = Math.Clamp(sourceMapPage, 0, mapLastPage);
                return workspace?.SourceMap is null
                    ? MissingArtifact("No source-map contract loaded",
                        "CircuitWeave publishes source-map.json for explicit source origins.")
                    : VStack(12, Subtitle("Source map · трассировка проекта"),
                        HStack(10,
                            Card(VStack(3, Body("Связи"), Title(mapCount.ToString()))),
                            Card(VStack(3, Body("Источник"), Title(workspace.SourceInventory?.Symbols.Count.ToString() ?? "—"))),
                            Card(VStack(3, Body("RTL"), Title(workspace.RtlArtifactPath is null ? "нет" : "1 файл"))),
                            Card(VStack(3, Body("Доказательство"), Title("не проверено")))),
                        Body("Completeness: " + workspace.SourceMap.Completeness + " · Source Map связывает только опубликованные соответствия."),
                        Subtitle("Цепочка реализации"),
                        HStack(8,
                            Card(VStack(4, BodyStrong("01 · C# source"), Body("Тип/символ и файл из source map"))),
                            Body("→"), Card(VStack(4, BodyStrong("02 · HWIR"), Body("Узел графа"))),
                            Body("→"), Card(VStack(4, BodyStrong("03 · SystemVerilog"), Body("RTL артефакт проекта"))),
                            Body("→"), Card(VStack(4, BodyStrong("04 · ASIC"), Body("Netlist / физический отчёт, если опубликован")))),
                        Subtitle("Трассировки · страница " + (mapPage + 1) + " из " + (mapLastPage + 1)),
                        HStack(8,
                            Button("← Предыдущая", () => setSourceMapPage(Math.Max(0, mapPage - 1))).IsEnabled(mapPage > 0),
                            Button("Следующая →", () => setSourceMapPage(Math.Min(mapLastPage, mapPage + 1))).IsEnabled(mapPage < mapLastPage),
                            Body($"Строки {Math.Min(mapPage * mapPageSize + 1, mapCount)}–{Math.Min((mapPage + 1) * mapPageSize, mapCount)} / {mapCount}")),
                        HStack(8,
                            Body("Проверка C# — синтаксические данные"), Body("HDL/ASIC — нет независимого результата")),
                        ForEach(workspace.SourceMap.Mappings.Skip(mapPage * mapPageSize).Take(mapPageSize)
                            .GroupBy(m => m.Source.Repository + " · " + m.Source.Commit + " · " + m.Assembly)
                            .OrderBy(g => g.Key, StringComparer.Ordinal), group =>
                        {
                            bool expanded = expandedSourceGroups.Contains(group.Key);
                            return Card(VStack(6,
                                Button((expanded ? "Expanded: " : "Collapsed: ") + group.Key + $"  ·  {group.Count()} связей",
                                    () => { HashSet<string> next = new HashSet<string>(expandedSourceGroups, StringComparer.Ordinal); if (!next.Add(group.Key)) next.Remove(group.Key); setExpandedSourceGroups?.Invoke(next); })
                                    .AutomationName("Переключить группу source map " + group.Key),
                                expanded ? VStack(5, ForEach(group, mapping => Card(VStack(3,
                                    BodyStrong(mapping.Source.Symbol ?? mapping.GraphNodeId),
                                    Body("C# · " + mapping.Source.RelativePath),
                                    Body("HWIR · " + (mapping.HwirNodeId ?? "не сопоставлен")),
                                    Body("RTL · " + (mapping.RtlSignal ?? "нет сигнала") + " · " + (workspace.RtlArtifactPath ?? "файл не опубликован")),
                                    Body("ASIC · не опубликован · верификация внешним инструментом: нет данных")
                                )).WithKey(mapping.GraphNodeId))) : Body("Группа свёрнута. Разверните, чтобы увидеть элементы трассировки.")));
                        }),
                        Subtitle("Источники проекта · сгруппированы по сборке"),
                        Body("Группы закрыты по умолчанию; записи создаются в UI только после раскрытия."),
                        workspace.SourceInventory is null ? Body("Инвентарь источников не опубликован.") :
                        ForEach(workspace.SourceInventory.Symbols.GroupBy(s => s.Assembly).OrderBy(g => g.Key, StringComparer.Ordinal), group =>
                        {
                            string groupKey = "inventory:" + group.Key;
                            bool expanded = expandedSourceGroups.Contains(groupKey);
                            return Card(VStack(5,
                                Button((expanded ? "Expanded: " : "Collapsed: ") + group.Key + $"  ·  {group.Count()} типов",
                                    () => { HashSet<string> next = new HashSet<string>(expandedSourceGroups, StringComparer.Ordinal); if (!next.Add(groupKey)) next.Remove(groupKey); setExpandedSourceGroups?.Invoke(next); })
                                    .AutomationName("Toggle source inventory group " + group.Key),
                                expanded ? VStack(4, ForEach(group.Take(200), symbol => Card(VStack(3,
                                    BodyStrong(symbol.Kind + " · " + symbol.Symbol),
                                    Body("C# · " + (symbol.Declarations.Count == 0 ? "файл не указан" : string.Join(", ", symbol.Declarations.Select(d => d.File).Distinct()))),
                                    Body("Зависимости · " + (symbol.TypeDependencies is { Count: > 0 } ? string.Join(", ", symbol.TypeDependencies) : "не указаны"))
                                )).WithKey(symbol.Assembly + "|" + symbol.Symbol))) : Body("Группа свёрнута.")));
                        }),
                        workspace.SourceInventory?.Symbols.GroupBy(s => s.Assembly).Any(g => g.Count() > 200) == true
                            ? StudioVisuals.Status(StudioDisplayStatus.Truncated)
                            : Empty(),
                        Body("В раскрытой группе показываются первые 200 опубликованных типов; дополнительные записи не означают отсутствия типов."));
            case "SystemVerilog":
                if (!codeLegacy && workspace is not null)
                    return Component<CodeWorkbench, CodeWorkbenchProps>(
                        new(workspace, Props.SnapshotRevision, Props.SnapshotWarning is not null,
                            Props.HighContrast, () => setCodeLegacy(true), Props.Appearance))
                        .WithKey("ux05-workspace:" + Props.SnapshotRevision + ":" + workspace.Project.ProjectId);
                (string Text, string Status) selectedRtl = SystemVerilogCodeView.SelectModule(workspace?.RtlText, graph, selected);
                return VStack(12,
                    Button("Open UX05 read-only code viewer", () => setCodeLegacy(false))
                        .AutomationName("Switch to UX05 code viewer"),
                    Subtitle("SystemVerilog and MLIR artifacts"),
                    Body("Each file is shown in its own panel. Text previews are read-only; no synthesis, semantic or equivalence verification is performed."),
                    workspace?.RtlArtifactPath is null
                        ? MissingArtifact("No SystemVerilog artifact", "RTL emission belongs to CircuitWeave/CIRCT, not Studio.")
                        : Card(VStack(8,
                            HStack(10, Subtitle("SystemVerilog · candidate RTL"),
                                StudioVisuals.Status(StudioDisplayStatus.Unqualified)),
                            Body(workspace.RtlArtifactPath),
                            Body(selectedRtl.Status),
                            selectedRtl.Text.Length > 32_768
                                ? StudioVisuals.Status(StudioDisplayStatus.Truncated) : Empty(),
                            Border(SystemVerilogCodeView.Render(WorkbenchPreview.Text(selectedRtl.Text, 32_768),
                                "Candidate SystemVerilog file preview", Props.Appearance?.CodeFont, Props.Appearance?.CodeSize ?? 13))
                                .Padding(12).Background(Theme.LayerFill)
                        )),
                    workspace?.MlirPreviews is not { Count: > 0 } ? VStack() :
                        VStack(10,
                            Subtitle("MLIR · published candidate artifacts"),
                            Body("Captured bytes only. Each MLIR file is separate from the RTL preview; mapping is not proven."),
                            ForEach(workspace.MlirPreviews, mlir =>
                                Card(VStack(8,
                                    Subtitle("MLIR · " + mlir.ArtifactId),
                                    Body(mlir.AbsolutePath),
                                    Body("SHA-256 " + mlir.Sha256 + " · " + mlir.Size + " bytes · " +
                                        (mlir.HasDeclaredDigest ? "manifest digest matched · integrity only" : "observed only · no manifest digest")),
                                    Border(SystemVerilogCodeView.Render(WorkbenchPreview.Text(mlir.Text ?? mlir.UnavailableReason ?? "Preview unavailable.", 32_768),
                                        "MLIR file preview " + mlir.ArtifactId, Props.Appearance?.CodeFont, Props.Appearance?.CodeSize ?? 13))
                                        .Padding(12).Background(Theme.LayerFill)
                                )).WithKey(mlir.ArtifactId))));
            case "Waveforms":
            {
                const int wavePageSize = 80;
                int signalCount = workspace?.Signals?.Signals.Count ?? 0;
                int signalLast = Math.Max(0, (signalCount - 1) / wavePageSize);
                int currentSignal = Math.Clamp(signalPage, 0, signalLast);
                int transitionCount = workspace?.Timeline?.Transitions.Count ?? 0;
                int transitionLast = Math.Max(0, (transitionCount - 1) / wavePageSize);
                int currentTransition = Math.Clamp(transitionPage, 0, transitionLast);
                    StudioSignalDescription? selectedWave = ReferenceEquals(selectedWaveWorkspace, workspace) &&
                    selectedWaveKey is not null
                    ? workspace?.Signals?.Signals.FirstOrDefault(signal =>
                        string.Equals(signal.HierarchicalName + "\0" + signal.VcdCode,
                            selectedWaveKey, StringComparison.Ordinal))
                    : null;
                return workspace?.Signals is null
                    ? MissingArtifact("No VCD waveform",
                        "Import a CircuitWeave-published VCD artifact to inspect recorded transitions.")
                    : VStack(8,
                        Component<WaveformTimelinePanel, WaveformTimelinePanelProps>(
                            new(workspace, Props.SnapshotWarning, Props.SnapshotRevision, Props.OpenWaveViewer)),
                        Subtitle("VCD declarations and value transitions · legacy paged fallback"),
                        Body("VCD values are read-only data, not simulation or hardware proof."),
                        Body($"Signals {Math.Min(currentSignal * wavePageSize + 1, signalCount)}–{Math.Min((currentSignal + 1) * wavePageSize, signalCount)} of {signalCount}"),
                        HStack(8,
                            Button("Previous signals", () => setSignalPage(Math.Max(0, currentSignal - 1))).AutomationName("Previous waveform signals page"),
                            Button("Next signals", () => setSignalPage(Math.Min(signalLast, currentSignal + 1))).AutomationName("Next waveform signals page")),
                        ForEach(workspace.Signals.Signals.Skip(currentSignal * wavePageSize).Take(wavePageSize), signal =>
                            Button(HStack(8,
                                BodyStrong(signal.HierarchicalName),
                                Body("width " + signal.Width),
                                Body(signal.DataKind)),
                                () =>
                                {
                                    setSelectedWaveWorkspace?.Invoke(workspace);
                                    setSelectedWaveKey?.Invoke(signal.HierarchicalName + "\0" + signal.VcdCode);
                                })
                                .MinHeight(40).WithBorder(Theme.DividerStroke, 1).Padding(6)
                                .AutomationName("Select read-only recorded VCD signal " +
                                    signal.HierarchicalName + ", VCD ID " + signal.VcdCode +
                                    ", width " + signal.Width +
                                    ", kind " + signal.DataKind + ". No independent proof implied.")
                                .WithKey(signal.HierarchicalName + signal.VcdCode)),
                        selectedWave is null
                            ? TextBlock("Select a recorded signal row with Tab and Enter or Space. No signal value is inferred.")
                                .AutomationName("No signal selected; read-only observation")
                            : TextBlock("Selected read-only signal: " + selectedWave.HierarchicalName +
                                " · VCD ID " + selectedWave.VcdCode + " · width " + selectedWave.Width +
                                " · kind " + selectedWave.DataKind + " · UNQUALIFIED")
                                .AutomationName("Selected recorded signal " + selectedWave.HierarchicalName +
                                    ", ID " + selectedWave.VcdCode + ", width " + selectedWave.Width +
                                    ", unqualified read-only observation."),
                        Subtitle("Chronological values · X/Z preserved"),
                        workspace.Timeline?.Truncated == true
                            ? StudioVisuals.Status(StudioDisplayStatus.Truncated) : Empty(),
                        Body(workspace.Timeline is null ? "Transitions unavailable for this artifact." :
                            workspace.Timeline.Truncated ? "Preview limited to the first 100000 transitions; later transitions are not shown." : "All transitions are available in this preview."),
                        Body("To query any tick range, open Waveform viewer, select the published waveform, and choose Index local VCD without viewer. No external viewer is required."),
                        Body($"Transitions {Math.Min(currentTransition * wavePageSize + 1, transitionCount)}–{Math.Min((currentTransition + 1) * wavePageSize, transitionCount)} of {transitionCount} in preview"),
                        HStack(8,
                            Button("Previous transitions", () => setTransitionPage(Math.Max(0, currentTransition - 1))).AutomationName("Previous waveform transitions page"),
                            Button("Next transitions", () => setTransitionPage(Math.Min(transitionLast, currentTransition + 1))).AutomationName("Next waveform transitions page")),
                        ForEach((workspace.Timeline?.Transitions ?? Array.Empty<StudioVcdTransition>())
                                .Skip(currentTransition * wavePageSize).Take(wavePageSize).Select((value, index) => (value, index)), row =>
                            Border(HStack(8,
                                BodyStrong("t=" + row.value.Timestamp),
                                Body(row.value.HierarchicalName),
                                Body(row.value.Value)))
                                .WithBorder(Theme.DividerStroke, 1).Padding(6)
                                .AutomationName("Recorded VCD transition at tick " + row.value.Timestamp +
                                    ", signal " + row.value.HierarchicalName + ", raw value " + row.value.Value +
                                    ". Read-only observation, not verification.")
                                .WithKey((currentTransition * wavePageSize + row.index).ToString())));
            }
            case "Retire Traces":
            {
                    IReadOnlyList<StudioRetireTraceDocument> traces = workspace?.RetireTraces ?? Array.Empty<StudioRetireTraceDocument>();
                if (traces.Count == 0)
                    return MissingArtifact("No candidate retire events",
                        "Golden/RTL JSONL traces require sourceKind and candidateUnqualified.");
                return VStack(8,
                    Subtitle("Retire trace — candidate inspection"),
                    Body("Local comparison and matching events are NOT proof of equivalence."),
                    Body(Props.RetireComparison),
                    ForEach(traces, trace =>
                        Card(VStack(6,
                            BodyStrong(trace.SourceKind + " · " + trace.Events.Count + " records"),
                            Body(trace.Disposition + " — NOT INDEPENDENTLY ATTESTED"),
                            trace.Events.Count > 80 ? StudioVisuals.Status(StudioDisplayStatus.Truncated) : Empty(),
                            ForEach(trace.Events.Take(80).Select((ev, index) => (ev, index)), row =>
                                HStack(8,
                                    BodyStrong("#" + row.ev.Sequence),
                                    Body("SMT " + row.ev.ContextId),
                                    Body("PC " + row.ev.Pc),
                                    Body(row.ev.SlotClass ?? "unknown"),
                                    Body(row.ev.RegisterWrite ?? "")
                                ).WithKey(row.ev.Sequence + ":" + row.index))
                        )).WithKey(trace.SourceKind)));
            }
            case "CPU Inspector":
            {
                StudioGraphNode[] cpuNodes = graph.Nodes.Where(n => n.Kind is StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance).ToArray();
                const int cpuPageSize = 80;
                int cpuLast = Math.Max(0, (cpuNodes.Length - 1) / cpuPageSize);
                int currentCpu = Math.Clamp(cpuPage, 0, cpuLast);
                // No synthetic CPU lanes/SMT values in a real source-derived scalar project.
                return VStack(10, Subtitle("Published hardware module inventory"),
                    Body("A CPU-state/SMT probe has not been published. " +
                         "Only actual imported graph modules and instances are listed."),
                    Body($"Modules and instances {Math.Min(currentCpu * cpuPageSize + 1, cpuNodes.Length)}–{Math.Min((currentCpu + 1) * cpuPageSize, cpuNodes.Length)} of {cpuNodes.Length}"),
                    HStack(8,
                        Button("Previous blocks", () => setCpuPage(Math.Max(0, currentCpu - 1))).AutomationName("Previous CPU blocks page"),
                        Button("Next blocks", () => setCpuPage(Math.Min(cpuLast, currentCpu + 1))).AutomationName("Next CPU blocks page")),
                    ForEach(cpuNodes.Skip(currentCpu * cpuPageSize).Take(cpuPageSize), node =>
                        Border(HStack(8, BodyStrong(node.DisplayName),
                            Body(node.Kind.ToString()), Body("State: NOT MAPPED")))
                            .WithBorder(Theme.DividerStroke, 1).Padding(6)
                            .WithKey(node.Id)));
            }
            case "Verification":
                return VStack(10, Subtitle("Independent verification ladder"),
                    Body("Build-state stages are diagnostics, never PASS certificates."),
                    Body("Build: " + (workspace?.BuildState?.BuildId ?? "no published build state") +
                        " / " + (workspace?.BuildState?.Status ?? "NOT RUN")),
                    ForEach((workspace?.BuildState?.Stages.Take(30)
                        ?? Enumerable.Empty<StudioPublishedStage>()).Select((stage, index) => (stage, index)), row =>
                        Border(VStack(4,
                            HStack(10, BodyStrong(row.stage.Stage),
                                StudioVisuals.Status(StudioStatusSemantics.FromReceipt(row.stage.Status))),
                            Body(row.stage.Status + " · published stage, not independent hardware proof"),
                            Body(row.stage.Message)))
                            .WithBorder(Theme.DividerStroke, 1).Padding(6)
                            .WithKey(row.stage.Stage + ":" + row.index)),
                    Body("Golden-vs-RTL: NOT RUN / UNQUALIFIED. SHA-256 only checks file bytes."));
            case "IP Providers":
                bool canOpenToolCenter = Props.Workspace is not null && Props.OpenToolCenter is not null &&
                    Props.SnapshotWarning is null && !Props.WorkspaceBusy;
                return VStack(8,
                    StudioVisuals.EmptyState(StudioDisplayStatus.Unsupported,
                        "Provider workflows are managed in Tool Center",
                        "This view does not activate provider packages. Tool Center shows host-declared tools and local setup state; opening it does not run tools."),
                    Props.SnapshotWarning is not null || Props.WorkspaceBusy
                        ? Body("Tool Center navigation is disabled until the accepted workspace is current.")
                        : Props.Workspace is null
                            ? Body("Load a validated publication before opening project-bound provider workflows.")
                            : Empty(),
                    Button("Open External Tools Tool Center", () =>
                        Props.OpenToolCenter?.Invoke(Props.SnapshotRevision))
                        .AutomationName("Open passive External Tools Tool Center from current IP Providers view")
                        .IsEnabled(canOpenToolCenter));
            case "Diagnostics":
                return VStack(8, Subtitle("Diagnostics / import policy"),
                    ForEach(workspace?.Diagnostics ?? (IReadOnlyList<string>)new[] {
                        "Demo only. Select studio.project.json to load a published bundle.",
                        "No compiler command has been executed." },
                        line => Border(Body(WorkbenchPreview.Text(line, 4096)))
                            .WithBorder(Theme.DividerStroke, 1).Padding(6).WithKey(line)));
            default:
                return VStack(10, Subtitle("Settings / workspace"),
                    Body("Target: .NET 11 / WinUI 3 / Microsoft.UI.Reactor"),
                    Body("Windows unpackaged WinExe; win-x64 self-contained Windows App SDK."),
                    Body("Navigation tabs retain selection across close/reopen."),
                    Body("Auto-refresh can be toggled in the toolbar; watcher is lifetime-scoped."),
                    Body("Build-state, candidate RTL and retire traces are diagnostics, never proof."),
                    Body("No shell execution or tools from project metadata."));
        }
    }
}
