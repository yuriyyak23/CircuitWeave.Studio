using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record SourceProjectionIdentity(StudioWorkspaceSession? Session,
    long Revision, string Identity);
internal sealed record SourceTreeOptions(string Query, IReadOnlySet<string> Collapsed,
    bool GroupFiles);

/// <summary>
/// Native, read-only C# source editor. All text comes exclusively from accepted
/// StudioWorkspaceSession.CapturedSourceTexts, never a live path or compiler.
/// </summary>
internal sealed class SourceWorkspacePage : Component<SourcePageProps>
{
    private const int MaxLocalInputs = 32;
    private static readonly IReadOnlySet<string> EmptyCollapsed =
        new HashSet<string>(StringComparer.Ordinal);
    private readonly SyntaxThemeObserver _syntaxTheme = new();
    private bool _pickingInput;
    private long _inputGeneration;
    private sealed record OutlineDrag(UIElement Handle, uint PointerId, double Origin, double Width);
    private OutlineDrag? _outlineDrag;

    public override Element Render()
    {
        string T(string value) => SourceUiStrings.Translate(value, Props.Language);
        // The stage TabView currently unmounts inactive pages. All user navigation
        // stays in the shell and is keyed by the ACCEPTED project/revision.
        SourceEditorUiState editor = Props.EditorState.IsCurrent(
            Props.Session?.Project.ProjectId, Props.Revision)
            ? Props.EditorState
            : SourceEditorUiState.Initial(Props.Session?.Project.ProjectId, Props.Revision);
        string symbolSearch = editor.SymbolQuery;
        IReadOnlySet<string> collapsed = editor.Collapsed ?? EmptyCollapsed;
        string? selectedKey = editor.SelectedKey;
        string codeSearch = editor.CodeQuery;
        string goToLine = editor.GoToText;
        int firstLine = editor.FirstLine;
        int activeLine = editor.ActiveLine;
        int activeColumn = editor.ActiveColumn;
        double fontSize = editor.FontSize;
        bool groupFiles = editor.GroupFiles;
        bool blockingOnly = editor.BlockingOnly;
        bool compareOpen = editor.CompareOpen;
        bool hitsOpen = editor.HitsOpen;
        string notice = editor.Notice;

        // Saving also snapshots independent cursor/search context for the active
        // typed file tab; a stage TabView remount cannot mix two source files.
        void Save(SourceEditorUiState next) =>
            Props.SaveEditorState(next.RememberActiveDocument());
        void setSymbolSearch(string value) => Save(editor with { SymbolQuery = value });
        void setGoToLine(string value) => Save(editor with { GoToText = value });
        void setFontSize(double value) => Save(editor with { FontSize = value });
        void setGroupFiles(bool value) => Save(editor with { GroupFiles = value });
        void setBlockingOnly(bool value) => Save(editor with { BlockingOnly = value });
        void setCompareOpen(bool value) => Save(editor with { CompareOpen = value });
        void setHitsOpen(bool value) => Save(editor with { HitsOpen = value });
        void setNotice(string value) => Save(editor with { Notice = T(value) });
        ElementRef<TextBox> searchRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TextBox>();
        ElementRef<TextBox> outlineRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TextBox>();
        (bool actionsOpen, Action<bool>? setActionsOpen) = UseState(false);
        (bool showProjects, Action<bool>? setShowProjects) = UseState(false);
        (bool compactOutlineSelected, Action<bool>? setCompactOutlineSelected) = UseState(false);
        (double viewportWidth, Action<double>? setViewportWidth) = UseState(1000d);
        bool compactViewport = SourceWorkspaceLayoutProjection.IsCompact(viewportWidth);
        double outlineWidth = SourceWorkspaceLayoutProjection.ClampOutlineWidth(
            editor.OutlineWidthDip, viewportWidth);
        double outlineMaximum = SourceWorkspaceLayoutProjection.OutlineMaximumWidthDip(viewportWidth);
        void SetOutlineWidth(double desired)
        {
            SourceEditorUiState current = Props.EditorState;
            if (!current.IsCurrent(Props.Session?.Project.ProjectId, Props.Revision))
                current = editor;
            if (SourceWorkspaceLayoutProjection.TryResizePreference(
                current.OutlineWidthDip, desired, viewportWidth, out double width))
                Props.SaveEditorState(current with { OutlineWidthDip = width });
        }
        (string? projectNotice, Action<string>? setProjectNoticeState) = UseState("");
        void setProjectNotice(string value) => setProjectNoticeState(T(value));
        (string? projectQuery, Action<string>? setProjectQuery) = UseState("");
        (ElementTheme? theme, Action<ElementTheme?>? setTheme) = UseState<ElementTheme?>(null);
        ((SourceDocumentModel? Document, CSharpSyntaxColors? Colors) syntax, Action<(SourceDocumentModel? Document, CSharpSyntaxColors? Colors)>? setSyntax) = UseState<(SourceDocumentModel? Document, CSharpSyntaxColors? Colors)>((null, null));
        ((SourceSymbolFacts? Facts, string Query, int Page) dependencyBrowse, Action<(SourceSymbolFacts? Facts, string Query, int Page)>? setDependencyBrowse) =
            UseState<(SourceSymbolFacts? Facts, string Query, int Page)>((null, "", 0));

        SourceWorkspaceIndex index = UseMemo(() =>
            SourceWorkspaceIndex.ForAcceptedSession(Props.Session),
            Props.Session, Props.Revision);
        IReadOnlyList<SourceAdmissionRow> admissionRows = UseMemo(() =>
            SourceAdmissionProjection.BuildForSession(Props.Session, Props.Stale),
            Props.Session, Props.Revision, Props.Stale);
        // Tab trust depends on accepted identity + member anchor, not on every
        // keystroke changing a per-file cursor. Avoid repeated 25k-symbol scans.
        string tabIdentitySignature = string.Concat(editor.Documents.Select(d =>
            d.Key.Length + ":" + d.Key +
            d.SelectedEntryKey.Length + ":" + d.SelectedEntryKey));
        SourceProjectionIdentity tabIdentity = UseMemo(
            () => new SourceProjectionIdentity(Props.Session, Props.Revision, tabIdentitySignature),
            Props.Session, Props.Revision, tabIdentitySignature);
        IReadOnlyDictionary<string, bool> tabValid = UseMemo(() =>
        {
            Dictionary<string, bool> states = new(StringComparer.Ordinal);
            foreach (IGrouping<string, SourceOpenDocument> group in editor.Documents
                .GroupBy(d => d.Key, StringComparer.Ordinal))
            {
                SourceOpenDocument[] candidates = group.Take(2).ToArray();
                states[group.Key] = candidates.Length == 1 &&
                    candidates[0].IsCurrent(Props.Session, Props.Revision, index);
            }
            return states;
        }, tabIdentity, index);

        Element ProducerAction() => Button(T("Capture C# project…"), () => Props.OpenProducer?.Invoke())
            .IsEnabled(Props.OpenProducer is not null);
        if (Props.Session is null)
            return VStack(10,
                ProducerAction(),
                TextBlock(T("C# Sources")).Bold().FontSize(19),
                WorkspaceChrome.Empty(T("No accepted project"),
                    T("Open a producer-published studio.project.json. No local C# file is scanned.")),
                Button(T("Open publication…"), Props.OpenPublication)
                    .AutomationName(T("Open a validated Studio publication"))).Padding(16);

        IReadOnlyList<SourceOutlineEntry> matches = UseMemo(() => index.Find(symbolSearch, blockingOnly),
            index, symbolSearch, blockingOnly);
        SourceTreeOptions treeOptions = UseMemo(
            () => new SourceTreeOptions(symbolSearch, collapsed, groupFiles),
            symbolSearch, collapsed, groupFiles);
        IReadOnlyList<SourceTreeRow> tree = UseMemo(() => index.VisibleTree(treeOptions.Query,
            treeOptions.Collapsed, treeOptions.GroupFiles, blockingOnly),
            index, treeOptions, blockingOnly);
        SourceOutlineEntry? selected = index.FindUniqueByKey(selectedKey);
        selected ??= index.Entries.FirstOrDefault(e => e.IsMember &&
            e.TextState == SourceTextState.Available && !index.IsAmbiguous(e)) ??
            index.Entries.FirstOrDefault(e => e.TextState == SourceTextState.Available &&
                !index.IsAmbiguous(e)) ?? index.Entries.FirstOrDefault();

        SourceDocumentIdentity? identity = UseMemo(() => SourceDocumentIdentity.Capture(
            Props.Session, Props.Revision, selected),
            Props.Session, Props.Revision, selected?.Key ?? "");
        // Never display captured text without BOTH inspected source containers and a
        // unique exact typed identity, even when a forged dictionary contains text.
        SourceDocumentModel? document = UseMemo(() => identity is null || selected is null
            ? null : index.OpenText(selected),
            index, identity);
        UseEffect(() =>
        {
            if (document is null) return static () => { };
            CancellationTokenSource cancellation = new CancellationTokenSource();
            CancellationToken token = cancellation.Token;
            _ = Task.Run(() =>
            {
                try
                {
                    CSharpSyntaxColors colors = CSharpSyntaxColors.Create(document, token);
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (!token.IsCancellationRequested) setSyntax((document, colors));
                    });
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            }, token);
            return () => { cancellation.Cancel(); cancellation.Dispose(); };
        }, document);
        CSharpSyntaxColors? colors = ReferenceEquals(document, syntax.Document) ? syntax.Colors : null;
        int start = document is null ? 1 : document.ClampLine(
            selectedKey == selected?.Key ? firstLine : selected?.Line ?? 1);
        IReadOnlyList<SourceCodeLine> visible = document?.VisibleWindow(start) ?? [];
        IReadOnlyList<SourceSearchHit> hits = UseMemo(() => document?.Search(codeSearch) ?? [],
            document, codeSearch);
        SourceWorkspaceSelection? selection = selected is null ? null :
            SourceWorkspaceSelection.Capture(Props.Session, Props.Revision, selected);
        StudioCSharpHlsRoot? endpoint = UseMemo(() => SourceHwirJump.ExactEndpoint(Props.Session, selection, Props.Revision, Props.Stale),
            Props.Session, selected?.Key ?? string.Empty, Props.Revision, Props.Stale);
        string block = SourceHwirJump.BlockReason(Props.Session, selection,
            Props.Revision, Props.Stale);

