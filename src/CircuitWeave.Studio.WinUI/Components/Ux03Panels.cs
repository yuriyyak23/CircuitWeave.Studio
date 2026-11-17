using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Controls;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record Ux03ExplorerProps(
    Ux03Projection Projection, StudioWorkspaceSession Workspace, long Revision,
    Ux03Selection? Selection, string? NavigationNodeId,
    Action<Ux03Selection> Inspect, Action<string> SelectNode);

internal sealed record Ux03BrowserState(long Revision, int Mode, string Filter, int Kind,
    IReadOnlySet<string> Expanded, IReadOnlySet<string> Favorites, IReadOnlyList<string> Recent,
    int RowMode, int ArtifactKind, int ArtifactIntegrity)
{
    internal static Ux03BrowserState Initial(long revision) =>
        new(revision, 0, "", 0, new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal), Array.Empty<string>(), 1, 0, 0);
}

/// <summary>Bounded flat virtualization of a lazy module hierarchy; no all-node WinUI tree.</summary>
internal sealed class Ux03Explorer : Component<Ux03ExplorerProps>
{
    private static readonly string[] Modes = ["Design", "Sources", "Captured / Generated", "Artifacts"];
    private static readonly string[] Kinds =
        ["All", "Module", "Instance", "Operation", "Register", "Port", "Memory", "State", "Unknown"];
    private static readonly string[] RowModes = ["Name", "Name / Kind", "Name / Kind / ID"];
    private static readonly string[] ArtifactKinds =
        ["All", .. Enum.GetNames<StudioArtifactKind>()];
    private static readonly string[] Integrity =
        ["All integrity states", "Declared SHA matched at import", "SHA not declared"];

