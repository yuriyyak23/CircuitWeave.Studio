using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Optimization;
using CircuitWeave.Studio.UIv2.Comparison;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record OptimizationPrepared(
    StudioWorkspaceSession Session, long Revision,
    IReadOnlyList<OptimizationPreviewDocument> Documents, string? Error = null,
    int? TotalMlirArtifacts = null, string? RawManifestSha256 = null);

internal sealed record OptimizationSearchBatch(
    StudioWorkspaceSession Session, long Revision, OptimizationViewerKey? SelectedKey,
    string Query, bool AllCaptures,
    IReadOnlyList<OptimizationTextHit> LocalHits,
    IReadOnlyList<OptimizationGlobalHit> GlobalHits, string? GlobalRefusal);

internal sealed record OptimizationUiState(
    OptimizationDocumentTabs Tabs, string Query = "", bool AllCaptures = false,
    string Mode = "Text", int LeftPage = 0, int RightPage = 0,
    int SelectedRow = 0, string GoTo = "", string CopyFirst = "1",
    string CopyLast = "1", string Notice = "",
    int ArtifactPage = 0, int HitPage = 0, int MarkerPage = 0,
    bool DifferencesOnly = false, string CatalogQuery = "",
    OptimizationCatalogMode CatalogMode = OptimizationCatalogMode.All,
    string DecodedOffset = "", int SelectedColumn = 0,
    int SelectedDiffRow = 0);

/// <summary>
/// Read-only MLIR workbench over loader-admitted immutable previews.
/// Independent text comparison is NOT a pass-before/after observation.
/// No tool host, filesystem reads, MLIR parser or execution is invoked.
/// </summary>
internal sealed class OptimizationWorkspacePage : Component<SessionPageProps>
{
    private readonly SyntaxThemeObserver _syntaxTheme = new();

