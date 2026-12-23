using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Evidence;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Traceability;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record VerificationPageProps(StudioWorkspaceSession? Session, bool Stale,
    long Revision, string? SelectedNode, Action<string> SelectNode,
    ExactSourceTarget? DefinitionTarget, TraceabilitySnapshot? TraceBaseline,
    Action<TraceabilitySnapshot?> PinTraceBaseline,
    CSharpHlsBuildCoordinator.PolicyAttempt? PolicyAttempt = null,
    Action<StudioArtifactInspection>? OpenHistoryArtifact = null,
    object? BackendHistoryStamp = null);

internal sealed record S07LoadedReport(StudioWorkspaceSession Session, long Revision,
    EvidenceInspectorSelection Selection, EvidenceReportPage Page);

/// <summary>
/// Native evidence workbench over immutable, loader-accepted metadata and explicit
/// SHA-pinned report reads. No formal runner, verifier, or implicit cross-probe.
/// </summary>
internal sealed class VerificationWorkspacePage : Component<VerificationPageProps>
{
    private CancellationTokenSource? _readOperation;
    private EvidenceReadScope? _readScope;
    private bool _readMounted;

    public override Element Render()
    {
        (string? method, Action<string>? setMethod) = UseState("All");
        (string? status, Action<string>? setStatus) = UseState("All");
        (string? query, Action<string>? setQuery) = UseState("");
        (string? sort, Action<string>? setSort) = UseState("Claim");
        (int page, Action<int>? setPage) = UseState(0);
        (int obligationPage, Action<int>? setObligationPage) = UseState(0);
        (EvidenceInspectorSelection? selected, Action<EvidenceInspectorSelection?>? setSelected) =
            UseState<EvidenceInspectorSelection?>(null);
        (string? mode, Action<string>? setMode) = UseState(Props.DefinitionTarget is null ? "Matrix" : "Traceability");
        (S07LoadedReport? loaded, Action<S07LoadedReport?>? setLoaded) = UseState<S07LoadedReport?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (bool inspectorOpen, Action<bool> setInspectorOpen) = UseState(false);
        (bool compact, Action<bool> setCompact) = UseState(false);
        (string? notice, Action<string>? setNotice) = UseState("");
        (EvidenceMatrixSnapshot? baseline, Action<EvidenceMatrixSnapshot?>? setBaseline) = UseState<EvidenceMatrixSnapshot?>(null);
        var (historySnapshot, setHistory) =
            UseState<(StudioWorkspaceSession Session, long Revision, CSharpHlsBuildCoordinator.PolicyAttempt? Attempt,
                object? BackendStamp, string? Before, string? Identity, object? Refresh, PolicyHistoryPage Page)?>(null);
        var (historyRefresh, setHistoryRefresh) = UseState(new object());
        var (historyCursor, setHistoryCursor) =
            UseState<(StudioWorkspaceSession Session, string Before)?>(null);
        var (historySearchText, setHistorySearchText) = UseState("");
        var (historySearch, setHistorySearch) = UseState<(StudioWorkspaceSession Session, string Identity)?>(null);
        string? historyIdentity = historySearch is { } search && ReferenceEquals(search.Session, Props.Session)
            ? search.Identity : null;
        string searchText = (historySearchText ?? "").Trim();
        string? searchIdentity = Guid.TryParseExact(searchText, "D", out Guid attemptId) ||
            Guid.TryParseExact(searchText, "N", out attemptId) ? attemptId.ToString("N") :
            searchText.Length == 64 && searchText.All(char.IsAsciiHexDigit) ? searchText : null;
        string? before = historyCursor is { } cursor && ReferenceEquals(cursor.Session, Props.Session)
            ? cursor.Before : null;
        PolicyHistoryPage? history = historySnapshot is { } saved && ReferenceEquals(saved.Session, Props.Session) &&
            saved.Revision == Props.Revision && ReferenceEquals(saved.Attempt, Props.PolicyAttempt) &&
            ReferenceEquals(saved.BackendStamp, Props.BackendHistoryStamp) &&
            saved.Before == before && saved.Identity == historyIdentity && ReferenceEquals(saved.Refresh, historyRefresh)
            ? saved.Page : null;
        (string? historyError, Action<string?>? setHistoryError) = UseState<string?>(null);
        (bool historyBusy, Action<bool>? setHistoryBusy) = UseState(false);

        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        EvidenceProjectionKey projectionKey = new EvidenceProjectionKey(session, revision, Props.Stale);
        UseEffect(() =>
        {
            _readMounted = true;
            _readScope = null;
            _readOperation?.Cancel();
            setSelected(null);
            setLoaded(null);
            // A cancellation request is not terminal completion.
            setBusy(_readOperation is not null);
            setPage(0);
            setMode("Matrix");
            setNotice("");
            return () =>
            {
                _readMounted = false;
                _readScope = null;
                _readOperation?.Cancel();
            };
        }, new object?[] { projectionKey });

        UseEffect(() =>
        {
            StudioWorkspaceSession? capturedSession = Props.Session;
            CSharpHlsBuildCoordinator.PolicyAttempt? capturedAttempt = Props.PolicyAttempt;
            long capturedRevision = Props.Revision;
            object? capturedBackendStamp = Props.BackendHistoryStamp;
            CancellationTokenSource stop = new();
            CancellationToken stopToken = stop.Token;
            bool active = true;
            setHistory(null);
            setHistoryError(null);
            if (capturedSession is null)
            {
                setHistoryBusy(false);
                return () => { active = false; stop.Cancel(); stop.Dispose(); };
            }

            setHistoryBusy(true);
            _ = Task.Run(() => PolicyAttemptHistory.Read(capturedSession, before, historyIdentity, stopToken), stopToken).ContinueWith(task =>
            {
                Exception? failure = task.Exception?.GetBaseException();
                bool current = active && !stopToken.IsCancellationRequested && _readMounted &&
                    ReferenceEquals(Props.Session, capturedSession) &&
                    ReferenceEquals(Props.PolicyAttempt, capturedAttempt) && Props.Revision == capturedRevision &&
                    ReferenceEquals(Props.BackendHistoryStamp, capturedBackendStamp);
                if (!current) return;
                if (task.IsCompletedSuccessfully)
                {
                    setHistory((capturedSession, capturedRevision, capturedAttempt, capturedBackendStamp,
                        before, historyIdentity, historyRefresh, task.Result));
                    setHistoryError(null);
                }
                else if (task.IsFaulted)
                {
                    setHistory(null);
                    setHistoryError(UiSafetyPolicy.Preview(failure?.Message ?? "History read failed.", 220));
                }
                setHistoryBusy(false);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.FromCurrentSynchronizationContext());

            return () => { active = false; stop.Cancel(); stop.Dispose(); };
        }, (Props.Session, Props.PolicyAttempt, Props.Revision, before, historyIdentity, historyRefresh,
            Props.BackendHistoryStamp));

        UseEffect(() =>
        {
            if (Props.DefinitionTarget?.IsCurrent(Props.Session, Props.Revision, Props.Stale) == true)
            {
                _readScope = null;
                _readOperation?.Cancel();
                setMode("Traceability");
            }
            return () => { };
        }, Props.DefinitionTarget);

        EvidenceMethod? methodFilter = method switch
        {
            "Formal" => EvidenceMethod.Formal,
            "Golden-vs-RTL" => EvidenceMethod.GoldenVsRtl,
            "Coverage" => EvidenceMethod.Coverage,
            "Equivalence" => EvidenceMethod.Equivalence,
            "Unknown" => EvidenceMethod.Unknown,
            _ => null
        };
        EvidenceRowStatus? statusFilter = status switch
        {
            "NotRun" => EvidenceRowStatus.NotRun,
            "Blocked" => EvidenceRowStatus.Blocked,
            "Failed" => EvidenceRowStatus.Failed,
            "Unqualified" => EvidenceRowStatus.Unqualified,
            "Qualified" => EvidenceRowStatus.Qualified,
            "Unknown" => EvidenceRowStatus.Unknown,
            _ => null
        };
        // Both projections are bounded, inert metadata. Reuse them only for the
        // exact accepted session instance, revision and freshness; local view state
        // must not rebuild the inventory or turn a previous session into authority.
        (EvidenceMatrixSnapshot? matrix, QualificationScopePreview? qualification) = UseMemo(() => projectionKey.Build(),
            new object?[] { projectionKey });
        EvidenceTablePage table = UseMemo(() => EvidenceTableProjection.Select(matrix,
            methodFilter, statusFilter, query, sort, page),
            new object?[] { projectionKey, methodFilter, statusFilter, query, sort, page });
        EvidenceMatrixRow? current = selected?.Resolve(matrix, session, revision, Props.Stale);
        EvidenceReadScope? readScope = _readScope = EvidenceReadScope.Resolve(_readScope,
            projectionKey, selected, current);
        bool canRead = current?.Identity?.IsCurrent(session, revision, Props.Stale) == true &&
            current.Bytes is > 0 and <= EvidenceReportReader.MaxReportBytes;
        EvidenceReportPage? report = loaded is { } captured &&
            ReferenceEquals(captured.Session, session) &&
            captured.Revision == revision && !Props.Stale &&
            ReferenceEquals(captured.Selection, selected) &&
            current?.Identity?.SameSelection(captured.Page.Identity, session) == true
                ? captured.Page : null;
        EvidenceSnapshotDifference? comparison = baseline is null ? null :
            EvidenceTableProjection.Compare(baseline, matrix);

        bool CurrentView() => _readMounted && projectionKey.Equals(
            new EvidenceProjectionKey(Props.Session, Props.Revision, Props.Stale));

        void Navigate(string target)
        {
            if (!CurrentView()) return;
            if (_readOperation is not null && target != mode)
            {
                _readScope = null;
                _readOperation.Cancel();
                setNotice("Report read cancellation requested on view change.");
            }
            // A deliberate navigation returns to stage content in compact mode;
            // it does not discard the selected row or change its identity.
            if (compact) setInspectorOpen(false);
            setMode(target);
        }

        void CancelRead()
        {
            if (!CurrentView() || _readOperation is null) return;
            _readOperation.Cancel();
            setNotice("Report read cancellation requested; waiting for completion.");
        }

        void Choose(EvidenceMatrixRow row)
        {
            if (session is null || Props.Stale || !CurrentView())
                return;

            _readScope = null;
            _readOperation?.Cancel();
            setLoaded(null);
            setSelected(new(session, revision, row.Key));
            setMode("Matrix");
            setNotice(row.Identity is null
                ? "Diagnostic details available. No unique SHA-pinned report for this row."
                : "Selected by accepted project, revision, report ID and SHA-256.");
        }

        void CopyDiagnostic()
        {
            if (!CurrentView() || !EvidenceReadScope.IsCurrent(readScope, _readScope, Props.Stale)) return;
            string? diagnostic = selected?.PrepareDiagnosticCopy(
                matrix, Props.Session, Props.Revision, Props.Stale);
            if (diagnostic is null)
                return;

            try
            {
                DataPackage data = new();
                data.SetText(diagnostic);
                Clipboard.SetContent(data);
                setNotice("Diagnostic summary copied.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or
                UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                setNotice("Clipboard unavailable.");
            }
        }

        async Task InspectAsync(int offset)
        {
            if (!canRead || current?.Identity is not { } identity || session is null ||
                selected is null || !CurrentView() ||
                !EvidenceReadScope.CanStart(readScope, _readScope, _readOperation, Props.Stale) ||
                !identity.IsCurrent(Props.Session, Props.Revision, Props.Stale)) return;
            EvidenceInspectorSelection readSelection = selected;
            CancellationTokenSource stop = new CancellationTokenSource();
            _readOperation = stop;
            bool CurrentRead(bool canceled) => CurrentView() &&
                EvidenceReadScope.CanComplete(readScope, _readScope, stop, _readOperation,
                    canceled, Props.Stale) &&
                identity.IsCurrent(Props.Session, Props.Revision, Props.Stale);
            try
            {
                setBusy(true);
                setNotice("Reading selected bounded report; no tools are executed.");
                EvidenceReportPage observed = await Task.Run(() =>
                    EvidenceReportReader.ReadAsync(session, identity, revision,
                        projectionKey.Stale, offset, stop.Token), stop.Token);
                if (CurrentRead(stop.IsCancellationRequested))
                {
                    setLoaded(new S07LoadedReport(session, revision, readSelection, observed));
                    setMode("Report");
                    setNotice("Exact report page captured and checked · UNQUALIFIED / not proof.");
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex) when (ex is InvalidDataException or IOException or
                UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (CurrentRead(stop.IsCancellationRequested))
                {
                    setLoaded(null);
                    setNotice("Blocked: " + UiSafetyPolicy.Preview(ex.Message, 240));
                }
            }
            finally
            {
                if (ReferenceEquals(_readOperation, stop))
                {
                    bool canceledCurrent = stop.IsCancellationRequested && CurrentRead(false);
                    _readOperation = null;
                    if (_readMounted)
                    {
                        setBusy(false);
                        if (canceledCurrent) setNotice("Report read canceled.");
                    }
                }
                stop.Dispose();
            }
        }

        Element FilterButton(string value, string active, Action<string> setter) =>
            Button((value == active ? "● " : "") + value, () =>
            {
                setter(value);
                setPage(0);
            }).AutomationName("Filter evidence matrix: " + value);

        Element Row(EvidenceMatrixRow row) =>
            Button(VStack(4,
                TextBlock(row.Status + " · " + UiSafetyPolicy.Preview(row.Claim, 100))
                    .Bold().FontSize(12).TextWrapping(TextWrapping.Wrap),
                TextBlock(row.Method + " · " + UiSafetyPolicy.Preview(row.Scope, 110))
                    .FontSize(11).TextWrapping(TextWrapping.Wrap),
                TextBlock("Producer: " + UiSafetyPolicy.Preview(row.ProducerReport, 80) +
                    " · Independent: " + UiSafetyPolicy.Preview(row.IndependentEvidence, 80))
                    .FontSize(11).TextWrapping(TextWrapping.Wrap),
                TextBlock(UiSafetyPolicy.Preview(row.FailReason, 220))
                    .FontSize(11).TextWrapping(TextWrapping.Wrap),
                TextBlock("IDs: " + UiSafetyPolicy.Preview(row.ArtifactIds, 110))
                    .FontSize(11).TextWrapping(TextWrapping.Wrap)
            ).Padding(6), () => Choose(row))
                .HAlign(HorizontalAlignment.Stretch)
                .AutomationName("Select evidence row " + UiSafetyPolicy.Preview(row.Claim, 65) +
                    ", " + row.Status + ", " + UiSafetyPolicy.Preview(row.ArtifactIds, 65))
                .WithKey(row.Key);

        Element Field(string name, string? value) => VStack(2,
            TextBlock(name).Bold().FontSize(11),
            TextBlock(UiSafetyPolicy.Preview(value, 170)).FontSize(12)
                .TextWrapping(TextWrapping.Wrap)
        ).Padding(4);

        static string RefusalEvidence(string refusal) => refusal switch
        {
            "PolicyProviderUnavailable" => "Independent qualification provider unavailable.",
            "AppliedRunAuthorityUnavailable" => "Compatible applied-run/v2 capability and trusted Host execution receipt unavailable.",
            _ => "The request was invalid. Evidence checks did not run."
        };

        Element RefusedPolicyAttempt() => Props.PolicyAttempt is { Refusal: { } refusal } attempt
            ? VStack(4,
                TextBlock($"C# HLS preflight {attempt.AttemptId:N} · project revision {attempt.ProjectRevision}")
                    .Bold().FontSize(13).TextWrapping(TextWrapping.Wrap),
                TextBlock($"Requested policy · {attempt.Mode?.ToString() ?? "Unknown"} / {attempt.Profile?.ToString() ?? "Unknown"}")
                    .TextWrapping(TextWrapping.Wrap),
                TextBlock("Applied policy · None   |   Compilation · NotRun   |   Qualification · NotRun")
                    .TextWrapping(TextWrapping.Wrap),
                TextBlock("CWHLS2010 · " + refusal + " · " + RefusalEvidence(refusal))
                    .TextWrapping(TextWrapping.Wrap))
            : Empty();

        Element HistoricalPolicyStatus() => RunPolicyPresentation.HasCSharpHls(session)
                ? VStack(3,
                    TextBlock("Accepted publication · requested and applied policy, compilation and qualification outcomes: Unknown · no confirmed policy binding.")
                        .FontSize(11).Opacity(0.75).TextWrapping(TextWrapping.Wrap),
                    session?.AppliedRunPublication is { } observation
                        ? VStack(2,
                            Field("Observed applied-run/v1 envelope SHA-256", observation.EnvelopeSha256),
                            Field("Missing prerequisite", "Independent execution pins for the published policy record."))
                        : Field("Missing prerequisite", "Published policy record."))
                : Empty();

        Element HistoryEvidence(PolicyHistoryEntry entry, PolicyHistoryEvidence pin)
        {
            bool matchesRoot = entry.Provenance is not { } provenance ||
                (session?.CSharpHlsProducerReceipt is not { } receipt ||
                    receipt.DefaultRootId == provenance.RootId &&
                    string.Equals(receipt.RawReceiptSha256, provenance.ProducerReceiptSha256, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(receipt.RequestSha256, provenance.RequestSha256, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(receipt.SnapshotSha256, provenance.SnapshotSha256, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(receipt.ProducerImageSha256, provenance.ProducerImageSha256, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(receipt.ProducerSourceSnapshotSha256, provenance.ProducerSourceSnapshotSha256, StringComparison.OrdinalIgnoreCase)) &&
                session?.CSharpHlsDesignIndex?.Roots.Any(root => root.RootId == provenance.RootId &&
                    string.Equals(root.RtlSha256, entry.ImplementationSha256, StringComparison.OrdinalIgnoreCase) &&
                    (root.HwirArtifactId == pin.ArtifactId || root.RtlArtifactId == pin.ArtifactId)) == true;
            bool matchesScheduled = entry.Version is not (4 or 6) ||
                session?.ScheduledCandidate is { } scheduled &&
                (entry.HostPins is not { } host ||
                    string.Equals(scheduled.RequestSha256, host.RequestSha256, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(scheduled.StdoutBytesSha256, host.ResponseSha256, StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(scheduled.RtlSha256 ?? scheduled.HwirSha256, entry.ImplementationSha256, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(pin.ArtifactId switch
                    {
                        "transition-rtl" => scheduled.RtlSha256,
                        "transition-provenance" => scheduled.ProvenanceSha256,
                        _ => scheduled.HwirSha256
                    },
                    pin.Sha256, StringComparison.OrdinalIgnoreCase);
            var artifact = !Props.Stale && session is not null &&
                matchesRoot && matchesScheduled &&
                (entry.Version is not (5 or 7) || PolicyAttemptHistory.PackedEvidence(session) is { } packed &&
                    packed.SequenceEqual(entry.Evidence)) &&
                string.Equals(session.ProjectManifestSha256, entry.ManifestSha256, StringComparison.OrdinalIgnoreCase)
                ? session.Artifacts.FirstOrDefault(item => item.Artifact.Id == pin.ArtifactId &&
                    string.Equals(item.ActualSha256, pin.Sha256, StringComparison.OrdinalIgnoreCase))
                : null;
            return VStack(3, Field("Evidence · " + pin.ArtifactId, pin.Sha256),
                artifact is not null && Props.OpenHistoryArtifact is { } open
                    ? Button("Open " + pin.ArtifactId, () => open(artifact))
                    : TextBlock("Artifact unavailable in the current publication.").FontSize(11));
        }

        Element PolicyHistoryView() => Expander("Local policy attempt history",
            VStack(4,
            TextBox(historySearchText ?? "", value => setHistorySearchText(value[..Math.Min(value.Length, 64)]),
                placeholderText: "Attempt UUID or implementation SHA-256"),
            HStack(6,
                Button("Find attempts", () =>
                {
                    if (session is null || searchIdentity is null) return;
                    setHistoryCursor(null);
                    setHistorySearch((session, searchIdentity));
                }).IsEnabled(session is not null && searchIdentity is not null),
                historyIdentity is null ? Empty() : Button("Clear history filter", () =>
                {
                    setHistorySearchText("");
                    setHistoryCursor(null);
                    setHistorySearch(null);
                })),
            HStack(6,
                Button("Refresh history", () => setHistoryRefresh(new object())).IsEnabled(session is not null),
                before is null ? Empty() : Button("Latest attempts", () => setHistoryCursor(null)),
                !historyBusy && history?.OlderThan is { } older && session is not null
                    ? Button("Older attempts", () => setHistoryCursor((session, older))) : Empty()),
            !historyBusy && history is { UnavailableCount: > 0 } partial
                ? TextBlock($"Unavailable history records while reading: {partial.UnavailableCount}.")
                    .TextWrapping(TextWrapping.Wrap).Padding(6)
                : Empty(),
            historyError is not null
                ? TextBlock("History unavailable: " + historyError).TextWrapping(TextWrapping.Wrap).Padding(6)
                : historyBusy
                    ? TextBlock("Reading local policy attempt history…").Padding(6)
                    : history is { Entries.Count: > 0 }
                        ? ScrollView(VStack(5, ForEach(history.Entries, entry => VStack(3,
                            TextBlock(entry.ObservedUtc.ToString("u") + " · " + entry.AttemptId).Bold().FontSize(12),
                            Field("Requested mode / evidence profile", entry.Mode + " / " + entry.Profile),
                            Field("Applied policy", entry.AppliedPolicy),
                            Field("Compilation", entry.Compilation),
                            Field("Verification", entry.Refusal.Length != 0 || entry.BackendFailure is not null
                                ? "NotRun" : "Unknown"),
                            Field("Qualification", entry.Qualification),
                            Field("Publication", entry.ManifestSha256 is null ? "NotRun" : "Admitted"),
                            entry.ManifestSha256 is { } manifest
                                ? Field("Publication manifest SHA-256", manifest) : Empty(),
                            entry.Refusal.Length != 0
                                ? VStack(2, Field("Refusal", entry.Refusal), Field("Evidence prerequisites", RefusalEvidence(entry.Refusal)))
                                : entry.Qualification == "Unknown"
                                    ? Field("Qualification evidence", "No confirmed verdict recorded for this attempt and implementation.")
                                    : Empty(),
                            Field("Original project revision", entry.ProjectRevision.ToString()),
                            entry.ImplementationSha256 is { } implementation
                                ? Field(entry.Version is 4 or 6 && entry.Evidence.Length == 1
                                    ? "HWIR implementation SHA-256" : "RTL implementation SHA-256", implementation)
                                : Field("Implementation", "None recorded"),
                            entry.Provenance is { } provenance ? Expander("Producer provenance", VStack(3,
                                Field("Root", provenance.RootId),
                                Field("Request SHA-256", provenance.RequestSha256),
                                Field("Snapshot SHA-256", provenance.SnapshotSha256),
                                Field("Producer image SHA-256", provenance.ProducerImageSha256),
                                Field("Producer source snapshot SHA-256", provenance.ProducerSourceSnapshotSha256),
                                Field("Producer receipt SHA-256", provenance.ProducerReceiptSha256))) : Empty(),
                            entry.Evidence.Length == 0
                                ? Field("Evidence", "None recorded")
                                : VStack(2, ForEach(entry.Evidence, item => HistoryEvidence(entry, item)))
                                    .Padding(3),
                            entry.TransitionProvenanceSha256 is { } transitionProvenance
                                ? HistoryEvidence(entry, new("transition-provenance", transitionProvenance)) : Empty(),
                            entry.HostPins is { } host ? Expander("Host response binding", VStack(3,
                                Field("Request SHA-256", host.RequestSha256),
                                Field("Response SHA-256", host.ResponseSha256))) : Empty(),
                            entry.BackendFailure is { } failure ? Expander("Backend failure binding", VStack(3,
                                Field("Request SHA-256", failure.RequestSha256),
                                Field("Snapshot SHA-256", failure.SnapshotSha256),
                                Field("Reported partial HWIR SHA-256", failure.PartialHwirSha256 ?? "Unavailable"),
                                failure.CheckpointSha256 is { } checkpoint
                                    ? Field("Reported checkpoint SHA-256", checkpoint) : Empty())) : Empty())
                            .Padding(5))))
                        : TextBlock("No local policy attempts on this page.").Padding(6)));

        Element Detail(EvidenceMatrixRow? row) => row is null
            ? VStack(8,
                TextBlock("Evidence Inspector").Bold().FontSize(16),
                TextBlock(Props.Stale ? "Stale · report access disabled. Refresh the accepted project." :
                    "Select a report row to inspect its exact provenance and missing proof gates."),
                TextBlock("First mismatch and witness jumps: Unmapped; no admitted relation.")
                    .FontSize(12).Opacity(0.7)).Padding(8)
            : VStack(4,
                TextBlock("Evidence Inspector · read-only").Bold().FontSize(16),
                Field("Artifact", row.ArtifactState.ToString()),
                Field("Evidence", row.Status.ToString()),
                Field("Claim", row.Claim),
                Field("Scope", row.Scope),
                Field("Method", row.Method.ToString()),
                Field("Producer", row.ProducerReport),
                Field("Independent", row.IndependentEvidence),
                TextBlock("Scope / verifier").Bold().FontSize(13).Padding(4),
                Field("Verifier", row.IndependentVerifier),
                TextBlock("Digest-bound inputs · provenance hints").Bold().FontSize(13).Padding(4),
                Field("Golden SHA", row.GoldenDigest),
                Field("Source SHA", row.SourceDigest),
                Field("HWIR SHA", row.HwirDigest),
                Field("RTL SHA", row.RtlDigest),
                Field("Target", row.Target),
                Field("Tool", row.Tool),
                Field("Toolchain SHA", row.ToolchainDigest),
                Field("Lock SHA", row.LockDigest),
                Field("Report SHA", row.ReportSha256),
                Field("Bytes", row.Bytes?.ToString() ?? "Unknown"),
                TextBlock("Assumptions / witness / diagnostics").Bold().FontSize(13).Padding(4),
                Field("Assumptions", row.Assumptions),
                Field("Coverage/bound", row.Coverage),
                Field("Witness", row.Counterexample),
                Field("Artifact IDs", row.ArtifactIds),
                TextBlock("First mismatch: " + row.MismatchLink).FontSize(12),
                TextBlock("Reason: " + UiSafetyPolicy.Preview(row.FailReason, 420))
                    .FontSize(12),
                Button("Copy diagnostic", CopyDiagnostic)
                    .AutomationName("Copy current evidence status, revision and diagnostic reason"),
                TextBlock("No EDA launch or manual qualification.")
                    .FontSize(11).Opacity(0.7)).Padding(8);

        Element MatrixView() => Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
            TextBlock("Verification reports and claims").Bold().FontSize(12)
                .Padding(8).Grid(row: 0, column: 0),
            ScrollView(VStack(4,
                table.Rows.Count == 0
                    ? WorkspaceChrome.Empty("No matching evidence",
                        "Adjust the search or method/status filters; no execution is implied.")
                    : Empty(),
                ForEach(table.Rows, Row)
            ).Padding(5)).Grid(row: 1, column: 0),
            HStack(8,
                Button("Previous", () => setPage(Math.Max(0, table.Page - 1)))
                    .IsEnabled(table.Page > 0).AutomationName("Previous evidence page"),
                TextBlock("Page " + (table.Page + 1) + " / " + table.Pages +
                    " · matches " + table.Matches).FontSize(12),
                Button("Next", () => setPage(Math.Min(table.Pages - 1, table.Page + 1)))
                    .IsEnabled(table.Page + 1 < table.Pages)
                    .AutomationName("Next evidence page")
            ).Padding(7).Grid(row: 2, column: 0));

        Element ReportView() => report is null
            ? WorkspaceChrome.Empty("No current report page",
                "Choose a SHA-pinned report row and activate 'Read report'. " +
                "Files above 256 KiB require a separate admitted bounded reader.")
            : Grid(
                columns: [GridSize.Star()],
                rows: [GridSize.Auto, GridSize.Star(), GridSize.Auto],
                VStack(4,
                    TextBlock("Captured report · inspected bytes only").Bold().FontSize(16),
                    TextBlock(UiSafetyPolicy.Preview(report.Observation, 280))
                        .FontSize(12),
                    TextBlock("SHA-256: " + report.Identity.Sha256 +
                        " · bytes: " + report.ByteLength +
                        " · UTF-16 characters: " + report.TotalCharacters)
                        .FontSize(11),
                    ForEach(report.Diagnostics.Take(12), (item, index) =>
                        TextBlock("Diagnostic " + (index + 1) + ": " +
                            UiSafetyPolicy.Preview(item, 180)).FontSize(12)
                            .WithKey("diag-" + index))
                ).Padding(8).Grid(row: 0, column: 0),
                ScrollView(TextBlock(report.Text).FontSize(12).Padding(9))
                    .Grid(row: 1, column: 0),
                HStack(8,
                    Button("First page", () => _ = InspectAsync(0))
                        .IsEnabled(!busy && report.Offset > 0),
                    TextBlock("Offset " + report.Offset + "/" + report.TotalCharacters)
                        .FontSize(12),
                    Button("Next page", () => _ = InspectAsync(report.NextOffset!.Value))
                        .IsEnabled(!busy && report.NextOffset.HasValue),
                    TextBlock("Witness values / VCD cursor: Unmapped (no typed sample link)")
                        .FontSize(12)
                ).Padding(8).Grid(row: 2, column: 0));

        Element CompareView() => VStack(10,
            TextBlock("Immutable snapshot comparison · byte identity only")
                .Bold().FontSize(17),
            baseline is null
                ? TextBlock("Pin a baseline of the currently accepted evidence rows.")
                : TextBlock("Baseline revision " + baseline.Revision +
                    " vs current revision " + matrix.Revision),
            comparison is null ? Empty() : VStack(8,
                comparison.InventoryComplete ? VStack(3,
                    TextBlock("Exact identical report identities: " + comparison.ExactMatches),
                    TextBlock("Only baseline: " + comparison.OnlyLeft +
                        " · only current: " + comparison.OnlyRight))
                    : TextBlock("Comparison unavailable · incomplete evidence inventory"),
                TextBlock(comparison.SameProject ? "Same project ID" :
                    "Different project IDs · no claims joined"),
                comparison.InventoryComplete
                    ? TextBlock("Metadata deltas for exactly matched report bytes: " +
                        Math.Min(12, comparison.ChangedRows.Count) + "/" +
                        comparison.TotalChangedRows + " shown").FontSize(12)
                    : Empty(),
                ForEach(comparison.ChangedRows.Take(12), (difference, index) =>
                    VStack(3,
                        TextBlock("Artifact " +
                            UiSafetyPolicy.Preview(difference.ArtifactId, 95)).Bold().FontSize(12),
                        TextBlock("Method: " + difference.MethodBefore + " → " +
                            difference.MethodAfter + " · Status: " +
                            difference.StatusBefore + " → " + difference.StatusAfter)
                            .FontSize(12),
                        TextBlock("Scope: " + UiSafetyPolicy.Preview(difference.ScopeBefore, 60) +
                            " → " + UiSafetyPolicy.Preview(difference.ScopeAfter, 60))
                            .FontSize(11)
                    ).WithKey("delta-" + index)),
                TextBlock(comparison.Explanation).FontSize(12)),
            TextBlock("A changed digest is unmatched; same-named PASS claims are not equivalent.")
                .FontSize(12).Opacity(0.7)).Padding(16);

        int lastPage = Math.Max(0, (qualification.Obligations.Count - 1) / 20);
        int currentPage = Math.Clamp(obligationPage, 0, lastPage);
        Element QualificationView()
            => ScrollView(VStack(8,
                TextBlock("Qualification obligations · read-only").Bold().FontSize(16),
                TextBlock(qualification.Gate + " · authority " + qualification.Authority +
                    " · independent decision " + qualification.IndependentDecision)
                    .Bold().TextWrapping(TextWrapping.Wrap),
                TextBlock("No approved Q scope or admitted independent receipts. Required means baseline; " +
                    "Unknown is not owner-approved N/A. No receipt is inferred from producer reports.")
                    .TextWrapping(TextWrapping.Wrap),
                Field("Snapshot applicability", qualification.Stale ? "Stale · historical metadata only" : "Accepted loader snapshot · not an admitted Q subject"),
                Field("Project / revision", qualification.Project + " / " + qualification.Revision),
                Field("Producer disposition", qualification.ProducerDisposition),
                Field("Producer publication binding", qualification.ProducerBinding),
                Field("Effective validation mode", qualification.EffectiveMode),
                Field("Run / variant", qualification.Run + " / " + qualification.Variant),
                Field("Producer profile", qualification.Profile),
                Field("Execution model", qualification.ExecutionModel),
                Field("Root", qualification.Root),
                Field("Root publication status", qualification.RootState),
                Field("HWIR artifact state", qualification.HwirState),
                Field("RTL artifact state", qualification.RtlState),
                Field("Manifest SHA", qualification.ManifestDigest),
                Field("Producer request SHA", qualification.ProducerRequestDigest),
                Field("Producer snapshot SHA", qualification.ProducerSnapshotDigest),
                Field("HWIR artifact bytes SHA", qualification.HwirArtifactDigest),
                Field("Canonical HWIR SHA (producer metadata)", qualification.CanonicalHwirDigest),
                Field("RTL artifact SHA", qualification.RtlDigest),
                Field("Mapping", qualification.Mapping),
                Field("Workspace target (scope unbound)", qualification.Target),
                lastPage == 0 ? Empty() : HStack(6,
                    Button("◀", () => setObligationPage?.Invoke(currentPage - 1)).IsEnabled(currentPage > 0),
                    TextBlock($"Obligations · {currentPage + 1} / {lastPage + 1}"),
                    Button("▶", () => setObligationPage?.Invoke(currentPage + 1)).IsEnabled(currentPage < lastPage)),
                ForEach(qualification.Obligations.Skip(currentPage * 20).Take(20), obligation => VStack(3,
                    TextBlock(obligation.Id + " · " + obligation.Subject).Bold().TextWrapping(TextWrapping.Wrap),
                    TextBlock("Applicability: " + obligation.Applicability + " · independent receipt: " + obligation.EvidenceState)
                        .TextWrapping(TextWrapping.Wrap),
                    TextBlock("Expected method: " + obligation.RequiredMethod).TextWrapping(TextWrapping.Wrap),
                    TextBlock("Actual method, assumptions, domain, coverage, signer and result: NotEstablished")
                        .FontSize(11).TextWrapping(TextWrapping.Wrap)).WithKey(obligation.Id)),
                TextBlock("No Q launch, signature validation, fallback or qualification action is available here.")
                    .TextWrapping(TextWrapping.Wrap)).Padding(8));

        Element Main() => mode switch
        {
            "Report" => ReportView(),
            "Qualification" => QualificationView(),
            "Compare" => CompareView(),
            "Traceability" when session is not null => Component<
                TraceabilityExplorerPanel, TraceabilityExplorerProps>(new(session, revision,
                    Props.Stale, Props.DefinitionTarget?.IsCurrent(session, revision, Props.Stale) == true
                        ? Props.DefinitionTarget.GraphNodeId : Props.SelectedNode,
                    Props.SelectNode, Props.TraceBaseline, Props.PinTraceBaseline))
                    .WithKey("s07-trace:" + session.Project.ProjectId + ":" + revision),
            _ => MatrixView()
        };

        Element Inspector() => ScrollView(mode == "Traceability"
            ? VStack(8,
                TextBlock("TRACE INSPECTOR").Bold(),
                TextBlock("Only one admitted SourceMap and default HWIR SHA pair enables Exact.").TextWrapping(TextWrapping.Wrap),
                TextBlock("A candidate RTL label never authorizes RTL or physical cross-probe.").TextWrapping(TextWrapping.Wrap),
                TextBlock("F12 requires a uniquely identified node and line in the current accepted revision.").TextWrapping(TextWrapping.Wrap),
                TextBlock("Reports remain Unqualified without independently admitted evidence.").TextWrapping(TextWrapping.Wrap))
                .Padding(8)
            : Detail(current));

        return Grid(
            columns: [GridSize.Star()],
            rows: [GridSize.Auto, GridSize.Auto, GridSize.Star()],
            VStack(3,
                TextBlock("Verification / Evidence").Bold().FontSize(19),
                TextBlock(Props.Stale ? "STALE · prior accepted capture" :
                    "Q Blocked · independent decision NotEstablished"),
                RefusedPolicyAttempt(),
                HistoricalPolicyStatus(),
                PolicyHistoryView(),
                TextBlock(session?.SelectedCSharpHlsRootId is { } root
                    ? "Root " + UiSafetyPolicy.Preview(root, 96) + " · formal execution unavailable here. Publication reports require a matching root and RTL digest."
                    : "Publication reports only · formal execution unavailable here. Simulation and timing reports do not establish equivalence.")
                    .FontSize(12).Opacity(0.75).TextWrapping(TextWrapping.Wrap)
            ).Padding(8).Grid(row: 0, column: 0),
            VStack(5,
                ScrollView(HStack(6,
                    TextBox(query, value =>
                    {
                        setQuery(value.Length > EvidenceTableProjection.MaxQuery
                            ? value[..EvidenceTableProjection.MaxQuery] : value);
                        setPage(0);
                    }, placeholderText: "Search claims, scope, reason, IDs")
                        .Width(235).AutomationName("Search evidence matrix"),
                    Button("Sort: " + sort, () =>
                    {
                        setSort(sort switch
                        {
                            "Claim" => "Scope",
                            "Scope" => "Method",
                            "Method" => "Status",
                            "Status" => "Reason",
                            _ => "Claim"
                        });
                        setPage(0);
                    }).AutomationName("Change evidence sort column"),
                    Button("Method: " + method, () =>
                    {
                        setMethod(method switch
                        {
                            "All" => "Formal",
                            "Formal" => "Coverage",
                            "Coverage" => "Equivalence",
                            "Equivalence" => "Golden-vs-RTL",
                            "Golden-vs-RTL" => "Unknown",
                            _ => "All"
                        });
                        setPage(0);
                    }).AutomationName("Cycle evidence method filter")
                )).ContentOrientation(ScrollingContentOrientation.Horizontal)
                    .HorizontalScrollMode(ScrollingScrollMode.Enabled),
                ScrollView(HStack(6,
                    FilterButton("All", status, setStatus),
                    FilterButton("NotRun", status, setStatus),
                    FilterButton("Blocked", status, setStatus),
                    FilterButton("Failed", status, setStatus),
                    FilterButton("Unqualified", status, setStatus),
                    FilterButton("Qualified", status, setStatus),
                    FilterButton("Unknown", status, setStatus)
                )).ContentOrientation(ScrollingContentOrientation.Horizontal)
                    .HorizontalScrollMode(ScrollingScrollMode.Enabled),
                TextBlock("Artifact: manifest-inspected · Execution: producer claim / Unknown · " +
                    "Evidence: no independent gate · Tool: NotInspected · " +
                    (matrix.InventoryRefused ? "inventory refused (count unknown)" :
                        "indexed " + matrix.Rows.Count + "/" + matrix.TotalRows +
                        (matrix.Truncated ? " (INCOMPLETE PREVIEW)" : "")) +
                    (notice.Length == 0 ? "" : " · " + notice))
                    .FontSize(11).Opacity(0.75)
            ).Padding(6).Grid(row: 1, column: 0),
            session is null
                ? WorkspaceChrome.Empty("No accepted publication",
                    "Use File > Open to validate studio.project.json; no report is inferred.")
                    .Grid(row: 2, column: 0)
                : Grid(
                    columns: [GridSize.Star(), GridSize.Px(EvidenceWorkspaceLayout.SideInspectorWidth(compact, inspectorOpen))],
                    rows: [GridSize.Star()],
                    Grid(
                        columns: [GridSize.Star()],
                        rows: [GridSize.Auto, GridSize.Star()],
                        ScrollView(HStack(6,
                            Button("Matrix", () => Navigate("Matrix"))
                                .AutomationName("Show evidence matrix"),
                            Button("Qualification", () => Navigate("Qualification"))
                                .AutomationName("Inspect blocked qualification obligations"),
                            Button("Report", () => Navigate("Report"))
                                .AutomationName("Show report text"),
                            Button("Traceability", () => Navigate("Traceability"))
                                .AutomationName("Inspect admitted source-map relations"),
                            Button("Compare", () => Navigate("Compare"))
                                .AutomationName("Compare pinned evidence sets"),
                            Button("Read report", () => _ = InspectAsync(0))
                                .IsEnabled(canRead && !busy)
                                .AutomationName("Read selected manifest-bound verification report"),
                            Button("Cancel read", CancelRead)
                                .IsEnabled(busy).AutomationName("Cancel current report read"),
                            Button("Pin baseline", () => { if (CurrentView() && !Props.Stale) setBaseline(matrix); })
                                .IsEnabled(!Props.Stale)
                                .AutomationName("Pin immutable evidence identity baseline"),
                            Button(inspectorOpen ? (compact ? "Back to evidence" : "Hide inspector") : "Show inspector",
                                () => setInspectorOpen(!inspectorOpen))
                                .AutomationName(inspectorOpen ? (compact ? "Return to evidence content" : "Hide evidence inspector") :
                                    "Show evidence inspector")
                        ).Padding(6)).ContentOrientation(ScrollingContentOrientation.Horizontal)
                            .HorizontalScrollMode(ScrollingScrollMode.Enabled).Grid(row: 0, column: 0),
                        (EvidenceWorkspaceLayout.ShowInlineInspector(compact, inspectorOpen)
                            ? Inspector() : Main()).Grid(row: 1, column: 0)
                    ).Grid(row: 0, column: 0),
                    !compact && inspectorOpen ? Inspector().Grid(row: 0, column: 1) : Empty()
                ).Grid(row: 2, column: 0)
        ).OnSizeChanged((_, args) =>
        {
            bool next = EvidenceWorkspaceLayout.ResolveCompact(args.NewSize.Width, compact);
            if (next != compact) setCompact(next);
        });
    }
}
