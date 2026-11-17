using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Comparison;
using Windows.ApplicationModel.DataTransfer;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Panels;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Shell;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Application;

/// <summary>
/// UI composition only. A validated StudioWorkspaceSession is the single data source.
/// No process registry, build runner, verification authority or raw project parser here.
/// </summary>
internal sealed class StudioRoot : Component
{
    private readonly ReadOnlyProjectGateway _gateway = new();
    private readonly AcceptedBindingsReader _bindingReader = new();
    private readonly ProjectLoadGate _loadGate = new();
    private readonly ProjectLoadGate _bindingChoiceGate = new();
    private readonly ProjectLoadGate _comparisonGate = new();
    private StudioWorkspaceSession? _acceptedSelectionSession;
    private long _acceptedSelectionRevision;
    private bool _suspendSelection;

    public override Element Render()
    {
        (StudioWorkspaceSession? workspace, Action<StudioWorkspaceSession?>? setWorkspace) = UseState<StudioWorkspaceSession?>(null);
        (BindingMatrixSnapshot? bindings, Action<BindingMatrixSnapshot?>? setBindings) = UseState<BindingMatrixSnapshot?>(null);
        (BindingRowSelection? selectedBinding, Action<BindingRowSelection?>? setSelectedBinding) = UseState<BindingRowSelection?>(null);
        (DocumentWorkspace? docs, Action<DocumentWorkspace>? setDocs) = UseState(DocumentWorkspace.Initial);
        (string? selectedNode, Action<string?>? setSelectedNode) = UseState<string?>(null);
        (SourceWorkspaceSelection? selectedSource, Action<SourceWorkspaceSelection?>? setSelectedSource) = UseState<SourceWorkspaceSelection?>(null);
        (SourceComparisonPin? pinnedSource, Action<SourceComparisonPin?>? pinSource) = UseState<SourceComparisonPin?>(null);
        (SourceEditorUiState? sourceEditor, Action<SourceEditorUiState>? setSourceEditor) =
            UseState(SourceEditorUiState.Initial(null, 0));
        (bool showExplorer, Action<bool>? setExplorer) = UseState(true);
        (bool showInspector, Action<bool>? setInspector) = UseState(false);
        (bool showOutput, Action<bool>? setOutput) = UseState(false);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (bool bindingChoiceBusy, Action<bool>? setBindingChoiceBusy) = UseState(false);
        (bool stale, Action<bool>? setStale) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState(StartupOptions.Error ?? "Choose a publication to begin.");
        (string? path, Action<string?>? setPath) = UseState<string?>(null);
        (ShellPaletteMode palette, Action<ShellPaletteMode>? setPalette) =
            UseState(ShellPaletteMode.Closed);
        (string paletteQuery, Action<string>? setPaletteQuery) = UseState("");
        (ComparisonPair? comparePair, Action<ComparisonPair>? setComparePair) =
            UseState(ComparisonPair.Empty);
        (ComparisonInventory? compareInventory, Action<ComparisonInventory?>? setCompareInventory) =
            UseState<ComparisonInventory?>(null);
        (bool comparisonBusy, Action<bool>? setComparisonBusy) = UseState(false);
        (bool previewComparison, Action<bool>? setPreviewComparison) = UseState(false);
        (string comparisonStatus, Action<string>? setComparisonStatus) =
            UseState("Pin the current admitted project, then independently validate the secondary.");
        ComparisonPair pair = comparePair ?? ComparisonPair.Empty;

        void ClosePalette()
        {
            setPalette(ShellPaletteMode.Closed);
            setPaletteQuery("");
        }
        void ShowPalette(ShellPaletteMode mode)
        {
            setPaletteQuery("");
            setPalette(mode);
        }
        // A TabView/menu callback from the old accepted revision may run after
        // a new publication was admitted. Guard every document mutation.
        bool DocumentsCurrent() =>
            ReferenceEquals(workspace, _acceptedSelectionSession) &&
            docs.Revision == _acceptedSelectionRevision &&
            (workspace is null || docs.ProjectId == workspace.Project.ProjectId);

        void Open(WorkbenchView view)
        {
            if (!DocumentsCurrent()) return;
            setDocs(docs.Open(view));
            ClosePalette();
        }
        void ActivateDocument(WorkbenchView view)
        {
            if (DocumentsCurrent()) setDocs(docs.Activate(view));
        }
        void CloseDocument(WorkbenchView view)
        {
            if (DocumentsCurrent()) setDocs(docs.Close(view));
        }
        void NextRecent(bool backwards)
        {
            if (DocumentsCurrent()) setDocs(docs.CycleRecent(backwards));
        }
        void ReturnRecent()
        {
            if (DocumentsCurrent()) setDocs(docs.PreviousDocument());
        }
        void GoBack()
        {
            if (DocumentsCurrent()) setDocs(docs.Back());
        }
        void GoForward()
        {
            if (DocumentsCurrent()) setDocs(docs.Forward());
        }
        void SelectNode(string id)
        {
            // Reject graph callbacks from stale accepted sessions/revisions.
            if (!_suspendSelection && !stale &&
                ReferenceEquals(workspace, _acceptedSelectionSession) &&
                docs.Revision == _acceptedSelectionRevision &&
                workspace is not null && workspace.Graph.Nodes.Count(n => n.Id == id) == 1)
                setSelectedNode(id);
        }

        void SelectBinding(BindingRowSelection selection)
        {
            if (!_suspendSelection && !stale && !bindingChoiceBusy &&
                ReferenceEquals(workspace, _acceptedSelectionSession) &&
                docs.Revision == _acceptedSelectionRevision &&
                selection.Resolve(bindings, docs.Revision) is not null &&
                workspace is not null && workspace.Project.ProjectId == selection.Document.ProjectId)
            {
                setSelectedBinding(selection);
                setInspector(true);
            }
        }

        void SaveSourceEditor(SourceEditorUiState next)
        {
            // Old callbacks from a discarded page/revision cannot change the active editor.
            if (workspace is not null && ReferenceEquals(workspace, _acceptedSelectionSession) &&
                docs.Revision == _acceptedSelectionRevision &&
                next.IsCurrent(workspace.Project.ProjectId, docs.Revision))
                setSourceEditor(next);
        }

        void ShowSourceDetails(SourceWorkspaceSelection? selection)
        {
            if (selection is not null &&
                (workspace is null ||
                 !selection.IsCurrent(workspace, docs.Revision))) return;
            setSelectedSource(selection);
            setInspector(true);
        }

        void CancelBindingArtifacts()
        {
            if (!bindingChoiceBusy || workspace is null) return;
            _bindingChoiceGate.Cancel();
            setBindingChoiceBusy(false);
            setSelectedBinding(null);
            setBindings(BindingMatrixSnapshot.Empty(workspace.Project.ProjectId,
                BindingMatrixAvailability.Blocked,
                "S02_CHOICE_CANCELED: explicit artifact read canceled; no matrix admitted."));
            setMessage("S02 explicit artifact inspection canceled · no binding qualification.");
        }

        async Task SelectBindingArtifactsAsync(
            StudioWorkspaceSession expectedSession, long expectedRevision,
            string manifestId, string? lockId)
        {
            if (stale || busy || _suspendSelection || bindingChoiceBusy ||
                !ReferenceEquals(workspace, expectedSession) ||
                !ReferenceEquals(_acceptedSelectionSession, expectedSession) ||
                docs.Revision != expectedRevision ||
                _acceptedSelectionRevision != expectedRevision)
                return;
            (int Epoch, CancellationToken Token) ticket;
            try { ticket = _bindingChoiceGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setBindingChoiceBusy(true);
            setSelectedBinding(null);
            setBindings(null);
            setMessage("S02: inspecting explicitly selected accepted artifact bytes…");
            try
            {
                BindingMatrixSnapshot projection = await _bindingReader.ReadSelectedAsync(
                    expectedSession, manifestId, lockId, ticket.Token);
                if (!_bindingChoiceGate.IsCurrent(ticket.Epoch, ticket.Token) ||
                    !ReferenceEquals(workspace, expectedSession) ||
                    !ReferenceEquals(_acceptedSelectionSession, expectedSession) ||
                    docs.Revision != expectedRevision ||
                    _acceptedSelectionRevision != expectedRevision || stale ||
                    _suspendSelection)
                    return;
                setBindings(projection);
                setMessage("S02 explicit artifact selection · " + projection.Availability +
                    " · independent qualification NOT RUN");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_bindingChoiceGate.IsCurrent(ticket.Epoch, ticket.Token) &&
                    ReferenceEquals(workspace, expectedSession) &&
                    docs.Revision == expectedRevision)
                {
                    setBindings(BindingMatrixSnapshot.Empty(expectedSession.Project.ProjectId,
                        BindingMatrixAvailability.Blocked,
                        "S02_CHOICE_REFUSED: " + ex.GetType().Name));
                    setMessage("S02 explicit artifact selection refused: " + ex.GetType().Name);
                }
            }
            finally
            {
                if (_bindingChoiceGate.IsCurrent(ticket.Epoch, ticket.Token))
                    setBindingChoiceBusy(false);
            }
        }


        void PinComparisonPrimary()
        {
            if (workspace is null || stale || busy || _suspendSelection || !DocumentsCurrent() ||
                !ReferenceEquals(workspace, _acceptedSelectionSession)) return;
            _comparisonGate.Cancel();
            setComparisonBusy(false);
            setComparePair(pair.PinPrimary(workspace, docs.Revision));
            setCompareInventory(null);
            setPreviewComparison(false);
            setComparisonStatus("Primary pinned from the current admitted session. Choose a secondary publication.");
        }

        async Task OpenComparisonAsync(string candidate)
        {
            if (pair.Primary is null || comparisonBusy) return;
            (int Epoch, CancellationToken Token) ticket;
            try { ticket = _comparisonGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setComparisonBusy(true);
            setComparisonStatus("Independently validating secondary publication…");
            try
            {
                StudioLoadResult<StudioWorkspaceSession> admitted =
                    await _gateway.OpenAsync(candidate, ticket.Token);
                if (!_comparisonGate.IsCurrent(ticket.Epoch, ticket.Token)) return;
                if (!admitted.Success || admitted.Value is null)
                {
                    setComparisonStatus("REFUSED secondary · previous admitted pair retained; freshness unknown. " +
                        (admitted.Error ?? "No accepted session."));
                    return;
                }
                long nextRevision = (pair.Secondary?.AcceptedRevision ?? 0) + 1;
                ComparisonPair candidatePair = pair.AcceptSecondary(admitted.Value, nextRevision);
                ComparisonInventory next = await Task.Run(() => ComparisonProjection.Build(
                    new ComparisonScope(candidatePair.Primary!, candidatePair.Secondary!),
                    ticket.Token), ticket.Token);
                if (!_comparisonGate.IsCurrent(ticket.Epoch, ticket.Token)) return;
                setComparePair(candidatePair);
                setCompareInventory(next);
                setPreviewComparison(false);
                setComparisonStatus("Two separately admitted immutable sessions · structural inventory only · NOT VERIFIED.");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_comparisonGate.IsCurrent(ticket.Epoch, ticket.Token))
                    setComparisonStatus("REFUSED secondary · previous pair retained · " + ex.GetType().Name);
            }
            finally
            {
                if (_comparisonGate.IsCurrent(ticket.Epoch, ticket.Token))
                    setComparisonBusy(false);
            }
        }

        async Task BrowseComparisonAsync()
        {
            if (pair.Primary is null || comparisonBusy) return;
            try
            {
                string? chosen = await ProjectPicker.PickAsync();
                if (chosen is not null) await OpenComparisonAsync(chosen);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException or
                UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                setComparisonStatus("Secondary picker canceled/refused · prior pins retained · " +
                    ex.GetType().Name);
            }
        }

        void CancelComparison()
        {
            _comparisonGate.Cancel();
            setComparisonBusy(false);
            setComparisonStatus("Secondary load canceled · both previously admitted pins retained.");
        }

        void SwapComparison()
        {
            if (comparisonBusy || pair.Primary is null || pair.Secondary is null ||
                compareInventory is null) return;
            _comparisonGate.Cancel();
            setComparePair(pair.Swap());
            setCompareInventory(compareInventory.Swap());
            setPreviewComparison(false);
            setComparisonStatus("Sides swapped · each session retains its own admission and revision.");
        }

        void ResetComparison()
        {
            _comparisonGate.Cancel();
            setComparisonBusy(false);
            setComparePair(pair.Reset());
            setCompareInventory(null);
            setPreviewComparison(false);
            setComparisonStatus("Pins reset · no publication files changed.");
        }

        void CopyComparisonPreview()
        {
            if (!previewComparison || compareInventory is null ||
                pair.Primary is null || pair.Secondary is null || comparisonBusy) return;
            try
            {
                bool historical = !pair.Primary.IsCurrent(workspace, docs.Revision) || stale;
                DataPackage data = new();
                data.SetText(compareInventory.PreviewMarkdown(historical));
                Clipboard.SetContent(data);
                setComparisonStatus("Explicit clipboard copy · redacted UI review only · NOT SIGNOFF.");
            }
            catch (Exception ex)
            {
                setComparisonStatus("Clipboard unavailable · no file written · " + ex.GetType().Name);
            }
        }

        async Task OpenAsync(string candidate)
        {
            _bindingChoiceGate.Cancel();
            setBindingChoiceBusy(false);
            (int epoch, CancellationToken token) ticket;
            try { ticket = _loadGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            _suspendSelection = true;
            setBusy(true);
            setMessage("Inspecting publication and validating artifact bytes…");
            try
            {
                StudioLoadResult<StudioWorkspaceSession> response = await _gateway.OpenAsync(candidate, ticket.token);
                if (!_loadGate.IsCurrent(ticket.epoch, ticket.token)) return;
                if (!response.Success || response.Value is null)
                {
                    setStale(workspace is not null);
                    setMessage("REFUSED: " + (response.Error ?? "Publication not accepted"));
                    return;
                }

                StudioWorkspaceSession accepted = response.Value;
                // Read only typed binding artifacts in the already admitted session.
                // Existing load gate rejects cancelled/superseded reader results.
                BindingMatrixSnapshot projection =
                    await _bindingReader.ReadAsync(accepted, ticket.token);
                if (!_loadGate.IsCurrent(ticket.epoch, ticket.token)) return;
                DocumentWorkspace nextDocuments = docs.NewSnapshot(accepted.Project.ProjectId);
                _acceptedSelectionSession = accepted;
                _acceptedSelectionRevision = nextDocuments.Revision;
                _suspendSelection = false;
                if (pinnedSource is not null &&
                    pinnedSource.Identity.ProjectId != accepted.Project.ProjectId)
                    pinSource(null);
                setSourceEditor(SourceEditorUiState.Initial(accepted.Project.ProjectId, nextDocuments.Revision));
                setWorkspace(accepted);
                setBindings(projection);
                setPath(accepted.ProjectPath);
                setDocs(nextDocuments);
                ClosePalette();
                setSelectedNode(null);
                setSelectedSource(null);
                setSelectedBinding(null);
                setStale(false);
                setMessage("Validated publication bytes · Structural only · NOT VERIFIED · S02 " +
                    projection.Availability);
            }
            catch (OperationCanceledException) when (ticket.token.IsCancellationRequested)
            {
                // Cancel or superseding request won. No old result may overwrite a snapshot.
            }
            catch (Exception ex)
            {
                if (_loadGate.IsCurrent(ticket.epoch, ticket.token))
                {
                    setStale(workspace is not null);
                    setMessage("REFUSED: " + ex.GetType().Name + " · " + ex.Message);
                }
            }
            finally
            {
                if (_loadGate.IsCurrent(ticket.epoch, ticket.token)) setBusy(false);
            }
        }

        async Task BrowseAsync()
        {
            try
            {
                string? chosen = await ProjectPicker.PickAsync();
                if (chosen is not null) await OpenAsync(chosen);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException or
                UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                setMessage("Open cancelled or refused: " + ex.Message);
            }
        }

        void Cancel()
        {
            _loadGate.Cancel();
            _bindingChoiceGate.Cancel();
            setBindingChoiceBusy(false);
            _suspendSelection = stale;
            setBusy(false);
            setMessage("Load cancelled · previous accepted snapshot retained.");
        }

        void Refresh()
        {
            if (path is not null && !busy) _ = OpenAsync(path);
        }

        void CloseActive() => CloseDocument(docs.Active);

        void ExecuteUiCommand(StudioCommandId cmd)
        {
            ClosePalette();
            switch (cmd)
            {
                case StudioCommandId.OpenPublication: _ = BrowseAsync(); break;
                case StudioCommandId.RefreshPublication: Refresh(); break;
                case StudioCommandId.CancelLoad: Cancel(); break;
                case StudioCommandId.OpenOverview: Open(WorkbenchView.Overview); break;
                case StudioCommandId.ToggleExplorer: setExplorer(!showExplorer); break;
                case StudioCommandId.ToggleInspector: setInspector(!showInspector); break;
                case StudioCommandId.ToggleOutput: setOutput(!showOutput); break;
                case StudioCommandId.CloseDocument: CloseActive(); break;
                case StudioCommandId.OpenToolCenter: Open(WorkbenchView.Tools); break;
                case StudioCommandId.InspectDiagnostics: Open(WorkbenchView.Diagnostics); break;
                // Deliberately no default native tool dispatch or arbitrary command execution.
            }
        }

        void OnShortcut(WorkspaceShortcut action)
        {
            switch (action)
            {
                case WorkspaceShortcut.OpenPublication: _ = BrowseAsync(); break;
                case WorkspaceShortcut.NextRecent: NextRecent(false); break;
                case WorkspaceShortcut.PreviousRecent: NextRecent(true); break;
                case WorkspaceShortcut.CloseActive: CloseActive(); break;
                case WorkspaceShortcut.QuickOpen: ShowPalette(ShellPaletteMode.QuickOpen); break;
                case WorkspaceShortcut.CommandPalette: ShowPalette(ShellPaletteMode.Commands); break;
                case WorkspaceShortcut.DismissPalette: ClosePalette(); break;
                case WorkspaceShortcut.Back: GoBack(); break;
                case WorkspaceShortcut.Forward: GoForward(); break;
            }
        }

        UseEffect(() =>
        {
            if (StartupOptions.InitialProject is { } initial)
                _ = OpenAsync(initial);
            return () =>
            {
                _bindingChoiceGate.Dispose();
                _comparisonGate.Dispose();
                _loadGate.Dispose();
            };
        }, "startup-only");

        bool primaryCurrent = pair.Primary?.IsCurrent(workspace, docs.Revision) == true && !stale;
        ComparisonPageProps compareProps = new(
            pair, compareInventory, primaryCurrent,
            workspace is not null && !stale && !busy && !_suspendSelection && DocumentsCurrent(),
            comparisonBusy, comparisonStatus, previewComparison,
            PinComparisonPrimary, () => _ = BrowseComparisonAsync(),
            CancelComparison, SwapComparison, ResetComparison,
            () => { if (compareInventory is not null) setPreviewComparison(true); },
            CopyComparisonPreview);

        Element active = WorkspaceRouter.Render(docs.Active, workspace, Open, () => _ = BrowseAsync(),
            selectedNode, SelectNode, stale, docs.Revision, ShowSourceDetails,
            bindings, selectedBinding, SelectBinding, pinnedSource, pinSource,
            sourceEditor, SaveSourceEditor,
            (manifestId, lockId) =>
            {
                if (workspace is not null)
                    _ = SelectBindingArtifactsAsync(workspace, docs.Revision, manifestId, lockId);
            }, bindingChoiceBusy, CancelBindingArtifacts, compareProps);

        Element menu = Component<MainMenuBar, MainMenuProps>(new(
            () => _ = BrowseAsync(), Refresh, Cancel, Open,
            () => setExplorer(!showExplorer), () => setInspector(!showInspector),
            () => setOutput(!showOutput), CloseActive, workspace is not null, busy,
            () => ShowPalette(ShellPaletteMode.QuickOpen),
            () => ShowPalette(ShellPaletteMode.Commands),
            () => NextRecent(false), () => NextRecent(true),
            ReturnRecent, GoBack, GoForward));

        Element toolbar = Component<MainToolbar, MainToolbarProps>(new(
            () => _ = BrowseAsync(), Refresh, Open, workspace is not null,
            busy, workspace?.Project.Title ?? "CircuitWeave Studio UIv2"));

        Element documents = Component<DocumentTabHost, DocumentTabProps>(new(
            docs, active, ActivateDocument, CloseDocument))
            .WithKey("uiv2-docs:" + (docs.ProjectId ?? "no-project") + ":" + docs.Revision);

        Element explorer = Component<ProjectExplorerPanel, ProjectExplorerProps>(new(
            workspace, Open, SelectNode, selectedNode));
        Element inspector = Component<ObjectInspectorPanel, ObjectInspectorProps>(new(
            workspace, selectedNode, selectedSource, docs.Revision, docs.Active,
            bindings, selectedBinding, stale));
        Element paletteContent = palette == ShellPaletteMode.Closed
            ? Empty()
            : Component<ShellPalettePanel, ShellPaletteProps>(new(
                palette, paletteQuery, value => setPaletteQuery(value),
                Open, ExecuteUiCommand, ClosePalette, workspace is not null, busy))
                .WithKey("palette:" + palette + ":" + docs.Revision);

        Element output = Component<OutputPanel, OutputProps>(new(workspace, message));
        Element status = Component<StatusBar, StatusBarProps>(new(
            workspace?.Project.Title ?? "No project", docs.Revision,
            workspace is not null, busy,
            stale ? "STALE · previous accepted snapshot" : message));

        return Component<WorkspaceLayout, WorkspaceLayoutProps>(new(
            menu, toolbar, explorer, documents, inspector, output, status,
            showExplorer, showInspector, showOutput,
            paletteContent, palette != ShellPaletteMode.Closed, OnShortcut));
    }
}