    public override Element Render()
    {
        (Ux03BrowserState? raw, Action<Ux03BrowserState>? setState) = UseState(Ux03BrowserState.Initial(Props.Revision));
        Ref<VirtualListRef?> rowList = UseRef<VirtualListRef?>(null);
        Ux03BrowserState state = raw.Revision == Props.Revision ? raw : Ux03BrowserState.Initial(Props.Revision);
        void Update(Func<Ux03BrowserState, Ux03BrowserState> change) => setState(change(state));

        bool Exists(string kind, string id) => kind switch
        {
            "node" => Props.Projection.Contains(id),
            "source" => Props.Workspace.SourceInventory?.Symbols.Count(s =>
                s.Assembly + "|" + s.Symbol == id) == 1,
            "captured" => Props.Workspace.SourceInventory?.CapturedSourceFiles?.Count(s => s.Path == id) == 1,
            "generated" => Props.Workspace.SourceInventory?.GeneratedSourceFiles?.Count(s => s.Path == id) == 1,
            "artifact" => Props.Workspace.Artifacts.Count(a => a.Artifact.Id == id) == 1,
            _ => false
        };
        void Choose(string kind, string id)
        {
            if (!Exists(kind, id)) return;
            Props.Inspect(new(Props.Revision, kind, id));
            if (kind == "node") Props.SelectNode(id);
            Update(s => s with
            {
                Recent = new[] { kind + ":" + id }.Concat(s.Recent.Where(x => x != kind + ":" + id))
                    .Take(12).ToArray()
            });
        }
        Ux03Projection design = Props.Projection;
        string filter = state.Filter.Trim();
        IReadOnlyList<Ux03Row> rows = state.Mode == 0
            ? design.Visible(state.Expanded, filter, Kinds[Math.Clamp(state.Kind, 0, Kinds.Length - 1)])
            : Array.Empty<Ux03Row>();
        StudioSourceInventory? inventory = Props.Workspace.SourceInventory;
        StudioSourceInventorySymbol[] sources = state.Mode == 1 && inventory is not null
            ? inventory.Symbols.Where(s => string.IsNullOrEmpty(filter) ||
                s.Symbol.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                s.Assembly.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Take(4097).ToArray() : Array.Empty<StudioSourceInventorySymbol>();
        StudioCapturedSourceFile[] captures = state.Mode == 2
            ? (inventory?.CapturedSourceFiles ?? Array.Empty<StudioCapturedSourceFile>())
                .Where(f => string.IsNullOrEmpty(filter) || f.Path.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Take(4097).ToArray() : Array.Empty<StudioCapturedSourceFile>();
        StudioGeneratedSourceFile[] generated = state.Mode == 2
            ? (inventory?.GeneratedSourceFiles ?? Array.Empty<StudioGeneratedSourceFile>())
                .Where(f => string.IsNullOrEmpty(filter) || f.Path.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Take(4097).ToArray() : Array.Empty<StudioGeneratedSourceFile>();
        string artifactKind = ArtifactKinds[Math.Clamp(state.ArtifactKind, 0, ArtifactKinds.Length - 1)];
        StudioArtifactInspection[] artifacts = state.Mode == 3
            ? Props.Workspace.Artifacts.Where(a =>
                (artifactKind == "All" || a.Artifact.Kind.ToString() == artifactKind) &&
                (state.ArtifactIntegrity == 0 ||
                    a.HasDeclaredDigest == (state.ArtifactIntegrity == 1)) &&
                (string.IsNullOrEmpty(filter) ||
                    a.Artifact.Id.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    a.Artifact.RelativePath.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                .Take(4097).ToArray() : Array.Empty<StudioArtifactInspection>();
        // WorkbenchNavigation is authoritative for graph node selection even when
        // selected from HWIR Graph, Search, Command Palette or other tabs.
        Ux03Selection? effective = Props.Selection is { Revision: var localRevision } local &&
                localRevision == Props.Revision && local.Kind != "node"
            ? local
            : Props.NavigationNodeId is { } navigationId && design.Contains(navigationId)
                ? new Ux03Selection(Props.Revision, "node", navigationId)
                : Props.Selection is { Revision: var revision } selection && revision == Props.Revision
                    ? selection : null;
        bool isSelection = effective is not null;
        bool canReveal = effective is { Kind: "node" } && design.Contains(effective.Id);
        void Reveal()
        {
            if (!canReveal) return;
            string id = effective!.Id;
            HashSet<string> expanded = new HashSet<string>(state.Expanded, StringComparer.Ordinal);
            foreach (string parent in design.Ancestors(id)) expanded.Add(parent);
            // Search result view makes the selected exact ID visible even when it was
            // far beyond a bounded expanded viewport. Does not invent ancestry.
            Update(s => s with { Mode = 0, Filter = id, Kind = 0, Expanded = expanded });
            // In exact-ID result mode the target is the first row, including when
            // its original hierarchy was beyond the 4,096 descriptor cap.
            rowList.Current?.ScrollToIndex(0);
        }
        string? currentNodeId = canReveal ? effective!.Id : null;
        string? parentId = currentNodeId is not null ? design.Parent(currentNodeId) : null;

        return VStack(8,
            TextBlock("EXPLORER · UX03").Bold().FontSize(14),
            TextBlock("Snapshot revision " + Props.Revision + " · " + Props.Workspace.Project.ProjectId)
                .FontSize(11).ToolTip(Props.Workspace.ProjectPath),
            ComboBox(Modes, state.Mode, value => Update(s => s with { Mode = value, Filter = "", Kind = 0 }))
                .Header("Explorer mode").AutomationName("Explorer mode"),
            TextBox(state.Filter, value => Update(s => s with { Filter = value }), placeholderText: "Find exact ID, name or path")
                .AutomationName("Filter Explorer"),
            state.Mode == 0 ? VStack(4,
                ComboBox(Kinds, state.Kind, value => Update(s => s with { Kind = value }))
                    .Header("Graph kind").AutomationName("Graph kind filter"),
                ComboBox(RowModes, state.RowMode, value => Update(s => s with { RowMode = value }))
                    .Header("Row detail").AutomationName("Graph row detail"),
                TextBlock($"Addressable {design.AddressableCount} · ambiguous IDs {design.AmbiguousNodeIds}"),
                HStack(4,
                    Button("Reveal", Reveal).IsEnabled(canReveal).AutomationName("Reveal selected graph ID"),
                    Button("Parent", () => { if (parentId is not null && design.Contains(parentId)) Choose("node", parentId); })
                        .IsEnabled(parentId is not null).AutomationName("Go to actual parent"),
                    Button("Top", () => { if (design.Top is { } top) Choose("node", top); })
                        .IsEnabled(design.Top is not null).AutomationName("Go to published top module")),
                TextBlock("ModuleId hierarchy only · structural, NOT VERIFIED"),
                TextBlock($"{rows.Count} visible descriptors (max 4096); only viewport rows are mounted"),
                VirtualList(
                    itemCount: rows.Count,
                    renderItem: i =>
                    {
                        Ux03Row row = rows[i];
                        StudioGraphNode node = row.Node;
                        bool expanded = state.Expanded.Contains(node.Id);
                        string icon = node.Kind switch
                        {
                            StudioGraphNodeKind.Module => "▣",
                            StudioGraphNodeKind.Instance => "▤",
                            StudioGraphNodeKind.Operation => "ƒ",
                            StudioGraphNodeKind.Register => "▦",
                            StudioGraphNodeKind.Memory => "▥",
                            StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort => "⇄",
                            _ => "◇"
                        };
                        bool mapped = design.ExactSource(Props.Workspace, node.Id) is not null;
                        Element menu = mapped
                            ? MenuFlyout(Button("⋯").AutomationName("Node actions " + node.Id),
                                MenuItem("Open", () => Choose("node", node.Id)),
                                MenuItem("Copy full ID", () => Ux03Clipboard.Copy(node.Id)),
                                MenuItem("Relations (structural)", () => Choose("node", node.Id)),
                                MenuItem("Inspect exact mapped source", () => Choose("node", node.Id)))
                            : MenuFlyout(Button("⋯").AutomationName("Node actions " + node.Id),
                                MenuItem("Open", () => Choose("node", node.Id)),
                                MenuItem("Copy full ID", () => Ux03Clipboard.Copy(node.Id)),
                                MenuItem("Relations (structural)", () => Choose("node", node.Id)));
                        return HStack(2,
                            Button(row.Children == 0 ? "·" : expanded ? "▾" : "▸", () =>
                            {
                                if (row.Children == 0) return;
                                HashSet<string> next = new HashSet<string>(state.Expanded, StringComparer.Ordinal);
                                if (!next.Add(node.Id)) next.Remove(node.Id);
                                Update(s => s with { Expanded = next });
                            }).IsEnabled(row.Children > 0)
                                .AutomationName((expanded ? "Collapse " : "Expand ") + node.Id)
                                .Width(30),
                            Button((currentNodeId == node.Id ? "● " : "") +
                                    new string('·', Math.Min(row.Depth, 12)) +
                                    (row.SearchMatch && filter.Length > 0 ? " MATCH " : "") +
                                    icon + " " + WorkbenchPreview.Text(node.DisplayName, 48) +
                                    (state.RowMode >= 1 ? " [" + node.Kind + "]" : "") +
                                    (state.RowMode == 2 ? " · " + WorkbenchPreview.Text(node.Id, 32) : "") +
                                    " (" + row.Children + ")", () => Choose("node", node.Id))
                                .ToolTip(node.Id).AutomationName("Open graph node " + node.Id),
                            menu
                        ).Padding(4);
                    },
                    getItemKey: i => rows[i].Node.Id,
                    itemHeight: 44,
                    @ref: list => rowList.Current = list).Height(320)
                    .AutomationName("Virtualized graph hierarchy")
            ) : VStack(),
            state.Mode == 1 ? VStack(4,
                TextBlock("SOURCE INVENTORY · observed types, not instances"),
                TextBlock(inventory is null ? "UNAVAILABLE: no source inventory" :
                    $"{inventory.Symbols.Count} imported symbols · {Math.Min(sources.Length, 4096)} shown"),
                VirtualList(
                    itemCount: Math.Min(sources.Length, 4096),
                    renderItem: i =>
                    {
                        StudioSourceInventorySymbol source = sources[i];
                        string id = source.Assembly + "|" + source.Symbol;
                        return Button(WorkbenchPreview.Text(source.Symbol, 76) + " · " + source.Kind,
                            () => { if (inventory!.Symbols.Count(s => s.Assembly == source.Assembly &&
                                s.Symbol == source.Symbol) == 1) Choose("source", id); })
                            .ToolTip(id).AutomationName("Inspect source inventory symbol " + id);
                    },
                    getItemKey: i => sources[i].Assembly + "|" + sources[i].Symbol,
                    itemHeight: 42).Height(360)
            ) : VStack(),
            state.Mode == 2 ? VStack(4,
                TextBlock("CAPTURED SOURCE · imported bytes only · no file open"),
                TextBlock($"{captures.Length} captured matches (max 4096)"),
                VirtualList(
                    itemCount: Math.Min(4096, captures.Length),
                    renderItem: i => Button(WorkbenchPreview.Text(captures[i].Path, 94),
                        () => Choose("captured", captures[i].Path))
                            .ToolTip(captures[i].Path).AutomationName("Inspect captured file " + captures[i].Path),
                    getItemKey: i => "captured:" + captures[i].Path, itemHeight: 40).Height(160),
                TextBlock("GENERATED SOURCE · producer reported · unqualified"),
                TextBlock($"{generated.Length} generated matches (max 4096)"),
                VirtualList(
                    itemCount: Math.Min(4096, generated.Length),
                    renderItem: i => Button(WorkbenchPreview.Text(generated[i].Path, 94),
                        () => Choose("generated", generated[i].Path))
                            .ToolTip(generated[i].Path).AutomationName("Inspect generated file " + generated[i].Path),
                    getItemKey: i => "generated:" + generated[i].Path, itemHeight: 40).Height(160)
            ) : VStack(),
            state.Mode == 3 ? VStack(4,
                TextBlock("ARTIFACT BROWSER · inspect only"),
                ComboBox(ArtifactKinds, state.ArtifactKind,
                    index => Update(s => s with { ArtifactKind = index }))
                    .Header("Artifact kind").AutomationName("Filter artifact kind"),
                ComboBox(Integrity, state.ArtifactIntegrity,
                    index => Update(s => s with { ArtifactIntegrity = index }))
                    .Header("Artifact digest status").AutomationName("Filter artifact integrity"),
                TextBlock($"{Props.Workspace.Artifacts.Count} imported · " +
                    (artifacts.Length > 4096 ? "more than 4096 matches (bounded)" :
                        artifacts.Length + " matches") + " · digest = byte integrity, NOT PROOF"),
                VirtualList(
                    itemCount: Math.Min(4096, artifacts.Length),
                    renderItem: i => Button(artifacts[i].Artifact.Kind + " · " +
                            WorkbenchPreview.Text(artifacts[i].Artifact.Id, 42) +
                            " · " + artifacts[i].ActualSize + " B · " +
                            (artifacts[i].HasDeclaredDigest
                                ? "SHA matched at import" : "SHA undeclared"),
                        () => { if (Props.Workspace.Artifacts.Count(a =>
                            a.Artifact.Id == artifacts[i].Artifact.Id) == 1)
                            Choose("artifact", artifacts[i].Artifact.Id); })
                            .ToolTip(artifacts[i].Artifact.RelativePath)
                            .AutomationName("Inspect artifact " + artifacts[i].Artifact.Id),
                    getItemKey: i => artifacts[i].Artifact.Id, itemHeight: 42).Height(340)
            ) : VStack(),
            HStack(4,
                Button("★ Favorite", () =>
                {
                    if (!isSelection) return;
                    string key = effective!.Kind + ":" + effective.Id;
                    HashSet<string> fav = new HashSet<string>(state.Favorites, StringComparer.Ordinal);
                    if (!fav.Add(key)) fav.Remove(key);
                    Update(s => s with { Favorites = fav });
                }).IsEnabled(isSelection),
                TextBlock("Favorites " + state.Favorites.Count + " · recent " + state.Recent.Count)),
            TextBlock("Recent · snapshot-local").FontSize(11),
            ForEach(state.Recent.Take(4), key =>
            {
                int boundary = key.IndexOf(':');
                string kind = boundary < 0 ? "" : key[..boundary];
                string id = boundary < 0 ? "" : key[(boundary + 1)..];
                return Button(WorkbenchPreview.Text(key, 90), () => Choose(kind, id))
                    .IsEnabled(Exists(kind, id))
                    .ToolTip(key).AutomationName("Recall recent exact object " + key)
                    .WithKey("recent:" + key);
            }),
            TextBlock("Favorites · snapshot-local").FontSize(11),
            ForEach(state.Favorites.OrderBy(k => k, StringComparer.Ordinal).Take(4), key =>
            {
                int boundary = key.IndexOf(':');
                string kind = boundary < 0 ? "" : key[..boundary];
                string id = boundary < 0 ? "" : key[(boundary + 1)..];
                return Button(WorkbenchPreview.Text(key, 90), () => Choose(kind, id))
                    .IsEnabled(Exists(kind, id))
                    .ToolTip(key).AutomationName("Open favorite exact object " + key)
                    .WithKey("favorite:" + key);
            })
        ).Padding(8);
    }
}

internal sealed record Ux03SourceExcerpt(long Revision, string NodeId, string Text);

internal sealed record Ux03InspectorProps(Ux03Projection Projection, StudioWorkspaceSession Workspace,
    long Revision, Ux03Selection? Selection, string? NavigationNodeId, Action<string> SelectNode);

internal sealed class Ux03Inspector : Component<Ux03InspectorProps>
{
    public override Element Render()
    {
        (Ux03Selection? pin, Action<Ux03Selection?>? setPin) = UseState<Ux03Selection?>(null);
        (Ux03Selection? compareA, Action<Ux03Selection?>? setCompareA) = UseState<Ux03Selection?>(null);
        (Ux03Selection? compareB, Action<Ux03Selection?>? setCompareB) = UseState<Ux03Selection?>(null);
        (bool diffOnly, Action<bool>? setDiffOnly) = UseState(false);
        (bool showJson, Action<bool>? setShowJson) = UseState(false);
        (bool showPreview, Action<bool>? setShowPreview) = UseState(false);
        (bool showFullPath, Action<bool>? setShowFullPath) = UseState(false);
        (Ux03SourceExcerpt? sourceExcerpt, Action<Ux03SourceExcerpt?>? setSourceExcerpt) = UseState<Ux03SourceExcerpt?>(null);
        // WorkbenchNavigation remains the single authority for graph-node selection.
        // Local selection is used only for source/artifact inventory kinds.
        Ux03Selection? incoming = Props.Selection is { Revision: var selRev } choice &&
            selRev == Props.Revision && choice.Kind != "node" ? choice :
            Props.NavigationNodeId is { } nav && Props.Projection.Contains(nav)
                ? new(Props.Revision, "node", nav) : null;
        Ux03Selection? current = pin is { Revision: var pinRev } && pinRev == Props.Revision
            ? pin : incoming;
        bool stalePin = pin is not null && pin.Revision != Props.Revision;
        StudioGraphNode? node = current?.Kind == "node" ? Props.Projection.Get(current.Id) : null;
        StudioSourceInventorySymbol? source = current?.Kind == "source"
            ? Props.Workspace.SourceInventory?.Symbols.Where(s => s.Assembly + "|" + s.Symbol == current.Id)
                .Take(2).Count() == 1
                ? Props.Workspace.SourceInventory.Symbols.First(s => s.Assembly + "|" + s.Symbol == current.Id) : null
            : null;
        StudioArtifactInspection? artifact = current?.Kind == "artifact"
            ? Props.Workspace.Artifacts.Where(a => a.Artifact.Id == current.Id).Take(2).Count() == 1
                ? Props.Workspace.Artifacts.First(a => a.Artifact.Id == current.Id) : null
            : null;
        StudioCapturedSourceFile[]? capturedMatches = current?.Kind == "captured"
            ? Props.Workspace.SourceInventory?.CapturedSourceFiles?.Where(f => f.Path == current.Id)
                .Take(2).ToArray() : null;
        StudioCapturedSourceFile? captured = capturedMatches?.Length == 1 ? capturedMatches[0] : null;
        StudioGeneratedSourceFile[]? generatedMatches = current?.Kind == "generated"
            ? Props.Workspace.SourceInventory?.GeneratedSourceFiles?.Where(f => f.Path == current.Id)
                .Take(2).ToArray() : null;
        StudioGeneratedSourceFile? generated = generatedMatches?.Length == 1 ? generatedMatches[0] : null;
        StudioImportedSourceMapping? mapping = node is not null ? Props.Projection.ExactSource(Props.Workspace, node.Id) : null;
        StudioRtlPreview? rtl = artifact is null ? null : Props.Workspace.RtlPreviews?
            .FirstOrDefault(p => p.ArtifactId == artifact.Artifact.Id);
        StudioMlirPreview? mlir = artifact is null ? null : Props.Workspace.MlirPreviews?
            .FirstOrDefault(p => p.ArtifactId == artifact.Artifact.Id);
        string? artifactPreview = rtl?.Text ?? mlir?.Text;
        string? artifactUnavailable = rtl?.UnavailableReason ?? mlir?.UnavailableReason;
        IReadOnlyList<StudioGraphEdge> edges = node is not null ? Props.Projection.StructuralEdges(node.Id) : Array.Empty<StudioGraphEdge>();
        StudioSourceLocation? origin = mapping?.Source;
        string? fullPath = artifact?.Artifact.RelativePath ?? captured?.Path ??
            generated?.Path ?? origin?.RelativePath;
        string originContext = origin is null ? "UNMAPPED / INCOMPLETE" :
            origin.Repository + " @ " + origin.Commit + " · " + origin.RelativePath +
            (origin.Line is null ? "" : ":" + origin.Line);
        StudioGraphNode? a = compareA?.Revision == Props.Revision ? Props.Projection.Get(compareA.Id) : null;
        StudioGraphNode? b = compareB?.Revision == Props.Revision ? Props.Projection.Get(compareB.Id) : null;
        IReadOnlyDictionary<string, string> aProperties = a?.Properties ?? new Dictionary<string, string>();
        IReadOnlyDictionary<string, string> bProperties = b?.Properties ?? new Dictionary<string, string>();
        string FieldValue(IReadOnlyDictionary<string, string> properties, string key) =>
            properties.TryGetValue(key, out string? value)
                ? "Imported: " + value : "Unavailable (not supplied)";
        string[] compareKeys = a is not null && b is not null
            ? aProperties.Keys.Concat(bProperties.Keys).Distinct(StringComparer.Ordinal)
                .OrderBy(k => k, StringComparer.Ordinal).Take(256).ToArray()
            : Array.Empty<string>();

        return ScrollView(VStack(8,
            TextBlock("CONTEXT INSPECTOR · UX03").Bold().FontSize(14),
            TextBlock("Accepted snapshot revision " + Props.Revision +
                " · " + Props.Workspace.Project.ProjectId).FontSize(11),
            stalePin ? TextBlock("STALE pinned object discarded from this revision; unpin before new Pin.")
                : TextBlock(pin is not null ? "PINNED to current snapshot" : "Following selection"),
            HStack(4,
                Button(pin is null ? "Pin" : "Unpin", () =>
                {
                    if (pin is null && current is not null) setPin(current);
                    else setPin(null);
                }).IsEnabled(pin is not null || current is not null),
                Button("Copy ID", () => Ux03Clipboard.Copy(current?.Id)).IsEnabled(current is not null),
                Button("Copy SHA", () => Ux03Clipboard.Copy(artifact?.ActualSha256 ??
                    captured?.Sha256 ?? generated?.Sha256))
                    .IsEnabled(artifact is not null || captured is not null || generated is not null)),
            current is null ? TextBlock("No valid selection in this accepted snapshot.") :
                TextBlock(current.Kind + " · " + WorkbenchPreview.Text(current.Id, 128))
                    .ToolTip(current.Id),
            // Data categories never synthesize values for unknown fields.
            Card(VStack(4,
                TextBlock("PROPERTIES · Identity / Type / Metadata").Bold(),
                TextBlock(node is null ? "Graph node: unavailable" :
                    "Name: " + node.DisplayName + " · " + node.Kind + " · ID: " + node.Id),
                node is null ? TextBlock("") : TextBlock("Width: " + (node.Width ?? "Unknown") +
                    " · ModuleId: " + (node.ModuleId ?? "Unknown")),
                node is { Kind: StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort }
                    ? TextBlock("PORTS · Imported direction: " + node.Kind +
                        " · width: " + (node.Width ?? "Unknown (not supplied)"))
                    : TextBlock("PORTS · Unavailable for this selected kind"),
                TextBlock("Imported fields are producer observations; formatting/counts are UI-derived."),
                source is null ? TextBlock("") : TextBlock("Source type: " + source.Kind +
                    " · members (reported): " + source.MemberCount + " · assembly: " + source.Assembly),
                artifact is null ? TextBlock("") : TextBlock("Artifact: " + artifact.Artifact.Kind +
                    " · bytes: " + artifact.ActualSize + " · SHA-256: " + artifact.ActualSha256 +
                    " · digest declared: " + artifact.HasDeclaredDigest + " (integrity, not proof)"),
                captured is null ? TextBlock("") : TextBlock("Captured · " + captured.Length +
                    " bytes · SHA-256 " + captured.Sha256),
                generated is null ? TextBlock("") : TextBlock("Generated · " + generated.Generator +
                    " · hint " + generated.HintName + " · bytes " + generated.Length +
                    " · SHA-256 " + generated.Sha256),
                node?.Properties is null ? TextBlock("Properties: Unknown / not supplied") :
                    VStack(2, ForEach(node.Properties.Take(32), kv =>
                        TextBlock(WorkbenchPreview.Text(kv.Key + ": " + kv.Value, 200) +
                            " · imported").ToolTip(kv.Value).WithKey(kv.Key))),
                Button(showJson ? "Hide JSON" : "Read-only JSON", () => setShowJson(!showJson))
                    .IsEnabled(node is not null),
                showJson && node is not null
                    ? TextBlock(Ux03Projection.JsonProperties(node))
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                        .AutomationName("Read-only bounded JSON properties")
                    : TextBlock("")
            )),
            Card(VStack(4,
                TextBlock("CONNECTIONS · structural observations").Bold(),
                TextBlock(node is null ? "Unknown: selection has no graph connectivity" :
                    $"{edges.Count} published structural edges (max 256); not verified-by-mapping"),
                ForEach(edges.Take(24), e => VStack(2,
                    TextBlock(e.Kind + " · " + e.FromId + " → " + e.ToId),
                    Button("Open related node", () =>
                    {
                        string other = e.FromId == node?.Id ? e.ToId : e.FromId;
                        if (Props.Projection.Contains(other)) Props.SelectNode(other);
                    }).IsEnabled(Props.Projection.Contains(e.FromId) && Props.Projection.Contains(e.ToId))
                        .AutomationName("Open structurally connected graph node")
                    ).WithKey(e.Id)),
                TextBlock("Cross-probe relations: unavailable without validated exact source mapping.")
            )),
            Card(VStack(4,
                TextBlock("SOURCE · exact identity only").Bold(),
                TextBlock(node is null ? "No graph source mapping in this selection." :
                    Props.Projection.MappingStatus(Props.Workspace, node.Id)),
                TextBlock(originContext).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                Button("Copy full source path", () => Ux03Clipboard.Copy(origin?.RelativePath))
                    .IsEnabled(origin is not null),
                Button("Copy full artifact / inventory path", () =>
                    Ux03Clipboard.Copy(artifact?.Artifact.RelativePath ?? captured?.Path ?? generated?.Path))
                    .IsEnabled(artifact is not null || captured is not null || generated is not null),
                Button("Copy source symbol", () => Ux03Clipboard.Copy(source?.Symbol))
                    .IsEnabled(source is not null),
                Button("Copy exact source symbol", () => Ux03Clipboard.Copy(origin?.Symbol))
                    .IsEnabled(origin?.Symbol is not null),
                Button(showFullPath ? "Collapse full path" : "Expand full path", () =>
                    setShowFullPath(!showFullPath)).IsEnabled(fullPath is not null),
                showFullPath && fullPath is not null
                    ? TextBlock(WorkbenchPreview.Text(fullPath, 4096))
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                        .AutomationName("Full imported path, read only")
                    : TextBlock(""),
                Button("Reveal canonical captured excerpt", () =>
                {
                    if (origin is null || node is null) return;
                    // Existing public helper checks captured path, digest, location and
                    // uniqueness. Execute only on explicit click, not during Render().
                    string? text = CapturedNodeSource.Excerpt(Props.Workspace, origin);
                    setSourceExcerpt(new(Props.Revision, node.Id,
                        text ?? "Captured excerpt unavailable or ambiguous. No file opened."));
                }).IsEnabled(mapping is not null)
                    .AutomationName("Reveal unique canonically mapped captured source excerpt"),
                sourceExcerpt is { } excerpt && node is not null &&
                    excerpt.Revision == Props.Revision && excerpt.NodeId == node.Id
                        ? TextBlock(WorkbenchPreview.Text(excerpt.Text, 4096))
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                            .AutomationName("Captured excerpt source identity")
                        : TextBlock(""),
                TextBlock(mapping is null
                    ? "Source reveal blocked: canonical origin not validated for this object."
                    : "Canonical producer origin association only · NOT VERIFIED. No external file launch."),
                Button(showPreview ? "Hide preview" : "Preview imported artifact", () => setShowPreview(!showPreview))
                    .IsEnabled(artifactPreview is not null),
                showPreview ? TextBlock(artifactPreview is null
                    ? (artifactUnavailable ?? "Preview unavailable or unsupported")
                    : WorkbenchPreview.Text(artifactPreview, 4096))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : TextBlock("")
            )),
            Card(VStack(4,
                TextBlock("EVIDENCE · provenance / authority").Bold(),
                TextBlock("Document trust: " + Props.Projection.Graph.Trust +
                    " · NOT a functional verification verdict"),
                TextBlock("Graph snapshot " + Props.Projection.Graph.SnapshotId +
                    " · graph SourceDigest: " + (Props.Projection.Graph.Provenance?.SourceDigest ?? "Unknown")),
                TextBlock("Source-map identity digest: " +
                    (mapping?.SourceIdentityDigest ?? "Unavailable · no canonical origin")),
                TextBlock("Source-map scope: " + Props.Workspace.Project.ProjectId +
                    " · validated canonical origin: " + (mapping is not null ? "yes (structural)" : "no")),
                TextBlock("Bridge snapshot SHA: " +
                    (Props.Workspace.BridgeProvenance?.SnapshotDigest ?? "Unknown")),
                TextBlock(artifact?.HasDeclaredDigest == true
                    ? "Artifact byte hash matched at import · integrity only"
                    : "No selected digest-matched artifact"),
                TextBlock("Raw observation explain: unavailable (no selected public API); NOT RUN"),
                TextBlock("Verification: NOT RUN / UNQUALIFIED unless independent evidence is explicitly supplied.")
            )),
            Card(VStack(4,
                TextBlock("LOCAL PROPERTY COMPARISON · UI ONLY").Bold(),
                HStack(4,
                    Button("Set A", () => { if (node is not null) setCompareA(current); })
                        .IsEnabled(node is not null),
                    Button("Set B", () => { if (node is not null) setCompareB(current); })
                        .IsEnabled(node is not null),
                    Button(diffOnly ? "Show all" : "Diff only", () => setDiffOnly(!diffOnly))
                        .IsEnabled(a is not null && b is not null)),
                TextBlock(a is null || b is null
                    ? "Select two unique graph nodes in the same snapshot to compare."
                    : "A: " + a.Id + " · B: " + b.Id),
                ForEach(compareKeys.Where(key => !diffOnly ||
                    aProperties.GetValueOrDefault(key) != bProperties.GetValueOrDefault(key))
                    .Take(48), key => TextBlock(
                        WorkbenchPreview.Text(key + " · A: " +
                            FieldValue(aProperties, key) +
                            " · B: " + FieldValue(bProperties, key), 180))
                        .WithKey(key))
            ))
        ).Padding(8));
    }
}
