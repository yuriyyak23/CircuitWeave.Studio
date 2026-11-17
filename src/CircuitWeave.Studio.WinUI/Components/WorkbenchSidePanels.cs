using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.DesignSystem;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record WorkbenchExplorerProps(
    StudioGraphSnapshot Graph, StudioWorkspaceSession? Workspace,
    string? SelectedNodeId, Action<string> Select, StudioDensity Density, bool Ux00Pilot);

internal sealed class WorkbenchExplorer : Component<WorkbenchExplorerProps>
{
    public override Element Render()
    {
        (int page, Action<int>? setPage) = UseState(0);
        (int nodeGroup, Action<int>? setNodeGroup) = UseState(0);
        (int explorerSection, Action<int>? setExplorerSection) = UseState(0);
        (string? sourceFilter, Action<string>? setSourceFilter) = UseState("");
        (int sourcePage, Action<int>? setSourcePage) = UseState(0);
        (string? sourceSelection, Action<string?>? setSourceSelection) = UseState<string?>(null);
        (int partPage, Action<int>? setPartPage) = UseState(0);
        (int memberPage, Action<int>? setMemberPage) = UseState(0);
        (string? memberFilter, Action<string>? setMemberFilter) = UseState("");
        (string? selectedPart, Action<string?>? setSelectedPart) = UseState<string?>(null);
        (string? selectedMember, Action<string?>? setSelectedMember) = UseState<string?>(null);
        (int dependencyPage, Action<int>? setDependencyPage) = UseState(0);
        (int nestedPage, Action<int>? setNestedPage) = UseState(0);
        (int typeRefPage, Action<int>? setTypeRefPage) = UseState(0);
        (int artifactPage, Action<int>? setArtifactPage) = UseState(0);
        (int mappedPage, Action<int>? setMappedPage) = UseState(0);
        (string? sourcePreview, Action<string>? setSourcePreview) = UseState("");
        (StudioWorkspaceSession? sourcePreviewWorkspace, Action<StudioWorkspaceSession?>? setSourcePreviewWorkspace) = UseState<StudioWorkspaceSession?>(null);
        StudioSourceInventory? inventory = Props.Workspace?.SourceInventory;
        Dictionary<string, StudioCapturedSourceFile>? capturedFiles = inventory?.CapturedSourceFiles?.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, StudioGeneratedSourceFile>? generatedFiles = inventory?.GeneratedSourceFiles?.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<SourceInventorySearch.Match> filtered = inventory is null
            ? Array.Empty<SourceInventorySearch.Match>() : SourceInventorySearch.Find(inventory.Symbols, sourceFilter);
        const int sourcePageSize = 50;
        int sourceLastPage = Math.Max(0, (filtered.Count - 1) / sourcePageSize);
        int sourceCurrent = Math.Clamp(sourcePage, 0, sourceLastPage);
        StudioSourceInventorySymbol? sourceSelected = inventory?.Symbols.FirstOrDefault(s => s.Assembly + "|" + s.Symbol == sourceSelection);
        StudioSourceInventorySymbol? reachabilityParent = sourceSelected?.SourceReachability is { Depth: > 0 } sourceReach
            ? inventory?.Symbols.FirstOrDefault(s => s.Assembly == sourceReach.ParentAssembly && s.Symbol == sourceReach.ParentSymbol) : null;
        StudioSourceInventorySymbol[] nested = sourceSelected is null ? Array.Empty<StudioSourceInventorySymbol>() :
            inventory!.Symbols.Where(s => s.Assembly == sourceSelected.Assembly && s.ContainingType == sourceSelected.Symbol).ToArray();
        StudioSourceInventorySymbol? containing = sourceSelected?.ContainingType is null ? null :
            inventory?.Symbols.FirstOrDefault(s => s.Assembly == sourceSelected.Assembly && s.Symbol == sourceSelected.ContainingType);
        const int nestedPageSize = 20;
        int nestedLastPage = Math.Max(0, (nested.Length - 1) / nestedPageSize);
        int nestedCurrent = Math.Clamp(nestedPage, 0, nestedLastPage);
        IReadOnlyList<string> typeRefs = sourceSelected?.TypeDependencies ?? Array.Empty<string>();
        SourceTypeReferenceResolver? typeResolver = inventory is null ? null : new SourceTypeReferenceResolver(inventory.Symbols);
        const int typeRefPageSize = 20;
        int typeRefLast = Math.Max(0, (typeRefs.Count - 1) / typeRefPageSize);
        int typeRefCurrent = Math.Clamp(typeRefPage, 0, typeRefLast);
        void SelectSource(StudioSourceInventorySymbol item)
        {
            setSourceSelection(item.Assembly + "|" + item.Symbol); setPartPage(0); setMemberPage(0);
            setSelectedPart(null); setSelectedMember(null); setMemberFilter(""); setSourcePreview(""); setNestedPage(0); setTypeRefPage(0); setMappedPage(0);
        }
        StudioSourceInventoryDeclaration? selectedDeclaration = sourceSelected?.Declarations.FirstOrDefault(d => d.File + ":" + d.Line + ":" + d.Column == selectedPart);
        StudioSourceInventoryMember[] selectedMembers = sourceSelected?.Members?.Where(m =>
            (selectedDeclaration is null || selectedDeclaration.MemberIds?.Contains(m.Id, StringComparer.Ordinal) == true) &&
            m.Id.Contains(memberFilter ?? "", StringComparison.OrdinalIgnoreCase)).ToArray() ?? Array.Empty<StudioSourceInventoryMember>();
        const int memberPageSize = 20;
        int memberLastPage = Math.Max(0, (selectedMembers.Length - 1) / memberPageSize);
        int memberCurrent = Math.Clamp(memberPage, 0, memberLastPage);
        IReadOnlyList<StudioObservedDependency> observed = sourceSelected is not null && selectedMember is not null &&
            Props.Workspace?.SourceDependencies?.TryGetValue(sourceSelected.Assembly + "|" + sourceSelected.Symbol + "|" + selectedMember, out IReadOnlyList<StudioObservedDependency>? refs) == true
            ? refs : Array.Empty<StudioObservedDependency>();
        StudioSourceInventoryMember? mappedMember = sourceSelected?.Members?.FirstOrDefault(m => m.Id == selectedMember);
        IReadOnlyList<StudioGraphNode> mappedNodes = sourceSelected is not null && mappedMember is not null && Props.Workspace is not null
            ? SourceMappedNodes.ForMember(Props.Workspace, sourceSelected, mappedMember) : Array.Empty<StudioGraphNode>();
        const int mappedPageSize = 20;
        int mappedLast = Math.Max(0, (mappedNodes.Count - 1) / mappedPageSize);
        int mappedCurrent = Math.Clamp(mappedPage, 0, mappedLast);
        const int dependencyPageSize = 20;
        int dependencyLastPage = Math.Max(0, (observed.Count - 1) / dependencyPageSize);
        int dependencyCurrent = Math.Clamp(dependencyPage, 0, dependencyLastPage);
        const int partPageSize = 10;
        int partCount = sourceSelected?.Declarations.Count ?? 0;
        int partLastPage = Math.Max(0, (partCount - 1) / partPageSize);
        int partCurrent = Math.Clamp(partPage, 0, partLastPage);
        IReadOnlyList<StudioGraphNode> visibleNodes = Props.Graph.Nodes.Where(node => nodeGroup switch
        {
            1 => node.Kind == StudioGraphNodeKind.Module,
            2 => node.Kind == StudioGraphNodeKind.Instance,
            3 => node.Kind is StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort,
            4 => node.Kind == StudioGraphNodeKind.Operation,
            5 => node.Kind is StudioGraphNodeKind.Register or StudioGraphNodeKind.Memory or
                StudioGraphNodeKind.Channel or StudioGraphNodeKind.IpBlock or StudioGraphNodeKind.ClockDomain,
            _ => true
        }).ToArray();
        string[] nodeGroups =
        [
            $"All nodes · {Props.Graph.Nodes.Count}",
            $"Modules · {Props.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module)}",
            $"Instances · {Props.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Instance)}",
            $"Ports · {Props.Graph.Nodes.Count(n => n.Kind is StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort)}",
            $"Operations · {Props.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Operation)}",
            $"State and interfaces · {Props.Graph.Nodes.Count(n => n.Kind is StudioGraphNodeKind.Register or StudioGraphNodeKind.Memory or StudioGraphNodeKind.Channel or StudioGraphNodeKind.IpBlock or StudioGraphNodeKind.ClockDomain)}"
        ];
        const int pageSize = 75;
        int lastPage = Math.Max(0, (visibleNodes.Count - 1) / pageSize);
        int current = Math.Clamp(page, 0, lastPage);
        IReadOnlyList<StudioArtifactInspection> artifacts = Props.Workspace?.Artifacts ?? Array.Empty<StudioArtifactInspection>();
        string[] explorerSections =
        [
            $"Design nodes · {Props.Graph.Nodes.Count}",
            $"Source inventory · {inventory?.Symbols.Count ?? 0}",
            $"Published artifacts · {artifacts.Count}"
        ];
        const int artifactPageSize = 40;
        int artifactLastPage = Math.Max(0, (artifacts.Count - 1) / artifactPageSize);
        int artifactCurrent = Math.Clamp(artifactPage, 0, artifactLastPage);
        return ScrollView(VStack(StudioDesignTokens.RowGap(Props.Density),
            Props.Ux00Pilot ? StudioVisuals.SectionHeader("PROJECT EXPLORER",
                StudioDisplayStatus.StructuralOnly) :
                TextBlock("PROJECT EXPLORER").Bold().FontSize(14),
            TextBlock(Props.Workspace?.Project.Title ?? "HybridCPU-v2 · conceptual demo")
                .FontSize(13),
            ComboBox(explorerSections, explorerSection, setExplorerSection)
                .Header("Explorer section").AutomationName("Project Explorer section")
                .ToolTip("Choose design nodes, source inventory, or published artifacts."),
            explorerSection == 0 ? VStack(8,
                TextBlock("Architecture / Nodes").Bold(),
                ComboBox(nodeGroups, nodeGroup, index => { setNodeGroup(index); setPage(0); })
                    .Header("Node group").AutomationName("Filter architecture nodes by group")
                    .ToolTip("Narrow the node list to modules, instances, ports, operations, or state/interface nodes."),
                TextBlock($"{nodeGroups[nodeGroup]} · {Math.Min(current * pageSize + 1, visibleNodes.Count)}–{Math.Min((current + 1) * pageSize, visibleNodes.Count)}"),
                Props.Ux00Pilot
                    ? StudioVisuals.ContextualToolbar("Explorer nodes",
                        Button("Previous", () => setPage(Math.Max(0, current - 1))).AutomationName("Previous explorer page").IsEnabled(current > 0),
                        Button("Next", () => setPage(Math.Min(lastPage, current + 1))).AutomationName("Next explorer page").IsEnabled(current < lastPage))
                    : HStack(8,
                        Button("Previous", () => setPage(Math.Max(0, current - 1))).AutomationName("Previous explorer page").IsEnabled(current > 0),
                        Button("Next", () => setPage(Math.Min(lastPage, current + 1))).AutomationName("Next explorer page").IsEnabled(current < lastPage)),
                visibleNodes.Count == 0 ?
                    StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                        "No nodes in this group", "This filter has no published nodes.") : VStack(),
                ForEach(visibleNodes.Skip(current * pageSize).Take(pageSize), node =>
                    Props.Ux00Pilot
                        ? StudioVisuals.SelectedNodeAction(
                            node.Kind + " · " + node.DisplayName +
                            (node.Properties?.TryGetValue("targetStatus", out string? status) == true && status == "unresolved" ?
                                " · unresolved target" : ""),
                            node.Id == Props.SelectedNodeId,
                            () => Props.Select(node.Id)).WithKey(node.Id)
                        : Button((node.Id == Props.SelectedNodeId ? "● " : "") +
                                node.Kind + "  " + node.DisplayName,
                            () => Props.Select(node.Id))
                            .AutomationName("Select node " + node.DisplayName + " (" + node.Id + ")")
                            .WithKey(node.Id))) : VStack(),
            explorerSection == 1 && inventory is not null ? VStack(8,
                TextBlock("SOURCE INVENTORY · NOT HWIR").Bold(),
                inventory.BridgeModelInventory is { } bridgeModel
                    ? TextBlock($"HardwareBridge source inventory: {bridgeModel.Types} types, {bridgeModel.Declarations} declarations, {bridgeModel.Members} members · unqualified.").Opacity(0.7)
                    : TextBlock("HardwareBridge model inventory summary not supplied.").Opacity(0.7),
                TextBlock("Separate source observation; revision may differ from AddWord. No instance, RTL or verification implied.").Opacity(0.7),
                Props.Workspace?.SemanticReplay is { } replay
                    ? TextBlock($"Isolated Roslyn replay: {replay.Types} types, {replay.Members} members, {replay.Dependencies} observed references · unqualified; not hardware connectivity.").Opacity(0.7)
                    : TextBlock(""),
                TextBlock(inventory.ProducerMetadataReferenceMode == "executing-runtime"
                    ? $"Semantic inventory used {inventory.ProducerMetadataReferenceCount} executing-runtime metadata references, not the evaluated MSBuild reference set."
                    : "Metadata reference mode was not reported in this publication.").Opacity(0.7),
                TextBlock(inventory.ProducerCheckedFiles is int count
                    ? $"Producer reports {count} listed input files matched at publication; not current or independent proof."
                    : "Source freshness not checked in this publication.").Opacity(0.7),
                TextBlock(inventory.ProducerRootProjectStatus == "matched"
                    ? "Producer reports root project bytes matched at publication."
                    : "Root project byte check was not reported in this publication.").Opacity(0.7),
                TextBlock(inventory.ProducerCheckedImportProjects is int projectCount && inventory.ProducerImportFileOccurrences is int importOccurrences
                    ? $"Producer reports {projectCount} independently evaluated projects and {importOccurrences} project/import file occurrences matched; propagation and completeness remain unqualified."
                    : inventory.ProducerCheckedImports is int importCount
                    ? $"Producer reports {importCount} root project/import files matched; referenced-project imports and evaluation completeness remain unqualified."
                    : "Root-project MSBuild imports were not reported as checked.").Opacity(0.7),
                inventory.GeneratedSourceProvenance is { } generatorProvenance
                    ? TextBlock("Generated source producer: " + generatorProvenance.Path + " · SHA-256 " + generatorProvenance.Sha256 + " · " + generatorProvenance.Status).Opacity(0.7)
                    : TextBlock("No generated source provenance in this snapshot.").Opacity(0.7),
                TextBox(sourceFilter, value => { setSourceFilter(value); setSourcePage(0); }, placeholderText: "Search source types, members or assemblies")
                    .AutomationName("Search source inventory"),
                TextBlock($"Symbols {Math.Min(sourceCurrent * sourcePageSize + 1, filtered.Count)}–{Math.Min((sourceCurrent + 1) * sourcePageSize, filtered.Count)} of {filtered.Count} (total {inventory.Symbols.Count})"),
                HStack(8,
                    Button("Previous", () => setSourcePage(Math.Max(0, sourceCurrent - 1))).AutomationName("Previous source inventory page"),
                    Button("Next", () => setSourcePage(Math.Min(sourceLastPage, sourceCurrent + 1))).AutomationName("Next source inventory page")),
                ForEach(filtered.Skip(sourceCurrent * sourcePageSize).Take(sourcePageSize), item =>
                    Button(item.Symbol.Symbol + (item.TypeMatches || item.MatchingMembers == 0 ? "" : $" · {item.MatchingMembers} matching members"), () =>
                    {
                        SelectSource(item.Symbol);
                        if (!item.TypeMatches) setMemberFilter((sourceFilter ?? "").Trim());
                    })
                        .AutomationName("Select source symbol " + item.Symbol.Symbol)
                        .WithKey(item.Symbol.Assembly + "|" + item.Symbol.Symbol)),
                sourceSelected is null ? TextBlock("Select a source symbol") : VStack(4,
                    TextBlock(sourceSelected.Symbol).Bold(),
                    sourceSelected.SourceReachability is { } reach ? VStack(2,
                        TextBlock($"OBSERVED SOURCE PATH · depth {reach.Depth} · producer-supplied, unverified").Bold(),
                        TextBlock(inventory.SourceReachability?.ProducerCheckedEdges == true
                            ? "Producer reports each path edge matched its semantic report; this is not independent proof or hardware connectivity."
                            : "Source references only; not an instance hierarchy or hardware connectivity."),
                        reach.Depth == 0 ? TextBlock("Source observation root") :
                            reachabilityParent is not null ? Button("Predecessor: " + reachabilityParent.Symbol + " · " + reach.EdgeKind,
                                () => SelectSource(reachabilityParent)).AutomationName("Select observed source predecessor " + reachabilityParent.Symbol) :
                                TextBlock("Observed predecessor unavailable"),
                        TextBlock(reach.FromMember is null ? "" : "Observed from: " + reach.FromMember)) :
                        TextBlock("No observed path from Processor supplied; absence does not prove independence."),
                    TextBlock(sourceSelected.Assembly + " · " + sourceSelected.Kind + " · " + sourceSelected.MemberCount + " members"),
                    TextBlock("Accessibility: " + (sourceSelected.Accessibility ?? "not supplied")),
                    TextBlock("Type attributes: " + (sourceSelected.Attributes is null ? "not supplied" :
                        sourceSelected.Attributes.Count == 0 ? "none observed" : string.Join("; ", sourceSelected.Attributes.Select(a => a.Text + " @ " + a.File + ":" + a.Line)))),
                    TextBlock(sourceSelected.BlockingReason ?? "Hardware role and source-to-HWIR elaboration not established."),
                    sourceSelected.ProducerStageStatus is { } typeStages ? VStack(2,
                        TextBlock("PRODUCER TYPE STAGE STATUS · UNVERIFIED").Bold(),
                        TextBlock("Inventory: " + typeStages.Inventory), TextBlock("HWIR: " + typeStages.Hwir),
                        TextBlock("RTL: " + typeStages.Rtl), TextBlock("Simulation: " + typeStages.Simulation),
                        TextBlock("Independent verification: " + typeStages.IndependentVerification),
                        TextBlock("Studio: " + typeStages.Studio)) : TextBlock(""),
                    TextBlock(sourceSelected.Coverage is { } status
                        ? "Inventory: " + status.Inventory + " · role: " + status.HardwareRole + " · HWIR: " + status.Hwir +
                          " · RTL: " + status.Rtl + " · simulation: " + status.Simulation + " · independent verification: " + status.IndependentVerification
                        : "No per-symbol coverage supplied.").Opacity(0.7),
                    containing is null ? TextBlock(sourceSelected.ContainingType is null ? "Top-level source type" : "Containing source type unavailable: " + sourceSelected.ContainingType) :
                        Button("Containing type: " + containing.Symbol, () => SelectSource(containing)).AutomationName("Select containing source type " + containing.Symbol),
                    TextBlock($"Nested source types {Math.Min(nestedCurrent * nestedPageSize + 1, nested.Length)}–{Math.Min((nestedCurrent + 1) * nestedPageSize, nested.Length)} of {nested.Length}"),
                    HStack(8,
                        Button("Previous nested", () => setNestedPage(Math.Max(0, nestedCurrent - 1))).AutomationName("Previous nested source types"),
                        Button("Next nested", () => setNestedPage(Math.Min(nestedLastPage, nestedCurrent + 1))).AutomationName("Next nested source types")),
                    ForEach(nested.Skip(nestedCurrent * nestedPageSize).Take(nestedPageSize), child =>
                        Button(child.Symbol, () => SelectSource(child)).AutomationName("Select nested source type " + child.Symbol).WithKey(child.Assembly + "|" + child.Symbol)),
                    TextBlock($"Observed type references {Math.Min(typeRefCurrent * typeRefPageSize + 1, typeRefs.Count)}–{Math.Min((typeRefCurrent + 1) * typeRefPageSize, typeRefs.Count)} of {typeRefs.Count} · incomplete"),
                    HStack(8,
                        Button("Previous types", () => setTypeRefPage(Math.Max(0, typeRefCurrent - 1))),
                        Button("Next types", () => setTypeRefPage(Math.Min(typeRefLast, typeRefCurrent + 1)))),
                    ForEach(typeRefs.Skip(typeRefCurrent * typeRefPageSize).Take(typeRefPageSize), typeRef =>
                    {
                        IReadOnlyList<StudioSourceInventorySymbol> matches = typeResolver?.Resolve(typeRef) ?? Array.Empty<StudioSourceInventorySymbol>();
                        return matches.Count == 1
                            ? Button(typeRef, () => SelectSource(matches[0])).AutomationName("Select referenced source type " + typeRef).WithKey(typeRef)
                            : TextBlock(typeRef + (matches.Count == 0 ? " · no exact source type" : " · ambiguous source type")).WithKey(typeRef);
                    }),
                    TextBlock($"Declarations {Math.Min(partCurrent * partPageSize + 1, partCount)}–{Math.Min((partCurrent + 1) * partPageSize, partCount)} of {partCount}"),
                    HStack(8,
                        Button("Previous parts", () => setPartPage(Math.Max(0, partCurrent - 1))).AutomationName("Previous source declaration page"),
                        Button("Next parts", () => setPartPage(Math.Min(partLastPage, partCurrent + 1))).AutomationName("Next source declaration page")),
                    TextBlock(ReferenceEquals(sourcePreviewWorkspace, Props.Workspace) ? sourcePreview : "").AutomationName("Captured source preview"),
                    ForEach(sourceSelected.Declarations.Skip(partCurrent * partPageSize).Take(partPageSize), part =>
                        VStack(2,
                            TextBlock(part.File + ":" + part.Line + ":" + part.Column + " · " + part.MemberCount + " members"),
                            TextBlock("Modifiers: " + (part.Modifiers is null ? "not supplied" : string.Join(" ", part.Modifiers)) +
                                " · Attributes: " + (part.Attributes is null ? "not supplied" : string.Join(" ", part.Attributes))),
                            Button("Show members in this part", () => { setSelectedPart(part.File + ":" + part.Line + ":" + part.Column); setMemberPage(0); })
                                .AutomationName("Show members in source part " + part.File + ":" + part.Line),
                            TextBlock(capturedFiles is not null && capturedFiles.TryGetValue(part.File, out global::CircuitWeave.Studio.Integration.StudioCapturedSourceFile? sourceFile)
                                ? "Producer-captured SHA-256 " + sourceFile.Sha256 + " · " + sourceFile.Length + " bytes; current file not checked."
                                : generatedFiles is not null && generatedFiles.TryGetValue(part.File, out global::CircuitWeave.Studio.Integration.StudioGeneratedSourceFile? generatedFile)
                                    ? "Generated snapshot · " + generatedFile.Generator + " · " + generatedFile.HintName + " · SHA-256 " + generatedFile.Sha256
                                    : "No captured source identity available.").Opacity(0.7),
                            Button("Show captured source", () =>
                            {
                                setSourcePreviewWorkspace(Props.Workspace);
                                if (Props.Workspace?.CapturedSourceTexts?.TryGetValue(part.File, out string? source) != true)
                                {
                                    setSourcePreview("Captured source text unavailable in this snapshot.");
                                    return;
                                }
                                string[] lines = (source ?? string.Empty).Replace("\r\n", "\n").Split('\n');
                                int start = Math.Max(0, part.Line - 6);
                                string excerpt = string.Join("\n", lines.Skip(start).Take(11)
                                    .Select((line, offset) => (start + offset + 1) + ": " + line));
                                setSourcePreview(part.File + ":" + part.Line + (generatedFiles?.ContainsKey(part.File) == true ? " · generated snapshot bytes\n" : " · captured snapshot bytes\n") +
                                    (excerpt.Length <= 5000 ? excerpt : excerpt[..5000] + "\n[preview truncated]"));
                            }).AutomationName("Show captured source " + part.File + ":" + part.Line))
                            .WithKey(part.File + ":" + part.Line + ":" + part.Column)),
                    TextBlock("SOURCE MEMBERS · UNQUALIFIED").Bold(),
                    TextBlock(selectedDeclaration is null ? "All parts" : "Selected part: " + selectedDeclaration.File + ":" + selectedDeclaration.Line),
                    Button("Show members from all parts", () => { setSelectedPart(null); setMemberPage(0); }).AutomationName("Show members from all source parts"),
                    TextBox(memberFilter, value => { setMemberFilter(value); setMemberPage(0); }, placeholderText: "Search selected symbol members")
                        .AutomationName("Search source members"),
                    TextBlock($"Members {Math.Min(memberCurrent * memberPageSize + 1, selectedMembers.Length)}–{Math.Min((memberCurrent + 1) * memberPageSize, selectedMembers.Length)} of {selectedMembers.Length}"),
                    HStack(8,
                        Button("Previous members", () => setMemberPage(Math.Max(0, memberCurrent - 1))).AutomationName("Previous source members page"),
                        Button("Next members", () => setMemberPage(Math.Min(memberLastPage, memberCurrent + 1))).AutomationName("Next source members page")),
                    ForEach(selectedMembers.Skip(memberCurrent * memberPageSize).Take(memberPageSize), member =>
                        VStack(2, TextBlock(member.Id),
                            Button("Show observed dependencies and mapped nodes", () => { setSelectedMember(member.Id); setDependencyPage(0); setMappedPage(0); })
                                .AutomationName("Show dependencies " + member.Id),
                            TextBlock((member.Kind ?? "Unknown kind") + " · " + (member.ObservedDependencyCount?.ToString() ?? "unknown") + " observed dependencies (incomplete)"),
                            TextBlock(member.BlockingReason ?? ""),
                            member.ProducerStageStatus is { } stages ? VStack(2,
                                TextBlock("PRODUCER STAGE STATUS · UNVERIFIED").Bold(),
                                TextBlock("Inventory: " + stages.Inventory), TextBlock("HWIR: " + stages.Hwir),
                                TextBlock("RTL: " + stages.Rtl), TextBlock("Simulation: " + stages.Simulation),
                                TextBlock("Independent verification: " + stages.IndependentVerification),
                                TextBlock("Studio: " + stages.Studio)) : TextBlock(""),
                            TextBlock("Accessibility: " + (member.Accessibility ?? "not supplied") + " · static: " + (member.IsStatic?.ToString() ?? "not supplied") +
                                " · attributes: " + (member.Attributes is null ? "not supplied" : string.Join(", ", member.Attributes))),
                            ForEach(member.Locations, location => TextBlock(location.File + ":" + location.Line + ":" + location.Column)
                                .WithKey(location.File + ":" + location.Line + ":" + location.Column)))
                            .WithKey(member.Id)),
                    selectedMember is null ? TextBlock("Select a member to inspect observed dependencies.") : VStack(4,
                        TextBlock($"Source-map nodes {Math.Min(mappedCurrent * mappedPageSize + 1, mappedNodes.Count)}–{Math.Min((mappedCurrent + 1) * mappedPageSize, mappedNodes.Count)} of {mappedNodes.Count} · producer association, unverified"),
                        HStack(8, Button("Previous mapped nodes", () => setMappedPage(Math.Max(0, mappedCurrent - 1))),
                            Button("Next mapped nodes", () => setMappedPage(Math.Min(mappedLast, mappedCurrent + 1)))),
                        ForEach(mappedNodes.Skip(mappedCurrent * mappedPageSize).Take(mappedPageSize), node =>
                            Button(node.Kind + " · " + node.DisplayName + " · " + node.Id, () => Props.Select(node.Id))
                                .AutomationName("Select mapped node " + node.Id).WithKey(node.Id)),
                        TextBlock("Observed references for " + selectedMember + (Props.Workspace?.SemanticReplay?.ProvidesDependencies == true
                            ? " · isolated Roslyn replay, incomplete, not hardware connectivity"
                            : " · incomplete, not hardware connectivity")),
                        Props.Workspace?.SemanticReplay?.ProvidesDependencies == true
                            ? TextBlock("Replay uses references recorded from an isolated build; source observations remain unqualified.")
                            : inventory.ProducerMetadataReferenceMode == "executing-runtime"
                            ? TextBlock("External assembly identities reflect executing-runtime references and can differ from MSBuild reference assemblies.")
                            : TextBlock(""),
                        TextBlock($"References {Math.Min(dependencyCurrent * dependencyPageSize + 1, observed.Count)}–{Math.Min((dependencyCurrent + 1) * dependencyPageSize, observed.Count)} of {observed.Count}"),
                        HStack(8,
                            Button("Previous references", () => setDependencyPage(Math.Max(0, dependencyCurrent - 1))),
                            Button("Next references", () => setDependencyPage(Math.Min(dependencyLastPage, dependencyCurrent + 1)))),
                        ForEach(observed.Skip(dependencyCurrent * dependencyPageSize).Take(dependencyPageSize), edge =>
                        {
                            IReadOnlyList<StudioSourceInventorySymbol> matches = typeResolver?.ResolveMember(edge.Assembly, edge.Target) ?? Array.Empty<StudioSourceInventorySymbol>();
                            return VStack(2,
                                TextBlock(edge.Kind + " · " + edge.Target + " · " + edge.File + ":" + edge.Line + ":" + edge.Column),
                                matches.Count == 1 ? Button("Show target source type", () => { SelectSource(matches[0]); setSelectedMember(edge.Target); })
                                    .AutomationName("Select dependency target " + edge.Target) :
                                    TextBlock(matches.Count == 0 ? "Target source member unavailable" : "Target source member ambiguous"))
                                .WithKey(edge.Kind + "|" + edge.Target + "|" + edge.File + ":" + edge.Line + ":" + edge.Column);
                        }))),
                TextBlock("Source results are listed above the selected symbol details.").Opacity(0.7)
            ) : explorerSection == 1 ? TextBlock("No source inventory is available in this project snapshot.").Opacity(0.7) : VStack(),
            explorerSection == 2 ? VStack(8,
                TextBlock("PUBLISHED ARTIFACTS · READ ONLY").Bold(),
                TextBlock($"Artifacts {Math.Min(artifactCurrent * artifactPageSize + 1, artifacts.Count)}–{Math.Min((artifactCurrent + 1) * artifactPageSize, artifacts.Count)} of {artifacts.Count}"),
                Props.Ux00Pilot
                    ? StudioVisuals.ContextualToolbar("Published artifacts",
                        Button("Previous", () => setArtifactPage(Math.Max(0, artifactCurrent - 1))).AutomationName("Previous artifacts page").IsEnabled(artifactCurrent > 0),
                        Button("Next", () => setArtifactPage(Math.Min(artifactLastPage, artifactCurrent + 1))).AutomationName("Next artifacts page").IsEnabled(artifactCurrent < artifactLastPage))
                    : HStack(8,
                        Button("Previous", () => setArtifactPage(Math.Max(0, artifactCurrent - 1))).AutomationName("Previous artifacts page").IsEnabled(artifactCurrent > 0),
                        Button("Next", () => setArtifactPage(Math.Min(artifactLastPage, artifactCurrent + 1))).AutomationName("Next artifacts page").IsEnabled(artifactCurrent < artifactLastPage)),
                artifacts.Count == 0 ?
                    StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "No published artifacts",
                        "The accepted project has no entries in its artifact inventory.") : VStack(),
                ForEach(artifacts.Skip(artifactCurrent * artifactPageSize).Take(artifactPageSize),
                    item => Props.Ux00Pilot
                        ? VStack(4,
                            StudioVisuals.Property("Artifact", item.Artifact.Kind + " · " + item.Artifact.Id, identifier: true),
                            StudioVisuals.Property("Path", item.Artifact.RelativePath),
                            TextBlock("Read-only published artifact · no tool was launched.")
                                .FontSize(StudioDesignTokens.PropertyFontSize)
                                .Foreground(Theme.SecondaryText))
                            .WithKey(item.Artifact.Id)
                        : Card(VStack(3,
                            TextBlock(item.Artifact.Kind + " · " + item.Artifact.Id).Bold(),
                            TextBlock(item.Artifact.RelativePath).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                            TextBlock("Read-only artifact · external program not launched").Opacity(0.65)
                        )).WithKey(item.Artifact.Id))) : VStack(),
            TextBlock(Props.Workspace is null ? "Sample only — NOT EXTRACTED" :
                "File workspace — STRUCTURAL ONLY").Opacity(0.7)
        ).Padding(StudioDesignTokens.ContentPadding(Props.Density)));
    }
}

