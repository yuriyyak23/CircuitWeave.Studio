using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Traces.TraceComparison;
using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.WinUI.Components.ExternalTools;
using CircuitWeave.Studio.WinUI.Components.Onboarding;
using CircuitWeave.Studio.WinUI.Components.Comparison;
using Windows.ApplicationModel.DataTransfer;
using CircuitWeave.Studio.WinUI.DesignSystem;
using CircuitWeave.Studio.WinUI.Accessibility;
using Microsoft.UI.Input;
using Windows.System;
using Windows.UI.Core;
using CircuitWeave.Studio.WinUI.Shell;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;
using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.WinUI;

/// <summary>
/// Read-only Reactor workspace. File imports and retire comparisons run from
/// event/effect handlers, never Render. Refused/cancelled loads retain the last
/// fully validated snapshot. No UI state can independently qualify hardware.
/// </summary>
internal sealed class StudioWorkbench : Component
{
    private readonly StudioWorkspaceLoader _loader = new();
    private readonly WorkbenchLoadGate _loads = new();
    // UI-only state; one accepted SnapshotRevision across active tabs.
    private readonly Ux13ViewStateStore _ux13Preferences = new();
    private readonly Ux13ViewStateStore _ux13SecondaryPreferences = new();
    private readonly WorkbenchLoadGate _comparisonLoads = new();
    private readonly StudioGraphSnapshot _empty = new(
        StudioContractVersions.Graph, "unloaded", "unloaded",
        "No published project loaded", Array.Empty<StudioGraphNode>(),
        Array.Empty<StudioGraphEdge>(), Trust: StudioDocumentTrust.Untrusted,
        Notice: "No compiler artifacts loaded; run a producer or choose studio.project.json.");
    // This is only read/written on the UI dispatcher. Watcher timer callbacks
    // dispatch before checking it, so queued callbacks from an old project are stale.
    private string? _committedProjectPath;
    private long _acceptedRevision;
    private long _recentReadGeneration;
    private int _gtkWaveSessionPreparation;

    public override Element Render()
    {
        (WorkbenchNavigation? navigation, Action<Func<WorkbenchNavigation, WorkbenchNavigation>>? updateNavigation) = UseReducer(WorkbenchNavigation.Initial);
        (WorkbenchDocuments? documents, Action<Func<WorkbenchDocuments, WorkbenchDocuments>>? updateDocuments) =
            UseReducer(WorkbenchDocuments.Initial);
        WorkbenchDocuments safeDocuments = documents.Reconcile(
            navigation.WorkspaceIdentity, navigation.SnapshotRevision);
        (bool ux02Pilot, Action<bool>? setUx02Pilot) = UseState(true);
        (bool ux02PaletteOpen, Action<bool>? setUx02PaletteOpen) = UseState(false);
        (string? path, Action<string>? setPath) = UseState(StudioLaunchArguments.InitialProjectPath ?? "");
        (StudioWorkspaceSession? workspace, Action<StudioWorkspaceSession?>? setWorkspace) = UseState<StudioWorkspaceSession?>(null);
        (ToolCenterHostSession? externalToolHost, Action<ToolCenterHostSession?>? setExternalToolHost) =
            UseState<ToolCenterHostSession?>(null);
        (Ux03Projection? ux03Projection, Action<Ux03Projection?>? setUx03Projection) = UseState<Ux03Projection?>(null);
        (Ux03Selection? ux03Selection, Action<Ux03Selection?>? setUx03Selection) = UseState<Ux03Selection?>(null);
        (bool ux03Pilot, Action<bool>? setUx03Pilot) = UseState(true);
        (TraceabilityProjection? traceability, Action<TraceabilityProjection?>? setTraceability) =
            UseState<TraceabilityProjection?>(null);
        (EngineeringAnalyticsReport? analytics, Action<EngineeringAnalyticsReport?>? setAnalytics) =
            UseState<EngineeringAnalyticsReport?>(null);
        (string? snapshotWarning, Action<string?>? setSnapshotWarning) = UseState<string?>(null);
        (string? watcherWarning, Action<string?>? setWatcherWarning) = UseState<string?>(null);
        (string? message, Action<string>? setMessage) = UseState(
            StudioLaunchArguments.InitialError ??
            "No published project loaded · choose studio.project.json · NOT VERIFIED");
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string loadStage, Action<string>? setLoadStage) =
            UseState("No publication load in progress.");
        (bool autoRefresh, Action<bool>? setAutoRefresh) = UseState(true);
        (ComparisonPair pair, Action<Func<ComparisonPair, ComparisonPair>> updatePair) =
            UseReducer(ComparisonPair.Empty);
        (string comparisonCandidate, Action<string> setComparisonCandidate) = UseState("");
        (string comparisonStatus, Action<string> setComparisonStatus) = UseState("Pin a primary, then validate a comparison.");
        (bool comparisonBusy, Action<bool> setComparisonBusy) = UseState(false);
        (bool russian, Action<bool>? setRussian) = UseState(false);
        (Ux14History routeHistory, Action<Ux14History>? setRouteHistory) =
            UseState(Ux14History.Empty(0));
        (Microsoft.UI.Reactor.Input.ElementRef? shellButtonRef, Action? focusShellButton) = this.UseElementFocus();
        (StudioAppearance appearance, Action<StudioAppearance>? setAppearance) =
            UseState(StudioLaunchArguments.Appearance);
        (bool ux00Pilot, Action<bool>? setUx00Pilot) = UseState(true);
        (bool ux13Pilot, Action<bool>? setUx13Pilot) = UseState(true);
        (bool waveVirtualFallback, Action<bool>? setWaveVirtualFallback) = UseState(false);
        // UX01 only changes UI composition. The accepted session and load gate live above it.
        (bool ux01Shell, Action<bool>? setUx01Shell) = UseState(true);
        (ShellLayoutState shellLayout, Action<ShellLayoutState>? setShellLayout) =
            UseState(StudioLaunchArguments.Layout);
        string L(string en, string ru) => russian ? ru : en;
        (string? toolPanel, Action<string>? setToolPanel) = UseState(
            string.IsNullOrWhiteSpace(StudioLaunchArguments.InitialToolPanel) &&
            string.IsNullOrWhiteSpace(StudioLaunchArguments.InitialProjectPath)
                ? "onboarding" : StudioLaunchArguments.InitialToolPanel);
        (bool setupGuidanceDismissed, Action<bool>? setSetupGuidanceDismissed) = UseState(false);
        UseEffect(() =>
        {
            if (ExternalToolStartupRoute.ShouldKeepInventoryOpen(
                    StudioLaunchArguments.InitialSetupGuidance, setupGuidanceDismissed, toolPanel))
                setToolPanel("inventory");
            return () => { };
        }, StudioLaunchArguments.InitialSetupGuidance ?? "(none)", setupGuidanceDismissed, toolPanel ?? "(none)");
        (StudioWaveformArtifactSelection? waveformHandoff, Action<StudioWaveformArtifactSelection?>? setWaveformHandoff) =
            UseState<StudioWaveformArtifactSelection?>(null);
        (long waveformHandoffSequence, Action<long>? setWaveformHandoffSequence) = UseState(0L);
        (StudioFormalReportArtifactSelection? formalReportSelection,
            Action<StudioFormalReportArtifactSelection?>? setFormalReportSelection) =
            UseState<StudioFormalReportArtifactSelection?>(null);
        (IReadOnlyList<RecentPublication> recent, Action<IReadOnlyList<RecentPublication>>? setRecent) =
            UseState<IReadOnlyList<RecentPublication>>(Array.Empty<RecentPublication>());
        (bool onboardingHints, Action<bool>? setOnboardingHints) =
            UseState(StudioLaunchArguments.HintsEnabled);
        (string? templatePreviewPath, Action<string?>? setTemplatePreviewPath) = UseState<string?>(null);
        (DeclaredExecutableObservation? slangSuggestion, Action<DeclaredExecutableObservation?>? setSlangSuggestion) = UseState<DeclaredExecutableObservation?>(null);
        (DeclaredExecutableObservation? veribleSuggestion, Action<DeclaredExecutableObservation?>? setVeribleSuggestion) = UseState<DeclaredExecutableObservation?>(null);
        (DeclaredExecutableObservation? yosysSuggestion, Action<DeclaredExecutableObservation?>? setYosysSuggestion) = UseState<DeclaredExecutableObservation?>(null);
        (DeclaredExecutableObservation? gtkSuggestion, Action<DeclaredExecutableObservation?>? setGtkSuggestion) = UseState<DeclaredExecutableObservation?>(null);
        (string? retireSummary, Action<string>? setRetireSummary) = UseState("Candidate comparison: NOT RUN");
        (Ux08Snapshot? ux08, Action<Ux08Snapshot?>? setUx08) = UseState<Ux08Snapshot?>(null);
        bool wide = UseBreakpoint(1200);
        bool shellWide = UseBreakpoint(1366);
        // Native WinUI theme dictionaries (including OS High Contrast) own colors.
        bool highContrast = string.Equals(UseColorScheme().ToString(), "HighContrast",
            StringComparison.OrdinalIgnoreCase);
        ElementTheme requestedTheme = highContrast ? ElementTheme.Default : appearance.Theme switch
        {
            StudioThemeChoice.Light => ElementTheme.Light,
            StudioThemeChoice.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        StudioGraphSnapshot graph = workspace?.Graph ?? _empty;
        string externalToolSnapshotIdentity = workspace is null ? "NO PROJECT" :
            workspace.ProjectPath + " | " + workspace.Project.ProjectId +
            " | revision " + navigation.SnapshotRevision;
        UseEffect(() =>
        {
            if (externalToolHost is not null &&
                (externalToolHost.AcceptedIdentity != externalToolSnapshotIdentity ||
                 snapshotWarning is not null || watcherWarning is not null || workspace is null))
            {
                externalToolHost.Dispose();
                setExternalToolHost(null);
            }
            return () => externalToolHost?.Dispose();
        }, externalToolHost, externalToolSnapshotIdentity, snapshotWarning ?? "(none)",
            watcherWarning ?? "(none)", workspace is not null);

        async Task RefreshRecentAsync()
        {
            long generation = Interlocked.Increment(ref _recentReadGeneration);
            IReadOnlyList<RecentPublication> items = await Task.Run(() => OnboardingRecentStore.Read());
            if (_loads.IsAlive && Volatile.Read(ref _recentReadGeneration) == generation)
                setRecent(items);
        }

        void OpenWelcome()
        {
            setToolPanel("onboarding");
            _ = RefreshRecentAsync();
        }

        void ToggleOnboardingHints()
        {
            bool next = !onboardingHints;
            setOnboardingHints(next);
            if (!OnboardingHintsStore.TrySave(next))
                setMessage("Hints updated for this session; local preference save unavailable.");
        }

        void SetAppearance(StudioAppearance next)
        {
            setAppearance(next);
            if (!StudioAppearanceStore.TrySave(next, out string? error))
                setMessage("Appearance updated for this session; preference save failed: " + error);
        }

        async Task OpenAsync(string candidate, bool automatic = false)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                if (!automatic && _loads.IsAlive)
                {
                    setMessage("REFUSED: select studio.project.json");
                    if (_committedProjectPath is not null)
                        setSnapshotWarning("The last load was refused. This is the previous captured snapshot; current files may differ.");
                }
                return;
            }

