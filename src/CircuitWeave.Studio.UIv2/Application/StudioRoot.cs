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
using CircuitWeave.Studio.UIv2.Evidence;
using CircuitWeave.Studio.UIv2.Safety;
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
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.UIv2.Physical;
using ContentDialog = Microsoft.UI.Xaml.Controls.ContentDialog;
using ContentDialogButton = Microsoft.UI.Xaml.Controls.ContentDialogButton;
using ContentDialogResult = Microsoft.UI.Xaml.Controls.ContentDialogResult;
using RadioButtons = Microsoft.UI.Xaml.Controls.RadioButtons;
using StackPanel = Microsoft.UI.Xaml.Controls.StackPanel;
using TextBox = Microsoft.UI.Xaml.Controls.TextBox;
using Microsoft.Windows.Storage.Pickers;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;

namespace CircuitWeave.Studio.UIv2.Application;

/// <summary>
/// UI composition and explicit-action orchestration. A validated StudioWorkspaceSession
/// is the publication data source; external launches remain behind bounded ToolProviders.
/// This layer is not a process registry, verification authority or raw project parser.
/// </summary>
internal sealed class StudioRoot : Component
{
    private readonly List<StudioSavedRamVariant> _openedRamVariants = [];
    private sealed record SavedWritebackObservation(string Record, string Format, string Certificate, string Hwir, string? Rtl,
        string? MemoryMappingSha256 = null);
    private SavedWritebackObservation? _savedWritebackObservation;
    private SavedWritebackObservation? _savedWritebackRetry;
    private (StudioProjectManifest Project, string Manifest, CSharpHlsProducerHost.ObservedPin Pin)? _acceptedBridgeRevision;

    private static readonly string? RepositorySamplePath =
        RepositorySampleLocator.Find(AppContext.BaseDirectory);
    private readonly WorkspaceOperationGates _gates = new();
    private readonly ReadOnlyProjectGateway _gateway = new();
    private readonly AcceptedBindingsReader _bindingReader = new();
    private readonly ToolOperationCoordinator _toolOperations = new();
    // Sole machine-local profile and batch presentation owner. Operation
    // admission, cancellation and drain still belong to _toolOperations.
    private readonly ToolCenterProfileOwner _toolCenter = new();
    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
    private bool _closing;
    private readonly OwnedOperationGroup _rootOperations = new();
    private CancellationTokenSource _ramPublicationLifetime = new();
    private CSharpHlsPublicationSession _corePublicationSession = new();
    private CancellationTokenSource? _hardwareImportLifetime;
    private readonly GtkWaveJobLifetime _viewerJobs = new();
    private readonly PhysicalOperationLane _physicalLane = new();
    private long _physicalContextEpoch;
    private StudioProjectWatcher? _manifestWatcher;
    private ManifestWatchIdentity? _manifestWatchIdentity;
    private long _manifestWatchGeneration;
    private bool _setupPathViewActive;
    // One UI-thread preferences owner; hooks only render its immutable values.
    private readonly SettingsPreferenceOwner _settings =
        new(StartupOptions.Preferences, (UiUserPreferences value, out string reason) =>
            UiPreferenceStore.TrySave(value, out reason));
    private AcceptedWorkspaceState _acceptedWorkspace = AcceptedWorkspaceState.Initial;
    // Pending load only; freshness lives exclusively in AcceptedWorkspaceState.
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
        (ToolCenterProfileState renderedTools, Action<ToolCenterProfileState>? setToolCenterState) =
            UseState(_toolCenter.State);
        ToolProfileSnapshot tools = renderedTools.Snapshot;
        bool toolsLoading = renderedTools.Loading;
        (string? batchStatus, Action<string?>? setBatchStatus) = UseState<string?>(null);
        (Action? stopSavedRamSearch, Action<Action?> setStopSavedRamSearch) = UseState<Action?>(null);
        (ToolOperationSnapshot toolOperations, Action<ToolOperationSnapshot>? setToolOperations) =
            UseState(_toolOperations.Snapshot);
        bool toolInspecting = toolOperations.Inspection.IsActive;
        long toolProfileEpoch = renderedTools.Epoch;
        long physicalContextEpoch = _physicalContextEpoch;
        (OperationState<PhysicalOperationKind> physicalOperation, Action<OperationState<PhysicalOperationKind>>? setPhysicalOperation) =
            UseState(_physicalLane.State);
        bool physicalYosysRunning = physicalOperation.IsRunning(PhysicalOperationKind.Yosys);
        bool physicalNextpnrRunning = physicalOperation.IsRunning(PhysicalOperationKind.Nextpnr);
        bool physicalOpenRoadRunning = physicalOperation.IsRunning(PhysicalOperationKind.OpenRoad);
        bool physicalPowerRunning = physicalOperation.IsRunning(PhysicalOperationKind.Power);
        bool physicalOpenStaRunning = physicalOperation.IsRunning(PhysicalOperationKind.OpenSta);
        (YosysWslStructuralResult? physicalYosysResult, Action<YosysWslStructuralResult?>? setPhysicalYosysResult) =
            UseState<YosysWslStructuralResult?>(null);
        (NextpnrWslPhysicalResult? physicalNextpnrResult, Action<NextpnrWslPhysicalResult?>? setPhysicalNextpnrResult) =
            UseState<NextpnrWslPhysicalResult?>(null);
        (OpenRoadWslPhysicalResult? physicalOpenRoadResult, Action<OpenRoadWslPhysicalResult?>? setPhysicalOpenRoadResult) =
            UseState<OpenRoadWslPhysicalResult?>(null);
        (OpenRoadWslPhysicalResult? physicalPowerResult, Action<OpenRoadWslPhysicalResult?>? setPhysicalPowerResult) =
            UseState<OpenRoadWslPhysicalResult?>(null);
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
        ((StudioWorkspaceSession Session, IReadOnlyList<StudioSavedScheduledVariant> Entries, string Status)? variantDiscovery, Action<(StudioWorkspaceSession Session, IReadOnlyList<StudioSavedScheduledVariant> Entries, string Status)?>? setVariantDiscovery) =
            UseState<(StudioWorkspaceSession Session, IReadOnlyList<StudioSavedScheduledVariant> Entries, string Status)?>(null);
        ((StudioWorkspaceSession Session, IReadOnlyList<StudioSavedRamVariant> Entries, string Status, bool Busy)? ramDiscovery, Action<(StudioWorkspaceSession Session, IReadOnlyList<StudioSavedRamVariant> Entries, string Status, bool Busy)?>? setRamDiscovery) =
            UseState<(StudioWorkspaceSession Session, IReadOnlyList<StudioSavedRamVariant> Entries, string Status, bool Busy)?>(null);
        (bool previewComparison, Action<bool>? setPreviewComparison) = UseState(false);
        (string comparisonStatus, Action<string>? setComparisonStatus) =
            UseState("Pin the current admitted project, then independently validate the secondary.");
        ComparisonPair pair = comparePair ?? ComparisonPair.Empty;
        (UiUserPreferences preferences, Action<UiUserPreferences>? setPreferences) =
            UseState(_settings.Current);
        (UiUserPreferences? wizardDraft, Action<UiUserPreferences?>? setWizardDraft) =
            UseState<UiUserPreferences?>(_settings.Draft);
        (int wizardStep, Action<int>? setWizardStep) = UseState(0);
        (PassiveSetupInspection inspection, Action<PassiveSetupInspection>? setInspection) =
            UseState(PassiveSetupInspection.NotRun);
        (SettingsReadinessResult? readiness, Action<SettingsReadinessResult?>? setReadiness) =
            UseState<SettingsReadinessResult?>(null);
        (string setupMessage, Action<string>? setSetupMessage) = UseState("");
        var (manifestInspection, setManifestInspection) =
            UseState<(UiUserPreferences Draft, long Revision, string Status)?>(null);
        var (certificateInspection, setCertificateInspection) =
            UseState<(UiUserPreferences Draft, long Revision, string Status)?>(null);
        var (policyRefusal, setPolicyRefusal) =
            UseState<(StudioWorkspaceSession? Session, CSharpHlsBuildCoordinator.PolicyAttempt Attempt)?>(null);
        var (backendHistoryChange, setBackendHistoryChange) =
            UseState<(StudioWorkspaceSession Session, object Stamp)?>(null);

        void ResetReadiness()
        {
            _gates.SetupReadiness.Cancel();
            setReadiness(null);
        }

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
            if (!ReferenceEquals(next.Session, _acceptedWorkspace.Session))
                setPolicyRefusal(null);
            if (_acceptedBridgeRevision is { } bridge &&
                (!ReferenceEquals(next.Session?.Project, bridge.Project) || next.Session?.ProjectManifestSha256 != bridge.Manifest))
                _acceptedBridgeRevision = null;
            bool navigated = ReferenceEquals(_acceptedWorkspace.Session, next.Session) &&
                _acceptedWorkspace.Documents.Revision != next.Documents.Revision;
            if (!ReferenceEquals(_acceptedWorkspace.Documents, next.Documents) ||
                !ReferenceEquals(_acceptedWorkspace.Session, next.Session) ||
                _acceptedWorkspace.IsStale != next.IsStale)
                ResetReadiness();
            _acceptedWorkspace = next;
            if (navigated) RetireRamOperations();
            // Observe the actual document transition even if rapid navigation
            // coalesces intermediate renders.
            _toolCenter.ObserveVisit(ToolCenterVisible(next.Documents));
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

        // A TabView/menu callback from the old accepted revision may run after
        // a new publication was admitted. Guard every document mutation.
        bool DocumentsCurrent() =>
            !_closing && _acceptedWorkspace.Identity.Matches(workspace, docs.Revision) &&
            (workspace is null || docs.ProjectId == workspace.Project.ProjectId);

        bool CanUseCurrentPublication() => DocumentsCurrent() &&
            !_suspendSelection && !_acceptedWorkspace.IsStale;

        IReadOnlyList<StudioSavedRamVariant> CurrentRamChoices() =>
            ramDiscovery is { } discovery && ReferenceEquals(discovery.Session, workspace)
                ? discovery.Busy ? [] : discovery.Entries
                : _openedRamVariants;

        void ReportRamRevalidationFailure(SavedRamVariants.RevalidationFailure error, CancellationToken token)
        {
            if (token.IsCancellationRequested || !CanUseCurrentPublication()) return;
            if (workspace?.DesignCatalog is { DefaultDesign: { } key } catalog &&
                catalog.Find(key) is { } active && key == error.Design.Key &&
                active.RamRecordSha256 == error.Design.RamRecordSha256 &&
                _acceptedWorkspace.TryMarkStale(renderedWorkspace.Identity) is { } retained)
            {
                PublishAccepted(retained);
                RetirePublicationContext(replaced: false);
                setMessage(error.Message + " · last accepted RAM snapshot retained as stale. Reload to revalidate.");
            }
            else setMessage(error.Message + " · refresh the comparison.");
        }