    public override Element Render()
    {
        (OptimizationPrepared? prepared, Action<OptimizationPrepared?>? setPrepared) = UseState<OptimizationPrepared?>(null);
        (OptimizationUiState? stored, Action<OptimizationUiState>? setState) = UseState(new OptimizationUiState(OptimizationDocumentTabs.Empty));
        (OptimizationSearchBatch? searched, Action<OptimizationSearchBatch?>? setSearched) = UseState<OptimizationSearchBatch?>(null);

        (ElementTheme? highlightTheme, Action<ElementTheme?> setHighlightTheme) =
            UseState<ElementTheme?>(null);
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        UseEffect(() =>
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            setPrepared(null);
            setSearched(null);
            setState(new OptimizationUiState(OptimizationDocumentTabs.Empty));
            if (session is not null && !Props.Stale)
            {
                _ = Task.Run(() =>
                {
                    OptimizationPrepared result;
                    try
                    {
                        OptimizationPublicationPreview capture = OptimizationPreviewProjector.CapturePublication(
                            session, revision, cancellation.Token);
                        result = new(session, revision, capture.Documents, capture.Refusal,
                            capture.TotalMlirArtifacts, capture.RawManifestSha256);
                    }
                    catch (OperationCanceledException) { return; }
                    catch (Exception ex)
                    {
                        result = new(session, revision, [], "Blocked: " + ex.GetType().Name);
                    }
                    if (cancellation.IsCancellationRequested) return;
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (!cancellation.IsCancellationRequested &&
                            ReferenceEquals(Props.Session, session) &&
                            Props.Revision == revision && !Props.Stale)
                        {
                            setPrepared(result);
                            IEnumerable<OptimizationPreviewDocument> selectable = result.Documents.Where(d =>
                                OptimizationDocumentTabs.Resolve(d.Key, result.Documents,
                                    session.Project.ProjectId, revision) is not null);
                            OptimizationPreviewDocument? first = selectable.FirstOrDefault(d => d.HasText) ??
                                selectable.FirstOrDefault();
                            setState(new OptimizationUiState(first is null
                                ? OptimizationDocumentTabs.Empty
                                : OptimizationDocumentTabs.Empty.Select(first.Key, result.Documents)));
                        }
                    });
                }, cancellation.Token);
            }
            return () => cancellation.Cancel();
        }, session, revision, Props.Stale);

        IReadOnlyList<OptimizationPreviewDocument> documents = prepared is not null &&
            ReferenceEquals(prepared.Session, session) &&
            prepared.Revision == revision && !Props.Stale
                ? prepared.Documents : Array.Empty<OptimizationPreviewDocument>();
        OptimizationDocumentTabs admittedTabs = stored.Tabs.Reconcile(documents, session?.Project.ProjectId, revision);
        OptimizationPreviewDocument? current = OptimizationDocumentTabs.Resolve(
            admittedTabs.Active, documents, session?.Project.ProjectId, revision);
        OptimizationPreviewDocument? right = OptimizationDocumentTabs.Resolve(
            admittedTabs.Comparison, documents, session?.Project.ProjectId, revision);
        bool IsCurrentPublication() => session is not null &&
            ReferenceEquals(Props.Session, session) && Props.Revision == revision && !Props.Stale;
        int leftPage = current is null ? 0 :
            Math.Clamp(stored.LeftPage, 0, OptimizationPreviewProjector.PageCount(current) - 1);
        int rightPage = right is null ? 0 :
            Math.Clamp(stored.RightPage, 0, OptimizationPreviewProjector.PageCount(right) - 1);

        UseEffect(() =>
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            setSearched(null);
            if (session is not null && !Props.Stale && stored.Query.Length > 0 &&
                (stored.AllCaptures ? documents.Count > 0 : current?.HasText == true))
            {
                OptimizationViewerKey? searchKey = current?.Key;
                string query = stored.Query;
                bool all = stored.AllCaptures;
                OptimizationPreviewDocument? selected = current;
                _ = Task.Run(() =>
                {
                    IReadOnlyList<OptimizationTextHit> localHits = [];
                    IReadOnlyList<OptimizationGlobalHit> globalHits = [];
                    string? globalRefusal = null;
                    try
                    {
                        if (all)
                        {
                            OptimizationGlobalSearchResult result = OptimizationWorkbenchProjector.SearchCatalog(
                                documents, query, session.Project.ProjectId, revision, cancellation.Token);
                            globalHits = result.Hits;
                            globalRefusal = result.Refusal;
                        }
                        else if (selected is not null)
                            localHits = OptimizationPreviewProjector.Search(
                                selected, query, cancellation.Token);
                    }
                    catch (OperationCanceledException) { return; }
                    if (cancellation.IsCancellationRequested) return;
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (!cancellation.IsCancellationRequested &&
                            ReferenceEquals(Props.Session, session) &&
                            Props.Revision == revision && !Props.Stale)
                            setSearched(new OptimizationSearchBatch(
                                session, revision, searchKey, query, all, localHits, globalHits, globalRefusal));
                    });
                }, cancellation.Token);
            }
            return () => cancellation.Cancel();
        }, documents, current?.Key, stored.AllCaptures, stored.Query, revision, Props.Stale);

        void Select(OptimizationViewerKey key, int line = 1)
        {
            if (!IsCurrentPublication()) return;
            OptimizationPreviewDocument? target = OptimizationDocumentTabs.Resolve(key, documents, session?.Project.ProjectId, revision);
            if (target is null || line < 1 ||
                (target.HasText ? line > target.Lines.Count : line != 1)) return;
            OptimizationDocumentTabs tabs = admittedTabs.Select(key, documents);
            if (tabs.Active != key) return;
            setState(stored with
            {
                Tabs = tabs, Mode = "Text",
                LeftPage = (Math.Max(1, line) - 1) / OptimizationPreviewProjector.PageLines,
                RightPage = 0, SelectedRow = line,
                CopyFirst = Math.Max(1, line).ToString(),
                CopyLast = Math.Max(1, line).ToString(), Notice = "",
                ArtifactPage = OptimizationNavigationProjection.ArtifactPage(documents, key),
                HitPage = 0, MarkerPage = 0, DifferencesOnly = false,
                SelectedDiffRow = 0, SelectedColumn = 0
            });
        }
        void Jump(int line)
        {
            if (!IsCurrentPublication()) return;
            if (current is null || !current.HasText ||
                line < 1 || line > current.Lines.Count)
            {
                setState(stored with { Notice = "Line outside the captured MLIR preview; nothing selected." });
                return;
            }
            setState(stored with
            {
                LeftPage = (line - 1) / OptimizationPreviewProjector.PageLines,
                Mode = "Text", DifferencesOnly = false,
                SelectedRow = line, SelectedColumn = 1, SelectedDiffRow = 0,
                CopyFirst = line.ToString(),
                CopyLast = line.ToString(),
                Notice = "Local decoded MLIR coordinate only; no source-map or pass link."
            });
        }
        void JumpOffset()
        {
            if (!IsCurrentPublication()) return;
            if (current is null ||
                !int.TryParse(stored.DecodedOffset, out int offset))
            {
                setState(stored with {
                    Notice = "Enter a valid nonnegative decoded UTF-16 offset."
                });
                return;
            }
            OptimizationOffsetLocation location = OptimizationTextNavigator.Locate(current, offset);
            if (!location.CanNavigate)
            {
                setState(stored with { Notice = location.Reason });
                return;
            }
            setState(stored with {
                LeftPage = (location.Line - 1) / OptimizationPreviewProjector.PageLines,
                SelectedRow = location.Line, SelectedColumn = location.Column,
                SelectedDiffRow = 0, CopyFirst = location.Line.ToString(),
                CopyLast = location.Line.ToString(), Mode = "Text",
                Notice = "Located UTF-16 offset " + offset + " at L" + location.Line +
                    ":" + location.Column + " (decoded display, NOT original MLIR bytes)."
            });
        }
        void Copy()
        {
            if (!IsCurrentPublication()) return;
            if (current is null ||
                !int.TryParse(stored.CopyFirst, out int first) ||
                !int.TryParse(stored.CopyLast, out int last) ||
                !OptimizationWorkbenchProjector.TryCopyRange(current, first, last, out string text))
            {
                setState(stored with { Notice = "Copy blocked: choose 1–128 captured lines; no multiline partial text." });
                return;
            }
            try
            {
                DataPackage package = new DataPackage();
                package.SetText(text);
                Clipboard.SetContent(package);
                setState(stored with { Notice = "Copied displayed decoded lines with exact artifact SHA and Unqualified status." });
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                InvalidOperationException or UnauthorizedAccessException)
            {
                setState(stored with { Notice = "Clipboard unavailable: " + ex.GetType().Name });
            }
        }

        Element ExploreRam() => Button("Configure RAM search…", () => Props.OpenProducer?.Invoke())
            .IsEnabled(Props.OpenProducer is not null && !Props.Stale)
            .ToolTip("Choose pinned inputs and constraints in the Core producer dialog. Search requires separate approval.");
        if (session is null)
            return VStack(6,
                ExploreRam(),
                WorkspaceChrome.Header("Optimization", "MLIR workbench / read-only", false),
                WorkspaceChrome.Empty("No project",
                    "Open a validated studio.project.json through File > Open Publication. No tool is run."));
        if (Props.Stale)
            return VStack(6,
                WorkspaceChrome.Header("Optimization", "Previous accepted publication / stale", true),
                WorkspaceChrome.Empty("Stale capture",
                    "Reopen a validated publication through File > Open; no old diff or selection is reusable."));
        if (prepared is null || !ReferenceEquals(prepared.Session, session) ||
            prepared.Revision != revision)
            return VStack(6,
                WorkspaceChrome.Header("Optimization", "Indexing accepted decoded previews", false),
                TextBlock("Preparing bounded MLIR line offsets; no files or tools are opened.").Padding(12));
        if (prepared.Error is not null)
            return VStack(6,
                WorkspaceChrome.Header("Optimization", "MLIR workbench / blocked", false),
                WorkspaceChrome.Empty("Projection blocked", prepared.Error));
        if (documents.Count == 0)
            return VStack(6,
                WorkspaceChrome.Header("Optimization", "MLIR workbench / read-only", false),
                ExploreRam(),
                WorkspaceChrome.Empty("No MLIR captures",
                    "The accepted publication contains no inspected MLIR artifacts. Publish an MLIR artifact in CircuitWeave and reopen it through File > Open."),
                NoHistory());

        bool searchCurrent = searched is not null &&
            ReferenceEquals(searched.Session, session) &&
            searched.Revision == revision && searched.SelectedKey == current?.Key &&
            searched.AllCaptures == stored.AllCaptures &&
            string.Equals(searched.Query, stored.Query, StringComparison.Ordinal);
        IReadOnlyList<OptimizationGlobalHit> globalHits = searchCurrent && stored.AllCaptures
            ? searched!.GlobalHits : Array.Empty<OptimizationGlobalHit>();
        IReadOnlyList<OptimizationTextHit> localHits = searchCurrent && !stored.AllCaptures
            ? searched!.LocalHits : Array.Empty<OptimizationTextHit>();
        IReadOnlyList<OptimizationPreviewDocument> catalog =
            OptimizationCatalogProjection.Filter(documents,
                stored.CatalogQuery, stored.CatalogMode);
        int artifactPage = OptimizationNavigationProjection.ClampPage(
            stored.ArtifactPage, catalog.Count, OptimizationNavigationProjection.ArtifactRowsPerPage);
        IReadOnlyList<OptimizationPreviewDocument> visibleArtifacts = OptimizationNavigationProjection.Page(
            catalog, artifactPage, OptimizationNavigationProjection.ArtifactRowsPerPage);
        int hitCount = stored.AllCaptures ? globalHits.Count : localHits.Count;
        int hitPage = OptimizationNavigationProjection.ClampPage(
            stored.HitPage, hitCount, OptimizationNavigationProjection.SearchRowsPerPage);
        IReadOnlyList<OptimizationGlobalHit> visibleGlobalHits = OptimizationNavigationProjection.Page(
            globalHits, hitPage, OptimizationNavigationProjection.SearchRowsPerPage);
        IReadOnlyList<OptimizationTextHit> visibleLocalHits = OptimizationNavigationProjection.Page(
            localHits, hitPage, OptimizationNavigationProjection.SearchRowsPerPage);
        IReadOnlyList<OptimizationLexicalMarker> markers = current?.Markers ??
            Array.Empty<OptimizationLexicalMarker>();
        int markerPage = OptimizationNavigationProjection.ClampPage(
            stored.MarkerPage, markers.Count, OptimizationNavigationProjection.MarkerRowsPerPage);
        IReadOnlyList<OptimizationLexicalMarker> visibleMarkers = OptimizationNavigationProjection.Page(
            markers, markerPage, OptimizationNavigationProjection.MarkerRowsPerPage);
        IReadOnlyList<OptimizationViewerKey> tabKeys = admittedTabs.Open;
        OptimizationTextComparison? diff = stored.Mode == "Compare" &&
            current is { HasText: true } && right is not null
                ? OptimizationWorkbenchProjector.ComparePage(current, right,
                    leftPage, rightPage) : null;
        int leftCount = current is null ? 0 : OptimizationPreviewProjector.PageCount(current);
        int rightCount = right is null ? 0 : OptimizationPreviewProjector.PageCount(right);
        string sha = current?.Key.Sha256 ?? "Unavailable";
        OptimizationTextLine? selectedLine = stored.Mode == "Text"
            ? current?.Lines.FirstOrDefault(line => line.Number == stored.SelectedRow)
            : null;
        int changedRows = OptimizationNavigationProjection.ChangedRows(diff);
        OptimizationDiffRow? selectedDiff = diff?.Rows.FirstOrDefault(
            row => row.Number == stored.SelectedDiffRow);
        OptimizationDiffRow? previousChange = OptimizationNavigationProjection.NextChange(
            diff, stored.SelectedDiffRow, false);
        OptimizationDiffRow? nextChange = OptimizationNavigationProjection.NextChange(
            diff, stored.SelectedDiffRow, true);
        IReadOnlyList<OptimizationDiffRow> visibleDiffRows = diff is { Available: true }
            ? stored.DifferencesOnly
                ? diff.Rows.Where(r => r.Kind != "Unchanged text").ToArray()
                : diff.Rows
            : Array.Empty<OptimizationDiffRow>();

        void Pin(OptimizationViewerKey key)
        {
            if (!IsCurrentPublication()) return;
            OptimizationDocumentTabs tabs = admittedTabs.PinComparison(key, documents);
            if (tabs.Comparison != key) return;
            setState(stored with {
                Tabs = tabs, Mode = "Compare", RightPage = 0, SelectedRow = 0,
                SelectedDiffRow = 0, DifferencesOnly = false,
                Notice = "Independent captures only; no pass relation."
            });
        }

        void CloseTab(OptimizationViewerKey key)
        {
            if (!IsCurrentPublication() || !admittedTabs.Open.Contains(key)) return;
            setState(stored with {
                Tabs = admittedTabs.Close(key, documents),
                Mode = "Text", LeftPage = 0, RightPage = 0,
                MarkerPage = 0, SelectedRow = 0, SelectedColumn = 0,
                SelectedDiffRow = 0, DifferencesOnly = false,
                CopyFirst = "1", CopyLast = "1", GoTo = "", DecodedOffset = ""
            });
        }

        void SwapDiff()
        {
            if (session is null || !ReferenceEquals(Props.Session, session) ||
                revision != Props.Revision || Props.Stale)
                return;

            OptimizationDocumentTabs swapped = admittedTabs.SwapComparison(documents);
            if (swapped.Active is not { } newLeft || swapped.Active == admittedTabs.Active)
                return;
            setState(stored with
            {
                Tabs = swapped, LeftPage = rightPage, RightPage = leftPage,
                ArtifactPage = OptimizationNavigationProjection.ArtifactPage(documents, newLeft),
                SelectedRow = 0, SelectedColumn = 0, SelectedDiffRow = 0, MarkerPage = 0,
                HitPage = 0, GoTo = "", DecodedOffset = "", CopyFirst = "1", CopyLast = "1",
                Notice = ""
            });
        }

        void CopyDiff()
        {
            if (!IsCurrentPublication()) return;
            if (diff is null ||
                !OptimizationNavigationProjection.TryCopyDiffWindow(diff, out string text))
            {
                setState(stored with { Notice = "Diff copy blocked: select two admitted captures." });
                return;
            }
            try
            {
                DataPackage clipboard = new DataPackage();
                clipboard.SetText(text);
                Clipboard.SetContent(clipboard);
                setState(stored with {
                    Notice = "Copied independent displayed diff with both SHA-256 identities. Not pass evidence."
                });
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                InvalidOperationException or UnauthorizedAccessException)
            {
                setState(stored with { Notice = "Clipboard unavailable: " + ex.GetType().Name });
            }
        }

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
            HStack(12,
                TextBlock("Optimization · MLIR").Bold().FontSize(19),
                TextBlock("Inspected artifacts · execution NotRun · evidence Unqualified")
                    .FontSize(12).Opacity(0.8),
                TextBlock("Pass timeline: NotAvailable · no admitted ordered input/output digests and receipts").FontSize(12))
                .Padding(6).Grid(row: 0, column: 0),
            Grid(
                columns: [GridSize.Px(194), GridSize.Star(), GridSize.Px(240)],
                rows: [GridSize.Star()],
                Border(ScrollView(VStack(5,
                    TextBlock("Accepted MLIR artifacts").Bold().Padding(5),
                    TextBox(stored.CatalogQuery, value => setState(stored with {
                        CatalogQuery = value.Length > OptimizationCatalogProjection.MaxFilterLength
                            ? value[..OptimizationCatalogProjection.MaxFilterLength] : value,
                        ArtifactPage = 0
                    }), placeholderText: "Filter exact artifact IDs").Width(170)
                        .AutomationName("Filter inspected MLIR artifact IDs"),
                    Button("Show: " + stored.CatalogMode, () => setState(stored with {
                        CatalogMode = stored.CatalogMode switch {
                            OptimizationCatalogMode.All => OptimizationCatalogMode.Decoded,
                            OptimizationCatalogMode.Decoded => OptimizationCatalogMode.Unsupported,
                            _ => OptimizationCatalogMode.All
                        },
                        ArtifactPage = 0
                    })).AutomationName("Cycle MLIR artifact state filter"),
                    (catalog.Count == 0
                        ? TextBlock("No inspected artifacts match this filter; clear query or change state.")
                            .FontSize(11)
                        : current is not null && !catalog.Any(d => d.Key == current.Key)
                            ? TextBlock("Active tab is outside Explorer filter; its exact capture remains open.")
                                .FontSize(11)
                            : Empty()),
                    TextBlock(catalog.Count + " matching / " + documents.Count +
                        " catalog entries / " + (prepared.TotalMlirArtifacts?.ToString() ?? "Unknown") +
                        " MLIR IDs · at most " + OptimizationPreviewProjector.MaxDecodedPreviews + " decoded")
                        .FontSize(11).Opacity(0.75),
                    HStack(3,
                        Button("◀", () => setState(stored with {
                            ArtifactPage = artifactPage - 1
                        })).IsEnabled(artifactPage > 0)
                            .AutomationName("Previous accepted MLIR artifact group"),
                        TextBlock("Artifacts " + (artifactPage + 1) + "/" +
                            OptimizationNavigationProjection.PageCount(catalog.Count,
                                OptimizationNavigationProjection.ArtifactRowsPerPage))
                            .FontSize(11),
                        Button("▶", () => setState(stored with {
                            ArtifactPage = artifactPage + 1
                        })).IsEnabled(artifactPage + 1 <
                            OptimizationNavigationProjection.PageCount(catalog.Count,
                                OptimizationNavigationProjection.ArtifactRowsPerPage))
                            .AutomationName("Next accepted MLIR artifact group")),
                    ForEach(visibleArtifacts, (document, index) =>
                        HStack(2,
                            Button((document.Key == current?.Key ? "● " : "") +
                                UiSafetyPolicy.Preview(document.Key.ArtifactId, 28),
                                () => Select(document.Key))
                                .AutomationName("Open MLIR " +
                                    UiSafetyPolicy.Preview(document.Key.ArtifactId, 72) +
                                    " exact inspected SHA " + document.Key.Sha256)
                                .WithKey("open:" + index),
                            Button("⇄", () => Pin(document.Key))
                                .IsEnabled(current?.HasText == true &&
                                    OptimizationDocumentTabs.Resolve(document.Key, documents,
                                        session.Project.ProjectId, revision) is { HasText: true } &&
                                    OptimizationWorkbenchProjector.ComparableKeys(current.Key, document.Key))
                                .AutomationName("Pin independent right MLIR artifact " +
                                    UiSafetyPolicy.Preview(document.Key.ArtifactId, 72))
                                .WithKey("right:" + index)
                        ).WithKey("artifact:" +
                            (artifactPage * OptimizationNavigationProjection.ArtifactRowsPerPage + index))),
                    TextBlock(stored.AllCaptures ? "Find across captures" :
                        "Find within current capture").Bold().Padding(5),
                    stored.Query.Length == 0
                        ? TextBlock("Enter a query above.").FontSize(11)
                        : !searchCurrent
                            ? TextBlock("Searching bounded decoded previews…").FontSize(11)
                            : stored.AllCaptures && searched?.GlobalRefusal is { } refusal
                                ? TextBlock(refusal).FontSize(11)
                                : hitCount == 0
                                    ? TextBlock("No matches in accepted displayed prefixes.")
                                        .FontSize(11)
                                    : Empty(),
                    HStack(3,
                        Button("◀", () => setState(stored with {
                            HitPage = hitPage - 1
                        })).IsEnabled(hitPage > 0)
                            .AutomationName("Previous MLIR search results"),
                        TextBlock("Hits " + hitCount + " · page " + (hitPage + 1) + "/" +
                            OptimizationNavigationProjection.PageCount(hitCount,
                                OptimizationNavigationProjection.SearchRowsPerPage))
                            .FontSize(11),
                        Button("▶", () => setState(stored with {
                            HitPage = hitPage + 1
                        })).IsEnabled(hitPage + 1 <
                            OptimizationNavigationProjection.PageCount(hitCount,
                                OptimizationNavigationProjection.SearchRowsPerPage))
                            .AutomationName("Next MLIR search results")),
                    stored.AllCaptures
                        ? VStack(2,
                            ForEach(visibleGlobalHits, (hit, index) =>
                                Button(UiSafetyPolicy.Preview(hit.Key.ArtifactId, 22) +
                                    " L" + hit.Line + ":" + hit.Column +
                                    " · " + UiSafetyPolicy.Preview(hit.Snippet, 26),
                                    () => Select(hit.Key, hit.Line))
                                    .AutomationName("Open accepted MLIR search hit " +
                                        hit.Key.ArtifactId + " line " + hit.Line +
                                        " column " + hit.Column)
                                    .WithKey("global:" + hitPage + ":" + index)),
                            TextBlock("Fairly sampled across decoded captures · max " +
                                OptimizationWorkbenchProjector.MaxGlobalHits +
                                " hits across captures").FontSize(11).Opacity(0.7))
                        : VStack(2,
                            ForEach(visibleLocalHits, (hit, index) =>
                                Button("L" + hit.Line + ":" + hit.Column + " · " +
                                    UiSafetyPolicy.Preview(hit.Snippet, 26),
                                    () => Jump(hit.Line))
                                    .AutomationName("Go to accepted MLIR match line " +
                                        hit.Line + " column " + hit.Column)
                                    .WithKey("local:" + hitPage + ":" + index)),
                            TextBlock("Displayed prefixes only · max " +
                                OptimizationPreviewProjector.MaxHits + " hits")
                                .FontSize(11).Opacity(0.7))
                ).Padding(5))).Background(Theme.CardBackground).Grid(row: 0, column: 0),
                Grid(
                    columns: [GridSize.Star()],
                    rows: [GridSize.Auto, GridSize.Auto, GridSize.Star(), GridSize.Auto],
                    ScrollView(HStack(5,
                        ForEach(tabKeys, (key, index) =>
                            HStack(2,
                                Button((key == current?.Key ? "● " : "") +
                                    UiSafetyPolicy.Preview(key.ArtifactId, 28),
                                    () => Select(key))
                                    .AutomationName("MLIR document tab " + key.ArtifactId +
                                        " SHA " + key.Sha256)
                                    .WithKey("tab:" + index),
                                Button("×", () => CloseTab(key)).AutomationName("Close MLIR document tab " +
                                    key.ArtifactId).WithKey("close:" + index)
                            ).WithKey(key.ProjectId + ":" + key.AcceptedRevision + ":" +
                                key.ArtifactId + ":" + key.Sha256))
                    )).Height(42).Set(scroll => {
                        scroll.ContentOrientation = ScrollingContentOrientation.Both;
                        scroll.HorizontalScrollMode = ScrollingScrollMode.Enabled;
                        scroll.HorizontalScrollBarVisibility = ScrollingScrollBarVisibility.Auto;
                    }).Grid(row: 0, column: 0),
                    HStack(5,
                        TextBox(stored.Query, value => setState(stored with {
                            Query = value.Length > OptimizationPreviewProjector.MaxSearchLength
                                ? value[..OptimizationPreviewProjector.MaxSearchLength] : value,
                            HitPage = 0
                        }), placeholderText: "Search decoded MLIR").Width(200)
                            .AutomationName("Find text in accepted MLIR"),
                        Button(stored.AllCaptures ? "All captures" : "Current capture",
                            () => setState(stored with {
                                AllCaptures = !stored.AllCaptures, HitPage = 0
                            }))
                            .AutomationName("Toggle search all accepted MLIR captures"),
                        Button(stored.Mode == "Compare" ? "Text" : "Compare",
                            () => setState(stored with {
                                Mode = stored.Mode == "Compare" ? "Text" : "Compare",
                                SelectedRow = 0, SelectedDiffRow = 0,
                                SelectedColumn = 0, DifferencesOnly = false
                            })).AutomationName("Toggle independent MLIR text comparison"),
                        TextBox(stored.GoTo, value => setState(stored with {
                            GoTo = value.Length > 8 ? value[..8] : value
                        }), placeholderText: "Line").Width(65)
                            .AutomationName("MLIR go to line number"),
                        Button("Go", () =>
                        {
                            if (int.TryParse(stored.GoTo, out int line)) Jump(line);
                            else setState(stored with { Notice = "Invalid MLIR line." });
                        }).AutomationName("Go to MLIR decoded line")
                    ).Padding(5).Grid(row: 1, column: 0),
                    stored.Mode == "Compare"
                        ? diff is { Available: true }
                            ? Border(ScrollView(VStack(3,
                                HStack(8,
                                    TextBlock("INDEPENDENT LEFT · " +
                                        UiSafetyPolicy.Preview(current!.Key.ArtifactId, 32)).Bold(),
                                    TextBlock("INDEPENDENT RIGHT · " +
                                        UiSafetyPolicy.Preview(right!.Key.ArtifactId, 32)).Bold()),
                                TextBlock("Independent displayed page windows; no pass order or canonical node mapping.")
                                    .FontSize(11),
                                HStack(6,
                                    TextBlock(changedRows + " unpaired text rows / " +
                                        diff.Rows.Count + " displayed alignment rows")
                                        .FontSize(11),
                                    Button("◀ Difference", () => setState(stored with {
                                        SelectedDiffRow = previousChange!.Number
                                    })).IsEnabled(previousChange is not null)
                                        .AutomationName("Previous displayed unpaired MLIR text row"),
                                    Button("Difference ▶", () => setState(stored with {
                                        SelectedDiffRow = nextChange!.Number
                                    })).IsEnabled(nextChange is not null)
                                        .AutomationName("Next displayed unpaired MLIR text row"),
                                    Button(stored.DifferencesOnly ? "All rows" : "Differences only",
                                        () => setState(stored with {
                                            DifferencesOnly = !stored.DifferencesOnly
                                        })).AutomationName("Toggle unpaired displayed MLIR text rows"),
                                    Button("Swap sides", SwapDiff)
                                        .AutomationName("Swap independently admitted MLIR comparison captures"),
                                    Button("Copy diff", CopyDiff)
                                        .AutomationName("Copy independent MLIR diff with both artifact SHA digests")),
                                selectedDiff is null
                                    ? TextBlock("Select a row or navigate unpaired text. This is not a pass result.")
                                        .FontSize(11).Opacity(0.7)
                                    : VStack(2,
                                        TextBlock("Selected window row " + selectedDiff.Number +
                                            " · " + selectedDiff.Kind).FontSize(11).Bold(),
                                        TextBlock("L " + (selectedDiff.Left?.Number.ToString() ?? "—") +
                                            ": " + UiSafetyPolicy.Preview(selectedDiff.Left?.Text, 110) +
                                            "  |  R " + (selectedDiff.Right?.Number.ToString() ?? "—") +
                                            ": " + UiSafetyPolicy.Preview(selectedDiff.Right?.Text, 110))
                                            .FontFamily("Cascadia Mono").FontSize(11).IsTextSelectionEnabled()),
                                visibleDiffRows.Count == 0
                                    ? TextBlock("No unpaired displayed text rows in this window; not evidence of equivalence.")
                                        .FontSize(11)
                                    : Empty(),
                                ForEach(visibleDiffRows, row =>
                                    Grid(columns: [GridSize.Star(), GridSize.Star()],
                                        rows: [GridSize.Auto],
                                        DiffCell(row.Left, highlightTheme, row.Kind, row.Number,
                                            stored.SelectedDiffRow == row.Number,
                                            () => setState(stored with {
                                                SelectedDiffRow = row.Number,
                                                Notice = "UI-only aligned row; no published cross-identity."
                                            })).Grid(row: 0, column: 0),
                                        DiffCell(row.Right, highlightTheme, row.Kind, row.Number,
                                            stored.SelectedDiffRow == row.Number,
                                            () => setState(stored with {
                                                SelectedDiffRow = row.Number,
                                                Notice = "UI-only aligned row; no published cross-identity."
                                            })).Grid(row: 0, column: 1))
                                        .WithKey("diff:" + row.Number))
                            ).Padding(5))).Background(Theme.CardBackground)
                                .Grid(row: 2, column: 0)
                            : WorkspaceChrome.Empty("Comparison requires a second capture",
                                "Use the ⇄ action beside a distinct inspected MLIR artifact. An independent text diff never proves optimization.")
                                .Grid(row: 2, column: 0)
                        : current is null
                            ? WorkspaceChrome.Empty("No MLIR document open",
                                "Choose an inspected artifact in the left Explorer to open an exact snapshot tab.")
                                .Grid(row: 2, column: 0)
                            : current.HasText
                            ? CodeRows(OptimizationPreviewProjector.Page(current, leftPage),
                                highlightTheme, stored.SelectedRow, Jump).Grid(row: 2, column: 0)
                            : WorkspaceChrome.Empty("Unsupported decoded preview",
                                UiSafetyPolicy.Preview(current?.Detail, 220) +
                                " · re-publish an admitted UTF-8 MLIR artifact.")
                                .Grid(row: 2, column: 0),
                    HStack(5,
                        Button("◀", () => setState(stored with {
                            LeftPage = leftPage - 1, SelectedRow = 0,
                            SelectedColumn = 0, SelectedDiffRow = 0
                        })).IsEnabled(leftPage > 0 && current?.HasText == true)
                            .AutomationName("Previous left MLIR page"),
                        TextBlock("Left " + (leftPage + 1) + "/" + Math.Max(1, leftCount) +
                            (current?.Truncated == true ? " · PARTIAL" : "")).FontSize(11),
                        Button("▶", () => setState(stored with {
                            LeftPage = leftPage + 1, SelectedRow = 0,
                            SelectedColumn = 0, SelectedDiffRow = 0
                        })).IsEnabled(current?.HasText == true && leftPage + 1 < leftCount)
                            .AutomationName("Next left MLIR page"),
                        Button("◀ right", () => setState(stored with {
                            RightPage = rightPage - 1, SelectedDiffRow = 0
                        })).IsEnabled(stored.Mode == "Compare" && rightPage > 0)
                            .AutomationName("Previous right MLIR page"),
                        TextBlock(stored.Mode == "Compare" ? "Right " +
                            (rightPage + 1) + "/" + Math.Max(1, rightCount) : "")
                            .FontSize(11),
                        Button("Right ▶", () => setState(stored with {
                            RightPage = rightPage + 1, SelectedDiffRow = 0
                        })).IsEnabled(stored.Mode == "Compare" &&
                            right is not null && rightPage + 1 < rightCount)
                            .AutomationName("Next right MLIR page")
                    ).Padding(5).Grid(row: 3, column: 0)
                ).Grid(row: 0, column: 1),
                Border(ScrollView(VStack(6,
                    TextBlock("MLIR Inspector").Bold(),
                    Field("Artifact", current?.Key.ArtifactId),
                    TextBlock("Inspected SHA-256").Bold().FontSize(11),
                    TextBlock(sha).FontFamily("Cascadia Mono").FontSize(11)
                        .IsTextSelectionEnabled(),
                    Field("Revision", revision.ToString()),
                    Field("Inspected bytes", current?.InspectedSize.ToString()),
                    Field("Declared SHA + byte length", current?.ExactDeclaredIdentity == true ?
                        "Matched · byte identity only" : "NotEstablished · inspection only"),
                    Field("Raw loader manifest SHA-256", prepared.RawManifestSha256 ?? "Unknown"),
                    Field("Artifact scope", OptimizationPublicationPreview.Scope),
                    Field("Origin", current?.OriginPath),
                    Field("Artifact state", current?.HasText == true ?
                        "Inspected" : "Unsupported"),
                    Field("Selected UTF-16 offset", selectedLine is null ? null :
                        (selectedLine.Offset + Math.Max(0, stored.SelectedColumn - 1)).ToString()),
                    Field("Selected UTF-16 column", selectedLine is null ? null :
                        Math.Max(1, stored.SelectedColumn).ToString()),
                    Field("Line length (UTF-16)", selectedLine?.OriginalLength.ToString()),
                    Field("Diff left UTF-16 offset", selectedDiff?.Left?.Offset.ToString()),
                    Field("Diff right UTF-16 offset", selectedDiff?.Right?.Offset.ToString()),
                    Field("Selected prefix", selectedLine?.Partial == true
                        ? "PARTIAL / decoded display only" : "Captured line"),
                    Field("Diff row", stored.Mode == "Compare"
                        ? selectedDiff?.Number.ToString() : null),
                    Field("Text alignment", stored.Mode == "Compare"
                        ? selectedDiff?.Kind : null),
                    Field("Right capture", stored.Mode == "Compare" ?
                        right?.Key.ArtifactId : null),
                    Field("Right SHA-256", stored.Mode == "Compare" ?
                        right?.Key.Sha256 : null),
                    Field("Execution", "NotRun · journal absent"),
                    Field("Evidence", "Unqualified / NotRun"),
                    Field("Tool", "NotInspected"),
                    NoHistory(),
                    ExploreRam(),
                    TextBlock("Engineering / DSE · read-only").Bold(),
                    Field("Variant and schedule identities", EngineeringReviewAvailability.LockStatus),
                    Field("Latency / II / throughput / resources", EngineeringReviewAvailability.Unknown),
                    Field("Area / timing / power / measurement provenance", EngineeringReviewAvailability.Unknown),
                    Field("Cache cold/warm parity", EngineeringReviewAvailability.LockStatus),
                    TextBlock("No admitted comparable variant scope, units or measured/estimated provenance; no ranking. MLIR text is not a schedule or metric receipt.").FontSize(11),
                    TextBlock("Go to decoded UTF-16 offset · NOT byte address")
                        .FontSize(11).Bold(),
                    HStack(4,
                        TextBox(stored.DecodedOffset, value => setState(stored with {
                            DecodedOffset = value.Length > 8 ? value[..8] : value
                        }), placeholderText: "Offset").Width(88)
                            .AutomationName("Decoded MLIR UTF-16 offset, not original bytes"),
                        Button("Locate", JumpOffset)
                            .IsEnabled(current?.HasText == true)
                            .AutomationName("Locate exact decoded MLIR UTF-16 text offset")),
                    TextBlock("Copy decoded selection · ≤128 lines").Bold().FontSize(11),
                    HStack(4,
                        TextBox(stored.CopyFirst, value => setState(stored with {
                            CopyFirst = value.Length > 8 ? value[..8] : value
                        }), placeholderText: "From").Width(65),
                        TextBox(stored.CopyLast, value => setState(stored with {
                            CopyLast = value.Length > 8 ? value[..8] : value
                        }), placeholderText: "To").Width(65)),
                    Button("Copy with provenance", Copy).IsEnabled(
                        current?.HasText == true && stored.Mode == "Text")
                        .AutomationName("Copy MLIR selected decoded lines and artifact SHA"),
                    TextBlock("Lexical module/function markers (" + markers.Count +
                        ") · not semantic IDs").FontSize(11),
                    HStack(4,
                        Button("◀", () => setState(stored with {
                            MarkerPage = markerPage - 1
                        })).IsEnabled(markerPage > 0)
                            .AutomationName("Previous MLIR lexical marker page"),
                        TextBlock((markerPage + 1) + "/" +
                            OptimizationNavigationProjection.PageCount(markers.Count,
                                OptimizationNavigationProjection.MarkerRowsPerPage))
                            .FontSize(11),
                        Button("▶", () => setState(stored with {
                            MarkerPage = markerPage + 1
                        })).IsEnabled(markerPage + 1 <
                            OptimizationNavigationProjection.PageCount(markers.Count,
                                OptimizationNavigationProjection.MarkerRowsPerPage))
                            .AutomationName("Next MLIR lexical marker page")),
                    ForEach(visibleMarkers, marker =>
                        Button("L" + marker.Line + " · " +
                            UiSafetyPolicy.Preview(marker.Label, 60), () => Jump(marker.Line))
                            .AutomationName("Jump to lexical MLIR marker " + marker.Line)
                            .WithKey("marker:" + marker.Line))
                ).Padding(7))).Background(Theme.CardBackground).Grid(row: 0, column: 2)
            ).Grid(row: 1, column: 0),
            TextBlock((stored.Notice.Length > 0 ? stored.Notice + " · " : "") +
                "UI display only · no implicit EDA process, source resolver, pass execution or hardware proof.")
                .FontSize(11).Padding(5).Grid(row: 2, column: 0)).OnMount(grid => _syntaxTheme.Attach(grid, setHighlightTheme)).OnUnmount(_ => _syntaxTheme.Detach());
    }

    private static Element Field(string label, string? value) =>
        VStack(2,
            TextBlock(label).Bold().FontSize(11),
            TextBlock(UiSafetyPolicy.Preview(value ?? "Unavailable", 160))
                .FontSize(11).IsTextSelectionEnabled());

    private static Element NoHistory() =>
        TextBlock("Pass history unavailable: no admitted versioned execution journal, canonical per-pass input/output SHA pair, timing or completed waves. Producer contract required.")
            .FontSize(11).AutomationName("Pass history unavailable");

    private static Element CodeRows(IReadOnlyList<OptimizationTextLine> lines,
        ElementTheme? highlightTheme, int selected, Action<int> select) =>
        Border(ScrollView(VStack(2,
            ForEach(lines, line =>
                HStack(6,
                    Button(line.Number.ToString().PadLeft(5), () => select(line.Number))
                        .AutomationName("Select MLIR line " + line.Number +
                            " offset " + line.Offset +
                            (line.Partial ? " partial" : "")),
                    TextBlock(line.Number == selected ? "▶" : " ").Width(12),
                    CodeText(line.Text, 12, highlightTheme),
                    line.Partial ? TextBlock("… partial").FontSize(10) : Empty())
                    .WithKey("line:" + line.Number))
        ).Padding(6))).Background(Theme.CardBackground);

    private static Element DiffCell(OptimizationTextLine? line, ElementTheme? highlightTheme, string kind,
        int row, bool selected, Action select) =>
        HStack(4,
            Button((selected ? "▶ " : "") +
                (line?.Number.ToString() ?? "—"), select)
                .AutomationName("Select independent MLIR diff row " + row +
                    " " + kind + " " + (line?.Number.ToString() ?? "absent")),
            CodeText(line?.Text ?? "—", 11, highlightTheme),
            line?.Partial == true ? TextBlock("partial").FontSize(10) : Empty());

    private static Element CodeText(string text, int fontSize, ElementTheme? highlightTheme)
    {
        IReadOnlyList<MlirLexeme> lexemes = highlightTheme is ElementTheme.Light or ElementTheme.Dark
            ? MlirLexicalHighlight.Classify(text) : [];
        if (lexemes.Count == 0)
            return TextBlock(text.Length == 0 ? " " : text)
                .FontFamily("Cascadia Mono").FontSize(fontSize).IsTextSelectionEnabled();

        List<RichTextInline> inlines = [];
        int cursor = 0;
        bool dark = highlightTheme == ElementTheme.Dark;
        foreach (MlirLexeme token in lexemes)
        {
            if (cursor < token.Start)
                inlines.Add(Run(text[cursor..token.Start]));
            cursor = token.Start + token.Length;
            inlines.Add(Run(text[token.Start..cursor]).Foreground(ColorFor(token.Kind, dark)));
        }
        if (cursor < text.Length)
            inlines.Add(Run(text[cursor..]));

        return RichTextBlock([Paragraph(inlines.ToArray()).Margin(0)])
            .FontFamily("Cascadia Mono").FontSize(fontSize)
            .Set(block =>
            {
                block.TextWrapping = TextWrapping.NoWrap;
                block.IsTextSelectionEnabled = true;
            });
    }

    private static string ColorFor(MlirLexemeKind kind, bool dark) => kind switch
    {
        MlirLexemeKind.Comment => dark ? "#A2B78B" : "#456037",
        MlirLexemeKind.String => dark ? "#F7AC94" : "#9B321C",
        MlirLexemeKind.Operation => dark ? "#88BBFF" : "#17569C",
        MlirLexemeKind.Symbol => dark ? "#E9BBF7" : "#7A288F",
        MlirLexemeKind.Type => dark ? "#89DDD3" : "#0F655B",
        _ => dark ? "#F8CF80" : "#79521A"
    };
}
