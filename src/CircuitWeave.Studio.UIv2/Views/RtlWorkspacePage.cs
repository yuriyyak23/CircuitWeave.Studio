using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Schematic;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Tooling;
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

internal sealed record RtlUiState(
    RtlDocumentIdentity? Document, string Query = "", string GoTo = "",
    int Page = 0, int SelectedLine = 0, int SelectedColumn = 1,
    string Mode = "Code",
    string Notice = "", int SearchIndex = -1,
    RtlDocumentIdentity? CompareDocument = null, int DiffPage = 0,
    string? NetlistId = null, string? ModuleId = null, string? CellId = null,
    int NetlistPage = 0, int ProblemsPage = 0,
    int? SelectedNetBit = null, string BitInput = "", int BitPage = 0,
    bool InspectorOpen = false, bool ProblemsOpen = false, string ProblemsQuery = "",
    int PortPage = 0, string MarkerFilter = "", double ExplorerWidth = 240, int PhysicalMarkerLine = 0);

/// <summary>
/// Native read-only consumer of the admitted StudioWorkspaceLoader session.
/// All expensive I/O and JSON inspection are explicitly initiated, asynchronous
/// and epoch-guarded. No new parser, tool runner, verifier or artifact importer.
/// </summary>
internal sealed record RtlBitInspection(
    RtlNetlistLoaded Source, string ModuleId, int BitId, RtlNetBitDetail Detail);

internal sealed record RtlIndexedSearchCapture(
    RtlIndexedTextCapture Source, string Query, RtlIndexedSearchResult Result);

internal sealed record RtlVeribleRunCapture(StudioWorkspaceSession Session, long Revision,
    RtlDocumentIdentity Document, string ToolIdentity, VeribleLintResult Result);
internal sealed record RtlVeribleFormatCapture(StudioWorkspaceSession Session, long Revision,
    RtlDocumentIdentity Document, string ToolIdentity, VeribleFormatResult Result);
internal sealed record RtlIverilogCompileCapture(StudioWorkspaceSession Session, long Revision,
    RtlDocumentIdentity Document, string ToolIdentity, IverilogSyntaxCheckResult Result);

internal sealed class RtlWorkspacePage : Component<RtlPageProps>
{
    private CancellationTokenSource? _netlistRequest;
    private CancellationTokenSource? _bitRequest;
    private CancellationTokenSource? _textIndexRequest;
    private CancellationTokenSource? _textSearchRequest;
    private CancellationTokenSource? _veribleRequest;
    private CancellationTokenSource? _veribleFormatRequest;
    private CancellationTokenSource? _iverilogCompileRequest;

    private readonly SyntaxThemeObserver _syntaxTheme = new();
    private sealed record ExplorerDrag(UIElement Handle, uint PointerId, double Origin, double Width);
    private ExplorerDrag? _explorerDrag;

    private enum CodePalette { Plain, Light, Dark }