            WorkbenchLoadTicket? ticket;
            try
            {
                ticket = automatic ? _loads.TryBeginAutomatic() : _loads.Begin();
            }
            catch (ObjectDisposedException) { return; }
            if (ticket is null) return; // A user's deliberate import is in progress.
            setBusy(true);
            setLoadStage(automatic ? "Watcher: checking published bytes (manual load has priority)" :
                "Manual: checking manifest and published artifact integrity");
            if (_committedProjectPath is not null)
                setSnapshotWarning("A new load is in progress. The displayed snapshot is the previous capture.");
            setMessage(automatic ? "Refreshing read-only snapshot…" :
                "Loading read-only snapshot…");
            try
            {
                StudioLoadResult<StudioWorkspaceSession> loaded = await _loader.OpenAsync(candidate, ticket.Token);
                if (!_loads.IsCurrent(ticket)) return;
                if (!loaded.Success || loaded.Value is null)
                {
                    setLoadStage("REFUSED: loader did not accept a new publication");
                    setMessage("REFUSED: " + WorkbenchPreview.Text(loaded.Error, 512));
                    if (_committedProjectPath is not null)
                        setSnapshotWarning("The last load was refused. This is the previous captured snapshot; current files may differ.");
                    return;
                }

                StudioWorkspaceSession next = loaded.Value;
                setLoadStage("Building read-only UI projections from accepted candidate; cancellation still available");
                // A 100k-event candidate trace comparison must not freeze the WinUI
                // dispatcher. The aligner is bounded and checks this ticket's token.
                string summary;
                try
                {
                    summary = await Task.Run(() => DescribeRetire(next, ticket.Token), ticket.Token);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidDataException or
                    InvalidOperationException or OverflowException)
                {
                    // Candidate comparison is presentation-only: never refuse a valid publication.
                    summary = "Candidate comparison: NOT RUN / UNQUALIFIED (local alignment unavailable).";
                }
                // Build a UI-only index once, off the dispatcher. Ticket validation prevents stale publish.
                Ux03Projection projection = await Task.Run(() => Ux03Projection.Build(next), ticket.Token);
                // UX06 projection is built off the UI dispatcher, only from accepted loader data.
                TraceabilityProjection trace = await Task.Run(
                    () => TraceabilityProjection.Build(next, ticket.Token), ticket.Token);
                // UX08 is a read-only projection of the same accepted snapshot revision.
                Ux08Snapshot? ux08Projection;
                bool ux08Fallback = false;
                try
                {
                    ux08Projection = await Task.Run(() =>
                        Ux08Projection.Build(next, checked(_acceptedRevision + 1), ticket.Token), ticket.Token);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidDataException or
                    InvalidOperationException or OverflowException)
                {
                    // UX08-only failure cannot reject the admitted workspace.
                    ux08Projection = null;
                    ux08Fallback = true;
                }
                // Prepare bounded observations on the admitted capture, outside Reactor Render.
                // This projection can fail without refusing an otherwise valid project.
                EngineeringAnalyticsReport? nextAnalytics;
                try
                {
                    nextAnalytics = await Task.Run(
                        () => EngineeringAnalyticsProjection.Build(next, ticket.Token), ticket.Token);
                }
                catch (Exception ex) when (ex is InvalidDataException or OverflowException or ArgumentException)
                {
                    nextAnalytics = null; // Analytics remains NotRun; legacy views remain usable.
                }
                if (!_loads.IsCurrent(ticket)) return;

                // Commit all presentation values only for the current validated read.
                // An automatic reload must not overwrite a manifest path the user is typing.
                _committedProjectPath = next.ProjectPath;
                if (!automatic)
                {
                    _ = StudioRecentProjectStore.TryRememberValidated(next.ProjectPath);
                }
                // UX03 must update for both user imports AND watcher refreshes.
                // Do not leave an old projection bound to a newly committed session.
                setUx03Projection(projection);
                setUx03Selection(null);
                string stamp = WorkbenchLayoutStore.SnapshotStamp(next);
                long nextRevision = checked(_acceptedRevision + 1);
                WorkbenchDocuments? restored = automatic ? null :
                    WorkbenchLayoutStore.TryLoad(stamp, nextRevision, next);
                _acceptedRevision = nextRevision;
                setTraceability(trace);
                if (!automatic)
                {
                    // UI-only preferences are written only after loader acceptance.
                    _ = Task.Run(() =>
                    {
                        OnboardingRecentStore.TryRememberValidated(next.ProjectPath);
                        IReadOnlyList<RecentPublication> entries = OnboardingRecentStore.Read();
                        ReactorApp.UIDispatcher?.TryEnqueue(() =>
                        {
                            if (_loads.IsAlive) setRecent(entries);
                        });
                    });
                }
                setAnalytics(nextAnalytics);
                setWorkspace(next);
                setUx02PaletteOpen(false);
                // Accepted publications get a new navigation revision; no stale
                // back/forward entry may select an object in a different snapshot.
                setRouteHistory(Ux14History.Empty(navigation.SnapshotRevision + 1));
                // A workspace reload only invalidates a pinned side with the SAME
                // manifest path. Switching to another project must not silently
                // replace or mark unrelated pinned publications stale.
                updatePair(old =>
                {
                    ComparisonPair result = old;
                    string warning = "Workbench admitted a new revision at this manifest path; " +
                        "captured comparison side remains pinned and must be explicitly revalidated.";
                    if (old.Primary is { } primary &&
                        string.Equals(primary.ProjectPath, next.ProjectPath, StringComparison.OrdinalIgnoreCase))
                        result = result.WarnFor(primary, warning);
                    if (old.Comparison is { } comparison &&
                        string.Equals(comparison.ProjectPath, next.ProjectPath, StringComparison.OrdinalIgnoreCase))
                        result = result.WarnFor(comparison, warning);
                    return result;
                });
                setSnapshotWarning(null);
                if (!automatic) setPath(next.ProjectPath);
                updateNavigation(old =>
                {
                    WorkbenchNavigation accepted = old.ReconcileSnapshot(
                        stamp, next.Graph.Nodes.Select(n => n.Id), next.Graph.TopModuleId);
                    return restored is null ? accepted : accepted.Navigate(restored.Active.ViewKind);
                });
                updateDocuments(old => restored ?? old.Reconcile(stamp, nextRevision));
                setRetireSummary(summary);
                setUx08(ux08Projection);
                setLoadStage("Completed: new read-only snapshot accepted (not verification)");
                setMessage("Loaded " + WorkbenchPreview.Text(next.Project.Title, 256) +
                    " · bytes checked · NOT VERIFIED" +
                    (ux08Fallback ? " · UX08 unavailable (legacy read-only fallback)" : ""));
                if (!automatic && toolPanel == "onboarding")
                    setToolPanel("");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested)
            {
                // A newer manual request, explicit Cancel or unmount won the race.
                // Do NOT overwrite progress of a newer winning ticket.
            }
            catch (Exception ex)
            {
                // An unexpected loader failure must never promote a partial snapshot
                // or leak an unobserved exception from a fire-and-forget UI handler.
                if (_loads.IsCurrent(ticket))
                {
                    setLoadStage("REFUSED: no new publication was accepted");
                    setMessage("REFUSED: " + WorkbenchPreview.Text(ex.Message, 512));
                    if (_committedProjectPath is not null)
                        setSnapshotWarning("The last load failed. This is the previous captured snapshot; current files may differ.");
                }
            }
            finally
            {
                bool current = _loads.IsCurrent(ticket);
                _loads.Complete(ticket);
                if (current) setBusy(false);
            }
        }

        async Task RunUx13ChecksAsync()
        {
            try
            {
                string report = await Task.Run(Ux13ProjectionSmoke.Run);
                if (_loads.IsAlive) setMessage(report);
            }
            catch (Exception ex)
            {
                if (_loads.IsAlive)
                    setMessage("FAIL: UX13 headless check: " + WorkbenchPreview.Text(ex.Message, 200));
            }
        }

        async Task BrowseAsync()
        {
            try
            {
                string? chosen = await StudioFilePicker.PickProjectAsync();
                if (chosen is not null && _loads.IsAlive)
                    await OpenAsync(chosen);
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException
                or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                if (_loads.IsAlive)
                    setMessage("Cannot open project: " + WorkbenchPreview.Text(ex.Message, 512));
            }
        }


        void PinComparisonPrimary()
        {
            if (workspace is null || busy || snapshotWarning is not null || watcherWarning is not null)
            {
                setComparisonStatus("REFUSED: primary must be a current accepted publication, " +
                    "without active loading or stale warnings. Explicitly reload it first.");
                return;
            }
            _comparisonLoads.Cancel();
            setComparisonBusy(false);
            updatePair(old => old.PinPrimary(workspace));
            setComparisonStatus("Primary pinned; second manifest must be independently validated.");
            setToolPanel("comparison");
        }

        async Task BrowseComparisonAsync()
        {
            try
            {
                string? chosen = await StudioFilePicker.PickProjectAsync();
                if (chosen is not null && _comparisonLoads.IsAlive)
                {
                    setComparisonCandidate(chosen);
                    setComparisonStatus("Comparison selected, not yet validated.");
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException
                or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            { setComparisonStatus("Picker unavailable: " + WorkbenchPreview.Text(ex.Message, 512)); }
        }

        async Task LoadComparisonAsync()
        {
            ComparisonPair pinned = pair;
            if (pinned.Primary is null || string.IsNullOrWhiteSpace(comparisonCandidate) ||
                pinned.PrimaryWarning is not null)
            {
                setComparisonStatus("REFUSED: pin a non-stale primary and specify comparison manifest.");
                return;
            }
            WorkbenchLoadTicket ticket;
            try { ticket = _comparisonLoads.Begin(); }
            catch (ObjectDisposedException) { return; }
            setComparisonBusy(true);
            setComparisonStatus("Validating second publication; current pair retained.");
            try
            {
                StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(comparisonCandidate, ticket.Token);
                if (!_comparisonLoads.IsCurrent(ticket)) return;
                if (!loaded.Success || loaded.Value is null)
                {
                    setComparisonStatus("REFUSED: " + WorkbenchPreview.Text(loaded.Error, 512) +
                        " · old comparison retained.");
                    return;
                }
                StudioWorkspaceSession second = loaded.Value;
                ComparisonReport report = await Task.Run(() =>
                    ComparisonProjection.Build(pinned.Primary, second, ticket.Token), ticket.Token);
                if (!_comparisonLoads.IsCurrent(ticket)) return;
                updatePair(old => old.Attach(pinned.Revision, second, report));
                setComparisonStatus("Second loader validated bytes; pair accepted only if pinned revision remains current. UI-DERIVED, NOT VERIFIED.");
            }
            catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (_comparisonLoads.IsCurrent(ticket))
                    setComparisonStatus("REFUSED: " + WorkbenchPreview.Text(ex.Message, 512));
            }
            finally
            {
                bool current = _comparisonLoads.IsCurrent(ticket);
                _comparisonLoads.Complete(ticket);
                if (current) setComparisonBusy(false);
            }
        }

        void CancelComparison()
        {
            if (_comparisonLoads.Cancel())
            {
                setComparisonBusy(false);
                setComparisonStatus("Cancelled; previous accepted pair retained.");
            }
        }

        void SwapComparison()
        {
            _comparisonLoads.Cancel();
            setComparisonBusy(false);
            updatePair(old => old.Swap());
            setComparisonStatus("Sides swapped; original publication bytes unchanged.");
        }

        void ResetComparison()
        {
            _comparisonLoads.Cancel();
            setComparisonBusy(false);
            updatePair(old => old.Clear());
            setComparisonStatus("Comparison cleared; ordinary Workbench unchanged.");
        }

        void CopyComparisonSummary()
        {
            if (pair is not { Primary: { } left, Comparison: { } right, Report: { } report }) return;
            try
            {
                DataPackage data = new DataPackage();
                // A stale captured side is allowed only as an explicitly labeled
                // historical summary; it is never silently represented as current.
                data.SetText(report.ExportSummary(left, right,
                    pair.PrimaryWarning, pair.ComparisonWarning));
                Clipboard.SetContent(data);
                setComparisonStatus("Explicit UI-derived summary copied. NOT evidence.");
            }
            catch (Exception ex)
            { setComparisonStatus("Clipboard unavailable: " + WorkbenchPreview.Text(ex.Message, 512)); }
        }

        async Task OpenTemplateAsync()
        {
            try
            {
                string? selected = await StudioFilePicker.PickCircuitWeaveTemplateAsync();
                if (selected is null) return;
                setTemplatePreviewPath(selected);
                setToolPanel("template-preview");
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException
                or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            { setMessage("Не удалось открыть шаблон: " + WorkbenchPreview.Text(ex.Message, 512)); }
        }

        void Cancel()
        {
            if (!_loads.Cancel()) return;
            setBusy(false);
            setLoadStage("Cancelled: accepted snapshot retained; no replacement was committed");
            setMessage("Cancelled · last validated snapshot retained · NOT VERIFIED");
            if (_committedProjectPath is not null)
                setSnapshotWarning("The load was cancelled. This is the previous captured snapshot; current files may differ.");
        }

        // The callback carries the snapshot revision from its originating Render.
        // A delayed click on a previously rendered graph cannot select a reused ID.
        void Select(string nodeId)
        {
            if (_acceptedRevision != navigation.SnapshotRevision) return;
            // A graph selection supersedes any source/artifact-local Inspector focus.
            // Navigation.SelectNode still rejects late events from older revisions.
            setUx03Selection(null);
            updateNavigation(old => old.SelectNode(
                nodeId, graph.Nodes.Select(n => n.Id), navigation.SnapshotRevision));
        }

        // WorkbenchNavigation remains the panel/selection authority. Documents are
        // a bounded UI projection that is validated against its accepted epoch.
        bool CurrentEpoch() => _acceptedRevision == navigation.SnapshotRevision;

        void ChangeDocuments(Func<WorkbenchDocuments, WorkbenchDocuments> change)
        {
            if (!CurrentEpoch()) return;
            updateDocuments(old => change(old.Reconcile(
                navigation.WorkspaceIdentity, navigation.SnapshotRevision)));
        }

        void Activate(string panel)
        {
            if (!CurrentEpoch() || !WorkbenchNavigation.AvailablePanels.Contains(panel, StringComparer.Ordinal))
                return;
            setToolPanel(panel == "Settings" ? "settings" : "");
            updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                ? old.Navigate(panel) : old);
            ChangeDocuments(d => d.Navigate(d.View(panel)));
            setRouteHistory(routeHistory.Push(navigation.ActiveTab, panel, navigation.SnapshotRevision));
        }

        async Task<ToolCenterHostSession?> PrepareGtkWaveHostSessionAsync(
            CancellationToken token, string expectedIdentity)
        {
            if (Interlocked.CompareExchange(ref _gtkWaveSessionPreparation, 1, 0) != 0)
                throw new InvalidOperationException("GTKWave handoff session preparation is already in progress.");
            try
            {
                if (workspace is null || busy || !CurrentEpoch() ||
                    snapshotWarning is not null || watcherWarning is not null ||
                    !string.Equals(expectedIdentity, externalToolSnapshotIdentity, StringComparison.Ordinal))
                    throw new InvalidOperationException("A current accepted non-stale workspace revision is required.");
                ExternalToolStartupSettings? startup = StudioLaunchArguments.ExternalTools;
                if (startup is null || startup.Problem is not null || startup.CreatedProfile || startup.Profile is not { } profile ||
                    !profile.Tools.Any(pin => string.Equals(pin.Id, "gtkwave", StringComparison.Ordinal)) ||
                    profile.GtkWaveRuntime is not { } gtkRuntime ||
                    !gtkRuntime.FileSha256.TryGetValue("bin/gtkwave.exe", out string? runtimeExeSha) ||
                    !string.Equals(runtimeExeSha, profile.Tools.First(pin => pin.Id == "gtkwave").ExecutableSha256,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("A trusted profile with matching GTKWave executable and runtime pins is required.");
                if (externalToolHost is not null)
                {
                    if (string.Equals(externalToolHost.AcceptedIdentity, expectedIdentity, StringComparison.Ordinal))
                        return externalToolHost;
                    throw new InvalidOperationException("A different workspace host session is still active.");
                }

                // The synchronous factory only validates trusted local configuration and creates a
                // host-owned workspace directory; it never inspects a project path or starts a tool.
                ToolCenterHostSession created = await Task.Run(
                    () => ToolCenterHostSession.Create(startup, expectedIdentity));
                if (token.IsCancellationRequested || !_loads.IsAlive || workspace is null || busy ||
                    !CurrentEpoch() || snapshotWarning is not null || watcherWarning is not null ||
                    !string.Equals(expectedIdentity, externalToolSnapshotIdentity, StringComparison.Ordinal))
                {
                    created.Dispose();
                    if (token.IsCancellationRequested) throw new OperationCanceledException(token);
                    return null;
                }
                setExternalToolHost(created);
                return created;
            }
            finally { Interlocked.Exchange(ref _gtkWaveSessionPreparation, 0); }
        }
        // UX06 breadcrumbs may request a panel transition only for their originating
        // accepted revision. Activate retains existing documents/history semantics.
        void ActivateBoundPanel(string panel, long expectedRevision)
        {
            if (navigation.SnapshotRevision != expectedRevision) return;
            Activate(panel); // includes CurrentEpoch() and reducer snapshot guards
        }
        void OpenToolCenterBound(long expectedRevision)
        {
            if (!ToolCenterProjection.MayOpenFromWorkspace(expectedRevision,
                    navigation.SnapshotRevision, CurrentEpoch(),
                    snapshotWarning is not null || watcherWarning is not null,
                    workspace is not null, busy)) return;
            setToolPanel("catalog");
        }
        void CloseUx14Panel()
        {
            setToolPanel("");
            focusShellButton();
        }
        void Travel(bool backwards)
        {
            if (!CurrentEpoch()) return;
            if (ux02Pilot) { BackForward(!backwards); return; }
            (Ux14History? next, string? destination) = routeHistory.Travel(
                navigation.ActiveTab, navigation.SnapshotRevision, backwards);
            if (destination is null) return;
            setRouteHistory(next);
            setToolPanel("");
            updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                ? old.Navigate(destination) : old);
        }
        void NextTab()
        {
            if (!CurrentEpoch()) return;
            if (ux02Pilot) { CycleMru(false); return; }
            if (navigation.Tabs.Count < 2) return;
            int index = -1;
            for (int i = 0; i < navigation.Tabs.Count; i++)
                if (string.Equals(navigation.ActiveTab, navigation.Tabs[i], StringComparison.Ordinal))
                    index = i;
            Activate(navigation.Tabs[(index + 1) % navigation.Tabs.Count]);
        }
        void ActivateDocument(WorkbenchDocumentKey key)
        {
            if (!CurrentEpoch() || !key.IsCurrent(navigation.WorkspaceIdentity, navigation.SnapshotRevision) ||
                (key.SelectionId is not null && !graph.Nodes.Any(n => n.Id == key.SelectionId)) ||
                (key.ArtifactId is not null && (workspace is null ||
                    !workspace.Artifacts.Any(a => a.Artifact.Id == key.ArtifactId &&
                        WorkbenchArtifactViews.IsCompatible(key.ViewKind, a.Artifact.Kind) &&
                        string.Equals(a.ActualSha256, key.ArtifactSha256, StringComparison.OrdinalIgnoreCase)))))
                return;
            setToolPanel(key.ViewKind == "Settings" ? "settings" : "");
            updateNavigation(old =>
            {
                if (old.SnapshotRevision != navigation.SnapshotRevision) return old;
                WorkbenchNavigation result = key.SelectionId is null ? old :
                    old.SelectNode(key.SelectionId, graph.Nodes.Select(n => n.Id),
                        navigation.SnapshotRevision);
                return result.Navigate(key.ViewKind);
            });
            ChangeDocuments(d => d.Activate(key));
        }

        void OpenArtifactDocument(WorkbenchDocumentKey key)
        {
            if (!CurrentEpoch() || workspace is null || !key.IsCurrent(
                navigation.WorkspaceIdentity, navigation.SnapshotRevision) ||
                !workspace.Artifacts.Any(a => a.Artifact.Id == key.ArtifactId &&
                    WorkbenchArtifactViews.IsCompatible(key.ViewKind, a.Artifact.Kind) &&
                    string.Equals(a.ActualSha256, key.ArtifactSha256, StringComparison.OrdinalIgnoreCase)))
                return;
            setToolPanel(key.ViewKind == "Settings" ? "settings" : "");
            updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                ? old.Navigate(key.ViewKind) : old);
            ChangeDocuments(d => d.Navigate(key));
        }

        void BackForward(bool forward)
        {
            if (!CurrentEpoch()) return;
            WorkbenchDocuments next = forward ? safeDocuments.GoForward() : safeDocuments.GoBack();
            if (next.Active == safeDocuments.Active) return;
            setToolPanel(next.Active.ViewKind == "Settings" ? "settings" : "");
            updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                ? old.Navigate(next.Active.ViewKind) : old);
            ChangeDocuments(_ => next);
        }

        void CycleMru(bool reverse)
        {
            if (!CurrentEpoch()) return;
            WorkbenchDocuments next = safeDocuments.CycleMru(reverse);
            if (next.Active == safeDocuments.Active) return;
            setToolPanel(next.Active.ViewKind == "Settings" ? "settings" : "");
            updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                ? old.Navigate(next.Active.ViewKind) : old);
            ChangeDocuments(_ => next);
        }

        void CloseDocument(WorkbenchDocumentKey key)
        {
            if (!CurrentEpoch()) return;
            WorkbenchDocuments next = safeDocuments.Close(key);
            ChangeDocuments(_ => next);
            if (next.Active != safeDocuments.Active)
            {
                setToolPanel(next.Active.ViewKind == "Settings" ? "settings" : "");
                updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                    ? old.Navigate(next.Active.ViewKind) : old);
            }
            // The single-panel WorkbenchNavigation tab list remains consistent
            // when the last document of a view is closed; artifact tabs may share
            // the same panel kind, so close that panel only when no copy remains.
            if (safeDocuments.Tabs.Any(t => t.Key == key) &&
                !next.Tabs.Any(t => t.Key.ViewKind == key.ViewKind))
                updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                    ? old.Close(key.ViewKind).Navigate(next.Active.ViewKind) : old);
        }


        void CommitShellLayout(ShellLayoutState next)
        {
            setShellLayout(next);
            if (!ShellLayoutStore.TrySave(next, out string? error))
                setMessage("Layout updated in memory; preference save failed: " + error);
        }

        bool focusable = string.IsNullOrEmpty(toolPanel) &&
            (navigation.ActiveTab is "HWIR Graph" or "SystemVerilog" or "Waveforms");
        // Ignore focus state for tool panes or any unsupported view, including
        // asynchronous wizard actions. Clear that stale state after commit.
        ShellLayoutState presentedLayout = shellLayout.Focused && !focusable
            ? shellLayout.Restore() : shellLayout;
        UseEffect(() =>
        {
            if (shellLayout.Focused && !focusable)
                setShellLayout(shellLayout.Restore());
        }, shellLayout.Focused, focusable);

        void ApplyShellPreset(ShellPreset preset)
        {
            if (preset == ShellPreset.Fullscreen && !focusable && !shellLayout.Focused)
                return;
            CommitShellLayout(shellLayout.Apply(preset));
            if (preset == ShellPreset.Waveform) Activate("Waveforms");
            else if (preset == ShellPreset.Verification) Activate("Verification");
        }

        void OpenImportWizard()
        {
            ImportWizardWindow.OpenTemplateInStudio = templatePath =>
            {
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    setTemplatePreviewPath(templatePath);
                    setToolPanel("template-preview");
                });
            };
            ReactorWindow wizard = ReactorApp.OpenWindow(new WindowSpec
            {
                Title = "CircuitWeave · Импорт исходников",
                Width = 980,
                Height = 760,
                MinWidth = 680,
                MinHeight = 520
            }, () => string.Equals(Environment.GetEnvironmentVariable("CW_STUDIO_UX12_LEGACY"), "1",
                    StringComparison.Ordinal)
                ? (Component)new LegacyImportWizardWindow() : new ImportWizardWindow());
            ImportWizardWindow.OwnerWindow = wizard.NativeWindow;
            wizard.Activate();
        }

        UseEffect(() =>
        {
            _ = RefreshRecentAsync();
            if (StudioLaunchArguments.InitialProjectPath is { Length: > 0 } initial)
                _ = OpenAsync(initial);
            return () => { _loads.Dispose(); _comparisonLoads.Dispose(); };
        }, Array.Empty<object>());

        // The watcher is scoped to the committed project and effect lifetime.
        // Debounce filesystem bursts and dismiss queued callbacks from old projects.
        UseEffect(() =>
        {
            if (!autoRefresh || workspace is null) { setWatcherWarning(null); return () => { }; }
            int active = 1;
            Timer? timer = null;
            StudioProjectWatcher? watcher = null;
            try
            {
                string committedPath = workspace.ProjectPath;
                timer = new Timer(_ =>
                {
                    ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    {
                        if (Volatile.Read(ref active) == 1 &&
                            string.Equals(_committedProjectPath, committedPath,
                                StringComparison.OrdinalIgnoreCase))
                            _ = OpenAsync(committedPath, automatic: true);
                    });
                }, null, Timeout.Infinite, Timeout.Infinite);
                watcher = new StudioProjectWatcher(committedPath);
                watcher.ArtifactsChanged += (_, _) =>
                {
                    if (Volatile.Read(ref active) != 1) return;
                    try { timer.Change(350, Timeout.Infinite); }
                    catch (ObjectDisposedException) { /* effect already unmounted */ }
                };
                setWatcherWarning(null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or ArgumentException)
            {
                setMessage("Auto-refresh unavailable: " + WorkbenchPreview.Text(ex.Message, 512));
                setWatcherWarning("Auto-refresh is unavailable. This captured snapshot may differ from current files.");
            }

            return () =>
            {
                Interlocked.Exchange(ref active, 0);
                watcher?.Dispose();
                timer?.Dispose();
            };
        }, workspace?.ProjectPath, autoRefresh);

        // Persist only presentation preferences, outside Render, and only when
        // they belong to the currently accepted (not pending/failed) snapshot.
        UseEffect(() =>
        {
            if (workspace is not null && CurrentEpoch() &&
                documents.SnapshotRevision == navigation.SnapshotRevision &&
                string.Equals(documents.WorkspaceIdentity, navigation.WorkspaceIdentity,
                    StringComparison.Ordinal))
                _ = WorkbenchLayoutStore.TrySave(documents);
            return () => { };
        }, documents, navigation.SnapshotRevision, workspace?.ProjectPath);


        // Separate watcher lifetime: never auto-replace either comparison session.
        UseEffect(() =>
        {
            int active = 1;
            List<StudioProjectWatcher> watchers = new List<StudioProjectWatcher>();
            foreach (StudioWorkspaceSession? captured in new[] { pair.Primary, pair.Comparison })
            {
                if (captured is null) continue;
                try
                {
                    StudioProjectWatcher watcher = new StudioProjectWatcher(captured.ProjectPath);
                    void MarkStale(string message) =>
                        ReactorApp.UIDispatcher?.TryEnqueue(() =>
                        {
                            if (Volatile.Read(ref active) == 1)
                                updatePair(old => old.WarnFor(captured, message));
                        });
                    watcher.ArtifactsChanged += (_, _) =>
                        MarkStale("STALE: published manifest pointer changed; " +
                            "captured side must be explicitly revalidated.");
                    watcher.Faulted += (_, error) =>
                        MarkStale("STALE: watcher fault/overflow. " +
                            WorkbenchPreview.Text(error.Diagnostic, 160));
                    watchers.Add(watcher);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                { updatePair(old => old.WarnFor(captured, "Watcher unavailable: " + WorkbenchPreview.Text(ex.Message, 120))); }
            }
            return () =>
            {
                Interlocked.Exchange(ref active, 0);
                foreach (StudioProjectWatcher watcher in watchers) watcher.Dispose();
            };
        }, pair.Revision);

        BorderElement toolbar = Border(VStack(8,
            HStack(12,
                TextBlock("CircuitWeave").Bold().FontFamily(StudioDesignTokens.ShellFont)
                    .FontSize(StudioDesignTokens.HeaderFontSize),
                TextBlock("STUDIO  /  " + (workspace is null ? L("NO PROJECT", "НЕТ ПРОЕКТА") : WorkbenchPreview.Text(workspace.Project.Title, 40)))
                    .FontSize(12).Opacity(0.65),
                Button("Welcome", OpenWelcome).AutomationName("Open task oriented welcome screen"),
                Button("Compare", () => setToolPanel("comparison")).AutomationName("Open UX15 comparison"),
                Button(L("File", "Файл"), () => setToolPanel("menu-file"))
                    .AutomationName(L("File menu", "Меню Файл")).MinHeight(40).Ref(shellButtonRef),
                Button(L("Edit", "Правка"), () => setToolPanel("menu-edit"))
                    .AutomationName(L("Edit menu", "Меню Правка")).MinHeight(40),
                Button(L("View", "Вид"), () => setToolPanel("menu-view"))
                    .AutomationName(L("View menu", "Меню Вид")).MinHeight(40),
                Button(L("Modules", "Модули"), () => setToolPanel("menu-modules"))
                    .AutomationName(L("Module menu", "Меню Модули")).MinHeight(40),
                Button(L("Tools", "Инструменты"), () => setToolPanel("catalog"))
                    .AutomationName(L("Tool catalog, no automatic launch", "Каталог инструментов, без автоматического запуска")).MinHeight(40),
                Button(L("Help", "Справка"), () => setToolPanel("menu-help"))
                    .AutomationName(L("Help and keyboard shortcuts", "Справка и сочетания клавиш")).MinHeight(40),
#if DEBUG
                Button("QA Lab", () => setToolPanel("ux18-qa-lab"))
                    .AutomationName("Open UX18 developer QA lab"),
#endif
                StudioVisuals.Status(workspace is null ? StudioDisplayStatus.NoProject :
                    snapshotWarning is not null || watcherWarning is not null ? StudioDisplayStatus.Stale :
                    StudioDisplayStatus.StructuralOnly, russian),
                TextBlock(busy ? L("Loading · previous snapshot retained", "Загрузка · прежний снимок сохранён") :
                    L("Read-only", "Только чтение")).FontSize(12)),
            busy ? StudioVisuals.Loading(L("Reading candidate snapshot; accepted view remains visible",
                "Чтение нового снимка; принятый снимок остаётся видимым"), appearance.ReduceMotion) : Empty()
        )).Padding(10).Background(Theme.LayerFill);

        bool ux03Ready = ux03Pilot && ux03Projection?.BelongsTo(workspace) == true;
        Element explorer = workspace is null
            ? StudioVisuals.EmptyState(StudioDisplayStatus.NoProject, "No project loaded",
                "Explorer shows only imported compiler artifacts.")
            : ux03Ready
                ? Component<Ux03Explorer, Ux03ExplorerProps>(new(
                    ux03Projection!, workspace, navigation.SnapshotRevision, ux03Selection,
                    navigation.SelectedNodeId, selected => setUx03Selection(selected), Select))
                : Component<WorkbenchExplorer, WorkbenchExplorerProps>(
                    new(graph, workspace, navigation.SelectedNodeId, Select, appearance.Density, ux00Pilot));
        Element inspector = workspace is null
            ? StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact, "No source origin",
                "No project has passed read-only artifact validation.")
            : ux03Ready
                ? Component<Ux03Inspector, Ux03InspectorProps>(new(
                    ux03Projection!, workspace, navigation.SnapshotRevision, ux03Selection,
                    navigation.SelectedNodeId, Select))
                : Component<WorkbenchInspector, WorkbenchInspectorProps>(
                    new(graph, workspace, navigation.SelectedNodeId, appearance.Density, ux00Pilot));
