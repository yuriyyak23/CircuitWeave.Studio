using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Source;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>
/// Accepted capture only. No live C# file reads, compiler, external process or
/// guessed SourceMap join. This is a source-document view, not hardware evidence.
/// </summary>
internal sealed class SourceWorkspacePage : Component<SourcePageProps>
{
    public override Element Render()
    {
        var (symbolSearch, setSymbolSearch) = UseState("");
        var (collapsed, setCollapsed) = UseState(new HashSet<string>(StringComparer.Ordinal));
        var (selectedKey, setSelectedKey) = UseState<string?>(null);
        var (selectedRevision, setSelectedRevision) = UseState(-1L);
        var (codeSearch, setCodeSearch) = UseState("");
        var (goToLine, setGoToLine) = UseState("");
        var (firstLine, setFirstLine) = UseState(1);
        var (fontSize, setFontSize) = UseState(13.0);

        // Memoized by the *accepted session instance* and revision, not a display name.
        var index = UseMemo(() => SourceWorkspaceIndex.Create(
            Props.Session?.SourceInventory, Props.Session?.CapturedSourceTexts),
            [Props.Session, Props.Revision]);

        if (Props.Session is null)
            return VStack(10,
                TextBlock("C# Sources").Bold().FontSize(20),
                WorkspaceChrome.Empty("No project", "Select a published studio.project.json; no source is read from a live workspace."),
                Button("Open publication…", Props.OpenPublication)
                    .AutomationName("Open a validated Studio publication")).Padding(16);

        if (Props.Session.SourceInventory is null)
            return VStack(10,
                TextBlock("C# Sources").Bold().FontSize(20),
                WorkspaceChrome.Empty("No source inventory",
                    "This accepted publication contains no supported SourceInventory. Captured code cannot be inferred."),
                HStack(8,
                    Button("Open publication…", Props.OpenPublication),
                    Button("Details", () => Props.ShowSourceDetails(null))
                )).Padding(16);

        var matching = UseMemo(() => index.Find(symbolSearch),
            new object[] { index, symbolSearch });
        var tree = UseMemo(() => index.VisibleTree(symbolSearch, collapsed),
            new object[] { index, symbolSearch, collapsed });
        SourceOutlineEntry? selected = selectedRevision == Props.Revision
            ? index.Entries.FirstOrDefault(e => e.Key == selectedKey)
            : null;
        selected ??= index.Entries.FirstOrDefault(e =>
            e.IsMember && e.TextState == SourceTextState.Available) ??
            index.Entries.FirstOrDefault(e => e.TextState == SourceTextState.Available) ??
            index.Entries.FirstOrDefault();

        SourceDocumentModel? document = selected is null ? null : index.OpenText(selected);
        int start = document is null ? 1 : document.ClampLine(
            selectedRevision == Props.Revision && selectedKey == selected.Key
                ? firstLine : selected.Line ?? 1);
        var preview = document?.Window(start) ?? [];
        SourceWorkspaceSelection? selection = selected is null ? null
            : SourceWorkspaceSelection.Capture(Props.Session, Props.Revision, selected);
        string jumpBlock = SourceHwirJump.BlockReason(Props.Session, selection, Props.Revision, Props.Stale);

        void Select(SourceOutlineEntry entry)
        {
            setSelectedKey(entry.Key);
            setSelectedRevision(Props.Revision);
            setFirstLine(entry.Line ?? 1);
            setCodeSearch("");
            setGoToLine("");
            Props.ShowSourceDetails(SourceWorkspaceSelection.Capture(Props.Session, Props.Revision, entry));
        }

        void Toggle(string key)
        {
            var next = new HashSet<string>(collapsed, StringComparer.Ordinal);
            if (!next.Add(key)) next.Remove(key);
            setCollapsed(next);
        }

        Element outline = VStack(7,
            TextBlock("ASSEMBLY / NAMESPACE / TYPE / MEMBER")
                .FontSize(11).Bold().Padding(6),
            TextBox(symbolSearch, setSymbolSearch,
                placeholderText: "Search ID, assembly, type or file")
                .AutomationName("Search published source symbols and files"),
            TextBlock($"{matching.Count} symbols · {tree.Count} tree rows" +
                (index.Truncated ? " · projection limit reached" : ""))
                .FontSize(11).Opacity(0.7),
            VirtualList(
                itemCount: tree.Count,
                renderItem: i =>
                {
                    var node = tree[i];
                    var entry = node.Entry;
                    string status = entry?.TextState switch
                    {
                        SourceTextState.Available => " · Text",
                        SourceTextState.NoText => " · NoText",
                        SourceTextState.Unsupported => " · Unsupported",
                        SourceTextState.InventoryOnly => " · InventoryOnly",
                        _ => ""
                    };
                    int depth = node.Level switch
                    {
                        SourceTreeLevel.Assembly => 0,
                        SourceTreeLevel.Namespace => 1,
                        SourceTreeLevel.Type => 2,
                        _ => 3
                    };
                    return HStack(3,
                        TextBlock("").Width(depth * 10),
                        node.HasChildren
                            ? Button(collapsed.Contains(node.Key) && symbolSearch.Length == 0
                                ? "▸" : "▾", () => Toggle(node.Key))
                                .Width(30).AutomationName("Expand or collapse " +
                                    UiSafetyPolicy.Preview(node.Label, 110))
                            : TextBlock("·").Width(30).Opacity(0.4),
                        Button(UiSafetyPolicy.Preview(node.Label, 48) + status,
                            () =>
                            {
                                if (entry is not null) Select(entry);
                                else Toggle(node.Key);
                            }).AutomationName("Select " + node.Level + " " +
                                UiSafetyPolicy.Preview(node.Label, 130))
                    ).WithKey(node.Key);
                },
                getItemKey: i => tree[i].Key,
                itemHeight: 39).Height(510)
                .AutomationName("Virtualized published C# source hierarchy")
        ).Padding(8);

        Element code = Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Auto, GridSize.Auto, GridSize.Star(), GridSize.Auto],
            HStack(10,
                TextBlock(selected is null ? "C# Sources" :
                    UiSafetyPolicy.Preview(
                        selected.File is null ? selected.Label : Path.GetFileName(selected.File), 75))
                    .Bold().FontSize(17),
                TextBlock(Props.Stale ? "Stale" : document is null ? "Inventory only" :
                    "Captured · read-only").FontSize(11).Opacity(0.7)
            ).Padding(6).Grid(row: 0, column: 0),
            HStack(8,
                TextBox(codeSearch, setCodeSearch, placeholderText: "Find in captured text")
                    .Width(210).AutomationName("Find literal text in source preview"),
                Button("Next", () =>
                {
                    if (document is null) return;
                    var found = document.FindFirst(codeSearch, start + 1) ??
                        document.FindFirst(codeSearch);
                    if (found is not null)
                    {
                        setSelectedKey(selected!.Key);
                        setSelectedRevision(Props.Revision);
                        setFirstLine(found.Value);
                    }
                }).IsEnabled(document is not null),
                TextBox(goToLine, setGoToLine, placeholderText: "Line")
                    .Width(75).AutomationName("Source line number"),
                Button("Go", () =>
                {
                    if (document is null || !int.TryParse(goToLine, out int line)) return;
                    setSelectedKey(selected!.Key);
                    setSelectedRevision(Props.Revision);
                    setFirstLine(document.ClampLine(line));
                }).IsEnabled(document is not null),
                Button("A−", () => setFontSize(Math.Max(10, fontSize - 1))),
                Button("A+", () => setFontSize(Math.Min(22, fontSize + 1)))
            ).Padding(5).Grid(row: 1, column: 0),
            HStack(8,
                Button("Details", () => Props.ShowSourceDetails(selection))
                    .IsEnabled(selection is not null)
                    .AutomationName("Inspect selected exact source identity"),
                Button("Open HWIR", () => { }).IsEnabled(false)
                    .ToolTip(jumpBlock).AutomationName("HWIR cross probe unavailable"),
                TextBlock(document is null ? "No captured text for selected source" :
                    $"Lines {start}–{Math.Min(start + preview.Count - 1, document.Lines.Count)} / " +
                    document.Lines.Count + (document.Truncated ? " · bounded preview" : ""))
                    .FontSize(11).Opacity(0.7)
            ).Padding(5).Grid(row: 2, column: 0),
            document is not null
                ? Border(VirtualList(
                    itemCount: preview.Count,
                    renderItem: i =>
                    {
                        var line = preview[i];
                        return HStack(8,
                            TextBlock(line.Number.ToString().PadLeft(5))
                                .FontFamily("Cascadia Mono").FontSize(fontSize).Opacity(0.55)
                                .Width(63),
                            TextBlock(UiSafetyPolicy.Preview(line.Text.Replace("\t", "    "), 900))
                                .FontFamily("Cascadia Mono").FontSize(fontSize)
                                .IsTextSelectionEnabled()
                                .AutomationName("Captured code line " + line.Number)
                        ).Padding(2);
                    },
                    getItemKey: i => preview[i].Number.ToString(),
                    itemHeight: Math.Max(27, fontSize + 13)
                ).Height(460).AutomationName("Read-only captured C# code with line numbers"))
                    .Background(Theme.CardBackground).Grid(row: 3, column: 0)
                : WorkspaceChrome.Empty(selected is null ? "No source entries" :
                    selected.TextState.ToString(),
                    selected is null ? "The accepted inventory contains no symbol entries." :
                    "Only source metadata is published or decoded text is unavailable; no live source fallback.")
                    .Grid(row: 3, column: 0),
            HStack(10,
                Button("Previous lines", () =>
                {
                    setSelectedKey(selected!.Key);
                    setSelectedRevision(Props.Revision);
                    setFirstLine(Math.Max(1, start - SourceDocumentModel.PageLines));
                }).IsEnabled(document is not null && start > 1),
                Button("Next lines", () =>
                {
                    setSelectedKey(selected!.Key);
                    setSelectedRevision(Props.Revision);
                    setFirstLine(document!.ClampLine(start + SourceDocumentModel.PageLines));
                }).IsEnabled(document is not null && start + SourceDocumentModel.PageLines < (document?.Lines.Count ?? 0)),
                TextBlock("HWIR mapping: " + UiSafetyPolicy.Preview(jumpBlock, 135))
                    .FontSize(10).Opacity(0.65)
            ).Padding(5).Grid(row: 4, column: 0)
        ).Padding(8);

        return Grid(
            columns: [GridSize.Px(280), GridSize.Star()],
            rows: [GridSize.Star()],
            Border(outline).Background(Theme.CardBackground).Grid(row: 0, column: 0),
            code.Grid(row: 0, column: 1)
        ).VAlign(VerticalAlignment.Stretch);
    }
}