internal sealed record WorkbenchInspectorProps(
    StudioGraphSnapshot Graph, StudioWorkspaceSession? Workspace, string? SelectedNodeId,
    StudioDensity Density, bool Ux00Pilot);

internal sealed class WorkbenchInspector : Component<WorkbenchInspectorProps>
{
    public override Element Render()
    {
        (int artifactPage, Action<int> setArtifactPage) = UseState(0);
        StudioGraphNode? selected = Props.Graph.Nodes.FirstOrDefault(n => n.Id == Props.SelectedNodeId);
        StudioImportedSourceMapping? mapping = Props.Workspace?.SourceMap?.Mappings.FirstOrDefault(m => m.GraphNodeId == selected?.Id);
        StudioSourceLocation? origin = selected?.Source ?? mapping?.Source;
        string? capturedExcerpt = origin is not null && Props.Workspace is not null ? CapturedNodeSource.Excerpt(Props.Workspace, origin) : null;
        StudioSourceLocation? targetOrigin = InstanceTargetSource.Resolve(Props.Graph, Props.Workspace?.SourceMap, selected?.Id);
        string? targetExcerpt = targetOrigin is not null && Props.Workspace is not null ? CapturedNodeSource.Excerpt(Props.Workspace, targetOrigin) : null;
        IReadOnlyList<StudioArtifactInspection> artifacts = Props.Workspace?.Artifacts ?? Array.Empty<StudioArtifactInspection>();
        const int pageSize = 25;
        int lastPage = Math.Max(0, (artifacts.Count - 1) / pageSize);
        int page = Math.Clamp(artifactPage, 0, lastPage);
        return ScrollView(VStack(StudioDesignTokens.RowGap(Props.Density),
            Props.Ux00Pilot ? StudioVisuals.SectionHeader("INSPECTOR",
                selected is null ? StudioDisplayStatus.NoArtifact : StudioDisplayStatus.StructuralOnly) :
                TextBlock("INSPECTOR").Bold(),
            selected is null ? StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                "Nothing selected", "Select a node from this accepted snapshot to inspect its properties.") : Empty(),
            Card(VStack(6,
                TextBlock(selected?.DisplayName ?? "Nothing selected").SemiBold(),
                Props.Ux00Pilot
                    ? StudioVisuals.Property("Node ID", selected?.Id, identifier: true)
                    : TextBlock("Node ID: " + (selected?.Id ?? "—")),
                TextBlock("Kind: " + (selected?.Kind.ToString() ?? "—")),
                TextBlock("Width: " + (selected?.Width ?? "not specified")),
                TextBlock("Module: " + (selected?.ModuleId ?? "top/root")),
                TextBlock(selected?.Kind == StudioGraphNodeKind.Instance && selected.Properties?.TryGetValue("targetModule", out string? targetModule) == true
                    ? "Target: " + targetModule + (selected.Properties.TryGetValue("targetStatus", out string? targetStatus) && targetStatus == "unresolved" ? " · unresolved in published HWIR" : " · present") : "")
            )),
            targetOrigin is null ? VStack() : Card(VStack(6,
                TextBlock("Instance target source").Bold(),
                TextBlock(targetOrigin.RelativePath),
                TextBlock(targetOrigin.Symbol ?? "No source symbol"),
                TextBlock(targetExcerpt ?? "Captured source excerpt unavailable or ambiguous.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).AutomationName("Instance target captured source")
            )),
            Card(VStack(6,
                TextBlock("Source origin").Bold(),
                TextBlock(origin is null ? "UNMAPPED" :
                    Props.Workspace?.BridgeProvenance?.SourceKind == "capturedWorkingTree"
                        ? origin.Repository + " · base HEAD " + origin.Commit + " · captured working bytes"
                        : origin.Repository + " @ " + origin.Commit),
                TextBlock(origin?.RelativePath ?? "No source path"),
                TextBlock(origin?.Symbol ?? "No source symbol"),
                TextBlock(mapping is null ? "" : "Source map · " + mapping.Role).Opacity(0.7),
                TextBlock(capturedExcerpt ?? "Captured source excerpt unavailable or ambiguous.")
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).AutomationName("Selected node captured source")
            )),
            Card(VStack(6,
                TextBlock("Verification").Bold(),
                StudioVisuals.Status(StudioDisplayStatus.NotRun),
                TextBlock("SHA-256 checks file bytes, not Golden ↔ RTL equivalence.")
            )),
            Props.Workspace?.BridgeProvenance is not { } bridge ? VStack() : Card(VStack(4,
                TextBlock("HardwareBridge · producer reported").Bold(),
                TextBlock("Snapshot SHA-256: " + bridge.SnapshotDigest),
                TextBlock("Source: " + bridge.SourcePath),
                TextBlock("CoreLib SHA-256: " + bridge.MetadataSha256),
                TextBlock(bridge.SourceKind == "capturedWorkingTree"
                    ? "Captured working bytes · commit is base HEAD, not a clean-tree claim."
                    : "Pinned Golden source."),
                TextBlock("Candidate only · no independent proof").Opacity(0.7))),
            Props.Workspace?.SchedulerCallProvenance is not { } schedulerCall ? VStack() : Card(VStack(4,
                TextBlock("Scheduler source provenance · producer reported").Bold(),
                TextBlock("Base HEAD: " + schedulerCall.BaseCommit + " · HWIR identity: " + schedulerCall.HwirSha256),
                TextBlock(schedulerCall.CanonicalHwirDigestMatched ? "Graph imported from digest-matched canonical HWIR · integrity only" : "Canonical HWIR bytes unavailable · producer-reported identity"),
                ForEach(schedulerCall.Sources, source => VStack(2, TextBlock(source.Role + " · " + source.Symbol),
                    TextBlock(source.Path + " · SHA-256 " + source.Sha256)).WithKey(source.Role)),
                TextBlock("Captured bytes matched inventory; hardware behavior and equivalence remain unverified.").Opacity(0.7))),
            TextBlock("Artifacts").Bold(),
            TextBlock($"Artifacts {Math.Min(page * pageSize + 1, artifacts.Count)}–{Math.Min((page + 1) * pageSize, artifacts.Count)} of {artifacts.Count}"),
            Props.Ux00Pilot
                ? StudioVisuals.ContextualToolbar("Inspector artifacts",
                    Button("Previous artifacts", () => setArtifactPage(Math.Max(0, page - 1)))
                        .IsEnabled(page > 0).AutomationName("Previous inspector artifacts page"),
                    Button("Next artifacts", () => setArtifactPage(Math.Min(lastPage, page + 1)))
                        .IsEnabled(page < lastPage).AutomationName("Next inspector artifacts page"))
                : HStack(8,
                    Button("Previous artifacts", () => setArtifactPage(Math.Max(0, page - 1))).AutomationName("Previous inspector artifacts page"),
                    Button("Next artifacts", () => setArtifactPage(Math.Min(lastPage, page + 1))).AutomationName("Next inspector artifacts page")),
            ForEach(artifacts.Skip(page * pageSize).Take(pageSize),
                item => VStack(2,
                    TextBlock(item.Artifact.Id).Bold(),
                    TextBlock(item.HasDeclaredDigest ? "SHA-256 matched · integrity only"
                        : "No declared SHA-256").Opacity(0.65)
                ).WithKey(item.Artifact.Id))
        ).Padding(StudioDesignTokens.ContentPadding(Props.Density)));
    }
}