#if DEBUG
        Element main = toolPanel == "ux18-qa-lab" ? Component<Ux18QaLab>() :
#else
        Element main =
#endif
        toolPanel == "onboarding"
            ? Component<OnboardingPanel, OnboardingPanelProps>(new(
                OnboardingFacts.From(workspace,
                    snapshotWarning is not null || watcherWarning is not null,
                    StudioLaunchArguments.ExternalTools),
                workspace, StudioLaunchArguments.ExternalTools,
                recent, busy, loadStage, message, () => _ = BrowseAsync(),
                recentPath => _ = OpenAsync(recentPath),
                () => _ = OpenTemplateAsync(), () => setToolPanel("inventory"),
                OpenImportWizard, Cancel, Activate, () => _ = RefreshRecentAsync(),
                () => setToolPanel(""), onboardingHints, ToggleOnboardingHints))
                .WithKey((workspace?.ProjectPath ?? "NO PROJECT") + "|" + navigation.SnapshotRevision)
            :
        toolPanel is "ux14-quick-open" or "ux14-commands" or "ux14-find"
            ? Component<Ux14PalettePanel, Ux14PaletteProps>(new(
                toolPanel == "ux14-quick-open" ? Ux14PanelMode.QuickOpen :
                    toolPanel == "ux14-commands" ? Ux14PanelMode.Commands : Ux14PanelMode.Find,
                russian, graph, navigation.ActiveTab, Activate, Select,
                () => { setToolPanel(""); _ = BrowseAsync(); },
                () => setToolPanel("settings"),
                () => updateNavigation(n => n.ShowExplorer(!n.ExplorerVisible)),
                () => updateNavigation(n => n.ShowInspector(!n.InspectorVisible)),
                CloseUx14Panel)) :
        toolPanel == "menu-file" ? ScrollView(VStack(12,
            TextBlock("File").Bold().FontSize(26),
            Button("Open project…", () => _ = BrowseAsync()),
            HStack(8, TextBox(path, setPath, placeholderText: "Path to studio.project.json").Width(wide ? 520 : 280).AutomationName("Project manifest path"),
                Button("Open", () => _ = OpenAsync(path))),
            Button("Refresh project", () => _ = OpenAsync(workspace?.ProjectPath ?? path)),
            Button("Cancel load", Cancel).IsEnabled(busy),
            Button("Compare two publications…", () => setToolPanel("comparison")),
            Button("Import C# processor…", OpenImportWizard),
            Button("Open template…", () => _ = OpenTemplateAsync()),
            Button("Project workspace", () => setToolPanel(""))
        ).Padding(24)) :
        toolPanel == "menu-edit" ? ScrollView(VStack(12,
            TextBlock("Edit").Bold().FontSize(26),
            Button("Settings…", () => setToolPanel("settings")),
            Button("Workspace configuration…", () => setToolPanel("inventory"))
        ).Padding(24)) :
        toolPanel == "menu-view" ? ScrollView(VStack(8,
            TextBlock("View").Bold().FontSize(26),
            Button((ux01Shell ? shellLayout.ExplorerVisible : navigation.ExplorerVisible) ? "Hide Project Explorer" : "Show Project Explorer", () =>
            {
                if (ux01Shell) CommitShellLayout(shellLayout with { ExplorerVisible = !shellLayout.ExplorerVisible });
                else updateNavigation(n => n.ShowExplorer(!n.ExplorerVisible));
            }),
            Button((ux01Shell ? shellLayout.InspectorVisible : navigation.InspectorVisible) ? "Hide Inspector" : "Show Inspector", () =>
            {
                if (ux01Shell) CommitShellLayout(shellLayout with { InspectorVisible = !shellLayout.InspectorVisible });
                else updateNavigation(n => n.ShowInspector(!n.InspectorVisible));
            }),
            Button(ux03Pilot ? "Use legacy Explorer / Inspector" : "Use UX03 Explorer / Inspector",
                () => setUx03Pilot(!ux03Pilot))
                .AutomationName("Toggle UX03 Explorer Inspector and legacy fallback"),
            Button("Compare two publications", () => setToolPanel("comparison")),
            TextBlock("Open panels").Bold(),
            ForEach(WorkbenchNavigation.AvailablePanels.Where(name => name != "Settings"), name =>
                Button((navigation.ActiveTab == name ? "Active: " : "") + name, () => Activate(name)).WithKey(name))
        ).Padding(24)) :
        toolPanel == "menu-modules" ? ScrollView(VStack(10,
            TextBlock("Modules").Bold().FontSize(26),
            HStack(8, StudioVisuals.Status(workspace is null ? StudioDisplayStatus.NoProject :
                StudioDisplayStatus.StructuralOnly, russian),
                Button("Project", () => setToolPanel(""))),
            HStack(8, StudioVisuals.Status(workspace is null ? StudioDisplayStatus.NoArtifact :
                StudioDisplayStatus.StructuralOnly, russian),
                Button("HWIR metadata", () => Activate("HWIR Graph"))),
            HStack(8, StudioVisuals.Status(StudioLaunchArguments.ExternalTools?.Problem is not null ?
                StudioDisplayStatus.Error :
                StudioLaunchArguments.ExternalTools?.Profile?.Tools.Count > 0 ?
                    StudioDisplayStatus.Unqualified : StudioDisplayStatus.NotRun, russian),
                Button("Tool configuration (not proof)", () => setToolPanel("inventory"))),
            HStack(8, StudioVisuals.Status(StudioDisplayStatus.NotRun, russian),
                Button("Independent verification", () => Activate("Verification"))),
            Button("Details…", () => setToolPanel("inventory"))
        ).Padding(24)) :
        toolPanel == "menu-help" ? ScrollView(VStack(10,
            TextBlock(L("Help", "Справка")).Bold().FontSize(26),
            TextBlock(L("CircuitWeave Studio · read-only artifact workbench. Structural views do not prove hardware correctness.",
                "CircuitWeave Studio · среда просмотра только для чтения. Структура не доказывает корректность оборудования.")),
            Button("Welcome, guided workflows and terms", OpenWelcome),
            TextBlock("Ctrl+P · " + L("Quick Open", "Быстрый переход")),
            TextBlock("Ctrl+Shift+P · " + L("UI commands", "Команды интерфейса")),
            TextBlock("Ctrl+F · " + L("Find in Architecture / HWIR Graph", "Поиск в Архитектуре / графе HWIR")),
            TextBlock("Ctrl+Tab · " + L("Next open view", "Следующее открытое представление")),
            TextBlock("Alt+Left / Alt+Right · " + L("Back / Forward (current snapshot)", "Назад / Вперёд (текущий снимок)")),
            TextBlock("F12 · " + L("Definition: disabled unless an exact jump target exists", "Определение: недоступно без точной цели перехода")),
            TextBlock("Escape · " + L("Close panel / cancel load", "Закрыть панель / отменить загрузку")),
            TextBlock(L("Tab and Shift+Tab follow the native control order; no focus trap.",
                "Tab и Shift+Tab следуют стандартному порядку элементов; захват фокуса отключён."))
        ).Padding(24)) :
        toolPanel == "settings" ? ScrollView(VStack(16,
            TextBlock(L("Settings", "Настройки")).Bold().FontSize(26),
            TextBlock(L("Workspace preferences", "Рабочее пространство")).Bold().FontSize(17),
            TextBlock(L("Appearance is UI-only. Windows High Contrast overrides the selected theme.",
                "Оформление меняет только UI. Высокая контрастность Windows имеет приоритет.")),
            TextBlock(L("Theme", "Тема")).Bold(),
            HStack(8,
                Button((appearance.Theme == StudioThemeChoice.System ? "Selected: " : "") + "System",
                    () => SetAppearance(appearance with { Theme = StudioThemeChoice.System }))
                    .AutomationName("Use Windows system theme"),
                Button((appearance.Theme == StudioThemeChoice.Light ? "Selected: " : "") + "Light",
                    () => SetAppearance(appearance with { Theme = StudioThemeChoice.Light }))
                    .AutomationName("Use light theme"),
                Button((appearance.Theme == StudioThemeChoice.Dark ? "Selected: " : "") + "Dark",
                    () => SetAppearance(appearance with { Theme = StudioThemeChoice.Dark }))
                    .AutomationName("Use dark theme")),
            TextBlock(L("Layout density (font size and touch targets are preserved)", "Плотность компоновки (размеры шрифта и цели нажатия сохраняются)")).Bold(),
            HStack(8,
                Button((appearance.Density == StudioDensity.Comfortable ? "Selected: " : "") + "Comfortable",
                    () => SetAppearance(appearance with { Density = StudioDensity.Comfortable }))
                    .AutomationName("Comfortable layout density"),
                Button((appearance.Density == StudioDensity.Balanced ? "Selected: " : "") + "Balanced",
                    () => SetAppearance(appearance with { Density = StudioDensity.Balanced }))
                    .AutomationName("Balanced layout density"),
                Button((appearance.Density == StudioDensity.Compact ? "Selected: " : "") + "Compact",
                    () => SetAppearance(appearance with { Density = StudioDensity.Compact }))
                    .AutomationName("Compact layout density")),
            TextBlock(L("UX01 Engineering Shell / legacy fallback", "UX01 оболочка / прежний интерфейс")).Bold(),
            Button(ux01Shell ? "Use legacy shell" : "Enable UX01 engineering shell",
                () => setUx01Shell(!ux01Shell))
                .AutomationName("Toggle UX01 engineering shell and legacy fallback"),
            TextBlock("Legacy shell retains the previous layout. No snapshot is reloaded."),
            TextBlock(L("UX02 navigation / legacy fallback", "Навигация UX02 / прежний интерфейс")).Bold(),
            Button(ux02Pilot ? "Use legacy navigation buttons" : "Enable native navigation and tabs",
                () => setUx02Pilot(!ux02Pilot))
                .AutomationName("Toggle UX02 native navigation and legacy fallback"),
            TextBlock("Navigation toggle is UI-only; the accepted snapshot and tools are unchanged."),
            TextBlock(L("Monospace font for decoded code/IDs (UI-only)",
                "Моноширинный шрифт для кода/ID (только UI)")).Bold(),
            HStack(8,
                Button((appearance.CodeFont == "Cascadia Mono" ? "● " : "") + "Cascadia Mono",
                    () => SetAppearance(appearance with { CodeFont = "Cascadia Mono" }))
                    .AutomationName(L("Use Cascadia Mono for code preview", "Шрифт Cascadia Mono для кода")).MinHeight(40),
                Button((appearance.CodeFont == "Consolas" ? "● " : "") + "Consolas",
                    () => SetAppearance(appearance with { CodeFont = "Consolas" }))
                    .AutomationName(L("Use Consolas for code preview", "Шрифт Consolas для кода")).MinHeight(40)),
            HStack(8,
                Button(L("Decrease code font", "Уменьшить шрифт кода"),
                    () => SetAppearance(appearance with { CodeSize = Math.Max(12, appearance.CodeSize - 1) }))
                    .IsEnabled(appearance.CodeSize > 12).MinHeight(40),
                TextBlock(appearance.CodeSize.ToString() + " DIP").AutomationName(
                    L("Code font size ", "Размер шрифта кода ") + appearance.CodeSize + " DIP"),
                Button(L("Increase code font", "Увеличить шрифт кода"),
                    () => SetAppearance(appearance with { CodeSize = Math.Min(24, appearance.CodeSize + 1) }))
                    .IsEnabled(appearance.CodeSize < 24).MinHeight(40)),
            Button((appearance.ReduceMotion ? "☑ " : "☐ ") +
                L("Reduce non-essential motion", "Уменьшить необязательные анимации"),
                () => SetAppearance(appearance with { ReduceMotion = !appearance.ReduceMotion }))
                .AutomationName(L("Reduce motion preference, no optional Studio animation is started",
                    "Настройка уменьшения анимаций; Studio не запускает необязательные анимации"))
                .MinHeight(40),
            TextBlock(L("The current shell does not use optional animations. Windows animation policy remains authoritative.",
                "В текущей оболочке нет необязательных анимаций. Системная политика Windows имеет приоритет.")),
            TextBlock(L("UX00 pilot / legacy fallback", "Пилот UX00 / прежний интерфейс")).Bold(),
            Button(ux00Pilot ? L("Switch to legacy content layout", "Вернуть прежнюю компоновку") :
                L("Enable UX00 content pilot", "Включить пилот UX00"),
                () => setUx00Pilot(!ux00Pilot))
                .AutomationName("Toggle UX00 Workbench content pilot and legacy fallback"),
            TextBlock(L("Only the content view is toggled. Snapshot data and load gate are untouched.",
                "Переключается только представление; снимок и защита загрузки не изменяются.")),
            TextBlock("UX13 large-data virtualization / legacy fallback").Bold(),
            Button(ux13Pilot ? "Use legacy large-data panels" : "Enable virtualized large-data panels",
                () => setUx13Pilot(!ux13Pilot))
                .AutomationName("Toggle UX13 virtualized workbench and legacy fallback"),
            Button("Run UX13 headless projection checks", () => _ = RunUx13ChecksAsync())
                .AutomationName("Test UX13 stale revision, local search and 10000 UI rows"),
            TextBlock("UX13 uses bounded active-view indexes and a finite VirtualList. " +
                "This button is not a Windows UI, recycling or performance benchmark.").Opacity(0.7),
            TextBlock(L("Language / Язык", "Язык / Language")),
            HStack(8, Button((!russian ? "Selected: " : "") + "English", () => setRussian(false))
                    .AutomationName("English shell language"),
                Button((russian ? "Selected: " : "") + "Русский", () => setRussian(true))
                    .AutomationName("Russian shell language")),
            TextBlock(L("The shell language changes immediately. Artifact contents and tool panels keep their original language.", "Язык оболочки меняется сразу. Содержимое артефактов и панели инструментов остаются на исходном языке.")).Opacity(0.7),
            Button((autoRefresh ? "Enabled: " : "Disabled: ") + L("Automatically refresh project", "Автоматически обновлять проект"), () => setAutoRefresh(!autoRefresh))
                .AutomationName("Toggle automatic read-only snapshot refresh"),
            Button(L("← Back to project", "← К проекту"), () => setToolPanel(""))
        ).Padding(24)) :
            toolPanel == "catalog" ? Component<ToolCenterPanel, ToolCenterPanelProps>(
                new(StudioLaunchArguments.ExternalTools,
                    graph, workspace?.ProjectPath,
                    externalToolSnapshotIdentity,
                    snapshotWarning ?? watcherWarning,
                    workspace is not null, busy, externalToolHost, host => setExternalToolHost(host),
                    panel => setToolPanel(panel),
                    () =>
                    {
                        setToolPanel("");
                        updateNavigation(old => old.SnapshotRevision == navigation.SnapshotRevision
                            ? old.Navigate("Physical") : old);
                    },
                    () => setToolPanel("")))
                .WithKey((workspace?.ProjectPath ?? "NO PROJECT") + "|" + navigation.SnapshotRevision) :
            toolPanel == "catalog-legacy" ? ScrollView(VStack(16,
                TextBlock(L("Tools & integrations", "Инструменты и интеграции")).Bold().FontSize(26),
                TextBlock(L("Open an integration to inspect its configuration or run its supported action.", "Откройте интеграцию для настройки и доступных действий.")).Opacity(0.7),
                TextBlock(L("HDL & design", "HDL и проектирование")).Bold().FontSize(17),
                VStack(StudioDesignTokens.RowGap(appearance.Density),
                    StudioVisuals.IconAction("\uE721", "HDL diagnostics", () => setToolPanel("diagnostics")),
                    StudioVisuals.IconAction("\uE8B7", "HDL definitions", () => setToolPanel("definitions")),
                    StudioVisuals.IconAction("\uE8A5", "Yosys netlist", () => setToolPanel("yosys"))),
                TextBlock(L("Analysis & verification", "Анализ и проверка")).Bold().FontSize(17),
                VStack(StudioDesignTokens.RowGap(appearance.Density),
                    StudioVisuals.IconAction("\uE9CE", "Waveform viewer", () => setToolPanel("waveviewer")),
                    StudioVisuals.IconAction("\uE8D4", "Formal candidate report", () => setToolPanel("formal")),
                    StudioVisuals.IconAction("\uE8B7", "IP binding", () => setToolPanel("ipbinding")),
                    StudioVisuals.IconAction("\uE8B7", "CSR receipt", () => setToolPanel("csrreceipt"))),
                TextBlock(L("Sources & environment", "Исходники и окружение")).Bold().FontSize(17),
                VStack(StudioDesignTokens.RowGap(appearance.Density),
                    StudioVisuals.IconAction("\uE8B7", "SystemRDL", () => setToolPanel("systemrdl")),
                    StudioVisuals.IconAction("\uE8B7", "PeakRDL", () => setToolPanel("peakrdl")),
                    StudioVisuals.IconAction("\uE8B7", "FuseSoC", () => setToolPanel("fusesoc")),
                    StudioVisuals.IconAction("\uE713", "Python runtime", () => setToolPanel("python"))),
                StudioVisuals.IconAction("\uE713",
                    L("Tool inventory and configuration", "Инвентаризация и настройка инструментов"),
                    () => setToolPanel("inventory")),
                Button(L("← Back to project", "← К проекту"), () => setToolPanel(""))
            ).Padding(24)) :
            toolPanel == "comparison" ? Component<ComparisonPanel, ComparisonPanelProps>(
                 new(pair, comparisonCandidate, setComparisonCandidate, comparisonBusy, comparisonStatus,
                     PinComparisonPrimary, () => _ = BrowseComparisonAsync(),
                     () => _ = LoadComparisonAsync(), CancelComparison, SwapComparison,
                     ResetComparison, CopyComparisonSummary,
                     (onPrimary, nodeId, paired, revision) =>
                         updatePair(old => old.Select(onPrimary, nodeId, paired, revision)),
                      (onPrimary, artifactId, revision) =>
                          updatePair(old => old.SelectCode(onPrimary, artifactId, revision)))) :
            toolPanel == "template-preview" ? Component<TemplatePreviewPanel, TemplatePreviewPanelProps>(
                new(templatePreviewPath ?? "", () => setToolPanel(""), selectedPath => setTemplatePreviewPath(selectedPath))) :
            toolPanel == "python" ? Component<PythonRuntimePanel, PythonRuntimePanelProps>(new(
                StudioLaunchArguments.ExternalTools?.Declarations.FirstOrDefault(x =>
                    string.Equals(x.Id, "python-eda", StringComparison.OrdinalIgnoreCase)))) :
            toolPanel == "systemrdl" ? Component<SystemRdlSourcePanel>() :
            toolPanel == "peakrdl" ? Component<PeakRdlDumpPanel>() :
            toolPanel == "fusesoc" ? Component<FuseSocCorePanel>() :
            toolPanel == "bender" ? Component<BenderManifestPanel>() :
            toolPanel == "edalize" ? Component<EdalizeConfigPanel>() :
            toolPanel == "inventory" ? Component<InstallationReportPanel, InstallationReportPanelProps>(
            new(suggestion => { setSlangSuggestion(suggestion); setToolPanel("definitions"); },
                suggestion => { setVeribleSuggestion(suggestion); setToolPanel("diagnostics"); },
                suggestion => { setYosysSuggestion(suggestion); setToolPanel("yosys"); },
                suggestion => { setGtkSuggestion(suggestion); setToolPanel("waveviewer"); },
                StudioLaunchArguments.ExternalTools,
                StudioLaunchArguments.InitialSetupGuidance,
                () =>
                {
                    setSetupGuidanceDismissed(true);
                    setToolPanel("");
                })) :
            toolPanel == "ipbinding" ? Component<IpBindingExamplePanel>() :
            toolPanel == "csrreceipt" ? Component<CsrAccessReceiptPanel, CsrAccessReceiptPanelProps>(new(workspace)) :
            toolPanel is "formal" or "formal-eqy" or "formal-mcy"
                ? Component<FormalReportPanel, FormalReportPanelProps>(
                    new(ToolCenterProjection.FormalToolForWorkflow(toolPanel), formalReportSelection,
                        workspace, navigation.SnapshotRevision, snapshotWarning ?? watcherWarning))
                    .WithKey(toolPanel + "|" + formalReportSelection?.ArtifactId + "|" +
                        formalReportSelection?.Sha256 + "|" + navigation.SnapshotRevision) :
            toolPanel == "waveviewer" ? Component<WaveformViewerPreviewPanel, WaveformViewerPreviewPanelProps>(
                new(gtkSuggestion,
                    StudioLaunchArguments.ExternalTools?.Profile?.Tools.FirstOrDefault(x => x.Id == "gtkwave"),
                    StudioLaunchArguments.ExternalTools?.Profile?.GtkWaveRuntime,
                    workspace, externalToolHost, externalToolSnapshotIdentity, waveformHandoff,
                    token => PrepareGtkWaveHostSessionAsync(token, externalToolSnapshotIdentity)))
                    .WithKey($"{externalToolSnapshotIdentity}|{waveformHandoffSequence}") :
            toolPanel == "yosys" ? Component<YosysNetlistPanel, YosysNetlistPanelProps>(new(yosysSuggestion,
                StudioLaunchArguments.ExternalTools?.Profile?.Tools.FirstOrDefault(x => x.Id == "oss-cad-suite"),
                StudioLaunchArguments.ExternalTools?.Profile?.YosysRuntime)) :
            toolPanel == "definitions" ? Component<SlangDefinitionPanel, SlangDefinitionPanelProps>(new(slangSuggestion)) :
            toolPanel == "diagnostics" ? Component<VeribleLintPanel, VeribleLintPanelProps>(
                new(externalToolHost, externalToolSnapshotIdentity)) :
            navigation.ActiveTab == "Physical" ? Component<PhysicalDashboard, PhysicalDashboardProps>(
                new(workspace, navigation.SnapshotRevision, snapshotWarning ?? watcherWarning)) : workspace is null
            ? ScrollView(VStack(14,
                message.StartsWith("REFUSED:", StringComparison.OrdinalIgnoreCase) ||
                message.StartsWith("Cannot open", StringComparison.OrdinalIgnoreCase) ||
                message.StartsWith("Auto-refresh unavailable", StringComparison.OrdinalIgnoreCase)
                    ? StudioVisuals.EmptyState(StudioDisplayStatus.Error,
                        "Project load did not produce an accepted snapshot",
                        WorkbenchPreview.Text(message, 512))
                    : Empty(),
                StudioVisuals.EmptyState(StudioDisplayStatus.NoProject,
                    "Open a real CircuitWeave publication", "No validated project is loaded; no hardware proof exists."),
                TextBlock("No compiler snapshot is currently loaded. " +
                    "The synthetic HybridCPU-v2 topology is not actual RTL or HWIR."),
                TextBlock("Use Browse/Open above to select an existing studio.project.json. " +
                    "For a pinned Golden AddWord HWIR candidate, run " +
                    "Run-HybridCpu-AddWord.cmd from the Studio repository."),
                TextBlock("Only a compiled/published source-derived candidate can populate " +
                    "Architecture, HWIR and Source Map. SystemVerilog, waveforms and CPU " +
                    "traces remain NOT RUN until CircuitWeave publishes their actual artifacts."),
                TextBlock("Opening a project reads published artifacts. " +
                    "HDL diagnostics are available as a separate explicit action.")
                    .Opacity(0.65)).Padding(18))
            : ux13Pilot && Ux13VirtualizedPanel.Supports(navigation.ActiveTab) &&
                (navigation.ActiveTab != "Waveforms" || waveVirtualFallback)
                ? Component<Ux13VirtualizedPanel, Ux13VirtualizedPanelProps>(
                    new(navigation.ActiveTab, graph, workspace, navigation.SnapshotRevision,
                        navigation.SelectedNodeId, Select, _ux13Preferences,
                        snapshotWarning ?? watcherWarning))
            : Component<WorkbenchContent, WorkbenchContentProps>(
                new(navigation.ActiveTab, graph, workspace, navigation.SelectedNodeId,
                    Select, retireSummary, snapshotWarning ?? watcherWarning,
                    appearance.Density, ux00Pilot, navigation.SnapshotRevision, highContrast, traceability, appearance, ux08,
                    selection => { setFormalReportSelection(selection); setToolPanel("formal"); },
                    analytics, pair, () => setToolPanel("comparison"), ActivateBoundPanel,
                    selection =>
                    {
                        setWaveformHandoff(selection);
                        setWaveformHandoffSequence(waveformHandoffSequence + 1);
                        setToolPanel("waveviewer");
                    },
                    OpenToolCenter: OpenToolCenterBound, WorkspaceBusy: busy));

        // A trust boundary wraps every existing native-tool surface, not the
        // navigation catalog. The hosted component retains all native security gates.
        Element displayedMain = ux00Pilot && StudioToolPanelPolicy.HasNativeToolBoundary(toolPanel)
            ? Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Auto, GridSize.Star()],
                StudioVisuals.ToolBoundary(StudioToolPanelPolicy.DescribeSurface(toolPanel))
                    .Grid(row: 0, column: 0),
                main.Grid(row: 1, column: 0))
            : main;

        if (toolPanel == "" && navigation.ActiveTab == "Waveforms" &&
            ux13Pilot && workspace?.Signals is not null)
        {
            displayedMain = VStack(6,
                Button(waveVirtualFallback
                    ? "Show waveform timeline" : "Show virtualized signal/transition table",
                    () => setWaveVirtualFallback(!waveVirtualFallback))
                    .AutomationName("Switch between bounded waveform timeline and existing UX13 virtualized fallback"),
                displayedMain);
        }

        // The secondary pane owns an independent exact graph selection.
        void SelectSecondary(string id) =>
            ChangeDocuments(d => d.SelectSecondary(
                id, graph.Nodes.Select(n => n.Id), navigation.SnapshotRevision));

        // The legacy content renderer remains authoritative about admitted
        // engineering data. A second view is independent and read-only.
        if (ux02Pilot && safeDocuments.IsSplit && safeDocuments.Secondary is { } second &&
            workspace is not null && toolPanel == "")
        {
            // The split workspace also mounts only *visible* bounded UX13 lists.
            Element secondary = ux13Pilot && Ux13VirtualizedPanel.Supports(second.ViewKind) &&
                (second.ViewKind != "Waveforms" || waveVirtualFallback)
                ? Component<Ux13VirtualizedPanel, Ux13VirtualizedPanelProps>(
                    new(second.ViewKind, graph, workspace, navigation.SnapshotRevision,
                        safeDocuments.SecondarySelectionId, SelectSecondary, _ux13SecondaryPreferences,
                        snapshotWarning ?? watcherWarning))
                : second.ViewKind == "Physical"
                ? Component<PhysicalDashboard, PhysicalDashboardProps>(
                    new(workspace, navigation.SnapshotRevision, snapshotWarning ?? watcherWarning))
                : Component<WorkbenchContent, WorkbenchContentProps>(
                new(second.ViewKind, graph, workspace, safeDocuments.SecondarySelectionId,
                    SelectSecondary, retireSummary, snapshotWarning ?? watcherWarning,
                    appearance.Density, ux00Pilot, navigation.SnapshotRevision, highContrast, traceability, appearance, ux08,
                    selection => { setFormalReportSelection(selection); setToolPanel("formal"); },
                    analytics, NavigateBoundPanel: ActivateBoundPanel,
                    OpenWaveViewer: selection =>
                    {
                        setWaveformHandoff(selection);
                        setWaveformHandoffSequence(waveformHandoffSequence + 1);
                        setToolPanel("waveviewer");
                    },
                    OpenToolCenter: OpenToolCenterBound, WorkspaceBusy: busy));
            if (second.ViewKind == "Waveforms" && ux13Pilot && workspace.Signals is not null)
                secondary = VStack(6,
                    Button(waveVirtualFallback
                        ? "Show waveform timeline" : "Show virtualized signal/transition table",
                        () => setWaveVirtualFallback(!waveVirtualFallback))
                        .AutomationName("Toggle secondary waveform timeline and virtualized fallback"),
                    secondary);
            displayedMain = Grid(
                columns: [GridSize.Star(), GridSize.Star()],
                rows: [GridSize.Star()],
                Border(displayedMain).Grid(row: 0, column: 0),
                Border(secondary).Grid(row: 0, column: 1));
        }

        string StatusFor(string panel)
        {
            if (workspace is null) return "NoProject";
            if (!CurrentEpoch() || snapshotWarning is not null ||
                watcherWarning is not null) return "Stale";
            return panel switch
            {
                "Architecture" or "HWIR Graph" or "CPU Inspector" =>
                    graph.Nodes.Count > 0 ? "StructuralOnly" : "NoData",
                "Source Map" => workspace.SourceMap?.Mappings.Count > 0
                    ? "StructuralOnly" : "NoData / Unmapped",
                "SystemVerilog" => workspace.RtlText is { Length: > 0 } ||
                    workspace.RtlPreviews?.Count > 0 ? "StructuralOnly" : "NotRun",
                "Waveforms" => workspace.Timeline is not null ||
                    workspace.Signals is not null ? "StructuralOnly" : "NotRun",
                "Retire Traces" => workspace.RetireTraces?.Count > 0
                    ? "Unqualified" : "NotRun",
                "Verification" => "NotRun / consult evidence",
                "Physical" => workspace.Artifacts.Any(a =>
                    a.Artifact.Kind == StudioArtifactKind.VerificationReport &&
                    PhysicalDashboardModel.IsPhysicalFormat(a.Artifact.MediaType))
                    ? "Physical report candidates / metrics NotAvailable" : "NotRun / no physical report",
                "IP Providers" => "Unqualified",
                "Diagnostics" => workspace.Diagnostics.Count > 0 ? "Available" : "NoData",
                "Settings" => "Available",
                _ => "NoData"
            };
        }

        StudioGraphNode? selectedNode = graph.Nodes.FirstOrDefault(n => n.Id == navigation.SelectedNodeId);
        StudioGraphNode? moduleNode = selectedNode is null ? null :
            selectedNode.Kind == StudioGraphNodeKind.Module ? selectedNode :
            graph.Nodes.FirstOrDefault(n =>
                n.Id == selectedNode.ModuleId && n.Kind == StudioGraphNodeKind.Module);
        void ClickBreadcrumb(string level)
        {
            if (!CurrentEpoch()) return;
            if (level == "project")
                updateNavigation(old => old.SelectNode(null,
                    graph.Nodes.Select(n => n.Id), navigation.SnapshotRevision));
            else if (level == "module" && moduleNode is not null)
                Select(moduleNode.Id);
            else if (level == "object" && selectedNode is not null)
                Select(selectedNode.Id);
            else if (level == "view")
                Activate(safeDocuments.Active.ViewKind);
        }

        IReadOnlyList<WorkbenchDocumentKey> candidates = workspace is null ? [] :
            workspace.Artifacts.Select(a =>
            {
                string? view = WorkbenchArtifactViews.ForKind(a.Artifact.Kind);
                return view is null || a.ActualSha256.Length != 64 ||
                    !a.ActualSha256.All(char.IsAsciiHexDigit) ? null :
                    new WorkbenchDocumentKey(view, navigation.WorkspaceIdentity,
                        navigation.SnapshotRevision, a.Artifact.Id,
                        a.ActualSha256.ToLowerInvariant());
            }).Where(k => k is not null).Cast<WorkbenchDocumentKey>()
              .Take(WorkbenchDocuments.MaxTabs).ToArray();

        Element ux02Content = ux02Pilot
            ? Component<WorkbenchNavigationSurface, WorkbenchNavigationSurfaceProps>(new(
                navigation, safeDocuments, ux02PaletteOpen, setUx02PaletteOpen, displayedMain,
                workspace, !CurrentEpoch() || snapshotWarning is not null ||
                    watcherWarning is not null,
                workspace is null ? "NoProject" : WorkbenchPreview.Text(workspace.Project.Title, 32),
                moduleNode?.DisplayName, selectedNode?.DisplayName, moduleNode is not null,
                StatusFor, candidates,
                Activate, ActivateDocument, OpenArtifactDocument, CloseDocument,
                key => ChangeDocuments(d => d.Pin(key)),
                (key, delta) => ChangeDocuments(d => d.Move(key, delta)),
                (key, index) => ChangeDocuments(d => d.MoveToIndex(key, index)),
                () => ChangeDocuments(d => d.ToggleSplit()),
                key => ChangeDocuments(d => d.ShowSecondary(key)),
                CycleMru, () => BackForward(false), () => BackForward(true),
                key => ChangeDocuments(d => d.ToggleFavorite(key)),
                ClickBreadcrumb,
                () => OpenToolCenterBound(navigation.SnapshotRevision), russian))
            : displayedMain;

        // This handler must be attached to both the default UX01 shell and the
        // legacy Grid. Both route to the same state/WorkbenchLoadGate.
        void HandleWorkbenchShortcut(object _, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
                static bool Down(VirtualKey key) =>
                    (InputKeyboardSource.GetKeyStateForCurrentThread(key) &
                        CoreVirtualKeyStates.Down) == CoreVirtualKeyStates.Down;
                bool ctrl = Down(VirtualKey.Control);
                bool alt = Down(VirtualKey.Menu);
                if (ux02Pilot && !args.Handled)
                {
                    if (ctrl && !alt && args.Key == VirtualKey.Tab)
                    {
                        CycleMru(Down(VirtualKey.Shift));
                        args.Handled = true;
                        return;
                    }
                    if (ctrl && !alt && args.Key == VirtualKey.K)
                    {
                        if (shellLayout.Focused) CommitShellLayout(shellLayout.Restore());
                        setUx02PaletteOpen(!ux02PaletteOpen);
                        args.Handled = true;
                        return;
                    }
                    if (alt && !ctrl && args.Key == VirtualKey.Left)
                    {
                        BackForward(false);
                        args.Handled = true;
                        return;
                    }
                    if (alt && !ctrl && args.Key == VirtualKey.Right)
                    {
                        BackForward(true);
                        args.Handled = true;
                        return;
                    }
                    if (args.Key == VirtualKey.Escape && ux02PaletteOpen)
                    {
                        setUx02PaletteOpen(false);
                        args.Handled = true;
                        return;
                    }
                }
                Ux14Shortcut chord = Ux14Keyboard.Resolve(args.Key.ToString(),
                    Down(VirtualKey.Control), Down(VirtualKey.Shift), Down(VirtualKey.Menu));
                switch (chord)
                {
                    case Ux14Shortcut.QuickOpen:
                        setToolPanel("ux14-quick-open");
                        break;
                    case Ux14Shortcut.Commands:
                        setToolPanel("ux14-commands");
                        break;
                    case Ux14Shortcut.Find:
                        setToolPanel("ux14-find");
                        break;
                    case Ux14Shortcut.NextTab:
                        if (!Ux14ShortcutPolicy.CanCycle(ux02Pilot,
                                navigation.Tabs.Count, safeDocuments.Tabs.Count))
                            return;
                        NextTab();
                        break;
                    case Ux14Shortcut.Definition:
                        // F12 can reveal only an independently admitted, unique
                        // source-map location from the current accepted snapshot.
                        // Traceability remains STRUCTURAL ONLY; no RTL/physical jump.
                        TraceabilityRelationRow? target = Ux14ExactDefinition.Resolve(
                            traceability, workspace, navigation.SelectedNodeId,
                            snapshotWarning is not null || watcherWarning is not null ||
                            !CurrentEpoch());
                        if (target is null)
                            setMessage(L("Go to Definition blocked: no unique, digest-checked published source location for this node.",
                                "Переход к определению заблокирован: нет единственной опубликованной позиции с проверенным digest."));
                        else
                        {
                            Activate("Traceability");
                            setMessage(L("Exact published source location: ", "Точная опубликованная позиция: ") +
                                WorkbenchPreview.Text(target.SourceFile, 180) + ":" +
                                target.Mapping!.Source.Line + " · STRUCTURAL ONLY · NOT VERIFIED");
                        }
                        break;
                    case Ux14Shortcut.Back:
                    case Ux14Shortcut.Forward:
                        // UX02 owns its own back/forward history. Do not let the
                        // legacy routeHistory gate block a native TabView action.
                        bool backwards = chord == Ux14Shortcut.Back;
                        bool documentDestination = (backwards
                            ? safeDocuments.GoBack() : safeDocuments.GoForward()).Active !=
                            safeDocuments.Active;
                        if (!Ux14ShortcutPolicy.CanTravel(ux02Pilot, documentDestination,
                                routeHistory.Revision == navigation.SnapshotRevision,
                                (backwards ? routeHistory.Back : routeHistory.Forward).Count > 0))
                            return;
                        Travel(backwards);
                        break;
                    case Ux14Shortcut.Escape:
                        if (!string.IsNullOrEmpty(toolPanel))
                            CloseUx14Panel();
                        else if (busy)
                            Cancel();
                        else return;
                        break;
                    default: return;
                }
                args.Handled = true;
        }

        // New shell is an optional, bounded UI-only projection around the *same*
        // loaded content and existing event handlers. Never reopen the workspace
        // when a pane, preset or focus state changes.
        if (ux01Shell)
        {
            Element footer = Border(HStack(12,
                TextBlock(WorkbenchPreview.Text(message, 1024)).FontSize(12),
                TextBlock(".NET 11 · WinUI 3 · Reactor · NO HARDWARE PROOF")
                    .Opacity(0.65)
            ).Padding(8)).Background(Theme.LayerFill);
            string trust = workspace is null ? "NO PROJECT · NOT VERIFIED" :
                snapshotWarning is not null || watcherWarning is not null
                    ? "STALE · PREVIOUS ACCEPTED SNAPSHOT"
                    : graph.Trust + " · NOT VERIFIED";
            return Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Star()],
                Component<EngineeringShell, EngineeringShellProps>(
                    new(navigation, presentedLayout, shellWide, focusable,
                        string.IsNullOrEmpty(toolPanel) ? navigation.ActiveTab : "Tools / " + toolPanel,
                        workspace is null ? "No project" :
                            WorkbenchPreview.Text(workspace.Project.Title, 60) +
                            " · snapshot " + WorkbenchPreview.Text(graph.SnapshotId, 64),
                        trust, snapshotWarning ?? watcherWarning, busy,
                        toolbar, explorer, ux02Content, displayedMain, inspector, footer,
                        Activate,
                        () => setToolPanel("catalog"),
                        () => setToolPanel("menu-view"),
                        setToolPanel,
                        ApplyShellPreset,
                        setShellLayout,
                        CommitShellLayout, russian)).Grid(row: 0, column: 0)
            ).RequestedTheme(requestedTheme)
                .OnPreviewKeyDown(HandleWorkbenchShortcut);
        }

        GridElement panes = wide
            ? Grid(
                columns: [GridSize.Px(navigation.ExplorerVisible ? 256 : 0),
                    GridSize.Star(), GridSize.Px(navigation.InspectorVisible ? 282 : 0)],
                rows: [GridSize.Star()],
                Border(explorer).Background(Theme.CardBackground).Grid(row: 0, column: 0),
                ux02Content.Grid(row: 0, column: 1),
                Border(inspector).Background(Theme.CardBackground).Grid(row: 0, column: 2))
            : Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Px(navigation.ExplorerVisible ? 150 : 0),
                    GridSize.Star(), GridSize.Px(navigation.InspectorVisible ? 150 : 0)],
                Border(explorer).Background(Theme.CardBackground).Grid(row: 0, column: 0),
                ux02Content.Grid(row: 1, column: 0),
                Border(inspector).Background(Theme.CardBackground).Grid(row: 2, column: 0));

        // This is UI-only; native OS High Contrast and theme resources take precedence.
        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Px(ux02Pilot ? 0 : 40), GridSize.Star(), GridSize.Auto],
            toolbar.Grid(row: 0, column: 0),
            (ux02Pilot ? Empty() : Border(Component<WorkbenchNavigationBar, WorkbenchNavigationBarProps>(
                new(navigation, Activate, russian))).Background(Theme.CardBackground)).Grid(row: 1, column: 0),
            // The content pane would otherwise be transparent and reveal the
            // window's black compositor surface between cards.
            panes.Background(Theme.Ref("ApplicationPageBackgroundThemeBrush")).Grid(row: 2, column: 0),
            Border(HStack(12,
                TextBlock(WorkbenchPreview.Text(message, 1024)).FontSize(12),
                TextBlock(".NET 11 · WinUI 3 · Reactor · NO HARDWARE PROOF")
                    .Opacity(0.65)
            ).Padding(8)).Background(Theme.LayerFill).Grid(row: 3, column: 0))
            .RequestedTheme(requestedTheme)
            // Use a WinUI 3 input source, never Window.Current.CoreWindow.
            // Preview routing catches chords in TextBox without affecting
            // ordinary typing, copy/paste, access keys or native picker dialogs.
            .OnPreviewKeyDown(HandleWorkbenchShortcut);
    }

    private static string DescribeRetire(
        StudioWorkspaceSession session, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<StudioRetireTraceDocument> traces = session.RetireTraces ?? [];
        StudioRetireTraceDocument? golden = traces.FirstOrDefault(t => t.SourceKind == "golden");
        StudioRetireTraceDocument? rtl = traces.FirstOrDefault(t => t.SourceKind == "rtl");
        if (golden is null || rtl is null)
            return "Golden/RTL candidate comparison: NOT RUN (both sources required)";
        StudioTraceDiagnostic diff = new StudioCandidateTraceAligner()
            .Align(golden, rtl, cancellationToken: cancellationToken);
        return "Local comparison: " + diff.Message +
               (diff.FirstMismatchSequence is null ? "" :
                   " at sequence " + diff.FirstMismatchSequence) +
               " · UNQUALIFIED (not independent proof)";
    }
}
