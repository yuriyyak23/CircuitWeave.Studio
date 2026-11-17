using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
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
        (bool stale, Action<bool>? setStale) = UseState(false);
        (string? message, Action<string>? setMessage) = UseState(StartupOptions.Error ?? "Choose a publication to begin.");
        (string? path, Action<string?>? setPath) = UseState<string?>(null);

        // All document event handlers are scoped to the session and accepted
        // revision captured by this render. Old TabView/key callbacks cannot
        // overwrite navigation after a successful publication switch.
        bool DocumentsCurrent() =>
            ReferenceEquals(workspace, _acceptedSelectionSession) &&
            docs.Revision == _acceptedSelectionRevision;

        void Open(WorkbenchView view)
        {
            if (DocumentsCurrent()) setDocs(docs.Open(view));
        }
        void ActivateDocument(WorkbenchView view)
        {
            if (DocumentsCurrent()) setDocs(docs.Activate(view));
        }
        void CloseDocument(WorkbenchView view)
        {
            if (DocumentsCurrent()) setDocs(docs.Close(view));
        }
        void NextDocument(bool reverse)
        {
            if (DocumentsCurrent()) setDocs(docs.Cycle(reverse));
        }
        void PreviousDocument()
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

        void HandleDocumentKeyboard(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            if (args.Handled || !DocumentsCurrent()) return;
            static bool Down(Windows.System.VirtualKey key) =>
                (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key) &
                    Windows.UI.Core.CoreVirtualKeyStates.Down) ==
                    Windows.UI.Core.CoreVirtualKeyStates.Down;
            DocumentShortcut chord = DocumentShortcutResolver.Resolve(args.Key.ToString(),
                Down(Windows.System.VirtualKey.Control), Down(Windows.System.VirtualKey.Shift),
                Down(Windows.System.VirtualKey.Menu));
            switch (chord)
            {
                case DocumentShortcut.OpenPublication:
                    if (!busy) _ = BrowseAsync();
                    else return;
                    break;
                case DocumentShortcut.CloseActive:
                    CloseDocument(docs.Active);
                    break;
                case DocumentShortcut.NextTab:
                    NextDocument(false);
                    break;
                case DocumentShortcut.PreviousTab:
                    NextDocument(true);
                    break;
                case DocumentShortcut.Back:
                    GoBack();
                    break;
                case DocumentShortcut.Forward:
                    GoForward();
                    break;
                default:
                    return; // No F12, fake find, palette or EDA shortcut.
            }
            args.Handled = true;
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
            if (!stale && selection.Resolve(bindings, docs.Revision) is not null &&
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

        async Task OpenAsync(string candidate)
        {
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
            _suspendSelection = stale;
            setBusy(false);
            setMessage("Load cancelled · previous accepted snapshot retained.");
        }

        void Refresh()
        {
            if (path is not null && !busy) _ = OpenAsync(path);
        }

        void CloseActive() => CloseDocument(docs.Active);

        UseEffect(() =>
        {
            if (StartupOptions.InitialProject is { } initial)
                _ = OpenAsync(initial);
            return () => _loadGate.Dispose();
        }, "startup-only");

        Element active = WorkspaceRouter.Render(docs.Active, workspace, Open, () => _ = BrowseAsync(),
            selectedNode, SelectNode, stale, docs.Revision, ShowSourceDetails,
            bindings, selectedBinding, SelectBinding, pinnedSource, pinSource,
            sourceEditor, SaveSourceEditor);

        Element menu = Component<MainMenuBar, MainMenuProps>(new(
            () => _ = BrowseAsync(), Refresh, Cancel, Open,
            () => setExplorer(!showExplorer), () => setInspector(!showInspector),
            () => setOutput(!showOutput), CloseActive, () => NextDocument(false),
            () => NextDocument(true), PreviousDocument, GoBack, GoForward,
            workspace is not null, busy));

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
        Element output = Component<OutputPanel, OutputProps>(new(workspace, message));
        Element status = Component<StatusBar, StatusBarProps>(new(
            workspace?.Project.Title ?? "No project", docs.Revision,
            workspace is not null, busy,
            stale ? "STALE · previous accepted snapshot" : message));

        return Component<WorkspaceLayout, WorkspaceLayoutProps>(new(
            menu, toolbar, explorer, documents, inspector, output, status,
            showExplorer, showInspector, showOutput, HandleDocumentKeyboard));
    }
}