        async Task InspectRamTargetAsync(StudioRamTargetSubject subject)
        {
            if (!CanUseCurrentPublication() || workspace is null ||
                RamCatalogPage.TargetSubject(workspace) != subject ||
                ReactorApp.PrimaryWindow?.NativeWindow is not { } owner) return;
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("inspect-ram-target", exclusive: true);
            if (owned is null) return;
            using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(owned.Token, _ramPublicationLifetime.Token);
            CancellationToken token = cancellation.Token;
            bool Current() => !token.IsCancellationRequested && CanUseCurrentPublication() &&
                RamCatalogPage.TargetSubject(workspace) == subject;
            try
            {
                if (workspace.DesignCatalog is not { DefaultDesign: { } key } catalog ||
                    catalog.Find(key) is not { } design)
                    return;
                string package = Path.GetDirectoryName(Path.GetDirectoryName(workspace.ProjectPath)!)!;
                string record = Path.Combine(package, "variant.cw-ram");
                CSharpHlsSavedRamVariant saved = await Task.Run(() => SavedRamVariants.RevalidateAsync(record, design, token), token);
                if (!Current()) return;
                if (saved is not { PhysicalPins: { } savedPhysical, PinnedComparison: { } savedComparison } ||
                    StudioRamTargetSubject.FromPinnedComparison(savedPhysical, savedComparison) != subject)
                    throw new InvalidDataException("The saved RAM package differs from the admitted review subject.");
                if (saved.CandidateReviewPin is not { } candidate)
                {
                    setMessage("RAM target review unavailable · the saved publication has no exact candidate pin.");
                    return;
                }
                StudioSavedRamVariant[] choices = CurrentRamChoices().Where(choice => choice.RecordPath is not null &&
                    choice.Design.Key != design.Key && CompiledDesignCatalog.CanCompareRam(design, choice.Design) &&
                    RamCatalogPage.PinnedTargetSubject(choice.Design) is { } otherSubject &&
                    !subject.HasSameImplementation(otherSubject)).ToArray();
                async Task<(StudioRamTargetSubject Subject, StudioRamCandidateReviewPin Pin)?> ChooseComparisonAsync()
                {
                    StudioSavedRamVariant? choice = await HardwareSourceExportDialog.SelectRamTargetComparisonAsync(owner, choices, token);
                    if (choice?.RecordPath is not { } path || !Current()) return null;
                    CSharpHlsSavedRamVariant other = await Task.Run(() => SavedRamVariants.RevalidateAsync(path, choice.Design, token), token);
                    if (!Current()) return null;
                    if (other is not { PhysicalPins: { } physical, PinnedComparison: { } comparison,
                        CandidateReviewPin: { } pin })
                        throw new InvalidDataException("The selected RAM package has no pinned candidate review identity.");
                    StudioRamTargetSubject otherSubject = StudioRamTargetSubject.FromPinnedComparison(physical, comparison);
                    if (otherSubject != RamCatalogPage.PinnedTargetSubject(choice.Design))
                        throw new InvalidDataException("The selected RAM package differs from the admitted review subject.");
                    if (subject.HasSameImplementation(otherSubject))
                        throw new InvalidDataException("The selected RAM package has the same physical implementation.");
                    return (otherSubject, pin);
                }
                await HardwareSourceExportDialog.InspectRamTargetAsync(owner, subject, candidate, Current, token,
                    choices.Length > 0 ? ChooseComparisonAsync : null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (SavedRamVariants.RevalidationFailure error)
            {
                ReportRamRevalidationFailure(error, token);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or
                System.Security.SecurityException)
            {
                if (Current()) setMessage("RAM target review refused · " + ex.Message);
            }
        }

        async Task DiscoverRamVariantsAsync(bool chooseFolder)
        {
            if (!CanUseCurrentPublication() || workspace is not { } current) return;
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("saved-ram-variants", exclusive: true);
            if (owned is null) return;
            using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(owned.Token, _ramPublicationLifetime.Token);
            CancellationToken token = cancellation.Token;
            IReadOnlyList<StudioSavedRamVariant> previous = ramDiscovery is { Busy: false } discovery && ReferenceEquals(discovery.Session, current)
                ? discovery.Entries : [];
            bool discoveryStarted = false;
            bool delivered = false;
            string status = "RAM search cancelled.";
            string? directory = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(current.ProjectPath)));
            try
            {
                if (chooseFolder) directory = await ProjectPicker.PickInstallationRootAsync();
                if (directory is null || token.IsCancellationRequested || !CanUseCurrentPublication()) return;
                discoveryStarted = true;
                setRamDiscovery((current, previous, "Checking saved RAM packages…", true));
                (IReadOnlyList<StudioSavedRamVariant> Entries, string Status) found = await Task.Run(() => SavedRamVariants.DiscoverAsync(current, directory,
                    _gateway.OpenAsync, token), token);
                if (!token.IsCancellationRequested && CanUseCurrentPublication())
                {
                    setRamDiscovery((current, found.Entries, found.Status, false));
                    delivered = true;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or InvalidOperationException or System.Security.SecurityException or
                System.Runtime.InteropServices.COMException)
            {
                if (error is SavedRamVariants.RevalidationFailure failure)
                    ReportRamRevalidationFailure(failure, token);
                status = "RAM variant discovery failed · " + error.Message;
                if (!discoveryStarted && CanUseCurrentPublication())
                    setRamDiscovery((current, previous, status, false));
            }
            finally
            {
                // Release Busy for the session that started the search, even if
                // a watcher made that session stale while discovery was pending.
                if (discoveryStarted && !delivered && !_closing && ReferenceEquals(_acceptedWorkspace.Session, current))
                    setRamDiscovery((current, previous, status, false));
            }
        }

        async Task ResumeRamVariantAsync(StudioSavedRamVariant variant)
        {
            if (_rootOperations.CleanupUnconfirmed)
            {
                if (!_closing) setMessage("RAM resume blocked · inspect the previous host cleanup before launching another process.");
                return;
            }
            if (!CanUseCurrentPublication() || workspace?.DesignCatalog is not { DefaultDesign: { } key } catalog ||
                catalog.Find(key) is not { RamArchitecture: not null } current ||
                !CompiledDesignCatalog.CanCompareRam(current, variant.Design)) return;
            string? record = variant.RecordPath;
            if (record is null || (variant.Design.Key != key || variant.Design.RamRecordSha256 != current.RamRecordSha256)
                && !CurrentRamChoices().Contains(variant)) return;
            StudioSavedRamVariant[] comparison = CurrentRamChoices().Where(entry =>
                CompiledDesignCatalog.CanCompareRam(current, entry.Design)).ToArray();
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("resume-ram-variant", exclusive: true);
            if (owned is null) return;
            if (_gates.BeginAdmission() is not { } producerTicket) return;
            CancellationTokenSource operationLifetime = _ramPublicationLifetime;
            CSharpHlsPublicationSession publicationSession = _corePublicationSession;
            using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(owned.Token, operationLifetime.Token, producerTicket.Token);
            CancellationToken token = cancellation.Token;
            SavedWritebackObservation? requestedWritebackReplay = null;
            async Task ReportPartialAsync(string message, IReadOnlyList<CSharpHlsPartialRamStage> stages,
                StudioRamWritebackStage? writeback = null)
            {
                if (token.IsCancellationRequested || !CanUseCurrentPublication()) return;
                setMessage(message);
                if (stages.Count == 0 || ReactorApp.PrimaryWindow?.NativeWindow is not { } owner) return;
                try { await HardwareSourceExportDialog.InspectPartialAsync(owner, stages, token, writeback); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                {
                    if (!token.IsCancellationRequested && CanUseCurrentPublication())
                        setMessage(message + " · Partial display unavailable · " + ex.Message);
                }
            }
            try
            {
                StudioCSharpHlsValidationMode? mode = RunPolicyPresentation.ToCoordinatorMode(preferences.CSharpHlsRequestedMode);
                CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(mode);
                string samples = Path.GetDirectoryName(RepositorySamplePath) ??
                    throw new InvalidDataException("Core host profiles are unavailable.");
                Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
                    throw new InvalidOperationException("Studio window is unavailable.");
                CSharpHlsSavedRamVariant saved = await Task.Run(() => SavedRamVariants.RevalidateAsync(record, variant.Design, token), token);
                if (!CanUseCurrentPublication()) return;
                bool publishSavedFolded = false;
                if (saved.FoldedParentReportSha256 is not null)
                {
                    RadioButtons foldedRoutes = new RadioButtons { Items = { "Resume", "Publish and export folded RTL", "Recheck export" }, SelectedIndex = 0 };
                    ContentDialog foldedRoute = new ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Saved folded RAM candidate", Content = foldedRoutes,
                        PrimaryButtonText = "Continue", CloseButtonText = "Cancel",
                        DefaultButton = ContentDialogButton.Primary
                    };
                    ContentDialogResult selectedRoute;
                    using (token.Register(() => window.DispatcherQueue.TryEnqueue(() => foldedRoute.Hide())))
                        selectedRoute = await foldedRoute.ShowAsync();
                    if (selectedRoute != ContentDialogResult.Primary || !CanUseCurrentPublication()) return;
                    if (foldedRoutes.SelectedIndex == 2)
                    {
                        await RecheckFoldedPublicationAsync();
                        return;
                    }
                    publishSavedFolded = foldedRoutes.SelectedIndex == 1;
                }

                async Task RecheckFoldedPublicationAsync()
                {
                    FolderPicker exportPicker = new Microsoft.Windows.Storage.Pickers.FolderPicker(window.AppWindow.Id);
                    PickFolderResult? exportFolder = await exportPicker.PickSingleFolderAsync();
                    if (exportFolder is null || !CanUseCurrentPublication()) return;
                    TextBox exportPin = new TextBox { Header = "Expected folded export SHA-256", MaxLength = 64 };
                    ContentDialog confirmExport = new ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Recheck folded RAM publication", Content = exportPin,
                        PrimaryButtonText = "Verify", CloseButtonText = "Cancel"
                    };
                    using CancellationTokenRegistration cancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => confirmExport.Hide()));
                    if (await confirmExport.ShowAsync() != ContentDialogResult.Primary || !CanUseCurrentPublication()) return;
                    string expectedExport = exportPin.Text.Trim().ToLowerInvariant();
                    if (expectedExport.Length != 64 || !expectedExport.All(char.IsAsciiHexDigitLower) ||
                        saved.RecordSha256 is not { Length: 64 } parentRecordPin)
                        throw new InvalidDataException("Valid folded export and parent record SHA-256 pins are required.");
                    CSharpHlsFoldedPublicationReceipt foldedReceipt = await CSharpHlsProducerHost.ReopenFoldedPublicationAsync(
                        exportFolder.Path, expectedExport, record, parentRecordPin, token);
                    if (!CanUseCurrentPublication()) return;
                    setMessage($"Folded publication rechecked · invocation {foldedReceipt.CompilerInvocation:D} · " +
                        $"HWIR {foldedReceipt.HwirSha256} · RTL {foldedReceipt.RtlSha256} · " +
                        $"candidate {foldedReceipt.CandidateSha256} · manifest {foldedReceipt.ManifestSha256} · EvidenceUnavailable · NotRun");
                    ContentDialog reviewPrompt = new ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Folded publication rechecked", Content = $"Candidate {foldedReceipt.CandidateSha256}",
                        PrimaryButtonText = "Inspect target measurements…", CloseButtonText = "Close"
                    };
                    using (CancellationTokenRegistration promptCancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => reviewPrompt.Hide())))
                    {
                        if (await reviewPrompt.ShowAsync() != ContentDialogResult.Primary || !CanUseCurrentPublication()) return;
                    }
                    async Task<string?> PickReviewJsonAsync()
                    {
                        FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
                        picker.FileTypeFilter.Add(".json");
                        return (await picker.PickSingleFileAsync())?.Path;
                    }
                    static string ReadReviewPin(string value)
                    {
                        string pin = value.Trim().ToLowerInvariant();
                        if (pin.Length != 64 || !pin.All(char.IsAsciiHexDigitLower))
                            throw new InvalidDataException("A separate lowercase SHA-256 pin is required for every review input.");
                        return pin;
                    }
                    async Task<(string Review, string ReviewPin, string Constraints, string Context,
                        string Binding, string Manifest, string[] Artifacts)?> PickReviewInputsAsync(string label, string? commonContext)
                    {
                        string? reviewPath = await PickReviewJsonAsync();
                        if (reviewPath is null || !CanUseCurrentPublication()) return null;
                        TextBox reviewSha = new TextBox { Header = "Original review SHA-256", MaxLength = 64 };
                        TextBox constraintsSha = new TextBox { Header = "Target constraints SHA-256", MaxLength = 64 };
                        TextBox contextSha = new TextBox { Header = "Common measurement context SHA-256", MaxLength = 64,
                                Text = commonContext ?? "", IsReadOnly = commonContext is not null };
                        ContentDialog pinDialog = new ContentDialog
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = label,
                            Content = new StackPanel { Spacing = 6, Children = { reviewSha, constraintsSha, contextSha } },
                            PrimaryButtonText = "Select binding", CloseButtonText = "Cancel"
                        };
                        using (CancellationTokenRegistration pinCancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => pinDialog.Hide())))
                            if (await pinDialog.ShowAsync() != ContentDialogResult.Primary || !CanUseCurrentPublication()) return null;
                        string reviewPin = ReadReviewPin(reviewSha.Text);
                        string targetPin = ReadReviewPin(constraintsSha.Text);
                        string contextPin = commonContext ?? ReadReviewPin(contextSha.Text);
                        string? bindingPath = await PickReviewJsonAsync();
                        if (bindingPath is null || !CanUseCurrentPublication()) return null;
                        ContentDialog manifestPrompt = new ContentDialog
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = "Select original EDA manifest", PrimaryButtonText = "Select file", CloseButtonText = "Cancel"
                        };
                        using (CancellationTokenRegistration manifestCancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => manifestPrompt.Hide())))
                            if (await manifestPrompt.ShowAsync() != ContentDialogResult.Primary || !CanUseCurrentPublication()) return null;
                        string? manifestPath = await PickReviewJsonAsync();
                        if (manifestPath is null || !CanUseCurrentPublication()) return null;
                        FileOpenPicker artifactsPicker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
                        artifactsPicker.FileTypeFilter.Add("*");
                        IReadOnlyList<PickFileResult>? artifactFiles = await artifactsPicker.PickMultipleFilesAsync();
                        if (artifactFiles is null || artifactFiles.Count == 0 || !CanUseCurrentPublication()) return null;
                        return (reviewPath, reviewPin, targetPin, contextPin, bindingPath, manifestPath, artifactFiles.Select(file => file.Path).ToArray());
                    }
                    (string Review, string ReviewPin, string Constraints, string Context, string Binding, string Manifest, string[] Artifacts)? firstInputs = await PickReviewInputsAsync("Pin original target review", null);
                    if (firstInputs is not { } first || !CanUseCurrentPublication()) return;
                    string contextPin = first.Context;
                    RamTargetReviewV1 targetReview = await CSharpHlsProducerHost.ReadFoldedTargetReviewAsync(foldedReceipt,
                        first.Review, first.ReviewPin, first.Constraints, contextPin, first.Binding, first.Manifest, first.Artifacts, token);
                    if (!CanUseCurrentPublication()) return;
                    StudioSavedRamVariant[] compareChoices = CurrentRamChoices().Append(variant).Where(choice => choice.RecordPath is not null &&
                        choice.Design.RamRecordSha256 is not null && CompiledDesignCatalog.CanCompareRam(variant.Design, choice.Design) &&
                        (choice.Design.RamFoldedParentReportSha256 is not null ||
                         RamCatalogPage.PinnedTargetSubject(choice.Design) is { } ordinary &&
                         (ordinary.Physical.HwirSha256, ordinary.RtlSha256) != (foldedReceipt.HwirSha256, foldedReceipt.RtlSha256)))
                        .DistinctBy(choice => choice.Design.RamRecordSha256, StringComparer.Ordinal).ToArray();
                    string reviewText = $"Diagnostic target review · {targetReview.Status} · {targetReview.Verification}\n" +
                        $"Compiler invocation {foldedReceipt.CompilerInvocation:D}\nReview {targetReview.ReviewSha256}\n" +
                        string.Join("\n", targetReview.Measurements.Select(metric => $"{metric.Name} · {metric.Value} {metric.Unit}"));
                    ContentDialog measurementsDialog = new ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Target measurements · diagnostic only",
                        Content = new TextBox { Text = reviewText, IsReadOnly = true, AcceptsReturn = true,
                            TextWrapping = TextWrapping.Wrap, MaxHeight = 360 },
                        PrimaryButtonText = compareChoices.Length > 0 ? "Compare with saved candidate…" : "",
                        CloseButtonText = "Close"
                    };
                    using (CancellationTokenRegistration measurementsCancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => measurementsDialog.Hide())))
                        if (await measurementsDialog.ShowAsync() != ContentDialogResult.Primary ||
                            !CanUseCurrentPublication() || compareChoices.Length == 0) return;
                    Microsoft.UI.Xaml.Controls.ComboBox candidateChoices = new Microsoft.UI.Xaml.Controls.ComboBox();
                    foreach (StudioSavedRamVariant? choice in compareChoices)
                        candidateChoices.Items.Add($"{choice.Design.RamPhysicalPins?.Selection ?? choice.Design.RootId} · {choice.Design.Key.ManifestSha256}");
                    candidateChoices.SelectedIndex = 0;
                    ContentDialog chooseCandidate = new ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Select second saved RAM candidate", Content = candidateChoices,
                        PrimaryButtonText = "Continue", CloseButtonText = "Cancel"
                    };
                    using (CancellationTokenRegistration candidateCancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => chooseCandidate.Hide())))
                        if (await chooseCandidate.ShowAsync() != ContentDialogResult.Primary || !CanUseCurrentPublication()) return;
                    int selectedIndex = candidateChoices.SelectedIndex;
                    if (selectedIndex < 0 || selectedIndex >= compareChoices.Length) return;
                    StudioSavedRamVariant secondVariant = compareChoices[selectedIndex];
                    string secondRecord = secondVariant.RecordPath!;
                    CSharpHlsSavedRamVariant secondSaved = await Task.Run(() => SavedRamVariants.RevalidateAsync(secondRecord, secondVariant.Design, token), token);
                    if (!CanUseCurrentPublication() || secondSaved.RecordSha256 is not { Length: 64 } secondRecordPin) return;
                    CSharpHlsFoldedPublicationReceipt? secondFolded = null;
                    StudioRamTargetSubject? secondSubject = null;
                    StudioRamCandidateReviewPin? secondCandidatePin = secondSaved.CandidateReviewPin;
                    if (secondSaved.FoldedParentReportSha256 is not null)
                    {
                        FolderPicker secondExportPicker = new Microsoft.Windows.Storage.Pickers.FolderPicker(window.AppWindow.Id);
                        PickFolderResult? secondExportFolder = await secondExportPicker.PickSingleFolderAsync();
                        if (secondExportFolder is null || !CanUseCurrentPublication()) return;
                        TextBox secondExportPinInput = new TextBox { Header = "Second folded export SHA-256", MaxLength = 64 };
                        ContentDialog secondExportDialog = new ContentDialog
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = "Pin second folded export", Content = secondExportPinInput,
                            PrimaryButtonText = "Recheck", CloseButtonText = "Cancel"
                        };
                        using (CancellationTokenRegistration secondExportCancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => secondExportDialog.Hide())))
                            if (await secondExportDialog.ShowAsync() != ContentDialogResult.Primary || !CanUseCurrentPublication()) return;
                        string secondExportPin = ReadReviewPin(secondExportPinInput.Text);
                        secondFolded = await CSharpHlsProducerHost.ReopenFoldedPublicationAsync(
                            secondExportFolder.Path, secondExportPin, secondRecord, secondRecordPin, token);
                    }
                    else
                    {
                        if (secondSaved.CandidateReviewPin is null || secondSaved.PhysicalPins is not { } physical ||
                            secondSaved.PinnedComparison is not { } comparison)
                            throw new InvalidDataException("The second saved candidate has no admitted review identity.");
                        secondSubject = StudioRamTargetSubject.FromPinnedComparison(physical, comparison);
                        if (secondSubject != RamCatalogPage.PinnedTargetSubject(secondVariant.Design))
                            throw new InvalidDataException("The second saved candidate differs from the accepted target subject.");
                        secondCandidatePin = secondSaved.CandidateReviewPin;
                    }
                    if (!CanUseCurrentPublication()) return;
                    if ((secondFolded?.HwirSha256 ?? secondSubject!.Physical.HwirSha256,
                        secondFolded?.RtlSha256 ?? secondSubject!.RtlSha256) == (foldedReceipt.HwirSha256, foldedReceipt.RtlSha256))
                        throw new InvalidDataException("Choose a different HWIR or RTL implementation for comparison.");
                    (string Review, string ReviewPin, string Constraints, string Context, string Binding, string Manifest, string[] Artifacts)? secondInputs = await PickReviewInputsAsync("Pin second target review", contextPin);
                    if (secondInputs is not { } second || !CanUseCurrentPublication()) return;
                    RamTargetReviewV1 secondReview = secondFolded is { } foldedSecond
                        ? await CSharpHlsProducerHost.ReadFoldedTargetReviewAsync(foldedSecond,
                            second.Review, second.ReviewPin, second.Constraints, contextPin,
                            second.Binding, second.Manifest, second.Artifacts, token)
                        : await CSharpHlsProducerHost.ReadRamTargetReviewAsync(secondSubject!, secondCandidatePin!,
                            second.Review, second.ReviewPin, second.Constraints, contextPin,
                            second.Binding, second.Manifest, second.Artifacts, token);
                    if (!CanUseCurrentPublication()) return;
                    ContentDialog comparisonDialog = new ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "RAM observations · diagnostic only",
                        Content = new TextBox
                        {
                            Text = $"{foldedReceipt.RtlSha256} → {secondFolded?.RtlSha256 ?? secondSubject!.RtlSha256}\n" +
                                $"Target {targetReview.Target} · Context {contextPin}\n" +
                                HardwareSourceExportDialog.FormatMeasurementComparison(
                                    targetReview, secondReview, contextPin),
                            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 360
                        },
                        CloseButtonText = "Close"
                    };
                    using CancellationTokenRegistration comparisonCancel = token.Register(() => window.DispatcherQueue.TryEnqueue(() => comparisonDialog.Hide()));
                    await comparisonDialog.ShowAsync();
                }
                (ReadOnlyMemory<byte> Request, CSharpHlsStageCheckpoint Checkpoint)? retained = await CSharpHlsProducerHost.TryReadRetainedRamResumeInputsAsync(record, saved, token);
                if (!CanUseCurrentPublication()) return;
                if (retained is null)
                {
                    FileOpenPicker picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(window.AppWindow.Id);
                    picker.FileTypeFilter.Add(".cw-stage");
                    string? checkpointPath = (await picker.PickSingleFileAsync())?.Path;
                    if (checkpointPath is null || !CanUseCurrentPublication()) return;
                    retained = await CSharpHlsProducerHost.ReadRamResumeInputsAsync(record, saved, checkpointPath, token);
                }
                (ReadOnlyMemory<byte> Request, CSharpHlsStageCheckpoint Checkpoint) inputs = retained.Value;
                (CSharpHlsStopStage? Stop, string? Certificate, string? Format) writeback = (null, null, null);
                string? writebackHwir = null;
                bool dedicatedFullBir = CSharpHlsProducerHost.CanResumeSavedDedicatedFullBirWriteback(saved);
                bool sharedWriteback = CSharpHlsProducerHost.CanResumeSavedSharedWriteback(saved);
                bool sharedHeaderFusion = CSharpHlsProducerHost.CanResumeSavedSharedHeaderFusionWriteback(saved);
                StudioRamFoldedAlternativeV1? reportedFolded = CSharpHlsProducerHost.TryReadSavedFoldedAlternative(saved);
                if (!publishSavedFolded && (dedicatedFullBir || sharedWriteback))
                {
                    SavedWritebackObservation? previous = _savedWritebackRetry is { } retry && retry.Record == saved.RecordSha256
                        ? retry
                        : _savedWritebackObservation is { } cached && cached.Record == saved.RecordSha256 ? cached : null;
                    (bool Accepted, CSharpHlsStopStage? Stop, string? Certificate, string? Hwir, string? Format, string? Mapping) choice = await HardwareSourceExportDialog.SelectSavedWritebackAsync(window, dedicatedFullBir, sharedHeaderFusion,
                        previous?.Certificate, previous?.Hwir, previous?.Rtl, previous?.Format, token,
                        previous?.MemoryMappingSha256, reportedFolded);
                    if (!choice.Accepted || !CanUseCurrentPublication()) return;
                    writeback = (choice.Stop, choice.Certificate, choice.Format);
                    writebackHwir = choice.Hwir;
                    if (choice.Stop is (CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) &&
                        choice.Format is ("ram-writeback-v6" or "ram-writeback-v7" or "ram-writeback-v8" or "ram-writeback-v9") &&
                        saved.RecordSha256 is { } replayRecordSha && choice.Certificate is { } certificateSha &&
                        choice.Hwir is { } hwirSha)
                    {
                        string? priorMapping = previous is not null && previous.Format == choice.Format &&
                            previous.Certificate == certificateSha && previous.Hwir == hwirSha
                            ? previous.MemoryMappingSha256 : null;
                        if (choice.Mapping is { } entered && priorMapping is not null && entered != priorMapping)
                            throw new InvalidDataException("The entered mapping pin differs from the previously observed replay.");
                        requestedWritebackReplay = new(replayRecordSha, choice.Format, certificateSha, hwirSha, null,
                            choice.Mapping ?? priorMapping);
                    }
                }
                (bool Accepted, string? Policy, StudioRamSearch? Search, StudioRamBudget? Budget, bool Exact, StudioRamIntent? Intent) requested =
                    writeback.Stop is null && !publishSavedFolded
                        ? await HardwareSourceExportDialog.SelectRamResumePolicyAsync(window, saved.Architecture.SharedOpcode, token)
                        : (true, saved.Architecture.SharedOpcode, null, null, true, null);
                if (!requested.Accepted || !CanUseCurrentPublication()) return;
                CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(Path.Combine(samples, "csharp-hls-producer.local.json"), token);
                ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(Path.Combine(samples, "external-tools.local.json"), token);
                YosysWslRuntimeProfile host = tools.YosysWslRuntime ?? throw new InvalidDataException("Pinned WSL sandbox profile is missing.");
                string structuralFormat = requested.Intent is not null &&
                    local.RamStructuralFormat is not (StudioRamPortLineage.Format or StudioRamStructuralV5.Format or
                        StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)
                    ? StudioRamStructuralCapabilities.V3 : local.RamStructuralFormat;
                CSharpHlsProducerRuntimeProfile profile = local.ToRuntimeProfile() with { EnableStageCheckpoints = true,
                    RamStructuralFormat = structuralFormat };
                bool exactReportedFolded = reportedFolded is { } retainedAlternative &&
                    writeback.Format == (retainedAlternative.Selection == "dedicated" ? "ram-writeback-v7" : "ram-writeback-v9") &&
                    writeback.Certificate == retainedAlternative.CertificateSha256 && writebackHwir == retainedAlternative.LoweredHwirSha256 &&
                    requestedWritebackReplay?.MemoryMappingSha256 == retainedAlternative.MappingSha256;
                CSharpHlsMemoryBirInput intent = publishSavedFolded
                    ? await CSharpHlsProducerHost.ResumeSavedFoldedPublicationAsync(record, saved, token)
                    : exactReportedFolded && writeback.Stop is { } reportedStop
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedFoldedAlternativeAsync(record, saved, reportedStop, token), token)
                    : writeback.Stop is { } mappingStop && writeback.Format == "ram-writeback-v7"
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedHeaderFusionMappingAsync(record, saved, mappingStop,
                        writeback.Certificate, token, writebackHwir, requestedWritebackReplay?.MemoryMappingSha256), token)
                    : writeback.Stop is { } sharedMappingStop && writeback.Format == "ram-writeback-v9"
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedSharedHeaderFusionMappingAsync(record, saved,
                        sharedMappingStop, writeback.Certificate, token, writebackHwir, requestedWritebackReplay?.MemoryMappingSha256), token)
                    : writeback.Stop is { } sharedFusionStop && writeback.Format == "ram-writeback-v8"
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedSharedHeaderFusionWritebackAsync(record, saved,
                        sharedFusionStop, writeback.Certificate, token, writebackHwir), token)
                    : writeback.Stop is { } fusionStop && writeback.Format == "ram-writeback-v6"
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedHeaderFusionWritebackAsync(record, saved, fusionStop, writeback.Certificate, token, writebackHwir), token)
                    : writeback.Stop is { } fullStop && writeback.Format == "ram-writeback-v5"
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedDedicatedFullBirWritebackAsync(record, saved, fullStop, writeback.Certificate, token, writebackHwir), token)
                    : writeback.Stop is { } sharedFullStop && writeback.Format == "ram-writeback-v4"
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedFullBirWritebackAsync(record, saved, sharedFullStop, writeback.Certificate, token, writebackHwir), token)
                    : writeback.Stop is { } stop
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedSharedWritebackAsync(record, saved, stop, writeback.Certificate, token, writebackHwir), token)
                    : requested.Exact
                    ? await Task.Run(() => CSharpHlsProducerHost.ResumeSavedPhysicalAsync(record, saved, inputs.Checkpoint, token), token)
                    : new CSharpHlsMemoryBirInput(false, inputs.Checkpoint)
                        { SharedOpcode = requested.Policy, Search = requested.Search, Budget = requested.Budget, Intent = requested.Intent };
                token.ThrowIfCancellationRequested();
                StudioRamStructuralReport.Variant? selectedRow = null;
                StudioRamFoldedAlternativeV1? selectedFolded = null;
                CSharpHlsStopStage? foldedStop = null;
                DispatcherQueue dispatcher = window.DispatcherQueue;
                Task<bool> ApproveRamAsync(CSharpHlsProducerRunPreview preview) =>
                    HardwareSourceExportDialog.DispatchAsync(dispatcher, token, async () =>
                {
                    token.ThrowIfCancellationRequested();
                    if (!CanUseCurrentPublication()) return false;
                    preview.BindPublicationSession(publicationSession);
                    if (!string.Equals(preview.ProducerImageSha256, saved.Receipt.ProducerImageSha256, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(preview.ProducerSourceSnapshotSha256, saved.Receipt.ProducerSourceSnapshotSha256, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(preview.SystemIdentitySha256, saved.Receipt.SystemRuntimeIdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(preview.FirtoolRuntimeIdentitySha256, saved.Receipt.FirtoolRuntimeIdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(preview.ProducerIdentitySha256, saved.Receipt.ProducerIdentitySha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The saved variant requires its pinned Core producer.");
                    ContentDialog dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
                    {
                        XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                        Title = "Resume RAM compilation",
                        PrimaryButtonText = "Run once",
                        CloseButtonText = "Cancel",
                        Content = new Microsoft.UI.Xaml.Controls.ScrollViewer { MaxHeight = 360,
                            Content = new Microsoft.UI.Xaml.Controls.TextBlock
                        {
                            TextWrapping = TextWrapping.Wrap,
                            Text = $"LegacyStrict · {preview.RamApprovalSummary}\nRoot {saved.RootId}\nBIR {saved.Architecture.RamBirSha256}\n" +
                                $"Checkpoint {inputs.Checkpoint.Sha256}\nAllocation {intent.Intent?.Argument() ?? intent.Search?.Argument() ?? intent.SharedOpcode ?? "dedicated"}\n" +
                                $"Request {preview.RequestSha256}\nProducer {preview.ProducerImageSha256}\n" +
                                $"Runtime {preview.ProducerIdentitySha256}\nIsolation {preview.Boundary}\n" +
                                (foldedStop is not null || writeback.Stop is not null || intent.Search is not null || intent.Intent is not null ? "" : saved.BridgePin is null ?
                                    "New variant storage · local checkpoint cache only\n" :
                                    "New variant storage · retain exact roots in HardwareBridge\n") +
                                (foldedStop is { } foldedStage && selectedFolded is { } folded ?
                                    $"Exact folded {foldedStage} candidate · parent checkpoint {folded.ParentHwirCheckpointSha256} · Publication NotRun" :
                                writeback.Stop is { } writebackStop ? $"Exact saved {writeback.Format} · certified {writebackStop} candidate · no publication" :
                                intent.Search is null && intent.Intent is null ? selectedRow is null ? requested.Exact ? "Exact saved HWIR · RTL candidate" : "Fresh allocation from BIR · RTL candidate" :
                                    $"Resume exact HWIR {selectedRow.HwirSha256} · RTL candidate · verification NotRun" :
                                    $"Check Core capabilities and explore HWIR including base policies · budget {(intent.Intent?.Budget ?? intent.Budget)?.Argument() ?? "none"} · no publication")
                        } }
                    };
                    using CancellationTokenRegistration cancel = token.Register(() => dispatcher.TryEnqueue(() => dialog.Hide()));
                    return await dialog.ShowAsync() == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary &&
                        !token.IsCancellationRequested && CanUseCurrentPublication();
                });
                if (intent.Search is not null || intent.Intent is not null)
                {
                    using CancellationTokenSource cooperativeStop = new CancellationTokenSource();
                    bool searching = true;
                    void ClearStop()
                    {
                        if (!searching) return;
                        searching = false;
                        if (!_closing) setStopSavedRamSearch(null);
                    }
                    bool CanStopSearch() => searching && !token.IsCancellationRequested && CanUseCurrentPublication() &&
                        _gates.Load.IsCurrent(producerTicket) && ReferenceEquals(_ramPublicationLifetime, operationLifetime);
                    void StopSearch()
                    {
                        if (!CanStopSearch() || cooperativeStop.IsCancellationRequested) return;
                        setStopSavedRamSearch(null);
                        setMessage("Folded RAM · Stop requested · Waiting for completed progress");
                        try { cooperativeStop.Cancel(); }
                        catch (AggregateException error) { setMessage("Could not request RAM search stop · " + error.Message); }
                    }
                    CSharpHlsProducerHost.RamExplorationRun? exploration;
                    try
                    {
                        exploration = await CSharpHlsBuildCoordinator.ExploreMemoryAsync(profile, host, inputs.Request,
                            intent, ApproveRamAsync, token, mode, report =>
                            HardwareSourceExportDialog.DispatchAsync<StudioRamStructuralReport.Variant?>(dispatcher, token, async () =>
                            {
                                ClearStop();
                                if (cooperativeStop.IsCancellationRequested || !CanUseCurrentPublication()) return null;
                                if (report.BirSha256 != saved.Architecture.RamBirSha256 ||
                                    report.SnapshotSha256 != saved.Architecture.SnapshotSha256)
                                    throw new InvalidDataException("Structural report belongs to a different BIR or snapshot.");
                                selectedRow = await HardwareSourceExportDialog.SelectStructuralVariantAsync(window, report, token);
                                return selectedRow;
                            }), cooperativeStop: cooperativeStop.Token, cooperativeStopAvailable: () =>
                            {
                                dispatcher.TryEnqueue(() =>
                                {
                                    if (CanStopSearch()) setStopSavedRamSearch(StopSearch);
                                });
                            });
                    }
                    finally { ClearStop(); }
                    token.ThrowIfCancellationRequested();
                    if (!CanUseCurrentPublication()) return;
                    if (exploration is not null && (exploration.BirSha256 != saved.Architecture.RamBirSha256 ||
                        exploration.SnapshotSha256 != saved.Architecture.SnapshotSha256))
                        throw new InvalidDataException("Structural report belongs to a different BIR or snapshot.");
                    if (exploration?.FoldedSearch is { } foldedProgress &&
                        (foldedProgress.IsPartial || cooperativeStop.IsCancellationRequested))
                    {
                        setMessage($"Folded RAM · {foldedProgress.Status} · {foldedProgress.CompletedCount}/{foldedProgress.TotalCount} alternatives · Publication NotRun");
                        ContentDialog progressDialog = new ContentDialog
                        {
                            XamlRoot = ((FrameworkElement)window.Content).XamlRoot,
                            Title = "Folded RAM search progress",
                            Content = new TextBox { Text = RamArchitecturePresentation.DescribeFoldedProgress(foldedProgress),
                                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 360 },
                            CloseButtonText = "Close"
                        };
                        using CancellationTokenRegistration closeProgress = token.Register(() => dispatcher.TryEnqueue(() => progressDialog.Hide()));
                        await progressDialog.ShowAsync();
                        return;
                    }
                    if (exploration?.SelectedPlan is not { } plan)
                    {
                        setMessage(exploration is null ? "RAM search cancelled."
                            : $"HWIR · {exploration.SearchStatus} · no selection · publication NotRun");
                        return;
                    }
                    if (selectedRow is null || selectedRow != plan.Row)
                        throw new InvalidDataException("Core retained a different RAM selection. Review the search again.");
                    if (exploration.CanResumeFolded && exploration.FoldedSearch?.Alternatives.Single(row => row.Selection == plan.Row.Selection) is { } alternative)
                    {
                        (bool Accepted, CSharpHlsStopStage? Stop, bool PublishReview) route = await HardwareSourceExportDialog.DispatchAsync(dispatcher, token,
                            () => HardwareSourceExportDialog.SelectFoldedReplayAsync(window, alternative, token));
                        if (!route.Accepted || !CanUseCurrentPublication()) return;
                        foldedStop = route.Stop;
                        if (foldedStop is not null) selectedFolded = alternative;
                    }
                    intent = foldedStop is { } target ? exploration.ResumeFolded(inputs.Checkpoint, target) : exploration.Resume(inputs.Checkpoint);
                }
                (CSharpHlsStageObservation? Stage, CSharpHlsProducerRun? Run) runResult = await CSharpHlsBuildCoordinator.RunMemoryAsync(profile, host, inputs.Request,
                    intent, ApproveRamAsync, token, mode);
                await using CSharpHlsProducerRun? run = runResult.Run;
                token.ThrowIfCancellationRequested();
                if (publishSavedFolded)
                {
                    if (!CanUseCurrentPublication() || run is null) return;
                    CSharpHlsFoldedPublicationReceipt folded = run.FoldedPublication ?? throw new InvalidDataException("Missing verified folded publication.");
                    FolderPicker picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(window.AppWindow.Id);
                    PickFolderResult? folder = await picker.PickSingleFolderAsync();
                    if (folder is null || !CanUseCurrentPublication()) return;
                    string foldedDestination = Path.Combine(folder.Path, "folded-" + folded.ManifestSha256);
                    string exportPin = await CSharpHlsProducerHost.ExportFoldedPublicationAsync(foldedDestination, run, token);
                    if (CanUseCurrentPublication()) setMessage($"Folded RAM CandidateOnly · {foldedDestination} · " +
                        $"Export SHA-256 {exportPin} · candidate {folded.CandidateSha256}");
                    return;
                }
                if (foldedStop is { } selectedStop && selectedFolded is { } retainedFolded)
                {
                    if (!CanUseCurrentPublication()) return;
                    if (run is not null) throw new InvalidDataException("Folded replay returned a publication.");
                    if (runResult.Stage is null) return;
                    if (runResult.Stage.RamWriteback is not { } exact || exact.CertificateSha256 != retainedFolded.CertificateSha256 ||
                        exact.HwirSha256 != retainedFolded.LoweredHwirSha256 || exact.MemoryMappingSha256 != retainedFolded.MappingSha256)
                        throw new InvalidDataException("Folded replay differs from the retained search pins.");
                    setMessage($"{exact.Format} · {selectedStop} · CandidateOnly · II {exact.Certificate.InitiationInterval} enabled edges · certificate {exact.CertificateSha256} · HWIR {exact.HwirSha256} · mapping {exact.MemoryMappingSha256} · Publication NotRun");
                    return;
                }
                if (writeback.Stop is not null)
                {
                    if (!CanUseCurrentPublication()) return;
                    if (runResult.Stage is null && run is null) return;
                    if (runResult.Stage?.RamWriteback is not { } observation || observation.Format != writeback.Format)
                        throw new InvalidDataException("Certified writeback result is unavailable.");
                    if (saved.RecordSha256 is not { Length: 64 } observedRecordSha)
                        throw new InvalidDataException("Saved record identity is unavailable.");
                    if (requestedWritebackReplay?.MemoryMappingSha256 is { } mappingPin &&
                        observation.MemoryMappingSha256 != mappingPin)
                        throw new InvalidDataException("Writeback replay differs from the previously observed RAM mapping.");
                    string? retainedRtl = observation.RtlSha256;
                    if (_savedWritebackObservation is { } previous && previous.Record == observedRecordSha &&
                        previous.Format == writeback.Format &&
                        writeback.Certificate == previous.Certificate)
                    {
                        if (observation.CertificateSha256 != previous.Certificate || observation.HwirSha256 != previous.Hwir ||
                            observation.MemoryMappingSha256 != previous.MemoryMappingSha256 ||
                            previous.Rtl is not null && retainedRtl is not null && retainedRtl != previous.Rtl)
                            throw new InvalidDataException("Writeback replay differs from the previously observed pins.");
                        retainedRtl ??= previous.Rtl;
                    }
                    _savedWritebackObservation = new(observedRecordSha, observation.Format, observation.CertificateSha256,
                        observation.HwirSha256, retainedRtl, observation.MemoryMappingSha256);
                    if (_savedWritebackRetry is { } completedRetry && completedRetry.Record == observedRecordSha)
                        _savedWritebackRetry = null;
                    StudioRamWritebackCertificate certificate = observation.Certificate;
                    string schedule = $"II {certificate.InitiationInterval} enabled edges" +
                        (observation.Format is "ram-writeback-v6" or "ram-writeback-v7" or "ram-writeback-v8" or "ram-writeback-v9"
                            ? $" (parent II {certificate.InitiationInterval + 1})" : "") +
                        $" · resource minimum {certificate.ResourceMinimumII} · recurrence minimum {certificate.RecurrenceMinimumII}";
                    setMessage($"{observation.Format} · {writeback.Stop} · CandidateOnly · {schedule}" +
                        $" · certificate {observation.CertificateSha256} · HWIR {observation.HwirSha256}" +
                        (observation.RtlSha256 is { } rtl ? $" · RTL {rtl}" : "") +
                        (observation.MemoryMapping is { } mapping ? $" · {mapping.Scope} · {mapping.Rows.Count} rows · mapping {observation.MemoryMappingSha256}" : "") + " · publication NotRun");
                    if (observation.MemoryMapping is { } acceptedMapping && CanUseCurrentPublication())
                    {
                        try
                        {
                            await HardwareSourceExportDialog.DispatchAsync(window.DispatcherQueue, token, async () =>
                            {
                                if (CanUseCurrentPublication())
                                    await HardwareSourceExportDialog.InspectMemoryMappingAsync(window, acceptedMapping,
                                        observation.MemoryMappingSha256, token);
                                return true;
                            });
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                        catch (System.Runtime.InteropServices.COMException) when (!CanUseCurrentPublication()) { }
                    }
                    return;
                }
                if (run is null || !CanUseCurrentPublication()) return;
                if (run.RamArchitecture is not { } rebuilt || run.RamLoop is null ||
                    run.TransitionResult?.PublicationStatus != StudioCSharpHlsTransitionPublicationStatus.CandidateOnly ||
                    !string.Equals(run.HostReceipt.SystemRuntimeIdentitySha256, saved.Receipt.SystemRuntimeIdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(run.HostReceipt.FirtoolRuntimeIdentitySha256, saved.Receipt.FirtoolRuntimeIdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                    rebuilt.RequestSha256 != saved.Architecture.RequestSha256 ||
                    rebuilt.SnapshotSha256 != saved.Architecture.SnapshotSha256 ||
                    rebuilt.RamBirSha256 != saved.Architecture.RamBirSha256 ||
                    (requested.Exact && (rebuilt.RtlSha256 != saved.Architecture.RtlSha256 ||
                        rebuilt.HwirSha256 != saved.Architecture.HwirSha256 ||
                        rebuilt.ArchitectureCheckpointSha256 != saved.Architecture.ArchitectureCheckpointSha256 ||
                        rebuilt.HwirCheckpointSha256 != saved.Architecture.HwirCheckpointSha256)) ||
                    rebuilt.SharedOpcode != intent.SharedOpcode)
                    throw new InvalidDataException("The resumed candidate differs from the retained BIR, requested allocation, or expected reproducible HWIR.");
                if (string.Equals(run.HostReceipt.ManifestSha256, saved.Receipt.ManifestSha256, StringComparison.OrdinalIgnoreCase))
                {
                    setMessage("RAM candidate reproduced the saved publication · Verification NotRun.");
                    return;
                }
                string directory = Path.GetDirectoryName(Path.GetDirectoryName(record)!)!;
                string destination = Path.Combine(directory, "ram-" + run.HostReceipt.ManifestSha256.ToLowerInvariant());
                bool CurrentSave() => _gates.Load.IsCurrent(producerTicket) && CanUseCurrentPublication() &&
                    ReferenceEquals(_ramPublicationLifetime, operationLifetime);
                string recordSha = await HardwareSourceExportDialog.SaveRamWithRecoveryAsync(
                    () => CSharpHlsProducerHost.SaveRecoverableRamVariantAsync(destination, run, inputs.Request,
                        inputs.Checkpoint.Sha256, token, retainBir: inputs.Checkpoint, retainInBridge: saved.BridgePin is not null),
                    CurrentSave, token);
                token.ThrowIfCancellationRequested();
                if (CurrentSave()) await OpenAsync(
                    new(Path.Combine(destination, "variant.cw-ram"), OpenHwir: true, ExpectedRamRecordSha256: recordSha),
                    token, retainedRamVariants: comparison, producer: producerTicket);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                if (_gates.Load.IsCurrent(producerTicket) && CanUseCurrentPublication() && ReferenceEquals(_ramPublicationLifetime, operationLifetime))
                    setMessage("RAM resume cancelled.");
            }
            catch (Exception error) when (error is ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)
            {
                _rootOperations.ReportCleanupUnconfirmed();
                if (!_closing) setMessage("RAM resume cleanup unconfirmed · host inspection required.");
            }
            catch (CSharpHlsBackendException error)
            {
                await ReportPartialAsync(error.Message, error.RetainedStages);
            }
            catch (SavedRamVariants.RevalidationFailure error)
            {
                ReportRamRevalidationFailure(error, token);
            }
            catch (StudioRunPolicyRouteRefusedException error)
            {
                if (!token.IsCancellationRequested && _gates.Load.Owns(producerTicket) &&
                    CanUseCurrentPublication() && ReferenceEquals(_ramPublicationLifetime, operationLifetime))
                    setMessage(error.Message);
            }
            catch (CSharpHlsHostException error)
            {
                if (!_gates.Load.Owns(producerTicket) || !CanUseCurrentPublication() ||
                    !ReferenceEquals(_ramPublicationLifetime, operationLifetime)) return;
                if (error.Kind == CSharpHlsHostFailure.CommitUnknown)
                {
                    string message = error.Message;
                    if (error.UnconfirmedApprovalNonce is { } nonce && publicationSession.HoldsAttempt(nonce))
                    {
                        message += " Original staging held for review.";
                        if (error.CurrentPointerState == CSharpHlsPublicationPointerState.Unavailable && !token.IsCancellationRequested)
                        {
                            CSharpHlsPublicationSession.Observation? observation;
                            try { observation = await publicationSession.ObserveOnceAsync(nonce, token); }
                            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                            catch (ToolCleanupUnconfirmedException)
                            {
                                _rootOperations.ReportCleanupUnconfirmed();
                                return;
                            }
                            if (!_gates.Load.IsCurrent(producerTicket) || !CanUseCurrentPublication() ||
                                !ReferenceEquals(_ramPublicationLifetime, operationLifetime) ||
                                !publicationSession.HoldsAttempt(nonce)) return;
                            if (observation is not null)
                            {
                                message += $" Pointer recheck: {observation.CurrentSha256 ?? observation.State.ToString()}.";
                                if (observation.AuthenticatedCommit is { } committed)
                                    message += $" Core committed response {committed.ResponseSha256} for manifest {committed.ManifestSha256}.";
                                if (observation.AuthenticatedCommit?.PublicationClaimAttemptId is { } claim)
                                    message += $" Authenticated claim {claim:N}.";
                                message += " No publication admitted.";
                            }
                        }
                    }
                    setMessage(message);
                    return;
                }
                if (token.IsCancellationRequested) return;
                if (error.PartialRamSearch is { } prefix)
                {
                    setMessage(RamArchitecturePresentation.DescribeInterruptedPrefix(prefix));
                    return;
                }
                if (error.WritebackScheduleRefusal is { } scheduleRefusal)
                {
                    string scheduleDetail = scheduleRefusal.Outcome switch
                    {
                        StudioRamWritebackScheduleOutcome.SearchExhausted =>
                            "Search exhausted · no schedule conclusion established",
                        StudioRamWritebackScheduleOutcome.FixedPlacementConflict =>
                            "Required fixed placement conflicts with the supported schedule",
                        StudioRamWritebackScheduleOutcome.ResourceBound =>
                            "Resource lower bound exceeds the requested II",
                        StudioRamWritebackScheduleOutcome.RecurrenceBound =>
                            "Recurrence lower bound exceeds the requested II",
                        StudioRamWritebackScheduleOutcome.TimingBound =>
                            "Supported placement did not satisfy timing constraints",
                        _ => "Schedule refused"
                    };
                    string recurrenceBound = scheduleRefusal.RecurrenceMinimumII is { } recurrenceMinimum
                        ? recurrenceMinimum.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : "no finite II";
                    string detail = $"RAM writeback schedule refused · {scheduleDetail} · " +
                        $"requested II {scheduleRefusal.InitiationInterval} enabled edges · resource minimum {scheduleRefusal.ResourceMinimumII} · " +
                        $"recurrence minimum {recurrenceBound} · publication NotRun · verification NotRun";
                    await ReportPartialAsync(detail, error.RetainedStages);
                    return;
                }
                string reason = error.PolicyRefusal is { } refusal
                    ? RunPolicyPresentation.RefusalDetails(refusal)
                    : error.Message;
                if (error.PartialRamWriteback is { Stage: "Hwir", IsPartialHwir: true } partial)
                {
                    if (requestedWritebackReplay?.MemoryMappingSha256 is { } mappingPin &&
                        partial.MemoryMappingSha256 != mappingPin)
                    {
                        await ReportPartialAsync("Partial writeback differs from the previously observed RAM mapping.", []);
                        return;
                    }
                    if (requestedWritebackReplay is { } replay && partial.Format == replay.Format &&
                        partial.CertificateSha256 == replay.Certificate && partial.HwirSha256 == replay.Hwir &&
                        !(_savedWritebackObservation is { } good && good.Record == replay.Record &&
                          good.Format == replay.Format && good.Certificate == replay.Certificate))
                        _savedWritebackRetry = replay with { MemoryMappingSha256 = partial.MemoryMappingSha256 };
                    string mapping = partial.MemoryMappingSha256 is { } digest ? $" · mapping {digest}" : "";
                    string diagnostic = partial.BackendDiagnostic is { } backendDetail ? $"\n{backendDetail}" : "";
                    await ReportPartialAsync($"RAM · RTL backend failed · Stage Hwir · certificate {partial.CertificateSha256}" +
                        $" · HWIR {partial.HwirSha256}{mapping} · publication NotRun · verification NotRun{diagnostic}", error.RetainedStages, partial);
                    return;
                }
                await ReportPartialAsync($"RAM · {reason} · retained stages {error.RetainedStages.Count} · publication not established",
                    error.RetainedStages);
            }
            catch (BridgeRetentionException error) when (error.Status == BridgeRetentionStatus.CommitUnknown ||
                error.UncertainAdvance is not null)
            {
                if (_gates.Load.Owns(producerTicket) && CanUseCurrentPublication() &&
                    ReferenceEquals(_ramPublicationLifetime, operationLifetime))
                    setMessage(HardwareSourceExportDialog.DescribeBridgeRetentionFailure(error));
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or InvalidOperationException or FormatException or KeyNotFoundException or
                System.Text.Json.JsonException or System.Runtime.InteropServices.COMException)
            {
                if (!token.IsCancellationRequested && CanUseCurrentPublication()) setMessage("RAM resume refused · " + error.Message);
            }
        }

        async Task OpenRamVariantAsync(StudioSavedRamVariant variant)
        {
            if (!CanUseCurrentPublication() || variant.RecordPath is not { } path ||
                workspace?.DesignCatalog is not { DefaultDesign: { } key } catalog || key == variant.Design.Key ||
                catalog.Find(key) is not { } current ||
                !CompiledDesignCatalog.CanCompareRam(current, variant.Design))
                return;
            StudioSavedRamVariant[] compatible = CurrentRamChoices().Where(entry => CompiledDesignCatalog.CanCompareRam(current, entry.Design)).ToArray();
            if (compatible.Contains(variant))
                await OpenAsync(new(path, ExpectedRamVariant: variant), retainedRamVariants: compatible);
        }

        async Task DiscoverScheduledVariantsAsync()
        {
            if (!CanUseCurrentPublication() || workspace is not { } current) return;
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("saved-scheduled-variants", exclusive: true);
            if (owned is null) return;
            setVariantDiscovery((current, [], "Checking saved publications…"));
            try
            {
                IReadOnlyList<string> indexed = await ScheduledPublicationReopenStore.ReadSavedPathsAsync(owned.Token);
                string[] paths = preferences.Recent.Concat(indexed).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(SavedScheduledVariants.MaximumPublicationPaths).ToArray();
                IReadOnlyList<StudioSavedScheduledVariant> entries = await SavedScheduledVariants.DiscoverAsync(
                    current, paths, _gateway.OpenAsync, owned.Token);
                if (!owned.Token.IsCancellationRequested && CanUseCurrentPublication())
                    setVariantDiscovery((current, entries, entries.Count > 1
                        ? $"{entries.Count} compatible variants" : "No other compatible saved variants found."));
            }
            catch (OperationCanceledException) when (owned.Token.IsCancellationRequested) { }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or System.Security.SecurityException)
            {
                if (CanUseCurrentPublication())
                    setVariantDiscovery((current, [], "Saved variant discovery failed · " + error.Message));
            }
        }

        async Task OpenScheduledVariantAsync(StudioSavedScheduledVariant variant)
        {
            if (!CanUseCurrentPublication() || variant.IsCurrent ||
                variantDiscovery is not { } discovery || !ReferenceEquals(discovery.Session, workspace) ||
                !discovery.Entries.Contains(variant))
                return;
            if (!await OpenAsync(new(variant.PublicationPath, ExpectedScheduledVariant: variant)) ||
                _closing || _acceptedWorkspace.IsStale || _acceptedWorkspace.Session is not { } accepted ||
                accepted.DesignCatalog?.Find(variant.Design.Key) is not { } selected)
                return;
            StudioSavedScheduledVariant[] entries = discovery.Entries.Select(entry => entry.Design.Key == selected.Key
                ? entry with { Design = selected, IsCurrent = true }
                : entry with { IsCurrent = false }).ToArray();
            setVariantDiscovery((accepted, entries, $"{entries.Length} compatible variants"));
        }

        // A cleanup callback failure cannot roll back accepted state or skip
        // independent cleanup actions. LIFE-01 owns cancellation internals.
        void TransitionCleanup(Action action)
        {
            try { action(); }
            catch (Exception)
            {
                _rootOperations.ReportCleanupUnconfirmed();
            }
        }

        // Invalidate only publication/tool-bound UI state; no process launch or admission.
        void InvalidatePublicationToolState()
        {
            _physicalContextEpoch++;
            TransitionCleanup(() => CancelPhysicalOperation(OperationCancelReason.ContextChanged));
            setPhysicalYosysResult(null);
            setPhysicalNextpnrResult(null);
            setPhysicalOpenRoadResult(null);
            setPhysicalPowerResult(null);
            setPhysicalOpenStaResult(null);
            // Independent lanes must each receive the retirement request even
            // if one cancellation callback throws. Inspection is machine-local.
            foreach (ToolOperationKind kind in new[] { ToolOperationKind.Graphviz, ToolOperationKind.GtkWavePreview,
                ToolOperationKind.VeribleLint, ToolOperationKind.Iverilog })
                TransitionCleanup(() => _toolOperations.Cancel(kind, OperationCancelReason.ContextChanged));
            PublishPhysicalOperation();
            PublishToolOperations();
        }

        void DisposeManifestWatcher()
        {
            _manifestWatchGeneration++;
            StudioProjectWatcher? old = _manifestWatcher;
            _manifestWatcher = null;
            _manifestWatchIdentity = null;
            old?.Dispose();
        }

        void RetireRamOperations()
        {
            using CancellationTokenSource retiredRam = _ramPublicationLifetime;
            _ramPublicationLifetime = new();
            CSharpHlsPublicationSession retiredSession = _corePublicationSession;
            _corePublicationSession = new();
            TransitionCleanup(retiredRam.Cancel);
            TransitionCleanup(retiredSession.Dispose);
        }

        // Called only after a real accepted replacement or newly unavailable
        // freshness, not while another candidate is being prepared.
        void RetirePublicationContext(bool replaced)
        {
            RetireRamOperations();
            TransitionCleanup(DisposeManifestWatcher);
            setManifestWatchEnabled(false);
            setManifestWatchNotice(replaced
                ? "Monitoring is off until you enable it for an accepted publication."
                : "Monitoring stopped; the accepted snapshot requires revalidation.");
            InvalidatePublicationToolState();
            TransitionCleanup(_gates.BindingChoice.Cancel);
            setBindingChoiceBusy(false);
            if (replaced)
            {
                TransitionCleanup(_gates.Template.Cancel);
                setImport(ImportTemplateUiState.Initial);
            }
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
                if (_closing || !outcome.MarkStale) return;
                // Router rechecked exact watcher/session/generation on the UI
                // thread. Never use the Render closure's previous identity.
                AcceptedWorkspaceState? marked = _acceptedWorkspace.TryMarkStale(_acceptedWorkspace.Identity);
                if (marked is null) return;
                PublishAccepted(marked);
                // Conservatively supersede pending admission: a solution may
                // resolve to this same changed publication. No automatic reload.
                TransitionCleanup(_gates.Load.Cancel);
                _suspendSelection = false;
                setBusy(false);
                RetirePublicationContext(replaced: false);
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
            if (workspace is null || !CanUseCurrentPublication()) return;

            try
            {
                ManifestWatchIdentity identity = new(workspace,
                    workspace.Project.ProjectId, docs.Revision, workspace.ProjectPath);
                List<string> watchedRamFiles = new List<string>();
                if (workspace.DesignCatalog is { DefaultDesign: { } ramKey } ramCatalog &&
                    ramCatalog.Find(ramKey) is { RamRecordSha256: not null, RamArchitecture: not null } ramDesign)
                {
                    string package = Path.GetDirectoryName(Path.GetDirectoryName(identity.ManifestPath)!)!;
                    watchedRamFiles.Add(Path.Combine(package, "variant.cw-ram"));
                    watchedRamFiles.Add(Path.Combine(package, "request.json"));
                    if (ramDesign.RankedReportSha256 is not null)
                        watchedRamFiles.Add(Path.Combine(package, "ranked-report.json"));
                    foreach (string checkpoint in ramDesign.RamValidatedLocalCheckpointSha256s)
                        watchedRamFiles.Add(Path.Combine(package, checkpoint + ".cw-stage"));
                }
                StudioProjectWatcher watcher = new(identity.ManifestPath, watchedRamFiles);
                long generation = ++_manifestWatchGeneration;
                watcher.ArtifactsChanged += (_, _) => ReportManifestWatchSignal(identity, generation, fault: false);
                watcher.Faulted += (_, _) => ReportManifestWatchSignal(identity, generation, fault: true);
                _manifestWatchIdentity = identity;
                _manifestWatcher = watcher;
                setManifestWatchEnabled(true);
                setManifestWatchNotice(watchedRamFiles.Count == 0
                    ? "Watching studio.project.json. A change marks the accepted capture stale."
                    : $"Watching studio.project.json and {watchedRamFiles.Count} accepted RAM package files. A change marks the capture stale.");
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
            if (view != WorkbenchView.Settings) _gates.SetupPath.Cancel();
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

        void RenderPreferenceOwner()
        {
            if (preferences.CSharpHlsRequestedMode != _settings.Current.CSharpHlsRequestedMode)
                RetireRamOperations();
            if (!ReferenceEquals(wizardDraft, _settings.Draft)) ResetReadiness();
            setPreferences(_settings.Current);
            setWizardDraft(_settings.Draft);
        }
        void DiscardSettingsDraft()
        {
            ResetReadiness();
            _settings.Discard();
            setWizardDraft(_settings.Draft);
        }
        bool SettingsCurrent() => DocumentsCurrent() &&
            ReferenceEquals(docs, _acceptedWorkspace.Documents) &&
            docs.Active == WorkbenchView.Settings && docs.ActiveArtifact is null &&
            wizardDraft is not null && ReferenceEquals(wizardDraft, _settings.Draft);

        void BeginSettings()
        {
            if (!DocumentsCurrent() || !ReferenceEquals(docs, _acceptedWorkspace.Documents) ||
                _settings.IsWriting) return;
            _gates.SetupPath.Cancel();
            _gates.SetupInspection.Cancel();
            if (_settings.Begin(docs.Tabs.Contains(WorkbenchView.Settings)))
            {
                ResetReadiness();
                setWizardDraft(_settings.Draft);
                setInspection(PassiveSetupInspection.NotRun);
                setWizardStep(0);
                setSetupMessage("");
            }
            Open(WorkbenchView.Settings);
        }
        void ChangeDraft(UiUserPreferences next)
        {
            if (!SettingsCurrent() || _settings.IsWriting) return;
            _gates.SetupInspection.Cancel();
            _gates.SetupPath.Cancel();
            ResetReadiness();
            setInspection(PassiveSetupInspection.NotRun);
            if (_settings.TryChange(wizardDraft!, next))
                setWizardDraft(_settings.Draft);
        }
        void ExitSettings(bool finish, bool closeAfterSave = true)
        {
            if (!SettingsCurrent() || _settings.IsWriting) return;
            _gates.SetupInspection.Cancel();
            _gates.SetupPath.Cancel();
            if (finish)
            {
                UiUserPreferences current = _settings.Current;
                SettingsCommitCompletion? completion = _settings.Commit(wizardDraft!, SettingsCurrent,
                    closeAfterSave, out string reason);
                if (completion is null)
                {
                    setSetupMessage("Settings not saved: " + reason + ". Previous preferences retained.");
                    return;
                }
                RenderPreferenceOwner();
                setInspection(PassiveSetupInspection.NotRun);
                setSetupMessage("Local preferences saved. Approval remains unchanged.");
                if (!string.Equals(completion.Baseline.ProfilePath, current.ProfilePath,
                    StringComparison.Ordinal))
                    _ = LoadToolsAsync(completion.Baseline.ProfilePath);
                if (!completion.CloseSettings) return;
            }
            DiscardSettingsDraft();
            CommitDocuments(docs.Close(WorkbenchView.Settings));
        }
        async Task PickSetupPathAsync(string kind)
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("PickSetupPathAsync", exclusive: true);
            if (owned is null) return;
            UiUserPreferences? expected = wizardDraft;
            if (expected is null || !DocumentsCurrent() || !_setupPathViewActive) return;
            OperationTicket ticket;
            try { ticket = _gates.SetupPath.Begin(); }
            catch (ObjectDisposedException) { return; }

            bool OwnsSelection() => _gates.SetupPath.IsCurrent(ticket) &&
                DocumentsCurrent() && _setupPathViewActive;
            bool OwnsManifest() => OwnsSelection() && ReferenceEquals(expected, _settings.Draft);
            try
            {
                string? chosen = kind switch
                {
                    "profile" => await ProjectPicker.PickNamedJsonAsync("external-tools.local.json"),
                    "report" => await ProjectPicker.PickNamedJsonAsync("installation-report.json"),
                    "root" => await ProjectPicker.PickInstallationRootAsync(),
                    "qualification-manifest" => await ProjectPicker.PickLocalInspectionFileAsync(".json"),
                    "qualification-certificate" => await ProjectPicker.PickLocalInspectionFileAsync(".cer"),
                    _ => null
                };
                if (kind is "qualification-manifest" or "qualification-certificate")
                {
                    if (chosen is null || !OwnsManifest()) return;
                    using var inspectionLifetime = CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, owned.Token);
                    inspectionLifetime.CancelAfter(TimeSpan.FromSeconds(5));
                    CancellationToken inspectionToken = inspectionLifetime.Token;
                    string status;
                    var setInspection = kind == "qualification-manifest" ? setManifestInspection : setCertificateInspection;
                    try
                    {
                        if (kind == "qualification-manifest")
                        {
                            string digest = await Task.Run(() => QualificationManifestInspection.ReadDigestAsync(
                                chosen, inspectionToken), inspectionToken).WaitAsync(inspectionToken);
                            status = UiStrings.Label("JSON checked · deployment approval NotChecked",
                                "JSON проверен · утверждение развёртывания не проверено", expected.Language) + " · SHA-256 " + digest;
                        }
                        else
                        {
                            var certificate = await Task.Run(() => QualificationManifestInspection.ReadCertificateAsync(
                                chosen, inspectionToken), inspectionToken).WaitAsync(inspectionToken);
                            DateTime inspectedUtc = DateTime.UtcNow;
                            string validity = inspectedUtc < certificate.NotBeforeUtc
                                ? UiStrings.Label("Not yet valid", "Срок действия ещё не начался", expected.Language)
                                : inspectedUtc > certificate.NotAfterUtc
                                    ? UiStrings.Label("Expired", "Срок действия истёк", expected.Language)
                                    : UiStrings.Label("Within declared validity period", "В пределах указанного срока действия", expected.Language);
                            status = UiStrings.Label("Public certificate · chain and revocation NotChecked",
                                "Открытый сертификат · цепочка и отзыв не проверены", expected.Language) +
                                $" · SHA-256 {certificate.Sha256}\n" +
                                $"{validity} · {inspectedUtc:u}\n" +
                                $"NotBefore {certificate.NotBeforeUtc:u} · NotAfter {certificate.NotAfterUtc:u}\n" +
                                $"CA={certificate.IsCa} · clientAuth EKU={certificate.ClientAuth} · serverAuth EKU={certificate.ServerAuth}";
                        }
                        inspectionToken.ThrowIfCancellationRequested();
                    }
                    catch (OperationCanceledException) when (inspectionToken.IsCancellationRequested)
                    {
                        status = UiStrings.Label("File inspection timed out or was cancelled.",
                            "Проверка файла отменена или истекло время ожидания.", expected.Language);
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                        System.Text.Json.JsonException or System.Security.Cryptography.CryptographicException or
                        InvalidOperationException or ArgumentException or NotSupportedException)
                    {
                        status = UiStrings.Label("File inspection refused", "Файл отклонён", expected.Language)
                            + " · " + ex.GetType().Name;
                    }
                    if (OwnsManifest()) setInspection((expected, docs.Revision, status));
                    return;
                }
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
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("InspectSetupAsync");
            if (owned is null) return;
            if (wizardDraft is not { } selected || !DocumentsCurrent() || !_setupPathViewActive)
                return;
            OperationTicket ticket;
            try { ticket = _gates.SetupInspection.Begin(); }
            catch (ObjectDisposedException) { return; }
            setInspection(PassiveSetupInspection.NotRun with { Status = "Inspecting local profile · no launch…" });
            try
            {
                PassiveSetupInspection result = await PassiveSetupInspector.InspectAsync(selected, ticket.Token);
                if (_gates.SetupInspection.IsCurrent(ticket) &&
                    DocumentsCurrent() && _setupPathViewActive)
                    setInspection(result);
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested || owned.Token.IsCancellationRequested) { }
        }

        async Task CheckQualificationReadinessAsync(QualificationRunProfile profile)
        {
            if (!SettingsCurrent() || _settings.IsWriting || wizardDraft is not { } draft ||
                draft.UnsupportedPreferenceVersion) return;
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("qualification-readiness");
            if (owned is null) return;
            OperationTicket ticket;
            try { ticket = _gates.SetupReadiness.Begin(); }
            catch (ObjectDisposedException) { return; }

            using CancellationTokenSource operation =
                CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, owned.Token);
            CancellationToken checkToken = operation.Token;
            bool OwnsCheck() => _gates.SetupReadiness.Owns(ticket) && SettingsCurrent() &&
                ReferenceEquals(draft, _settings.Draft) && !owned.Token.IsCancellationRequested;
            string T(string en, string ru) => UiStrings.Label(en, ru, draft.Language);
            void ShowStatus(string status, IReadOnlyList<QualificationReadinessCheck> checks, bool pending = false) =>
                setReadiness(new(draft, docs.Revision, profile, DateTimeOffset.UtcNow, status, checks, pending));

            ShowStatus(T("Checking readiness…", "Проверка готовности…"), [], pending: true);
            try
            {
                TimeSpan budget = TimeSpan.FromSeconds(5);
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                IReadOnlyList<QualificationReadinessCheck> checks = await Task.Run(
                    () => QualificationReadiness.Inspect(draft, profile, checkToken), checkToken)
                    .WaitAsync(budget, checkToken);
                if (!OwnsCheck()) return;
                if (ticket.Token.IsCancellationRequested)
                    ShowStatus(T("Readiness check cancelled.", "Проверка готовности отменена."), []);
                else if (elapsed.Elapsed >= budget)
                    ShowStatus(T("Readiness check timed out.", "Истекло время проверки готовности."), []);
                else
                    ShowStatus(T("Launch readiness unavailable.", "Готовность к запуску не подтверждена."), checks);
            }
            catch (TimeoutException)
            {
                if (OwnsCheck())
                    ShowStatus(ticket.Token.IsCancellationRequested
                        ? T("Readiness check cancelled.", "Проверка готовности отменена.")
                        : T("Readiness check timed out.", "Истекло время проверки готовности."), []);
                operation.Cancel();
            }
            catch (OperationCanceledException) when (checkToken.IsCancellationRequested)
            {
                if (OwnsCheck())
                    ShowStatus(T("Readiness check cancelled.", "Проверка готовности отменена."), []);
            }
        }
        async Task OpenSetupInstructionsAsync()
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("OpenSetupInstructionsAsync");
            if (owned is null) return;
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
            if (view != WorkbenchView.Settings) _gates.SetupPath.Cancel();
            CommitDocuments(docs.Activate(view));
        }
        void CloseDocument(WorkbenchView view)
        {
            if (!DocumentsCurrent()) return;
            if (view == WorkbenchView.Settings)
            {
                if (_settings.IsWriting || !ReferenceEquals(docs, _acceptedWorkspace.Documents) ||
                    !ReferenceEquals(wizardDraft, _settings.Draft)) return;
                _gates.SetupInspection.Cancel();
                _gates.SetupPath.Cancel();
                DiscardSettingsDraft();
            }
            if (view == WorkbenchView.ImportTemplate)
            {
                _gates.Template.Cancel();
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
            CanUseCurrentPublication() && workspace is not null &&
            (key is null || key.IsAdmitted(workspace, docs.Revision));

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
                ? RtlTextProjection.Create(rtl.Text).Lines.Count : 0;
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
            if (CanUseCurrentPublication() &&
                workspace is not null && workspace.Graph.Nodes.Count(n => n.Id == id) == 1)
                setSelectedNode(id);
        }

        bool CanExactDefinition() =>
            CanUseCurrentPublication() &&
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
            if (CanUseCurrentPublication() && !bindingChoiceBusy &&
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
            if (workspace is null || !CanUseCurrentPublication()) return;
            _gates.BindingChoice.Cancel();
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
            _gates.BindingChoice.Cancel();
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
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("SelectBindingArtifactsAsync");
            if (owned is null) return;
            if (!CanUseCurrentPublication() || bindingChoiceBusy ||
                !ReferenceEquals(workspace, expectedSession) ||
                !ReferenceEquals(_acceptedWorkspace.Identity.Session, expectedSession) ||
                docs.Revision != expectedRevision ||
                _acceptedWorkspace.Identity.Revision != expectedRevision)
                return;
            OperationTicket ticket;
            try { ticket = _gates.BindingChoice.Begin(); }
            catch (ObjectDisposedException) { return; }
            setBindingChoiceBusy(true);
            setSelectedBinding(null);
            SetBindings(null);
            setMessage("S02: inspecting explicitly selected accepted artifact bytes…");
            try
            {
                BindingMatrixSnapshot projection = await _bindingReader.ReadSelectedAsync(
                    expectedSession, manifestId, lockId, ticket.Token);
                if (!_gates.BindingChoice.IsCurrent(ticket) ||
                    !ReferenceEquals(workspace, expectedSession) ||
                    !ReferenceEquals(_acceptedWorkspace.Identity.Session, expectedSession) ||
                    docs.Revision != expectedRevision ||
                    _acceptedWorkspace.Identity.Revision != expectedRevision || _acceptedWorkspace.IsStale || _closing)
                    return;
                SetBindings(projection);
                setMessage("S02 explicit artifact selection · " + projection.Availability +
                    " · independent qualification NOT RUN");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_gates.BindingChoice.IsCurrent(ticket) &&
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
                if (_gates.BindingChoice.IsCurrent(ticket))
                    setBindingChoiceBusy(false);
            }
        }


        // The import wizard owns only local, explicit authoring state. It is
        // independent of the accepted publication and has its own cancel gate.
        void StartImportTemplate()
        {
            if (!DocumentsCurrent() || _rootOperations.IsActive("template") || _rootOperations.CleanupUnconfirmed) return;
            _gates.Template.Cancel();
            setImport(ImportTemplateUiState.Initial);
            Open(WorkbenchView.ImportTemplate);
        }

        void CancelImportTemplate()
        {
            _gates.Template.Cancel();
            setImport(ImportTemplateUiState.Initial);
            CloseDocument(WorkbenchView.ImportTemplate);
        }

        void SaveImportTemplate(ImportTemplateUiState next)
        {
            if (!_rootOperations.IsActive("template") && DocumentsCurrent() && docs.Active == WorkbenchView.ImportTemplate &&
                !import.Busy && next.Step != ImportTemplateStep.Result)
                setImport(next);
        }

        async Task ShowHardwareImportAsync()
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("hardware-import", exclusive: true);
            if (owned is null || !DocumentsCurrent() || _rootOperations.CleanupUnconfirmed) return;
            if (_suspendSelection || _gates.BeginAdmission() is not { } producerTicket) return;
            using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(owned.Token, producerTicket.Token);
            _hardwareImportLifetime = lifetime;
            // Keep-snapshot mode can deliver several explicitly approved runs
            // from one dialog. Advance only after this owner committed a run.
            AcceptedWorkspaceIdentity<StudioWorkspaceSession> dialogIdentity = _acceptedWorkspace.Identity;
            async Task<bool> DeliverAsync(WorkspaceLoadRequest request, CancellationToken token,
                Func<CancellationToken, Task>? retain = null)
            {
                if (_suspendSelection || lifetime.IsCancellationRequested ||
                    !ReferenceEquals(_hardwareImportLifetime, lifetime)) return false;
                CSharpHlsProducerHost.ObservedPin? deliveredPin = null;
                async Task RetainForDeliveryAsync(CancellationToken ct)
                {
                    await retain!(ct);
                    deliveredPin = CSharpHlsProducerHost.LastConfirmedPin;
                }
                bool accepted = await OpenAsync(request, token, producer: producerTicket,
                    retain: retain is null ? null : RetainForDeliveryAsync, dialogOwner: dialogIdentity);
                if (accepted && _gates.Load.IsCurrent(producerTicket))
                {
                    dialogIdentity = _acceptedWorkspace.Identity;
                    if (deliveredPin is { } pin && dialogIdentity.Session is { ProjectManifestSha256: { } manifest } delivered)
                        _acceptedBridgeRevision = (delivered.Project, manifest, pin);
                }
                return accepted;
            }
            void ObserveRejectedDelivery(CSharpHlsProducerHost.ObservedPin observed)
            {
                if (_closing || !_gates.Load.Owns(producerTicket) || !ReferenceEquals(_hardwareImportLifetime, lifetime) ||
                    !dialogIdentity.Matches(_acceptedWorkspace.Identity.Session, _acceptedWorkspace.Identity.Revision) ||
                    _acceptedBridgeRevision is not { } bridge || dialogIdentity.Session is not { } session ||
                    !ReferenceEquals(session.Project, bridge.Project) || session.ProjectManifestSha256 != bridge.Manifest ||
                    bridge.Pin.ProjectId != observed.ProjectId ||
                    CSharpHlsProducerHost.ObservedPin.SameRevision(bridge.Pin, observed)) return;
                if (_acceptedWorkspace.TryMarkStale(dialogIdentity) is { } stale && !ReferenceEquals(stale, _acceptedWorkspace))
                {
                    PublishAccepted(stale);
                    RetirePublicationContext(replaced: false);
                    setMessage("HardwareBridge revision changed · previous workspace retained · reopen required.");
                }
            }
            void RecordPublicationHistory(Action write)
            {
                try { write(); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or NotSupportedException)
                {
                    if (!_closing && _gates.Load.IsCurrent(producerTicket))
                        setMessage("Publication accepted · persistent attempt history unavailable.");
                }
            }
            try
            {
                var importWindow = ImportOwner();
                var dispatcher = importWindow.DispatcherQueue;
                Func<string, StudioCSharpHlsValidationMode, string, CancellationToken, Task>? runLocalHost = null;
                if (StartupOptions.LocalHost is { } localHost)
                {
                    runLocalHost = async (path, mode, profile, importToken) =>
                    {
                        bool delivered = false;
                        await Task.Run(() => localHost(path, mode, profile,
                            async (session, publication, acceptForCommit, deliveryToken) =>
                            {
                                using var delivery = CancellationTokenSource.CreateLinkedTokenSource(importToken, deliveryToken);
                                await HardwareSourceExportDialog.DispatchAsync(dispatcher, delivery.Token, async () =>
                                {
                                    if (delivered || publication.Requested.Mode != mode || publication.Requested.Profile != profile)
                                        throw new InvalidDataException("The delivered Local publication differs from the original import.");
                                    delivered = await DeliverAsync(new(session.ProjectPath, OpenHwir: true,
                                        TrustedLocal: new(session, publication, acceptForCommit)), delivery.Token);
                                    if (!delivered)
                                        throw new InvalidDataException("The original UI ticket refused the Local publication.");
                                    return true;
                                }, preserveCompletedResult: true);
                            }, importToken), importToken);
                        if (!delivered)
                            throw new InvalidDataException("The Local Host returned without an accepted workspace.");
                    };
                }
                await HardwareSourceExportDialog.ShowAsync(importWindow,
                    () => _acceptedWorkspace.Identity.Session?.ProjectPath,
                    (path, token) => DeliverAsync(new(path, OpenSources: true), token),
                    (path, recordSha, token) => DeliverAsync(new(path, OpenHwir: true, ExpectedRamRecordSha256: recordSha), token),
                    async (scalar, retain, token) =>
                    {
                        long originalRevision = dialogIdentity.Revision;
                        bool accepted = await DeliverAsync(new(scalar.Session.ProjectPath, OpenSources: true,
                            PreparedScalar: scalar), token, retain);
                        if (accepted && dialogIdentity.Session is { } historyWorkspace)
                            RecordPublicationHistory(() => PolicyAttemptHistory.RecordScalarPublication(
                                historyWorkspace, scalar, originalRevision));
                        return accepted;
                    },
                    RepositorySamplePath is null ? null : Path.GetDirectoryName(RepositorySamplePath),
                    lifetime.Token, () =>
                    {
                        _rootOperations.ReportCleanupUnconfirmed();
                        if (!_closing) setMessage("Import cleanup unconfirmed · host inspection required.");
                    }, producerTicket, dialogIdentity.Revision,
                    () => _gates.Load.IsCurrent(producerTicket) &&
                        dialogIdentity.Matches(_acceptedWorkspace.Identity.Session, _acceptedWorkspace.Identity.Revision),
                    RunPolicyPresentation.ToCoordinatorMode(preferences.CSharpHlsRequestedMode), preferences.Language,
                    async (path, scheduled, commit, retain, token) =>
                    {
                        long originalRevision = dialogIdentity.Revision;
                        bool accepted = await DeliverAsync(new(path, OpenSources: true, Scheduled: scheduled), token, retain);
                        if (accepted && commit is not null && dialogIdentity.Session is { } historyWorkspace)
                            RecordPublicationHistory(() => PolicyAttemptHistory.RecordScheduledPublication(
                                historyWorkspace, commit, originalRevision));
                        return accepted;
                    },
                    async (path, packed, commit, retain, token) =>
                    {
                        long originalRevision = dialogIdentity.Revision;
                        bool accepted = await DeliverAsync(new(path, OpenSources: true, Packed: packed), token, retain);
                        if (accepted && commit is not null && dialogIdentity.Session is { } historyWorkspace)
                            RecordPublicationHistory(() => PolicyAttemptHistory.RecordPackedPublication(
                                historyWorkspace, packed, commit, originalRevision));
                        return accepted;
                    },
                    observeRejectedDelivery: ObserveRejectedDelivery,
                    requestedProfile: preferences.QualificationTrust.DefaultProfile,
                    observePolicyRefusal: refusal =>
                    {
                        if (!_closing && !lifetime.IsCancellationRequested &&
                            refusal.Ticket == producerTicket && _gates.Load.IsCurrent(producerTicket) &&
                            refusal.ProjectRevision == dialogIdentity.Revision &&
                            dialogIdentity.Matches(_acceptedWorkspace.Identity.Session, _acceptedWorkspace.Identity.Revision))
                        {
                            if (dialogIdentity.Session is { } historyWorkspace)
                            {
                                try { PolicyAttemptHistory.RecordRefusal(historyWorkspace, refusal); }
                                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                    System.Security.SecurityException or ArgumentException or NotSupportedException)
                                {
                                    setMessage("Run policy refusal recorded for this session · persistent history unavailable.");
                                }
                            }
                            setPolicyRefusal((dialogIdentity.Session, refusal));
                        }
                    },
                    observeBackendFailure: failure =>
                    {
                        if (!_closing && !lifetime.IsCancellationRequested && _gates.Load.IsCurrent(producerTicket) &&
                            dialogIdentity.Matches(_acceptedWorkspace.Identity.Session, _acceptedWorkspace.Identity.Revision) &&
                            dialogIdentity.Session is { } historyWorkspace)
                        {
                            try
                            {
                                PolicyAttemptHistory.RecordBackendFailure(historyWorkspace, failure, dialogIdentity.Revision);
                                setBackendHistoryChange((historyWorkspace, new object()));
                            }
                            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                System.Security.SecurityException or ArgumentException or NotSupportedException)
                            { setMessage("Backend failed · persistent attempt history unavailable."); }
                        }
                    }, runLocalHost: runLocalHost);
            }
            catch (Exception ex) when (ex is ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)
            {
                _rootOperations.ReportCleanupUnconfirmed();
                if (!_closing) setMessage("Import cleanup unconfirmed · host inspection required.");
            }
            finally
            {
                if (ReferenceEquals(_hardwareImportLifetime, lifetime)) _hardwareImportLifetime = null;
            }
        }

        Microsoft.UI.Xaml.Window ImportOwner() =>
            ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("Import picker requires the active UIv2 owner window.");

        async Task BrowseTemplateSourceAsync()
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("template", exclusive: true);
            if (owned is null || _rootOperations.CleanupUnconfirmed || !DocumentsCurrent()) return;
            if (docs.Active != WorkbenchView.ImportTemplate || import.Busy) return;
            OperationTicket ticket;
            try { ticket = _gates.Template.Begin(); }
            catch (ObjectDisposedException) { return; }
            setImport(import with { Busy = true, Notice = "Choosing local C# source…" });
            try
            {
                string? selected = await ImportTemplatePicker.PickSourceAsync(ImportOwner());
                if (!_gates.Template.IsCurrent(ticket)) return;
                if (selected is null)
                {
                    setImport(ImportTemplateUiState.Initial with { Notice = "Source picker canceled; no writes." });
                    return;
                }
                ImportTemplateScan scanned = await ImportTemplateWorkflow.AnalyzeAsync(
                    selected, ticket.Token);
                if (!_gates.Template.IsCurrent(ticket)) return;
                setImport(new ImportTemplateUiState(ImportTemplateStep.Types, Scan: scanned,
                    Notice: "Local syntax scan only; review all manual semantics."));
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_gates.Template.IsCurrent(ticket))
                    setImport(ImportTemplateUiState.Initial with {
                        Notice = "Source scan Blocked: " + ex.GetType().Name + " · " + ex.Message });
            }
        }

        async Task BrowseTemplateDestinationAsync()
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("template", exclusive: true);
            if (owned is null || _rootOperations.CleanupUnconfirmed || !DocumentsCurrent()) return;
            if (docs.Active != WorkbenchView.ImportTemplate || import.Busy ||
                !import.ManuallyReady || import.Scan is null ||
                import.Step is not (ImportTemplateStep.Preview or ImportTemplateStep.Destination))
                return;
            ImportTemplateScan scan = import.Scan;
            OperationTicket ticket;
            try { ticket = _gates.Template.Begin(); }
            catch (ObjectDisposedException) { return; }
            setImport(import with { Busy = true, Notice = "Choosing new-file-only folder…" });
            try
            {
                string? directory = await ImportTemplatePicker.PickDestinationAsync(ImportOwner());
                if (!_gates.Template.IsCurrent(ticket)) return;
                if (directory is null)
                {
                    setImport(import with { Busy = false, Notice = "Destination picker canceled; no writes." });
                    return;
                }
                ImportTemplatePlan plan = ImportTemplateWorkflow.Plan(scan,
                    directory, workspace?.ProjectPath);
                if (!_gates.Template.IsCurrent(ticket)) return;
                setImport(import with { Busy = false, Step = ImportTemplateStep.Destination,
                    Plan = plan, Notice = "Output path reserved for preview ONLY; no file created." });
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_gates.Template.IsCurrent(ticket))
                    setImport(import with { Busy = false, Plan = null, Step = ImportTemplateStep.Preview,
                        Notice = "Destination Blocked: " + ex.GetType().Name + " · " + ex.Message });
            }
        }

        async Task CreateTemplateAsync()
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("template", exclusive: true);
            if (owned is null || _rootOperations.CleanupUnconfirmed || !DocumentsCurrent()) return;
            if (docs.Active != WorkbenchView.ImportTemplate ||
                import.Busy || import.Step != ImportTemplateStep.Destination ||
                !import.ManuallyReady || import.Scan is null || import.Plan is null)
                return;
            OperationTicket ticket;
            try { ticket = _gates.Template.Begin(); }
            catch (ObjectDisposedException) { return; }
            StudioWorkspaceSession? expectedSession = workspace;
            long expectedRevision = docs.Revision;
            ImportTemplateScan scan = import.Scan;
            ImportTemplatePlan plan = import.Plan;
            setImport(import with { Busy = true, Notice = "Rechecking SHA and creating new file…" });
            try
            {
                ImportTemplateWriteResult result = await ImportTemplateWorkflow.CreateAsync(
                    scan, plan, expectedSession?.ProjectPath, ticket.Token);
                if (!_gates.Template.IsCurrent(ticket) ||
                    !ReferenceEquals(expectedSession, _acceptedWorkspace.Identity.Session) ||
                    docs.Revision != expectedRevision) return;
                setImport(import with { Busy = false, Step = ImportTemplateStep.Result,
                    Result = result, Notice = "Accepted hardware publication is unchanged." });
            }
            catch (ToolCleanupUnconfirmedException)
            {
                _rootOperations.ReportCleanupUnconfirmed();
                if (_gates.Template.IsCurrent(ticket))
                    setImport(import with { Busy = false, Step = ImportTemplateStep.Result,
                        Result = new ImportTemplateWriteResult("Blocked", "Template cleanup unconfirmed; inspect output path.") });
                if (!_closing) setMessage("Template cleanup unconfirmed · inspect explicit output path.");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_gates.Template.IsCurrent(ticket))
                    setImport(import with { Busy = false, Step = ImportTemplateStep.Result,
                        Result = new ImportTemplateWriteResult("Blocked",
                            ex.GetType().Name + ": " + ex.Message) });
            }
        }


        void PinComparisonPrimary()
        {
            if (workspace is null || !CanUseCurrentPublication()) return;
            _gates.Comparison.Cancel();
            setComparisonBusy(false);
            setComparePair(pair.PinPrimary(workspace, docs.Revision));
            setCompareInventory(null);
            setPreviewComparison(false);
            setComparisonStatus("Primary pinned from the current admitted session. Choose a secondary publication.");
        }

        WorkspaceLoadCoordinator CreateLoadCoordinator() => new(
            _gateway.OpenAsync, _gateway.OpenCSharpHlsAsync, _bindingReader.ReadAsync,
            readScheduledReopen: ScheduledPublicationReopenStore.ReadAsync,
            bindSavedRam: SavedRamVariants.BindAsync, bindPinnedRam: SavedRamVariants.BindPinnedAsync,
            bindPinnedRamWithoutRetainedComparison: SavedRamVariants.BindPinnedWithoutRetainedComparisonAsync,
            openPinnedPublication: _gateway.OpenPinnedAsync);

        async Task OpenComparisonAsync(string candidate)
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("OpenComparisonAsync");
            if (owned is null) return;
            if (pair.Primary is null || comparisonBusy || !DocumentsCurrent()) return;
            OperationTicket ticket;
            try { ticket = _gates.Comparison.Begin(); }
            catch (ObjectDisposedException) { return; }
            setComparisonBusy(true);
            setComparisonStatus("Independently validating secondary publication…");
            try
            {
                using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, owned.Token);
                CancellationToken token = lifetime.Token;
                WorkspaceLoadResult admitted = await CreateLoadCoordinator().PrepareAsync(new(candidate),
                    _acceptedWorkspace.Documents, [], token);
                if (!_gates.Comparison.IsCurrent(ticket) || !DocumentsCurrent() || token.IsCancellationRequested) return;
                if (admitted.Prepared is not { Session: { } secondary })
                {
                    setComparisonStatus("REFUSED secondary · previous admitted pair retained; freshness unknown. " +
                        (admitted.Error ?? "No accepted session."));
                    return;
                }
                long nextRevision = (pair.Secondary?.AcceptedRevision ?? 0) + 1;
                ComparisonPair candidatePair = pair.AcceptSecondary(secondary, nextRevision);
                ComparisonInventory next = await Task.Run(() => ComparisonProjection.Build(
                    new ComparisonScope(candidatePair.Primary!, candidatePair.Secondary!),
                    token), token);
                using PublicationCommitLease heldSecondary = await PublicationCommitLease.AcquireAsync(secondary, token);
                if (!_gates.Comparison.IsCurrent(ticket) || !DocumentsCurrent() || token.IsCancellationRequested) return;
                heldSecondary.Claim(secondary, token);
                setComparePair(candidatePair);
                setCompareInventory(next);
                setPreviewComparison(false);
                setComparisonStatus("Two separately admitted immutable sessions · structural inventory only · NOT VERIFIED.");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_gates.Comparison.IsCurrent(ticket))
                    setComparisonStatus("REFUSED secondary · previous pair retained · " + ex.GetType().Name);
            }
            finally
            {
                if (_gates.Comparison.IsCurrent(ticket))
                    setComparisonBusy(false);
            }
        }

        async Task BrowseComparisonAsync()
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("BrowseComparisonAsync", exclusive: true);
            if (owned is null) return;
            if (pair.Primary is null || comparisonBusy) return;
            try
            {
                string? chosen = await ProjectPicker.PickAsync();
                if (chosen is not null && !owned.Token.IsCancellationRequested && DocumentsCurrent()) await OpenComparisonAsync(chosen);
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
            _gates.Comparison.Cancel();
            setComparisonBusy(false);
            setComparisonStatus("Secondary load canceled · both previously admitted pins retained.");
        }

        void SwapComparison()
        {
            if (comparisonBusy || pair.Primary is null || pair.Secondary is null ||
                compareInventory is null) return;
            _gates.Comparison.Cancel();
            setComparePair(pair.Swap());
            setCompareInventory(compareInventory.Swap());
            setPreviewComparison(false);
            setComparisonStatus("Sides swapped · each session retains its own admission and revision.");
        }

        void ResetComparison()
        {
            _gates.Comparison.Cancel();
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

        async Task<bool> OpenAsync(WorkspaceLoadRequest request,
            CancellationToken externalCancellationToken = default,
            IReadOnlyList<StudioSavedRamVariant>? retainedRamVariants = null, OperationTicket? producer = null,
            Func<CancellationToken, Task>? retain = null,
            AcceptedWorkspaceIdentity<StudioWorkspaceSession>? dialogOwner = null)
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("OpenAsync");
            if (owned is null) return false;
            if (_closing || externalCancellationToken.IsCancellationRequested) return false;
            AcceptedWorkspaceIdentity<StudioWorkspaceSession> expectedIdentity = _acceptedWorkspace.Identity;
            if (dialogOwner is { } owner
                ? producer is null || !owner.Matches(expectedIdentity.Session, expectedIdentity.Revision)
                : !DocumentsCurrent()) return false;
            if (request.Kind == WorkspaceOpenKind.Reload &&
                (request.ReloadFrom is null || !ReferenceEquals(request.ReloadFrom, expectedIdentity.Session)))
                return false;
            if (_gates.BeginAdmission(producer) is not { } ticket) return false;
            using CancellationTokenSource loadCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, externalCancellationToken, owned.Token);
            CancellationToken loadToken = loadCancellation.Token;
            bool OwnsLoad() => !_closing && _gates.Load.Owns(ticket) &&
                _acceptedWorkspace.Identity.Matches(expectedIdentity.Session, expectedIdentity.Revision);

            // Only the owning UI thread classifies delivery. The coordinator never
            // reads the gate or publishes accepted state from a worker thread.
            bool ReportUnprepared(WorkspaceLoadResult outcome)
            {
                if (!OwnsLoad()) return false;
                AcceptedWorkspaceState before = _acceptedWorkspace;
                AcceptedWorkspaceState? retained = before.TryRetainAfterUnprepared(
                    expectedIdentity, _gates.Load, ticket, outcome);
                if (retained is null) return false;
                if (!ReferenceEquals(before, retained))
                {
                    PublishAccepted(retained);
                    RetirePublicationContext(replaced: false);
                }
                if (OwnsLoad())
                    setMessage(outcome.Status == WorkspaceLoadStatus.Cancelled
                        ? (retained.IsStale ? "Open cancelled; previous capture retained; revalidation required."
                            : "Open cancelled; current workspace retained.")
                        : "REFUSED: " + (outcome.Error ?? "Publication not accepted") +
                          (retained.IsStale ? " · previous capture retained; revalidation required."
                              : " · current workspace retained."));
                return false;
            }

            bool committed = false;
            StudioWorkspaceSession? observedPublication = null;
            try
            {
                _suspendSelection = true;
                setBusy(true);
                setMessage("Inspecting publication and validating artifact bytes…");
                // Retain A's watcher, tools, bindings, tabs and selections
                // during preparation. Pending state blocks new incompatible launches.
                WorkspaceLoadCoordinator coordinator = CreateLoadCoordinator();
                WorkspaceLoadResult outcome = await coordinator.PrepareAsync(request,
                    _acceptedWorkspace.Documents, sourceEditor?.LocalCSharpInputs ?? [], loadToken);
                observedPublication = outcome.ObservedPublication;
                outcome = outcome.AtDelivery(OwnsLoad(), loadToken);
                if (outcome.Status != WorkspaceLoadStatus.Prepared || outcome.Prepared is not { } prepared)
                    return ReportUnprepared(outcome);
                if ((request.ExpectedRamVariant is not null || request.ExpectedScheduledVariant is not null) && _acceptedWorkspace.IsStale)
                    return ReportUnprepared(WorkspaceLoadResult.Refused(
                        "The current publication changed. Reload it before switching variants."));

                StudioWorkspaceSession accepted = prepared.Session;
                PublicationCommitLease commitLease;
                try
                {
                    commitLease = await PublicationCommitLease.AcquireAsync(accepted, loadToken);
                }
                catch (OperationCanceledException) when (loadToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    return ReportUnprepared(WorkspaceLoadResult.Refused(
                        "Publication revalidation failed · " + ex.Message, accepted.ProjectPath, accepted)
                        .AtDelivery(OwnsLoad(), loadToken));
                }
                using PublicationCommitLease heldPublication = commitLease;
                // Keep cancellation cleanup armed through the last asynchronous handoff.
                if (!OwnsLoad() || loadToken.IsCancellationRequested)
                    return ReportUnprepared(outcome.AtDelivery(OwnsLoad(), loadToken));
                if ((request.ExpectedRamVariant is not null || request.ExpectedScheduledVariant is not null) &&
                    _acceptedWorkspace.IsStale)
                    return ReportUnprepared(WorkspaceLoadResult.Refused("Reload the current publication before switching variants."));
                BindingMatrixSnapshot projection = prepared.Bindings;
                DocumentWorkspace nextDocuments = prepared.CreateDocuments(_acceptedWorkspace.Documents);
                // Settings is a global document, not a retired publication tab.
                if (_settings.Draft is not null &&
                    _acceptedWorkspace.Documents.Tabs.Contains(WorkbenchView.Settings) &&
                    !nextDocuments.Tabs.Contains(WorkbenchView.Settings))
                {
                    WorkbenchView active = nextDocuments.Active;
                    nextDocuments = nextDocuments.Open(WorkbenchView.Settings).Activate(active);
                }
                SourceEditorUiState nextEditor = SourceEditorUiState.Initial(accepted.Project.ProjectId, nextDocuments.Revision)
                    with { LocalCSharpInputs = prepared.Solution?.CSharpInputs ?? [] };
                AcceptedWorkspaceState? nextAccepted = _acceptedWorkspace.TryAccept(
                    expectedIdentity, _gates.Load, ticket, loadToken, accepted, projection, nextDocuments,
                    localPublication: request.TrustedLocal?.Publication);
                if (nextAccepted is null)
                    return ReportUnprepared(WorkspaceLoadResult.Refused(
                        "Accepted workspace projection does not match the current operation.",
                        observedPublication: accepted).AtDelivery(OwnsLoad(), loadToken));

                if (retain is not null)
                {
                    AcceptedWorkspaceState beforeRetention = _acceptedWorkspace;
                    await retain(loadToken);
                    if (!OwnsLoad() || loadToken.IsCancellationRequested)
                        return ReportUnprepared(outcome.AtDelivery(OwnsLoad(), loadToken));
                    if (!ReferenceEquals(beforeRetention, _acceptedWorkspace))
                        return ReportUnprepared(WorkspaceLoadResult.Refused(
                            "Workspace changed during retention. Review the current HB pin before reopening.",
                            observedPublication: accepted));
                }
                if (!OwnsLoad() || !_gates.Load.IsCurrent(ticket) || loadToken.IsCancellationRequested)
                    return ReportUnprepared(outcome.AtDelivery(OwnsLoad(), loadToken));
                heldPublication.Claim(accepted, loadToken);
                if (request.TrustedLocal is { } trusted)
                {
                    if (expectedIdentity.Session is { } previous &&
                        previous.Project.ProjectId == accepted.Project.ProjectId &&
                        !string.Equals(previous.ProjectManifestSha256,
                            trusted.Publication.Binding.PredecessorManifestSha256, StringComparison.OrdinalIgnoreCase))
                        return ReportUnprepared(WorkspaceLoadResult.Refused(
                            "The trusted Local publication has a different predecessor. Reopen the current workspace first."));
                    if (!OwnsLoad() || !_gates.Load.IsCurrent(ticket) || loadToken.IsCancellationRequested)
                        return ReportUnprepared(outcome.AtDelivery(OwnsLoad(), loadToken));
                    trusted.ValidateCommit(accepted, loadToken);
                }
                if (request.TrustedLocal is null &&
                    (!OwnsLoad() || !_gates.Load.IsCurrent(ticket) || loadToken.IsCancellationRequested))
                    return ReportUnprepared(outcome.AtDelivery(OwnsLoad(), loadToken));
                // Commit before ancillary UI/preferences. A late cancellation or a
                // failure in presentation must not discard the accepted publication.
                try
                {
                    try { PublishAccepted(nextAccepted); }
                    finally { committed = ReferenceEquals(_acceptedWorkspace, nextAccepted); }
                    if (accepted.DesignCatalog is { DefaultDesign: { } ramKey } catalog &&
                        catalog.Find(ramKey) is { RamArchitecture: not null } ramDesign)
                    {
                        string package = Path.GetDirectoryName(Path.GetDirectoryName(accepted.ProjectPath)!)!;
                        _openedRamVariants.RemoveAll(item => item.Design.PhysicalVariant == ramDesign.PhysicalVariant);
                        _openedRamVariants.Insert(0, new(Path.Combine(package, "variant.cw-ram"), ramDesign));
                        if (_openedRamVariants.Count > 8) _openedRamVariants.RemoveAt(8);
                        if (retainedRamVariants is not null)
                        {
                            StudioSavedRamVariant[] entries = _openedRamVariants.Take(1).Concat(retainedRamVariants)
                                .Where(entry => CompiledDesignCatalog.CanCompareRam(ramDesign, entry.Design))
                                .DistinctBy(entry => entry.Design.PhysicalVariant).Take(SavedRamVariants.MaximumChoices).ToArray();
                            setRamDiscovery((accepted, entries, $"{entries.Length} compatible RAM variants.", false));
                        }
                    }
                    if (pinnedSource is not null &&
                        pinnedSource.Identity.ProjectId != accepted.Project.ProjectId)
                        pinSource(null);
                    setSourceEditor(nextEditor);
                    setPhysicalHint(null);
                    ClosePalette();
                    setSelectedNode(prepared.SelectedNode);
                    setDefinitionTarget(null);
                    setSelectedSource(null);
                    setSelectedBinding(null);
                }
                finally
                {
                    // Retirement is required even if a presentation setter fails.
                    RetirePublicationContext(replaced: true);
                }
                if (_closing || !_gates.Load.Owns(ticket)) return true;
                bool recentPersisted = _settings.RememberAccepted(accepted.ProjectPath,
                    () => !_closing && _gates.Load.Owns(ticket), out _);
                setPreferences(_settings.Current);
                _gates.SetupInspection.Cancel();
                _gates.SetupPath.Cancel();
                if (!_acceptedWorkspace.Documents.Tabs.Contains(WorkbenchView.Settings))
                    DiscardSettingsDraft();
                setMessage(accepted.SourceInventory?.IsLocalDraft == true
                    ? "Local C# draft loaded · compiler not run · dependencies incomplete · no HWIR"
                    : (request.Kind == WorkspaceOpenKind.Solution ? "Studio solution loaded · " : "") +
                    "Validated publication bytes · Structural only · NOT VERIFIED · S02 " +
                    projection.Availability + (recentPersisted ? "" : " · Recent not saved"));
                return true;
            }
            catch (OperationCanceledException) when (loadToken.IsCancellationRequested)
            {
                if (committed) return true;
                return ReportUnprepared(WorkspaceLoadResult.Cancelled(observedPublication)
                    .AtDelivery(OwnsLoad(), loadToken));
            }
            catch (Exception ex)
            {
                if (committed)
                {
                    if (!_closing && _gates.Load.Owns(ticket))
                    {
                        setMessage("Publication accepted · ancillary UI update failed: " + ex.GetType().Name);
                    }
                    return true;
                }
                return ReportUnprepared(WorkspaceLoadResult.Refused(ex.GetType().Name + " · " + ex.Message,
                    observedPublication: observedPublication).AtDelivery(OwnsLoad(), loadToken));
            }
            finally
            {
                if (!_closing && _gates.Load.Owns(ticket))
                {
                    _suspendSelection = false;
                    setBusy(false);
                }
            }
        }


        // Tool setup is machine-local and independent of an accepted hardware publication.
        // Reads are cancellable and cannot publish a superseded profile or inspected pin.
        void RenderToolCenter() => setToolCenterState(_toolCenter.State);

        async Task LoadToolsAsync(string? selectedProfile)
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("LoadToolsAsync");
            if (owned is null || _closing) return;
            InvalidatePublicationToolState();
            OperationTicket ticket;
            try { ticket = _gates.ToolSettings.Begin(); }
            catch (ObjectDisposedException) { return; }
            long epoch = _toolCenter.BeginRefresh(selectedProfile, ToolCenterVisible(_acceptedWorkspace.Documents));
            setBatchStatus(null);
            _toolOperations.Cancel(ToolOperationKind.InspectPin, OperationCancelReason.ContextChanged);
            PublishToolOperations();
            RenderToolCenter();
            try
            {
                // Tool Center keeps the large nextpnr Python-tree recapture out of
                // passive display startup. The only nextpnr action revalidates the
                // complete runtime immediately before its approved launch.
                ExternalToolStartupSettings settings =
                    await Task.Run(() => ExternalToolStartupSettingsLoader.LoadForToolCenterAsync(
                        AppContext.BaseDirectory, selectedProfile, ticket.Token), ticket.Token);
                if (_closing || !_gates.ToolSettings.IsCurrent(ticket)) return;
                // File.Exists conflates ACL/path failures with a missing file. An
                // inaccessible or malformed profile must be Blocked, not NotFound.
                bool existsOrRefused = true;
                try { _ = File.GetAttributes(settings.ProfilePath); }
                catch (FileNotFoundException) { existsOrRefused = false; }
                catch (DirectoryNotFoundException) { existsOrRefused = false; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or NotSupportedException) { }
                if (_toolCenter.TryCompleteRefresh(epoch, PassiveToolProfile.FromSettings(settings, existsOrRefused)))
                    RenderToolCenter();
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or ArgumentException or InvalidDataException or
                NotSupportedException or System.Text.Json.JsonException)
            {
                if (!_closing && _gates.ToolSettings.IsCurrent(ticket) &&
                    _toolCenter.TryCompleteRefresh(epoch, new ToolProfileSnapshot(null, ToolReadiness.Blocked,
                        "TOOL_SETTINGS_REFUSED_" + ex.GetType().Name, [],
                        "Read-only local setup failed; no tool was launched.")))
                    RenderToolCenter();
            }
            finally
            {
                if (!_closing && _gates.ToolSettings.IsCurrent(ticket) && _toolCenter.TryEndRefresh(epoch))
                    RenderToolCenter();
            }
        }

        void PublishPhysicalOperation() => setPhysicalOperation(_physicalLane.State);

        void CancelPhysicalOperation(OperationCancelReason reason, PhysicalOperationKind? kind = null)
        {
            if (_physicalLane.RequestCancel(reason, kind))
                PublishPhysicalOperation();
        }

        // All five physical experiments share one lane. Its exact ticket survives
        // cancellation until provider return and UI finalization; unlike a load gate,
        // cancellation does not make the resource available to the next request.
        async Task RunPhysicalOperationAsync<TResult>(PhysicalOperationKind kind, string artifactId, string top,
            Func<CancellationToken, Task<TResult>> run, Action<TResult?> setResult,
            Func<TResult, ToolRunStatus> status, Func<ToolRunStatus, string, TResult> makeResult,
            Action? onStart = null) where TResult : class
        {
            if (!_physicalLane.TryBegin(kind, artifactId, top, out OperationTicket ticket)) return;
            TResult? result = null;
            ToolRunStatus outcome = ToolRunStatus.ProcessFailed;
            try
            {
                PublishPhysicalOperation();
                setResult(null);
                onStart?.Invoke();
                if (_physicalLane.TryMarkRunning(ticket)) PublishPhysicalOperation();
                result = await Task.Run(() => run(ticket.Token), ticket.Token).ConfigureAwait(false);
                outcome = status(result);
                if (!Enum.IsDefined(outcome)) outcome = ToolRunStatus.ProcessFailed;
            }
            catch (Exception ex) when (ex is WslCleanupUnconfirmedException or ToolCleanupUnconfirmedException)
            {
                outcome = ToolRunStatus.CleanupUnconfirmed;
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested)
            {
                outcome = ToolRunStatus.Cancelled;
            }
            catch (Exception ex)
            {
                outcome = ToolRunStatus.ProcessFailed;
                result = makeResult(outcome, "Physical action failed (" + ex.GetType().Name + ").");
            }
            finally
            {
                // A failed dispatcher enqueue never releases the lane from a worker
                // thread. On unmount the owner cancels/disposes it, not the callback.
                TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                if (ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    try
                    {
                        if (!_physicalLane.TryBeginCleanup(ticket)) return;
                        PublishPhysicalOperation();
                        bool current = DocumentsCurrent() && !_acceptedWorkspace.IsStale &&
                            physicalContextEpoch == _physicalContextEpoch &&
                            _physicalLane.State.CancelReason != OperationCancelReason.ContextChanged;
                        if (!_physicalLane.TryComplete(ticket, outcome)) return;
                        PublishPhysicalOperation();
                        ToolRunStatus terminal = _physicalLane.State.Outcome!.Value;
                        if (terminal == ToolRunStatus.CleanupUnconfirmed)
                        {
                            const string notice = "Physical cleanup unconfirmed · further physical runs blocked in this Studio session; inspect host cleanup.";
                            setMessage(notice);
                            if (current) setResult(result is not null && status(result) == terminal
                                ? result : makeResult(terminal, notice));
                        }
                        else if (current)
                        {
                            setResult(terminal == ToolRunStatus.Cancelled
                                ? makeResult(terminal, "Physical experiment cancelled; provider task has returned.")
                                : result is not null && status(result) == terminal
                                    ? result : makeResult(terminal, "Physical action ended without a captured result."));
                        }
                    }
                    catch (Exception ex) { completion.TrySetException(ex); }
                    finally { completion.TrySetResult(); }
                }) == true)
                {
                    try { await completion.Task.ConfigureAwait(false); }
                    catch (Exception) { /* UI finalization failed; never retry or release on this worker. */ }
                }
            }
        }

        async Task RunPhysicalYosysAsync(string artifactId, string top, YosysWslAnalysisMode analysisMode)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(
                expectedWorkspace, stale);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x =>
                string.Equals(x.Artifact.Id, artifactId, StringComparison.Ordinal));
            if (!CanUseCurrentPublication() || physicalContextEpoch != _physicalContextEpoch || !_physicalLane.CanStart ||
                physicalOperation.RunId != _physicalLane.State.RunId) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || input is null || input.ArtifactId != artifactId || inspection is null ||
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

            await RunPhysicalOperationAsync<YosysWslStructuralResult>(PhysicalOperationKind.Yosys, artifactId, top, async token =>
            {
                string? projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath);
                if (projectDirectory is null) throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, token);
                if (!string.Equals(verified.Sha256, input.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot no longer matches the accepted candidate.");
                return await new YosysWslStructuralRun().RunAsync(
                    profile.YosysWslRuntime, artifactId, verified.Content, input.Sha256,
                    top, userApproved: true, cancellationToken: token, analysisMode: analysisMode);
            }, setPhysicalYosysResult, result => result.Status,
                (status, detail) => new(status, detail, AnalysisMode: analysisMode), () =>
            {
                setPhysicalNextpnrResult(null);
                setPhysicalOpenRoadResult(null);
            });
        }

        void CancelPhysicalYosys()
        {
            if (_physicalLane.State.RunId == physicalOperation.RunId)
                CancelPhysicalOperation(OperationCancelReason.User, PhysicalOperationKind.Yosys);
        }

        async Task RunPhysicalNextpnrAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            YosysWslStructuralResult? yosysResult = physicalYosysResult;
            PhysicalRtlExperimentInput? currentInput = PhysicalWorkspaceProjection.FindRtlExperimentInput(
                expectedWorkspace, stale);
            NextpnrWslRuntimeProfile? nextpnrProfile = expectedTools.CurrentSettings?.Profile?.NextpnrWslRuntime;
            YosysWslRuntimeProfile? sandboxProfile = expectedTools.CurrentSettings?.Profile?.YosysWslRuntime;
            if (!CanUseCurrentPublication() || physicalContextEpoch != _physicalContextEpoch || !_physicalLane.CanStart ||
                physicalOperation.RunId != _physicalLane.State.RunId) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || yosysResult is not { Status: ToolRunStatus.CompletedUnqualified,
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

            await RunPhysicalOperationAsync<NextpnrWslPhysicalResult>(PhysicalOperationKind.Nextpnr, artifactId, top, async token =>
            {
                byte[] netlist = System.Text.Encoding.UTF8.GetBytes(yosysResult.Json);
                return await new NextpnrWslPhysicalRun().RunAsync(
                    nextpnrProfile, sandboxProfile, artifactId, top, currentInput.Sha256,
                    netlist, yosysResult.JsonSha256, userApproved: true, cancellationToken: token);
            }, setPhysicalNextpnrResult, result => result.Status,
                (status, detail) => new(status, detail));
        }

        void CancelPhysicalNextpnr()
        {
            if (_physicalLane.State.RunId == physicalOperation.RunId)
                CancelPhysicalOperation(OperationCancelReason.User, PhysicalOperationKind.Nextpnr);
        }

        async Task RunPhysicalOpenRoadAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(
                expectedWorkspace, stale);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x =>
                string.Equals(x.Artifact.Id, artifactId, StringComparison.Ordinal));
            if (!CanUseCurrentPublication() || physicalContextEpoch != _physicalContextEpoch || !_physicalLane.CanStart ||
                physicalOperation.RunId != _physicalLane.State.RunId) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || input is null || input.ArtifactId != artifactId ||
                input.ProducerRootId is not null ||
                inspection is null || !string.Equals(input.Sha256, inspection.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                !PhysicalWorkspaceProjection.IsExperimentTop(top) || profile?.YosysWslRuntime is null ||
                profile.OpenRoadWslRuntime is null)
            {
                setPhysicalOpenRoadResult(new(ToolRunStatus.Blocked,
                    "Blocked: current exact RTL candidate, selected top, and matching pinned Yosys/OpenROAD runtimes and SKY130 collateral are required."));
                return;
            }

            await RunPhysicalOperationAsync<OpenRoadWslPhysicalResult>(PhysicalOperationKind.OpenRoad, artifactId, top, async token =>
            {
                string? projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath);
                if (projectDirectory is null) throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, token);
                if (!string.Equals(verified.Sha256, input.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot no longer matches the accepted candidate.");
                OpenRoadWslPhysicalRun openRoad = new OpenRoadWslPhysicalRun();
                if (expectedWorkspace.DesignCatalog is { DefaultDesign: { } key } catalog &&
                    catalog.Find(key) is { RamPhysicalPins: { } physical, PinnedRamComparison: { } comparison } design &&
                    design.Rtl is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } rtl &&
                    rtl.ArtifactId == artifactId && design.ModuleName == top)
                {
                    StudioRamTargetSubject subject = StudioRamTargetSubject.FromPinnedComparison(physical, comparison);
                    if (!string.Equals(rtl.RawSha256, subject.RtlSha256, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(verified.Sha256, subject.RtlSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Secure RTL snapshot differs from the pinned RAM target subject.");
                    StudioRamCandidateReviewPin? candidatePin = null;
                    if (design.RamRecordSha256 is not null)
                    {
                        string package = Path.GetDirectoryName(projectDirectory)
                            ?? throw new InvalidDataException("Saved RAM package directory is unavailable.");
                        CSharpHlsSavedRamVariant saved = await SavedRamVariants.RevalidateAsync(Path.Combine(package, "variant.cw-ram"), design, token);
                        if (saved.CandidateReviewPin is not null)
                        {
                            if (saved.PhysicalPins is not { } savedPhysical || saved.PinnedComparison is not { } savedComparison ||
                                StudioRamTargetSubject.FromPinnedComparison(savedPhysical, savedComparison) != subject)
                                throw new InvalidDataException("Revalidated RAM candidate differs from the accepted target subject.");
                        }
                        candidatePin = saved.CandidateReviewPin;
                    }
                    token.ThrowIfCancellationRequested();
                    return await openRoad.RunRamCandidateAsync(profile.YosysWslRuntime, profile.OpenRoadWslRuntime, artifactId, top,
                        verified.Content, input.Sha256, userApproved: true, ramCandidate: subject, cancellationToken: token,
                        candidatePin: candidatePin);
                }
                return await openRoad.RunAsync(profile.YosysWslRuntime, profile.OpenRoadWslRuntime, artifactId, top,
                    verified.Content, input.Sha256, userApproved: true, cancellationToken: token);
            }, setPhysicalOpenRoadResult, result => result.Status,
                (status, detail) => new(status, detail));
        }

        void CancelPhysicalOpenRoad()
        {
            if (_physicalLane.State.RunId == physicalOperation.RunId)
                CancelPhysicalOperation(OperationCancelReason.User, PhysicalOperationKind.OpenRoad);
        }

        async Task RunPhysicalPowerAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            OpenRoadPowerActivityProfile? activity = profile?.OpenRoadPowerActivity;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(expectedWorkspace, stale);
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x => x.Artifact.Id == artifactId);
            if (!CanUseCurrentPublication() || physicalContextEpoch != _physicalContextEpoch || !_physicalLane.CanStart ||
                physicalOperation.RunId != _physicalLane.State.RunId) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || input is null || input.ProducerRootId is not null || inspection is null || activity is null ||
                activity.ArtifactId != artifactId || input.ArtifactId != artifactId || activity.Top != top ||
                !string.Equals(input.Sha256, activity.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(input.Sha256, inspection.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                profile?.YosysWslRuntime is null || profile.OpenRoadWslRuntime is null)
            {
                setPhysicalPowerResult(new(ToolRunStatus.Blocked,
                    "Blocked: this activity experiment is pinned to the exact Core rtl-000/scalar_addw source and matching tools."));
                return;
            }
            await RunPhysicalOperationAsync<OpenRoadWslPhysicalResult>(PhysicalOperationKind.Power, artifactId, top, async token =>
            {
                string projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath) ??
                    throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, token);
                if (!string.Equals(verified.Sha256, activity.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot differs from the pinned Core activity source.");
                OpenRoadPowerActivitySnapshot snapshot = await OpenRoadPowerActivityReader.ReadVerifiedAsync(activity, token);
                return await new OpenRoadWslPhysicalRun()
                    .RunVerifiedPowerExperimentAsync(profile.YosysWslRuntime, profile.OpenRoadWslRuntime,
                        verified.Content, activity.SourceSha256, snapshot, userApproved: true, cancellationToken: token);
            }, setPhysicalPowerResult, result => result.Status,
                (status, detail) => new(status, detail));
        }

        void CancelPhysicalPower()
        {
            if (_physicalLane.State.RunId == physicalOperation.RunId)
                CancelPhysicalOperation(OperationCancelReason.User, PhysicalOperationKind.Power);
        }

        async Task RunPhysicalOpenStaAsync(string artifactId, string top)
        {
            StudioWorkspaceSession? expectedWorkspace = workspace;
            ToolProfileSnapshot expectedTools = tools;
            PhysicalRtlExperimentInput? input = PhysicalWorkspaceProjection.FindRtlExperimentInput(expectedWorkspace, stale);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            OpenStaSampleExperimentProfile? experiment = profile?.OpenStaSampleExperiment;
            StudioArtifactInspection? inspection = expectedWorkspace?.Artifacts.SingleOrDefault(x =>
                string.Equals(x.Artifact.Id, artifactId, StringComparison.Ordinal));
            if (!CanUseCurrentPublication() || physicalContextEpoch != _physicalContextEpoch || !_physicalLane.CanStart ||
                physicalOperation.RunId != _physicalLane.State.RunId) return;
            if (expectedWorkspace is null || stale || busy || toolsLoading || input is null || input.ProducerRootId is not null || inspection is null || experiment is null || profile?.OpenStaWslRuntime is null ||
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

            await RunPhysicalOperationAsync<OpenStaWslTimingResult>(PhysicalOperationKind.OpenSta, artifactId, top, async token =>
            {
                string? projectDirectory = Path.GetDirectoryName(expectedWorkspace.ProjectPath);
                if (projectDirectory is null) throw new InvalidDataException("Accepted workspace directory is unavailable.");
                StudioVerifiedArtifact verified = await new StudioSecureArtifactReader().ReadVerifiedAsync(
                    projectDirectory, inspection.Artifact, 1024 * 1024, token);
                if (!string.Equals(verified.Sha256, experiment.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                    verified.ByteLength != input.Size)
                    throw new InvalidDataException("Secure RTL snapshot no longer matches the pinned sample experiment.");
                return await new OpenStaWslTimingRun().RunAsync(
                    profile.OpenStaWslRuntime, profile.YosysWslRuntime, profile.OpenRoadWslRuntime, experiment, artifactId, top,
                    verified.Content, input.Sha256, userApproved: true, cancellationToken: token);
            }, setPhysicalOpenStaResult, result => result.Status,
                (status, detail) => new(status, detail));
        }

        void CancelPhysicalOpenSta()
        {
            if (_physicalLane.State.RunId == physicalOperation.RunId)
                CancelPhysicalOperation(OperationCancelReason.User, PhysicalOperationKind.OpenSta);
        }

        void PublishToolOperations() => setToolOperations(_toolOperations.Snapshot);

        bool DispatchToolCancellation(Action callback) =>
            ReactorApp.UIDispatcher?.TryEnqueue(() => callback()) == true;

        bool PublicationToolCurrent() => DocumentsCurrent() &&
            !_acceptedWorkspace.IsStale && physicalContextEpoch == _physicalContextEpoch &&
            toolProfileEpoch == _toolCenter.State.Epoch;

        bool InspectionCurrent() => !_closing && _toolCenter.Matches(toolProfileEpoch, tools);

        async Task<ToolOperationDelivery<TResult>> RunToolAsync<TResult>(
            ToolOperationKind kind, string subject, Func<CancellationToken, Task<TResult>> run,
            Func<TResult, ToolRunStatus> status, Func<bool> current, CancellationToken token = default,
            Func<TResult, bool>? handedOff = null) where TResult : class
        {
            if (!_toolOperations.MatchesRenderedRun(kind, toolOperations)) return new(ToolRunStatus.Blocked);
            ToolOperationDelivery<TResult> delivery = await _toolOperations.RunAsync(
                kind, subject, ct => Task.Run(() => run(ct), ct), status, current, PublishToolOperations,
                DispatchToolCancellation, token, handedOff);
            if (!_closing && delivery.Outcome == ToolRunStatus.CleanupUnconfirmed)
                setMessage("Tool cleanup unconfirmed · further runs in this tool lane are blocked for this Studio session.");
            // A viewer may already be running even when its old page was replaced.
            if (!_closing && delivery.HandedOff)
                setMessage("GTKWave handed off to provider-owned viewer job · viewer exit/cleanup not observed by Studio.");
            return delivery;
        }

        async Task InspectToolAsync(string id)
        {
            if (toolsLoading || !InspectionCurrent() || _toolCenter.HasActiveBatch ||
                !_toolOperations.CanStart(ToolOperationKind.InspectPin) ||
                !_toolOperations.MatchesRenderedRun(ToolOperationKind.InspectPin, toolOperations) ||
                tools.Readiness != ToolReadiness.Configured) return;
            ToolProfileSnapshot expected = tools;
            // Reuse the exact bounded plan admission even for the old single action.
            PassiveToolInspectionPlan? single = PassiveToolInspectionPlan.Create(expected, id);
            if (single is null) return;
            ExternalToolProfileEntry pin = single.Entries[0];
            setBatchStatus(null);
            // Keep the existing pin-inspection invalidation of RTL actions.
            _toolOperations.Cancel(ToolOperationKind.VeribleLint, OperationCancelReason.ContextChanged);
            _toolOperations.Cancel(ToolOperationKind.Iverilog, OperationCancelReason.ContextChanged);
            PublishToolOperations();
            ToolOperationDelivery<DeclaredExecutableObservation> delivery = await RunToolAsync(ToolOperationKind.InspectPin, id,
                token => DeclaredExecutableInspector.InspectPinnedAsync(pin.ExecutablePath, pin.ExecutableSha256, token),
                _ => ToolRunStatus.CompletedUnqualified, InspectionCurrent);
            if (!delivery.Current || !InspectionCurrent()) return;
            if (delivery.Result is { } binary && delivery.Outcome == ToolRunStatus.CompletedUnqualified)
            {
                if (_toolCenter.TryRecordInspection(toolProfileEpoch, expected, id, binary))
                    RenderToolCenter();
            }
            else if (delivery.Outcome != ToolRunStatus.Cancelled &&
                _toolCenter.TryRefuseInspection(toolProfileEpoch, expected, id,
                    delivery.Error is InvalidDataException ? "TOOL_SHA_MISMATCH_OR_INVALID" :
                    "TOOL_EXECUTABLE_UNAVAILABLE_OR_REFUSED"))
                RenderToolCenter();
        }

        bool CanCheckAll() => !toolsLoading && InspectionCurrent() &&
            _toolOperations.CanStart(ToolOperationKind.InspectPin) &&
            _toolOperations.MatchesRenderedRun(ToolOperationKind.InspectPin, toolOperations) &&
            _toolCenter.CanPlan(toolProfileEpoch, tools);

        // Only the foreground Tool Center initiates automatic local reads.
        // A hidden profile refresh will be checked on the next foreground visit.
        static bool ToolCenterVisible(DocumentWorkspace documents) =>
            documents.Active == WorkbenchView.Tools && documents.ActiveArtifact is null;

        bool CanAutoCheck() => DocumentsCurrent() && ToolCenterVisible(docs) &&
            ToolCenterVisible(_acceptedWorkspace.Documents) && CanCheckAll() &&
            // Automatic observation must not cancel an ongoing RTL action.
            !_toolOperations.Snapshot.Verible.IsActive && !_toolOperations.Snapshot.Iverilog.IsActive;

        async Task InspectAllToolsAsync(bool automatic = false)
        {
            if (!CanCheckAll() || (automatic && !CanAutoCheck())) return;
            PassiveToolInspectionPlan? plan = _toolCenter.TryBeginBatch(toolProfileEpoch, tools,
                ToolCenterVisible(_acceptedWorkspace.Documents), automatic);
            if (plan is null) return;
            bool OwnsPlan() => !_closing && _toolCenter.OwnsBatch(toolProfileEpoch, plan);
            try
            {
                // Same conflict invalidation and same existing inspection lane as Inspect SHA.
                if (!automatic)
                {
                    _toolOperations.Cancel(ToolOperationKind.VeribleLint, OperationCancelReason.ContextChanged);
                    _toolOperations.Cancel(ToolOperationKind.Iverilog, OperationCancelReason.ContextChanged);
                }
                PublishToolOperations();
                setBatchStatus($"{(automatic ? "Automatic passive check" : "Passive check")}: 0/{plan.Entries.Count} reported");
                InlineProgress<PassiveToolInspectionProgress> progress = new InlineProgress<PassiveToolInspectionProgress>(update =>
                {
                    // Optional presentation only; a rejected dispatch does not
                    // release ownership or publish a result from a worker thread.
                    DispatchToolCancellation(() =>
                    {
                        if (!OwnsPlan() ||
                            _toolOperations.Snapshot.Inspection.Phase != OperationPhase.Running ||
                            !_toolCenter.TryReport(toolProfileEpoch, plan, update, out int reported)) return;
                        setBatchStatus($"Passive check: {reported}/{plan.Entries.Count} reported");
                    });
                });
                ToolOperationDelivery<PassiveToolInspectionResult> delivery = await RunToolAsync(ToolOperationKind.InspectPin, "All configured pins",
                    token => PassiveToolInspectionBatch.RunAsync(plan, progress, token),
                    result => result.Cancelled ? ToolRunStatus.Cancelled : ToolRunStatus.CompletedUnqualified,
                    OwnsPlan);
                if (!OwnsPlan()) return;
                if (!delivery.Current)
                {
                    setBatchStatus("Passive check result not delivered · " + delivery.Outcome);
                    return;
                }
                if (delivery.Outcome == ToolRunStatus.CompletedUnqualified && delivery.Result is { } result &&
                    _toolCenter.TryApplyBatch(toolProfileEpoch, plan, result))
                {
                    // Finish progress before publishing the replacement snapshot.
                    setBatchStatus((result.DeadlineExpired ? "Passive check deadline · " : "Passive check finished · ") +
                        $"{result.Completed}/{plan.Entries.Count} observed · approval NotRun");
                    RenderToolCenter();
                }
                else
                    setBatchStatus(delivery.Outcome == ToolRunStatus.Cancelled
                        ? "Passive check cancelled · previous observations retained"
                        : "Passive check not completed · " + delivery.Outcome);
            }
            finally
            {
                // The exact old plan must release even after profile replacement.
                // Terminal notification may precede finally, so render the release.
                if (_toolCenter.ReleaseBatch(plan) && !_closing) RenderToolCenter();
            }
        }

        async Task InspectNextpnrVersionAsync(string id)
        {
            if (toolsLoading || !InspectionCurrent() || _toolCenter.HasActiveBatch ||
                !_toolOperations.CanStart(ToolOperationKind.InspectVersion) ||
                tools.Readiness != ToolReadiness.Configured ||
                !string.Equals(id, NextpnrIce40VersionProbe.ProviderId, StringComparison.OrdinalIgnoreCase) ||
                tools.CurrentSettings?.Profile is not { NextpnrIce40Runtime: not null } profile)
                return;
            ToolOperationDelivery<NextpnrIce40VersionProbeReceipt> delivery = await RunToolAsync(ToolOperationKind.InspectVersion, id, async token =>
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                return await new NextpnrIce40VersionProbe(host).RunAsync(userApproved: true, token);
            }, result => result.Status, InspectionCurrent);
            if (!delivery.Current || delivery.Outcome == ToolRunStatus.Cancelled ||
                delivery.Outcome == ToolRunStatus.CleanupUnconfirmed) return;
            if (delivery.Result is { } result)
                setMessage(UiSafetyPolicy.Preview(result.Diagnostic +
                    (result.RuntimeIdentitySha256 is null ? "" :
                        "\nPinned runtime identity SHA-256: " + result.RuntimeIdentitySha256) +
                    (result.CapturedOutput.Length == 0 ? "" : "\n" + result.CapturedOutput), 900));
            else
                setMessage("Blocked: nextpnr-ice40 version host failed.");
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

            if (!CanUseCurrentPublication() || !PublicationToolCurrent() || !_toolOperations.CanStart(ToolOperationKind.Graphviz))
                return Blocked("Blocked: tool operation is pending, obsolete, or cleanup is unconfirmed.");
            ToolOperationDelivery<GraphvizLayoutResult> delivery = await RunToolAsync<GraphvizLayoutResult>(ToolOperationKind.Graphviz, graph.SnapshotId, async token =>
            {
                // This path is reachable only from the explicit “Run Graphviz once” button.
                ExternalToolHostSession host = ExternalToolHostSession.Create(
                    profile, Path.GetFullPath(AppContext.BaseDirectory));
                return await new GraphvizApprovedHost(host).RenderAsync(
                    graph, "dot - graphviz version " + graphviz.Version,
                    userApproved: true, token);
            }, result => result.Outcome switch { GraphvizLayoutOutcome.CandidateReady => ToolRunStatus.CompletedUnqualified, GraphvizLayoutOutcome.CleanupUnconfirmed => ToolRunStatus.CleanupUnconfirmed, _ => ToolRunStatus.Blocked }, PublicationToolCurrent, userActionToken);
            if (delivery.Outcome == ToolRunStatus.CleanupUnconfirmed) return new(GraphvizLayoutOutcome.CleanupUnconfirmed, null, null, null, null, "Cleanup unconfirmed; Graphviz lane blocked for this Studio session.");
            if (delivery.Outcome == ToolRunStatus.Cancelled) throw new OperationCanceledException(userActionToken);
            return delivery.Current && delivery.Result is { } result ? result :
                Blocked("Blocked: tool action refused, cancelled, or context changed before delivery.");
        }

        static bool MatchesWaveform(StudioWorkspaceSession session, string path, string digest)
        {
            StudioArtifactInspection? artifact = WaveformArtifactAssociation.FindUnique(session.Artifacts, session.Signals, session.Timeline);
            return artifact is not null && Evidence.EvidenceMatrixProjector.IsPinned(artifact) &&
                Evidence.EvidenceMatrixProjector.IsManifestMember(session, artifact) &&
                string.Equals(path, artifact.AbsolutePath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(digest, artifact.ActualSha256, StringComparison.OrdinalIgnoreCase);
        }

        async Task<ViewerOpenResult> PrepareGtkWaveAsync(StudioWorkspaceSession expectedWorkspace,
            long expectedRevision, string waveformPath, string expectedSha, CancellationToken userToken)
        {
            static ViewerOpenResult Blocked(string reason) => new(ViewerStatus.Blocked, reason);
            ToolProfileSnapshot expectedTools = tools;
            if (stale || busy || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision ||
                !MatchesWaveform(expectedWorkspace, waveformPath, expectedSha) ||
                !GtkWaveActionPolicy.CanPrepare(expectedTools, toolsLoading, true, false) ||
                expectedTools.CurrentSettings?.Profile is not { } profile)
                return Blocked("Blocked: current publication and inspected GTKWave pin are required.");
            if (!CanUseCurrentPublication() || !PublicationToolCurrent() || !_toolOperations.CanStart(ToolOperationKind.GtkWavePreview))
                return Blocked("Blocked: tool operation is pending, obsolete, or cleanup is unconfirmed.");
            ToolOperationDelivery<ViewerOpenResult> delivery = await RunToolAsync<ViewerOpenResult>(ToolOperationKind.GtkWavePreview, expectedSha, async token =>
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                return await new GtkWaveApprovedHandoff().PreviewAsync(
                    host, waveformPath, expectedSha, token);
            }, result => result.Status == ViewerStatus.CleanupUnconfirmed ? ToolRunStatus.CleanupUnconfirmed : result.Status == ViewerStatus.Cancelled ? ToolRunStatus.Cancelled : result.Preview is not null ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked, PublicationToolCurrent, userToken);
            if (delivery.Outcome == ToolRunStatus.CleanupUnconfirmed) return new(ViewerStatus.CleanupUnconfirmed, "Cleanup unconfirmed; GTKWave lane blocked for this Studio session.");
            if (delivery.Outcome == ToolRunStatus.Cancelled) return new(ViewerStatus.Cancelled, "Cancelled.");
            return delivery.Current && delivery.Result is { } result ? result :
                Blocked("Blocked: tool action refused, cancelled, or context changed before delivery.");
        }

        async Task<ViewerOpenResult> OpenGtkWaveAsync(StudioWorkspaceSession expectedWorkspace,
            long expectedRevision, ViewerLaunchPreview preview, CancellationToken userToken)
        {
            static ViewerOpenResult Blocked(string reason) => new(ViewerStatus.Blocked, reason);
            ToolProfileSnapshot expectedTools = tools;
            string? identity = GtkWaveActionPolicy.ProfileIdentity(expectedTools);
            ExternalToolProfile? profile = expectedTools.CurrentSettings?.Profile;
            if (stale || busy || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision || identity is null || profile is null ||
                !MatchesWaveform(expectedWorkspace, preview.WaveformPath, preview.WaveformSha256) ||
                !GtkWaveActionPolicy.CanPrepare(expectedTools, toolsLoading, true, false))
                return Blocked("Blocked: the preview no longer matches the current publication and inspected GTKWave pin.");
            if (_viewerJobs.CleanupUnconfirmed || !CanUseCurrentPublication() || !PublicationToolCurrent() || !_toolOperations.CanStart(ToolOperationKind.GtkWaveOpen))
                return Blocked("Blocked: tool operation is pending, obsolete, or cleanup is unconfirmed.");
            ToolOperationDelivery<ViewerOpenResult> delivery = await RunToolAsync<ViewerOpenResult>(ToolOperationKind.GtkWaveOpen, preview.WaveformSha256, async token =>
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory), viewerJobs: _viewerJobs);
                // This callback is reachable only from the separate explicit “Open in GTKWave” action.
                return await new GtkWaveApprovedHandoff().OpenAsync(
                    host, preview, userApproved: true, token);
            }, result => result.Status switch { ViewerStatus.Launched => ToolRunStatus.CompletedUnqualified, ViewerStatus.Cancelled => ToolRunStatus.Cancelled, ViewerStatus.Failed => ToolRunStatus.ProcessFailed, ViewerStatus.CleanupUnconfirmed => ToolRunStatus.CleanupUnconfirmed, _ => ToolRunStatus.Blocked }, PublicationToolCurrent, userToken, result => result.StartedAndRunning);
            if (delivery.Outcome == ToolRunStatus.CleanupUnconfirmed) return new(ViewerStatus.CleanupUnconfirmed, "Cleanup unconfirmed; GTKWave lane blocked for this Studio session.");
            if (delivery.HandedOff && delivery.Result is { } handedOff) return handedOff;
            if (delivery.Outcome == ToolRunStatus.Cancelled) return new(ViewerStatus.Cancelled, "Cancelled.");
            return delivery.Current && delivery.Result is { } result ? result :
                Blocked("Blocked: tool action refused, cancelled, or context changed before delivery.");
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
            if (!CanUseCurrentPublication() || !PublicationToolCurrent() || !_toolOperations.CanStart(ToolOperationKind.VeribleLint))
                return Blocked("Blocked: tool operation is pending, obsolete, or cleanup is unconfirmed.");
            ToolOperationDelivery<VeribleLintResult> delivery = await RunToolAsync<VeribleLintResult>(ToolOperationKind.VeribleLint, input.ArtifactSha256, async token =>
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                // Reachable only from the explicit one-use "Run Verible lint" button.
                return await VeribleLint.CreateForHostSession(host).RunCapturedAsync(
                    input.Pin, input.Bytes, input.ArtifactSha256, userApproved: true, token);
            }, result => result.Status, PublicationToolCurrent, userToken);
            if (delivery.Outcome == ToolRunStatus.CleanupUnconfirmed) return new(ToolRunStatus.CleanupUnconfirmed, "Cleanup unconfirmed; tool lane blocked for this Studio session.");
            if (delivery.Outcome == ToolRunStatus.Cancelled) return new(ToolRunStatus.Cancelled, "Cancelled: Verible lint stopped.");
            return delivery.Current && delivery.Result is { } result ? result :
                Blocked("Blocked: tool action refused, cancelled, or context changed before delivery.");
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
            if (!CanUseCurrentPublication() || !PublicationToolCurrent() || !_toolOperations.CanStart(ToolOperationKind.VeribleFormat))
                return Blocked("Blocked: tool operation is pending, obsolete, or cleanup is unconfirmed.");
            ToolOperationDelivery<VeribleFormatResult> delivery = await RunToolAsync<VeribleFormatResult>(ToolOperationKind.VeribleFormat, input.ArtifactSha256, async token =>
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                // Reachable only from the explicit one-use formatting-preview button.
                return await VeribleFormat.CreateForHostSession(host).RunCapturedAsync(
                    input.Pin, input.Bytes, input.ArtifactSha256, userApproved: true, token);
            }, result => result.Status, PublicationToolCurrent, userToken);
            if (delivery.Outcome == ToolRunStatus.CleanupUnconfirmed) return new(ToolRunStatus.CleanupUnconfirmed, "Cleanup unconfirmed; tool lane blocked for this Studio session.");
            if (delivery.Outcome == ToolRunStatus.Cancelled) return new(ToolRunStatus.Cancelled, "Cancelled: Verible formatter stopped.");
            return delivery.Current && delivery.Result is { } result ? result :
                Blocked("Blocked: tool action refused, cancelled, or context changed before delivery.");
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
            if (!CanUseCurrentPublication() || !PublicationToolCurrent() || !_toolOperations.CanStart(ToolOperationKind.Iverilog))
                return Blocked("Blocked: tool operation is pending, obsolete, or cleanup is unconfirmed.");
            ToolOperationDelivery<IverilogSyntaxCheckResult> delivery = await RunToolAsync<IverilogSyntaxCheckResult>(ToolOperationKind.Iverilog, input.ArtifactSha256, async token =>
            {
                ExternalToolHostSession host = ExternalToolHostSession.Create(profile,
                    Path.GetFullPath(AppContext.BaseDirectory));
                return await new IverilogSyntaxCheck(host)
                    .RunCapturedAsync(input.Pin, input.Bytes, input.ArtifactSha256,
                        userApproved: true, token);
            }, result => result.Status, PublicationToolCurrent, userToken);
            if (delivery.Outcome == ToolRunStatus.CleanupUnconfirmed) return new(ToolRunStatus.CleanupUnconfirmed, "Cleanup unconfirmed; tool lane blocked for this Studio session.");
            if (delivery.Outcome == ToolRunStatus.Cancelled) return new(ToolRunStatus.Cancelled, "Cancelled: Icarus compile-only check stopped.");
            return delivery.Current && delivery.Result is { } result ? result :
                Blocked("Blocked: tool action refused, cancelled, or context changed before delivery.");
        }

        async Task<string?> SaveGraphvizSvgAsync(string svgMarkup,
            StudioWorkspaceSession expectedWorkspace, long expectedRevision)
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("SaveGraphvizSvgAsync", exclusive: true);
            if (owned is null) return "Save refused: Studio is closing or a save is pending.";
            if (!CanUseCurrentPublication() || !ReferenceEquals(workspace, expectedWorkspace) ||
                docs.Revision != expectedRevision)
                return "Save refused: the accepted publication changed.";
            if (!SvgDisplaySanitizer.TryCreate(svgMarkup, out SafeSvgDocument? safe,
                    out string diagnostic) || safe is null)
                return diagnostic;
            try
            {
                string? path = await ProjectPicker.PickGraphvizSvgOutputAsync();
                if (path is null || owned.Token.IsCancellationRequested) return null;
                if (!CanUseCurrentPublication() ||
                    !_acceptedWorkspace.Identity.Matches(expectedWorkspace, expectedRevision))
                    return "Save refused: the accepted publication changed.";
                await File.WriteAllTextAsync(path, safe.Markup, new System.Text.UTF8Encoding(false));
                if (_closing) return "SVG write returned during shutdown; inspect the explicit output path.";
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
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("BrowseToolsAsync", exclusive: true);
            if (owned is null) return;
            try
            {
                string? chosen = await ProjectPicker.PickToolProfileAsync();
                if (chosen is null || owned.Token.IsCancellationRequested || !DocumentsCurrent()) return;
                SettingsProfileSelection? selection = _settings.SelectProfile(chosen,
                    () => !_closing && !owned.Token.IsCancellationRequested && DocumentsCurrent());
                if (selection is null)
                {
                    setMessage("Profile path refused · expected a fully qualified external-tools.local.json path.");
                    return;
                }

                // This persists only an untrusted local path hint, never tool pins
                // or approval. Inspection stays available for this session if the
                // preference write is denied, and the old disk value is preserved.
                bool saved = selection.Persisted;
                string saveReason = selection.Reason;
                setPreferences(_settings.Current);
                // Preserve independently edited draft; report same-field conflicts.
                _gates.SetupInspection.Cancel();
                _gates.SetupPath.Cancel();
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
            if (_toolOperations.Snapshot.Inspection.RunId != toolOperations.Inspection.RunId) return;
            _toolOperations.Cancel(ToolOperationKind.InspectPin, OperationCancelReason.User);
            PublishToolOperations();
        }

        async Task BrowseAsync()
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("BrowseAsync", exclusive: true);
            if (owned is null || _suspendSelection || !DocumentsCurrent() ||
                _gates.BeginAdmission() is not { } ticket) return;
            try
            {
                string? chosen = await ProjectPicker.PickAsync();
                if (chosen is not null && !owned.Token.IsCancellationRequested && DocumentsCurrent())
                    await OpenAsync(new(chosen), owned.Token, producer: ticket);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException or
                UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                if (DocumentsCurrent() && _gates.Load.IsCurrent(ticket)) setMessage("Open cancelled or refused: " + ex.Message);
            }
        }

        async Task BrowseSolutionAsync(bool save)
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("BrowseSolutionAsync", exclusive: true);
            if (owned is null || _suspendSelection || !DocumentsCurrent()) return;
            OperationTicket? ticket = save ? null : _gates.BeginAdmission();
            if (!save && ticket is null) return;
            try
            {
                if (save && (workspace is null || !CanUseCurrentPublication())) return;
                StudioSolutionFile? solution = save ? StudioSolutionFile.Create(workspace!.ProjectPath,
                    sourceEditor?.LocalCSharpInputs ?? [], docs) : null;
                string? chosen = await ProjectPicker.PickStudioSolutionAsync(save,
                    save ? "Studio solution" : "Studio");
                if (chosen is null || owned.Token.IsCancellationRequested || !DocumentsCurrent()) return;
                if (solution is null) await OpenAsync(new(chosen, WorkspaceOpenKind.Solution), owned.Token, producer: ticket);
                else
                {
                    if (!CanUseCurrentPublication()) return;
                    await Task.Run(() => solution.Write(chosen), owned.Token);
                    if (!CanUseCurrentPublication()) return;
                    setMessage("Studio solution saved · " + System.IO.Path.GetFileName(chosen));
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException or
                System.Runtime.InteropServices.COMException)
            {
                if (DocumentsCurrent() && (ticket is null || _gates.Load.IsCurrent(ticket.Value)))
                    setMessage("Studio solution refused: " + ex.Message);
            }
        }

        void Cancel()
        {
            if (_closing || !_suspendSelection) return;
            // Cancel Load revokes commit, not terminal freshness evidence.
            // Keep pending until preparation returns or is superseded.
            // Existing A actions retain their own independent ownership.
            setMessage("Load cancellation requested · waiting for preparation to return.");
            TransitionCleanup(_gates.Load.RequestCancellation);
        }

        void Refresh()
        {
            if (path is null || _suspendSelection || !DocumentsCurrent()) return;
            CompiledDesignCatalog? catalog = _acceptedWorkspace.Session?.DesignCatalog;
            string? recordPin = catalog?.DefaultDesign is { } key ? catalog.Find(key)?.RamRecordSha256 : null;
            _ = OpenAsync(new(path, WorkspaceOpenKind.Reload, ExpectedProjectId: workspace?.Project.ProjectId,
                ExpectedRamRecordSha256: recordPin, ReloadFrom: workspace, ReloadNode: selectedNode));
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
            // AppWindow close is cancellable: keep the UI dispatcher alive while
            // tracked root/dialog/tool tasks return and the provider-owned viewer
            // monitor reports its scoped cleanup outcome.
            Window? nativeWindow = ReactorApp.PrimaryWindow?.NativeWindow;
            AppWindow? appWindow = nativeWindow?.AppWindow;
            bool allowClose = false;
            bool closeEffectRetired = false;
            async void OnClosing(Microsoft.UI.Windowing.AppWindow sender,
                Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
            {
                if (allowClose) return;
                args.Cancel = true;
                if (_closing) return;
                _closing = true;
                try
                {
                    bool viewersCleaned = false;
                    // Every stop is attempted on the owner thread before the
                    // bounded asynchronous wait; no owner is released by the deadline.
                    ShutdownDrainResult drain = await ShutdownDrain.RunAsync(
                    [
                        ("close notice", ShutdownDrain.Synchronous(() => setMessage(
                            "Closing · waiting for owned operations and viewer jobs to return. Dismiss any open native file picker."))),
                        ("manifest watcher", ShutdownDrain.Synchronous(DisposeManifestWatcher)),
                        .. _gates.ShutdownSteps(),
                        ("root operations", _rootOperations.StopAsync),
                        ("physical lane", _physicalLane.StopAsync),
                        ("tool lanes", _toolOperations.StopAsync),
                        // Prevent new viewer handoff before waiting for returns.
                        ("viewer jobs", async () => { viewersCleaned = await _viewerJobs.StopAsync(); }),
                        ("physical presentation", ShutdownDrain.Synchronous(PublishPhysicalOperation)),
                        ("tool presentation", ShutdownDrain.Synchronous(PublishToolOperations))
                    ], TimeSpan.FromSeconds(15));
                    allowClose = true;
                    if (!drain.AllReturned || _physicalLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed ||
                        _toolOperations.Snapshot.HasUnconfirmedCleanup || _rootOperations.CleanupUnconfirmed || !viewersCleaned)
                    {
                        _rootOperations.ReportCleanupUnconfirmed();
                        string details = string.Join("; ", new[]
                        {
                            drain.DeadlineExpired ? "drain deadline expired" : "",
                            drain.FailedScopes.Count > 0 ? "failed: " + string.Join(", ", drain.FailedScopes) : "",
                            drain.PendingScopes.Count > 0 ? "pending: " + string.Join(", ", drain.PendingScopes) : ""
                        }.Where(value => value.Length > 0));
                        if (!closeEffectRetired)
                            setMessage("Cleanup unconfirmed · host inspection required. Close again to exit without a cleanup claim." +
                                (details.Length > 0 ? " " + details : ""));
                        return;
                    }
                    if (closeEffectRetired) return;
                    Func<Action, bool>? enqueueClose = ReactorApp.UIDispatcher is { } dispatcher
                        ? callback => dispatcher.TryEnqueue(() => callback()) : null;
                    Action? requestClose = nativeWindow is null ? null : () =>
                    {
                        if (!closeEffectRetired) nativeWindow.Close();
                    };
                    if (!ShutdownCloseDelivery.TrySchedule(enqueueClose, requestClose, failure =>
                        {
                            if (!closeEffectRetired)
                                setMessage("Automatic window close failed (" + failure.GetType().Name +
                                    ") · close again to exit.");
                        }, out Exception? enqueueFailure) && !closeEffectRetired)
                    {
                        string reason = enqueueFailure is null ? "dispatcher unavailable or enqueue rejected"
                            : enqueueFailure.GetType().Name;
                        setMessage("Automatic window close was not queued (" + reason + ") · close again to exit.");
                    }
                }
                catch (Exception ex)
                {
                    allowClose = true;
                    _rootOperations.ReportCleanupUnconfirmed();
                    if (!closeEffectRetired)
                        setMessage("Close drain failed (" + ex.GetType().Name + ") · host inspection required. Close again to exit without a cleanup claim.");
                }
            }
            if (appWindow is not null) appWindow.Closing += OnClosing;
            _ = LoadToolsAsync(StartupOptions.InitialToolProfile ?? preferences.ProfilePath);
            if (StartupOptions.InitialProject is { } initial)
                _ = OpenAsync(new(initial, StudioSolutionFile.HasSolutionExtension(initial)
                    ? WorkspaceOpenKind.Solution : WorkspaceOpenKind.Publication,
                    ExpectedManifestSha256: StartupOptions.InitialProjectSha256,
                    ExpectedCSharpHlsRootId: StartupOptions.InitialCSharpHlsRootId));
            return () =>
            {
                closeEffectRetired = true;
                _closing = true;
                TransitionCleanup(() =>
                {
                    if (appWindow is not null) appWindow.Closing -= OnClosing;
                });
                // Retired effect: attempt every independent owner cleanup even
                // if another throws; never publish from a retired callback.
                TransitionCleanup(DisposeManifestWatcher);
                _gates.Retire(TransitionCleanup);
                TransitionCleanup(_rootOperations.RequestStop);
                TransitionCleanup(_viewerJobs.RequestStop);
                TransitionCleanup(_toolOperations.Dispose);
                TransitionCleanup(_physicalLane.Dispose);
                TransitionCleanup(_ramPublicationLifetime.Dispose);
                TransitionCleanup(_corePublicationSession.Dispose);
            };
        }, "startup-only");

        // Observe navigation/profile/lane changes after rendering, never start
        // work inside Render. Result publication does not create another visit.
        string automaticInspectionKey = $"{ToolCenterVisible(docs)}:{docs.Revision}:{toolProfileEpoch}:" +
            $"{toolsLoading}:{tools.Readiness}:{tools.Pins.Count}:{toolOperations.Inspection.RunId}:" +
            $"{toolOperations.Inspection.Phase}:{toolOperations.Verible.Phase}:{toolOperations.Iverilog.Phase}:" +
            $"{renderedTools.ReleaseVersion}:{_toolCenter.VisitVersion}";
        UseEffect(() =>
        {
            if (!_closing && DocumentsCurrent() &&
                ToolCenterVisible(docs) == ToolCenterVisible(_acceptedWorkspace.Documents) &&
                toolProfileEpoch == _toolCenter.State.Epoch)
            {
                _toolCenter.ObserveVisit(ToolCenterVisible(_acceptedWorkspace.Documents));
                if (CanAutoCheck()) _ = InspectAllToolsAsync(automatic: true);
            }
            return () => { };
        }, automaticInspectionKey);

        bool primaryCurrent = pair.Primary?.IsCurrent(workspace, docs.Revision) == true && !stale;
        ComparisonPageProps compareProps = new(
            pair, compareInventory, primaryCurrent,
            workspace is not null && !stale && !busy && !_suspendSelection && DocumentsCurrent(),
            comparisonBusy, comparisonStatus, previewComparison,
            PinComparisonPrimary, () => _ = BrowseComparisonAsync(),
            CancelComparison, SwapComparison, ResetComparison,
            () => { if (compareInventory is not null) setPreviewComparison(true); },
            CopyComparisonPreview);

        async Task SelectCSharpHlsRootAsync(string rootId, string? scheduledNodeId = null,
            StudioCSharpHlsRoot? hwirEndpoint = null, StudioCSharpHlsRoot? rtlEndpoint = null)
        {
            using OwnedOperationGroup.Lease? owned = _rootOperations.TryEnter("SelectCSharpHlsRootAsync");
            if (owned is null) return;
            StudioWorkspaceSession? current = workspace;
            if (current?.CSharpHlsDesignIndex is null || !CanUseCurrentPublication()) return;
            if (_gates.BeginAdmission() is not { } ticket) return;
            using CancellationTokenSource selection = CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, owned.Token);
            CancellationToken selectionToken = selection.Token;
            _suspendSelection = true;
            setBusy(true);
            setMessage("Validating selected Core C# HLS root artifacts…");
            bool committed = false;
            try
            {
                // Hold the original publication through selection and delivery. A changed
                // endpoint must mark last-good stale even if graph import would fail first.
                PublicationCommitLease rootLease;
                try
                {
                    rootLease = await PublicationCommitLease.AcquireAsync(current, selectionToken);
                }
                catch (OperationCanceledException) when (selectionToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (DocumentsCurrent() && _gates.Load.Owns(ticket))
                {
                    // Preserve an observed revalidation failure even when cancellation
                    // arrives before UI delivery, just as on ordinary workspace open.
                    WorkspaceLoadResult outcome = WorkspaceLoadResult.Refused(
                        ex.Message, current.ProjectPath).AtDelivery(true, selectionToken);
                    AcceptedWorkspaceState before = _acceptedWorkspace;
                    if (before.TryRetainAfterUnprepared(renderedWorkspace.Identity, _gates.Load, ticket, outcome)
                        is { } staleWorkspace && !ReferenceEquals(before, staleWorkspace))
                    {
                        PublishAccepted(staleWorkspace);
                        RetirePublicationContext(replaced: false);
                    }
                    throw;
                }
                using PublicationCommitLease heldRoot = rootLease;
                if (selectionToken.IsCancellationRequested || !_gates.Load.IsCurrent(ticket) || !DocumentsCurrent()) return;
                // The lease above revalidated every byte. Navigating within
                // this root can share its immutable graph and RTL projection.
                StudioLoadResult<StudioWorkspaceSession> selected =
                    current.SelectedCSharpHlsRootId == rootId && CSharpHlsRootSelection.IsSelectedView(current)
                        ? new(current with { }, null)
                        : await CSharpHlsRootSelection.SelectAsync(current, rootId, selectionToken);
                if (selectionToken.IsCancellationRequested || !_gates.Load.IsCurrent(ticket) || !DocumentsCurrent() || _acceptedWorkspace.IsStale) return;
                if (!selected.Success || selected.Value is null)
                {
                    setMessage("REFUSED: " + (selected.Error ?? "Root selection failed") + " · previous snapshot retained.");
                    return;
                }
                if (selected.Value.SelectedCSharpHlsRootId != rootId)
                {
                    setMessage("REFUSED: root identity changed before selection. Previous snapshot retained.");
                    return;
                }
                string? mappedNodeId = hwirEndpoint is null ? scheduledNodeId : selected.Value.SelectedHwirOutputNodeId;
                if ((hwirEndpoint is not null && (mappedNodeId is null ||
                    !ReferenceEquals(current.CSharpHlsDesignIndex.Roots.Single(r => r.RootId == rootId), hwirEndpoint))) ||
                    (scheduledNodeId is not null && selected.Value.Graph.Nodes.Count(n => n.Id == scheduledNodeId) != 1))
                {
                    setMessage("REFUSED: exact HWIR node is missing or ambiguous in the selected root · previous snapshot retained.");
                    return;
                }
                BindingMatrixSnapshot projection = await _bindingReader.ReadAsync(selected.Value, selectionToken);
                if (selectionToken.IsCancellationRequested || !_gates.Load.IsCurrent(ticket) || !DocumentsCurrent() || _acceptedWorkspace.IsStale) return;
                DocumentWorkspace rootDocuments = _acceptedWorkspace.Documents;
                // Artifact tabs belong to the selected root's graph and RTL.
                // Retire their history before opening an endpoint in the new root.
                bool changedRoot = current.SelectedCSharpHlsRootId != rootId;
                if (changedRoot) rootDocuments = rootDocuments.ChangeRoot();
                if (rtlEndpoint is null)
                {
                    rootDocuments = rootDocuments.Open(WorkbenchView.Hwir);
                    if (rootDocuments.Active != WorkbenchView.Hwir)
                    {
                        setMessage("Close a tab before opening HWIR. Previous root retained.");
                        return;
                    }
                }
                if (rtlEndpoint is not null)
                {
                    if (rtlEndpoint.ExactRtlLocation is not { } location ||
                        rtlEndpoint.RtlArtifactId is not { } rtlId ||
                        !ReferenceEquals(current.CSharpHlsDesignIndex.Roots.SingleOrDefault(r => r.RootId == rootId), rtlEndpoint))
                        return;
                    StudioWorkspaceSession candidate = selected.Value;
                    StudioArtifactInspection? artifact = candidate.Artifacts.SingleOrDefault(item =>
                        item.Artifact.Id == rtlId && item.Artifact.Kind == StudioArtifactKind.SystemVerilog);
                    ArtifactDocumentIdentity? key = artifact is null ? null : ArtifactDocumentIdentity.Capture(candidate, rootDocuments.Revision, artifact);
                    RtlArtifactDocument? rtl = RtlWorkspaceProjection.From(candidate, rootDocuments.Revision).SingleOrDefault(item =>
                        item.Identity.HasExactIdentity(candidate.Project.ProjectId, rootDocuments.Revision, rtlId,
                            rtlEndpoint.RtlSha256 ?? string.Empty, "Code"));
                    RtlTextProjection? text = rtl?.CanDisplay == true ? RtlTextProjection.Create(rtl.Text) : null;
                    if (key is null || text is null || location.RtlLine < 1 || location.RtlLine > text.Lines.Count ||
                        location.RtlColumn < 1 || location.RtlColumn > text.Lines[location.RtlLine - 1].Text.Length)
                    {
                        setMessage("REFUSED: exact RTL location is outside the bounded code view. Previous snapshot retained.");
                        return;
                    }
                    rootDocuments = rootDocuments.OpenArtifact(candidate, key)
                        .SelectArtifactLine(key, location.RtlLine, text.Lines.Count);
                    if (rootDocuments.ActiveArtifact != key || rootDocuments.Artifacts.LineFor(key) != location.RtlLine)
                    {
                        setMessage("REFUSED: could not open the exact RTL document. Previous snapshot retained.");
                        return;
                    }
                }
                AcceptedWorkspaceState? nextAccepted = _acceptedWorkspace.TryAccept(
                    renderedWorkspace.Identity, _gates.Load, ticket, selectionToken,
                    selected.Value, projection, rootDocuments, rootSelection: true);
                if (nextAccepted is null) return;
                heldRoot.Claim(current, selectionToken);
                // The new root and its document keys become visible together. Commit
                // first, then retire only the replaced context.
                committed = true;
                try
                {
                    PublishAccepted(nextAccepted);
                    setSelectedBinding(null);
                    setSelectedNode(mappedNodeId);
                    setDefinitionTarget(null);
                    setSelectedSource(null);
                    setPhysicalHint(null);
                }
                finally { RetirePublicationContext(replaced: true); }
                if (_closing || !_gates.Load.Owns(ticket)) return;
                StudioCSharpHlsRoot? selectedRoot = selected.Value.CSharpHlsDesignIndex?.Roots
                    .SingleOrDefault(root => root.RootId == rootId);
                setMessage("Core HLS root selected · " + rootId + " · " +
                    (selectedRoot?.Status ?? "status unavailable") + " · RTL " +
                    (selectedRoot?.RtlStatus ?? "status unavailable") + " · mapping " +
                    (selectedRoot?.RtlMapping ?? "status unavailable"));
            }
            catch (OperationCanceledException) when (selectionToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!_closing && _gates.Load.Owns(ticket) && (committed || !selectionToken.IsCancellationRequested))
                    setMessage(committed
                        ? "Core HLS root accepted · ancillary UI update failed: " + ex.GetType().Name
                        : "REFUSED: " + ex.GetType().Name + " · " + ex.Message + " · previous snapshot retained.");
            }
            finally
            {
                if (!_closing && _gates.Load.Owns(ticket))
                {
                    _suspendSelection = false;
                    setBusy(false);
                    if (!committed && selectionToken.IsCancellationRequested)
                        setMessage("Load cancelled · current accepted snapshot retained.");
                }
            }
        }

        void OpenCSharpHlsSource(StudioCSharpHlsRoot requestedRoot)
        {
            StudioWorkspaceSession? current = workspace;
            if (current?.CSharpHlsDesignIndex is null || !CanUseCurrentPublication()) return;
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

        void SelectScheduledHwirNode(StudioCompiledDesignKey requestedDesign, string logicalValueId)
        {
            if (!CanUseCurrentPublication() || stale || workspace is not { } current ||
                current.DesignCatalog is not { } catalog ||
                catalog.Find(requestedDesign) is not { } design ||
                design.RootId is not { } rootId || design.TopModuleId is not { } topModule || design.Hwir is not
                    { PinStatus: StudioCatalogArtifactPinStatus.Pinned, RawSha256: { } catalogSha } catalogHwir ||
                current.CSharpHlsDesignIndex?.Roots.SingleOrDefault(root => root.RootId == rootId) is not
                    { Status: "CandidateHwirPublished", HwirArtifactId: { } indexedArtifactId,
                      HwirSha256: { } indexedSha } ||
                !string.Equals(catalogHwir.ArtifactId, indexedArtifactId, StringComparison.Ordinal) ||
                !string.Equals(catalogSha, indexedSha, StringComparison.OrdinalIgnoreCase) ||
                design.Lineage is not { } lineage)
                return;

            StudioScheduledValue? value = lineage.Values.SingleOrDefault(item =>
                string.Equals(item.LogicalValueId, logicalValueId, StringComparison.Ordinal));
            const string modulePrefix = "module:";
            if (value is null || !topModule.StartsWith(modulePrefix, StringComparison.Ordinal) ||
                topModule.Length == modulePrefix.Length)
                return;

            string graphNodeId = $"hwir:{topModule[modulePrefix.Length..]}:{value.HwirNode}";
            _ = SelectCSharpHlsRootAsync(rootId, graphNodeId);
        }

        void OpenCSharpHlsHwirEndpoint(StudioCSharpHlsRoot requestedRoot)
        {
            if (requestedRoot.ExactRtlLocation is null) return;
            _ = SelectCSharpHlsRootAsync(requestedRoot.RootId, hwirEndpoint: requestedRoot);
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
            () => _ = LoadToolsAsync(_toolCenter.State.SelectedProfile),
            id => _ = InspectToolAsync(id), CancelToolInspection,
            id => _ = InspectNextpnrVersionAsync(id),
            physicalOperation.CanStart && !_closing ? (artifactId, top, analysisMode) => _ = RunPhysicalYosysAsync(artifactId, top, analysisMode) : null,
            physicalYosysRunning, physicalYosysResult, CancelPhysicalYosys,
            physicalOperation.CanStart && !_closing ? (artifactId, top) => _ = RunPhysicalNextpnrAsync(artifactId, top) : null,
            physicalNextpnrRunning, physicalNextpnrResult, CancelPhysicalNextpnr,
            physicalOperation.CanStart && !_closing ? (artifactId, top) => _ = RunPhysicalOpenRoadAsync(artifactId, top) : null,
            physicalOpenRoadRunning, physicalOpenRoadResult, CancelPhysicalOpenRoad,
            physicalOperation.CanStart && !_closing ? (artifactId, top) => _ = RunPhysicalPowerAsync(artifactId, top) : null,
            physicalPowerRunning, physicalPowerResult, CancelPhysicalPower,
            physicalOperation.CanStart && !_closing ? (artifactId, top) => _ = RunPhysicalOpenStaAsync(artifactId, top) : null,
            physicalOpenStaRunning, physicalOpenStaResult, CancelPhysicalOpenSta,
            definitionTarget, traceBaseline, pinTraceBaseline, OpenArtifact, compareProps,
            RepositorySamplePath, sample => _ = OpenAsync(new(sample,
                ExpectedProjectId: RepositorySampleLocator.ExpectedProjectId)),
            manifestWatchEnabled, manifestWatchNotice, ToggleManifestWatch,
            new SettingsSetupProps(wizardDraft ?? preferences, wizardStep, path, setupMessage, inspection,
                preferences.Recent, step =>
                {
                    if (step != wizardStep)
                    {
                        ResetReadiness();
                        _gates.SetupPath.Cancel();
                        setManifestInspection(null);
                        setCertificateInspection(null);
                    }
                    setWizardStep(step);
                }, ChangeDraft,
                () => _ = BrowseAsync(), recent => _ = OpenAsync(new(recent)),
                kind => _ = PickSetupPathAsync(kind), () => _ = InspectSetupAsync(),
                CopyPinCommand, () => _ = OpenSetupInstructionsAsync(),
                () => ExitSettings(true), () => ExitSettings(false),
                 _settings.Baseline is { } settingsBaseline && wizardDraft is not null
                     ? new SettingsCommitControls(settingsBaseline, preferences,
                         _settings.IsWriting, () => ExitSettings(true, closeAfterSave: false))
                     : null,
                new SettingsReadinessControls(
                    readiness is { } snapshot && ReferenceEquals(snapshot.Draft, wizardDraft) &&
                        snapshot.Revision == docs.Revision ? snapshot : null,
                    profile => _ = CheckQualificationReadinessAsync(profile),
                    _gates.SetupReadiness.RequestCancellation),
                manifestInspection is { } inspected && ReferenceEquals(inspected.Draft, wizardDraft) &&
                    inspected.Revision == docs.Revision ? inspected.Status : null,
                certificateInspection is { } certificate && ReferenceEquals(certificate.Draft, wizardDraft) &&
                    certificate.Revision == docs.Revision ? certificate.Status : null),
            BeginSettings, wizardDraft?.Language ?? preferences.Language,
            graphvizReady: GraphvizActionPolicy.CanRun(tools, toolsLoading,
                currentWorkspace: workspace is not null && !stale && !busy && DocumentsCurrent(),
                running: !toolOperations.Graphviz.CanStart || _closing),
            runGraphviz: toolOperations.Graphviz.CanStart && !_closing ? RunGraphvizAsync : null,
            saveGraphvizSvg: markup => workspace is null
                ? Task.FromResult<string?>("Save refused: no current publication.")
                : SaveGraphvizSvgAsync(markup, workspace, docs.Revision),
            prepareGtkWave: toolOperations.GtkWave.CanStart && !_closing ? PrepareGtkWaveAsync : null,
            openGtkWave: toolOperations.GtkWave.CanStart && !_closing && !_viewerJobs.CleanupUnconfirmed ? OpenGtkWaveAsync : null,
            runVeribleLint: toolOperations.Verible.CanStart && !_closing && !toolOperations.Iverilog.IsActive && !toolInspecting ? RunVeribleLintAsync : null,
            runVeribleFormat: toolOperations.Verible.CanStart && !_closing && !toolOperations.Iverilog.IsActive && !toolInspecting ? RunVeribleFormatAsync : null,
            runIverilogCompileCheck: toolOperations.Iverilog.CanStart && !_closing && !toolOperations.Verible.IsActive && !toolInspecting ? RunIverilogCompileCheckAsync : null,
            physicalHint: physicalHint,
            physicalOperation: physicalOperation,
            selectCSharpHlsRoot: rootId => _ = SelectCSharpHlsRootAsync(rootId),
            openCSharpHlsSource: OpenCSharpHlsSource,
            openCSharpHlsHwirEndpoint: OpenCSharpHlsHwirEndpoint,
            openCSharpHlsRtlEndpoint: root => _ = SelectCSharpHlsRootAsync(root.RootId, rtlEndpoint: root),
            importCSharp: isSelected && !busy && !_closing && !_rootOperations.CleanupUnconfirmed
                ? () => _ = ShowHardwareImportAsync() : null,
            selectScheduledHwirNode: SelectScheduledHwirNode,
            savedScheduledVariants: variantDiscovery is { } available && ReferenceEquals(available.Session, workspace)
                ? available.Entries : null,
            savedScheduledVariantsStatus: variantDiscovery is { } discovery && ReferenceEquals(discovery.Session, workspace)
                ? discovery.Status : null,
            discoverScheduledVariants: () => _ = DiscoverScheduledVariantsAsync(),
            openScheduledVariant: variant => _ = OpenScheduledVariantAsync(variant),
            openedRamVariants: ramDiscovery is { } ramFound && ReferenceEquals(ramFound.Session, workspace)
                ? ramFound.Entries : _openedRamVariants,
            ramDiscoveryStatus: ramDiscovery is { } ramState && ReferenceEquals(ramState.Session, workspace)
                ? ramState.Status : null,
            openRamVariant: variant => _ = OpenRamVariantAsync(variant),
            resumeRamVariant: variant => _ = ResumeRamVariantAsync(variant),
            stopSavedRamSearch: isSelected && !stale ? stopSavedRamSearch : null,
            inspectRamTarget: isSelected && !busy && !stale && !_closing && !_rootOperations.CleanupUnconfirmed
                ? subject => _ = InspectRamTargetAsync(subject) : null,
            discoverRamVariants: ramDiscovery is { Busy: true } ramSearch && ReferenceEquals(ramSearch.Session, workspace)
                ? null : chooseFolder => _ = DiscoverRamVariantsAsync(chooseFolder),
            inspectAllTools: CanCheckAll() ? () => _ = InspectAllToolsAsync() : null,
            passiveBatchStatus: batchStatus,
            policyAttempt: policyRefusal is { } recorded && ReferenceEquals(recorded.Session, workspace)
                ? recorded.Attempt : null,
            backendHistoryStamp: backendHistoryChange is { } change && ReferenceEquals(change.Session, workspace)
                ? change.Stamp : null,
            preparePhysical: hint =>
            {
                if (!CanUseCurrentPublication() || !hint.IsCurrent(workspace, docs.Revision, stale)) return;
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
            () => _ = ShowHardwareImportAsync()));

        Element documents = Component<DocumentTabHost, DocumentTabProps>(new(
            docs, active, secondary, ActivateDocument, CloseDocument,
            ActivateArtifact, CloseArtifact, TogglePinArtifact, MoveArtifact,
            ToggleSplit, ShowSecondary))
            .WithKey("uiv2-docs:" + (docs.ProjectId ?? "no-project") + ":" + docs.Revision);

        Element explorer = Component<ProjectExplorerPanel, ProjectExplorerProps>(new(
            workspace, Open, SelectNode, selectedNode,
            docs.ActiveArtifact is null && docs.Active == WorkbenchView.Hwir,
            () => setLayout(layout with { ExplorerVisible = false }), docs.Revision, stale,
            preferences.Language, OpenArtifact));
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

        string toolLifecycleNotice = string.Join(" · ", new[] { toolOperations.Graphviz,
            toolOperations.GtkWave, toolOperations.Verible, toolOperations.Iverilog, toolOperations.Inspection }
            .Where(state => state.IsActive || state.Outcome == ToolRunStatus.CleanupUnconfirmed)
            .Select(state => state.Kind + ": " + (state.IsActive ? state.Phase.ToString() : "CleanupUnconfirmed")));
        string? statusMessage = stale ? "STALE · previous accepted snapshot · " + message : message;
        if (_closing) statusMessage = message;
        else if (_rootOperations.CleanupUnconfirmed || _viewerJobs.CleanupUnconfirmed)
            statusMessage = "Cleanup unconfirmed · host inspection required · " + statusMessage;
        if (toolLifecycleNotice.Length > 0) statusMessage = string.Join(" · ",
            new[] { statusMessage, toolLifecycleNotice }.Where(value => !string.IsNullOrEmpty(value)));
        Element output = Component<OutputPanel, OutputProps>(new(workspace,
            setupMessage.Length == 0 ? statusMessage : setupMessage));
        Element status = Component<StatusBar, StatusBarProps>(new(
            workspace?.Project.Title ?? "No project", docs.Revision,
            workspace is not null, busy, statusMessage,
            _acceptedWorkspace.LocalPublication is { } local && !_acceptedWorkspace.IsStale
                ? $"{local.Applied.Mode} · {local.Applied.Profile} · {local.Authority}"
                : RunPolicyPresentation.HasCSharpHls(workspace)
                    ? RunPolicyPresentation.CompactAcceptedPolicy(preferences.Language, workspace) : null));

        return Component<WorkspaceLayout, WorkspaceLayoutProps>(new(
            menu, explorer, documents, inspector, output, status,
            layout.Normalize(),
            paletteContent, palette != ShellPaletteMode.Closed, OnShortcut, setLayout, requestedTheme,
            wizardDraft?.Language ?? preferences.Language));
    }
}

