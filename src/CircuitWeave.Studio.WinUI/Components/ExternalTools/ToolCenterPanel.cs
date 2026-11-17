using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Export.GraphLayouts;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using static Microsoft.UI.Reactor.Factories;
using Microsoft.Windows.Storage.Pickers;
using System.Text;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal sealed record ToolCenterPanelProps(
    ExternalToolStartupSettings? Startup, StudioGraphSnapshot Graph, string? ProjectPath,
    string SnapshotIdentity, string? SnapshotWarning,
    bool HasAcceptedWorkspace, bool WorkspaceLoading,
    ToolCenterHostSession? HostSession, Action<ToolCenterHostSession?> SetHostSession,
    Action<string> OpenLegacy, Action OpenPhysicalDashboard, Action Back);

internal sealed record ToolCenterRecentReceipt(long Sequence, ToolExecutionReceipt Receipt);
internal sealed record ToolCenterGraphvizCandidate(
    string SnapshotIdentity, StudioGraphSnapshot Graph, GraphvizLayoutResult Result);

internal static class ToolCenterGraphvizAccessibility
{
    internal static string CandidateStatus(GraphvizLayoutOutcome outcome, string? diagnostic) =>
        ToolCenterStatusAccessibility.AutomationName("Graphviz candidate render status",
            outcome + " · " + ToolCenterProjection.Safe(diagnostic));
}

internal static class ToolCenterSelectionLifecycle
{
    internal static bool CancelOnChange(
        string? currentId, string requestedId, Action? cancelFileOperation, Action? cancelHostOperation)
    {
        if (string.Equals(currentId, requestedId, StringComparison.OrdinalIgnoreCase)) return false;
        cancelFileOperation?.Invoke();
        cancelHostOperation?.Invoke();
        return true;
    }
}

internal static class ToolCenterFilterAccessibility
{
    internal static string AutomationName(string filter, bool selected, bool trustStage)
    {
        string subject = trustStage ? "trust stage" : "capability area";
        string value = string.Equals(filter, "All", StringComparison.Ordinal)
            ? trustStage ? "All trust stages" : "All capability areas"
            : filter;
        return $"{value} {subject}, {(selected ? "selected" : "not selected")}";
    }
}

internal static class ToolCenterSearchAccessibility
{
    internal const string ClearName = "Clear tool search";
    internal static bool CanClear(string? query) => !string.IsNullOrEmpty(query);
}

internal static class ToolCenterStatusAccessibility
{
    internal const int MaximumNameLength = 384;
    internal const AutomationLiveSetting AsyncStatusLiveSetting = AutomationLiveSetting.Polite;

    internal static string AutomationName(string label, string? message)
    {
        string text = message ?? "(empty)";
        System.Text.RegularExpressions.Match pathMarker = System.Text.RegularExpressions.Regex.Match(text,
            @"(?i)(?:[a-z]:\\|\\\\|(?<![\w:])/(?!/))");
        // Once a path starts, redact the rest of the diagnostic. Paths may contain
        // spaces, and guessing their end can leak the suffix into the accessible name.
        string pathRedacted = pathMarker.Success
            ? text[..pathMarker.Index] + "[path and remaining diagnostic omitted]"
            : text;
        string bounded = ToolCenterProjection.SafeToolOutput(pathRedacted, 256);
        StringBuilder oneLine = new System.Text.StringBuilder(bounded.Length);
        bool pendingSpace = false;
        foreach (char character in bounded)
        {
            if (char.IsControl(character) || char.IsWhiteSpace(character))
            {
                pendingSpace = oneLine.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                oneLine.Append(' ');
                pendingSpace = false;
            }
            oneLine.Append(character);
        }

        string result = label + ": " + (oneLine.Length == 0 ? "(empty)" : oneLine.ToString());
        return result.Length <= MaximumNameLength ? result : result[..(MaximumNameLength - 1)] + "…";
    }
}

internal static class ToolCenterPaginationAccessibility
{
    internal const AutomationLiveSetting SummaryLiveSetting = AutomationLiveSetting.Polite;

    internal static string Summary(int resultCount, int currentPage, int pageCount) =>
        $"Tool Center results: {resultCount}; page {currentPage + 1} of {Math.Max(1, pageCount)}";

    internal static string PreviousName(int currentPage, int pageCount) =>
        $"Previous tool page; current page {currentPage + 1} of {Math.Max(1, pageCount)}";

    internal static string NextName(int currentPage, int pageCount) =>
        $"Next tool page; current page {currentPage + 1} of {Math.Max(1, pageCount)}";
}

internal static class ToolCenterRuntimePinPaginationAccessibility
{
    internal static string Summary(int pinCount, int currentPage, int pageCount) =>
        $"Pinned dependency inventory: {pinCount} files; page {currentPage + 1} of {Math.Max(1, pageCount)}; inventory only, no semantic proof";

    internal static string PreviousName(int currentPage, int pageCount) =>
        $"Previous pinned dependency page; current page {currentPage + 1} of {Math.Max(1, pageCount)}";

    internal static string NextName(int currentPage, int pageCount) =>
        $"Next pinned dependency page; current page {currentPage + 1} of {Math.Max(1, pageCount)}";
}

internal enum ToolCenterUiIntent
{
    OpenCenter,
    SelectCard,
    OpenReadOnlyWorkflow,
    InspectFile,
    InspectHost,
    Approve,
    Run
}

internal enum ToolCenterPagerFocusDirection { Previous, Next }

internal sealed record ToolCenterUiIntentHandlers(
    Action? SelectCard = null,
    Action? OpenReadOnlyWorkflow = null,
    Action? InspectFile = null,
    Action? InspectHost = null,
    Action? Approve = null,
    Action? Run = null);

internal static class ToolCenterUiIntentRouter
{
    internal static void Dispatch(ToolCenterUiIntent intent, ToolCenterUiIntentHandlers handlers)
    {
        // Opening, selecting and read-only navigation are intentionally separate
        // from the explicit inspection, consent and launch intents.
        switch (intent)
        {
            case ToolCenterUiIntent.SelectCard: handlers.SelectCard?.Invoke(); break;
            case ToolCenterUiIntent.OpenReadOnlyWorkflow: handlers.OpenReadOnlyWorkflow?.Invoke(); break;
            case ToolCenterUiIntent.InspectFile: handlers.InspectFile?.Invoke(); break;
            case ToolCenterUiIntent.InspectHost: handlers.InspectHost?.Invoke(); break;
            case ToolCenterUiIntent.Approve: handlers.Approve?.Invoke(); break;
            case ToolCenterUiIntent.Run: handlers.Run?.Invoke(); break;
            case ToolCenterUiIntent.OpenCenter: break;
            default: throw new ArgumentOutOfRangeException(nameof(intent));
        }
    }
}