        SourceProjectionIdentity factsIdentity = UseMemo(
            () => new SourceProjectionIdentity(Props.Session, Props.Revision, selected?.Key ?? ""),
            Props.Session, Props.Revision, selected?.Key ?? "");
        SourceSymbolFacts facts = UseMemo(() => SourceSymbolFacts.Capture(
            factsIdentity.Session, factsIdentity.Revision, selected, Props.Stale),
            factsIdentity, Props.Stale);
        bool sameFacts = ReferenceEquals(facts, dependencyBrowse.Facts);
        string dependencyQuery = sameFacts ? dependencyBrowse.Query : "";
        int dependencyPage = sameFacts ? dependencyBrowse.Page : 0;
        IReadOnlyList<StudioObservedDependency> matchingDependencies = UseMemo(
            () => facts.FilterDependencies(dependencyQuery), facts, dependencyQuery);
        int dependencyPages = (matchingDependencies.Count + SourceSymbolFacts.DependenciesPerPage - 1) /
            SourceSymbolFacts.DependenciesPerPage;
        SourceComparisonPin? currentPin = SourceComparisonPin.Capture(identity, document);
        SourceComparisonResult? difference = UseMemo(() => compareOpen
            ? SourceComparisonResult.Compare(Props.Pinned, currentPin) : null,
            compareOpen, Props.Pinned, currentPin);

        void GoTo(int line, int column = 0, bool hideHits = false)
        {
            if (document is null) return;
            if (line < 1 || line > document.Lines.Count)
            {
                setNotice("Line is outside the bounded accepted text projection.");
                return;
            }
            Save(editor.GoTo(line, column) with
            {
                HitsOpen = hideHits ? false : editor.HitsOpen,
                Notice = "Decoded captured-source coordinate " + line + ":" +
                    Math.Max(1, column) + " · local view only."
            });
        }

        StudioWorkspaceSession selectionSession = Props.Session;
        long selectionRevision = Props.Revision;
        void Select(SourceOutlineEntry entry)
        {
            if (!ReferenceEquals(selectionSession, Props.Session) ||
                selectionRevision != Props.Revision)
                return;
            if (Props.Stale)
            {
                setNotice("Stale publication: revalidate before a new file selection.");
                return;
            }
            if (index.IsAmbiguous(entry))
            {
                setNotice("Duplicate exact symbol/location identity. Selection blocked.");
                return;
            }

            SourceDocumentIdentity? openedIdentity = SourceDocumentIdentity.Capture(
                Props.Session, Props.Revision, entry);
            SourceEditorUiState next = openedIdentity is null
                ? editor.Select(entry) with
                {
                    Notice = "Selected published metadata only · exact captured text unavailable."
                }
                : editor.OpenDocument(openedIdentity, entry);
            Save(next);
            string? requestedDocumentKey = openedIdentity is null
                ? null : SourceOpenDocument.KeyFor(openedIdentity);
            if (requestedDocumentKey is not null &&
                (next.ActiveDocumentKey != requestedDocumentKey || next.SelectedKey != entry.Key))
                return; // Exact file/member open refused; preserve old inspector and outline.
            Props.ShowSourceDetails(SourceWorkspaceSelection.Capture(
                selectionSession, selectionRevision, entry));
            if (SourceWorkspaceLayoutProjection.ShouldRevealEditorAfterOpen(viewportWidth,
                requestedDocumentKey, next.ActiveDocumentKey, entry.Key, next.SelectedKey))
                setCompactOutlineSelected(false);
        }

