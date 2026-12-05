using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Comparison;
using Windows.ApplicationModel.DataTransfer;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Panels;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Traceability;
using CircuitWeave.Studio.UIv2.Shell;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Views;
using Microsoft.UI.Xaml;
using CircuitWeave.Studio.UIv2.Tooling;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.ToolProviders;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.WaveformViewers;
using CircuitWeave.Studio.UIv2.Waveforms;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.UIv2.Physical;

namespace CircuitWeave.Studio.UIv2.Application;

/// <summary>
/// UI composition and explicit-action orchestration. A validated StudioWorkspaceSession
/// is the publication data source; external launches remain behind bounded ToolProviders.
/// This layer is not a process registry, verification authority or raw project parser.
/// </summary>
internal sealed class StudioRoot : Component
{
    private static readonly string? RepositorySamplePath =
        RepositorySampleLocator.Find(AppContext.BaseDirectory);
    private readonly ReadOnlyProjectGateway _gateway = new();
    private readonly AcceptedBindingsReader _bindingReader = new();
    private readonly ProjectLoadGate _loadGate = new();
    private readonly ProjectLoadGate _rtlEndpointGate = new();
    private readonly ProjectLoadGate _bindingChoiceGate = new();
    private readonly ProjectLoadGate _comparisonGate = new();
    private readonly ProjectLoadGate _templateGate = new();
    private readonly ProjectLoadGate _toolSettingsGate = new();
    private readonly ProjectLoadGate _toolInspectionGate = new();
    private readonly ProjectLoadGate _physicalYosysGate = new();
    private readonly ProjectLoadGate _physicalNextpnrGate = new();
    private readonly ProjectLoadGate _physicalOpenRoadGate = new();
    private readonly ProjectLoadGate _physicalPowerGate = new();
    private readonly ProjectLoadGate _physicalOpenStaGate = new();
    private readonly ProjectLoadGate _graphvizGate = new();
    private readonly ProjectLoadGate _gtkWaveGate = new();
    private readonly ProjectLoadGate _veribleGate = new();
    private readonly ProjectLoadGate _iverilogGate = new();
    private readonly ProjectLoadGate _setupInspectionGate = new();
    private readonly ProjectLoadGate _setupPathGate = new();
    private StudioProjectWatcher? _manifestWatcher;
    private ManifestWatchIdentity? _manifestWatchIdentity;
    private long _manifestWatchGeneration;
    private bool _setupPathViewActive;
    private string? _selectedToolProfile;
    private AcceptedWorkspaceState _acceptedWorkspace = AcceptedWorkspaceState.Initial;
    private bool _suspendSelection;

