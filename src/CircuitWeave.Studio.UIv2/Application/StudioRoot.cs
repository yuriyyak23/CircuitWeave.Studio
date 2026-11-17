using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Panels;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Shell;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Localization;
using Windows.ApplicationModel.DataTransfer;
using Microsoft.UI.Xaml;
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
    private readonly ProjectLoadGate _setupInspectionGate = new();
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
        (UiUserPreferences preferences, Action<UiUserPreferences>? setPreferences) =
            UseState(StartupOptions.Preferences);
        (UiUserPreferences? wizardDraft, Action<UiUserPreferences?>? setWizardDraft) =
            UseState<UiUserPreferences?>(null);
        (int wizardStep, Action<int>? setWizardStep) = UseState(0);
        (PassiveSetupInspection inspection, Action<PassiveSetupInspection>? setInspection) =
            UseState(PassiveSetupInspection.NotRun);
        (string setupMessage, Action<string>? setSetupMessage) = UseState("");

        UseEffect(() =>
        {
            // Display preference only; never affect accepted publication or receipt bytes.
            if (ReactorApp.PrimaryWindow?.NativeWindow.Content is FrameworkElement root)
                root.RequestedTheme = preferences.Theme switch
                {
                    UiThemeChoice.Light => ElementTheme.Light,
                    UiThemeChoice.Dark => ElementTheme.Dark,
                    _ => ElementTheme.Default
                };
        }, preferences.Theme);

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
        void BeginSettings()
        {
            if (!DocumentsCurrent()) return;
            setWizardDraft(preferences);
            setWizardStep(0);
            setSetupMessage("");
            Open(WorkbenchView.Settings);
        }
        void ChangeDraft(UiUserPreferences next)
        {
            if (!DocumentsCurrent() || docs.Active != WorkbenchView.Settings) return;
            _setupInspectionGate.Cancel();
            setInspection(PassiveSetupInspection.NotRun);
            setWizardDraft(next);
        }
        void ExitSettings(bool finish)
        {
            if (!DocumentsCurrent() || docs.Active != WorkbenchView.Settings) return;
            _setupInspectionGate.Cancel();
            if (finish && wizardDraft is not null)
            {
                if (!UiPreferenceStore.TrySave(wizardDraft, out string reason))
                {
                    setSetupMessage("Settings not saved: " + reason + ". Previous preferences retained.");
                    return;
                }
                setPreferences(wizardDraft);
            }
            setWizardDraft(null);
            setDocs(docs.Close(WorkbenchView.Settings));
        }
        async Task PickSetupPathAsync(string kind)
        {
            UiUserPreferences? expected = wizardDraft;
            if (expected is null || !DocumentsCurrent() || docs.Active != WorkbenchView.Settings) return;
            try
            {
                string? chosen = kind switch
                {
                    "profile" => await ProjectPicker.PickNamedJsonAsync("external-tools.local.json"),
                    "report" => await ProjectPicker.PickNamedJsonAsync("installation-report.json"),
                    "root" => await ProjectPicker.PickInstallationRootAsync(),
                    _ => null
                };
                if (chosen is null || !_setupInspectionGateSafe() ||
                    !ReferenceEquals(wizardDraft, expected)) return;
                UiUserPreferences next = kind switch
                {
                    "profile" => expected with { ProfilePath = chosen },
                    "report" => expected with { ReportPath = chosen },
                    "root" => expected with { InstallRoot = chosen },
                    _ => expected
                };
                ChangeDraft(next);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                setSetupMessage("Path selection refused: " + ex.GetType().Name + ". No changes saved.");
            }
        }
        bool _setupInspectionGateSafe() => DocumentsCurrent() && docs.Active == WorkbenchView.Settings;
        async Task InspectSetupAsync()
        {
            UiUserPreferences selected = wizardDraft ?? preferences;
            (int Epoch, CancellationToken Token) ticket;
            try { ticket = _setupInspectionGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setInspection(PassiveSetupInspection.NotRun with { Status = "Inspecting local profile · no launch…" });
            try
            {
                PassiveSetupInspection result = await PassiveSetupInspector.InspectAsync(selected, ticket.Token);
                if (_setupInspectionGate.IsCurrent(ticket.Epoch, ticket.Token) &&
                    DocumentsCurrent() && (docs.Active == WorkbenchView.Settings || docs.Active == WorkbenchView.Tools))
                    setInspection(result);
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
        }
        async Task OpenSetupInstructionsAsync()
        {
            try
            {
                // Explicit external browser navigation; no installer or EDA invocation.
                bool opened = await Windows.System.Launcher.LaunchUriAsync(new Uri(
                    "https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/architecture/EXTERNAL_TOOL_SETUP.md"));
                if (!opened) setSetupMessage("Setup instructions could not be opened.");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or
                System.Runtime.InteropServices.COMException)
            { setSetupMessage("Setup instructions unavailable: " + ex.GetType().Name); }
        }
        void CopyPinCommand()
        {
            if (inspection.PinCommand is null) return;
            try
            {
                DataPackage package = new();
                package.SetText(inspection.PinCommand);
                Clipboard.SetContent(package);
                setSetupMessage("Pin command copied; not executed.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or
                System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            { setSetupMessage("Clipboard unavailable; no execution attempted."); }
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
                UiUserPreferences remembered = UiPreferenceStore.RememberAccepted(preferences, accepted.ProjectPath);
                setPreferences(remembered);
                bool recentPersisted = UiPreferenceStore.TrySave(remembered, out _);
                setWizardDraft(null);
                _setupInspectionGate.Cancel();
                setMessage("Validated publication bytes · Structural only · NOT VERIFIED · S02 " +
                    projection.Availability + (recentPersisted ? "" : " · Recent not saved"));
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

        void CloseActive()
        {
            if (docs.Active == WorkbenchView.Settings) ExitSettings(false);
            else CloseDocument(docs.Active);
        }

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
                case StudioCommandId.OpenSettings: BeginSettings(); break;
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
                _loadGate.Dispose();
                _setupInspectionGate.Dispose();
            };
        }, "startup-only");

        Element active = WorkspaceRouter.Render(docs.Active, workspace, Open, () => _ = BrowseAsync(),
            selectedNode, SelectNode, stale, docs.Revision, ShowSourceDetails,
            bindings, selectedBinding, SelectBinding, pinnedSource, pinSource,
            sourceEditor, SaveSourceEditor,
            (manifestId, lockId) =>
            {
                if (workspace is not null)
                    _ = SelectBindingArtifactsAsync(workspace, docs.Revision, manifestId, lockId);
            }, bindingChoiceBusy, CancelBindingArtifacts,
            new SettingsSetupProps(wizardDraft ?? preferences, wizardStep, path, setupMessage, inspection,
                preferences.Recent, step => setWizardStep(step), ChangeDraft,
                () => _ = BrowseAsync(), recent => _ = OpenAsync(recent),
                kind => _ = PickSetupPathAsync(kind), () => _ = InspectSetupAsync(),
                CopyPinCommand, () => _ = OpenSetupInstructionsAsync(),
                () => ExitSettings(true), () => ExitSettings(false)),
            inspection, () => _ = InspectSetupAsync(), BeginSettings);

        Element menu = Component<MainMenuBar, MainMenuProps>(new(
            () => _ = BrowseAsync(), Refresh, Cancel, Open,
            () => setExplorer(!showExplorer), () => setInspector(!showInspector),
            () => setOutput(!showOutput), CloseActive, workspace is not null, busy,
            () => ShowPalette(ShellPaletteMode.QuickOpen),
            () => ShowPalette(ShellPaletteMode.Commands),
            () => NextRecent(false), () => NextRecent(true),
            ReturnRecent, GoBack, GoForward, BeginSettings, wizardDraft?.Language ?? preferences.Language));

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
                Open, ExecuteUiCommand, ClosePalette, workspace is not null, busy,
                wizardDraft?.Language ?? preferences.Language))
                .WithKey("palette:" + palette + ":" + docs.Revision);

        Element output = Component<OutputPanel, OutputProps>(new(workspace,
            setupMessage.Length == 0 ? message : setupMessage));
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