        void ActivateTab(SourceOpenDocument tab)
        {
            if (Props.Stale || !tabValid.TryGetValue(tab.Key, out bool admitted) || !admitted)
            {
                setNotice("Source tab blocked: stale or ambiguous published identity.");
                return;
            }
            SourceEditorUiState next = editor.ActivateDocument(tab.Key);
            Save(next);
            SourceOutlineEntry? entry = index.FindUniqueByKey(next.SelectedKey);
            if (entry is not null && !index.IsAmbiguous(entry))
                Props.ShowSourceDetails(SourceWorkspaceSelection.Capture(
                    Props.Session, Props.Revision, entry));
        }

        void CloseTab(SourceOpenDocument tab)
        {
            SourceEditorUiState next = editor.CloseDocument(tab.Key);
            Save(next);
            // Inspector must not keep facts for a file whose active tab just closed.
            if (editor.ActiveDocumentKey == tab.Key)
            {
                SourceOutlineEntry? replacement = index.FindUniqueByKey(next.SelectedKey);
                Props.ShowSourceDetails(replacement is null ? null :
                    SourceWorkspaceSelection.Capture(Props.Session, Props.Revision, replacement));
            }
        }

        void Toggle(string key)
        {
            HashSet<string> next = new HashSet<string>(collapsed, StringComparer.Ordinal);
            if (!next.Add(key)) next.Remove(key);
            Save(editor with { Collapsed = next });
        }

        void Find(bool backward)
        {
            if (document is null || string.IsNullOrEmpty(codeSearch)) return;
            SourceSearchHit? result = document.Navigate(codeSearch,
                selectedKey == selected?.Key ? activeLine : start,
                selectedKey == selected?.Key ? activeColumn : 0, backward);
            if (result is null) { setNotice("No match in displayed captured prefixes."); return; }
            GoTo(result.Line, result.Column);
        }

        void CopyVisible()
        {
            if (document is null || Props.Stale)
            {
                setNotice("Copy blocked: no current read-only source document.");
                return;
            }
            int end = Math.Min(start + visible.Count - 1, document.Lines.Count);
            if (!document.TryCopyDisplayed(start, end, out string? text, out string? reason))
            { setNotice("Copy blocked: " + reason); return; }
            try
            {
                DataPackage package = new DataPackage();
                package.SetText(text);
                Clipboard.SetContent(package);
                setNotice(reason);
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                InvalidOperationException or UnauthorizedAccessException)
            { setNotice("Clipboard unavailable: " + ex.GetType().Name); }
        }

        void CopyFacts()
        {
            if (!facts.CanCopy || Props.Stale) return;
            try
            {
                DataPackage package = new DataPackage();
                package.SetText(facts.CopyText());
                Clipboard.SetContent(package);
                setNotice("Copied exact accepted source-only observations · not Roslyn admission/evidence.");
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                InvalidOperationException or UnauthorizedAccessException)
            {
                setNotice("Clipboard unavailable: " + ex.GetType().Name);
            }
        }