    public override Element Render()
    {
        // The field is the latest UI-thread commit; the hook renders that same immutable value.
        (AcceptedWorkspaceState renderedWorkspace, Action<AcceptedWorkspaceState>? setAcceptedWorkspace) =
            UseState(_acceptedWorkspace);
        StudioWorkspaceSession? workspace = renderedWorkspace.Session;
        BindingMatrixSnapshot? bindings = renderedWorkspace.Bindings;
        DocumentWorkspace docs = renderedWorkspace.Documents;
        bool stale = renderedWorkspace.IsStale;
        string? path = renderedWorkspace.Path;
        (ToolProfileSnapshot tools, Action<ToolProfileSnapshot>? setTools) = UseState(ToolProfileSnapshot.NotLoaded);
        (bool toolsLoading, Action<bool>? setToolsLoading) = UseState(false);
        (bool toolInspecting, Action<bool>? setToolInspecting) = UseState(false);
        (bool physicalYosysRunning, Action<bool>? setPhysicalYosysRunning) = UseState(false);
        (YosysWslStructuralResult? physicalYosysResult, Action<YosysWslStructuralResult?>? setPhysicalYosysResult) =
            UseState<YosysWslStructuralResult?>(null);
        (bool physicalNextpnrRunning, Action<bool>? setPhysicalNextpnrRunning) = UseState(false);
        (NextpnrWslPhysicalResult? physicalNextpnrResult, Action<NextpnrWslPhysicalResult?>? setPhysicalNextpnrResult) =
            UseState<NextpnrWslPhysicalResult?>(null);
        (bool physicalOpenRoadRunning, Action<bool>? setPhysicalOpenRoadRunning) = UseState(false);
        (OpenRoadWslPhysicalResult? physicalOpenRoadResult, Action<OpenRoadWslPhysicalResult?>? setPhysicalOpenRoadResult) =
            UseState<OpenRoadWslPhysicalResult?>(null);
        (bool physicalPowerRunning, Action<bool>? setPhysicalPowerRunning) = UseState(false);
        (OpenRoadWslPhysicalResult? physicalPowerResult, Action<OpenRoadWslPhysicalResult?>? setPhysicalPowerResult) =
            UseState<OpenRoadWslPhysicalResult?>(null);
        (bool physicalOpenStaRunning, Action<bool>? setPhysicalOpenStaRunning) = UseState(false);
        (OpenStaWslTimingResult? physicalOpenStaResult, Action<OpenStaWslTimingResult?>? setPhysicalOpenStaResult) =
            UseState<OpenStaWslTimingResult?>(null);
        (BindingRowSelection? selectedBinding, Action<BindingRowSelection?>? setSelectedBinding) = UseState<BindingRowSelection?>(null);
        (string? selectedNode, Action<string?>? setSelectedNode) = UseState<string?>(null);
        (ExactSourceTarget? definitionTarget, Action<ExactSourceTarget?>? setDefinitionTarget) =
            UseState<ExactSourceTarget?>(null);
        (TraceabilitySnapshot? traceBaseline, Action<TraceabilitySnapshot?>? pinTraceBaseline) =
            UseState<TraceabilitySnapshot?>(null);
        (SourceWorkspaceSelection? selectedSource, Action<SourceWorkspaceSelection?>? setSelectedSource) = UseState<SourceWorkspaceSelection?>(null);
        (SourceComparisonPin? pinnedSource, Action<SourceComparisonPin?>? pinSource) = UseState<SourceComparisonPin?>(null);
        (SourceEditorUiState? sourceEditor, Action<SourceEditorUiState>? setSourceEditor) =
            UseState(SourceEditorUiState.Initial(null, 0));
        (RtlPhysicalHandoff? physicalHint, Action<RtlPhysicalHandoff?> setPhysicalHint) =
            UseState<RtlPhysicalHandoff?>(null);
        (ImportTemplateUiState import, Action<ImportTemplateUiState>? setImport) =
            UseState(ImportTemplateUiState.Initial);
        (UiLayoutState layout, Action<UiLayoutState>? setLayout) = UseState(new UiLayoutState());
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (bool bindingChoiceBusy, Action<bool>? setBindingChoiceBusy) = UseState(false);
        (bool manifestWatchEnabled, Action<bool>? setManifestWatchEnabled) = UseState(false);
        (string manifestWatchNotice, Action<string>? setManifestWatchNotice) = UseState("Monitoring is off.");
        (string? message, Action<string>? setMessage) = UseState(StartupOptions.Error ?? "Choose a publication to begin.");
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
        (UiUserPreferences preferences, Action<UiUserPreferences>? setPreferences) =
            UseState(StartupOptions.Preferences);
        (UiUserPreferences? wizardDraft, Action<UiUserPreferences?>? setWizardDraft) =
            UseState<UiUserPreferences?>(null);
        (int wizardStep, Action<int>? setWizardStep) = UseState(0);
        (PassiveSetupInspection inspection, Action<PassiveSetupInspection>? setInspection) =
            UseState(PassiveSetupInspection.NotRun);
        (string setupMessage, Action<string>? setSetupMessage) = UseState("");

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
        void PublishAccepted(AcceptedWorkspaceState next)
        {
            if (ReferenceEquals(next, _acceptedWorkspace)) return;
            _acceptedWorkspace = next;
            setAcceptedWorkspace(next);
        }

        // Binding reads and freshness changes merge into the latest accepted value,
        // never a captured render's documents or other presentation choices.
        void SetBindings(BindingMatrixSnapshot? next)
        {
            AcceptedWorkspaceState? updated = _acceptedWorkspace.TryWithBindings(
                renderedWorkspace.Identity, next);
            if (updated is not null) PublishAccepted(updated);
        }

        void SetStale(bool value)
        {
            AcceptedWorkspaceState? updated = _acceptedWorkspace.TryWithStale(
                renderedWorkspace.Identity, value);
            if (updated is not null) PublishAccepted(updated);
        }

        // A TabView/menu callback from the old accepted revision may run after
        // a new publication was admitted. Guard every document mutation.
        bool DocumentsCurrent() =>
            _acceptedWorkspace.Identity.Matches(workspace, docs.Revision) &&
            (workspace is null || docs.ProjectId == workspace.Project.ProjectId);

        // Invalidate only publication/tool-bound UI state; no process launch or admission.
        void InvalidatePublicationToolState()
        {
            _rtlEndpointGate.Cancel();
            _physicalYosysGate.Cancel();
            _physicalNextpnrGate.Cancel();
            _physicalOpenRoadGate.Cancel();
            _physicalOpenStaGate.Cancel();
            _physicalPowerGate.Cancel();
            setPhysicalYosysRunning(false);
            setPhysicalNextpnrRunning(false);
            setPhysicalOpenRoadRunning(false);
            setPhysicalOpenStaRunning(false);
            setPhysicalPowerRunning(false);
            setPhysicalYosysResult(null);
            setPhysicalNextpnrResult(null);
            setPhysicalOpenRoadResult(null);
            setPhysicalPowerResult(null);
            setPhysicalOpenStaResult(null);
            _graphvizGate.Cancel();
            _gtkWaveGate.Cancel();
            _veribleGate.Cancel();
            _iverilogGate.Cancel();
        }

        void DisposeManifestWatcher()
        {
            _manifestWatchGeneration++;
            StudioProjectWatcher? old = _manifestWatcher;
            _manifestWatcher = null;
            _manifestWatchIdentity = null;
            old?.Dispose();
        }

        void ReportManifestWatchSignal(ManifestWatchIdentity identity, long generation, bool fault)
        {
            // FileSystemWatcher invokes on a worker thread. Never mutate Reactor state there.
            ManifestWatchSignalRouter.Dispatch(
                enqueue: action => { ReactorApp.UIDispatcher?.TryEnqueue(() => action()); },
                readCurrent: () => new ManifestWatchContext(
                    _manifestWatcher is not null, _manifestWatchIdentity, _manifestWatchGeneration,
                    _acceptedWorkspace.Identity.Session, _acceptedWorkspace.Identity.Session?.Project.ProjectId,
                    _acceptedWorkspace.Identity.Revision, _acceptedWorkspace.Identity.Session?.ProjectPath),
                apply: (outcome, isFault) =>
            {
                if (outcome.StopMonitoring) DisposeManifestWatcher();
                if (outcome.StopMonitoring) setManifestWatchEnabled(false);
                if (outcome.MarkStale)
                {
                    InvalidatePublicationToolState();
                    _loadGate.Cancel();
                    _bindingChoiceGate.Cancel();
                    setBindingChoiceBusy(false);
                    setBusy(false);
                    _suspendSelection = true;
                    SetStale(true);
                }
                string notice = isFault
                    ? "Manifest monitoring failed; the accepted capture is retained as stale. Re-open it explicitly to revalidate."
                    : "The publication manifest changed; the accepted capture is retained as stale. Re-open it explicitly to revalidate.";
                setManifestWatchNotice(notice);
                setMessage(notice);
            }, identity: identity, generation: generation, fault: fault);
        }

        void ToggleManifestWatch()
        {
            if (_manifestWatcher is not null)
            {
                DisposeManifestWatcher();
                setManifestWatchEnabled(false);
                setManifestWatchNotice("Manifest monitoring stopped. The accepted capture was not changed.");
                return;
            }
            if (workspace is null || stale || busy || !DocumentsCurrent()) return;

            try
            {
                ManifestWatchIdentity identity = new(workspace,
                    workspace.Project.ProjectId, docs.Revision, workspace.ProjectPath);
                StudioProjectWatcher watcher = new(identity.ManifestPath);
                long generation = ++_manifestWatchGeneration;
                watcher.ArtifactsChanged += (_, _) => ReportManifestWatchSignal(identity, generation, fault: false);
                watcher.Faulted += (_, _) => ReportManifestWatchSignal(identity, generation, fault: true);
                _manifestWatchIdentity = identity;
                _manifestWatcher = watcher;
                setManifestWatchEnabled(true);
                setManifestWatchNotice("Watching studio.project.json only. A change never reloads or accepts data automatically.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidOperationException or System.Security.SecurityException)
            {
                DisposeManifestWatcher();
                setManifestWatchEnabled(false);
                setManifestWatchNotice("Manifest monitoring could not start. The snapshot was not changed.");
            }
        }

        void CommitDocuments(DocumentWorkspace next)
        {
            AcceptedWorkspaceState? updated = _acceptedWorkspace.TryWithDocuments(
                renderedWorkspace.Identity, docs, next);
            if (updated is not null) PublishAccepted(updated);
        }

        void Open(WorkbenchView view)
        {
            if (!DocumentsCurrent()) return;
            if (view != WorkbenchView.Settings) _setupPathGate.Cancel();
            CommitDocuments(docs.Open(view));
            ClosePalette();
        }
        _setupPathViewActive = docs.Active == WorkbenchView.Settings && docs.ActiveArtifact is null;
        UiThemeChoice displayTheme = _setupPathViewActive && wizardDraft is not null
            ? wizardDraft.Theme
            : preferences.Theme;
        ElementTheme requestedTheme = displayTheme switch
        {
            UiThemeChoice.Light => ElementTheme.Light,
            UiThemeChoice.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        void BeginSettings()
        {
            if (!DocumentsCurrent()) return;
            _setupPathGate.Cancel();
            _setupInspectionGate.Cancel();
            bool settingsTabAlreadyOpen = docs.Tabs.Contains(WorkbenchView.Settings);
            bool resumeOpenDraft = settingsTabAlreadyOpen && wizardDraft is not null;
            setWizardDraft(SettingsWizardDraftPolicy.SelectDraft(
                settingsTabAlreadyOpen, wizardDraft, preferences));
            if (!resumeOpenDraft)
            {
                setInspection(PassiveSetupInspection.NotRun);
                setWizardStep(0);
                setSetupMessage("");
            }
            Open(WorkbenchView.Settings);
        }
        void ChangeDraft(UiUserPreferences next)
        {
            if (!DocumentsCurrent() || docs.Active != WorkbenchView.Settings) return;
            _setupInspectionGate.Cancel();
            _setupPathGate.Cancel();
            setInspection(PassiveSetupInspection.NotRun);
            setWizardDraft(next);
        }
        void ExitSettings(bool finish)
        {
            if (!DocumentsCurrent() || docs.Active != WorkbenchView.Settings) return;
            _setupInspectionGate.Cancel();
            _setupPathGate.Cancel();
            if (finish && wizardDraft is not null)
            {
                if (!UiPreferenceStore.TrySave(wizardDraft, out string reason))
                {
                    setSetupMessage("Settings not saved: " + reason + ". Previous preferences retained.");
                    return;
                }
                setPreferences(wizardDraft);
                // A confirmed profile hint applies to the current Tool Center capture.
                if (!string.Equals(wizardDraft.ProfilePath, preferences.ProfilePath,
                    StringComparison.OrdinalIgnoreCase))
                    _ = LoadToolsAsync(wizardDraft.ProfilePath);
            }
            setWizardDraft(null);
            CommitDocuments(docs.Close(WorkbenchView.Settings));
        }
        async Task PickSetupPathAsync(string kind)
        {
            UiUserPreferences? expected = wizardDraft;
            if (expected is null || !DocumentsCurrent() || !_setupPathViewActive) return;
            OperationTicket ticket;
            try { ticket = _setupPathGate.Begin(); }
            catch (ObjectDisposedException) { return; }

            bool OwnsSelection() => _setupPathGate.IsCurrent(ticket) &&
                DocumentsCurrent() && _setupPathViewActive;
            try
            {
                string? chosen = kind switch
                {
                    "profile" => await ProjectPicker.PickNamedJsonAsync("external-tools.local.json"),
                    "report" => await ProjectPicker.PickNamedJsonAsync("installation-report.json"),
                    "root" => await ProjectPicker.PickInstallationRootAsync(),
                    _ => null
                };
                if (UiPreferenceStore.StagePickedPath(expected, kind, chosen, OwnsSelection()) is { } next)
                    ChangeDraft(next);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                if (OwnsSelection())
                    setSetupMessage("Path selection refused: " + ex.GetType().Name + ". No changes saved.");
            }
        }

        async Task InspectSetupAsync()
        {
            if (wizardDraft is not { } selected || !DocumentsCurrent() || !_setupPathViewActive)
                return;
            OperationTicket ticket;
            try { ticket = _setupInspectionGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setInspection(PassiveSetupInspection.NotRun with { Status = "Inspecting local profile · no launch…" });
            try
            {
                PassiveSetupInspection result = await PassiveSetupInspector.InspectAsync(selected, ticket.Token);
                if (_setupInspectionGate.IsCurrent(ticket) &&
                    DocumentsCurrent() && _setupPathViewActive)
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
            if (!DocumentsCurrent() || !_setupPathViewActive || inspection.PinCommand is null)
                return;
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
            if (!DocumentsCurrent()) return;
            if (view != WorkbenchView.Settings) _setupPathGate.Cancel();
            CommitDocuments(docs.Activate(view));
        }
        void CloseDocument(WorkbenchView view)
        {
            if (!DocumentsCurrent()) return;
            if (view == WorkbenchView.Settings)
            {
                _setupInspectionGate.Cancel();
                _setupPathGate.Cancel();
                setWizardDraft(null);
            }
            if (view == WorkbenchView.ImportTemplate)
            {
                _templateGate.Cancel();
                setImport(ImportTemplateUiState.Initial);
            }
            CommitDocuments(docs.Close(view));
        }
        void NextRecent(bool backwards)
        {
            if (DocumentsCurrent()) CommitDocuments(docs.CycleDocumentRecent(workspace, backwards));
        }
        void ReturnRecent()
        {
            if (DocumentsCurrent()) CommitDocuments(docs.PreviousDocument());
        }
        void GoBack()
        {
            if (DocumentsCurrent()) CommitDocuments((docs with { Artifacts = docs.Artifacts.Deactivate() }).Back());
        }
        void GoForward()
        {
            if (DocumentsCurrent()) CommitDocuments((docs with { Artifacts = docs.Artifacts.Deactivate() }).Forward());
        }
        bool CanMutateArtifact(ArtifactDocumentIdentity? key = null) =>
            DocumentsCurrent() && workspace is not null && !stale && !busy &&
            !_suspendSelection && (key is null || key.IsAdmitted(workspace, docs.Revision));

        void OpenArtifact(StudioArtifactInspection inspection)
        {
            if (!CanMutateArtifact()) return;
            ArtifactDocumentIdentity? key = ArtifactDocumentIdentity.Capture(
                workspace, docs.Revision, inspection);
            if (key is not null)
            {
                CommitDocuments(docs.OpenArtifact(workspace, key));
                ClosePalette();
            }
            else setMessage("Blocked: artifact does not have one exact SHA/size admission.");
        }

        void ActivateArtifact(ArtifactDocumentIdentity key)
        {
            if (CanMutateArtifact(key)) CommitDocuments(docs.ActivateArtifact(workspace, key));
        }
        void CloseArtifact(ArtifactDocumentIdentity key)
        {
            if (CanMutateArtifact(key)) CommitDocuments(docs.CloseArtifact(key));
        }
        void TogglePinArtifact(ArtifactDocumentIdentity key)
        {
            if (CanMutateArtifact(key)) CommitDocuments(docs.PinArtifact(key));
        }
        void MoveArtifact(ArtifactDocumentIdentity key, int index)
        {
            if (CanMutateArtifact(key)) CommitDocuments(docs.MoveArtifact(key, index));
        }
        void ToggleSplit()
        {
            if (!CanMutateArtifact()) return;
            if (docs.StageSecondary is not null)
            {
                CommitDocuments(docs.ToggleStageSplit());
                return;
            }
            if (docs.Artifacts.Secondary is not null || docs.Artifacts.Tabs.Any(t => t.Key != docs.ActiveArtifact))
                CommitDocuments(docs.ToggleArtifactSplit());
            else
                CommitDocuments(docs.ToggleStageSplit());
        }
        void ShowSecondary(ArtifactDocumentIdentity key)
        {
            if (CanMutateArtifact(key)) CommitDocuments(docs.ShowSecondaryArtifact(key));
        }
        void SelectArtifactLine(ArtifactDocumentIdentity key, int line)
        {
            if (!CanMutateArtifact(key) || key.ViewKind != "SystemVerilog") return;
            RtlArtifactDocument? rtl = RtlWorkspaceProjection.From(workspace, docs.Revision)
                .SingleOrDefault(x => x.Identity.HasExactIdentity(
                    key.ProjectId, key.Revision, key.ArtifactId, key.Sha256, "Code"));
            int visible = rtl?.CanDisplay == true
                ? RtlTextProjection.Create(rtl.Text).Page(0).Count : 0;
            CommitDocuments(docs.SelectArtifactLine(key, line, visible));
        }

        void SaveUiLayout()
        {
            if (!CanMutateArtifact()) return;
            bool saved = UiLayoutStore.TrySave(UiLayoutStore.Capture(docs, layout));
            setMessage(saved ? "UI-only layout saved; not project/evidence state." :
                "UI layout unavailable: settings path could not be written safely.");
        }
        void RestoreUiLayout()
        {
            if (!CanMutateArtifact()) return;
            UiLayoutProfile? profile = UiLayoutStore.Load();
            DocumentWorkspace restored = UiLayoutStore.Restore(docs, workspace, profile);
            CommitDocuments(restored);
            bool admitted = profile is not null && profile.ProjectId == docs.ProjectId &&
                restored.Artifacts.Tabs.Count == profile.Artifacts.Count &&
                (profile.ActiveId is null ||
                 restored.ActiveArtifact?.ArtifactId == profile.ActiveId) &&
                (profile.SecondaryId is null ||
                 restored.Artifacts.Secondary?.ArtifactId == profile.SecondaryId);
            setLayout(admitted ? profile!.Layout.Normalize() : new UiLayoutState());
            setMessage(admitted
                ? "UI-only layout restored after exact current-session revalidation."
                : "Invalid/missing layout or artifact identity: safe defaults restored.");
        }
        void ResetUiLayout()
        {
            if (!DocumentsCurrent()) return;
            CommitDocuments(docs with { Artifacts = ArtifactTabState.Empty });
            setLayout(new UiLayoutState());
        }
        void ReopenClosedArtifact()
        {
            if (!CanMutateArtifact()) return;
            ArtifactDocumentIdentity? recent = docs.Artifacts.ClosedMru
                .FirstOrDefault(x => x.IsAdmitted(workspace, docs.Revision));
            if (recent is not null) CommitDocuments(docs.OpenArtifact(workspace, recent));
        }

        void SelectNode(string id)
        {
            // Reject graph callbacks from stale accepted sessions/revisions.
            if (!_suspendSelection && !stale &&
                _acceptedWorkspace.Identity.Matches(workspace, docs.Revision) &&
                workspace is not null && workspace.Graph.Nodes.Count(n => n.Id == id) == 1)
                setSelectedNode(id);
        }

        bool CanExactDefinition() =>
            DocumentsCurrent() && !stale && !busy &&
            docs.Active == WorkbenchView.Hwir && workspace is not null &&
            ExactSourceTargets.Resolve(workspace, selectedNode, docs.Revision, stale) is not null;

        void OpenExactDefinition()
        {
            if (!CanExactDefinition() || workspace is null)
            {
                setMessage("F12 Blocked: requires active HWIR, unique admitted source-map row, positive line, exact manifest/graph SHA and current revision.");
                return;
            }
            ExactSourceTarget? target = ExactSourceTargets.Resolve(workspace, selectedNode,
                docs.Revision, stale);
            if (target is null) return;
            setDefinitionTarget(target);
            CommitDocuments(docs.Open(WorkbenchView.Verification));
            ClosePalette();
            setMessage("Exact published source location in Traceability · structural only, NOT VERIFIED.");
        }

        void SelectBinding(BindingRowSelection selection)
        {
            if (!_suspendSelection && !stale && !bindingChoiceBusy &&
                _acceptedWorkspace.Identity.Matches(workspace, docs.Revision) &&
                selection.Resolve(bindings, docs.Revision) is not null &&
                workspace is not null && workspace.Project.ProjectId == selection.Document.ProjectId)
            {
                setSelectedBinding(selection);
                setLayout(layout with { InspectorVisible = true });
            }
        }

        void SaveSourceEditor(SourceEditorUiState next)
        {
            // Old callbacks from a discarded page/revision cannot change the active editor.
            if (workspace is not null && _acceptedWorkspace.Identity.Matches(workspace, docs.Revision) &&
                next.IsCurrent(workspace.Project.ProjectId, docs.Revision))
            {
                if (docs.ActiveArtifact is null && docs.Active == WorkbenchView.Sources &&
                    next.FactsVisible && layout.InspectorVisible)
                    setLayout(layout with { InspectorVisible = false });
                setSourceEditor(next);
            }
        }

        void ShowSourceDetails(SourceWorkspaceSelection? selection)
        {
            if (!DocumentsCurrent()) return;
            if (selection is not null &&
                (workspace is null ||
                 !selection.IsCurrent(workspace, docs.Revision))) return;
            setSelectedSource(selection);
            if (sourceEditor is { FactsVisible: true })
                setSourceEditor(sourceEditor with { FactsVisible = false });
            setLayout(layout with { InspectorVisible = true });
        }

        void ChangeBindingArtifacts()
        {
            // Picking a different accepted ID invalidates the previous pair and
            // its Inspector immediately, even before the explicit re-read starts.
            if (workspace is null || stale || _suspendSelection ||
                !_acceptedWorkspace.Identity.Matches(workspace, docs.Revision)) return;
            _bindingChoiceGate.Cancel();
            setBindingChoiceBusy(false);
            setSelectedBinding(null);
            SetBindings(BindingMatrixSnapshot.Empty(workspace.Project.ProjectId,
                BindingMatrixAvailability.Blocked,
                "S02_PAIR_PENDING: selection changed; inspect the exact chosen pair."));
            setMessage("S02 pair changed · previous matrix/Inspector invalidated · NotRun.");
        }

        void CancelBindingArtifacts()
        {
            if (!bindingChoiceBusy || workspace is null || !DocumentsCurrent()) return;
            _bindingChoiceGate.Cancel();
            setBindingChoiceBusy(false);
            setSelectedBinding(null);
            SetBindings(BindingMatrixSnapshot.Empty(workspace.Project.ProjectId,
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
                !ReferenceEquals(_acceptedWorkspace.Identity.Session, expectedSession) ||
                docs.Revision != expectedRevision ||
                _acceptedWorkspace.Identity.Revision != expectedRevision)
                return;
            OperationTicket ticket;
            try { ticket = _bindingChoiceGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setBindingChoiceBusy(true);
            setSelectedBinding(null);
            SetBindings(null);
            setMessage("S02: inspecting explicitly selected accepted artifact bytes…");
            try
            {
                BindingMatrixSnapshot projection = await _bindingReader.ReadSelectedAsync(
                    expectedSession, manifestId, lockId, ticket.Token);
                if (!_bindingChoiceGate.IsCurrent(ticket) ||
                    !ReferenceEquals(workspace, expectedSession) ||
                    !ReferenceEquals(_acceptedWorkspace.Identity.Session, expectedSession) ||
                    docs.Revision != expectedRevision ||
                    _acceptedWorkspace.Identity.Revision != expectedRevision || stale ||
                    _suspendSelection)
                    return;
                SetBindings(projection);
                setMessage("S02 explicit artifact selection · " + projection.Availability +
                    " · independent qualification NOT RUN");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_bindingChoiceGate.IsCurrent(ticket) &&
                    _acceptedWorkspace.Identity.Matches(expectedSession, expectedRevision))
                {
                    SetBindings(BindingMatrixSnapshot.Empty(expectedSession.Project.ProjectId,
                        BindingMatrixAvailability.Blocked,
                        "S02_CHOICE_REFUSED: " + ex.GetType().Name));
                    setMessage("S02 explicit artifact selection refused: " + ex.GetType().Name);
                }
            }
            finally
            {
                if (_bindingChoiceGate.IsCurrent(ticket))
                    setBindingChoiceBusy(false);
            }
        }


        // The import wizard owns only local, explicit authoring state. It is
        // independent of the accepted publication and has its own cancel gate.
        void StartImportTemplate()
        {
            if (!DocumentsCurrent()) return;
            _templateGate.Cancel();
            setImport(ImportTemplateUiState.Initial);
            Open(WorkbenchView.ImportTemplate);
        }

        void CancelImportTemplate()
        {
            _templateGate.Cancel();
            setImport(ImportTemplateUiState.Initial);
            CloseDocument(WorkbenchView.ImportTemplate);
        }

        void SaveImportTemplate(ImportTemplateUiState next)
        {
            if (DocumentsCurrent() && docs.Active == WorkbenchView.ImportTemplate &&
                !import.Busy && next.Step != ImportTemplateStep.Result)
                setImport(next);
        }

        Microsoft.UI.Xaml.Window ImportOwner() =>
            ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("Import picker requires the active UIv2 owner window.");

        async Task BrowseTemplateSourceAsync()
        {
            if (docs.Active != WorkbenchView.ImportTemplate || import.Busy) return;
            OperationTicket ticket;
            try { ticket = _templateGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setImport(import with { Busy = true, Notice = "Choosing local C# source…" });
            try
            {
                string? selected = await ImportTemplatePicker.PickSourceAsync(ImportOwner());
                if (!_templateGate.IsCurrent(ticket)) return;
                if (selected is null)
                {
                    setImport(ImportTemplateUiState.Initial with { Notice = "Source picker canceled; no writes." });
                    return;
                }
                ImportTemplateScan scanned = await ImportTemplateWorkflow.AnalyzeAsync(
                    selected, ticket.Token);
                if (!_templateGate.IsCurrent(ticket)) return;
                setImport(new ImportTemplateUiState(ImportTemplateStep.Types, Scan: scanned,
                    Notice: "Local syntax scan only; review all manual semantics."));
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_templateGate.IsCurrent(ticket))
                    setImport(ImportTemplateUiState.Initial with {
                        Notice = "Source scan Blocked: " + ex.GetType().Name + " · " + ex.Message });
            }
        }

        async Task BrowseTemplateDestinationAsync()
        {
            if (docs.Active != WorkbenchView.ImportTemplate || import.Busy ||
                !import.ManuallyReady || import.Scan is null ||
                import.Step is not (ImportTemplateStep.Preview or ImportTemplateStep.Destination))
                return;
            ImportTemplateScan scan = import.Scan;
            OperationTicket ticket;
            try { ticket = _templateGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setImport(import with { Busy = true, Notice = "Choosing new-file-only folder…" });
            try
            {
                string? directory = await ImportTemplatePicker.PickDestinationAsync(ImportOwner());
                if (!_templateGate.IsCurrent(ticket)) return;
                if (directory is null)
                {
                    setImport(import with { Busy = false, Notice = "Destination picker canceled; no writes." });
                    return;
                }
                ImportTemplatePlan plan = ImportTemplateWorkflow.Plan(scan,
                    directory, workspace?.ProjectPath);
                if (!_templateGate.IsCurrent(ticket)) return;
                setImport(import with { Busy = false, Step = ImportTemplateStep.Destination,
                    Plan = plan, Notice = "Output path reserved for preview ONLY; no file created." });
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_templateGate.IsCurrent(ticket))
                    setImport(import with { Busy = false, Plan = null, Step = ImportTemplateStep.Preview,
                        Notice = "Destination Blocked: " + ex.GetType().Name + " · " + ex.Message });
            }
        }

        async Task CreateTemplateAsync()
        {
            if (docs.Active != WorkbenchView.ImportTemplate ||
                import.Busy || import.Step != ImportTemplateStep.Destination ||
                !import.ManuallyReady || import.Scan is null || import.Plan is null)
                return;
            OperationTicket ticket;
            try { ticket = _templateGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            var expectedSession = workspace;
            long expectedRevision = docs.Revision;
            ImportTemplateScan scan = import.Scan;
            ImportTemplatePlan plan = import.Plan;
            setImport(import with { Busy = true, Notice = "Rechecking SHA and creating new file…" });
            try
            {
                ImportTemplateWriteResult result = await ImportTemplateWorkflow.CreateAsync(
                    scan, plan, expectedSession?.ProjectPath, ticket.Token);
                if (!_templateGate.IsCurrent(ticket) ||
                    !ReferenceEquals(expectedSession, _acceptedWorkspace.Identity.Session) ||
                    docs.Revision != expectedRevision) return;
                setImport(import with { Busy = false, Step = ImportTemplateStep.Result,
                    Result = result, Notice = "Accepted hardware publication is unchanged." });
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_templateGate.IsCurrent(ticket))
                    setImport(import with { Busy = false, Step = ImportTemplateStep.Result,
                        Result = new ImportTemplateWriteResult("Blocked",
                            ex.GetType().Name + ": " + ex.Message) });
            }
        }


        void PinComparisonPrimary()
        {
            if (workspace is null || stale || busy || _suspendSelection || !DocumentsCurrent() ||
                !ReferenceEquals(workspace, _acceptedWorkspace.Identity.Session)) return;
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
            OperationTicket ticket;
            try { ticket = _comparisonGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setComparisonBusy(true);
            setComparisonStatus("Independently validating secondary publication…");
            try
            {
                StudioLoadResult<StudioWorkspaceSession> admitted =
                    await _gateway.OpenAsync(candidate, ticket.Token);
                if (!_comparisonGate.IsCurrent(ticket)) return;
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
                if (!_comparisonGate.IsCurrent(ticket)) return;
                setComparePair(candidatePair);
                setCompareInventory(next);
                setPreviewComparison(false);
                setComparisonStatus("Two separately admitted immutable sessions · structural inventory only · NOT VERIFIED.");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_comparisonGate.IsCurrent(ticket))
                    setComparisonStatus("REFUSED secondary · previous pair retained · " + ex.GetType().Name);
            }
            finally
            {
                if (_comparisonGate.IsCurrent(ticket))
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

        async Task<bool> OpenAsync(string candidate, bool solutionFile = false, bool reloadCurrent = false,
            string? expectedProjectId = null, bool openSources = false, bool openHwir = false,
            string? producerRequestSha256 = null, byte[]? producerReceiptBytes = null,
            CancellationToken externalCancellationToken = default)
        {
            if (externalCancellationToken.IsCancellationRequested || !DocumentsCurrent()) return false;
            bool staleBeforeOpen = _acceptedWorkspace.IsStale;
            InvalidatePublicationToolState();
            DisposeManifestWatcher();
            setManifestWatchEnabled(false);
            setManifestWatchNotice("Monitoring is off until you enable it for an accepted publication.");
            _templateGate.Cancel();
            setImport(ImportTemplateUiState.Initial);
            _bindingChoiceGate.Cancel();
            setBindingChoiceBusy(false);
            OperationTicket ticket;
            try { ticket = _loadGate.Begin(); }
            catch (ObjectDisposedException) { return false; }
            using CancellationTokenSource loadCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, externalCancellationToken);
            CancellationToken loadToken = loadCancellation.Token;
            bool CanContinue()
            {
                if (!_loadGate.IsCurrent(ticket) || !DocumentsCurrent()) return false;
                if (!loadToken.IsCancellationRequested) return true;
                _suspendSelection = false;
                SetStale(staleBeforeOpen);
                setMessage("Open cancelled; current workspace retained.");
                return false;
            }
            if (loadToken.IsCancellationRequested) return false;
            _suspendSelection = true;
            setBusy(true);
            setMessage("Inspecting publication and validating artifact bytes…");
            bool committed = false;
            try
            {
                if ((producerReceiptBytes is null) != (producerRequestSha256 is null))
                    throw new InvalidDataException("Core C# HLS request digest and receipt must be supplied together.");
                StudioSolutionFile? solution = solutionFile
                    ? await Task.Run(() => StudioSolutionFile.Read(candidate), loadToken)
                    : reloadCurrent ? StudioSolutionFile.Create(candidate, sourceEditor?.LocalCSharpInputs ?? [], docs) : null;
                if (!CanContinue()) return false;
                StudioLoadResult<StudioWorkspaceSession> response = producerReceiptBytes is not null &&
                    producerRequestSha256 is not null
                    ? await _gateway.OpenCSharpHlsAsync(solution?.Publication ?? candidate,
                        producerRequestSha256, producerReceiptBytes, loadToken)
                    : await _gateway.OpenAsync(solution?.Publication ?? candidate, loadToken);
                if (!CanContinue()) return false;
                if (!response.Success || response.Value is null)
                {
                    _suspendSelection = false;
                    SetStale(workspace is not null);
                    setMessage("REFUSED: " + (response.Error ?? "Publication not accepted"));
                    return false;
                }

                if (expectedProjectId is not null &&
                    !string.Equals(response.Value.Project.ProjectId, expectedProjectId, StringComparison.Ordinal))
                {
                    _suspendSelection = false;
                    SetStale(workspace is not null);
                    setMessage("REFUSED: repository sample identity changed · accepted snapshot retained.");
                    return false;
                }

                StudioWorkspaceSession accepted = response.Value;
                // Read only typed binding artifacts in the already admitted session.
                // Existing load gate rejects cancelled/superseded reader results.
                BindingMatrixSnapshot projection =
                    await _bindingReader.ReadAsync(accepted, loadToken);
                if (!CanContinue()) return false;
                DocumentWorkspace nextDocuments = _acceptedWorkspace.Documents.NewSnapshot(accepted.Project.ProjectId);
                if (solution is not null) nextDocuments = solution.RestoreTabs(nextDocuments);
                if (openSources) nextDocuments = nextDocuments.Open(WorkbenchView.Sources);
                if (openHwir) nextDocuments = nextDocuments.Open(WorkbenchView.Hwir);
                SourceEditorUiState nextEditor = SourceEditorUiState.Initial(accepted.Project.ProjectId, nextDocuments.Revision)
                    with { LocalCSharpInputs = solution?.CSharpInputs ?? [] };
                AcceptedWorkspaceState? nextAccepted = _acceptedWorkspace.TryAccept(
                    renderedWorkspace.Identity, _loadGate, ticket, loadToken, accepted, projection, nextDocuments);
                if (nextAccepted is null)
                {
                    if (CanContinue())
                    {
                        _suspendSelection = false;
                        setMessage("REFUSED: accepted workspace projection does not match the current operation.");
                    }
                    return false;
                }

                // Commit before ancillary UI/preferences. A late cancellation or a
                // failure in presentation must not discard the accepted publication.
                committed = true;
                PublishAccepted(nextAccepted);
                _suspendSelection = false;
                if (pinnedSource is not null &&
                    pinnedSource.Identity.ProjectId != accepted.Project.ProjectId)
                    pinSource(null);
                setSourceEditor(nextEditor);
                setPhysicalHint(null);
                ClosePalette();
                setSelectedNode(null);
                setDefinitionTarget(null);
                setSelectedSource(null);
                setSelectedBinding(null);
                UiUserPreferences remembered = UiPreferenceStore.RememberAccepted(preferences, accepted.ProjectPath);
                setPreferences(remembered);
                bool recentPersisted = UiPreferenceStore.TrySave(remembered, out _);
                _setupInspectionGate.Cancel();
                _setupPathGate.Cancel();
                setWizardDraft(null);
                setMessage(accepted.SourceInventory?.IsLocalDraft == true
                    ? "Local C# draft loaded · compiler not run · dependencies incomplete · no HWIR"
                    : (solutionFile ? "Studio solution loaded · " : "") +
                    "Validated publication bytes · Structural only · NOT VERIFIED · S02 " +
                    projection.Availability + (recentPersisted ? "" : " · Recent not saved"));
                return true;
            }
            catch (OperationCanceledException) when (loadToken.IsCancellationRequested)
            {
                if (committed) return true;
                // Cancel or superseding request won. No old result may overwrite a snapshot.
                if (_loadGate.IsCurrent(ticket))
                {
                    _suspendSelection = false;
                    SetStale(staleBeforeOpen);
                    setMessage("Open cancelled; current workspace retained.");
                }
                return false;
            }
            catch (Exception ex)
            {
                if (committed)
                {
                    if (_loadGate.IsCurrent(ticket))
                    {
                        _suspendSelection = false;
                        setMessage("Publication accepted · ancillary UI update failed: " + ex.GetType().Name);
                    }
                    return true;
                }
                if (_loadGate.IsCurrent(ticket))
                {
                    _suspendSelection = false;
                    SetStale(workspace is not null);
                    setMessage("REFUSED: " + ex.GetType().Name + " · " + ex.Message);
                }
                return false;
            }
            finally
            {
                if (_loadGate.IsCurrent(ticket)) setBusy(false);
            }
        }


        // Tool setup is machine-local and independent of an accepted hardware publication.
        // Reads are cancellable and cannot publish a superseded profile or inspected pin.
        async Task LoadToolsAsync(string? selectedProfile)
        {
            InvalidatePublicationToolState();
            _selectedToolProfile = selectedProfile;
            _toolInspectionGate.Cancel();
            setToolInspecting(false);
            OperationTicket ticket;
            try { ticket = _toolSettingsGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setToolsLoading(true);
            setTools(PassiveToolProfile.MarkStale(tools));
            try
            {
                // Tool Center keeps the large nextpnr Python-tree recapture out of
                // passive display startup. The only nextpnr action revalidates the
                // complete runtime immediately before its approved launch.
                ExternalToolStartupSettings settings =
                    await Task.Run(() => ExternalToolStartupSettingsLoader.LoadForToolCenterAsync(
                        AppContext.BaseDirectory, selectedProfile, ticket.Token), ticket.Token);
                if (!_toolSettingsGate.IsCurrent(ticket)) return;
                // File.Exists conflates ACL/path failures with a missing file. An
                // inaccessible or malformed profile must be Blocked, not NotFound.
                bool existsOrRefused = true;
                try { _ = File.GetAttributes(settings.ProfilePath); }
                catch (FileNotFoundException) { existsOrRefused = false; }
                catch (DirectoryNotFoundException) { existsOrRefused = false; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or NotSupportedException) { }
                setTools(PassiveToolProfile.FromSettings(settings, existsOrRefused));
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or ArgumentException or InvalidDataException or
                NotSupportedException or System.Text.Json.JsonException)
            {
                if (_toolSettingsGate.IsCurrent(ticket))
                    setTools(new ToolProfileSnapshot(null, ToolReadiness.Blocked,
                        "TOOL_SETTINGS_REFUSED_" + ex.GetType().Name, [],
                        "Read-only local setup failed; no tool was launched."));
            }
            finally
            {
                if (_toolSettingsGate.IsCurrent(ticket)) setToolsLoading(false);
            }
        }

        async Task RunPhysicalYosysAsync(string artifactId, string top, YosysWslAnalysisMode analysisMode)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            long expectedRevision = docs.Revision;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(
                expectedWorkspace, stale);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x =>
                string.Equals(x.Artifact.Id, artifactId, StringComparison.Ordinal));
            if (!DocumentsCurrent()) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || physicalYosysRunning || physicalNextpnrRunning || physicalOpenRoadRunning || physicalPowerRunning ||
                input is null || input.ArtifactId != artifactId || inspection is null ||
                !string.Equals(input.Sha256, inspection.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                (input.ProducerRootId is not null && analysisMode != YosysWslAnalysisMode.GenericStructure) ||
                !PhysicalWorkspaceProjection.IsExperimentTop(top) || profile?.YosysWslRuntime is null)
            {
                setPhysicalYosysResult(new(ToolRunStatus.Blocked,
                    input?.ProducerRootId is not null
                        ? "Blocked: Core HLS RTL has no publication-bound physical target, constraints or library. Generic structural analysis is the only available Yosys action."
                        : "Blocked: current exact RTL candidate, top and pinned WSL Yosys runtime are required."));
                return;
            }

            OperationTicket ticket;
            try { ticket = _physicalYosysGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setPhysicalYosysRunning(true);
            setPhysicalYosysResult(null);
            setPhysicalNextpnrResult(null);
            setPhysicalOpenRoadResult(null);
            try
            {
                string? projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath);
                if (projectDirectory is null) throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, ticket.Token);
                if (!string.Equals(verified.Sha256, input.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot no longer matches the accepted candidate.");
                YosysWslStructuralResult result = await new YosysWslStructuralRun().RunAsync(
                    profile.YosysWslRuntime, artifactId, verified.Content, input.Sha256,
                    top, userApproved: true, cancellationToken: ticket.Token, analysisMode: analysisMode);
                if (_physicalYosysGate.IsCurrent(ticket) &&
                    ReferenceEquals(workspace, expectedWorkspace) && ReferenceEquals(tools, expectedTools) &&
                    docs.Revision == expectedRevision && !stale)
                    setPhysicalYosysResult(result);
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or
                InvalidOperationException or NotSupportedException)
            {
                if (_physicalYosysGate.IsCurrent(ticket))
                    setPhysicalYosysResult(new(ToolRunStatus.Blocked,
                        "Secure WSL Yosys action refused (" + ex.GetType().Name + ")."));
            }
            finally
            {
                if (_physicalYosysGate.IsCurrent(ticket))
                    setPhysicalYosysRunning(false);
            }
        }

        void CancelPhysicalYosys()
        {
            _physicalYosysGate.Cancel();
            _physicalNextpnrGate.Cancel();
            _physicalOpenRoadGate.Cancel();
                    _physicalOpenStaGate.Cancel();
            _physicalPowerGate.Cancel();
            setPhysicalYosysRunning(false);
            setPhysicalOpenRoadRunning(false);
                    setPhysicalOpenStaRunning(false);
            setPhysicalPowerRunning(false);
            setPhysicalNextpnrRunning(false);
            setPhysicalNextpnrResult(null);
            setPhysicalYosysResult(new(ToolRunStatus.Cancelled, "Yosys experiment cancelled by user."));
        }

        static Task DispatchPhysicalUiAsync(ProjectLoadGate gate, OperationTicket ticket, Action action)
        {
            TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (ReactorApp.UIDispatcher?.TryEnqueue(() =>
            {
                try { gate.TryApply(ticket, action); completion.SetResult(); }
                catch (Exception ex) { completion.SetException(ex); }
            }) != true)
                completion.SetException(new InvalidOperationException("The UI dispatcher is unavailable."));
            return completion.Task;
        }

        async Task RunPhysicalOpenRoadAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            long expectedRevision = docs.Revision;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(
                expectedWorkspace, stale);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x =>
                string.Equals(x.Artifact.Id, artifactId, StringComparison.Ordinal));
            if (!DocumentsCurrent()) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || physicalYosysRunning ||
                physicalNextpnrRunning || physicalOpenRoadRunning || physicalPowerRunning || input is null || input.ArtifactId != artifactId ||
                input.ProducerRootId is not null ||
                inspection is null || !string.Equals(input.Sha256, inspection.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                !PhysicalWorkspaceProjection.IsExperimentTop(top) || profile?.YosysWslRuntime is null ||
                profile.OpenRoadWslRuntime is null)
            {
                setPhysicalOpenRoadResult(new(ToolRunStatus.Blocked,
                    "Blocked: current exact RTL candidate, selected top, and matching pinned Yosys/OpenROAD runtimes and SKY130 collateral are required."));
                return;
            }

            OperationTicket ticket;
            try { ticket = _physicalOpenRoadGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setPhysicalOpenRoadRunning(true);
            setPhysicalOpenRoadResult(null);
            bool resultPublished = false;
            try
            {
                string? projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath);
                if (projectDirectory is null) throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, ticket.Token);
                if (!string.Equals(verified.Sha256, input.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot no longer matches the accepted candidate.");
                OpenRoadWslPhysicalResult result = await Task.Run(() =>
                    new OpenRoadWslPhysicalRun().RunAsync(profile.YosysWslRuntime,
                        profile.OpenRoadWslRuntime, artifactId, top, verified.Content,
                        input.Sha256, userApproved: true, cancellationToken: ticket.Token),
                    ticket.Token).ConfigureAwait(false);
                await DispatchPhysicalUiAsync(_physicalOpenRoadGate, ticket, () =>
                {
                    if (ticket.Token.IsCancellationRequested)
                        setPhysicalOpenRoadResult(new(ToolRunStatus.Cancelled,
                            "OpenROAD experiment was cancelled before its captured result could be admitted."));
                    else
                    {
                        bool current = _physicalOpenRoadGate.IsCurrent(ticket) &&
                            ReferenceEquals(workspace, expectedWorkspace) && ReferenceEquals(tools, expectedTools) &&
                            docs.Revision == expectedRevision && !stale;
                        setPhysicalOpenRoadResult(current ? result : result with
                        {
                            Status = ToolRunStatus.Blocked,
                            Message = result.Message + " · captured run completed, but workspace or tool profile changed before completion; captured SHA is retained and result is not current."
                        });
                    }
                    resultPublished = true;
                });
            }
            catch (OperationCanceledException)
            {
                await DispatchPhysicalUiAsync(_physicalOpenRoadGate, ticket, () =>
                {
                    setPhysicalOpenRoadResult(new(ToolRunStatus.Cancelled,
                        "OpenROAD experiment cancelled or superseded; no result was admitted."));
                    resultPublished = true;
                });
            }
            catch (Exception ex)
            {
                await DispatchPhysicalUiAsync(_physicalOpenRoadGate, ticket, () =>
                {
                    setPhysicalOpenRoadResult(new(ToolRunStatus.Blocked,
                        "Secure WSL OpenROAD action refused or became obsolete (" + ex.GetType().Name + ")."));
                    resultPublished = true;
                });
            }
            finally
            {
                await DispatchPhysicalUiAsync(_physicalOpenRoadGate, ticket, () =>
                {
                    if (!resultPublished)
                        setPhysicalOpenRoadResult(new(ToolRunStatus.Blocked,
                            "OpenROAD action ended without an admitted result; inspect the captured input identity and retry explicitly."));
                    setPhysicalOpenRoadRunning(false);
                });
            }
        }

        void CancelPhysicalOpenRoad()
        {
            _physicalOpenRoadGate.Cancel();
                    _physicalOpenStaGate.Cancel();
            setPhysicalOpenRoadRunning(false);
                    setPhysicalOpenStaRunning(false);
            setPhysicalOpenRoadResult(new(ToolRunStatus.Cancelled, "OpenROAD experiment cancelled by user."));
        }

        async Task RunPhysicalOpenStaAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            long expectedRevision = docs.Revision;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(expectedWorkspace, stale);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            OpenStaSampleExperimentProfile? experiment = profile?.OpenStaSampleExperiment;
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x =>
                string.Equals(x.Artifact.Id, artifactId, StringComparison.Ordinal));
            if (!DocumentsCurrent()) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || physicalYosysRunning ||
                physicalNextpnrRunning || physicalOpenRoadRunning || physicalPowerRunning || physicalOpenStaRunning ||
                input is null || input.ProducerRootId is not null || inspection is null || experiment is null || profile?.OpenStaWslRuntime is null ||
                profile.YosysWslRuntime is null ||
                profile.OpenRoadWslRuntime is null || artifactId != experiment.ArtifactId || top != experiment.Top ||
                input.ArtifactId != experiment.ArtifactId ||
                !string.Equals(input.Sha256, experiment.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(inspection.ActualSha256, experiment.SourceSha256, StringComparison.OrdinalIgnoreCase))
            {
                setPhysicalOpenStaResult(new(ToolRunStatus.Blocked,
                    "Blocked: standalone OpenSTA is enabled only for the exact pinned sample artifact ID, top, RTL SHA, mapped netlist, Liberty, SDC and isolated runtimes."));
                return;
            }

            OperationTicket ticket;
            try { ticket = _physicalOpenStaGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setPhysicalOpenStaRunning(true);
            setPhysicalOpenStaResult(null);
            bool published = false;
            try
            {
                string? projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath);
                if (projectDirectory is null) throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, ticket.Token);
                if (!string.Equals(verified.Sha256, experiment.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot no longer matches the pinned sample experiment.");
                OpenStaWslTimingResult result = await Task.Run(() => new OpenStaWslTimingRun().RunAsync(
                    profile.OpenStaWslRuntime, profile.YosysWslRuntime, profile.OpenRoadWslRuntime, experiment, artifactId, top,
                    verified.Content, input.Sha256, userApproved: true, cancellationToken: ticket.Token), ticket.Token)
                    .ConfigureAwait(false);
                await DispatchPhysicalUiAsync(_physicalOpenStaGate, ticket, () =>
                {
                    bool current = _physicalOpenStaGate.IsCurrent(ticket) &&
                        ReferenceEquals(workspace, expectedWorkspace) && ReferenceEquals(tools, expectedTools) &&
                        docs.Revision == expectedRevision && !stale;
                    setPhysicalOpenStaResult(ticket.Token.IsCancellationRequested
                        ? new(ToolRunStatus.Cancelled, "OpenSTA experiment was cancelled before its captured result could be admitted.")
                        : current ? result : result with { Status = ToolRunStatus.Blocked,
                            Message = result.Message + " · workspace or tool profile changed; captured result is not current." });
                    published = true;
                });
            }
            catch (OperationCanceledException)
            {
                await DispatchPhysicalUiAsync(_physicalOpenStaGate, ticket, () => { setPhysicalOpenStaResult(new(ToolRunStatus.Cancelled, "OpenSTA experiment cancelled or superseded; no result admitted.")); published = true; });
            }
            catch (Exception ex)
            {
                await DispatchPhysicalUiAsync(_physicalOpenStaGate, ticket, () => { setPhysicalOpenStaResult(new(ToolRunStatus.Blocked,
                    "Secure WSL OpenSTA action refused or became obsolete (" + ex.GetType().Name + ").")); published = true; });
            }
            finally
            {
                await DispatchPhysicalUiAsync(_physicalOpenStaGate, ticket, () =>
                {
                    if (!published) setPhysicalOpenStaResult(new(ToolRunStatus.Blocked, "OpenSTA action ended without an admitted result."));
                    setPhysicalOpenStaRunning(false);
                });
            }
        }

        void CancelPhysicalOpenSta()
        {
            _physicalOpenStaGate.Cancel();
            setPhysicalOpenStaRunning(false);
            setPhysicalOpenStaResult(new(ToolRunStatus.Cancelled, "Standalone OpenSTA experiment cancelled by user."));
        }

        async Task RunPhysicalPowerAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            long expectedRevision = docs.Revision;
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            OpenRoadPowerActivityProfile? activity = profile?.OpenRoadPowerActivity;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(expectedWorkspace, stale);
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x => x.Artifact.Id == artifactId);
            if (!DocumentsCurrent()) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || physicalYosysRunning || physicalNextpnrRunning ||
                physicalOpenRoadRunning || physicalPowerRunning || input is null || input.ProducerRootId is not null || inspection is null || activity is null ||
                activity.ArtifactId != artifactId || input.ArtifactId != artifactId || activity.Top != top ||
                !string.Equals(input.Sha256, activity.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(input.Sha256, inspection.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                profile?.YosysWslRuntime is null || profile.OpenRoadWslRuntime is null)
            {
                setPhysicalPowerResult(new(ToolRunStatus.Blocked,
                    "Blocked: this activity experiment is pinned to the exact Core rtl-000/scalar_addw source and matching tools."));
                return;
            }
            OperationTicket ticket;
            try { ticket = _physicalPowerGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setPhysicalPowerRunning(true);
            setPhysicalPowerResult(null);
            bool resultPublished = false;
            try
            {
                string projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath) ??
                    throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, ticket.Token);
                if (!string.Equals(verified.Sha256, activity.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot differs from the pinned Core activity source.");
                OpenRoadPowerActivitySnapshot snapshot = await OpenRoadPowerActivityReader.ReadVerifiedAsync(activity, ticket.Token);
                OpenRoadWslPhysicalResult result = await Task.Run(() => new OpenRoadWslPhysicalRun()
                    .RunCoreCandidatePowerExperimentAsync(profile.YosysWslRuntime, profile.OpenRoadWslRuntime,
                        verified.Content, activity.SourceSha256, snapshot.ActivityVcd, snapshot.ActivityVcdSha256,
                        snapshot.ActivityReceiptSha256, userApproved: true, cancellationToken: ticket.Token), ticket.Token);
                await DispatchPhysicalUiAsync(_physicalPowerGate, ticket, () =>
                {
                    bool current = _physicalPowerGate.IsCurrent(ticket) &&
                        ReferenceEquals(workspace, expectedWorkspace) && ReferenceEquals(tools, expectedTools) &&
                        docs.Revision == expectedRevision && !stale;
                    setPhysicalPowerResult(ticket.Token.IsCancellationRequested
                        ? new(ToolRunStatus.Cancelled, "Power experiment cancelled before result admission.")
                        : current ? result : result with { Status = ToolRunStatus.Blocked,
                            Message = result.Message + " · workspace or tool profile changed before completion; result is not current." });
                    resultPublished = true;
                });
            }
            catch (OperationCanceledException)
            {
                await DispatchPhysicalUiAsync(_physicalPowerGate, ticket, () => { setPhysicalPowerResult(new(ToolRunStatus.Cancelled, "Power experiment cancelled or superseded.")); resultPublished = true; });
            }
            catch (Exception ex)
            {
                await DispatchPhysicalUiAsync(_physicalPowerGate, ticket, () => { setPhysicalPowerResult(new(ToolRunStatus.Blocked,
                    "Pinned synthetic activity power experiment refused (" + ex.GetType().Name + ").")); resultPublished = true; });
            }
            finally
            {
                await DispatchPhysicalUiAsync(_physicalPowerGate, ticket, () =>
                {
                    if (!resultPublished) setPhysicalPowerResult(new(ToolRunStatus.Blocked, "Power action ended without an admitted result."));
                    setPhysicalPowerRunning(false);
                });
            }
        }

        void CancelPhysicalPower()
        {
            _physicalPowerGate.Cancel();
            setPhysicalPowerRunning(false);
            setPhysicalPowerResult(new(ToolRunStatus.Cancelled, "Synthetic activity power experiment cancelled by user."));
        }

        async Task RunPhysicalNextpnrAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            long expectedRevision = docs.Revision;
            YosysWslStructuralResult? yosysResult = physicalYosysResult;
            PhysicalRtlExperimentInput? currentInput = PhysicalWorkspaceProjection.FindRtlExperimentInput(
                expectedWorkspace, stale);
            NextpnrWslRuntimeProfile? nextpnrProfile = expectedTools.CurrentSettings?.Profile?.NextpnrWslRuntime;
            YosysWslRuntimeProfile? sandboxProfile = expectedTools.CurrentSettings?.Profile?.YosysWslRuntime;
            if (!DocumentsCurrent()) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || physicalYosysRunning || physicalOpenRoadRunning || physicalPowerRunning ||
                physicalNextpnrRunning || yosysResult is not { Status: ToolRunStatus.CompletedUnqualified,
                    AnalysisMode: YosysWslAnalysisMode.Ice40HxSynthesis, Json: not null, JsonSha256: not null,
                    SourceSha256: not null, Top: not null } ||
                currentInput is null || currentInput.ArtifactId != artifactId ||
                currentInput.ProducerRootId is not null ||
                !string.Equals(currentInput.Sha256, yosysResult.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                yosysResult.ArtifactId != artifactId || yosysResult.Top != top || yosysResult.Json is null ||
                !PhysicalWorkspaceProjection.IsExperimentTop(top) || nextpnrProfile is null || sandboxProfile is null)
            {
                setPhysicalNextpnrResult(new(ToolRunStatus.Blocked,
                    "Blocked: an exact current RTL candidate, matching completed HX netlist, and both pinned WSL runtimes are required."));
                return;
            }

            OperationTicket ticket;
            try { ticket = _physicalNextpnrGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setPhysicalNextpnrRunning(true);
            setPhysicalNextpnrResult(null);
            bool resultPublished = false;
            try
            {
                byte[] netlist = System.Text.Encoding.UTF8.GetBytes(yosysResult.Json);
                NextpnrWslPhysicalResult result = await new NextpnrWslPhysicalRun().RunAsync(
                    nextpnrProfile, sandboxProfile, artifactId, top, currentInput.Sha256,
                    netlist, yosysResult.JsonSha256, userApproved: true, cancellationToken: ticket.Token);
                await DispatchPhysicalUiAsync(_physicalNextpnrGate, ticket, () =>
                {
                    if (ticket.Token.IsCancellationRequested)
                    {
                        setPhysicalNextpnrResult(new(ToolRunStatus.Cancelled,
                            "nextpnr experiment was cancelled before its captured result could be admitted."));
                        resultPublished = true;
                        return;
                    }
                    bool currentTicket = _physicalNextpnrGate.IsCurrent(ticket);
                    bool sameWorkspace = currentTicket && ReferenceEquals(workspace, expectedWorkspace) &&
                        ReferenceEquals(tools, expectedTools) && docs.Revision == expectedRevision && !stale;
                    setPhysicalNextpnrResult(sameWorkspace ? result : result with
                    {
                        Status = ToolRunStatus.Blocked,
                        Message = result.Message + " · captured run completed, but the workspace or tool profile changed before completion; result is retained with its captured input SHA and is not current."
                    });
                    resultPublished = true;
                });
            }
            catch (OperationCanceledException)
            {
                await DispatchPhysicalUiAsync(_physicalNextpnrGate, ticket, () =>
                {
                    setPhysicalNextpnrResult(new(ToolRunStatus.Cancelled,
                        ticket.Token.IsCancellationRequested
                            ? "nextpnr experiment cancelled or superseded; no result was admitted."
                            : "Secure WSL nextpnr action ended unexpectedly with cancellation; no result was admitted."));
                    resultPublished = true;
                });
            }
            catch (Exception ex)
            {
                await DispatchPhysicalUiAsync(_physicalNextpnrGate, ticket, () =>
                {
                    setPhysicalNextpnrResult(new(ToolRunStatus.Blocked,
                        "Secure WSL nextpnr action refused or became obsolete (" + ex.GetType().Name + ")."));
                    resultPublished = true;
                });
            }
            finally
            {
                await DispatchPhysicalUiAsync(_physicalNextpnrGate, ticket, () =>
                {
                    if (!resultPublished)
                        setPhysicalNextpnrResult(new(ToolRunStatus.Blocked,
                            ticket.Token.IsCancellationRequested
                                ? "nextpnr experiment was superseded before a result could be admitted."
                                : "Secure WSL nextpnr action ended without a result; inspect the captured input identity and retry explicitly."));
                    setPhysicalNextpnrRunning(false);
                });
            }
        }

        void CancelPhysicalNextpnr()
        {
            _physicalNextpnrGate.Cancel();
            setPhysicalNextpnrRunning(false);
            setPhysicalNextpnrResult(new(ToolRunStatus.Cancelled, "nextpnr experiment cancelled by user."));
        }

        async Task InspectToolAsync(string id)
        {
            if (toolsLoading || toolInspecting ||
                tools.Readiness != ToolReadiness.Configured) return;
            _veribleGate.Cancel();
            _iverilogGate.Cancel();
            ToolProfileSnapshot expected = tools;
            ToolProfileRow? pin = expected.Pins.SingleOrDefault(row =>
                string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase));
            if (pin is null) return;
            OperationTicket ticket;
            try { ticket = _toolInspectionGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setToolInspecting(true);
            try
            {
                // This checks pinned executable bytes/PE only; no version probe or host session.
                var binary = await DeclaredExecutableInspector.InspectPinnedAsync(
                    pin.ExecutablePath, pin.ExecutableSha256, ticket.Token);
                if (_toolInspectionGate.IsCurrent(ticket) &&
                    ReferenceEquals(tools, expected) && !toolsLoading)
                    setTools(PassiveToolProfile.RecordInspection(expected, id, binary));
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or ArgumentException or InvalidDataException or
                NotSupportedException or System.Security.Cryptography.CryptographicException)
            {
                if (_toolInspectionGate.IsCurrent(ticket) &&
                    ReferenceEquals(tools, expected))
                    setTools(PassiveToolProfile.RefuseInspection(expected, id,
                        ex is InvalidDataException ? "TOOL_SHA_MISMATCH_OR_INVALID" :
                        "TOOL_EXECUTABLE_UNAVAILABLE_OR_REFUSED"));
            }
            finally
            {
                if (_toolInspectionGate.IsCurrent(ticket)) setToolInspecting(false);
            }
        }

        async Task InspectNextpnrVersionAsync(string id)
        {
            if (toolsLoading || toolInspecting || tools.Readiness != ToolReadiness.Configured ||
                !string.Equals(id, NextpnrIce40VersionProbe.ProviderId, StringComparison.OrdinalIgnoreCase) ||
                tools.CurrentSettings?.Profile is not { NextpnrIce40Runtime: not null } profile)
                return;
            ToolProfileSnapshot expected = tools;
            OperationTicket ticket;
            try { ticket = _toolInspectionGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setToolInspecting(true);
            try
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                NextpnrIce40VersionProbeReceipt result = await new NextpnrIce40VersionProbe(host)
                    .RunAsync(userApproved: true, ticket.Token);
                if (_toolInspectionGate.IsCurrent(ticket) &&
                    ReferenceEquals(tools, expected) && !toolsLoading)
                    setMessage(UiSafetyPolicy.Preview(result.Diagnostic +
                        (result.RuntimeIdentitySha256 is null ? "" :
                            "\nPinned runtime identity SHA-256: " + result.RuntimeIdentitySha256) +
                        (result.CapturedOutput.Length == 0 ? "" : "\n" + result.CapturedOutput), 900));
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or InvalidOperationException)
            {
                if (_toolInspectionGate.IsCurrent(ticket) &&
                    ReferenceEquals(tools, expected))
                    setMessage("Blocked: nextpnr-ice40 version host failed (" + ex.GetType().Name + ").");
            }
            finally
            {
                if (_toolInspectionGate.IsCurrent(ticket)) setToolInspecting(false);
            }
        }

        async Task<GraphvizLayoutResult> RunGraphvizAsync(
            StudioGraphSnapshot graph, CancellationToken userActionToken)
        {
            static GraphvizLayoutResult Blocked(string reason) => new(
                GraphvizLayoutOutcome.Blocked, null, null, null, null, reason);

            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            long expectedRevision = docs.Revision;
            if (expectedWorkspace is null || stale || busy ||
                !ReferenceEquals(graph, expectedWorkspace.Graph) ||
                !GraphvizActionPolicy.CanRun(expectedTools, toolsLoading,
                    currentWorkspace: true, running: false) ||
                expectedTools.CurrentSettings?.Profile is not { } profile)
                return Blocked("Blocked: open a current publication and inspect the pinned Graphviz profile first.");

            ExternalToolProfileEntry? graphviz = profile.Tools.SingleOrDefault(tool =>
                string.Equals(tool.Id, "graphviz", StringComparison.OrdinalIgnoreCase));
            if (graphviz is null)
                return Blocked("Blocked: the trusted local profile has no unique Graphviz pin.");

            OperationTicket ticket;
            try { ticket = _graphvizGate.Begin(); }
            catch (ObjectDisposedException) { return Blocked("Blocked: the Graphviz host is shutting down."); }
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                ticket.Token, userActionToken);
            try
            {
                // This path is reachable only from the explicit “Run Graphviz once” button.
                ExternalToolHostSession host = ExternalToolHostSession.Create(
                    profile, Path.GetFullPath(AppContext.BaseDirectory));
                GraphvizLayoutResult result = await new GraphvizApprovedHost(host).RenderAsync(
                    graph, "dot - graphviz version " + graphviz.Version,
                    userApproved: true, linked.Token);
                bool current = _graphvizGate.IsCurrent(ticket) &&
                    ReferenceEquals(workspace, expectedWorkspace) && !stale &&
                    docs.Revision == expectedRevision && ReferenceEquals(tools, expectedTools);
                return current ? result : Blocked(
                    "Blocked: publication or tool profile changed while Graphviz was running.");
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or
                InvalidOperationException or System.Text.Json.JsonException)
            {
                return Blocked("Blocked: Graphviz host setup failed (" + ex.GetType().Name + ").");
            }
        }

        async Task<ViewerOpenResult> PrepareGtkWaveAsync(StudioWorkspaceSession expectedWorkspace,
            long expectedRevision, string waveformPath, string expectedSha, CancellationToken userToken)
        {
            static ViewerOpenResult Blocked(string reason) => new(ViewerStatus.Blocked, reason);
            ToolProfileSnapshot expectedTools = tools;
            if (stale || busy || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision ||
                !GtkWaveActionPolicy.CanPrepare(expectedTools, toolsLoading, true, false) ||
                expectedTools.CurrentSettings?.Profile is not { } profile)
                return Blocked("Blocked: current publication and inspected GTKWave pin are required.");
            OperationTicket ticket;
            try { ticket = _gtkWaveGate.Begin(); }
            catch (ObjectDisposedException) { return Blocked("Blocked: GTKWave host is shutting down."); }
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, userToken);
            try
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                ViewerOpenResult result = await new GtkWaveApprovedHandoff().PreviewAsync(
                    host, waveformPath, expectedSha, linked.Token);
                bool current = _gtkWaveGate.IsCurrent(ticket) &&
                    ReferenceEquals(workspace, expectedWorkspace) && !stale &&
                    docs.Revision == expectedRevision && ReferenceEquals(tools, expectedTools);
                return current ? result : Blocked("Blocked: publication or tool profile changed during preview.");
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            { return new(ViewerStatus.Cancelled, "Cancelled."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or InvalidOperationException)
            { return Blocked("Blocked: GTKWave host setup failed (" + ex.GetType().Name + ")."); }
        }

        async Task<ViewerOpenResult> OpenGtkWaveAsync(StudioWorkspaceSession expectedWorkspace,
            long expectedRevision, ViewerLaunchPreview preview, CancellationToken userToken)
        {
            static ViewerOpenResult Blocked(string reason) => new(ViewerStatus.Blocked, reason);
            ToolProfileSnapshot expectedTools = tools;
            StudioArtifactInspection? artifact = WaveformArtifactAssociation.FindUnique(
                expectedWorkspace.Artifacts, expectedWorkspace.Signals, expectedWorkspace.Timeline);
            string? identity = GtkWaveActionPolicy.ProfileIdentity(expectedTools);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            if (stale || busy || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision || identity is null || profile is null ||
                artifact is null || !string.Equals(preview.WaveformPath, artifact.AbsolutePath,
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(preview.WaveformSha256, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                !GtkWaveActionPolicy.CanPrepare(expectedTools, toolsLoading, true, false))
                return Blocked("Blocked: the preview no longer matches the current publication and inspected GTKWave pin.");
            OperationTicket ticket;
            try { ticket = _gtkWaveGate.Begin(); }
            catch (ObjectDisposedException) { return Blocked("Blocked: GTKWave host is shutting down."); }
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, userToken);
            try
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                // This callback is reachable only from the separate explicit “Open in GTKWave” action.
                ViewerOpenResult result = await new GtkWaveApprovedHandoff().OpenAsync(
                    host, preview, userApproved: true, linked.Token);
                bool current = _gtkWaveGate.IsCurrent(ticket) &&
                    ReferenceEquals(workspace, expectedWorkspace) && !stale &&
                    docs.Revision == expectedRevision && ReferenceEquals(tools, expectedTools);
                return current ? result : Blocked("Blocked: publication or tool profile changed during launch.");
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            { return new(ViewerStatus.Cancelled, "Cancelled."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or InvalidOperationException)
            { return Blocked("Blocked: GTKWave host setup failed (" + ex.GetType().Name + ")."); }
        }

        async Task<VeribleLintResult> RunVeribleLintAsync(StudioWorkspaceSession expectedWorkspace,
            long expectedRevision, RtlDocumentIdentity expectedDocument, CancellationToken userToken)
        {
            static VeribleLintResult Blocked(string reason) =>
                new(ToolRunStatus.Blocked, reason);
            ToolProfileSnapshot expectedTools = tools;
            if (stale || busy || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision || toolsLoading || toolInspecting ||
                VeribleActionPolicy.ProfileIdentity(expectedTools) is null)
                return Blocked("Blocked: current RTL publication and inspected Verible pin are required.");

            RtlArtifactDocument? document = RtlWorkspaceProjection.From(expectedWorkspace, expectedRevision)
                .SingleOrDefault(item => item.Identity == expectedDocument);
            if (!VeribleActionPolicy.TryCapture(expectedTools, loading: false,
                    currentWorkspace: true, stale: false, expectedWorkspace, expectedRevision,
                    document, out VeribleLintInput? input, out string reason) || input is null)
                return Blocked(reason);

            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            if (profile is null)
                return Blocked("Blocked: local Verible profile is no longer current.");
            OperationTicket ticket;
            try { ticket = _veribleGate.Begin(); }
            catch (ObjectDisposedException) { return Blocked("Blocked: Verible host is shutting down."); }
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                ticket.Token, userToken);
            try
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                // Reachable only from the explicit one-use "Run Verible lint" button.
                VeribleLintResult result = await VeribleLint.CreateForHostSession(host).RunCapturedAsync(
                    input.Pin, input.Bytes, input.ArtifactSha256, userApproved: true, linked.Token);
                bool current = _veribleGate.IsCurrent(ticket) &&
                    ReferenceEquals(workspace, expectedWorkspace) && !stale && !busy &&
                    docs.Revision == expectedRevision && ReferenceEquals(tools, expectedTools) &&
                    string.Equals(VeribleActionPolicy.ProfileIdentity(tools), input.ToolIdentity,
                        StringComparison.Ordinal);
                return current ? result : Blocked("Blocked: publication or Verible pin changed during lint.");
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            { return new(ToolRunStatus.Cancelled, "Cancelled: Verible lint stopped."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or InvalidOperationException)
            { return Blocked("Blocked: Verible host setup failed (" + ex.GetType().Name + ")."); }
        }

        async Task<VeribleFormatResult> RunVeribleFormatAsync(StudioWorkspaceSession expectedWorkspace,
            long expectedRevision, RtlDocumentIdentity expectedDocument, CancellationToken userToken)
        {
            static VeribleFormatResult Blocked(string reason) =>
                new(ToolRunStatus.Blocked, reason);
            ToolProfileSnapshot expectedTools = tools;
            string? expectedIdentity = VeribleActionPolicy.FormatProfileIdentity(expectedTools);
            if (stale || busy || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision || toolsLoading || toolInspecting || expectedIdentity is null)
                return Blocked("Blocked: current RTL publication and matching inspected Verible pins are required.");

            RtlArtifactDocument? document = RtlWorkspaceProjection.From(expectedWorkspace, expectedRevision)
                .SingleOrDefault(item => item.Identity == expectedDocument);
            if (!VeribleActionPolicy.TryCaptureFormat(expectedTools, loading: false,
                    currentWorkspace: true, stale: false, expectedWorkspace, expectedRevision,
                    document, out VeribleLintInput? input, out string reason) || input is null)
                return Blocked(reason);

            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            if (profile is null)
                return Blocked("Blocked: local Verible profile is no longer current.");
            OperationTicket ticket;
            try { ticket = _veribleGate.Begin(); }
            catch (ObjectDisposedException) { return Blocked("Blocked: Verible host is shutting down."); }
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                ticket.Token, userToken);
            try
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                // Reachable only from the explicit one-use formatting-preview button.
                VeribleFormatResult result = await VeribleFormat.CreateForHostSession(host).RunCapturedAsync(
                    input.Pin, input.Bytes, input.ArtifactSha256, userApproved: true, linked.Token);
                bool current = _veribleGate.IsCurrent(ticket) &&
                    ReferenceEquals(workspace, expectedWorkspace) && !stale && !busy &&
                    docs.Revision == expectedRevision && ReferenceEquals(tools, expectedTools) &&
                    string.Equals(VeribleActionPolicy.FormatProfileIdentity(tools), expectedIdentity,
                        StringComparison.Ordinal);
                return current ? result : Blocked("Blocked: publication or Verible pins changed during formatting.");
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            { return new(ToolRunStatus.Cancelled, "Cancelled: Verible formatter stopped."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or InvalidOperationException)
            { return Blocked("Blocked: Verible formatter setup failed (" + ex.GetType().Name + ")."); }
        }

        async Task<IverilogSyntaxCheckResult> RunIverilogCompileCheckAsync(
            StudioWorkspaceSession expectedWorkspace, long expectedRevision,
            RtlDocumentIdentity expectedDocument, CancellationToken userToken)
        {
            static IverilogSyntaxCheckResult Blocked(string reason) => new(ToolRunStatus.Blocked, reason);
            ToolProfileSnapshot expectedTools = tools;
            string? expectedIdentity = IverilogActionPolicy.ProfileIdentity(expectedTools);
            if (stale || busy || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision || toolsLoading || toolInspecting || expectedIdentity is null)
                return Blocked("Blocked: current RTL publication and inspected Icarus runtime pin are required.");

            RtlArtifactDocument? document = RtlWorkspaceProjection.From(expectedWorkspace, expectedRevision)
                .SingleOrDefault(item => item.Identity == expectedDocument);
            if (!IverilogActionPolicy.TryCapture(expectedTools, loading: false, currentWorkspace: true,
                    stale: false, expectedWorkspace, expectedRevision, document,
                    out IverilogCompileInput? input, out string reason) || input is null)
                return Blocked(reason);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            if (profile is null) return Blocked("Blocked: local Icarus profile is no longer current.");
            OperationTicket ticket;
            try { ticket = _iverilogGate.Begin(); }
            catch (ObjectDisposedException) { return Blocked("Blocked: Icarus host is shutting down."); }
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                ticket.Token, userToken);
            try
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                IverilogSyntaxCheckResult result = await new IverilogSyntaxCheck(host)
                    .RunCapturedAsync(input.Pin, input.Bytes, input.ArtifactSha256,
                        userApproved: true, linked.Token);
                bool current = _iverilogGate.IsCurrent(ticket) &&
                    ReferenceEquals(workspace, expectedWorkspace) && !stale && !busy &&
                    docs.Revision == expectedRevision && ReferenceEquals(tools, expectedTools) &&
                    string.Equals(IverilogActionPolicy.ProfileIdentity(tools), input.ToolIdentity,
                        StringComparison.Ordinal);
                return current ? result : Blocked("Blocked: publication or Icarus pin changed during compile check.");
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            { return new(ToolRunStatus.Cancelled, "Cancelled: Icarus compile-only check stopped."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or InvalidDataException or ArgumentException or InvalidOperationException)
            { return Blocked("Blocked: Icarus host setup failed (" + ex.GetType().Name + ")."); }
        }

        async Task<string?> SaveGraphvizSvgAsync(string svgMarkup,
            StudioWorkspaceSession expectedWorkspace, long expectedRevision)
        {
            if (stale || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision)
                return "Save refused: the accepted publication changed.";
            if (!SvgDisplaySanitizer.TryCreate(svgMarkup, out SafeSvgDocument? safe,
                    out string diagnostic) || safe is null)
                return diagnostic;
            try
            {
                string? path = await ProjectPicker.PickGraphvizSvgOutputAsync();
                if (path is null) return null;
                if (stale || !ReferenceEquals(workspace, expectedWorkspace) ||
                    docs.Revision != expectedRevision)
                    return "Save refused: the accepted publication changed.";
                await File.WriteAllTextAsync(path, safe.Markup, new System.Text.UTF8Encoding(false));
                setMessage("Sanitized Graphviz SVG saved · visualization candidate only; no hardware evidence.");
                return "Saved sanitized SVG candidate · no hardware evidence.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or ArgumentException or InvalidOperationException)
            {
                return "SVG save refused (" + ex.GetType().Name + ").";
            }
        }

        async Task BrowseToolsAsync()
        {
            try
            {
                string? chosen = await ProjectPicker.PickToolProfileAsync();
                if (chosen is null) return;
                UiUserPreferences? staged = UiPreferenceStore.StagePickedPath(
                    preferences, "profile", chosen, isCurrent: true);
                if (staged is null)
                {
                    setMessage("Profile path refused · expected a fully qualified external-tools.local.json path.");
                    return;
                }

                // This persists only an untrusted local path hint, never tool pins
                // or approval. Inspection stays available for this session if the
                // preference write is denied, and the old disk value is preserved.
                setPreferences(staged);
                if (wizardDraft is { } setupDraft)
                    setWizardDraft(UiPreferenceStore.ReconcileProfileSelection(setupDraft, staged));
                bool saved = UiPreferenceStore.TrySave(staged, out string saveReason);
                setMessage(saved
                    ? "Tool profile path saved as a local hint · approval remains NotRun; no process started."
                    : "Tool profile selected for this session; path was not saved · " + saveReason);
                await LoadToolsAsync(chosen);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException or
                UnauthorizedAccessException or InvalidOperationException or
                System.Runtime.InteropServices.COMException)
            {
                setMessage("Local tool profile chooser refused: " + ex.GetType().Name);
            }
        }

        void CancelToolInspection()
        {
            _toolInspectionGate.Cancel();
            setToolInspecting(false);
            // Approval remains NotRun. No host action or process was started.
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

        async Task BrowseSolutionAsync(bool save)
        {
            try
            {
                if (save && (workspace is null || busy || stale)) return;
                var solution = save ? StudioSolutionFile.Create(workspace!.ProjectPath,
                    sourceEditor?.LocalCSharpInputs ?? [], docs) : null;
                string? chosen = await ProjectPicker.PickStudioSolutionAsync(save,
                    save ? "Studio solution" : "Studio");
                if (chosen is null) return;
                if (solution is null) await OpenAsync(chosen, solutionFile: true);
                else
                {
                    await Task.Run(() => solution.Write(chosen));
                    setMessage("Studio solution saved · " + System.IO.Path.GetFileName(chosen));
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException or
                System.Runtime.InteropServices.COMException)
            {
                setMessage("Studio solution refused: " + ex.Message);
            }
        }

        void Cancel()
        {
            _loadGate.Cancel();
            _rtlEndpointGate.Cancel();
            _physicalYosysGate.Cancel();
            _physicalNextpnrGate.Cancel();
            _physicalOpenRoadGate.Cancel();
                    _physicalOpenStaGate.Cancel();
            _physicalPowerGate.Cancel();
            setPhysicalYosysRunning(false);
            setPhysicalNextpnrRunning(false);
            setPhysicalOpenRoadRunning(false);
                    setPhysicalOpenStaRunning(false);
            setPhysicalPowerRunning(false);
            _bindingChoiceGate.Cancel();
            setBindingChoiceBusy(false);
            _suspendSelection = _acceptedWorkspace.IsStale;
            setBusy(false);
            setMessage("Load cancelled · previous accepted snapshot retained.");
        }

        void Refresh()
        {
            if (path is not null && !busy) _ = OpenAsync(path, reloadCurrent: true);
        }

        void CloseActive()
        {
            if (docs.ActiveArtifact is { } key) CloseArtifact(key);
            else if (docs.Active == WorkbenchView.Settings) ExitSettings(false);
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
                case StudioCommandId.ToggleExplorer: setLayout(layout with { ExplorerVisible = !layout.ExplorerVisible }); break;
                case StudioCommandId.ToggleInspector: setLayout(layout with { InspectorVisible = !layout.InspectorVisible }); break;
                case StudioCommandId.ToggleOutput: setLayout(layout with { OutputVisible = !layout.OutputVisible }); break;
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
                case WorkspaceShortcut.ExactDefinition: OpenExactDefinition(); break;
            }
        }

        UseEffect(() =>
        {
            if (ReactorApp.PrimaryWindow?.NativeWindow is { } window)
                window.Title = workspace is null ? "CircuitWeave Studio — UIv2" :
                    "CircuitWeave Studio — " + workspace.Project.Title + " — UIv2";
            return () => { };
        }, workspace?.Project.Title);

        UseEffect(() =>
        {
            _ = LoadToolsAsync(StartupOptions.InitialToolProfile ?? preferences.ProfilePath);
            if (StartupOptions.InitialProject is { } initial)
                _ = OpenAsync(initial, solutionFile: StudioSolutionFile.HasSolutionExtension(initial));
            return () =>
            {
                DisposeManifestWatcher();
                _bindingChoiceGate.Dispose();
                _comparisonGate.Dispose();
                _templateGate.Dispose();
                _graphvizGate.Dispose();
                _gtkWaveGate.Dispose();
                _veribleGate.Dispose();
                _iverilogGate.Dispose();
                _toolInspectionGate.Dispose();
                _physicalYosysGate.Dispose();
                _physicalNextpnrGate.Dispose();
                _physicalOpenRoadGate.Dispose();
                _physicalOpenStaGate.Dispose();
                _physicalPowerGate.Dispose();
                _toolSettingsGate.Dispose();
                _setupInspectionGate.Dispose();
                _setupPathGate.Dispose();
                _rtlEndpointGate.Dispose();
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

        async Task SelectCSharpHlsRootAsync(string rootId, string? mappedNodeId = null)
        {
            StudioWorkspaceSession? current = workspace;
            if (current?.CSharpHlsDesignIndex is null || stale || busy || !DocumentsCurrent()) return;
            OperationTicket ticket;
            try { ticket = _loadGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            setBusy(true);
            _rtlEndpointGate.Cancel();
            setMessage("Validating selected Core C# HLS root artifacts…");
            bool committed = false;
            try
            {
                StudioLoadResult<StudioWorkspaceSession> selected =
                    await CSharpHlsRootSelection.SelectAsync(current, rootId, ticket.Token);
                if (!_loadGate.IsCurrent(ticket)) return;
                if (!selected.Success || selected.Value is null)
                {
                    setMessage("REFUSED: " + (selected.Error ?? "Root selection failed") + " · previous snapshot retained.");
                    return;
                }
                if (mappedNodeId is not null && selected.Value.Graph.Nodes.Count(node => node.Id == mappedNodeId) != 1)
                {
                    setMessage("REFUSED: exact HWIR output node is not unique in the selected root · previous snapshot retained.");
                    return;
                }
                BindingMatrixSnapshot projection = await _bindingReader.ReadAsync(selected.Value, ticket.Token);
                if (!_loadGate.IsCurrent(ticket) || !DocumentsCurrent()) return;
                DocumentWorkspace rootDocuments = _acceptedWorkspace.Documents;
                if (mappedNodeId is not null) rootDocuments = rootDocuments.Open(WorkbenchView.Hwir);
                AcceptedWorkspaceState? nextAccepted = _acceptedWorkspace.TryAccept(
                    renderedWorkspace.Identity, _loadGate, ticket, ticket.Token,
                    selected.Value, projection, rootDocuments, rootSelection: true);
                if (nextAccepted is null) return;
                // A root switch replaces the accepted view even at the same document revision.
                // Invalidate operations tied to the previous session before publishing it.
                InvalidatePublicationToolState();
                _bindingChoiceGate.Cancel();
                setBindingChoiceBusy(false);
                setSelectedBinding(null);
                DisposeManifestWatcher();
                setManifestWatchEnabled(false);
                setManifestWatchNotice("Monitoring is off until you enable it for an accepted publication.");
                // Recheck at the commit boundary after invalidating the old operations.
                nextAccepted = _acceptedWorkspace.TryAccept(
                    renderedWorkspace.Identity, _loadGate, ticket, ticket.Token,
                    selected.Value, projection, rootDocuments, rootSelection: true);
                if (nextAccepted is null) return;
                committed = true;
                PublishAccepted(nextAccepted);
                setSelectedNode(mappedNodeId);
                setDefinitionTarget(null);
                setSelectedSource(null);
                setPhysicalHint(null);
                StudioCSharpHlsRoot? selectedRoot = selected.Value.CSharpHlsDesignIndex?.Roots
                    .SingleOrDefault(root => root.RootId == rootId);
                setMessage("Core HLS root selected · " + rootId + " · " +
                    (selectedRoot?.Status ?? "status unavailable") + " · RTL " +
                    (selectedRoot?.RtlStatus ?? "status unavailable") + " · mapping " +
                    (selectedRoot?.RtlMapping ?? "status unavailable"));
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_loadGate.IsCurrent(ticket))
                    setMessage(committed
                        ? "Core HLS root accepted · ancillary UI update failed: " + ex.GetType().Name
                        : "REFUSED: " + ex.GetType().Name + " · " + ex.Message + " · previous snapshot retained.");
            }
            finally { if (_loadGate.IsCurrent(ticket)) setBusy(false); }
        }

        void OpenCSharpHlsSource(StudioCSharpHlsRoot requestedRoot)
        {
            StudioWorkspaceSession? current = workspace;
            if (current?.CSharpHlsDesignIndex is null || stale || busy || !DocumentsCurrent()) return;
            StudioCSharpHlsRoot? root = current.CSharpHlsDesignIndex.Roots
                .SingleOrDefault(item => item.RootId == requestedRoot.RootId);
            StudioCSharpHlsRtlLocation? location = root?.ExactRtlLocation;
            if (root is null || location is null)
            {
                setMessage("REFUSED: exact source mapping is not admitted by this publication.");
                return;
            }
            StudioCapturedSourceFile[] sourceFiles = current.SourceInventory?.CapturedSourceFiles?
                .Where(file => string.Equals(file.RelativePath, location.SourcePath, StringComparison.Ordinal))
                .Take(2).ToArray() ?? [];
            if (sourceFiles.Length != 1 || sourceFiles[0].Sha256.Length != 64 ||
                !sourceFiles[0].Sha256.All(char.IsAsciiHexDigit))
            {
                setMessage("REFUSED: mapped relative path does not resolve to one pinned captured source file.");
                return;
            }
            StudioCapturedSourceFile sourceFile = sourceFiles[0];
            SourceWorkspaceIndex sourceIndex = SourceWorkspaceIndex.ForAcceptedSession(current);
            SourceOutlineEntry[] matches = sourceIndex.Entries.Where(entry =>
                entry.TextState == SourceTextState.Available && entry.File == sourceFile.Path &&
                string.Equals(entry.FileSha256, sourceFile.Sha256, StringComparison.OrdinalIgnoreCase) &&
                entry.Line == location.SourceLine && entry.Column == location.SourceColumn).Take(2).ToArray();
            if (matches.Length != 1)
            {
                int sameFile = sourceIndex.Entries.Count(entry => entry.File == sourceFile.Path);
                int sameLocation = sourceIndex.Entries.Count(entry => entry.File == sourceFile.Path &&
                    entry.Line == location.SourceLine && entry.Column == location.SourceColumn);
                setMessage("REFUSED: mapped source endpoint does not resolve to one exact captured source identity " +
                    "(available-file rows=" + sameFile.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    ", exact-location rows=" + sameLocation.ToString(System.Globalization.CultureInfo.InvariantCulture) + ").");
                return;
            }
            SourceDocumentIdentity? identity = SourceDocumentIdentity.Capture(current, docs.Revision, matches[0]);
            if (identity is null)
            {
                setMessage("REFUSED: mapped source endpoint is not represented by the accepted source inventory.");
                return;
            }
            SourceEditorUiState next = (sourceEditor ?? SourceEditorUiState.Initial(current.Project.ProjectId, docs.Revision))
                .OpenDocument(identity, matches[0]).GoTo(location.SourceLine, location.SourceColumn);
            if (next.Notice.StartsWith("Source tab refused", StringComparison.Ordinal))
            {
                setMessage("REFUSED: " + next.Notice + " · previous accepted session retained.");
                return;
            }
            SaveSourceEditor(next);
            Open(WorkbenchView.Sources);
            setMessage("Opened exact mapped captured source · " + location.SourcePath + ":" +
                location.SourceLine + ":" + location.SourceColumn + " · HWIR and RTL remain CandidateOnly.");
        }

        void OpenCSharpHlsHwirEndpoint(StudioCSharpHlsRoot requestedRoot)
        {
            if (requestedRoot.ExactRtlLocation is not { } location) return;
            _ = SelectCSharpHlsRootAsync(requestedRoot.RootId, "hwir:" + location.HwirOutputNodeId);
        }

        async Task OpenCSharpHlsRtlEndpointAsync(StudioCSharpHlsRoot requestedRoot)
        {
            StudioWorkspaceSession? current = workspace;
            long revision = docs.Revision;
            if (current?.CSharpHlsDesignIndex is null || stale || busy || !DocumentsCurrent() ||
                requestedRoot.ExactRtlLocation is not { } location || requestedRoot.RtlArtifactId is not { } rtlId)
                return;
            StudioCSharpHlsRoot? root = current.CSharpHlsDesignIndex.Roots.SingleOrDefault(item =>
                item.RootId == requestedRoot.RootId && item.ExactRtlLocation == location);
            if (root is null) return;
            OperationTicket ticket;
            try { ticket = _rtlEndpointGate.Begin(); }
            catch (ObjectDisposedException) { return; }
            StudioLoadResult<StudioWorkspaceSession> selected;
            try
            {
                selected = await CSharpHlsRootSelection.SelectAsync(current, root.RootId, ticket.Token);
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { return; }
            if (!_rtlEndpointGate.IsCurrent(ticket) || !DocumentsCurrent()) return;
            if (!selected.Success || selected.Value is null || docs.Revision != revision)
            {
                setMessage("REFUSED: exact RTL endpoint validation failed · previous accepted session retained.");
                return;
            }
            StudioArtifactInspection? rtlArtifact = current.Artifacts.SingleOrDefault(item =>
                item.Artifact.Id == rtlId && item.Artifact.Kind == StudioArtifactKind.SystemVerilog);
            ArtifactDocumentIdentity? key = rtlArtifact is null ? null : ArtifactDocumentIdentity.Capture(
                current, revision, rtlArtifact);
            RtlArtifactDocument? rtlDocument = RtlWorkspaceProjection.From(current, revision).SingleOrDefault(item =>
                item.Identity.HasExactIdentity(current.Project.ProjectId, revision, rtlId,
                    root.RtlSha256 ?? string.Empty, "Code"));
            if (key is null || rtlDocument?.CanDisplay != true)
            {
                setMessage("REFUSED: exact RTL artifact cannot be opened as a bounded code document.");
                return;
            }
            int lineCount = RtlTextProjection.Create(rtlDocument.Text).Page(0).Count;
            if (location.RtlLine > lineCount)
            {
                setMessage("REFUSED: mapped RTL line is outside the bounded code view.");
                return;
            }
            DocumentWorkspace currentDocuments = _acceptedWorkspace.Documents;
            DocumentWorkspace next = currentDocuments.OpenArtifact(current, key)
                .SelectArtifactLine(key, location.RtlLine, lineCount);
            AcceptedWorkspaceState? updated = _acceptedWorkspace.TryWithDocuments(
                renderedWorkspace.Identity, currentDocuments, next);
            if (updated is null) return;
            PublishAccepted(updated);
            setMessage("Opened exact mapped RTL location · " + location.RtlModule + "." +
                location.RtlSignal + " @ " + location.RtlLine + ":" + location.RtlColumn +
                " · CandidateOnly; verification NotRun.");
        }

        Element RenderStage(WorkbenchView view, bool isSelected) => WorkspaceRouter.Render(view, isSelected,
            workspace, Open, () => _ = BrowseAsync(),
            selectedNode, SelectNode, stale, docs.Revision, ShowSourceDetails,
            bindings, selectedBinding, SelectBinding, pinnedSource, pinSource,
            layout.InspectorVisible && sourceEditor is { FactsVisible: true }
                ? sourceEditor with { FactsVisible = false } : sourceEditor, SaveSourceEditor,
            (manifestId, lockId) =>
            {
                if (workspace is not null)
                    _ = SelectBindingArtifactsAsync(workspace, docs.Revision, manifestId, lockId);
            }, bindingChoiceBusy, CancelBindingArtifacts, ChangeBindingArtifacts,
            StartImportTemplate, import, () => _ = BrowseTemplateSourceAsync(),
            () => _ = BrowseTemplateDestinationAsync(),
            () => _ = CreateTemplateAsync(), CancelImportTemplate, SaveImportTemplate,
            tools, toolsLoading, toolInspecting, () => _ = BrowseToolsAsync(),
            () => _ = LoadToolsAsync(_selectedToolProfile),
            id => _ = InspectToolAsync(id), CancelToolInspection,
            id => _ = InspectNextpnrVersionAsync(id),
            (artifactId, top, analysisMode) => _ = RunPhysicalYosysAsync(artifactId, top, analysisMode),
            physicalYosysRunning, physicalYosysResult, CancelPhysicalYosys,
            (artifactId, top) => _ = RunPhysicalNextpnrAsync(artifactId, top),
            physicalNextpnrRunning, physicalNextpnrResult, CancelPhysicalNextpnr,
            (artifactId, top) => _ = RunPhysicalOpenRoadAsync(artifactId, top),
            physicalOpenRoadRunning, physicalOpenRoadResult, CancelPhysicalOpenRoad,
            (artifactId, top) => _ = RunPhysicalPowerAsync(artifactId, top),
            physicalPowerRunning, physicalPowerResult, CancelPhysicalPower,
            (artifactId, top) => _ = RunPhysicalOpenStaAsync(artifactId, top),
            physicalOpenStaRunning, physicalOpenStaResult, CancelPhysicalOpenSta,
            definitionTarget, traceBaseline, pinTraceBaseline, OpenArtifact, compareProps,
            RepositorySamplePath, sample => _ = OpenAsync(sample,
                expectedProjectId: RepositorySampleLocator.ExpectedProjectId),
            manifestWatchEnabled, manifestWatchNotice, ToggleManifestWatch,
            new SettingsSetupProps(wizardDraft ?? preferences, wizardStep, path, setupMessage, inspection,
                preferences.Recent, step => setWizardStep(step), ChangeDraft,
                () => _ = BrowseAsync(), recent => _ = OpenAsync(recent),
                kind => _ = PickSetupPathAsync(kind), () => _ = InspectSetupAsync(),
                CopyPinCommand, () => _ = OpenSetupInstructionsAsync(),
                () => ExitSettings(true), () => ExitSettings(false)),
            BeginSettings, wizardDraft?.Language ?? preferences.Language,
            graphvizReady: GraphvizActionPolicy.CanRun(tools, toolsLoading,
                currentWorkspace: workspace is not null && !stale && !busy && DocumentsCurrent(),
                running: false),
            runGraphviz: RunGraphvizAsync,
            saveGraphvizSvg: markup => workspace is null
                ? Task.FromResult<string?>("Save refused: no current publication.")
                : SaveGraphvizSvgAsync(markup, workspace, docs.Revision),
            prepareGtkWave: PrepareGtkWaveAsync,
            openGtkWave: OpenGtkWaveAsync,
            runVeribleLint: RunVeribleLintAsync,
            runVeribleFormat: RunVeribleFormatAsync,
            runIverilogCompileCheck: RunIverilogCompileCheckAsync,
            physicalHint: physicalHint,
            selectCSharpHlsRoot: rootId => _ = SelectCSharpHlsRootAsync(rootId),
            openCSharpHlsSource: OpenCSharpHlsSource,
            openCSharpHlsHwirEndpoint: OpenCSharpHlsHwirEndpoint,
            openCSharpHlsRtlEndpoint: root => _ = OpenCSharpHlsRtlEndpointAsync(root),
            preparePhysical: hint =>
            {
                if (!DocumentsCurrent() || !hint.IsCurrent(workspace, docs.Revision, stale)) return;
                setPhysicalHint(hint);
                Open(WorkbenchView.Physical);
            });
        Element stage = RenderStage(docs.Active, isSelected: true);
        Element active = docs.ActiveArtifact is { } activeKey
            ? WorkspaceRouter.RenderArtifact(activeKey, workspace, stale, docs.Revision,
                docs.Artifacts.LineFor(activeKey), line => SelectArtifactLine(activeKey, line))
            : stage;
        Element? secondary = docs.Artifacts.Secondary is { } second
            ? WorkspaceRouter.RenderArtifact(second, workspace, stale, docs.Revision,
                docs.Artifacts.LineFor(second), line => SelectArtifactLine(second, line))
            : docs.StageSecondary is { } split && docs.Tabs.Contains(split) && split != docs.Active
                ? RenderStage(split, isSelected: false) : null;

        Element menu = Component<MainMenuBar, MainMenuProps>(new(
            () => _ = BrowseAsync(), StartImportTemplate, Refresh, Cancel, Open,
            () => setLayout(layout with { ExplorerVisible = !layout.ExplorerVisible }),
            () => setLayout(layout with { InspectorVisible = !layout.InspectorVisible }),
            () => setLayout(layout with { OutputVisible = !layout.OutputVisible }), CloseActive, workspace is not null, busy,
            () => ShowPalette(ShellPaletteMode.QuickOpen),
            () => ShowPalette(ShellPaletteMode.Commands),
            () => NextRecent(false), () => NextRecent(true),
            ReturnRecent, GoBack, GoForward,
            OpenExactDefinition, CanExactDefinition(),
            SaveUiLayout, RestoreUiLayout, ResetUiLayout, ToggleSplit, ReopenClosedArtifact,
            BeginSettings, wizardDraft?.Language ?? preferences.Language,
            () => _ = BrowseSolutionAsync(false), () => _ = BrowseSolutionAsync(true),
            () => _ = HardwareSourceExportDialog.ShowAsync(ImportOwner(), () => _acceptedWorkspace.Identity.Session?.ProjectPath,
                path => OpenAsync(path, openSources: true), path => OpenAsync(path, openHwir: true),
                (path, requestSha, receipt, openToken) => OpenAsync(path, openSources: true,
                    producerRequestSha256: requestSha, producerReceiptBytes: receipt,
                    externalCancellationToken: openToken),
                RepositorySamplePath is null ? null : Path.GetDirectoryName(RepositorySamplePath))));

        Element documents = Component<DocumentTabHost, DocumentTabProps>(new(
            docs, active, secondary, ActivateDocument, CloseDocument,
            ActivateArtifact, CloseArtifact, TogglePinArtifact, MoveArtifact,
            ToggleSplit, ShowSecondary))
            .WithKey("uiv2-docs:" + (docs.ProjectId ?? "no-project") + ":" + docs.Revision);

        Element explorer = Component<ProjectExplorerPanel, ProjectExplorerProps>(new(
            workspace, Open, SelectNode, selectedNode,
            docs.ActiveArtifact is null && docs.Active == WorkbenchView.Hwir,
            () => setLayout(layout with { ExplorerVisible = false })));
        Element inspector = Component<ObjectInspectorPanel, ObjectInspectorProps>(new(
            workspace, docs.ActiveArtifact is null ? selectedNode : null,
            docs.ActiveArtifact is null ? selectedSource : null, docs.Revision, docs.Active,
            bindings, docs.ActiveArtifact is null ? selectedBinding : null, stale));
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
            menu, explorer, documents, inspector, output, status,
            layout.Normalize(),
            paletteContent, palette != ShellPaletteMode.Closed, OnShortcut, setLayout, requestedTheme,
            wizardDraft?.Language ?? preferences.Language));
    }
}