    public override Element Render()
    {
        (RtlUiState? stored, Action<RtlUiState>? setState) = UseState(new RtlUiState(null));
        (RtlNetlistLoaded? loaded, Action<RtlNetlistLoaded?>? setLoaded) = UseState<RtlNetlistLoaded?>(null);
        (string? netlistError, Action<string?>? setNetlistError) = UseState<string?>(null);
        (bool netlistBusy, Action<bool>? setNetlistBusy) = UseState(false);
        (RtlBitInspection? bitInspection, Action<RtlBitInspection?>? setBitInspection) =
            UseState<RtlBitInspection?>(null);
        (RtlIndexedTextCapture? indexed, Action<RtlIndexedTextCapture?>? setIndexed) =
            UseState<RtlIndexedTextCapture?>(null);
        (RtlIndexedSearchCapture? searched, Action<RtlIndexedSearchCapture?>? setSearched) =
            UseState<RtlIndexedSearchCapture?>(null);
        (bool searchBusy, Action<bool>? setSearchBusy) = UseState(false);
        (bool veribleBusy, Action<bool>? setVeribleBusy) = UseState(false);
        (RtlVeribleRunCapture? veribleCapture, Action<RtlVeribleRunCapture?>? setVeribleCapture) =
            UseState<RtlVeribleRunCapture?>(null);
        (bool veribleFormatBusy, Action<bool>? setVeribleFormatBusy) = UseState(false);
        (RtlVeribleFormatCapture? veribleFormatCapture, Action<RtlVeribleFormatCapture?>? setVeribleFormatCapture) =
            UseState<RtlVeribleFormatCapture?>(null);
        (bool iverilogBusy, Action<bool>? setIverilogBusy) = UseState(false);
        (RtlIverilogCompileCapture? iverilogCapture, Action<RtlIverilogCompileCapture?>? setIverilogCapture) =
            UseState<RtlIverilogCompileCapture?>(null);
        (string indexStatus, Action<string>? setIndexStatus) = UseState("NotRun");
        (CodePalette palette, Action<CodePalette> setPalette) = UseState(CodePalette.Plain);
        (bool compactPaths, Action<bool> setCompactPaths) = UseState(false);
        (double viewportWidth, Action<double> setViewportWidth) = UseState(1000d);
        ElementRef<TextBox> lineRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TextBox>();
        ElementRef<TextBox> searchRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.TextBox>();
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;

        IReadOnlyList<RtlArtifactDocument> documents = UseMemo(() =>
            RtlWorkspaceProjection.From(session, revision), session, revision);
        IReadOnlyList<RtlNetlistArtifact> netlists = UseMemo(() =>
            RtlNetlistProjection.Enumerate(session, revision), session, revision);

        UseEffect(() =>
        {
            _netlistRequest?.Cancel();
            _bitRequest?.Cancel();
            setBitInspection(null);
            setLoaded(null);
            setNetlistError(null);
            setNetlistBusy(false);
            return () =>
            {
                _netlistRequest?.Cancel();
                _bitRequest?.Cancel();
            };
        }, session, revision);

        // Stage entry may pick the first displayed document once. An existing
        // selection must match its exact digest and revision; never silently
        // fall back to an unrelated candidate after a publication changes.
        RtlArtifactDocument? selected = RtlArtifactSelection.Resolve(
            documents, session?.Project.ProjectId, revision, stored.Document,
            Props.Stale, allowInitialSelection: true);
        RtlUiState state = selected is not null && stored.Document == selected.Identity
            ? stored : new RtlUiState(selected?.Identity);
        bool stale = Props.Stale;
        ToolProfileSnapshot toolProfile = Props.ToolProfile ?? ToolProfileSnapshot.NotLoaded;
        string? veribleProfileIdentity = VeribleActionPolicy.ProfileIdentity(toolProfile);
        string? veribleFormatProfileIdentity = VeribleActionPolicy.FormatProfileIdentity(toolProfile);
        string? iverilogProfileIdentity = IverilogActionPolicy.ProfileIdentity(toolProfile);
        bool anyRtlToolBusy = RtlToolActionConcurrencyPolicy.IsBusy(
            veribleBusy, veribleFormatBusy, iverilogBusy);
        string? rtlReadinessReason = RtlToolActionConcurrencyPolicy.ReadinessReason(
            Props.ToolsLoading, anyRtlToolBusy);
        bool canRunVerible = Props.RunVeribleLint is not null &&
            VeribleActionPolicy.CanRun(toolProfile, Props.ToolsLoading,
                currentWorkspace: session is not null && !stale,
                stale, anyRtlToolBusy, session, revision, selected);
        bool canFormatVerible = Props.RunVeribleFormat is not null &&
            VeribleActionPolicy.CanFormat(toolProfile, Props.ToolsLoading,
                currentWorkspace: session is not null && !stale,
                stale, anyRtlToolBusy, session, revision, selected);
        string? iverilogSourceBlockReason = IverilogActionPolicy.SourceBlockReason(selected);
        bool canRunIverilog = Props.RunIverilogCompileCheck is not null &&
            IverilogActionPolicy.CanRun(toolProfile, Props.ToolsLoading,
                currentWorkspace: session is not null && !stale,
                stale, anyRtlToolBusy, session, revision, selected);
        RtlVeribleRunCapture? currentVeribleCapture = veribleCapture is not null &&
            ReferenceEquals(veribleCapture.Session, session) && veribleCapture.Revision == revision &&
            veribleCapture.Document == selected?.Identity &&
            string.Equals(veribleCapture.ToolIdentity, veribleProfileIdentity, StringComparison.Ordinal) &&
            !stale ? veribleCapture : null;
        RtlVeribleFormatCapture? currentVeribleFormatCapture = veribleFormatCapture is not null &&
            ReferenceEquals(veribleFormatCapture.Session, session) && veribleFormatCapture.Revision == revision &&
            veribleFormatCapture.Document == selected?.Identity &&
            string.Equals(veribleFormatCapture.ToolIdentity, veribleFormatProfileIdentity, StringComparison.Ordinal) &&
            !stale ? veribleFormatCapture : null;
        RtlIverilogCompileCapture? currentIverilogCapture = iverilogCapture is not null &&
            ReferenceEquals(iverilogCapture.Session, session) && iverilogCapture.Revision == revision &&
            iverilogCapture.Document == selected?.Identity &&
            string.Equals(iverilogCapture.ToolIdentity, iverilogProfileIdentity, StringComparison.Ordinal) &&
            !stale ? iverilogCapture : null;

        UseEffect(() =>
        {
            _veribleRequest?.Cancel();
            _veribleRequest = null;
            setVeribleBusy(false);
            setVeribleCapture(null);
            _veribleFormatRequest?.Cancel();
            _veribleFormatRequest = null;
            setVeribleFormatBusy(false);
            setVeribleFormatCapture(null);
            _iverilogCompileRequest?.Cancel();
            _iverilogCompileRequest = null;
            setIverilogBusy(false);
            setIverilogCapture(null);
            return () =>
            {
                _veribleRequest?.Cancel();
                _veribleFormatRequest?.Cancel();
                _iverilogCompileRequest?.Cancel();
            };
        }, session, revision, stale, selected?.Identity, veribleProfileIdentity,
            veribleFormatProfileIdentity, iverilogProfileIdentity, Props.ToolsLoading);

        async Task RunVeribleLintAsync()
        {
            if (!canRunVerible || session is null || selected is null ||
                Props.RunVeribleLint is not { } runVerible || veribleProfileIdentity is null)
                return;
            if (_veribleRequest is not null || _veribleFormatRequest is not null ||
                _iverilogCompileRequest is not null) return;
            CancellationTokenSource request = new CancellationTokenSource();
            _veribleRequest = request;
            setVeribleCapture(null);
            setVeribleBusy(true);
            try
            {
                VeribleLintResult result = await runVerible(session, revision,
                    selected.Identity, request.Token);
                if (!request.IsCancellationRequested && ReferenceEquals(Props.Session, session) &&
                    Props.Revision == revision && !Props.Stale &&
                    string.Equals(VeribleActionPolicy.ProfileIdentity(
                        Props.ToolProfile ?? ToolProfileSnapshot.NotLoaded), veribleProfileIdentity,
                        StringComparison.Ordinal))
                    setVeribleCapture(new(session, revision, selected.Identity,
                        veribleProfileIdentity, result));
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (OperationCanceledException)
            {
                if (!request.IsCancellationRequested)
                    setVeribleCapture(new(session, revision, selected.Identity, veribleProfileIdentity,
                        new VeribleLintResult(ToolRunStatus.Cancelled,
                            "Cancelled: Verible host stopped the request.")));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
            {
                if (!request.IsCancellationRequested)
                    setVeribleCapture(new(session, revision, selected.Identity, veribleProfileIdentity,
                        new VeribleLintResult(ToolRunStatus.Blocked,
                            "Blocked: Verible action failed (" + ex.GetType().Name + ").")));
            }
            finally
            {
                if (ReferenceEquals(_veribleRequest, request))
                {
                    _veribleRequest = null;
                    setVeribleBusy(false);
                }
                request.Dispose();
            }
        }
        async Task RunVeribleFormatAsync()
        {
            if (!canFormatVerible || session is null || selected is null ||
                Props.RunVeribleFormat is not { } runFormat || veribleFormatProfileIdentity is null)
                return;
            if (_veribleRequest is not null || _veribleFormatRequest is not null ||
                _iverilogCompileRequest is not null) return;
            CancellationTokenSource request = new CancellationTokenSource();
            _veribleFormatRequest = request;
            setVeribleFormatCapture(null);
            setVeribleFormatBusy(true);
            try
            {
                VeribleFormatResult result = await runFormat(session, revision,
                    selected.Identity, request.Token);
                if (!request.IsCancellationRequested && ReferenceEquals(Props.Session, session) &&
                    Props.Revision == revision && !Props.Stale &&
                    string.Equals(VeribleActionPolicy.FormatProfileIdentity(
                        Props.ToolProfile ?? ToolProfileSnapshot.NotLoaded), veribleFormatProfileIdentity,
                        StringComparison.Ordinal))
                    setVeribleFormatCapture(new(session, revision, selected.Identity,
                        veribleFormatProfileIdentity, result));
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (OperationCanceledException)
            {
                if (!request.IsCancellationRequested)
                    setVeribleFormatCapture(new(session, revision, selected.Identity, veribleFormatProfileIdentity,
                        new VeribleFormatResult(ToolRunStatus.Cancelled,
                            "Cancelled: Verible formatter stopped.")));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
            {
                if (!request.IsCancellationRequested)
                    setVeribleFormatCapture(new(session, revision, selected.Identity, veribleFormatProfileIdentity,
                        new VeribleFormatResult(ToolRunStatus.Blocked,
                            "Blocked: Verible formatter failed (" + ex.GetType().Name + ").")));
            }
            finally
            {
                if (ReferenceEquals(_veribleFormatRequest, request))
                {
                    _veribleFormatRequest = null;
                    setVeribleFormatBusy(false);
                }
                request.Dispose();
            }
        }
        async Task RunIverilogCompileCheckAsync()
        {
            if (!canRunIverilog || session is null || selected is null ||
                Props.RunIverilogCompileCheck is not { } runCheck || iverilogProfileIdentity is null ||
                _iverilogCompileRequest is not null || _veribleRequest is not null || _veribleFormatRequest is not null)
                return;
            CancellationTokenSource request = new CancellationTokenSource();
            _iverilogCompileRequest = request;
            setIverilogCapture(null);
            setIverilogBusy(true);
            try
            {
                IverilogSyntaxCheckResult result = await runCheck(session, revision,
                    selected.Identity, request.Token);
                if (!request.IsCancellationRequested && ReferenceEquals(Props.Session, session) &&
                    Props.Revision == revision && !Props.Stale &&
                    string.Equals(IverilogActionPolicy.ProfileIdentity(
                        Props.ToolProfile ?? ToolProfileSnapshot.NotLoaded), iverilogProfileIdentity,
                        StringComparison.Ordinal))
                    setIverilogCapture(new(session, revision, selected.Identity, iverilogProfileIdentity, result));
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (OperationCanceledException)
            {
                if (!request.IsCancellationRequested)
                    setIverilogCapture(new(session, revision, selected.Identity, iverilogProfileIdentity,
                        new IverilogSyntaxCheckResult(ToolRunStatus.Cancelled, "Cancelled: Icarus host stopped.")));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
            {
                if (!request.IsCancellationRequested)
                    setIverilogCapture(new(session, revision, selected.Identity, iverilogProfileIdentity,
                        new IverilogSyntaxCheckResult(ToolRunStatus.Blocked,
                            "Blocked: Icarus compile-only action failed (" + ex.GetType().Name + ").")));
            }
            finally
            {
                if (ReferenceEquals(_iverilogCompileRequest, request))
                { _iverilogCompileRequest = null; setIverilogBusy(false); }
                request.Dispose();
            }
        }
        RtlProblemsPage? problems = UseMemo(
            () => state.ProblemsOpen
                ? RtlProblems.Query(session, stale, state.ProblemsQuery, state.ProblemsPage) : null,
            session, revision, stale, state.ProblemsOpen, state.ProblemsQuery, state.ProblemsPage);
        RtlTextProjection? code = UseMemo(
            () => selected?.CanDisplay == true ? RtlTextProjection.Create(selected.Text) : null,
            selected?.Identity, selected?.Text);
        // The first, bounded prefix is available immediately. Build the index
        // over the admitted full preview off-dispatcher. Never re-open an RTL path.
        UseEffect(() =>
        {
            _textIndexRequest?.Cancel();
            _textSearchRequest?.Cancel();
            setIndexed(null);
            setSearched(null);
            setSearchBusy(false);
            setIndexStatus(session is null ? "NoProject" : Props.Stale ? "Stale" :
                selected?.CanDisplay != true ? "Blocked" : "Indexing");
            if (session is null || selected?.CanDisplay != true || Props.Stale)
                return () =>
                {
                    _textIndexRequest?.Cancel();
                    _textSearchRequest?.Cancel();
                };
            RtlArtifactDocument document = selected;
            CancellationTokenSource request = new CancellationTokenSource();
            _textIndexRequest = request;
            async Task BuildIndexAsync()
            {
                try
                {
                    RtlIndexedTextProjection projection = await Task.Run(
                        () => RtlIndexedTextProjection.Build(document, request.Token),
                        request.Token);
                    if (!request.IsCancellationRequested &&
                        ReferenceEquals(_textIndexRequest, request) &&
                        ReferenceEquals(Props.Session, session) &&
                        Props.Revision == revision && !Props.Stale)
                    {
                        setIndexed(new RtlIndexedTextCapture(
                            session, revision, document.Identity, projection));
                        setIndexStatus("Indexed");
                    }
                }
                catch (OperationCanceledException) when (request.IsCancellationRequested) { }
                catch (InvalidDataException)
                {
                    // The original 65k prefix remains a safe, explicitly partial fallback.
                    if (!request.IsCancellationRequested &&
                        ReferenceEquals(_textIndexRequest, request) &&
                        ReferenceEquals(Props.Session, session) && Props.Revision == revision)
                        setIndexStatus("Blocked");
                }
                finally
                {
                    if (ReferenceEquals(_textIndexRequest, request))
                        _textIndexRequest = null;
                    request.Dispose();
                }
            }
            _ = BuildIndexAsync();
            return () =>
            {
                if (ReferenceEquals(_textIndexRequest, request))
                    _textIndexRequest?.Cancel();
                _textSearchRequest?.Cancel();
            };
        }, session, revision, selected?.Identity, selected?.Text, Props.Stale);

        RtlIndexedTextCapture? full = indexed is not null &&
            indexed.IsCurrent(session, revision, selected?.Identity, Props.Stale)
                ? indexed : null;
        int pageCount = full?.Index.Pages ?? code?.Pages ?? 1;
        int page = Math.Clamp(state.Page, 0, pageCount - 1);
        int lineCount = full?.Index.LineCount ?? code?.Lines.Count ?? 0;
        bool textPartial = full?.Index.Partial ?? code?.Partial ?? false;
        RtlIndexedTextPage? window = full?.Index.Page(page, state.SelectedLine, state.SelectedColumn);
        RtlIndexedSearchCapture? fullSearch = searched is not null &&
            full is not null && ReferenceEquals(searched.Source, full) &&
            string.Equals(searched.Query, state.Query, StringComparison.Ordinal)
                ? searched : null;
        IReadOnlyList<RtlTextHit> prefixHits = UseMemo(
            () => code?.Search(state.Query) ?? [], code, state.Query);
        IReadOnlyList<RtlTextHit> hits = fullSearch?.Result.Hits ?? prefixHits;
        IReadOnlyList<RtlTextMarker> prefixMarkers = UseMemo(
            () => code?.TextMarkers() ?? [], code);
        IReadOnlyList<RtlTextMarker> markers = full?.Index.Markers ?? prefixMarkers;
        RtlTextMarker? chosenMarker = markers.FirstOrDefault(m => m.Line == state.PhysicalMarkerLine);
        RtlPhysicalHandoff? physicalHint = RtlPhysicalHandoff.Capture(session, revision, selected?.Identity, chosenMarker, stale);
        RtlArtifactDocument? comparison = documents.FirstOrDefault(
            d => d.Identity == state.CompareDocument && d.CanDisplay && d.Identity != selected?.Identity);
        comparison ??= documents.FirstOrDefault(
            d => d.CanDisplay && d.Identity != selected?.Identity);
        RtlTextDiff? diff = UseMemo(() =>
            state.Mode == "Diff" && selected?.CanDisplay == true && comparison is not null
                ? RtlDiffProjection.Compare(selected, comparison) : null,
            selected?.Identity, comparison?.Identity, state.Mode);
        int diffPage = Math.Clamp(state.DiffPage, 0, (diff?.Pages ?? 1) - 1);
        RtlNetlistArtifact? chosenNetlist = netlists.FirstOrDefault(x =>
            x.Identity.ArtifactId == state.NetlistId) ?? netlists.FirstOrDefault();
        RtlNetlistLoaded? exactNetlist = loaded is not null && loaded.IsCurrent(session, revision, Props.Stale) &&
            loaded.Artifact.Identity == chosenNetlist?.Identity ? loaded : null;
        SchematicSnapshot? schematic = exactNetlist?.Snapshot;
        SchematicModule? module = schematic?.Modules.FirstOrDefault(x => x.Id == state.ModuleId) ??
            schematic?.Modules.FirstOrDefault(x => x.Name == schematic.TopModule);
        SchematicCell? cell = module?.Cells.FirstOrDefault(x => x.Id == state.CellId);
        RtlModuleBitIndex? bitIndex = exactNetlist?.Connectivity?.Find(module?.Id);
        int bitPage = Math.Clamp(state.BitPage, 0, (bitIndex?.Pages ?? 1) - 1);
        RtlBitInspection? selectedBit = bitInspection is not null &&
            ReferenceEquals(bitInspection.Source, exactNetlist) &&
            bitInspection.ModuleId == module?.Id &&
            bitInspection.BitId == state.SelectedNetBit ? bitInspection : null;
        int netlistPage = Math.Clamp(state.NetlistPage, 0,
            Math.Max(0, ((module?.Cells.Count ?? 0) - 1) / 30));

        void Jump(int line, bool fromMarker = false)
        {
            if (code is null || line < 1 || line > lineCount) return;
            setState(state with
            {
                Page = (line - 1) / RtlTextProjection.LinesPerPage,
                SelectedLine = line, SelectedColumn = 1,
                Mode = "Code", PhysicalMarkerLine = fromMarker ? line : 0, Notice = "Decoded preview line " + line
            });
        }

        void GoToLine()
        {
            if (code is not null &&
                int.TryParse(state.GoTo, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int line) &&
                line >= 1 && line <= lineCount)
                Jump(line);
            else setState(state with { Notice = "Line outside decoded capture." });
        }

        void Find(bool backward)
        {
            if (hits.Count == 0)
            {
                setState(state with { Notice = full is null
                    ? "No match in bounded preview prefix."
                    : fullSearch is null ? "Click Search all to scan admitted preview."
                    : "No literal match in indexed admitted preview." });
                return;
            }
            int next = backward
                ? (state.SearchIndex <= 0 ? hits.Count - 1 : state.SearchIndex - 1)
                : (state.SearchIndex + 1) % hits.Count;
            RtlTextHit hit = hits[next];
            setState(state with
            {
                SearchIndex = next, SelectedLine = hit.Line,
                SelectedColumn = hit.Column,
                Page = (hit.Line - 1) / RtlTextProjection.LinesPerPage,
                Mode = "Code", Notice = "Match " + (next + 1) + "/" + hits.Count +
                    " · line " + hit.Line + ":" + hit.Column
            });
        }

        async Task SearchAllAsync()
        {
            if (full is null || string.IsNullOrWhiteSpace(state.Query) ||
                state.Query.Length > 128 || Props.Stale)
            {
                setState(state with { Notice = "Full text search requires a current indexed preview and a query." });
                return;
            }
            _textSearchRequest?.Cancel();
            CancellationTokenSource request = new CancellationTokenSource();
            _textSearchRequest = request;
            setSearched(null);
            setSearchBusy(true);
            setState(state with { SearchIndex = -1 });
            RtlIndexedTextCapture capture = full;
            string query = state.Query;
            try
            {
                RtlIndexedSearchResult result = await Task.Run(
                    () => capture.Index.Search(query, request.Token), request.Token);
                if (!request.IsCancellationRequested &&
                    ReferenceEquals(_textSearchRequest, request) &&
                    capture.IsCurrent(Props.Session, Props.Revision,
                        selected?.Identity, Props.Stale))
                    setSearched(new RtlIndexedSearchCapture(capture, query, result));
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            finally
            {
                if (ReferenceEquals(_textSearchRequest, request))
                {
                    _textSearchRequest = null;
                    setSearchBusy(false);
                }
                request.Dispose();
            }
        }

        void CopyVisible()
        {
            if (code is null || selected is null) return;
            try
            {
                DataPackage clipboard = new DataPackage();
                clipboard.SetText("// CANDIDATE / UNQUALIFIED · displayed line windows, not original bytes\n" +
                    (window?.VisibleText ?? code.CopyDisplayedPage(page)));
                Clipboard.SetContent(clipboard);
                setState(state with { Notice = "Copied displayed line windows; not original bytes." });
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
                InvalidOperationException or UnauthorizedAccessException)
            {
                setState(state with { Notice = "Clipboard unavailable: " + ex.GetType().Name });
            }
        }

        async Task InspectNetlistAsync()
        {
            if (session is null || Props.Stale || chosenNetlist?.IsAvailable != true ||
                _netlistRequest is not null)
            {
                setNetlistError("Blocked: current, unique, inspected netlist is required.");
                return;
            }
            CancellationTokenSource request = new CancellationTokenSource();
            _netlistRequest = request;
            setNetlistBusy(true);
            _bitRequest?.Cancel();
            setBitInspection(null);
            setNetlistError(null);
            setLoaded(null);
            try
            {
                RtlNetlistArtifact candidate = chosenNetlist;
                RtlNetlistLoaded result = await Task.Run(
                    () => RtlNetlistProjection.InspectAsync(session, revision, candidate,
                        request.Token), request.Token);
                if (!request.IsCancellationRequested &&
                    ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                    !Props.Stale && result.IsCurrent(Props.Session, Props.Revision, Props.Stale))
                {
                    setLoaded(result);
                    setState(state with
                    {
                        Mode = "Netlist", NetlistId = candidate.Identity.ArtifactId,
                        ModuleId = null, CellId = null, NetlistPage = 0, PortPage = 0,
                        SelectedNetBit = null, BitInput = "", BitPage = 0,
                        Notice = "Digest-bound Yosys topology; candidate only."
                    });
                }
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception ex) when (ex is InvalidDataException or IOException or
                UnauthorizedAccessException or ArgumentException or NotSupportedException or
                UnsupportedYosysNetlistException)
            {
                if (!request.IsCancellationRequested &&
                    ReferenceEquals(Props.Session, session) && Props.Revision == revision)
                    setNetlistError("Blocked: " + UiSafetyPolicy.Preview(ex.Message, 190));
            }
            finally
            {
                if (ReferenceEquals(_netlistRequest, request))
                {
                    _netlistRequest = null;
                    setNetlistBusy(false);
                }
                request.Dispose();
            }
        }

        async Task InspectBitAsync(int bitId)
        {
            if (exactNetlist is null || module is null || bitIndex is null || Props.Stale ||
                !bitIndex.TryFind(bitId, out _))
            {
                setBitInspection(null);
                setState(state with
                {
                    SelectedNetBit = null,
                    Notice = "Blocked: bit ID is absent in this exact netlist module."
                });
                return;
            }
            _bitRequest?.Cancel();
            CancellationTokenSource request = new CancellationTokenSource();
            _bitRequest = request;
            setBitInspection(null);
            setState(state with
            {
                SelectedNetBit = bitId, BitInput = bitId.ToString(),
                BitPage = bitIndex.PageOf(bitId),
                Notice = "Inspecting module-local bit #" + bitId
            });
            try
            {
                RtlNetBitDetail detail = await Task.Run(
                    () => bitIndex.Inspect(bitId, request.Token), request.Token);
                if (!request.IsCancellationRequested && ReferenceEquals(_bitRequest, request) &&
                    ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                    !Props.Stale && exactNetlist.IsCurrent(Props.Session, Props.Revision, Props.Stale))
                    setBitInspection(new RtlBitInspection(exactNetlist, module.Id, bitId, detail));
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
            {
                if (!request.IsCancellationRequested && ReferenceEquals(_bitRequest, request))
                    setState(state with { SelectedNetBit = null,
                        Notice = "Blocked: " + UiSafetyPolicy.Preview(ex.Message, 100) });
            }
            finally
            {
                if (ReferenceEquals(_bitRequest, request))
                    _bitRequest = null;
                request.Dispose();
            }
        }

        Element ReadOnlyText(string text, string description, double height = 730,
            bool gutter = false)
        {
            // The DSL requires a change callback, but this published-source viewer
            // deliberately ignores edits and immediately marks the native control read-only.
#pragma warning disable REACTOR_HOOKS_011
            TextBoxElement viewer = TextBox(text, _ => { }).AutomationName(description);
#pragma warning restore REACTOR_HOOKS_011
            return viewer
                .Set(box =>
                {
                    box.IsReadOnly = true;
                    box.AcceptsReturn = true;
                    box.TextWrapping = TextWrapping.NoWrap;
                })
                .IsTabStop(!gutter)
                .FontFamily("Cascadia Mono").FontSize(13).Height(height);
        }

        Element CodeSurface()
        {
            if (code is null)
                return WorkspaceChrome.Empty("RTL preview blocked",
                    Props.Stale ? "Stale publication: RTL text is disabled until a current snapshot is admitted." :
                    selected?.UnavailableReason ?? (stored.Document is not null
                        ? "Unbound RTL selection: no fallback to another artifact or revision."
                        : "No exact inspected UTF-8 preview."));
            IReadOnlyList<RtlDisplayLine> lines = window is not null
                ? window.Lines
                : code.Page(page);
            string gutter = string.Join("\n", lines.Select(x =>
                x.Number == state.SelectedLine ? ">" + x.Number.ToString().PadLeft(4) :
                    " " + x.Number.ToString().PadLeft(4)));
            string text = window?.VisibleText ?? code.CopyDisplayedPage(page);
            if (palette != CodePalette.Plain || compactPaths)
            {
                RichTextParagraph[] numbers = lines.Select(line => Paragraph(Run(
                    (line.Number == state.SelectedLine ? ">" : " ") + line.Number.ToString().PadLeft(6)))
                    .Margin(0)).ToArray();
                RichTextParagraph[] syntax = lines.Select(line => Paragraph(
                    (compactPaths ? RtlCommentPathDisplay.CompactRuns(RtlSyntaxColoring.Runs(line)) :
                        RtlSyntaxColoring.Runs(line))
                    .Select(run => palette == CodePalette.Plain ? Run(run.Text) : Paint(run, palette)).ToArray())
                    .Margin(0)).ToArray();

                return ScrollView(Grid(
                    columns: [GridSize.Px(68), GridSize.Auto],
                    rows: [GridSize.Auto],
                    CodeText(numbers, false, "RTL line-number gutter").Grid(row: 0, column: 0),
                    CodeText(syntax, !compactPaths, compactPaths
                        ? "Compact comment paths; text selection disabled; Copy page uses original text"
                        : "Read-only selectable RTL text").Grid(row: 0, column: 1)
                )).ContentOrientation(ScrollingContentOrientation.Both)
                    .HorizontalScrollMode(ScrollingScrollMode.Enabled)
                    .VerticalScrollMode(ScrollingScrollMode.Enabled)
                    .AutomationName(compactPaths ? "RTL compact comment path view; selection disabled" :
                        "RTL syntax-color page with native text selection");
            }

            // Both native controls have identical font/line layout and are scrolled
            // by ONE outer ScrollView; the main text remains selectable/caret-aware.
            return ScrollView(Grid(
                columns: [GridSize.Px(68), GridSize.Star()],
                rows: [GridSize.Auto],
                ReadOnlyText(gutter, "RTL line-number gutter", 740, gutter: true)
                    .Grid(row: 0, column: 0),
                ReadOnlyText(text, "Read-only selectable RTL text. Use native selection and Ctrl+C.", 740)
                    .Grid(row: 0, column: 1)
            )).AutomationName("RTL code page with line gutter and selectable contiguous decoded text");
        }

        Element DiffSurface()
        {
            if (diff is null)
                return WorkspaceChrome.Empty("Two exact RTL documents required",
                    "Select two different digest-bound SystemVerilog artifacts from the accepted snapshot. " +
                    "Cross-revision comparison requires separate accepted-document tabs.");
            IReadOnlyList<RtlDiffRow> lines = diff.Page(diffPage);
            string leftText = string.Join("\n", lines.Select(x =>
                (x.LeftLine?.ToString().PadLeft(4) ?? "   -") + " " +
                (x.Kind == "Same text" ? " " : "!") + " " + x.Left));
            string rightText = string.Join("\n", lines.Select(x =>
                (x.RightLine?.ToString().PadLeft(4) ?? "   -") + " " +
                (x.Kind == "Same text" ? " " : "!") + " " + x.Right));
            return Grid(columns: [GridSize.Star(), GridSize.Star()],
                rows: [GridSize.Auto, GridSize.Star()],
                TextBlock("LEFT · " + UiSafetyPolicy.Preview(selected!.Identity.ArtifactId, 32) +
                    " · " + selected.Identity.Sha256[..12]).FontSize(12).Bold()
                    .Grid(row: 0, column: 0),
                TextBlock("RIGHT · " + UiSafetyPolicy.Preview(comparison!.Identity.ArtifactId, 32) +
                    " · " + comparison.Identity.Sha256[..12]).FontSize(12).Bold()
                    .Grid(row: 0, column: 1),
                ScrollView(ReadOnlyText(leftText, "Left independent RTL diff text"))
                    .Grid(row: 1, column: 0),
                ScrollView(ReadOnlyText(rightText, "Right independent RTL diff text"))
                    .Grid(row: 1, column: 1));
        }

        Element NetlistSurface()
        {
            if (chosenNetlist is null)
                return WorkspaceChrome.Empty("Netlist NotRun",
                    "No accepted YosysNetlist artifact. Opening RTL does not start synthesis.");
            if (!chosenNetlist.IsAvailable || schematic is null)
                return WorkspaceChrome.Empty("Netlist not displayed",
                    chosenNetlist.BlockReason ?? netlistError ??
                    "Choose Inspect netlist to re-read and validate pinned JSON bytes.");
            if (module is null)
                return WorkspaceChrome.Empty("Netlist Blocked", "No admissible module in parsed snapshot.");
            SchematicCell[] cells = module.Cells.Skip(netlistPage * 30).Take(30).ToArray();
            IReadOnlyList<RtlNetBitRow> shownBits = bitIndex?.Page(bitPage) ?? [];
            RtlNetlistPortPage ports = RtlNetlistProjection.PagePorts(module, state.PortPage);
            return Grid(columns: [GridSize.Px(172), GridSize.Star(), GridSize.Px(275)],
                rows: [GridSize.Star()],
                Border(ScrollView(VStack(6,
                    TextBlock("MODULE HIERARCHY · structural").Bold(),
                    ForEach(schematic.Modules, m =>
                        Button((m.IsTop ? "TOP · " : "") +
                            UiSafetyPolicy.Preview(m.Name, 48),
                            () =>
                            {
                                _bitRequest?.Cancel();
                                setBitInspection(null);
                                setState(state with
                                {
                                    ModuleId = m.Id, CellId = null, NetlistPage = 0, PortPage = 0,
                                    SelectedNetBit = null, BitInput = "", BitPage = 0
                                });
                            }).WithKey(m.Id)),
                    TextBlock("No RTL↔netlist source association is asserted.").FontSize(11)
                ).Padding(8))).Background(Theme.CardBackground).Grid(row: 0, column: 0),
                Border(ScrollView(VStack(8,
                    TextBlock(module.Name + " · " + module.Ports.Count + " ports · " +
                        module.Nets.Count + " nets · " + module.Cells.Count + " cells")
                        .Bold().FontSize(17),
                    TextBlock("PORTS · admitted JSON bit identifiers").Bold(),
                    ForEach(ports.Ports, p =>
                        TextBlock(UiSafetyPolicy.Preview(p.Vector.Name, 70) + " · " +
                            p.Direction + " · " + p.Vector.Width + " bits · " +
                            Bits(p.Vector.Bits)).FontFamily("Cascadia Mono").FontSize(12)
                            .WithKey(p.Id)),
                    ports.PageCount > 1
                        ? HStack(8,
                            Button("◀ Ports", () => setState(state with { PortPage = ports.Index - 1 }))
                                .IsEnabled(ports.Index > 0)
                                .AutomationName("Previous page of netlist ports"),
                            TextBlock("Port page " + (ports.Index + 1) + "/" + ports.PageCount),
                            Button("Ports ▶", () => setState(state with { PortPage = ports.Index + 1 }))
                                .IsEnabled(ports.Index + 1 < ports.PageCount)
                                .AutomationName("Next page of netlist ports"))
                        : Empty(),
                    TextBlock("CELLS · select for exact pin connectivity").Bold(),
                    ForEach(cells, c => Button(
                        UiSafetyPolicy.Preview(c.Name, 45) + " · " +
                        UiSafetyPolicy.Preview(c.Type, 35),
                        () => setState(state with { CellId = c.Id }))
                        .WithKey(c.Id)),
                    HStack(8,
                        Button("◀ Cells", () => setState(state with { NetlistPage = netlistPage - 1 }))
                            .IsEnabled(netlistPage > 0),
                        TextBlock("Cell page " + (netlistPage + 1) + "/" +
                            Math.Max(1, (module.Cells.Count + 29) / 30)),
                        Button("Cells ▶", () => setState(state with { NetlistPage = netlistPage + 1 }))
                            .IsEnabled((netlistPage + 1) * 30 < module.Cells.Count)
                    ),
                    cell is null ? TextBlock("Select a cell to inspect pins and module-local bits.") :
                        VStack(5,
                            TextBlock("PINS · " + cell.Name + " · " + cell.Type).Bold(),
                            ForEach(cell.Pins, pin =>
                                TextBlock(pin.Direction + " " + pin.Name + " → " +
                                    Bits(pin.Bits)).FontFamily("Cascadia Mono")
                                    .FontSize(12).WithKey(pin.Id))),
                    TextBlock("NET LABELS · first 48 (not connectivity proof)").Bold(),
                    ForEach(module.Nets.Take(48), n =>
                        TextBlock(UiSafetyPolicy.Preview(n.Vector.Name, 65) + " → " +
                            Bits(n.Vector.Bits)).FontFamily("Cascadia Mono")
                            .FontSize(12).WithKey(n.Id)),
                    module.Nets.Count > 48
                        ? TextBlock("Further net labels not shown; no completeness claim.") : Empty()
                ).Padding(10))).Background(Theme.CardBackground).Grid(row: 0, column: 1),
                Border(ScrollView(VStack(7,
                    TextBlock("BIT CONNECTIVITY").Bold().FontSize(12),
                    TextBlock("Numeric IDs scoped to module " +
                        UiSafetyPolicy.Preview(module.Name, 36)).FontSize(11),
                    HStack(5,
                        TextBox(state.BitInput, value => setState(state with
                        {
                            BitInput = value.Length > 10 ? value[..10] : value
                        }), placeholderText: "Bit #").Width(90)
                            .AutomationName("Exact Yosys module-local numeric bit ID"),
                        Button("Locate", () =>
                        {
                            if (bitIndex is not null &&
                                bitIndex.TryFind(state.BitInput, out RtlNetBitRow? found) &&
                                found is not null)
                                _ = InspectBitAsync(found.Id);
                            else
                            {
                                _bitRequest?.Cancel();
                                setBitInspection(null);
                                setState(state with
                                {
                                    SelectedNetBit = null,
                                    Notice = "Unmapped numeric bit in selected Yosys module."
                                });
                            }
                        }).IsEnabled(bitIndex is not null &&
                            state.BitInput.Length is > 0 and <= 10)
                            .AutomationName("Inspect exact numeric bit in selected module")
                    ),
                    TextBlock(bitIndex is null
                        ? "No admitted numeric bit index."
                        : bitIndex.BitCount + " numeric bits · " + bitIndex.Pages +
                            " bounded pages · constants excluded")
                        .FontSize(11).Opacity(0.75),
                    ForEach(shownBits, b =>
                        Button("#" + b.Id + "  ·  " + b.Endpoints +
                            " endpoints  ·  " + b.AliasReferences + " aliases",
                            () => { _ = InspectBitAsync(b.Id); })
                            .AutomationName("Inspect module-local Yosys bit " + b.Id)
                            .WithKey("bit:" + b.Id)),
                    HStack(5,
                        Button("◀ Bits", () => setState(state with
                            { BitPage = bitPage - 1 })).IsEnabled(bitIndex is not null &&
                                bitPage > 0),
                        TextBlock((bitPage + 1) + "/" + (bitIndex?.Pages ?? 1))
                            .FontSize(11),
                        Button("Bits ▶", () => setState(state with
                            { BitPage = bitPage + 1 })).IsEnabled(bitIndex is not null &&
                                bitPage + 1 < bitIndex.Pages)
                    ),
                    selectedBit is null
                        ? TextBlock(state.SelectedNetBit is null
                            ? "Select a numbered bit to inspect exact endpoints."
                            : "Checking selected bit connectivity…")
                            .FontSize(11).Opacity(0.75)
                        : VStack(5,
                            TextBlock("BIT #" + selectedBit.BitId + " · " +
                                selectedBit.Detail.Bit.Endpoints + " endpoints")
                                .Bold().FontSize(13),
                            TextBlock(selectedBit.Detail.Bit.PortReferences + " port references · " +
                                selectedBit.Detail.Bit.PinReferences + " cell-pin references · " +
                                selectedBit.Detail.Bit.AliasReferences + " net aliases")
                                .FontSize(11),
                            TextBlock("PORT / CELL-PIN ENDPOINTS").Bold().FontSize(10),
                            selectedBit.Detail.Endpoints.Count == 0
                                ? TextBlock("No port or cell-pin endpoint for this bit.")
                                    .FontSize(11) : Empty(),
                            ForEach(selectedBit.Detail.Endpoints.Select((label, i) => (label, i)),
                                entry => TextBlock(UiSafetyPolicy.Preview(entry.label, 105))
                                    .IsTextSelectionEnabled().FontSize(11)
                                    .WithKey("endpoint:" + entry.i)),
                            selectedBit.Detail.EndpointPreviewPartial
                                ? TextBlock("Endpoint preview bounded; more endpoints exist.")
                                    .FontSize(11) : Empty(),
                            TextBlock("NET ALIASES").Bold().FontSize(10),
                            selectedBit.Detail.Aliases.Count == 0
                                ? TextBlock("No named alias on this numeric bit.").FontSize(11)
                                : Empty(),
                            ForEach(selectedBit.Detail.Aliases.Select((label, i) => (label, i)),
                                entry => TextBlock(UiSafetyPolicy.Preview(entry.label, 105))
                                    .IsTextSelectionEnabled().FontSize(11)
                                    .WithKey("alias:" + entry.i)),
                            selectedBit.Detail.AliasPreviewPartial
                                ? TextBlock("Alias preview bounded; more aliases exist.")
                                    .FontSize(11) : Empty(),
                            TextBlock("Module-local structural observation only; no RTL, HWIR or proof link.")
                                .FontSize(10).Opacity(0.75)
                        )
                ).Padding(8))).Background(Theme.CardBackground).Grid(row: 0, column: 2)
            );
        }

        void OnKey(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
            bool shift = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                VirtualKey.Shift) & CoreVirtualKeyStates.Down) != 0;
            if (state.Mode != "Code") return;
            if (ctrl && e.Key == VirtualKey.F)
            {
                searchRef.Current?.Focus(FocusState.Programmatic);
                e.Handled = true;
            }
            else if (ctrl && e.Key == VirtualKey.G)
            {
                lineRef.Current?.Focus(FocusState.Programmatic);
                e.Handled = true;
            }
            else if (ctrl && e.Key == VirtualKey.Enter &&
                full is not null && !searchBusy)
            {
                _ = SearchAllAsync();
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.F3)
            {
                Find(shift);
                e.Handled = true;
            }
        }

        // Keep enough space for the editor and inspector while retaining the user's
        // desired width through temporary window changes.
        double explorerMaximum = Math.Clamp(viewportWidth - (state.InspectorOpen ? 205 : 0) - 328, 120, 600);
        double explorerWidth = Math.Clamp(double.IsFinite(state.ExplorerWidth) ? state.ExplorerWidth : 240,
            120, explorerMaximum);
        void SetExplorerWidth(double width) => setState(state with
        {
            ExplorerWidth = Math.Clamp(width, 120, explorerMaximum)
        });
        bool OwnsExplorerPointer(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) =>
            _explorerDrag is { } drag && ReferenceEquals(drag.Handle, sender) &&
            drag.PointerId == e.Pointer.PointerId;
        void MoveExplorer(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (!OwnsExplorerPointer(sender, e) || _explorerDrag is not { } drag ||
                drag.Handle.PointerCaptures?.Any(p => p.PointerId == drag.PointerId) != true) return;
            SetExplorerWidth(drag.Width + e.GetCurrentPoint(null).Position.X - drag.Origin);
            e.Handled = true;
        }
        void EndExplorer(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (!OwnsExplorerPointer(sender, e)) return;
            _explorerDrag = null;
            ((UIElement)sender).ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        }
        Element ExplorerHandle() => Border(TextBlock("⋮").FontSize(14)
                .HAlign(HorizontalAlignment.Center).VAlign(VerticalAlignment.Center))
            .Background(Theme.SubtleFill).IsTabStop(true)
            .ToolTip("Drag to resize RTL explorer")
            .AutomationName("Resize RTL explorer")
            .Semantics(role: "slider", value: $"{explorerWidth:0} DIP", rangeValue: explorerWidth,
                rangeMin: 120, rangeMax: explorerMaximum)
            .HelpText("Use Left or Right; Ctrl changes by 32 DIP; Home and End select limits.")
            .OnKeyDown((_, e) =>
            {
                bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(
                    VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
                double step = ctrl ? 32 : 8;
                double? next = e.Key switch
                {
                    VirtualKey.Left => explorerWidth - step, VirtualKey.Right => explorerWidth + step,
                    VirtualKey.Home => 120, VirtualKey.End => explorerMaximum, _ => null
                };
                if (next is null) return;
                SetExplorerWidth(next.Value);
                e.Handled = true;
            })
            .OnPointerPressed((sender, e) =>
            {
                if (sender is not UIElement handle || !e.GetCurrentPoint(null).Properties.IsLeftButtonPressed ||
                    _explorerDrag is not null || !handle.CapturePointer(e.Pointer)) return;
                _explorerDrag = new(handle, e.Pointer.PointerId, e.GetCurrentPoint(null).Position.X, explorerWidth);
                e.Handled = true;
            })
            .OnPointerMoved(MoveExplorer)
            .OnPointerReleased((sender, e) => { MoveExplorer(sender, e); EndExplorer(sender, e); })
            .OnPointerCanceled(EndExplorer)
            .OnPointerCaptureLost((sender, e) => { if (OwnsExplorerPointer(sender, e)) _explorerDrag = null; });

        return Grid(columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto, GridSize.Auto],
            VStack(3,
                HStack(12,
                TextBlock("SystemVerilog / RTL").Bold().FontSize(18),
                TextBlock(Props.Stale ? "STALE" : "Candidate · Unqualified · proof NotRun")
                    .FontSize(11).Opacity(0.7),
                Button(state.InspectorOpen ? "Hide Inspector" : "Inspector",
                    () => setState(state with { InspectorOpen = !state.InspectorOpen }))
                    .AutomationName("Toggle RTL provenance inspector")),
                TextBlock(UiSafetyPolicy.Preview(RtlWorkspaceProjection.DescribeScope(session, documents, revision, Props.Stale), 220))
                    .FontSize(11).TextWrapping(TextWrapping.Wrap)
            ).Padding(5).Grid(row: 0, column: 0),
            session is null
                ? WorkspaceChrome.Empty("No project",
                    "Open a verified studio.project.json through the project loader.")
                    .Grid(row: 1, column: 0)
                : Grid(
                    columns: [GridSize.Px(explorerWidth), GridSize.Px(8), GridSize.Star(),
                        GridSize.Px(state.InspectorOpen ? 205 : 0)],
                    rows: [GridSize.Star()],
                    Border(ScrollView(VStack(6,
                        HStack(4,
                            TextBlock("RTL DOCUMENTS").Bold().FontSize(11).VAlign(VerticalAlignment.Center),
                            Button("−", () => SetExplorerWidth(explorerWidth - 32))
                                .IsEnabled(explorerWidth > 120).AutomationName("Decrease RTL explorer width"),
                            Button("+", () => SetExplorerWidth(explorerWidth + 32))
                                .IsEnabled(explorerWidth < explorerMaximum).AutomationName("Increase RTL explorer width")),
                        ForEach(documents, d =>
                            Button(HStack(5,
                                TextBlock("\uE8A5").FontFamily("Segoe Fluent Icons").FontSize(12),
                                TextBlock(UiSafetyPolicy.Preview(d.Identity.ArtifactId, 100) +
                                    (d.CanDisplay ? "" : " · Blocked"))),
                                () =>
                                {
                                    _netlistRequest?.Cancel();
                                    _bitRequest?.Cancel();
                                    _textIndexRequest?.Cancel();
                                    _textSearchRequest?.Cancel();
                                    setIndexed(null);
                                    setSearched(null);
                                    setBitInspection(null);
                                    setState(new RtlUiState(d.Identity,
                                        InspectorOpen: state.InspectorOpen,
                                        ProblemsOpen: state.ProblemsOpen, ExplorerWidth: state.ExplorerWidth));
                                })
                                .IsEnabled(!Props.Stale)
                                .Padding(4, 0).Height(28).HAlign(HorizontalAlignment.Stretch)
                                .BorderThickness(0)
                                .Set(button => button.HorizontalContentAlignment = HorizontalAlignment.Left)
                                .Background(selected?.Identity == d.Identity ? Theme.SubtleFill : Theme.CardBackground)
                                .ToolTip(UiSafetyPolicy.Preview(d.Identity.ArtifactId, 512) +
                                    " · SHA-256 " + d.Identity.Sha256)
                                .AutomationName("Select RTL artifact " + UiSafetyPolicy.Preview(d.Identity.ArtifactId, 200) +
                                    (selected?.Identity == d.Identity ? " selected" : ""))
                                .WithKey(d.Identity.ArtifactId + d.Identity.Sha256)),
                        state.Mode == "Code"
                            ? VStack(4,
                                TextBlock("TEXT MARKERS · lexical only").Bold().FontSize(10),
                                Button("Prepare selected module for Physical Design", () =>
                                {
                                    if (physicalHint is not null) Props.PreparePhysical?.Invoke(physicalHint);
                                }).IsEnabled(physicalHint is not null && Props.PreparePhysical is not null)
                                    .ToolTip("Select a simple module marker from the unique admitted RTL artifact; name is an unverified editable hint. No tool starts.")
                                    .AutomationName("Prepare selected RTL module hint for Physical Design"),
                                physicalHint is null
                                    ? TextBlock("Select a simple module marker in the unique admitted RTL artifact to prepare a Physical Design hint.").FontSize(10).TextWrapping(TextWrapping.Wrap)
                                    : TextBlock("Module name is a lexical hint; review it before running tools.").FontSize(10).TextWrapping(TextWrapping.Wrap),
                                TextBox(state.MarkerFilter, value => setState(state with
                                {
                                    MarkerFilter = value.Length > 128 ? value[..128] : value
                                }), placeholderText: "Filter markers")
                                    .AutomationName("Filter lexical RTL markers"),
                                TextBlock(markers.Count + (full is null ? " prefix" : " indexed") +
                                    " lexical markers · maximum 64")
                                    .FontSize(10).Opacity(0.7),
                                ForEach(RtlOutlineFilter.Apply(markers, state.MarkerFilter), mark =>
                                {
                                    bool active = mark.Line == markers.LastOrDefault(candidate =>
                                        candidate.Line <= state.SelectedLine)?.Line;
                                    ButtonElement row = Button(HStack(5,
                                        TextBlock("\uE943").FontFamily("Segoe Fluent Icons").FontSize(12),
                                        TextBlock(mark.Line + " · " + UiSafetyPolicy.Preview(RtlOutlineFilter.Label(mark), 100))
                                    ), () => Jump(mark.Line, fromMarker: true))
                                        .Padding(4, 0).Height(28).HAlign(HorizontalAlignment.Stretch)
                                        .BorderThickness(0)
                                        .Set(button => button.HorizontalContentAlignment = HorizontalAlignment.Left)
                                        .ToolTip(UiSafetyPolicy.Preview(mark.Preview, 200))
                                        .AutomationName("Go to lexical RTL marker at line " + mark.Line +
                                            ": " + UiSafetyPolicy.Preview(RtlOutlineFilter.Label(mark), 100) +
                                            (active ? " selected" : ""));
                                    return (active ? row.Background(Theme.SubtleFill) : row.Background("Transparent"))
                                        .WithKey("marker-" + mark.Line);
                                }))
                            : Empty(),
                        state.Mode == "Diff"
                            ? VStack(5,
                                TextBlock("COMPARE RIGHT · independently inspected").Bold()
                                    .FontSize(10),
                                ForEach(documents.Where(d => d.CanDisplay &&
                                        d.Identity != selected?.Identity), d =>
                                    Button(UiSafetyPolicy.Preview(d.Identity.ArtifactId, 38),
                                        () => setState(state with
                                        {
                                            CompareDocument = d.Identity, DiffPage = 0
                                        })).WithKey("compare-" + d.Identity.ArtifactId +
                                            d.Identity.Sha256)))
                            : Empty(),
                        state.Mode == "Netlist"
                            ? VStack(5,
                                TextBlock("INSPECTED NETLISTS").Bold().FontSize(10),
                                ForEach(netlists, item =>
                                    Button(UiSafetyPolicy.Preview(item.Identity.ArtifactId, 38) +
                                        (item.IsAvailable ? "" : " · Blocked"),
                                        () =>
                                        {
                                            _netlistRequest?.Cancel();
                                            _bitRequest?.Cancel();
                                            setBitInspection(null);
                                            setLoaded(null);
                                            setNetlistError(null);
                                            setState(state with
                                            {
                                                NetlistId = item.Identity.ArtifactId,
                                                ModuleId = null, CellId = null, NetlistPage = 0, PortPage = 0,
                                                SelectedNetBit = null, BitInput = "", BitPage = 0
                                            });
                                        }).WithKey(item.Identity.ArtifactId +
                                            item.Identity.Sha256)))
                            : Empty(),
                        state.Mode == "Code" && hits.Count > 0
                            ? VStack(4, TextBlock(fullSearch is null
                                ? "PREFIX HITS · Search all for full capture"
                                : "INDEXED PREVIEW HITS · literal only").Bold().FontSize(10),
                                ForEach(hits.Take(16), (hit, i) =>
                                    Button(hit.Line + ":" + hit.Column, () =>
                                        setState(state with
                                        {
                                            SearchIndex = i,
                                            Page = (hit.Line - 1) / RtlTextProjection.LinesPerPage,
                                            SelectedLine = hit.Line,
                                            SelectedColumn = hit.Column
                                        })).WithKey("hit-" + i)))
                            : Empty()
                    ).Padding(6))).Background(Theme.CardBackground).Grid(row: 0, column: 0),
                    ExplorerHandle().Grid(row: 0, column: 1),
                    Grid(columns: [GridSize.Star()],
                        rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
                        VStack(2,
                            ScrollView(HStack(6,
                            Button("Code", () =>
                            {
                                _netlistRequest?.Cancel();
                                _bitRequest?.Cancel();
                                setState(state with { Mode = "Code" });
                            }).IsEnabled(state.Mode != "Code").AutomationName("Code view"),
                            Button("Netlist", () => setState(state with { Mode = "Netlist" }))
                                .IsEnabled(state.Mode != "Netlist").AutomationName("Netlist view"),
                            Button("Diff", () =>
                            {
                                _netlistRequest?.Cancel();
                                _bitRequest?.Cancel();
                                setState(state with { Mode = "Diff" });
                            }).IsEnabled(state.Mode != "Diff").AutomationName("Diff view")))
                                .ContentOrientation(ScrollingContentOrientation.Horizontal)
                                .HorizontalScrollMode(ScrollingScrollMode.Enabled)
                                .AutomationName("RTL view modes"),
                            state.Mode == "Code"
                                ? ScrollView(HStack(4,
                                    TextBox(state.Query, value =>
                                    {
                                        _textSearchRequest?.Cancel();
                                        setSearched(null);
                                        setState(state with
                                        {
                                            Query = value.Length > 128 ? value[..128] : value,
                                            SearchIndex = -1, Notice = ""
                                        });
                                    }, placeholderText: "Find").Ref(searchRef).Width(125)
                                        .AutomationName("Find RTL literal text; Ctrl+F target"),
                                    Button("×", () =>
                                    {
                                        _textSearchRequest?.Cancel();
                                        setSearched(null);
                                        setState(state with { Query = "", SearchIndex = -1, Notice = "" });
                                    }).IsEnabled(state.Query.Length > 0)
                                        .AutomationName("Clear RTL text search")
                                        .ToolTip("Clear search"),
                                    Button(searchBusy ? "Searching…" : "Search all",
                                        () => { _ = SearchAllAsync(); })
                                        .IsEnabled(full is not null && !searchBusy &&
                                            state.Query.Length > 0 && !Props.Stale)
                                        .AutomationName("Search entire accepted RTL preview asynchronously"),
                                    Button("◀", () => Find(true)).IsEnabled(hits.Count > 0)
                                        .AutomationName("Find previous RTL occurrence"),
                                    Button("▶", () => Find(false)).IsEnabled(hits.Count > 0)
                                        .AutomationName("Find next RTL occurrence"),
                                    TextBox(state.GoTo, value => setState(state with
                                    {
                                        GoTo = value.Length > 8 ? value[..8] : value
                                    }), placeholderText: "Line").Ref(lineRef).Width(55)
                                        .OnKeyDown((_, args) =>
                                        {
                                            if (args.Key != VirtualKey.Enter) return;
                                            GoToLine();
                                            args.Handled = true;
                                        })
                                        .AutomationName("Go to accepted RTL preview line; Ctrl+G target"),
                                    Button("Go", GoToLine)
                                        .AutomationName("Go to selected RTL line"),
                                    Button("Copy page", CopyVisible)
                                        .IsEnabled(code is not null),
                                    Button(compactPaths ? "Original text" : "Compact comment paths",
                                        () => setCompactPaths(!compactPaths))
                                        .IsEnabled(code is not null)
                                        .ToolTip("Compact view shortens long paths in comments. Selection is disabled; Copy page and search use original text.")
                                        .AutomationName(compactPaths ? "Show original selectable RTL text" :
                                            "Compact comment paths; disables text selection")))
                                    .ContentOrientation(ScrollingContentOrientation.Horizontal)
                                    .HorizontalScrollMode(ScrollingScrollMode.Enabled)
                                    .AutomationName("RTL search and navigation commands")
                                : Empty(),
                            state.Mode == "Netlist"
                                ? Button(netlistBusy ? "Inspecting…" : "Inspect netlist",
                                    () => { _ = InspectNetlistAsync(); })
                                    .IsEnabled(chosenNetlist?.IsAvailable == true &&
                                        !netlistBusy && !Props.Stale)
                                    .AutomationName("Inspect already accepted Yosys JSON; never execute Yosys")
                                : Empty()
                        ).Padding(4).Grid(row: 0, column: 0),
                        state.Mode == "Code" ? CodeSurface().Grid(row: 1, column: 0) :
                            state.Mode == "Netlist" ? NetlistSurface().Grid(row: 1, column: 0) :
                            DiffSurface().Grid(row: 1, column: 0),
                        VStack(2,
                            ScrollView(HStack(8,
                            state.Mode == "Code"
                                ? HStack(8,
                                    Button("Previous page", () => setState(state with
                                        { Page = page - 1 })).IsEnabled(page > 0 && code is not null),
                                    TextBlock(code is null ? "No decoded text" :
                                        "Lines " + (page * RtlTextProjection.LinesPerPage + 1) +
                                        "–" + Math.Min((page + 1) *
                                            RtlTextProjection.LinesPerPage, lineCount) +
                                        " / " + lineCount +
                                        (textPartial ? " · PARTIAL" : "") +
                                        (full is null ? " · prefix (" + indexStatus + ")"
                                            : " · indexed preview")),
                                    Button("Next page", () => setState(state with
                                        { Page = page + 1 })).IsEnabled(
                                            RtlIndexedTextProjection.CanAdvance(page, code, full?.Index)))
                                : state.Mode == "Diff"
                                    ? HStack(8,
                                        Button("◀ Diff", () => setState(state with
                                            { DiffPage = diffPage - 1 })).IsEnabled(diffPage > 0),
                                        TextBlock(diff is null ? "No exact pair" :
                                            "Textual rows " + (diffPage + 1) + "/" + diff.Pages +
                                            (diff.Partial ? " · PARTIAL" : "") +
                                            " · no equivalence claim"),
                                        Button("Diff ▶", () => setState(state with
                                            { DiffPage = diffPage + 1 }))
                                            .IsEnabled(diff is not null && diffPage + 1 < diff.Pages))
                                    : TextBlock(netlistError ??
                                        (schematic is null ? "NotRun / Blocked · no tool execution" :
                                            "Inspected topology · StructuralOnly · equivalence NotRun")),
                            compactPaths && state.Mode == "Code"
                                ? TextBlock("Compact comment paths · selection off · Copy page uses original text").FontSize(11)
                                : Empty(),
                            TextBlock(UiSafetyPolicy.Preview(state.Notice, 100))
                                .Opacity(0.7).FontSize(11)))
                                .ContentOrientation(ScrollingContentOrientation.Horizontal)
                                .HorizontalScrollMode(ScrollingScrollMode.Enabled)
                                .AutomationName("RTL page navigation and status"),
                            state.Mode == "Code" ? TextBlock(fullSearch is not null
                                ? "Full search " + hits.Count +
                                    (fullSearch.Result.HitLimitReached ? " (cap 80; further hits unknown)" : "") +
                                    (fullSearch.Result.CoveragePartial ? " · PARTIAL" : "")
                                : "Find navigates preview prefix until Search all.")
                                .FontSize(11).TextWrapping(TextWrapping.Wrap) : Empty(),
                            state.Mode == "Code" && window?.SelectedWindowStartColumn is > 1
                                ? TextBlock("Line " + state.SelectedLine +
                                    " · visible from col " + window.SelectedWindowStartColumn +
                                    " · horizontal window").FontSize(11).TextWrapping(TextWrapping.Wrap)
                                : Empty()
                        ).Padding(4).Grid(row: 2, column: 0)
                    ).Grid(row: 0, column: 2),
                    state.InspectorOpen
                        ? Border(ScrollView(VStack(8,
                            TextBlock("EXACT IDENTITY").Bold().FontSize(11),
                            WorkspaceChrome.Line("Selected Core root", session.SelectedCSharpHlsRootId ?? "Not selected"),
                            WorkspaceChrome.Line("Document root", selected?.Identity.SelectedRootId ?? "Not selected"),
                            WorkspaceChrome.Line("Producer-reported top",
                                UiSafetyPolicy.Preview(selected?.Identity.ProducerTop, 128)),
                            WorkspaceChrome.Line("HWIR artifact (reported)",
                                UiSafetyPolicy.Preview(selected?.Identity.HwirArtifactId, 128)),
                            TextBlock(selected?.HwirObservationText ?? "HWIR byte identity unavailable")
                                .FontSize(11).TextWrapping(TextWrapping.Wrap),
                            TextBlock("Reported HWIR raw SHA-256").Bold().FontSize(11),
                            TextBlock(UiSafetyPolicy.Preview(selected?.Identity.HwirSha256, 64))
                                .FontFamily("Cascadia Mono").FontSize(10)
                                .TextWrapping(TextWrapping.Wrap).IsTextSelectionEnabled(),
                            TextBlock("Reported canonical HWIR SHA-256").Bold().FontSize(11),
                            TextBlock(UiSafetyPolicy.Preview(selected?.Identity.CanonicalHwirSha256, 64))
                                .FontFamily("Cascadia Mono").FontSize(10)
                                .TextWrapping(TextWrapping.Wrap).IsTextSelectionEnabled(),
                            WorkspaceChrome.Line("Design index",
                                UiSafetyPolicy.Preview(selected?.Identity.DesignIndexSchema, 128)),
                            TextBlock("Reported frozen snapshot SHA-256").Bold().FontSize(11),
                            TextBlock(UiSafetyPolicy.Preview(selected?.Identity.SnapshotSha256, 64))
                                .FontFamily("Cascadia Mono").FontSize(10)
                                .TextWrapping(TextWrapping.Wrap).IsTextSelectionEnabled(),
                            TextBlock("Reported companion SHA-256").Bold().FontSize(11),
                            TextBlock(UiSafetyPolicy.Preview(selected?.Identity.CompanionSha256, 64))
                                .FontFamily("Cascadia Mono").FontSize(10)
                                .TextWrapping(TextWrapping.Wrap).IsTextSelectionEnabled(),
                            TextBlock("Retained publication manifest SHA-256").Bold().FontSize(11),
                            TextBlock(UiSafetyPolicy.Preview(selected?.Identity.PublicationManifestSha256, 64))
                                .FontFamily("Cascadia Mono").FontSize(10)
                                .TextWrapping(TextWrapping.Wrap).IsTextSelectionEnabled(),
                            TextBlock("Byte identity is not a source/HWIR/RTL equivalence verdict.")
                                .FontSize(11).TextWrapping(TextWrapping.Wrap),
                            WorkspaceChrome.Line("Artifact", selected?.Identity.ArtifactId),
                            WorkspaceChrome.Line("Revision", selected?.Identity.Revision.ToString()),
                            WorkspaceChrome.Line("Bytes", selected?.Size.ToString()),
                            TextBlock("Inspected SHA-256").Bold(),
                            TextBlock(selected?.Identity.Sha256 ?? "Unavailable")
                                .FontFamily("Cascadia Mono").FontSize(10)
                                .IsTextSelectionEnabled(),
                            WorkspaceChrome.Line("Mode", state.Mode),
                            TextBlock("Mapping: " + (selected?.LocationObservationText ??
                                "Unavailable · select a current RTL document"))
                                .FontSize(11).TextWrapping(TextWrapping.Wrap),
                            selected?.LocationCandidate is { } retainedLocation
                                ? VStack(4,
                                    TextBlock("Retained source / HWIR / RTL location").Bold().FontSize(11),
                                    WorkspaceChrome.Line("Source path",
                                        UiSafetyPolicy.Preview(retainedLocation.SourcePath, 180)),
                                    WorkspaceChrome.Line("Source line / column",
                                        $"{retainedLocation.SourceLine} / {retainedLocation.SourceColumn}"),
                                    WorkspaceChrome.Line("HWIR output (reported)",
                                        UiSafetyPolicy.Preview(retainedLocation.HwirOutputNodeId, 128)),
                                    WorkspaceChrome.Line("RTL module",
                                        UiSafetyPolicy.Preview(retainedLocation.RtlModule, 128)),
                                    WorkspaceChrome.Line("RTL signal",
                                        UiSafetyPolicy.Preview(retainedLocation.RtlSignal, 128)),
                                    WorkspaceChrome.Line("RTL line / column",
                                        $"{retainedLocation.RtlLine} / {retainedLocation.RtlColumn}"))
                                : Empty(),
                            TextBlock("Retained locations are candidate observations, not proof of equivalence or a navigation grant. Text markers cannot identify ports, signals or source mapping.")
                                .FontSize(11).TextWrapping(TextWrapping.Wrap),
                            TextBlock("External tools · pinned Verible diagnostics are available only for the exact admitted .sv artifact; Slang/Yosys source execution remains Blocked.")
                                .Bold().FontSize(11),
                            Button(veribleBusy ? "Verible lint running…" : "Run pinned Verible lint once",
                                () => _ = RunVeribleLintAsync())
                                .IsEnabled(canRunVerible)
                                .AutomationName("Run one explicit pinned Verible lint on the selected admitted RTL bytes"),
                            veribleBusy
                                ? Button("Cancel Verible lint", () => _veribleRequest?.Cancel())
                                    .AutomationName("Cancel the current Verible lint action")
                                : Empty(),
                            !canRunVerible && session is not null && !stale
                                ? TextBlock(rtlReadinessReason is not null
                                    ? $"Verible unavailable · {rtlReadinessReason}"
                                    : veribleProfileIdentity is null
                                        ? "Verible unavailable · inspect its exact executable pin in Tool Center."
                                        : "Verible unavailable · select a unique bounded admitted UTF-8 .sv artifact.")
                                    .FontSize(11)
                                : Empty(),
                            Button(iverilogBusy ? "Icarus compile-only check running…" :
                                "Compile admitted RTL with pinned Icarus (no simulation)",
                                () => _ = RunIverilogCompileCheckAsync())
                                .IsEnabled(canRunIverilog)
                                .AutomationName("Run one explicit pinned Icarus compile-only check against the selected admitted RTL bytes; do not simulate"),
                            iverilogBusy
                                ? Button("Cancel Icarus compile check", () => _iverilogCompileRequest?.Cancel())
                                    .AutomationName("Cancel the current Icarus compile-only check")
                                : Empty(),
                            !canRunIverilog && session is not null && !stale
                                ? TextBlock(rtlReadinessReason is not null
                                    ? $"Icarus unavailable · {rtlReadinessReason}"
                                    : iverilogSourceBlockReason is not null
                                        ? iverilogSourceBlockReason
                                    : iverilogProfileIdentity is null
                                        ? "Icarus unavailable · inspect its exact executable and package runtime pins in Tool Center."
                                        : "Icarus unavailable · select a unique bounded admitted UTF-8 .sv artifact.")
                                    .FontSize(11)
                                : Empty(),
                            TextBlock("Compile-only performs no vvp run, does not write publication files, and is not simulation evidence.")
                                .FontSize(11),
                            currentIverilogCapture is { } compiled
                                ? VStack(4,
                                    TextBlock("Icarus compile-only · " + compiled.Result.Status + " · " + compiled.Result.Message)
                                        .Bold().FontSize(11),
                                    TextBlock("Source SHA-256 " + compiled.Document.Sha256 +
                                        " · Tool pin " + compiled.ToolIdentity)
                                        .FontSize(10).IsTextSelectionEnabled(),
                                    !string.IsNullOrWhiteSpace(compiled.Result.Output)
                                        ? TextBlock(UiSafetyPolicy.Preview(compiled.Result.Output, 4096))
                                            .FontFamily("Cascadia Mono").FontSize(10).IsTextSelectionEnabled()
                                        : Empty())
                                : Empty(),
                            Button(veribleFormatBusy ? "Verible formatting preview running…" :
                                "Preview pinned Verible formatting", () => _ = RunVeribleFormatAsync())
                                .IsEnabled(canFormatVerible)
                                .AutomationName("Preview one explicit pinned Verible formatting result for the selected admitted RTL bytes"),
                            veribleFormatBusy
                                ? Button("Cancel Verible formatting preview", () => _veribleFormatRequest?.Cancel())
                                    .AutomationName("Cancel the current Verible formatting preview")
                                : Empty(),
                            !canFormatVerible && session is not null && !stale
                                ? TextBlock(rtlReadinessReason is not null
                                    ? $"Verible formatter unavailable · {rtlReadinessReason}"
                                    : veribleFormatProfileIdentity is null
                                        ? "Verible formatter unavailable · inspect matching formatter and lint pins in Tool Center."
                                        : "Verible formatter unavailable · select a unique bounded admitted UTF-8 .sv artifact.")
                                    .FontSize(11)
                                : Empty(),
                            TextBlock("Verible findings are unqualified diagnostics, never RTL proof or physical evidence.")
                                .FontSize(11),
                            currentVeribleCapture is { } lint
                                ? VStack(4,
                                    TextBlock("Verible · " + lint.Result.Status + " · " + lint.Result.Message)
                                        .Bold().FontSize(11),
                                    TextBlock("Source SHA-256 " + lint.Document.Sha256 +
                                        " · Tool pin " + lint.ToolIdentity)
                                        .FontSize(10).IsTextSelectionEnabled(),
                                    lint.Result.Findings is { } findings && findings.Count > 0
                                        ? VStack(3, ForEach(findings.Take(50), finding =>
                                            TextBlock((finding.Location is { } location
                                                ? "Line " + location.Line + ":" + location.Column + " · "
                                                : "") + finding.Severity + " · " + finding.DiagnosticId +
                                                " · " + UiSafetyPolicy.Preview(finding.Message, 240))
                                                .FontSize(11).WithKey("verible:" + finding.DiagnosticId + ":" +
                                                    (finding.Location?.Line ?? 0) + ":" + (finding.Location?.Column ?? 0))))
                                        : TextBlock("No bounded findings were returned; this is not a verification pass.")
                                            .FontSize(11))
                                : Empty(),
                            currentVeribleFormatCapture is { } formatted
                                ? VStack(4,
                                    TextBlock("Verible formatter · " + formatted.Result.Status + " · " + formatted.Result.Message)
                                        .Bold().FontSize(11),
                                    TextBlock("Input SHA-256 " + formatted.Document.Sha256 +
                                        " · Tool pins " + formatted.ToolIdentity +
                                        (formatted.Result.OutputMatchesSource is { } unchanged
                                            ? unchanged ? " · output identical" : " · output differs"
                                            : ""))
                                        .FontSize(10).IsTextSelectionEnabled(),
                                    formatted.Result.Preview is { } preview
                                        ? TextBlock("Formatting preview (candidate only):\n" +
                                            UiSafetyPolicy.Preview(preview, 16 * 1024))
                                            .FontSize(10).FontFamily("Consolas")
                                        : Empty())
                                : Empty()
                        ).Padding(8))).Background(Theme.CardBackground).Grid(row: 0, column: 3)
                        : Empty().Grid(row: 0, column: 3)
                ).Grid(row: 1, column: 0),
            session is null ? Empty().Grid(row: 2, column: 0) :
                VStack(4,
                    HStack(8,
                        Button(state.ProblemsOpen ? "Hide Problems" : "Problems · " +
                            session.Diagnostics.Count,
                            () => setState(state with { ProblemsOpen = !state.ProblemsOpen }))
                            .AutomationName("Toggle producer-reported unpositioned diagnostics"),
                        TextBlock("Project-level diagnostic strings have no artifact SHA/source span · F12 disabled")
                            .FontSize(11).Opacity(0.7)
                    ),
                    problems is null ? Empty() :
                        VStack(4,
                            TextBox(state.ProblemsQuery, value => setState(state with
                                {
                                    ProblemsQuery = value.Length <= RtlProblems.MaxQueryLength
                                        ? value : value[..RtlProblems.MaxQueryLength],
                                    ProblemsPage = 0
                                }), placeholderText: "Search project messages")
                                .AutomationName("Filter producer diagnostic messages"),
                            TextBlock(problems.Matches + " matching messages" +
                                (problems.Truncated ? " · first " + RtlProblems.MaxMessages +
                                    " project messages searched" : "")).FontSize(11),
                            ForEach(problems.Rows, row =>
                                TextBlock(row.Message).FontSize(12).IsTextSelectionEnabled()
                                    .WithKey("problem-" + row.Index)),
                            HStack(8,
                                Button("◀ Problems", () => setState(state with
                                    { ProblemsPage = problems.Index - 1 }))
                                    .IsEnabled(problems.Index > 0),
                                TextBlock(problems.PageCount == 0 ? "No matching messages" :
                                    $"Page {problems.Index + 1}/{problems.PageCount}"),
                                Button("Problems ▶", () => setState(state with
                                    { ProblemsPage = problems.Index + 1 }))
                                    .IsEnabled(problems.Index + 1 < problems.PageCount))
                        )
                ).Padding(4).Grid(row: 2, column: 0),
            TextBlock("Read-only immutable publication · displayed text is bounded · no synthesis, no verification proof.")
                .FontSize(10).Opacity(0.65).Padding(4).Grid(row: 3, column: 0)
        ).OnSizeChanged((_, e) =>
        {
            double width = e.NewSize.Width;
            if (double.IsFinite(width) && Math.Abs(width - viewportWidth) >= 1) setViewportWidth(width);
        }).OnMount(root => _syntaxTheme.Attach(root, theme => setPalette(theme is null ? CodePalette.Plain : theme == ElementTheme.Dark ? CodePalette.Dark : CodePalette.Light)))
            .OnUnmount(_ => { _explorerDrag = null; _syntaxTheme.Detach(); }).OnPreviewKeyDown(OnKey);
    }

    private static Element CodeText(RichTextParagraph[] paragraphs, bool selectable, string name) =>
        RichTextBlock(paragraphs).FontFamily("Cascadia Mono").FontSize(13)
            .LineHeight(18).LineStackingStrategy(LineStackingStrategy.BlockLineHeight)
            .Set(block =>
            {
                block.TextWrapping = TextWrapping.NoWrap;
                block.IsTextSelectionEnabled = selectable;
            }).AutomationName(name);

    private static RichTextInline Paint(RtlSyntaxRun run, CodePalette palette)
    {
        bool dark = palette == CodePalette.Dark;
        string? color = run.Kind switch
        {
            RtlSyntaxKind.Keyword => dark ? "#8CC8FF" : "#004785",
            RtlSyntaxKind.Number => dark ? "#C6DC9E" : "#365B15",
            RtlSyntaxKind.String => dark ? "#FFC49F" : "#922E05",
            RtlSyntaxKind.Comment => dark ? "#A1C99F" : "#3C6335",
            RtlSyntaxKind.Directive => dark ? "#DDB5FF" : "#633086",
            _ => null
        };
        RichTextRun nativeRun = Run(run.Text);
        return color is null ? nativeRun : nativeRun.Foreground(color);
    }

    private static string Bits(IReadOnlyList<SchematicBit> bits) =>
        string.Join(",", bits.Take(12).Select(b =>
            b.NumericId?.ToString() ?? b.Constant ?? "?")) +
        (bits.Count > 12 ? " …(" + bits.Count + " bits)" : "");
}