        void OnKey(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
            bool shift = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Shift) & CoreVirtualKeyStates.Down) != 0;
            if (ctrl && shift && args.Key == VirtualKey.O)
            {
                if (editor.OutlineVisible)
                    outlineRef.Current?.Focus(FocusState.Programmatic);
                else Save(editor with { OutlineVisible = true });
                args.Handled = true;
                return;
            }
            if (ctrl && (args.Key is VirtualKey.PageDown or VirtualKey.PageUp))
            {
                SourceEditorUiState next = editor.CycleDocument(args.Key == VirtualKey.PageUp);
                SourceOpenDocument? target = next.Documents.FirstOrDefault(
                    d => d.Key == next.ActiveDocumentKey);
                if (target is not null) ActivateTab(target);
                args.Handled = true;
                return;
            }
            if (ctrl && args.Key == VirtualKey.F)
            {
                searchRef.Current?.Focus(FocusState.Programmatic);
                args.Handled = true;
            }
            else if (args.Key == VirtualKey.F3)
            {
                Find(shift);
                args.Handled = true;
            }
            else if (args.OriginalSource is not Microsoft.UI.Xaml.Controls.TextBox &&
                (args.Key is VirtualKey.Up or VirtualKey.Down) && document is not null)
            {
                GoTo(Math.Clamp(activeLine + (args.Key == VirtualKey.Up ? -1 : 1),
                    1, document.Lines.Count));
                args.Handled = true;
            }
        }

        async Task AddCSharpInputAsync()
        {
            if (_pickingInput || Props.Stale || editor.LocalCSharpInputs.Count >= MaxLocalInputs)
                return;
            StudioWorkspaceSession session = Props.Session;
            long revision = Props.Revision;
            long generation = _inputGeneration;
            _pickingInput = true;
            bool IsCurrent() => generation == _inputGeneration && !Props.Stale &&
                ReferenceEquals(session, Props.Session) && revision == Props.Revision;
            try
            {
                string? path = await ProjectPicker.PickCSharpInputAsync();
                if (path is null || !IsCurrent()) return;
                SourceEditorUiState current = Props.EditorState;
                if (current.LocalCSharpInputs.Contains(path, StringComparer.OrdinalIgnoreCase))
                    setProjectNotice("This file is already listed.");
                else if (current.LocalCSharpInputs.Count < MaxLocalInputs)
                {
                    Save(current with { LocalCSharpInputs = current.LocalCSharpInputs.Append(path).ToArray() });
                    setProjectNotice("");
                }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or
                InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                if (IsCurrent()) setProjectNotice("Could not add the selected C# input.");
            }
            finally { _pickingInput = false; }
        }

        Element projects = ScrollView(VStack(6,
            TextBlock(T("Published root project")).Bold(),
            TextBlock(UiSafetyPolicy.Preview(Props.Session.SourceInventory?.Project ?? "Unavailable", 220))
                .TextWrapping(TextWrapping.Wrap),
            Border(ScrollView(VStack(3,
                TextBlock(Props.Session.SourceInventory?.IsLocalDraft == true
                    ? "Локальный черновик · MSBuild и компилятор не запускались; зависимости могут быть неполными"
                    : T("Source admission · producer-reported, unqualified")).Bold().TextWrapping(TextWrapping.Wrap),
                ForEach(admissionRows, row => TextBlock(T(row.Label) + ": " +
                    UiSafetyPolicy.Preview(row.Value, 180))
                    .TextWrapping(TextWrapping.Wrap)
                    .IsTextSelectionEnabled()
                    .WithKey(row.Label))
            ).Padding(6))).Background(Theme.CardBackground)
                .AutomationName(T("Bounded source admission and producer stage summary")),
            HStack(8,
                TextBlock(T("Solution Explorer")).Bold().VAlign(VerticalAlignment.Center),
                Button("+", () => _ = AddCSharpInputAsync())
                    .IsEnabled(!Props.Stale && editor.LocalCSharpInputs.Count < MaxLocalInputs)
                    .AutomationName(T("Add solution or project"))
                    .ToolTip(T("Add solution or project (.sln, .slnx, .csproj)"))),
            TextBlock(editor.LocalCSharpInputs.Count == 0
                ? T("Choose a .sln, .slnx or .csproj file.")
                : editor.LocalCSharpInputs.Count + " " + T("added · current snapshot only"))
                .TextWrapping(TextWrapping.Wrap),
            TextBlock(projectNotice).TextWrapping(TextWrapping.Wrap),
            editor.LocalCSharpInputs.Count > 0 ? Grid(
                columns: [GridSize.Star(), GridSize.Auto], rows: [GridSize.Auto],
                TextBox(projectQuery, value => setProjectQuery(value[..Math.Min(value.Length, 128)]),
                    placeholderText: T("Find project or file"))
                    .AutomationName(T("Search C# solution trees")).Grid(row: 0, column: 0),
                Button("×", () => setProjectQuery(""))
                    .IsEnabled(projectQuery.Length > 0)
                    .AutomationName(T("Clear solution search")).ToolTip(T("Clear search"))
                    .Grid(row: 0, column: 1)) : Empty(),
            ForEach(editor.LocalCSharpInputs, path =>
                Component<SolutionTree, SolutionTreeProps>(new(path, projectQuery.Trim(), () =>
                {
                    if (Props.Stale) return;
                    Save(editor with { LocalCSharpInputs = editor.LocalCSharpInputs
                        .Where(p => p != path).ToArray() });
                    setProjectNotice("");
                }, Props.Language)).WithKey(path))
        ).Padding(4)).Grid(row: 1, column: 0, rowSpan: 3);

        Element outline = Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Auto, GridSize.Auto, GridSize.Star()],
            VStack(3,
                HStack(6,
                    Button(T("Symbols"), () => setShowProjects(false)).IsEnabled(showProjects),
                    Button(T("Projects"), () => setShowProjects(true)).IsEnabled(!showProjects)),
                compactViewport ? Empty() : HStack(6,
                    TextBlock(T("Explorer width")).VAlign(VerticalAlignment.Center),
                    Button("−", () => SetOutlineWidth(outlineWidth - 32))
                        .IsEnabled(outlineWidth > SourceWorkspaceLayoutProjection.MinOutlineWidthDip)
                        .AutomationName(T("Decrease source explorer width"))
                        .ToolTip(T("Decrease source explorer width")),
                    Button("+", () => SetOutlineWidth(outlineWidth + 32))
                        .IsEnabled(outlineWidth < outlineMaximum)
                        .AutomationName(T("Increase source explorer width"))
                        .ToolTip(T("Increase source explorer width"))))
                .Padding(4).Grid(row: 0, column: 0),
            showProjects ? projects : Grid(
                columns: [GridSize.Star(), GridSize.Auto], rows: [GridSize.Auto],
                TextBox(symbolSearch, value =>
                    setSymbolSearch(value.Length > 256 ? value[..256] : value),
                    placeholderText: T("Find symbol or file")).Ref(outlineRef)
                    .AutomationName(T("Search exact C# symbol IDs, assemblies and files"))
                    .Grid(row: 0, column: 0),
                Button("×", () => setSymbolSearch(""))
                    .IsEnabled(symbolSearch.Length > 0)
                    .AutomationName(T("Clear symbol search"))
                    .ToolTip(T("Clear search"))
                    .Grid(row: 0, column: 1)).Grid(row: 1, column: 0),
            showProjects ? Empty() : VStack(4,
                HStack(7,
                    Button(T(groupFiles ? "By type" : "Group by file"),
                        () => setGroupFiles(!groupFiles))
                        .AutomationName(T("Toggle file grouping of published source symbols")),
                    Button(T(blockingOnly ? "Show all" : "Blocking only"),
                        () => setBlockingOnly(!blockingOnly))
                        .AutomationName(T("Filter source entries by published blocking reasons"))),
                HStack(7,
                    Button(T("Expand all"), () => Save(editor with
                    {
                        Collapsed = new HashSet<string>(StringComparer.Ordinal)
                    })).IsEnabled(collapsed.Count > 0 && symbolSearch.Length == 0)
                        .AutomationName(T("Expand all source groups")),
                    Button(T("Collapse roots"), () => Save(editor with
                    {
                        Collapsed = tree.Where(row => row.Level == SourceTreeLevel.Assembly && row.HasChildren)
                            .Select(row => row.Key).ToHashSet(StringComparer.Ordinal)
                    })).IsEnabled(tree.Any(row => row.Level == SourceTreeLevel.Assembly && row.HasChildren)
                        && symbolSearch.Length == 0)
                        .AutomationName(T("Collapse source assembly groups"))),
                TextBlock(SourceUiStrings.EntrySummary(matches.Count, tree.Count,
                    index.AmbiguousEntryCount, index.Truncated, Props.Language))
                    .FontSize(11).Opacity(0.75)
            ).Padding(4).Grid(row: 2, column: 0),
            showProjects ? Empty() : VirtualList(
                itemCount: tree.Count,
                renderItem: i =>
                {
                    SourceTreeRow node = tree[i];
                    SourceOutlineEntry? entry = node.Entry;
                    int depth = node.Level switch
                    {
                        SourceTreeLevel.Assembly => 0,
                        SourceTreeLevel.Namespace => 1,
                        SourceTreeLevel.Type => 2,
                        SourceTreeLevel.File or SourceTreeLevel.Declaration => 3,
                        _ => groupFiles ? 4 : 3
                    };
                    string state = entry?.TextState switch
                    {
                        SourceTextState.NoText => " · NoText",
                        SourceTextState.InventoryOnly => " · Inventory",
                        SourceTextState.Unsupported => " · Unsupported",
                        _ => ""
                    };
                    if (entry is not null && index.IsAmbiguous(entry)) state = " · Ambiguous";
                    string label = node.Level is SourceTreeLevel.File
                        ? System.IO.Path.GetFileName(node.Label) : node.Label;
                    bool expanded = !collapsed.Contains(node.Key) || symbolSearch.Length > 0;
                    bool active = entry is not null && entry.Key == selected?.Key;
                    // Glyphs are presentation only; identity and source navigation remain
                    // anchored to the published entry key, never the display label.
                    string glyph = node.Level switch
                    {
                        SourceTreeLevel.Assembly => "\uE8A7", // application/project
                        SourceTreeLevel.Namespace => "\uE8B7", // folder
                        SourceTreeLevel.File => "\uE8A5", // document
                        SourceTreeLevel.Type => "\uE943", // code
                        SourceTreeLevel.Member => "\uE8EF", // member
                        _ => "\uE8A5"
                    };
                    Element disclosure = node.HasChildren
                        ? Button(expanded ? "\uE70D" : "\uE76C", () => Toggle(node.Key))
                            .FontFamily("Segoe Fluent Icons").FontSize(10)
                            .Width(24).Height(28).Padding(0).BorderThickness(0)
                            .Background("Transparent")
                            .AutomationName(T("Expand or collapse ") + UiSafetyPolicy.Preview(node.Label, 90))
                        : TextBlock("").Width(24);
                    ButtonElement item = Button(
                        HStack(7,
                            TextBlock(glyph).FontFamily("Segoe Fluent Icons").FontSize(13),
                            TextBlock(UiSafetyPolicy.Preview(label, 220) + state +
                                (entry?.BlockingReason is null ? "" : " · blocked"))),
                        () =>
                        {
                            if (entry is not null) Select(entry);
                            else if (node.HasChildren) Toggle(node.Key);
                        }).Padding(4, 0).Height(28).HAlign(HorizontalAlignment.Stretch)
                            .BorderThickness(0)
                            .Set(b => b.HorizontalContentAlignment = HorizontalAlignment.Left)
                            .ToolTip(UiSafetyPolicy.Preview(node.Label, 220))
                            .AutomationName(T("Select ") + T(node.Level.ToString()) + " " +
                                UiSafetyPolicy.Preview(node.Label, 130) + (active ? T(" selected") : ""));
                    item = active ? item.Background(Theme.SubtleFill) : item.Background("Transparent");
                    return Grid(columns: [GridSize.Auto, GridSize.Auto, GridSize.Star()],
                        rows: [GridSize.Auto],
                        TextBlock("").Width(depth * 12).Grid(row: 0, column: 0),
                        disclosure.Grid(row: 0, column: 1),
                        item.Grid(row: 0, column: 2)).WithKey(node.Key);
                },
                getItemKey: i => tree[i].Key,
                itemHeight: 30).AutomationName(T("Virtualized accepted C# outline"))
                .Grid(row: 3, column: 0)
        ).Padding(6);

        Element code = Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Auto, GridSize.Auto, GridSize.Star(), GridSize.Auto],
            VStack(4,
                editor.Documents.Count == 0 ? Empty() : (TabView(
                    editor.Documents.Select(tab => Tab(
                        System.IO.Path.GetFileName(tab.Identity.FilePath), Empty()) with
                        { IsClosable = true }).ToArray()) with
                {
                    SelectedIndex = Math.Max(0, editor.Documents.ToList().FindIndex(
                        tab => tab.Key == editor.ActiveDocumentKey)),
                    CanDragTabs = false,
                    CanReorderTabs = false,
                    OnSelectedIndexChanged = i =>
                    {
                        if (Props.Stale || i < 0 || i >= editor.Documents.Count ||
                            !Props.EditorState.IsCurrent(Props.Session?.Project.ProjectId, Props.Revision) ||
                            !Props.EditorState.Documents.Select(d => d.Key).SequenceEqual(
                                editor.Documents.Select(d => d.Key), StringComparer.Ordinal)) return;
                        SourceOpenDocument target = editor.Documents[i];
                        if (target.Key != editor.ActiveDocumentKey) ActivateTab(target);
                    },
                    OnTabCloseRequested = i =>
                    {
                        if (i < 0 || i >= editor.Documents.Count ||
                            !Props.EditorState.IsCurrent(Props.Session?.Project.ProjectId, Props.Revision) ||
                            !Props.EditorState.Documents.Select(d => d.Key).SequenceEqual(
                                editor.Documents.Select(d => d.Key), StringComparer.Ordinal)) return;
                        CloseTab(editor.Documents[i]);
                    }
                }),
                HStack(8,
                    Button(T(editor.OutlineVisible ? "Hide browser" : "Show browser"),
                        () => Save(editor with { OutlineVisible = !editor.OutlineVisible }))
                        .AutomationName(T("Toggle C# symbols outline pane")),
                    TextBlock(selected is null ? T("Captured C#") :
                        UiSafetyPolicy.Preview(selected.File is null ?
                            selected.Label : System.IO.Path.GetFileName(selected.File), 65))
                        .Bold().FontSize(15).TextTrimming(TextTrimming.CharacterEllipsis),
                    TextBlock(Props.Stale ? T("STALE · prior accepted snapshot") :
                        document is null ? T("No decoded text") : T("Read-only · accepted bytes"))
                        .FontSize(11).Opacity(0.75)
                )
            ).Padding(6).Grid(row: 0, column: 0),
            HStack(6,
                TextBox(codeSearch, value =>
                {
                    Save(editor.ForQuery(value));
                }, placeholderText: T("Find text · Ctrl+F / F3"))
                    .Width(190).Ref(searchRef)
                    .AutomationName(T("Find literal text in captured C# editor")),
                Button("↑", () => Find(true))
                    .IsEnabled(document is not null && codeSearch.Length > 0)
                    .AutomationName(T("Find previous literal source match, Shift F3")),
                Button("↓", () => Find(false))
                    .IsEnabled(document is not null && codeSearch.Length > 0)
                    .AutomationName(T("Find next literal source match, F3")),
                hits.Count == 0 ? Empty() : Button(hitsOpen ? T("Hide hits") : T("Hits · ") + hits.Count +
                    (hits.Count == SourceDocumentModel.MaxSearchHits ? "+" : ""),
                    () => setHitsOpen(!hitsOpen))
                    .AutomationName(T("Toggle bounded source search results")),
                Button(T(actionsOpen ? "Hide actions" : "More actions"), () => setActionsOpen(!actionsOpen))
                    .AutomationName(T("Toggle secondary source editor actions"))
            ).Padding(4).Grid(row: 1, column: 0),
            actionsOpen ? VStack(4,
                HStack(6,
                    TextBox(goToLine, setGoToLine, placeholderText: T("Line"))
                        .Width(65).AutomationName(T("Go to exact captured source line")),
                    Button(T("Go"), () =>
                    {
                        if (document is not null && document.TryLine(goToLine, out int line))
                            GoTo(line);
                        else setNotice("No such captured line; cannot jump past truncation.");
                    }).IsEnabled(document is not null),
                    Button("A−", () => setFontSize(Math.Max(10, fontSize - 1))),
                    Button("A+", () => setFontSize(Math.Min(22, fontSize + 1)))),
                HStack(6,
                    Button(T("Previous file"), () =>
                    {
                        SourceEditorUiState next = editor.ActivateMostRecentDocument();
                        SourceOpenDocument? previous = next.Documents.FirstOrDefault(
                            d => d.Key == next.ActiveDocumentKey);
                        if (previous is not null && previous.Key != editor.ActiveDocumentKey)
                            ActivateTab(previous);
                    }).IsEnabled(!Props.Stale && editor.Documents.Count > 1)
                        .AutomationName(T("Switch to last active source file")),
                    Button(T("Reopen closed"), () =>
                    {
                        if (Props.Stale) return;
                        SourceEditorUiState next = editor.ReopenClosedDocument(Props.Session, Props.Revision, index);
                        Save(next);
                        SourceOutlineEntry? reopened = index.FindUniqueByKey(next.SelectedKey);
                        Props.ShowSourceDetails(reopened is null ? null :
                            SourceWorkspaceSelection.Capture(Props.Session, Props.Revision, reopened));
                    }).IsEnabled(!Props.Stale && editor.ClosedDocuments.Count > 0)
                        .AutomationName(T("Reopen last closed source file")),
                    Button(T("Copy visible"), CopyVisible)
                        .IsEnabled(document is not null && !Props.Stale)
                        .AutomationName(T("Copy exact visible decoded captured C# and EOL")),
                    Button(T("Pin baseline"), () =>
                    {
                        if (!Props.Stale && currentPin is not null)
                        {
                            Props.Pin(currentPin);
                            setNotice("Pinned this accepted source in memory for cross-revision comparison.");
                        }
                    }).IsEnabled(currentPin is not null && !Props.Stale)
                        .AutomationName(T("Pin accepted captured source version for comparison")),
                    Button(T(compareOpen ? "Editor" : "Compare"),
                        () => setCompareOpen(!compareOpen))
                        .IsEnabled(Props.Pinned is not null)
                        .AutomationName(T("Compare two independently accepted exact C# source identities"))),
                HStack(6,
                    Button(T(editor.FactsVisible ? "Hide facts" : "Facts"),
                        () =>
                        {
                            Save(editor with { FactsVisible = !editor.FactsVisible });
                            setActionsOpen(false);
                        }).AutomationName(T("Toggle exact published source-only facts pane")),
                    Button(T("Details"), () =>
                    {
                        Props.ShowSourceDetails(selection);
                        setActionsOpen(false);
                    })
                        .IsEnabled(selection is not null)
                        .AutomationName(T("Open exact source provenance in global Inspector")),
                    Button(T("Open HWIR"), () => { if (endpoint is not null) Props.OpenHwirEndpoint?.Invoke(endpoint); })
                        .IsEnabled(endpoint is not null && Props.OpenHwirEndpoint is not null)
                        .ToolTip(endpoint is null ? block : T("Open exact HWIR output")),
                    Button(T("Open RTL"), () => { if (endpoint is not null) Props.OpenRtlEndpoint?.Invoke(endpoint); })
                        .IsEnabled(endpoint is not null && Props.OpenRtlEndpoint is not null)
                        .ToolTip(endpoint is null ? block : T("Open exact RTL location"))),
                ProducerAction()
            ).Padding(4).Grid(row: 2, column: 0) : Empty(),
            compareOpen && difference is not null
                ? Grid(
                    columns: [GridSize.Star()],
                    rows: [GridSize.Auto, GridSize.Star()],
                    VStack(5,
                        TextBlock(T(difference.Comparable ? "Decoded-text comparison · NOT equivalence" :
                            "Comparison blocked")).Bold(),
                        TextBlock(UiSafetyPolicy.Preview(difference.Reason, 280))
                            .TextWrapping(TextWrapping.Wrap),
                        TextBlock(difference.Comparable
                            ? T("Added") + " " + difference.Added + " · " +
                                T("Removed") + " " + difference.Removed + " · " +
                                T("Changed") + " " + difference.Changed +
                                (difference.Partial ? T(" · PARTIAL / bounded") : "")
                            : T("Open a second accepted revision of the same exact member to compare.")),
                        TextBlock(Props.Pinned is null ? "" :
                            T("Baseline rev ") + Props.Pinned.Identity.Revision + T(" · raw SHA ") +
                            Props.Pinned.Identity.RawCapturedFileSha256[..12] + "…"),
                        TextBlock(identity is null ? T("Current source identity unavailable") :
                            T("Current rev ") + identity.Revision + T(" · raw SHA ") +
                            identity.RawCapturedFileSha256[..12] + "…")
                    ).Padding(8).Grid(row: 0, column: 0),
                    VirtualList(itemCount: difference.Rows.Count,
                        renderItem: i =>
                        {
                            SourceDiffRow line = difference.Rows[i];
                            return HStack(6,
                                TextBlock(line.Kind.ToString()).Width(74).FontSize(11),
                                TextBlock((line.BeforeLine?.ToString() ?? "—") + " → " +
                                    (line.AfterLine?.ToString() ?? "—")).Width(75)
                                    .FontFamily("Cascadia Mono").FontSize(11),
                                TextBlock(UiSafetyPolicy.Preview(
                                    line.Before + "  →  " + line.After, 260))
                                    .FontFamily("Cascadia Mono").FontSize(fontSize)
                                    .IsTextSelectionEnabled()
                            ).Padding(3);
                        }, getItemKey: i => i.ToString(),
                        itemHeight: Math.Max(28, fontSize + 13))
                        .AutomationName(T("Bounded UI-only decoded source comparison"))
                        .Grid(row: 1, column: 0)
                ).Grid(row: 3, column: 0)
                : document is null
                    ? WorkspaceChrome.Empty(T(selected is null ? "No published source entries" :
                        index.IsAmbiguous(selected) ? "Ambiguous published member identity" :
                        selected.TextState.ToString()),
                        T(selected is null ? "Open a publication with a source inventory and captured C#." :
                        selected.TextState == SourceTextState.NoText
                            ? "Raw captured bytes may be valid but UTF-8 is invalid or decoded text is unavailable. No live file fallback."
                            : "Publication has source metadata only or a blocked captured document. Open an accepted capture with valid UTF-8."))
                        .Grid(row: 3, column: 0)
                    : Grid(
                        columns: [GridSize.Star()],
                        rows: [GridSize.Star()],
                        Border(VirtualList(
                            itemCount: hitsOpen ? hits.Count : visible.Count,
                            renderItem: i =>
                            {
                                if (hitsOpen)
                                {
                                    SourceSearchHit hit = hits[i];
                                    return Button(hit.Line + ":" + hit.Column + " · " +
                                        UiSafetyPolicy.Preview(hit.Preview, 135),
                                        () =>
                                        {
                                            GoTo(hit.Line, hit.Column, hideHits: true);
                                        }).AutomationName(T("Go to source search hit ") +
                                            hit.Line + ":" + hit.Column);
                                }
                                SourceCodeLine line = visible[i];
                                return HStack(5,
                                    TextBlock(line.Number.ToString().PadLeft(5))
                                        .FontFamily("Cascadia Mono").FontSize(fontSize)
                                        .Width(54)
                                        .AutomationName(T("Captured source line ") + line.Number),
                                    TextBlock(line.Number == activeLine ? "▸" : " ")
                                        .Width(12),
                                    CodeLine(line, colors, theme, fontSize, Props.Language),
                                    line.Partial ? TextBlock(T("… partial line")).FontSize(10).Opacity(0.75)
                                        : Empty()
                                ).Padding(1);
                            },
                            getItemKey: i => hitsOpen
                                ? "hit:" + i + ":" + hits[i].Line + ":" + hits[i].Column
                                : "line:" + visible[i].Number,
                            itemHeight: Math.Max(22, fontSize + 8))
                            .AutomationName(T(hitsOpen ? "Search results" :
                                "Virtualized read-only captured C# editor with line numbers")))
                            .Background(Theme.CardBackground).Grid(row: 0, column: 0)
                    ).Grid(row: 3, column: 0),
            HStack(8,
                Button(T("◀ Lines"), () => GoTo(Math.Max(1, start - SourceDocumentModel.PageLines)))
                    .IsEnabled(document is not null && start > 1),
                TextBlock(document is null ? T("No captured lines") :
                    T("Lines ") + start + "–" +
                    Math.Min(start + visible.Count - 1, document.Lines.Count) + " / " +
                    document.Lines.Count + (document.Truncated ? T(" · PARTIAL") : "")),
                Button(T("Lines ▶"), () => GoTo(
                    Math.Min(document!.Lines.Count, start + SourceDocumentModel.PageLines)))
                    .IsEnabled(document is not null &&
                        start + SourceDocumentModel.PageLines < document.Lines.Count),
                string.IsNullOrEmpty(notice) ? Empty() :
                    TextBlock(UiSafetyPolicy.Preview(notice, 115))
                        .FontSize(11).Opacity(0.75).TextTrimming(TextTrimming.CharacterEllipsis)
            ).Padding(4).Grid(row: 4, column: 0)
        ).Padding(6);

        // Context stays below the editor, not in a second page or toolbar.
        // Its limited height leaves the captured C# as the dominant visual surface.
        Element factsPanel = Border(ScrollView(VStack(5,
            HStack(10,
                TextBlock(T("Published source facts")).Bold().FontSize(12),
                Button(T("Close facts"), () => Save(editor with { FactsVisible = false }))
                    .AutomationName(T("Close source facts pane")),
                Button(T("Copy facts"), CopyFacts).IsEnabled(facts.CanCopy && !Props.Stale)
                    .AutomationName(T("Copy exact source-only producer observations"))),
            TextBlock(facts.Reason).FontSize(11),
            ForEach(facts.Properties.Take(16).ToArray(), (fact, i) =>
                TextBlock(fact.Label + ": " +
                    UiSafetyPolicy.Preview(fact.Value, 175))
                    .FontSize(11).IsTextSelectionEnabled().WithKey("fact:" + i)),
            facts.Dependencies.Count > 0
                ? TextBox(dependencyQuery, value => setDependencyBrowse((facts,
                    value.Length > SourceSymbolFacts.MaxDependencyQueryLength
                        ? value[..SourceSymbolFacts.MaxDependencyQueryLength] : value, 0)),
                    placeholderText: T("Filter observed dependencies"))
                    .AutomationName(T("Filter captured dependency kind, assembly, target or path"))
                : Empty(),
            dependencyQuery.Length > 0 && matchingDependencies.Count == 0
                ? TextBlock(T("No matches in captured dependency rows.")).FontSize(11) : Empty(),
            dependencyPages > 1 ? HStack(8,
                Button(T("Previous"), () => setDependencyBrowse((facts, dependencyQuery, dependencyPage - 1)))
                    .IsEnabled(dependencyPage > 0)
                    .AutomationName(T("Previous published source dependency page")),
                TextBlock(T("Dependencies ") + (dependencyPage + 1) + "/" + dependencyPages)
                    .FontSize(11),
                Button(T("Next"), () => setDependencyBrowse((facts, dependencyQuery, dependencyPage + 1)))
                    .IsEnabled(dependencyPage + 1 < dependencyPages)
                    .AutomationName(T("Next published source dependency page"))) : Empty(),
            ForEach(matchingDependencies.Skip(dependencyPage * SourceSymbolFacts.DependenciesPerPage)
                .Take(SourceSymbolFacts.DependenciesPerPage), (dependency, i) =>
                TextBlock(T("Observed edge ") + dependency.Kind + " → " +
                    UiSafetyPolicy.Preview(dependency.Assembly + "/" + dependency.Target, 130) +
                    " @ " + UiSafetyPolicy.Preview(dependency.File, 65) +
                    ":" + dependency.Line).FontSize(11)
                    .WithKey("dep:" + dependencyPage + ":" + i))
        ).Padding(8))).Background(Theme.CardBackground)
            .AutomationName(T("Bounded source-only compiler facts; not verification"));
        Element editorArea = editor.FactsVisible
            ? Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Star(), GridSize.Px(170)],
                code.Grid(row: 0, column: 0),
                factsPanel.Grid(row: 1, column: 0))
            : code;

        // Keep the preference separate from its current bounded rendering so a
        // temporarily narrow window does not erase the user's preferred width.
        Element OutlineResizeHandle()
        {
            bool OwnsPointer(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args) =>
                _outlineDrag is { } drag && ReferenceEquals(drag.Handle, sender) &&
                drag.PointerId == args.Pointer.PointerId;

            void Move(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
            {
                if (!OwnsPointer(sender, args) || _outlineDrag is not { } drag ||
                    drag.Handle.PointerCaptures?.Any(p => p.PointerId == drag.PointerId) != true)
                    return;
                SetOutlineWidth(drag.Width + args.GetCurrentPoint(null).Position.X - drag.Origin);
                args.Handled = true;
            }

            void End(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
            {
                if (!OwnsPointer(sender, args)) return;
                _outlineDrag = null;
                ((UIElement)sender).ReleasePointerCapture(args.Pointer);
                args.Handled = true;
            }

            void OnResizeKey(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
            {
                bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                    VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
                double step = ctrl ? 32 : 8;
                double? next = args.Key switch
                {
                    VirtualKey.Left => outlineWidth - step,
                    VirtualKey.Right => outlineWidth + step,
                    VirtualKey.Home => SourceWorkspaceLayoutProjection.MinOutlineWidthDip,
                    VirtualKey.End => outlineMaximum,
                    _ => null
                };
                if (next is null) return;
                SetOutlineWidth(next.Value);
                args.Handled = true;
            }

            return Border(TextBlock("⋮").FontSize(14)
                .HAlign(HorizontalAlignment.Center).VAlign(VerticalAlignment.Center))
                .Background(Theme.SubtleFill).IsTabStop(true)
                .ToolTip(T("Drag to resize source explorer"))
                .AutomationName(T("Resize source explorer"))
                .Semantics(role: "slider", value: $"{outlineWidth:0} DIP",
                    rangeValue: outlineWidth,
                    rangeMin: SourceWorkspaceLayoutProjection.MinOutlineWidthDip,
                    rangeMax: outlineMaximum)
                .HelpText(T("Drag to resize. Use Left or Right arrows; Ctrl changes by 32 DIP, Home and End select limits."))
                .OnKeyDown(OnResizeKey)
                .OnPointerPressed((sender, args) =>
                {
                    if (sender is not UIElement handle ||
                        !args.GetCurrentPoint(null).Properties.IsLeftButtonPressed ||
                        _outlineDrag is not null || !handle.CapturePointer(args.Pointer)) return;
                    _outlineDrag = new(handle, args.Pointer.PointerId,
                        args.GetCurrentPoint(null).Position.X, outlineWidth);
                    args.Handled = true;
                })
                .OnPointerMoved(Move)
                .OnPointerReleased((sender, args) => { Move(sender, args); End(sender, args); })
                .OnPointerCanceled(End)
                .OnPointerCaptureLost((sender, args) =>
                {
                    if (OwnsPointer(sender, args)) _outlineDrag = null;
                });
        }

        Element workspace = compactViewport
            ? VStack(5,
                HStack(6,
                    Button(T("Editor"), () => setCompactOutlineSelected(false))
                        .IsEnabled(compactOutlineSelected)
                        .AutomationName(T("Show captured source editor")),
                    Button(T("Symbols"), () => setCompactOutlineSelected(true))
                        .IsEnabled(!compactOutlineSelected)
                        .AutomationName(T("Show source outline; Projects is available in the outline")))
                    .Padding(4),
                compactOutlineSelected
                    ? Border(outline).Background(Theme.CardBackground)
                    : editorArea)
            : Grid(
                columns: [GridSize.Px(editor.OutlineVisible ? outlineWidth : 0),
                    GridSize.Px(editor.OutlineVisible ? SourceWorkspaceLayoutProjection.SplitterWidthDip : 0),
                    GridSize.Star()],
                rows: [GridSize.Star()],
                editor.OutlineVisible
                    ? Border(outline).Background(Theme.CardBackground).Grid(row: 0, column: 0)
                    : Empty(),
                editor.OutlineVisible ? OutlineResizeHandle().Grid(row: 0, column: 1) : Empty(),
                editorArea.Grid(row: 0, column: 2));

        return workspace.VAlign(VerticalAlignment.Stretch)
            .OnSizeChanged((_, args) =>
            {
                double nextWidth = args.NewSize.Width;
                if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                    setViewportWidth(nextWidth);
            })
            .OnMount(root => _syntaxTheme.Attach(root, setTheme))
            .OnUnmount(_ =>
            {
                _inputGeneration++;
                _outlineDrag = null;
                _syntaxTheme.Detach();
            })
            .OnPreviewKeyDown(OnKey);
    }

    private static Element CodeLine(SourceCodeLine line, CSharpSyntaxColors? colors,
        ElementTheme? theme, double fontSize, UiLanguage language)
    {
        string label = SourceUiStrings.Translate("Read-only decoded captured C# line ", language) + line.Number +
            (line.Partial ? " partial suffix hidden" : "");
        IReadOnlyList<SourceSyntaxSpan>? spans = theme is ElementTheme.Light or ElementTheme.Dark ? colors?.ForLine(line) : null;
        if (spans is not { Count: > 0 })
            return TextBlock(line.Text.Length == 0 ? " " : line.Text)
                .FontFamily("Cascadia Mono").FontSize(fontSize)
                .TextWrapping(TextWrapping.NoWrap).IsTextSelectionEnabled().AutomationName(label);

        List<RichTextInline> runs = [];
        int cursor = 0;
        bool dark = theme == ElementTheme.Dark;
        foreach (SourceSyntaxSpan span in spans)
        {
            if (cursor < span.Span.Start) runs.Add(Run(line.Text[cursor..span.Span.Start]));
            cursor = span.Span.End;
            string color = span.Kind switch
            {
                SourceSyntaxKind.Keyword => dark ? "#88BBFF" : "#17569C",
                SourceSyntaxKind.Comment => dark ? "#A2B78B" : "#456037",
                SourceSyntaxKind.Literal => dark ? "#F7AC94" : "#9B321C",
                SourceSyntaxKind.Directive => dark ? "#E9BBF7" : "#7A288F",
                _ => dark ? "#F8CF80" : "#79521A"
            };
            runs.Add(Run(line.Text[span.Span.Start..cursor]).Foreground(color));
        }
        if (cursor < line.Text.Length) runs.Add(Run(line.Text[cursor..]));
        return RichTextBlock([Paragraph(runs.ToArray()).Margin(0)])
            .FontFamily("Cascadia Mono").FontSize(fontSize).AutomationName(label)
            .Set(block =>
            {
                block.TextWrapping = TextWrapping.NoWrap;
                block.IsTextSelectionEnabled = true;
            });
    }
}