internal sealed class ToolCenterSessionExitCleanup
{
    private Action? _cancel;

    internal void Track(Action? cancel) => _cancel = cancel;
    internal void Cancel() => _cancel?.Invoke();
}

/// <summary>
/// UX11 capability-first UI. Render only projects immutable metadata.
/// Explicit gestures own passive file inspection, trusted host inspection, one-use
/// approval and (separately) one fixed -V invocation. No other action is registered.
/// </summary>
internal sealed class ToolCenterPanel : Component<ToolCenterPanelProps>
{
    private CancellationTokenSource? _inspection;
    private CancellationTokenSource? _hostOperation;
    private ToolCenterHostSession? _hostSessionForCleanup;
    private readonly ToolCenterSessionExitCleanup _sessionExitCleanup = new();
    private long _receiptSerial;
    private bool _unmounted;
    private bool _searchFocusAttempted;
    private ToolCenterPagerFocusDirection? _pendingPagerFocus;

    public override Element Render()
    {
        _hostSessionForCleanup = Props.HostSession;
        _sessionExitCleanup.Track(_hostSessionForCleanup is { } cleanupSession
            ? cleanupSession.Cancel : null);
        (string query, Action<string> setQuery) = UseState("");
        (Microsoft.UI.Reactor.Input.ElementRef? searchRef, Action _) = this.UseElementFocus();
        (string group, Action<string> setGroup) = UseState("All");
        (string stageFilter, Action<string> setStageFilter) = UseState("All");
        (string? selectedId, Action<string?> setSelectedId) = UseState<string?>(null);
        (bool advanced, Action<bool> setAdvanced) = UseState(false);
        (int page, Action<int> setPage) = UseState(0);
        (Microsoft.UI.Reactor.Input.ElementRef? previousPageRef, Action? focusPreviousPage) = this.UseElementFocus();
        (Microsoft.UI.Reactor.Input.ElementRef? nextPageRef, Action? focusNextPage) = this.UseElementFocus();
        (int runtimePage, Action<int> setRuntimePage) = UseState(0);
        (bool inspecting, Action<bool> setInspecting) = UseState(false);
        (string inspectionMessage, Action<string> setInspectionMessage) = UseState(
            "NOT RUN · opening Tool Center never inspects, approves or launches tools.");
        (DeclaredExecutableObservation? observation, Action<DeclaredExecutableObservation?> setObservation) =
            UseState<DeclaredExecutableObservation?>(null);
        (string? inspectedId, Action<string?> setInspectedId) = UseState<string?>(null);
        (bool observationFresh, Action<bool> setObservationFresh) = UseState(false);
        (bool hostBusy, Action<bool> setHostBusy) = UseState(false);
        (ExternalToolView? hostView, Action<ExternalToolView?> setHostView) =
            UseState<ExternalToolView?>(null);
        (string hostMessage, Action<string> setHostMessage) = UseState(
            "Host runtime NOT INSPECTED. Available requires an explicit trusted host inspection.");
        (IReadOnlyList<ToolCenterRecentReceipt> receipts,
            Action<IReadOnlyList<ToolCenterRecentReceipt>> setReceipts) =
            UseState<IReadOnlyList<ToolCenterRecentReceipt>>([]);
        (ToolCenterGraphvizCandidate? graphvizCandidate,
            Action<ToolCenterGraphvizCandidate?> setGraphvizCandidate) =
            UseState<ToolCenterGraphvizCandidate?>(null);

        bool accepted = Props.HasAcceptedWorkspace && !Props.WorkspaceLoading &&
            Props.SnapshotWarning is null;
        IReadOnlyList<ToolCenterItem> baseline = ToolCenterProjection.Build(
            Props.Startup, Props.SnapshotWarning,
            observationFresh ? inspectedId : null, observationFresh ? observation : null);
        IReadOnlyList<ToolCenterItem> inventory = ToolCenterProjection.WithHostInspection(
            baseline, hostView, accepted &&
            Props.HostSession is not null && Props.HostSession.AcceptedIdentity == Props.SnapshotIdentity, Props.Startup);
        static string Bucket(ToolCenterItem row) => row.Stage switch
        {
            ToolCenterStage.HostAvailable => "Available",
            ToolCenterStage.InspectedBinary => "Installed",
            ToolCenterStage.ObservedUnpinned => "Observed",
            ToolCenterStage.Configured => "Configured",
            ToolCenterStage.Blocked => "Blocked",
            ToolCenterStage.ReportedInstallation => "Reported",
            _ => "Unsupported"
        };
        ToolCenterItem[] filtered = inventory
            .Where(item => ToolCenterProjection.Matches(item, query, group) &&
                (stageFilter == "All" || stageFilter == Bucket(item))).ToArray();
        int pageCount = Math.Max(1, (filtered.Length + 11) / 12);
        int currentPage = Math.Clamp(page, 0, pageCount - 1);
        ToolCenterItem[] visible = filtered.Skip(currentPage * 12).Take(12).ToArray();
        UseEffect(() =>
        {
            if (_pendingPagerFocus is { } direction)
            {
                _pendingPagerFocus = null;
                if (direction == ToolCenterPagerFocusDirection.Next) focusNextPage();
                else focusPreviousPage();
            }
            return () => { };
        }, currentPage);
        ToolCenterItem? detail = selectedId is null ? null : inventory.FirstOrDefault(item =>
            string.Equals(item.Definition.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<KeyValuePair<string, string>> runtimePins = detail is null
            ? [] : ToolCenterProjection.RuntimePins(Props.Startup, detail.Definition.Id);
        (string? runtimeDirectory, string? runtimeIdentity) = detail is null
            ? (null, null) : ToolCenterProjection.RuntimeIdentity(Props.Startup, detail.Definition.Id);
        int runtimePages = Math.Max(1, (runtimePins.Count + 15) / 16);
        int runtimePageIndex = Math.Clamp(runtimePage, 0, runtimePages - 1);
        bool canApprove = accepted && !hostBusy && detail?.Host is
        {
            Availability: ExternalToolAvailability.Available,
            Consent: not ExternalToolConsent.ApprovedOnce
        } && Props.HostSession is not null;
        bool canRun = accepted && !hostBusy && detail?.Host is
        {
            Availability: ExternalToolAvailability.Available,
            Consent: ExternalToolConsent.ApprovedOnce
        } && Props.HostSession is not null;
        bool canRevoke = accepted && !hostBusy && detail?.Host is
        {
            Consent: ExternalToolConsent.ApprovedOnce
        } pendingHost && Props.HostSession is { } pendingSession &&
            pendingHost.Revision == pendingSession.Revision &&
            pendingSession.HasPendingApproval(pendingHost.CapabilityId);

        void Select(string id)
        {
            bool changed = ToolCenterSelectionLifecycle.CancelOnChange(
                selectedId, id, () => _inspection?.Cancel(), () => _hostOperation?.Cancel());
            if (!changed) return;
            if (_inspection is not null)
                setInspectionMessage("CANCELLATION REQUESTED · selected tool changed; prior file result is not current.");
            if (_hostOperation is not null)
                setHostMessage("CANCELLATION REQUESTED · selected tool changed; prior host action is not current.");
            if (hostView is { Consent: ExternalToolConsent.ApprovedOnce } oldView)
                Props.HostSession?.Revoke(oldView.CapabilityId);
            setHostView(null);
            setGraphvizCandidate(null);
            setSelectedId(id);
            setAdvanced(false);
            setRuntimePage(0);
        }

        async Task InspectFileAsync(ToolCenterItem item)
        {
            if (_unmounted || _inspection is not null || hostBusy) return;
            string? target = item.Pin?.ExecutablePath;
            if (string.IsNullOrWhiteSpace(target)) target = item.Declaration?.DeclaredExecutable;
            if (string.IsNullOrWhiteSpace(target))
            {
                setInspectionMessage("BLOCKED: no selected executable path; download metadata is not executable.");
                return;
            }
            CancellationTokenSource run = new CancellationTokenSource();
            _inspection = run;
            // Any new binary inspection invalidates the previously inspected host status.
            if (hostView?.Consent == ExternalToolConsent.ApprovedOnce)
                Props.HostSession?.Revoke(hostView.CapabilityId);
            setHostView(null);
            setObservationFresh(false);
            setInspecting(true);
            setInspectionMessage("Passive file SHA/PE inspection; no tool launch.");
            try
            {
                DeclaredExecutableObservation result = await Task.Run(
                    () => item.Pin is null
                        ? DeclaredExecutableInspector.InspectAsync(target, run.Token)
                        : DeclaredExecutableInspector.InspectPinnedAsync(
                            target, item.Pin.ExecutableSha256, run.Token), run.Token);
                if (!run.IsCancellationRequested && !_unmounted &&
                    ReferenceEquals(_inspection, run))
                {
                    setObservation(result);
                    setInspectedId(item.Definition.Id);
                    setObservationFresh(true);
                    setInspectionMessage(item.Pin is null
                        ? "OBSERVED report-selected file only · no local executable pin, provider or launch permission."
                        : "INSPECTED pinned executable bytes · version NOT RUN, runtime/approval NOT VERIFIED.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested)
            {
                if (!_unmounted && ReferenceEquals(_inspection, run))
                    setInspectionMessage("CANCELLED · previous file observation retained as history only.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException)
            {
                if (!_unmounted && !run.IsCancellationRequested && ReferenceEquals(_inspection, run))
                    setInspectionMessage("BLOCKED passive inspection: " +
                        ToolCenterProjection.Safe(ex.Message) + " · previous observation not current.");
            }
            finally
            {
                if (ReferenceEquals(_inspection, run))
                {
                    _inspection = null;
                    if (!_unmounted) setInspecting(false);
                }
                run.Dispose();
            }
        }

        async Task InspectHostAsync(string toolId)
        {
            if (_unmounted || _hostOperation is not null || inspecting) return;
            if (!accepted)
            {
                setHostMessage("BLOCKED: a current accepted non-stale workspace revision is required.");
                return;
            }
            if (ToolCenterProjection.HostCapability(toolId) is not { } route)
            {
                setHostMessage("NOT AVAILABLE: this entry has no generic version action; use its dedicated workflow or read-only inspection.");
                return;
            }
            CancellationTokenSource run = new CancellationTokenSource();
            _hostOperation = run;
            setHostBusy(true);
            setHostView(null);
            setHostMessage("Passive host runtime inspect · no external process starts.");
            try
            {
                ToolCenterHostSession current;
                if (Props.HostSession is null)
                {
                    current = await Task.Run(() => ToolCenterHostSession.Create(
                        Props.Startup, Props.SnapshotIdentity), run.Token);
                    if (run.IsCancellationRequested || _unmounted ||
                        !ReferenceEquals(_hostOperation, run))
                    {
                        current.Dispose();
                        return;
                    }
                    _hostSessionForCleanup = current;
                    _sessionExitCleanup.Track(current.Cancel);
                    Props.SetHostSession(current);
                }
                else current = Props.HostSession;
                ExternalToolView view = await current.InspectAsync(route.CapabilityId, run.Token);
                if (!_unmounted && !run.IsCancellationRequested &&
                    ReferenceEquals(_hostOperation, run) && ReferenceEquals(Props.HostSession ?? current, current))
                {
                    setHostView(view);
                    setHostMessage("HOST INSPECTION: " + view.Availability + " · " +
                        ToolCenterProjection.SafeToolOutput(view.Diagnostic) + " · NOT VERIFIED hardware.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested)
            {
                if (!_unmounted && ReferenceEquals(_hostOperation, run))
                    setHostMessage("CANCELLED host inspection; no approval was issued.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                InvalidOperationException or UnauthorizedAccessException or
                System.Security.SecurityException or NotSupportedException)
            {
                if (!_unmounted && !run.IsCancellationRequested &&
                    ReferenceEquals(_hostOperation, run))
                    setHostMessage("BLOCKED host setup/inspect: " +
                        ToolCenterProjection.Safe(ex.Message));
            }
            finally
            {
                if (ReferenceEquals(_hostOperation, run))
                {
                    _hostOperation = null;
                    if (!_unmounted) setHostBusy(false);
                }
                run.Dispose();
            }
        }

        void Approve()
        {
            if (detail is null || ToolCenterProjection.HostCapability(detail.Definition.Id) is not { } route) return;
            if (_unmounted || !canApprove || Props.HostSession is null || hostView is null ||
                hostView.CapabilityId != route.CapabilityId ||
                hostView.Revision != Props.HostSession.Revision ||
                Props.HostSession.AcceptedIdentity != Props.SnapshotIdentity) return;
            bool granted = Props.HostSession.ApproveOnce(route.CapabilityId, hostView.Revision);
            if (granted)
            {
                setHostView(hostView with { Consent = ExternalToolConsent.ApprovedOnce });
                setHostMessage("ONE-USE APPROVED for the selected fixed version action, current accepted workspace and " +
                    "pinned identity; expires in 60 seconds. No process started.");
            }
            else setHostMessage("BLOCKED: stale, expired or unavailable one-use approval.");
        }

        async Task RunHostAsync()
        {
            if (detail is null || ToolCenterProjection.HostCapability(detail.Definition.Id) is not { } route) return;
            if (_unmounted || _hostOperation is not null || !canRun || Props.HostSession is null || hostView is null ||
                hostView.CapabilityId != route.CapabilityId ||
                hostView.Revision != Props.HostSession.Revision ||
                Props.HostSession.AcceptedIdentity != Props.SnapshotIdentity) return;
            ToolCenterHostSession current = Props.HostSession;
            CancellationTokenSource run = new CancellationTokenSource();
            _hostOperation = run;
            setHostBusy(true);
            setHostView(null); // one-use intent is consumed, never replayable from UI
            setHostMessage("Running one approved fixed version invocation · output is UNQUALIFIED.");
            try
            {
                ToolExecutionReceipt result = await current.RunApprovedAsync(route.CapabilityId, current.Revision, run.Token);
                if (!_unmounted && ReferenceEquals(_hostOperation, run) &&
                    ReferenceEquals(Props.HostSession, current))
                {
                    setReceipts([new ToolCenterRecentReceipt(++_receiptSerial, result), .. receipts.Take(7)]);
                    setHostMessage("ACTUAL HOST RECEIPT: " + result.Status + " · " +
                        ToolCenterProjection.SafeToolOutput(result.Diagnostic) +
                        " · independent HDL verification NOT RUN.");
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested)
            {
                if (!_unmounted && ReferenceEquals(_hostOperation, run))
                    setHostMessage("CANCELLED approved host run; previous receipts retained.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                InvalidOperationException or UnauthorizedAccessException or
                System.Security.SecurityException or NotSupportedException)
            {
                if (!_unmounted && !run.IsCancellationRequested &&
                    ReferenceEquals(_hostOperation, run))
                    setHostMessage("BLOCKED approved run: " + ToolCenterProjection.Safe(ex.Message));
            }
            finally
            {
                if (ReferenceEquals(_hostOperation, run))
                {
                    _hostOperation = null;
                    if (!_unmounted) setHostBusy(false);
                }
                run.Dispose();
            }
        }

        async Task RenderGraphvizCandidateAsync()
        {
            if (_unmounted || _hostOperation is not null || Props.HostSession is null || !accepted ||
                detail?.Definition.Id != "graphviz") return;
            ToolCenterHostSession current = Props.HostSession;
            StudioGraphSnapshot acceptedGraph = Props.Graph;
            CancellationTokenSource run = new CancellationTokenSource();
            _hostOperation = run;
            setHostBusy(true);
            setGraphvizCandidate(null);
            setHostMessage("USER-APPROVED Graphviz candidate render · fixed -V then -Tsvg · no project paths or hooks.");
            try
            {
                GraphvizLayoutResult result = await current.RenderGraphvizCandidateAsync(
                    Props.SnapshotIdentity, acceptedGraph, run.Token);
                if (!_unmounted && !run.IsCancellationRequested && ReferenceEquals(_hostOperation, run) &&
                    ReferenceEquals(Props.HostSession, current) && Props.SnapshotIdentity == current.AcceptedIdentity &&
                    Props.HasAcceptedWorkspace && !Props.WorkspaceLoading && Props.SnapshotWarning is null &&
                    ReferenceEquals(Props.Graph, acceptedGraph))
                {
                    setGraphvizCandidate(new ToolCenterGraphvizCandidate(
                        Props.SnapshotIdentity, acceptedGraph, result));
                    setHostMessage(result.Outcome == GraphvizLayoutOutcome.CandidateReady
                        ? "GRAPHVIZ CANDIDATE READY · sanitized static SVG · UNQUALIFIED; not evidence or signoff."
                        : "GRAPHVIZ RENDER BLOCKED · " + ToolCenterProjection.Safe(result.Diagnostic));
                }
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested)
            {
                if (!_unmounted && ReferenceEquals(_hostOperation, run))
                    setHostMessage("CANCELLED Graphviz candidate render; no candidate was published.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or
                NotSupportedException)
            {
                if (!_unmounted && !run.IsCancellationRequested && ReferenceEquals(_hostOperation, run))
                    setHostMessage("GRAPHVIZ RENDER BLOCKED · " + ex.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(_hostOperation, run))
                {
                    _hostOperation = null;
                    if (!_unmounted) setHostBusy(false);
                }
                run.Dispose();
            }
        }

        async Task SaveGraphvizCandidateAsync()
        {
            if (graphvizCandidate is not { Result: { Outcome: GraphvizLayoutOutcome.CandidateReady,
                    DisplaySvg: { } safeSvg } } candidate || Props.SnapshotWarning is not null ||
                Props.WorkspaceLoading || !Props.HasAcceptedWorkspace ||
                Props.HostSession?.AcceptedIdentity != Props.SnapshotIdentity ||
                candidate.SnapshotIdentity != Props.SnapshotIdentity || !ReferenceEquals(candidate.Graph, Props.Graph))
            { setHostMessage("BLOCKED: no current sanitized Graphviz candidate is available."); return; }
            try
            {
                Microsoft.UI.Xaml.Window window = ReactorApp.PrimaryWindow?.NativeWindow
                    ?? throw new InvalidOperationException("Studio window is not initialized.");
                FileSavePicker picker = new Microsoft.Windows.Storage.Pickers.FileSavePicker(window.AppWindow.Id)
                {
                    SuggestedFileName = "circuitweave-graphviz-candidate",
                    DefaultFileExtension = ".svg",
                    ShowOverwritePrompt = false
                };
                picker.FileTypeChoices.Add("Sanitized SVG candidate", new List<string> { ".svg" });
                PickFileResult? file = await picker.PickSaveFileAsync();
                if (file is null) { setHostMessage("SVG candidate export cancelled · no file written."); return; }
                if (Props.SnapshotWarning is not null || Props.WorkspaceLoading || !Props.HasAcceptedWorkspace ||
                    Props.HostSession?.AcceptedIdentity != Props.SnapshotIdentity ||
                    candidate.SnapshotIdentity != Props.SnapshotIdentity ||
                    !ReferenceEquals(candidate.Graph, Props.Graph) || !ReferenceEquals(graphvizCandidate, candidate))
                { setHostMessage("BLOCKED: accepted workspace changed during the save dialog."); return; }
                string path = Path.GetFullPath(file.Path);
                if (!GraphvizCandidateExportPolicy.IsSafeDestination(path, Props.ProjectPath))
                    throw new InvalidDataException("Choose an SVG destination outside the published project directory.");
                await using FileStream output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    4096, FileOptions.Asynchronous);
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(safeSvg.Markup);
                await output.WriteAsync(bytes);
                setHostMessage("New sanitized Graphviz layout candidate exported · UNQUALIFIED; existing files unchanged.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            { setHostMessage("Graphviz SVG export blocked · " + ToolCenterProjection.Safe(ex.Message)); }
        }

        void CancelHost()
        {
            _hostOperation?.Cancel();
            _hostSessionForCleanup?.Cancel();
            setHostView(null);
            setHostMessage("CANCELLATION REQUESTED; previously received receipts remain visible.");
        }

        void Revoke()
        {
            if (detail is null || ToolCenterProjection.HostCapability(detail.Definition.Id) is not { } route ||
                Props.HostSession is null || !Props.HostSession.TryRevokePending(route.CapabilityId))
            {
                setHostMessage("No current one-use approval is pending to revoke.");
                return;
            }
            setHostView(null);
            setHostMessage("REVOKED · re-inspect trusted host before a new one-use approval.");
        }

        UseEffect(() => () =>
        {
            _unmounted = true;
            _inspection?.Cancel();
            _hostOperation?.Cancel();
            // The host session is parent-owned and survives ordinary navigation.
            // Clear its one-use grant (and stop any in-flight host action) on exit.
            _sessionExitCleanup.Cancel();
        }, Array.Empty<object>());

        UseEffect(() =>
        {
            if (Props.SnapshotWarning is not null || Props.WorkspaceLoading ||
                !Props.HasAcceptedWorkspace || Props.HostSession is not null &&
                Props.HostSession.AcceptedIdentity != Props.SnapshotIdentity)
            {
                _hostOperation?.Cancel();
                Props.HostSession?.Dispose();
                Props.SetHostSession(null);
                setHostView(null);
                setGraphvizCandidate(null);
            }
            return () => { };
        }, Props.SnapshotIdentity, Props.SnapshotWarning ?? "(none)", Props.WorkspaceLoading,
            Props.HasAcceptedWorkspace);

        // At most 12 cards and 16 pinned DLLs are realized. Native ListView recycling
        // is not claimed without a compatible Reactor preview.18 Windows build.
        string? hostInspectBlockReason = ToolCenterProjection.HostInspectBlockReason(
            selectedId is not null, selectedId is not null &&
                ToolCenterProjection.HostCapability(selectedId) is not null,
            accepted, hostBusy, inspecting, Props.Startup?.Problem,
            Props.Startup is not null, Props.Startup?.Profile is not null);
        return ScrollView(VStack(12,
            TextBlock("External Tool Management Center").Bold().FontSize(24),
            HStack(10,
                Button("Legacy catalog", () => ToolCenterUiIntentRouter.Dispatch(
                    ToolCenterUiIntent.OpenReadOnlyWorkflow, new(OpenReadOnlyWorkflow:
                        () => Props.OpenLegacy("catalog-legacy"))))
                    .AutomationName("Open original external tool catalog"),
                Button("Setup / advanced inventory", () => ToolCenterUiIntentRouter.Dispatch(
                    ToolCenterUiIntent.OpenReadOnlyWorkflow, new(OpenReadOnlyWorkflow:
                        () => Props.OpenLegacy("inventory"))))
                    .AutomationName("Open local external tool setup and inventory without launching tools"),
                Button("Back to workspace", Props.Back)),
            TextBlock("Capability-first · approved tool status is not hardware verification."),
            TextBlock(!Props.HasAcceptedWorkspace ? "NO PROJECT · read-only inventory only" :
                "Accepted workspace revision · " +
                (accepted ? "CURRENT (not verified hardware)" : "STALE / LOADING: actions blocked")),
            Props.Startup?.Problem is { } problem
                ? TextBlock("BLOCKED setup: " + ToolCenterProjection.Safe(problem))
                : TextBlock("Local operator profile: " +
                    (Props.Startup is null ? "UNAVAILABLE" :
                     Props.Startup.NeedsSetup ? "NEEDS SETUP" : "LOADED · pins not runtime proof")),
            Props.Startup?.DownloadReportProblem is { } downloadProblem
                ? TextBlock("BLOCKED downloaded inventory: " + ToolCenterProjection.Safe(downloadProblem))
                : Empty(),
            Props.Startup is null || Props.Startup.NeedsSetup ||
                Props.Startup.DownloadReportState != ExternalDownloadReportState.Loaded
                ? Card(VStack(6,
                    TextBlock("First-run setup guidance").Bold(),
                    TextBlock(ToolCenterProjection.SetupGuidance(Props.Startup)),
                    Button("Open setup and local inventory", () => ToolCenterUiIntentRouter.Dispatch(
                        ToolCenterUiIntent.OpenReadOnlyWorkflow, new(OpenReadOnlyWorkflow:
                            () => Props.OpenLegacy("inventory"))))
                        .AutomationName("Open local external tool setup to review profile and installation declarations only")))
                : Empty(),
            HStack(8,
                TextBox(query, value => { setQuery(value); setPage(0); },
                    placeholderText: "Search tool or operation")
                    .AutomationName("Search tool, capability and operation")
                    .Ref(searchRef)
                    .OnMount(OnSearchMounted)
                    .OnUnmount(OnSearchUnmounted),
                Button("Clear", () => { setQuery(""); setPage(0); })
                    .IsEnabled(ToolCenterSearchAccessibility.CanClear(query))
                    .AutomationName(ToolCenterSearchAccessibility.ClearName)),
            TextBlock("Capability area").Bold(),
            HStack(6, ForEach(new[] { "All", "HDL", "Verification", "Physical" },
                category => Button((group == category ? "● " : "") + category, () =>
                { setGroup(category); setPage(0); })
                    .AutomationName(ToolCenterFilterAccessibility.AutomationName(
                        category, group == category, trustStage: false)).WithKey(category))),
            HStack(6, ForEach(new[] { "Viewers", "IP", "CSR", "Unsupported" },
                category => Button((group == category ? "● " : "") + category, () =>
                { setGroup(category); setPage(0); })
                    .AutomationName(ToolCenterFilterAccessibility.AutomationName(
                        category, group == category, trustStage: false)).WithKey(category))),
            HStack(6, ForEach(new[] { "Analog", "FPGA", "Multiphysics", "PDK" },
                category => Button((group == category ? "● " : "") + category, () =>
                { setGroup(category); setPage(0); })
                    .AutomationName(ToolCenterFilterAccessibility.AutomationName(
                        category, group == category, trustStage: false)).WithKey(category))),
            TextBlock("Trust / setup stage").Bold(),
            HStack(6, ForEach(new[] { "All", "Available", "Installed", "Observed", "Configured", "Blocked",
                "Reported", "Unsupported" },
                status => Button((stageFilter == status ? "● " : "") + status, () =>
                { setStageFilter(status); setPage(0); })
                    .AutomationName(ToolCenterFilterAccessibility.AutomationName(
                        status, stageFilter == status, trustStage: true)).WithKey(status))),
            TextBlock("Available: " + inventory.Count(x => x.Stage == ToolCenterStage.HostAvailable) +
                " · available means pinned host runtime observed for one fixed version action, NOT VERIFIED."),
            HStack(8,
                Button("Inspect selected host runtime (passive)", () =>
                    ToolCenterUiIntentRouter.Dispatch(ToolCenterUiIntent.InspectHost,
                        new(InspectHost: () => { if (selectedId is not null) _ = InspectHostAsync(selectedId); })))
                    .IsEnabled(hostInspectBlockReason is null)
                    .AutomationName("Inspect selected pinned host runtime without running executable"),
                hostBusy ? Button("Cancel host operation", CancelHost)
                    .AutomationName("Cancel host inspection or approved run") : Empty()),
            hostInspectBlockReason is null ? Empty() : TextBlock("Host inspection unavailable: " + hostInspectBlockReason),
            TextBlock(hostMessage).AutomationName(
                ToolCenterStatusAccessibility.AutomationName("Host operation status", hostMessage))
                .LiveRegion(ToolCenterStatusAccessibility.AsyncStatusLiveSetting),
            TextBlock(inspectionMessage).AutomationName(
                ToolCenterStatusAccessibility.AutomationName("Passive file inspection status", inspectionMessage))
                .LiveRegion(ToolCenterStatusAccessibility.AsyncStatusLiveSetting),
            inspecting ? Button("Cancel passive file inspect", () => _inspection?.Cancel())
                .AutomationName("Cancel passive binary inspection") : Empty(),
            detail is null ? Empty() : Card(VStack(8,
                TextBlock("Tool details · " + ToolCenterProjection.Safe(detail.Definition.Title))
                    .Bold().FontSize(18),
                TextBlock(detail.Label + " · " + ToolCenterProjection.Safe(detail.Reason)),
                TextBlock("Declared operation: " + detail.Definition.Operation),
                TextBlock("Only the fixed host version action selected below can be approved here. " +
                    "Graphviz rendering has a separate explicit candidate action; GTKWave handoff, source compilation/simulation and physical GUI actions use separate workflows or remain blocked."),
                ToolCenterProjection.HostCapability(detail.Definition.Id) is not { } detailRoute ? Empty() : VStack(6,
                    TextBlock("Consent summary · exact executable/action and accepted workspace").Bold(),
                    TextBlock("Provider: " + detailRoute.ProviderId + " · Action ID: version · arguments are host-fixed"),
                    TextBlock("Profile/package pin: " + ToolCenterProjection.Safe(detail.Pin?.Version)),
                    TextBlock("Expected version: " + ToolCenterProjection.Safe(
                        ToolCenterProjection.ExpectedVersion(Props.Startup, detail.Definition.Id, detail.Pin)) +
                        (detail.Definition.Id == "vvp"
                            ? " · candidate recovered from pinned bytes; CLI output NOT OBSERVED"
                            : " · CLI output NOT OBSERVED in this session")),
                    TextBlock("Pinned executable SHA-256: " +
                        (detail.Pin?.ExecutableSha256 ?? "not configured")),
                    TextBlock("Scope: current validated workspace revision; 60-second single-use approval, " +
                        "bounded output/time, host-owned work directory. No hardware or sandbox attestation."),
                    TextBlock(detail.Host is null ? "One-use consent: NOT AVAILABLE until host inspect" :
                        "Host consent: " + detail.Host.Consent + " · " +
                        ToolCenterProjection.Safe(detail.Host.Diagnostic)),
                    HStack(8,
                        Button("Approve once (no launch)", () => ToolCenterUiIntentRouter.Dispatch(
                            ToolCenterUiIntent.Approve, new(Approve: Approve))).IsEnabled(canApprove)
                            .AutomationName("Approve once for the selected fixed version action without launch"),
                        Button("Run approved version action", () => ToolCenterUiIntentRouter.Dispatch(
                            ToolCenterUiIntent.Run, new(Run: () => _ = RunHostAsync()))).IsEnabled(canRun)
                            .AutomationName("Run only the already approved pinned version observation"),
                        Button("Revoke", Revoke).IsEnabled(canRevoke)
                            .AutomationName("Revoke current pending one-use version approval"))),
                detail.Definition.Id == "graphviz" ? VStack(6,
                    TextBlock("Graphviz candidate layout is generated only from the current accepted structural graph. One explicit render action covers fixed -V and -Tsvg; SVG passes the static display allowlist and remains UNQUALIFIED."),
                    HStack(8,
                        Button("Allow once and render candidate", () => _ = RenderGraphvizCandidateAsync())
                            .IsEnabled(accepted && !hostBusy && Props.HostSession is not null &&
                                Props.HostSession.AcceptedIdentity == Props.SnapshotIdentity &&
                                Props.Startup?.Profile?.GraphvizRuntime is not null &&
                                Props.Startup.Profile.Tools.Any(pin => pin.Id == "graphviz"))
                            .AutomationName("Explicitly approve one fixed Graphviz version check and sanitized candidate render"),
                        graphvizCandidate?.Result.Outcome == GraphvizLayoutOutcome.CandidateReady
                            ? Button("Save sanitized SVG candidate", () => _ = SaveGraphvizCandidateAsync())
                                .AutomationName("Save the current sanitized Graphviz candidate SVG")
                            : Empty()),
                    graphvizCandidate is null ? Empty() : VStack(4,
                        TextBlock(graphvizCandidate.Result.Outcome + " · " + ToolCenterProjection.Safe(graphvizCandidate.Result.Diagnostic))
                            .AutomationName(ToolCenterGraphvizAccessibility.CandidateStatus(
                                graphvizCandidate.Result.Outcome, graphvizCandidate.Result.Diagnostic))
                            .LiveRegion(ToolCenterStatusAccessibility.AsyncStatusLiveSetting),
                        TextBlock("DOT SHA-256: " + (graphvizCandidate.Result.DotSha256 ?? "(unavailable)")),
                        TextBlock("Sanitized SVG SHA-256: " + (graphvizCandidate.Result.CandidateSvgSha256 ?? "(unavailable)")),
                        TextBlock("No WebView2 preview · save writes a new local SVG file only; no network or hooks.")))
                    : Empty(),
                HStack(8,
                    Button(advanced ? "Hide Advanced Details" : "Advanced Details", () =>
                        setAdvanced(!advanced))
                        .AutomationName("Toggle version, paths, pins and DLL details")),
                TextBlock("Documentation: " + detail.Definition.Documentation +
                    " · setup: docs/architecture/EXTERNAL_TOOL_SETUP.md"),
                !advanced ? Empty() : VStack(5,
                    TextBlock("Advanced · local metadata, not trusted runtime proof").Bold(),
                    TextBlock("Profile executable path: " +
                        ToolCenterProjection.Safe(detail.Pin?.ExecutablePath)),
                    TextBlock("Report-declared executable path: " +
                        ToolCenterProjection.Safe(detail.Declaration?.DeclaredExecutable)),
                    TextBlock("Profile version pin: " +
                        ToolCenterProjection.Safe(detail.Pin?.Version)),
                    TextBlock("Executable SHA-256 pin: " +
                        (detail.Pin?.ExecutableSha256 ?? "(none)")),
                    TextBlock("Report package ID: " +
                        ToolCenterProjection.Safe(detail.Declaration?.PackageId)),
                    TextBlock("Report version / package release (not necessarily CLI version): " +
                        ToolCenterProjection.Safe(detail.Declaration?.Version)),
                    TextBlock("Declaration kind/status: " +
                        ToolCenterProjection.Safe(detail.Declaration?.Kind) + " / " +
                        ToolCenterProjection.Safe(detail.Declaration?.Status)),
                    TextBlock("Declared executable SHA-256 (inventory only): " +
                        (detail.Declaration?.ExecutableSha256 ?? "(none)")),
                    TextBlock("Declared dependencies: " +
                        ToolCenterProjection.Safe(detail.Declaration?.Requirements)),
                    TextBlock("Download-only path: " +
                        ToolCenterProjection.Safe(detail.Download?.LocalPath)),
                    TextBlock("Download metadata: " + ToolCenterProjection.Safe(detail.Download is null ?
                        "(none)" : string.Join(" · ", new[] { detail.Download.Priority, detail.Download.Mode,
                            detail.Download.Group, detail.Download.IncludedIn }
                            .Where(value => !string.IsNullOrWhiteSpace(value))))),
                    TextBlock("Download note: " + ToolCenterProjection.Safe(detail.Download?.Note)),
                    TextBlock("Download status: " + ToolCenterProjection.Safe(detail.Download?.Status)),
                    TextBlock(ToolCenterProjection.DownloadVersionLabel(detail.Download)),
                    TextBlock("Reported archive SHA-256: " +
                        (detail.Declaration?.ArchiveSha256 ?? "(none)")),
                    TextBlock("Runtime directory: " +
                        ToolCenterProjection.Safe(runtimeDirectory)),
                    TextBlock("Runtime identity SHA-256: " +
                        (runtimeIdentity ?? "(none)")),
                    TextBlock("Pinned dependency inventory (not loaded modules): " + runtimePins.Count),
                    ForEach(runtimePins.Skip(runtimePageIndex * 16).Take(16),
                        entry => TextBlock(ToolCenterProjection.Safe(entry.Key) +
                            " · pin " + entry.Value).WithKey(entry.Key)),
                    HStack(8,
                        Button("Previous DLL pins", () =>
                            setRuntimePage(Math.Max(0, runtimePageIndex - 1)))
                            .IsEnabled(runtimePageIndex > 0)
                            .AutomationName(ToolCenterRuntimePinPaginationAccessibility.PreviousName(
                                runtimePageIndex, runtimePages)),
                        Button("Next DLL pins", () =>
                            setRuntimePage(Math.Min(runtimePages - 1, runtimePageIndex + 1)))
                            .IsEnabled(runtimePageIndex + 1 < runtimePages)
                            .AutomationName(ToolCenterRuntimePinPaginationAccessibility.NextName(
                                runtimePageIndex, runtimePages))),
                    TextBlock(ToolCenterRuntimePinPaginationAccessibility.Summary(
                            runtimePins.Count, runtimePageIndex, runtimePages))
                        .AutomationName("Pinned dependency inventory count and current page"))
            )),
            TextBlock($"{filtered.Length} matches · page {currentPage + 1} of {pageCount} · 12 cards maximum"),
            filtered.Length == 0 ? TextBlock("No matching capability or host inspection.") : Empty(),
            ForEach(visible, item =>
                Card(VStack(6,
                    TextBlock(ToolCenterProjection.Safe(item.Definition.Title)).Bold().FontSize(16),
                    TextBlock(item.Definition.Group + " · " + item.Label),
                    TextBlock("Capability: " + item.Definition.Capability +
                        " · Operation: " + item.Definition.Operation)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock("Preconditions: " + ToolCenterProjection.Safe(item.Reason))
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    TextBlock("Limits: " + item.Definition.Constraints)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                    HStack(8,
                        Button("Inspect file (passive)", () => ToolCenterUiIntentRouter.Dispatch(
                            ToolCenterUiIntent.InspectFile, new(InspectFile: () => _ = InspectFileAsync(item))))
                            .IsEnabled(!inspecting && !hostBusy &&
                                (!string.IsNullOrWhiteSpace(item.Pin?.ExecutablePath) ||
                                 !string.IsNullOrWhiteSpace(item.Declaration?.DeclaredExecutable)))
                            .AutomationName("Read selected executable bytes only for " + item.Definition.Title),
                        Button("Details", () => ToolCenterUiIntentRouter.Dispatch(
                            ToolCenterUiIntent.SelectCard, new(SelectCard: () => Select(item.Definition.Id))))
                            .AutomationName("Open tool details for " + item.Definition.Title),
                        ToolCenterProjection.HasPhysicalDashboardWorkflow(item.Definition.Id)
                            ? Button("Open published physical reports", () => ToolCenterUiIntentRouter.Dispatch(
                                ToolCenterUiIntent.OpenReadOnlyWorkflow,
                                new(OpenReadOnlyWorkflow: Props.OpenPhysicalDashboard)))
                                .AutomationName("Open read-only physical report dashboard for " + item.Definition.Title)
                            : item.Definition.LegacyPanel is { } workflow
                            ? Button(WorkflowLabel(workflow), () => ToolCenterUiIntentRouter.Dispatch(
                                ToolCenterUiIntent.OpenReadOnlyWorkflow,
                                new(OpenReadOnlyWorkflow: () => Props.OpenLegacy(workflow))))
                                .AutomationName("Open " + WorkflowLabel(workflow) + " for " + item.Definition.Title)
                                : ToolCenterProjection.HostCapability(item.Definition.Id) is not null
                                ? Button("Fixed version workflow", () => ToolCenterUiIntentRouter.Dispatch(
                                    ToolCenterUiIntent.SelectCard,
                                    new(SelectCard: () => Select(item.Definition.Id))))
                                    .AutomationName("Open approved fixed version workflow for " + item.Definition.Title)
                                : Button("No integrated workflow", () => { }).IsEnabled(false),
                        ForEach(item.Definition.AdditionalWorkflows ?? [], workflow =>
                            Button(WorkflowLabel(workflow), () => ToolCenterUiIntentRouter.Dispatch(
                                ToolCenterUiIntent.OpenReadOnlyWorkflow,
                                new(OpenReadOnlyWorkflow: () => Props.OpenLegacy(workflow))))
                                .AutomationName("Open " + WorkflowLabel(workflow) + " for " + item.Definition.Title)
                                .WithKey(workflow)))
                )).WithKey(item.Definition.Id)),
            TextBlock(ToolCenterPaginationAccessibility.Summary(filtered.Length, currentPage, pageCount))
                .AutomationName("Tool Center search result count and current page")
                .LiveRegion(ToolCenterPaginationAccessibility.SummaryLiveSetting),
            HStack(8,
                Button("Previous", () =>
                    {
                        _pendingPagerFocus = ToolCenterPagerFocusDirection.Previous;
                        setPage(Math.Max(0, currentPage - 1));
                    })
                    .IsEnabled(currentPage > 0)
                    .AutomationName(ToolCenterPaginationAccessibility.PreviousName(currentPage, pageCount))
                    .Ref(previousPageRef),
                Button("Next", () =>
                    {
                        _pendingPagerFocus = ToolCenterPagerFocusDirection.Next;
                        setPage(Math.Min(pageCount - 1, currentPage + 1));
                    })
                    .IsEnabled(currentPage + 1 < pageCount)
                    .AutomationName(ToolCenterPaginationAccessibility.NextName(currentPage, pageCount))
                    .Ref(nextPageRef)),
            Card(VStack(6,
                TextBlock("Actual execution receipts · local session only").Bold().FontSize(17),
                TextBlock("Passive file observation: " + (observation is null ? "NOT RUN" :
                    ToolCenterProjection.Safe(inspectedId) + " · " +
                    (observationFresh ? "last observed" : "HISTORICAL / NOT REINSPECTED"))),
                receipts.Count == 0 ? TextBlock("NO RECEIPTS · no process launched by this Tool Center session.")
                    : TextBlock(receipts.Count + " real host receipts; last eight only, never persisted."),
                ForEach(receipts, entry =>
                    VStack(4,
                        TextBlock(entry.Receipt.ToolId + " / " + entry.Receipt.ActionId +
                            " · " + entry.Receipt.Status + " · exit " + entry.Receipt.ExitCode).Bold(),
                        TextBlock("Diagnostic: " +
                            ToolCenterProjection.SafeToolOutput(entry.Receipt.Diagnostic)),
                        TextBlock("Elapsed: unavailable in ToolExecutionReceipt · never inferred."),
                        TextBlock("Captured stdout: " +
                            ToolCenterProjection.SafeToolOutput(entry.Receipt.CapturedStdout)),
                        TextBlock("Captured stderr: " +
                            ToolCenterProjection.SafeToolOutput(entry.Receipt.CapturedStderr)),
                        TextBlock(entry.Receipt.OutputTruncated
                            ? "Output TRUNCATED; no artifact digest is evidence."
                            : "Output capture is unqualified; not verification.")
                    ).WithKey("host-receipt-" + entry.Sequence)),
                TextBlock("CompletedUnqualified, exit code 0, pinned version, hashes and tool output " +
                    "do NOT prove HDL semantics or physical signoff."),
                TextBlock("Slang/Yosys source execution and Physical GUI Handoff remain blocked " +
                    "by their existing approval, AppContainer and sandbox gates.")))
        ).Padding(16));
    }

    private void OnSearchMounted(FrameworkElement searchElement)
    {
        if (searchElement.IsLoaded)
        {
            FocusSearch(searchElement);
            return;
        }
        searchElement.Loaded += OnSearchLoaded;
    }

    private void OnSearchUnmounted(FrameworkElement searchElement) =>
        searchElement.Loaded -= OnSearchLoaded;

    private void OnSearchLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is not FrameworkElement searchElement) return;
        searchElement.Loaded -= OnSearchLoaded;
        FocusSearch(searchElement);
    }

    private void FocusSearch(FrameworkElement searchElement)
    {
        if (_unmounted || _searchFocusAttempted) return;
        _searchFocusAttempted = true;
        try
        {
            // Check IsLoaded before arriving here so XamlRoot and native focus scope exist.
            _ = searchElement.Focus(FocusState.Keyboard);
        }
        catch (Exception)
        {
            // Focus is a convenience on panel entry. A teardown race must not escape
            // this event handler into the UI dispatcher.
        }
    }

    private static string WorkflowLabel(string workflow) => workflow switch
    {
        "bender" => "Bender metadata",
        "fusesoc" => "FuseSoC core",
        "edalize" => "Edalize config",
        _ => "Existing workflow"
    };
}
