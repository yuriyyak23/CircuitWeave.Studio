using CircuitWeave.Studio.Integration;
using System.Text.Json;
#if STUDIO_BRIDGE_CAPTURE
using System.Collections.Immutable;
using System.Reflection;
using System.Security.Cryptography;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;
#endif

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Scalar resume uses Core semantic/BIR keys, which are distinct from
/// workspace-owned checkpoint artifact addresses. A live HB authority must
/// resolve ownership before any invocation.</summary>
public enum ScalarResumeRouteState { CapabilityUnknown, Unsupported, AuthorityUnavailable, InvocationUnavailable, ProjectApprovalUnavailable }

public sealed record ScalarResumeRequest(string RequestSha256, string SemanticStageSha256, string BirStageSha256,
    CSharpHlsStopStage Stop, CSharpHlsScheduledInput Schedule, StudioCSharpHlsValidationMode? RequestedMode);

public sealed record ScalarResumeRoute(ScalarResumeRouteState State, string Reason)
{
    // Export is an unsigned selection for independent review by the Host.
    // The local digest cannot authorize a resume.
    public static byte[] EncodeSelection(ScalarResumeRequest request, CancellationToken token)
    {
        byte[] schedule = ValidateSelection(request, token);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.scalar-resume-input/v1",
            request.RequestSha256, request.SemanticStageSha256, request.BirStageSha256,
            stop = request.Stop.ToString().ToLowerInvariant(),
            scheduleBase64 = schedule, scheduleSha256 = request.Schedule.Sha256
        }, JsonSerializerOptions.Web);
        token.ThrowIfCancellationRequested();
        if (bytes.Length > 2 * 1024 * 1024) throw new InvalidDataException("Resume selection exceeds the Core limit.");
        return bytes;
    }

    private static byte[] ValidateSelection(ScalarResumeRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(request.RequestedMode);
        if (!Digest(request.RequestSha256) || !Digest(request.SemanticStageSha256) || !Digest(request.BirStageSha256) ||
            request.Stop is not (CSharpHlsStopStage.Schedule or CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl))
            throw new InvalidDataException("Invalid Core scalar resume keys or stop.");
        if (request.Schedule is not { Bytes.Length: > 0 } schedule)
            throw new BridgeRetentionException(BridgeRetentionStatus.Missing, "missingSchedule · pinned --schedule required.");
        if (request.SemanticStageSha256 == request.BirStageSha256)
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Semantic and BIR stage keys must be distinct.");
        if (schedule.Bytes.Length > StudioArchitectureCapabilities.MaximumResumeScheduleBytes || !Digest(schedule.Sha256) ||
            schedule.ResumeCheckpoint is not null || schedule.ResumeSchedule is not null ||
            schedule.TemporalEdges is not null || schedule.TemporalTimeoutSeconds is not null ||
            schedule.Elastic is not null || schedule.ElasticReplay is not null || schedule.ElasticParent is not null ||
            schedule.ScalarMappingV3 || schedule.ScalarMappingV4 || schedule.FixedBindingV4 ||
            schedule.CompareForwarding || schedule.RetainSchedule ||
            schedule.StopAfter is { } stop && stop != request.Stop ||
            schedule.EmitRtl != (request.Stop == CSharpHlsStopStage.Rtl))
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Inconsistent fixed schedule or mixed resume routes.");
        byte[] approvedBytes = schedule.Bytes.ToArray();
        if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(approvedBytes)) != schedule.Sha256)
            throw new BridgeRetentionException(BridgeRetentionStatus.Untrusted, "Schedule bytes changed or differ from the approved pin.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(approvedBytes, new JsonDocumentOptions
                { MaxDepth = 12, AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out JsonElement schema) ||
                schema.ValueKind != JsonValueKind.String ||
                schema.GetString() is not ("circuitweave.schedule-constraints/v1" or "circuitweave.retained-schedule/v1"))
                throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Expected a supported fixed schedule schema.");
            if (!root.TryGetProperty("requestSha256", out JsonElement pin) || pin.ValueKind != JsonValueKind.String ||
                !pin.ValueEquals(request.RequestSha256))
                throw new BridgeRetentionException(BridgeRetentionStatus.Untrusted, "Pinned schedule belongs to a different request.");
            if (!HasScheduleRows(root, "timing", 128) || !HasScheduleRows(root, "resources", 32))
                throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Fixed schedule timing or resource inventory is missing or exceeds the Core bounds.");
            bool hasCertificate = root.TryGetProperty("certificate", out JsonElement certificate) && certificate.ValueKind == JsonValueKind.Object;
            if (schema.ValueEquals("circuitweave.retained-schedule/v1") ?
                !hasCertificate || !HasScheduleRows(certificate, "assignments", 128) :
                certificate.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
                throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Schedule certificate does not match the selected schema.");
        }
        catch (JsonException error)
        {
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Malformed fixed schedule input.", error);
        }
        token.ThrowIfCancellationRequested();
        return approvedBytes;

        static bool HasScheduleRows(JsonElement owner, string name, int maximum) =>
            owner.TryGetProperty(name, out JsonElement rows) && rows.ValueKind == JsonValueKind.Array &&
            rows.GetArrayLength() > 0 && rows.GetArrayLength() <= maximum &&
            rows.EnumerateArray().All(row => row.ValueKind == JsonValueKind.Object);
    }

    internal BridgeRetentionException Refusal(ScalarResumeRequest request, CancellationToken token)
    {
        _ = ValidateSelection(request, token);
        return new BridgeRetentionException(State switch
        {
            ScalarResumeRouteState.Unsupported => BridgeRetentionStatus.Incompatible,
            ScalarResumeRouteState.ProjectApprovalUnavailable => BridgeRetentionStatus.StaleOrRefused,
            ScalarResumeRouteState.InvocationUnavailable => BridgeRetentionStatus.AuthorityUnavailable,
            _ => BridgeRetentionStatus.AuthorityUnavailable
        }, Reason);
    }
}
public enum BridgeRetentionStatus { SdkAbsent, AuthorityUnavailable, Incompatible, Untrusted, Ready, StaleOrRefused,
    CommitUnknown, Missing, FreshRunRequired, Busy, Ambiguous }

public sealed record StudioBridgeUncertainAdvanceObservation(long ProposedGeneration, string ProposedLedgerSha256,
    long? ObservedGeneration, string? ObservedLedgerSha256);

public sealed class BridgeRetentionException(BridgeRetentionStatus status, string message, Exception? inner = null)
    : IOException($"HB {status} · {message}", inner)
{
    public BridgeRetentionStatus Status { get; } = status;
    public StudioBridgeUncertainAdvanceObservation? UncertainAdvance { get; internal init; }
    internal Func<CancellationToken, CSharpHlsVariantPin>? ReadOriginalVariant { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public PendingRamSave? PendingSave { get; internal init; }
}

public readonly record struct StudioBridgeCommitMeasurements(long Committed, long StaleOrRefused,
    long Canceled, long CommitUnknown, long Failed, long ElapsedStopwatchTicks);

public enum StudioBridgeCommitOutcome { Committed, StaleOrRefused, Canceled, CommitUnknown, Failed }
public enum StudioBridgeCommitOperation { Retain, Replace }

public sealed record StudioBridgeCommitOrigin(Guid CorrelationId, string ProjectId, string CaptureSha256,
    CSharpHlsProducerHost.ObservedPin? ReviewedPin, string ProducerIdentitySha256, string ProducerImageSha256,
    string ProducerSourceSnapshotSha256, string SystemRuntimeIdentitySha256, string FirtoolRuntimeIdentitySha256);

public sealed record StudioBridgeProjectPinMeasurement(Guid CorrelationId, long StopwatchFrequency,
    long LockAcquisitionTicks, long LockHeldTicks, int LedgerReads, long LedgerReadBytes, long LedgerReadTicks,
    int LedgerCommits, long LedgerPreparedBytes, long LedgerCommitTicks);

public sealed record StudioBridgeCommitMeasurement(string? RequestSha256, StudioBridgeCommitOutcome Outcome,
    TimeSpan Elapsed, long? ConfirmedGeneration, string? ConfirmedLedgerSha256)
{
    public bool? LeaseDelivered { get; init; }
    public StudioBridgeCommitOperation? Operation { get; init; }
    public StudioBridgeCommitOrigin? Origin { get; init; }
    public CSharpHlsProducerHost.ObservedPin? ConfirmedPin { get; init; }
    public TimeSpan? ConfirmedLedgerElapsed { get; init; }
    public bool? LedgerAdvanced { get; init; }
    public bool ConfirmedByReconciliation { get; init; }
    public long? PreCommitGeneration { get; init; }
    public string? PreCommitLedgerSha256 { get; init; }
    public StudioBridgeProjectPinMeasurement? ProjectPinMeasurement { get; init; }
}

internal interface IBridgeVariantSession
{
    string? ReopenDescription => null;
    bool? ScalarResumeAdvertised => null;
    bool? ProjectReuseAvailable => null;
    bool? ScalarHostAvailable => null;
    bool? TransitionHostAvailable => null;
    string? ApprovedRequestSha256 => null;
    (byte[] Bytes, string Capture, string Request) ReopenApproved(CancellationToken token) =>
        throw new BridgeRetentionException(BridgeRetentionStatus.AuthorityUnavailable, "No approved HB project selection.");
    string? ObservedProjectId { get; }
    CSharpHlsProducerHost.ObservedPin? LastConfirmedPin => null;
    bool RequiresReopen => false;
    void RefreshAfterRejectedDelivery(CSharpHlsProducerHost.ObservedPin expected, CancellationToken token) =>
        throw new BridgeRetentionException(BridgeRetentionStatus.AuthorityUnavailable, "HB revision read unavailable.");
    IDisposable? AcquireDeployment(CancellationToken token);
    CSharpHlsProducerHost.ObservedLease RetainObserved(CSharpHlsProjectCaptureRun capture, string requestSha256, CancellationToken token);
    CSharpHlsProducerHost.ObservedLease ReplaceObserved(CSharpHlsProjectCaptureRun capture, string requestSha256,
        CSharpHlsProducerHost.ObservedPin previous, CancellationToken token) =>
        throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Conditional project replacement unavailable.");
    CSharpHlsProducerHost.ObservedLease CommitObservedWithOrigin(CSharpHlsProjectCaptureRun capture, string requestSha256,
        StudioBridgeCommitOrigin origin, CancellationToken token) => origin.ReviewedPin is { } previous
            ? ReplaceObserved(capture, requestSha256, previous, token)
            : RetainObserved(capture, requestSha256, token);
    CSharpHlsVariantPin Retain(CSharpHlsSavedRamVariant saved, CancellationToken token);
    CSharpHlsVariantPin Retain(CSharpHlsSavedRamVariant saved, CancellationToken token, bool deferClaim) =>
        Retain(saved, token);
    CSharpHlsStageCheckpoint Reacquire(CSharpHlsSavedRamVariant saved, CancellationToken token);
    (CSharpHlsStageCheckpoint Bir, byte[] Architecture, byte[] Hwir) OpenPhysical(CSharpHlsSavedRamVariant saved, CancellationToken token) =>
        throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Exact physical checkpoints unavailable.");
    void Release(CSharpHlsSavedRamVariant saved, CancellationToken token);
}

public static partial class CSharpHlsProducerHost
{
    private static IBridgeVariantSession? bridgeSession;

    internal static void AttachBridge(IBridgeVariantSession session)
    {
        if (Interlocked.CompareExchange(ref bridgeSession, session, null) is not null)
            throw new InvalidOperationException("A HardwareBridge authority is already configured.");
    }

    public static BridgeRetentionStatus BridgeStatus => !HasBridgeCaptureSdk ? BridgeRetentionStatus.SdkAbsent :
        Volatile.Read(ref bridgeSession) is null ? BridgeRetentionStatus.AuthorityUnavailable : BridgeRetentionStatus.Ready;

    private static IBridgeVariantSession RequireBridge() => Volatile.Read(ref bridgeSession) ??
        throw new BridgeRetentionException(BridgeStatus, "A pinned SDK and configured durable workspace authority are required.");

    private static Task<T> WithBridgeAsync<T>(Func<IBridgeVariantSession, T> operation, CancellationToken token) =>
        Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            try
            {
                IBridgeVariantSession session = RequireBridge();
                using IDisposable? deployment = session.AcquireDeployment(token);
                token.ThrowIfCancellationRequested();
                return operation(session);
            }
#if STUDIO_BRIDGE_CAPTURE
            catch (CoreHlsPinConflictException conflict)
            {
                throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused,
                    "HB project ledger changed. Reopen the authoritative pin and review the current publication. " + conflict.Current.LedgerSha256, conflict);
            }
#endif
            catch (Exception e) when (e is not (OperationCanceledException or BridgeRetentionException or OutOfMemoryException))
            {
                throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused,
                    "Check project ownership, retained roots and semantic revision. " + e.Message, e);
            }
        }, token);

    public static string? ObservedProjectId => Volatile.Read(ref bridgeSession)?.ObservedProjectId;
    public static ObservedPin? LastConfirmedPin => Volatile.Read(ref bridgeSession)?.LastConfirmedPin;
    public static Task RefreshAfterRejectedDeliveryAsync(ObservedPin expected, CancellationToken token) =>
        WithBridgeAsync(session =>
        {
            session.RefreshAfterRejectedDelivery(expected, token);
            return true;
        }, token);

    public static bool RequiresProjectReopen => Volatile.Read(ref bridgeSession)?.RequiresReopen == true;
    public static bool? ScalarResumeAdvertised => Volatile.Read(ref bridgeSession)?.ScalarResumeAdvertised;
    /// <summary>A capability response alone cannot authorize an isolated Core
    /// invocation or resolve a workspace-owned checkpoint. No such invocation
    /// is attached by the current catalog contract.</summary>
    public static (ScalarResumeRouteState State, string Reason) TransitionStageRoute => Volatile.Read(ref bridgeSession) switch
    {
        null => (ScalarResumeRouteState.AuthorityUnavailable, "No HB authority."),
        { RequiresReopen: true } => (ScalarResumeRouteState.ProjectApprovalUnavailable, "Reopen the authoritative HB project revision."),
        { ReopenDescription: null } => (ScalarResumeRouteState.ProjectApprovalUnavailable, "Approved project reuse pins and current input lease provider required."),
        { ProjectReuseAvailable: false } => (ScalarResumeRouteState.Unsupported, "Atomic project reuse unavailable."),
        { ProjectReuseAvailable: null } => (ScalarResumeRouteState.CapabilityUnknown, "Atomic project reuse capability unknown."),
        { TransitionHostAvailable: false } => (ScalarResumeRouteState.Unsupported, "Core transition-stage-v1 unavailable."),
        { TransitionHostAvailable: null } => (ScalarResumeRouteState.CapabilityUnknown, "Transition-stage-v1 capability unknown."),
        _ => (ScalarResumeRouteState.InvocationUnavailable,
            "CompileReopenedTransitionAsync requires an isolated Host, approved transition digest and live HB lease. HWIR or CandidateOnly RTL only.")
    };

    public static string TransitionStageStatus
    {
        get
        {
            (ScalarResumeRouteState State, string Reason) route = TransitionStageRoute;
            return $"Blocked · {route.State} · {route.Reason}";
        }
    }

    public static ScalarResumeRoute ScalarResumeRoute => Volatile.Read(ref bridgeSession) switch
    {
        null => new(ScalarResumeRouteState.AuthorityUnavailable, "A durable HB workspace authority must be attached."),
        { ReopenDescription: null } => new(ScalarResumeRouteState.ProjectApprovalUnavailable,
            "The deployment must provide approved project reuse pins and a current input lease provider."),
        { ProjectReuseAvailable: false } => new(ScalarResumeRouteState.Unsupported,
            "Core project-reuse-v2 lacks CompileReopenedAsync or atomic lease revision checking."),
        { RequiresReopen: true } => new(ScalarResumeRouteState.ProjectApprovalUnavailable,
            "Reopen the authoritative HB project before resuming after a pin conflict or uncertain commit."),
        { ScalarHostAvailable: false } => new(ScalarResumeRouteState.Unsupported, "Core does not expose ResumeScalarAsync."),
        { ScalarHostAvailable: true } => new(ScalarResumeRouteState.InvocationUnavailable,
            "Core advertises ResumeScalarAsync. Blocked until an isolated Host binds the HB revision, input lease, schedule and stage store."),
        { ProjectReuseAvailable: true } => new(ScalarResumeRouteState.CapabilityUnknown,
            "CompileReopenedAsync alone does not establish scalar resume. Probe scalar-resume-v2."),
        { ScalarResumeAdvertised: null } => new(ScalarResumeRouteState.CapabilityUnknown, "Probe Core scalar-resume-v1 or project-reuse-v2."),
        { ScalarResumeAdvertised: false } => new(ScalarResumeRouteState.Unsupported, "Core does not advertise scalar resume."),
        _ => new(ScalarResumeRouteState.InvocationUnavailable,
            "An isolated HB-owned Core invocation with pinned schedule and stage store is required.")
    };

    /// <summary>Single admission boundary for scalar resume. Until HB exposes
    /// an isolated invocation, this route refuses without starting a process.</summary>
    public static Task<CSharpHlsProducerRunPreview> PrepareScalarResumeAsync(ScalarResumeRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        if (Volatile.Read(ref bridgeSession)?.ApprovedRequestSha256 is { } approved && approved != request.RequestSha256)
            throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused, "Scalar resume request differs from the approved HB project.");
        throw ScalarResumeRoute.Refusal(request, token);
    }
    public static string? ReopenDescription => Volatile.Read(ref bridgeSession)?.ReopenDescription;

    public static async Task<CSharpHlsProducerRunPreview> PrepareReopenedAsync(CSharpHlsProducerRuntimeProfile producer,
        YosysWslRuntimeProfile system, CancellationToken token, StudioCSharpHlsValidationMode? requestedMode = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        token.ThrowIfCancellationRequested();
        if (producer.Distribution != system.Distribution || !OperatingSystem.IsWindows() ||
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Reopen requires the pinned Windows x64 WSL host.");
        (byte[] Bytes, string Capture, string Request) restored = await WithBridgeAsync(session => session.ReopenApproved(token), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return await PrepareFrozenAsync(producer, system, restored.Bytes, token, null, null, null, null,
            restored.Capture, restored.Request, requestedMode).ConfigureAwait(false);
    }

    // Issued only from a committed HB retention. Never infer the previous
    // snapshot from the current project tree or the new capture.
    public sealed class ObservedPin
    {
        internal ObservedPin(string project, string snapshot, string capture, string compilerGraph) =>
            (ProjectId, SnapshotSha256, CaptureSha256, CompilerGraphSha256) = (project, snapshot, capture, compilerGraph);
        public string ProjectId { get; }
        public string SnapshotSha256 { get; }
        public string CaptureSha256 { get; }
        public string CompilerGraphSha256 { get; }
        public string? LedgerSha256 { get; internal init; }
        public long? Generation { get; internal init; }

        public static bool SameRevision(ObservedPin? left, ObservedPin? right) =>
            left is null ? right is null :
            right is not null && left.ProjectId == right.ProjectId && left.SnapshotSha256 == right.SnapshotSha256 &&
            left.CaptureSha256 == right.CaptureSha256 && left.CompilerGraphSha256 == right.CompilerGraphSha256 &&
            left.LedgerSha256 == right.LedgerSha256 && left.Generation == right.Generation;
    }

    public sealed class ObservedLease : IDisposable
    {
        public ObservedPin? Pin { get; internal init; }
        public StudioBridgeCommitMeasurement? CommitMeasurement { get; internal set; }
        private readonly object gate = new();
        private readonly Func<CancellationToken, byte[]> reuse;
        private readonly Action release;
        private readonly CSharpHlsProjectCaptureHostReceipt approvedReceipt;
        private readonly string requestPin;
        private bool disposed;

        internal ObservedLease(CSharpHlsProjectCaptureHostReceipt receipt, string request, Func<CancellationToken, byte[]> reuse, Action release)
        {
            approvedReceipt = receipt;
            requestPin = request;
            this.reuse = reuse;
            this.release = release;
        }

        public async Task<CSharpHlsProducerRunPreview> PrepareAsync(CSharpHlsProducerRuntimeProfile producer,
            YosysWslRuntimeProfile system, CSharpHlsProjectCaptureHostReceipt receipt,
            CSharpHlsScheduledInput? scheduled, CancellationToken token, StudioCSharpHlsValidationMode? requestedMode = null)
        {
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
            token.ThrowIfCancellationRequested();
            if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture !=
                System.Runtime.InteropServices.Architecture.X64 || producer.Distribution != system.Distribution ||
                receipt != approvedReceipt)
                throw new InvalidDataException("Incompatible retained capture or host runtime.");
            // HB revalidates the retained workspace and deployment synchronously.
            // Keep that work off the dispatcher and serialize it against disposal.
            byte[] bytes = await Task.Run(() =>
            {
                lock (gate)
                {
                    token.ThrowIfCancellationRequested();
                    ObjectDisposedException.ThrowIf(disposed, this);
                    return reuse(token);
                }
            }, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return await PrepareFrozenAsync(producer, system, bytes, token, receipt, null, scheduled, null,
                receipt.CaptureSha256, requestPin, requestedMode).ConfigureAwait(false);
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
            }
            release();
        }
    }

    public static async Task RetainObservedProjectAsync(CSharpHlsProjectCaptureRun capture,
        CSharpHlsProducerRunPreview approved, CancellationToken token)
    {
        using ObservedLease lease = await LeaseObservedProjectAsync(capture, approved, token).ConfigureAwait(false);
    }

    public static Task<ObservedLease> LeaseObservedProjectAsync(CSharpHlsProjectCaptureRun capture,
        CSharpHlsProducerRunPreview approved, CancellationToken token) =>
        LeaseObservedProjectAsync(capture, approved, null, token);

    public static Task<ObservedLease> LeaseObservedProjectAsync(CSharpHlsProjectCaptureRun capture,
        CSharpHlsProducerRunPreview approved, ObservedPin? previous, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        IBridgeVariantSession authority = RequireBridge();
        if (authority.ObservedProjectId is not { } projectId || approved.ProjectCaptureReceipt != capture.HostReceipt ||
            capture.CaptureBytes.LongLength != capture.HostReceipt.CaptureBytes || capture.CaptureBytes.Length == 0 ||
            capture.CaptureSha256 != capture.HostReceipt.CaptureSha256)
            throw new BridgeRetentionException(BridgeStatus, "No approved graph observations for this capture.");
        CSharpHlsProjectCaptureRun frozen = capture with { CaptureBytes = capture.CaptureBytes.ToArray() };
        string request = approved.RequestSha256.ToLowerInvariant();
        var origin = new StudioBridgeCommitOrigin(Guid.NewGuid(), projectId, frozen.CaptureSha256, previous,
            approved.ProducerIdentitySha256, approved.ProducerImageSha256, approved.ProducerSourceSnapshotSha256,
            approved.SystemIdentitySha256, approved.FirtoolRuntimeIdentitySha256);
        return WithBridgeAsync(session =>
        {
            if (!ReferenceEquals(session, authority))
                throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused, "HB session changed before retention.");
            var lease = session.CommitObservedWithOrigin(frozen, request, origin, token);
            if (lease.CommitMeasurement is { } measurement && measurement.Origin != origin)
                lease.CommitMeasurement = null;
            return lease;
        }, token);
    }

    public static Task<CSharpHlsStageCheckpoint> ReacquireRamVariantAsync(CSharpHlsSavedRamVariant saved, CancellationToken token) =>
        WithBridgeAsync(session => session.Reacquire(saved, token), token);

    public static Task ReleaseRamVariantAsync(CSharpHlsSavedRamVariant saved, CancellationToken token) =>
        WithBridgeAsync(session => { session.Release(saved, token); return true; }, token);

    // This describes the compiled SDK surface only. A launcher and an authority session
    // must still be provided by the deployment. It grants no execution permission.
    public static bool HasBridgeCaptureSdk =>
#if STUDIO_BRIDGE_CAPTURE
        true;
#else
        false;
#endif
}

#if STUDIO_BRIDGE_CAPTURE
/// <summary>Caller owns the configured SDK engine. Studio never handles workspace secrets.
/// Operations are synchronous SDK calls and must be made off the UI dispatcher.</summary>
public sealed class CSharpHlsBridgeWorkspace(CoreHlsCaptureEngineV1 engine)
{
    private static long committedCount, refusedCount, canceledCount, unknownCount, failedCount, commitTicks;
    private static StudioBridgeCommitMeasurement? latestCommitMeasurement;

    [System.Text.Json.Serialization.JsonIgnore]
    public static StudioBridgeCommitMeasurement? LatestCommitMeasurement => Volatile.Read(ref latestCommitMeasurement);

    public static StudioBridgeCommitMeasurements CommitMeasurements => new(
        Interlocked.Read(ref committedCount), Interlocked.Read(ref refusedCount),
        Interlocked.Read(ref canceledCount), Interlocked.Read(ref unknownCount),
        Interlocked.Read(ref failedCount), Interlocked.Read(ref commitTicks));
    private static bool ValidRevision(CoreHlsProjectPinV1 revision, string projectId, CoreHlsWorkspaceTrustV1 trust) =>
        revision.Schema == CoreHlsCaptureEngineV1.ProjectPinSchema && revision.ProjectId == projectId &&
        revision.LedgerSha256 is { Length: 64 } ledger && ledger.All(char.IsAsciiHexDigitLower) &&
        (trust switch
        {
            CoreHlsWorkspaceTrustV1.MachineHead => revision.Generation is null,
            CoreHlsWorkspaceTrustV1.HttpsAuthority or CoreHlsWorkspaceTrustV1.PinnedHttpsAuthority => revision.Generation is > 0,
            _ => false
        });

    private readonly CoreHlsCaptureEngineV1 bridge = VerifySdk(engine);

    internal static CoreHlsCaptureEngineV1 VerifySdk(CoreHlsCaptureEngineV1 engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        var sdk = typeof(CoreHlsCaptureEngineV1).Assembly;
        string? pin = typeof(CSharpHlsBridgeWorkspace).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(x => x.Key == "BridgeCaptureAssemblySha256")?.Value;
        if (sdk.GetName().Name != "HardwareBridge.CSharpCapture" || string.IsNullOrEmpty(sdk.Location))
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Expected a file-backed capture SDK.");
        using var dll = File.OpenRead(sdk.Location);
        if (!string.Equals(pin, Convert.ToHexString(SHA256.HashData(dll)), StringComparison.OrdinalIgnoreCase))
            throw new BridgeRetentionException(BridgeRetentionStatus.Untrusted, "Runtime SDK differs from the deployment pin.");
        if (CoreHlsCaptureEngineV1.Capabilities is not
            {
                SchemaVersion: "hardwarebridge/csharp-hls-capture-capabilities/v1",
                MinimumCaptureSchema: "circuitweave.csharp-hls-sdk-project-capture/v1",
                MaximumCaptureSchema: "circuitweave.csharp-hls-sdk-project-capture/v11",
                MinimumRequestSchema: "circuitweave.csharp-hls-request/v2",
                MaximumRequestSchema: "circuitweave.csharp-hls-request/v17",
                MaxRequestBytes: CSharpHlsProducerHost.MaximumRequestBytes,
                CompilerGraphDomain: "hardwarebridge/compiler-graph/v1",
                BindingReceiptSchema: "hardwarebridge/csc-request-binding-receipt/v1",
                FileObservationSchema: "circuitweave.csharp-hls-csc-fileio-etw-observation/v2",
                FileObservationAdmission: "NotAdmitted", ReopenTransfersCscEvidence: false
            })
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Incompatible capture or reopen semantics.");
        return engine;
    }

    // Called once by the deployment that owns the engine, authority and approved semantic contexts.
    // Resolve by the original capture and request, never by the current contents of a project path.
    public sealed record ObservedGraph(CoreHlsNodeObservationInputV1 Root,
        ImmutableArray<CoreHlsNodeObservationInputV1> References);

    public void AttachCatalog(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations = null) =>
        AttachCatalogCore(sourceProjectId, resolveContext, approvedObservations, null);

    // Pre-load trust still belongs to the deployment. Never derive expected pins from the running process.
    public void AttachCatalog(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations, CoreHlsDeploymentPinsV1 deployment)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        AttachCatalogCore(sourceProjectId, resolveContext, approvedObservations, deployment);
    }

    // The deployment owns selection and original pins. Its callback transfers
    // one live input lease per explicit reopen and must never perform capture.
    public void AttachCatalog(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectReusePinsV1 approved,
        Func<CancellationToken, (string Selection, CoreHlsCaptureEngineV1.InputLease Inputs)> acquireCurrent)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(acquireCurrent);
        AttachCatalogCore(sourceProjectId, resolveContext, approvedObservations, deployment, approved, acquireCurrent);
    }

    // Optional diagnostic from the deployment's Core probe. The unversioned
    // overloads make no assertion about scalar resume, including on restart.
    public void AttachCatalog(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectReusePinsV1 approved,
        Func<CancellationToken, (string Selection, CoreHlsCaptureEngineV1.InputLease Inputs)> acquireCurrent,
        ReadOnlyMemory<byte> scalarResumeV1)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(acquireCurrent);
        bool advertised = StudioArchitectureCapabilities.ReadScalarResumeV1(scalarResumeV1);
        AttachCatalogCore(sourceProjectId, resolveContext, approvedObservations, deployment, approved, acquireCurrent, advertised);
    }

    public void AttachCatalog(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectReusePinsV1 approved,
        Func<CancellationToken, (string Selection, CoreHlsCaptureEngineV1.InputLease Inputs)> acquireCurrent,
        ReadOnlyMemory<byte> scalarResumeV1, ReadOnlyMemory<byte> projectReuseV2)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(acquireCurrent);
        AttachCatalogCore(sourceProjectId, resolveContext, approvedObservations, deployment, approved, acquireCurrent,
            StudioArchitectureCapabilities.ReadScalarResumeV1(scalarResumeV1),
            StudioArchitectureCapabilities.ReadProjectReuseV2(projectReuseV2));
    }

    public void AttachCatalog(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectReusePinsV1 approved,
        Func<CancellationToken, (string Selection, CoreHlsCaptureEngineV1.InputLease Inputs)> acquireCurrent,
        ReadOnlyMemory<byte> scalarResumeV2, ReadOnlyMemory<byte> projectReuseV2, ReadOnlyMemory<byte>? transitionStageV1)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(acquireCurrent);
        var capabilities = StudioArchitectureCapabilities.ReadReopenCapabilities(projectReuseV2, scalarResumeV2, transitionStageV1);
        AttachCatalogCore(sourceProjectId, resolveContext, approvedObservations, deployment, approved, acquireCurrent,
            capabilities.ScalarResume, capabilities.AtomicReuse, capabilities.ScalarResume, capabilities.TransitionStage);
    }

    // SDK capability negotiation does not grant an isolated Host or a live lease.
    public void AttachReopenedCatalog(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectReusePinsV1 approved,
        Func<CancellationToken, (string Selection, CoreHlsCaptureEngineV1.InputLease Inputs)> acquireCurrent,
        ReadOnlyMemory<byte> reopenedStageV1, ReadOnlyMemory<byte> projectReuseV2)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(acquireCurrent);
        var stage = StudioArchitectureCapabilities.ReadReopenedStageV1(reopenedStageV1);
        bool reuse = StudioArchitectureCapabilities.ReadProjectReuseV2(projectReuseV2);
        if (stage.ProjectSdk != reuse || stage.TransitionSdk && !stage.ProjectSdk)
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Reopened stage and project reuse probes disagree.");
        AttachCatalogCore(sourceProjectId, resolveContext, approvedObservations, deployment, approved, acquireCurrent,
            stage.ProjectSdk && reuse, reuse, stage.ProjectSdk && reuse, stage.TransitionSdk && reuse);
    }

    private void AttachCatalogCore(string sourceProjectId, Func<string, string, CoreHlsRequestInputV2> resolveContext,
        Func<string, CancellationToken, ObservedGraph>? approvedObservations, CoreHlsDeploymentPinsV1? deployment,
        CoreHlsProjectReusePinsV1? approved = null,
        Func<CancellationToken, (string Selection, CoreHlsCaptureEngineV1.InputLease Inputs)>? acquireCurrent = null,
        bool? scalarResumeAdvertised = null, bool? projectReuseAvailable = null,
        bool? scalarHostAvailable = null, bool? transitionHostAvailable = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceProjectId);
        if (approved is not null && (approved.Project.ProjectId != sourceProjectId ||
            CoreHlsCaptureEngineV1.ProjectRequestReuseSchema != "hardwarebridge/project-request-reuse/v1"))
            throw new BridgeRetentionException(BridgeRetentionStatus.Incompatible, "Incompatible HB project or reuse schema.");
        if (sourceProjectId.Length > 128 || sourceProjectId.Any(char.IsControl))
            throw new ArgumentException("Invalid HB project identifier.", nameof(sourceProjectId));
        ArgumentNullException.ThrowIfNull(resolveContext);
        if (bridge.WorkspaceTrust is not (CoreHlsWorkspaceTrustV1.MachineHead or
            CoreHlsWorkspaceTrustV1.HttpsAuthority or CoreHlsWorkspaceTrustV1.PinnedHttpsAuthority))
            throw new BridgeRetentionException(BridgeRetentionStatus.AuthorityUnavailable, "A recognized durable HB workspace authority is required.");
        var session = new CatalogSession(this, sourceProjectId, resolveContext, approvedObservations, deployment,
            approved, acquireCurrent, scalarResumeAdvertised, projectReuseAvailable, scalarHostAvailable, transitionHostAvailable);
        using var lease = session.AcquireDeployment(CancellationToken.None);
        CSharpHlsProducerHost.AttachBridge(session);
    }

    private sealed class CatalogSession(CSharpHlsBridgeWorkspace workspace, string sourceId,
        Func<string, string, CoreHlsRequestInputV2> context,
        Func<string, CancellationToken, ObservedGraph>? observations, CoreHlsDeploymentPinsV1? deployment,
        CoreHlsProjectReusePinsV1? approved,
        Func<CancellationToken, (string Selection, CoreHlsCaptureEngineV1.InputLease Inputs)>? acquireCurrent,
        bool? scalarResumeAdvertised, bool? projectReuseAvailable, bool? scalarHostAvailable,
        bool? transitionHostAvailable) : IBridgeVariantSession
    {
        public bool? ScalarResumeAdvertised => scalarResumeAdvertised;
        public bool? ProjectReuseAvailable => projectReuseAvailable;
        public bool? ScalarHostAvailable => scalarHostAvailable;
        public bool? TransitionHostAvailable => transitionHostAvailable;
        public string? ApprovedRequestSha256 => approved?.RequestSha256;
        private int updating;
        private volatile bool requiresReopen;
        private volatile CSharpHlsProducerHost.ObservedPin? confirmed;
        public CSharpHlsProducerHost.ObservedPin? LastConfirmedPin => confirmed;
        public bool RequiresReopen => requiresReopen;

        public void RefreshAfterRejectedDelivery(CSharpHlsProducerHost.ObservedPin expected, CancellationToken token) =>
            SerializeProjectUpdate(() =>
            {
                if (!ReferenceEquals(expected, confirmed))
                    throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused, "HB approval superseded.");
                requiresReopen = true;
                var revision = workspace.bridge.ReadProjectPin(sourceId, token);
                if (!ValidRevision(revision, sourceId, workspace.bridge.WorkspaceTrust) ||
                    revision.Retention is not { } current || current.ProjectId != expected.ProjectId ||
                    current.CaptureSha256 != expected.CaptureSha256 || current.SnapshotSha256 != expected.SnapshotSha256 ||
                    current.CompilerGraphSha256 != expected.CompilerGraphSha256)
                    throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused,
                        "HB no longer holds the committed project. Reopen with independently approved pins.");
                confirmed = new(sourceId, current.SnapshotSha256, current.CaptureSha256, current.CompilerGraphSha256)
                    { LedgerSha256 = revision.LedgerSha256, Generation = revision.Generation };
                // This head was observed after Studio refused delivery.
                // Only an explicit approved reopen can clear the gate.
                return true;
            }, token);

        private T SerializeProjectUpdate<T>(Func<T> update, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Interlocked.CompareExchange(ref updating, 1, 0) != 0)
                throw new BridgeRetentionException(BridgeRetentionStatus.Busy, "HB project update or reopen in progress.");
            try { return update(); }
            finally { Volatile.Write(ref updating, 0); }
        }
        // The original overload delegates runtime protection to the external owner of the engine.
        public IDisposable? AcquireDeployment(CancellationToken token) => deployment is null ? null :
            CoreHlsCaptureEngineV1.AcquireDeploymentLease(deployment, token);

        public string? ObservedProjectId => observations is null ? null : sourceId;
        public string? ReopenDescription { get; } = approved is null ? null :
            $"{sourceId} · {approved.TargetFramework} / {approved.Configuration} · RID {approved.RuntimeIdentifier ?? "unspecified"}\nSelection {approved.SelectionSha256}\nSnapshot {approved.Project.SnapshotSha256}\nCapture {approved.Project.CaptureSha256}\nCompiler graph {approved.Project.CompilerGraphSha256}\nRequest {approved.RequestSha256}\nFresh Csc evidence is not transferred.";

        public (byte[] Bytes, string Capture, string Request) ReopenApproved(CancellationToken token) =>
            SerializeProjectUpdate(() => ReopenCore(token), token);

        private (byte[] Bytes, string Capture, string Request) ReopenCore(CancellationToken token)
        {
            if (approved is null || acquireCurrent is null)
                throw new BridgeRetentionException(BridgeRetentionStatus.AuthorityUnavailable, "No approved project reuse pins.");
            token.ThrowIfCancellationRequested();
            // Until the temporary run has been released and the authoritative head
            // reread, the old confirmation remains historical and replay stays closed.
            requiresReopen = true;
            try
            {
                var current = acquireCurrent(token);
                byte[] bytes;
                CoreHlsProjectPinV1 observed;
                using (var inputs = current.Inputs)
                {
                    var input = context(approved.Project.CaptureSha256, approved.RequestSha256);
                    var revision = workspace.bridge.ReadProjectPin(sourceId, token);
                    if (!ValidRevision(revision, sourceId, workspace.bridge.WorkspaceTrust) ||
                        revision.Retention != approved.Project)
                        throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused, "Approved project revision provenance is unavailable or changed.");
                    var request = workspace.bridge.ReopenProjectRequest(revision, approved, current.Selection, inputs, input,
                        requireFreshCscEvidence: false, token: token);
                    using (var bound = workspace.Admit(request, approved.Project.CaptureSha256, null, token))
                    {
                        if (bound.RequestSha256 != approved.RequestSha256 || bound.SnapshotSha256 != approved.Project.SnapshotSha256)
                            throw new BridgeRetentionException(BridgeRetentionStatus.Untrusted, "Reopened request or snapshot differs.");
                        bytes = request.RequestBytes.ToArray();
                    }
                    // Reopen and release can each advance the ledger. Only the
                    // authenticated head observed after release is current here.
                    observed = workspace.bridge.ReadProjectPin(sourceId, token);
                    if (!ValidRevision(observed, sourceId, workspace.bridge.WorkspaceTrust) || observed.Retention != approved.Project)
                        throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused,
                            "Approved project changed while releasing the reopened run. Reopen with independently approved pins.");
                    inputs.CheckLive();
                    token.ThrowIfCancellationRequested();
                }
                token.ThrowIfCancellationRequested();
                confirmed = new(sourceId, approved.Project.SnapshotSha256, approved.Project.CaptureSha256,
                    approved.Project.CompilerGraphSha256)
                    { LedgerSha256 = observed.LedgerSha256, Generation = observed.Generation };
                requiresReopen = false;
                return (bytes, approved.Project.CaptureSha256, approved.RequestSha256);
            }
            catch (CoreHlsReuseException error)
            {
                throw new BridgeRetentionException(error.Reason switch
                {
                    CoreHlsReuseRefusalV1.Incompatible => BridgeRetentionStatus.Incompatible,
                    CoreHlsReuseRefusalV1.Untrusted => BridgeRetentionStatus.Untrusted,
                    CoreHlsReuseRefusalV1.Missing => BridgeRetentionStatus.Missing,
                    CoreHlsReuseRefusalV1.FreshRunRequired => BridgeRetentionStatus.FreshRunRequired,
                    _ => BridgeRetentionStatus.StaleOrRefused
                }, $"{error.Reason} · {error.Message}", error);
            }
        }

        public CSharpHlsProducerHost.ObservedLease RetainObserved(CSharpHlsProjectCaptureRun capture, string requestSha256, CancellationToken token) =>
            CommitObserved(capture, requestSha256, null, token);

        public CSharpHlsProducerHost.ObservedLease ReplaceObserved(CSharpHlsProjectCaptureRun capture, string requestSha256,
            CSharpHlsProducerHost.ObservedPin previous, CancellationToken token)
        {
            return CommitObserved(capture, requestSha256, previous, token);
        }

        public CSharpHlsProducerHost.ObservedLease CommitObservedWithOrigin(CSharpHlsProjectCaptureRun capture, string requestSha256,
            StudioBridgeCommitOrigin origin, CancellationToken token) =>
            CommitObserved(capture, requestSha256, origin.ReviewedPin, token, origin);

        private CSharpHlsProducerHost.ObservedLease CommitObserved(CSharpHlsProjectCaptureRun capture, string requestSha256,
            CSharpHlsProducerHost.ObservedPin? reviewed, CancellationToken token, StudioBridgeCommitOrigin? origin = null)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            var outcome = StudioBridgeCommitOutcome.Failed;
            CSharpHlsProducerHost.ObservedPin? confirmedResult = null;
            CoreHlsProjectPinV1? preCommitRevision = null;
            StudioBridgeProjectPinMeasurement? projectPinMeasurement = null;
            Guid measurementCorrelationId = origin?.CorrelationId ?? Guid.Empty;
            TimeSpan? confirmedLedgerElapsed = null;
            bool? ledgerAdvanced = null;
            bool confirmedByReconciliation = false;
            CSharpHlsProducerHost.ObservedLease? deliveredLease = null;
            bool delivered = false;
            try
            {
                if (reviewed is not null && reviewed.ProjectId != sourceId)
                    throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused, "Project authority changed.");
                var result = SerializeProjectUpdate(() =>
                {
                    // Reopen can replace the reviewed approval even when the capture
                    // digest repeats. Check the original identity inside the update lane.
                    if (!ReferenceEquals(reviewed, confirmed))
                        throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused,
                            "The reviewed HB pin was superseded. Review the current project before replacement.");
                    return CommitCore(capture, requestSha256, reviewed is null ? null :
                        (reviewed.SnapshotSha256, reviewed.CaptureSha256), out confirmedResult,
                        out confirmedLedgerElapsed, out ledgerAdvanced, out confirmedByReconciliation,
                        out preCommitRevision, out projectPinMeasurement, measurementCorrelationId, start, token);
                }, token);
                deliveredLease = result;
                delivered = true;
                return result;
            }
            catch (OperationCanceledException) when (confirmedResult is null && token.IsCancellationRequested)
            {
                outcome = StudioBridgeCommitOutcome.Canceled;
                Interlocked.Increment(ref canceledCount);
                throw;
            }
            catch (BridgeRetentionException error) when (confirmedResult is null && error.Status == BridgeRetentionStatus.CommitUnknown)
            {
                outcome = StudioBridgeCommitOutcome.CommitUnknown;
                Interlocked.Increment(ref unknownCount);
                throw;
            }
            catch (BridgeRetentionException error) when (confirmedResult is null && error.Status == BridgeRetentionStatus.StaleOrRefused)
            {
                outcome = StudioBridgeCommitOutcome.StaleOrRefused;
                Interlocked.Increment(ref refusedCount);
                throw;
            }
            catch
            {
                if (confirmedResult is null) Interlocked.Increment(ref failedCount);
                throw;
            }
            finally
            {
                long end = System.Diagnostics.Stopwatch.GetTimestamp();
                if (confirmedResult is not null)
                {
                    outcome = StudioBridgeCommitOutcome.Committed;
                    Interlocked.Increment(ref committedCount);
                }
                Interlocked.Add(ref commitTicks, end - start);
                string? requestPin = requestSha256 is { Length: 64 } && requestSha256.All(char.IsAsciiHexDigit)
                    ? requestSha256.ToLowerInvariant() : null;
                var measurement = new StudioBridgeCommitMeasurement(requestPin, outcome,
                    System.Diagnostics.Stopwatch.GetElapsedTime(start, end), confirmedResult?.Generation, confirmedResult?.LedgerSha256)
                    {
                        LeaseDelivered = confirmedResult is null ? null : delivered,
                        ConfirmedLedgerElapsed = confirmedLedgerElapsed,
                        LedgerAdvanced = ledgerAdvanced,
                        ConfirmedByReconciliation = confirmedByReconciliation,
                        Operation = reviewed is null ? StudioBridgeCommitOperation.Retain : StudioBridgeCommitOperation.Replace,
                        Origin = origin,
                        ConfirmedPin = confirmedResult,
                        PreCommitGeneration = preCommitRevision?.Generation,
                        PreCommitLedgerSha256 = preCommitRevision?.LedgerSha256,
                        ProjectPinMeasurement = projectPinMeasurement
                    };
                if (deliveredLease is not null) deliveredLease.CommitMeasurement = measurement;
                Volatile.Write(ref latestCommitMeasurement, measurement);
            }
        }

        private CSharpHlsProducerHost.ObservedLease CommitCore(CSharpHlsProjectCaptureRun capture, string requestSha256,
            (string Snapshot, string Capture)? expected, out CSharpHlsProducerHost.ObservedPin? confirmedResult,
            out TimeSpan? confirmedLedgerElapsed, out bool? ledgerAdvanced,
            out bool confirmedByReconciliation, out CoreHlsProjectPinV1? preCommitRevision,
            out StudioBridgeProjectPinMeasurement? projectPinMeasurement, Guid measurementCorrelationId,
            long started, CancellationToken token)
        {
            confirmedResult = null;
            confirmedLedgerElapsed = null;
            ledgerAdvanced = null;
            confirmedByReconciliation = false;
            preCommitRevision = null;
            projectPinMeasurement = null;
            token.ThrowIfCancellationRequested();
            if (requiresReopen)
                throw new BridgeRetentionException(BridgeRetentionStatus.CommitUnknown,
                    "Reopen the authoritative HB project before another update.");
            workspace.bridge.CheckProjectUpdate(sourceId, capture.CaptureSha256.ToLowerInvariant(), expected);
            var graph = observations?.Invoke(capture.CaptureSha256, token) ??
                throw new InvalidDataException("Approved root and reference observations are unavailable.");
            var input = context(capture.CaptureSha256, requestSha256);
            var bound = workspace.BindObservedGraph(graph.Root, graph.References, capture.CaptureBytes,
                capture.CaptureSha256, input, token);
            try
            {
                if (!string.Equals(bound.RequestSha256, requestSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("HB binding differs from the approved Core request.");
                CoreHlsProjectPinV1 committed;
                // Binding acquires a lease and can advance the ledger itself.
                // Compare the reviewed project identity after that acquisition.
                var revision = workspace.bridge.ReadProjectPin(sourceId, token);
                if (!ValidRevision(revision, sourceId, workspace.bridge.WorkspaceTrust) ||
                    (expected is null ? revision.Retention is not null :
                        revision.Retention is not { } prior || prior.ProjectId != sourceId ||
                        prior.SnapshotSha256 != expected.Value.Snapshot || prior.CaptureSha256 != expected.Value.Capture ||
                        prior.CompilerGraphSha256 != confirmed?.CompilerGraphSha256))
                    throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused,
                        "HB project changed before replacement. Reopen and review the current pin.");
                // Preserve the exact authenticated CAS base even when ReplaceProjectPin
                // returns an uncertain acknowledgement or throws after entering the CAS.
                preCommitRevision = revision;
                try
                {
#if STUDIO_BRIDGE_PROJECT_PIN_MEASUREMENTS_V1
                    if (measurementCorrelationId == Guid.Empty)
                        committed = bound.ReplaceProjectPin(revision, token);
                    else
                    {
                        CoreHlsProjectPinMeasurementV1? pinMeasurement = null;
                        try
                        {
                            committed = bound.ReplaceProjectPin(revision, measurementCorrelationId,
                                out pinMeasurement, token);
                        }
                        finally
                        {
                            if (pinMeasurement?.CorrelationId == measurementCorrelationId &&
                                pinMeasurement.StopwatchFrequency == System.Diagnostics.Stopwatch.Frequency)
                                projectPinMeasurement = new StudioBridgeProjectPinMeasurement(pinMeasurement.CorrelationId,
                                    pinMeasurement.StopwatchFrequency, pinMeasurement.LockAcquisitionTicks,
                                    pinMeasurement.LockHeldTicks, pinMeasurement.LedgerReads, pinMeasurement.LedgerReadBytes,
                                    pinMeasurement.LedgerReadTicks, pinMeasurement.LedgerCommits,
                                    pinMeasurement.LedgerPreparedBytes, pinMeasurement.LedgerCommitTicks);
                        }
                    }
#else
                    committed = bound.ReplaceProjectPin(revision, token);
#endif
                }
                catch (CoreHlsPinConflictException)
                {
                    // A CAS conflict proves this attempted write did not commit, but
                    // it also means our reviewed revision is no longer authoritative.
                    // Retain the prior lease until an explicit reopen/review.
                    requiresReopen = true;
                    throw;
                }
                catch (CoreHlsAdvanceUncertainException ex)
                {
                    requiresReopen = true;
                    // Never repeat a write after losing its acknowledgement. Only
                    // HB can confirm the project, live lease and exact request.
                    try
                    {
                        using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        committed = bound.ReconcileProjectRequest(revision, ex, input, recovery.Token);
                        confirmedByReconciliation = true;
                        requiresReopen = false;
                    }
                    catch (CoreHlsPinConflictException conflict)
                    {
                        var observed = conflict.Current;
                        var cause = new AggregateException(ex, conflict);
                        if (!ValidRevision(observed, sourceId, workspace.bridge.WorkspaceTrust))
                            throw new BridgeRetentionException(BridgeRetentionStatus.CommitUnknown,
                                "HB could not confirm the project revision after the interrupted advance. Reopen before updating.",
                                cause)
                            {
                                UncertainAdvance = ObserveAdvance(ex, null)
                            };
                        if (observed == revision)
                            throw new BridgeRetentionException(BridgeRetentionStatus.CommitUnknown,
                                "HB still reports the revision used for the update. The proposed advance is unconfirmed. Reopen before updating.",
                                cause)
                            {
                                UncertainAdvance = ObserveAdvance(ex, observed)
                            };
                        throw new BridgeRetentionException(BridgeRetentionStatus.StaleOrRefused,
                            "HB reports a different revision after the interrupted advance. Reopen and review the current revision.",
                            cause)
                        {
                            UncertainAdvance = ObserveAdvance(ex, observed)
                        };
                    }
                    catch (Exception recoveryError) when (recoveryError is not OutOfMemoryException)
                    {
                        throw new BridgeRetentionException(BridgeRetentionStatus.CommitUnknown,
                            "HB project update was not confirmed. Reopen using independently approved project pins.",
                            new AggregateException(ex, recoveryError))
                        {
                            UncertainAdvance = ObserveAdvance(ex, null)
                        };
                    }
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    // Without HB's proposed ledger there is no safe read-back
                    // that could distinguish this write from another writer.
                    requiresReopen = true;
                    throw new BridgeRetentionException(BridgeRetentionStatus.CommitUnknown,
                        "HB update has no authenticated acknowledgement. Reopen before replay.", error);
                }
                // Durable CAS has returned. Delivery cancellation, lease transfer
                // or dialog disposal cannot roll back the authority's decision.
                var project = committed.Retention!;
                var acceptedPin = new CSharpHlsProducerHost.ObservedPin(project.ProjectId, project.SnapshotSha256,
                    project.CaptureSha256, project.CompilerGraphSha256)
                    { LedgerSha256 = committed.LedgerSha256, Generation = committed.Generation };
                confirmed = acceptedPin;
                confirmedResult = acceptedPin;
                confirmedLedgerElapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
                ledgerAdvanced = committed.Generation != revision.Generation || committed.LedgerSha256 != revision.LedgerSha256;
                return bound.TransferLease(project, requestSha256, capture.HostReceipt, input, AcquireDeployment, acceptedPin);

                static StudioBridgeUncertainAdvanceObservation ObserveAdvance(CoreHlsAdvanceUncertainException pending,
                    CoreHlsProjectPinV1? observed) => new(pending.ProposedGeneration, pending.ProposedLedgerSha256,
                        observed?.Generation, observed?.LedgerSha256);
            }
            catch (Exception primary)
            {
                ReleaseAfterFailure(primary, bound.Dispose);
                throw;
            }
        }

        private static string Project(CSharpHlsSavedRamVariant saved) =>
            "studio-ram-" + saved.Receipt.ManifestSha256.ToLowerInvariant();

        private static string[] Keys(CSharpHlsSavedRamVariant saved)
        {
            string?[] keys = [saved.BirCheckpointSha256, saved.Architecture.ArchitectureCheckpointSha256,
                saved.Architecture.HwirCheckpointSha256];
            if (keys.Any(x => x is not { Length: 64 } || !x.All(char.IsAsciiHexDigitLower)) ||
                keys.Distinct().Count() != 3)
                throw new InvalidDataException("Three distinct BIR, Architecture and HWIR checkpoints are required.");
            return keys.Select(x => x!).ToArray();
        }

        private void CheckRequest(CoreHlsProjectRetentionV1 project, CSharpHlsSavedRamVariant saved, CancellationToken token)
        {
            if (project.CaptureSha256 != saved.CaptureSha256)
                throw new InvalidDataException("Capture differs from the retained project.");
            using var bound = workspace.Reopen(project, context(project.CaptureSha256, saved.Result.RequestSha256), token);
            if (!string.Equals(bound.RequestSha256, saved.Result.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
                bound.SnapshotSha256 != project.SnapshotSha256)
                throw new InvalidDataException("Semantic revision changed. A compatible fresh run is required.");
        }

        public CSharpHlsVariantPin Retain(CSharpHlsSavedRamVariant saved, CancellationToken token) =>
            Retain(saved, token, deferClaim: false);

        public CSharpHlsVariantPin Retain(CSharpHlsSavedRamVariant saved, CancellationToken token, bool deferClaim)
        {
            var project = workspace.bridge.GetProjectRetention(sourceId);
            CheckRequest(project, saved, token);
            var available = workspace.FindCheckpoints(project, [], token);
            var roots = Keys(saved).Select(key => available.Single(x => x.StageKeySha256 == key)).ToArray();
            _ = OpenBir(saved, project, roots.Single(x => x.StageKeySha256 == saved.BirCheckpointSha256), token);
            foreach (var root in roots.Where(x => x.StageKeySha256 != saved.BirCheckpointSha256))
                _ = workspace.OpenCheckpoint(project, root, token);
            var identity = workspace.Retain(project, Project(saved) + "-" + Guid.NewGuid().ToString("N"), roots, token, deferClaim);
            return new(sourceId, identity.VariantProjectId, identity.RetentionId, project.CaptureSha256,
                project.SnapshotSha256, project.CompilerGraphSha256,
                identity.Roots.Select(x => new CSharpHlsVariantRoot(x.Stage, x.StageKeySha256, x.ArtifactSha256)).ToImmutableArray());
        }

        private VariantIdentity Identity(CSharpHlsSavedRamVariant saved)
        {
            saved.BridgePin?.Validate(saved.CaptureSha256, saved.BirCheckpointSha256, saved.Architecture);
            if (saved.BridgePin is not { } pin || pin.SourceProjectId != sourceId ||
                !pin.VariantProjectId.StartsWith(Project(saved) + "-", StringComparison.Ordinal) ||
                !Guid.TryParseExact(pin.VariantProjectId[(Project(saved).Length + 1)..], "N", out _) || pin.CaptureSha256 != saved.CaptureSha256 ||
                pin.Roots.IsDefault || pin.Roots.Length != 3 || pin.Roots.Any(x => x is not { Stage: "checkpoint" }) ||
                !Keys(saved).ToHashSet(StringComparer.Ordinal).SetEquals(pin.Roots.Select(x => x.StageKeySha256)))
                throw new InvalidDataException("Variant owner or checkpoint set differs from the catalog.");
            return new(new(sourceId, pin.SnapshotSha256, pin.CaptureSha256, pin.CompilerGraphSha256),
                pin.VariantProjectId, pin.RetentionId, pin.Roots.Select(x =>
                    new CoreHlsCompilerStageRootV1(x.Stage, x.StageKeySha256, x.ArtifactSha256, true)).ToImmutableArray());
        }

        public CSharpHlsStageCheckpoint Reacquire(CSharpHlsSavedRamVariant saved, CancellationToken token)
        {
            var identity = Identity(saved);
            var receipt = workspace.Rebind(identity, token);
            using var bound = workspace.ReopenVariant(receipt, context(receipt.Source.CaptureSha256, saved.Result.RequestSha256), token);
            CheckVariantRequest(bound, saved, receipt.Source);
            return OpenBir(saved, receipt.Variant,
                identity.Roots.Single(x => x.StageKeySha256 == saved.BirCheckpointSha256), token);
        }

        private CSharpHlsStageCheckpoint OpenBir(CSharpHlsSavedRamVariant saved,
            CoreHlsProjectRetentionV1 project, CoreHlsCompilerStageRootV1 root, CancellationToken token)
        {
            if (!string.Equals(saved.Architecture.SnapshotSha256, saved.Result.CoreSnapshotSha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Saved RAM architecture differs from the publication snapshot.");
            var bir = workspace.OpenCheckpoint(project, root, token);
            var inspected = CSharpHlsProducerHost.InspectRamBir(bir.Bytes,
                expectedSemanticSnapshotSha256: saved.Result.CoreSnapshotSha256, token: token)!;
            if (!string.Equals(inspected.BoundarySha256, saved.Architecture.RamBirSha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Authoritative checkpoint differs from the published BIR.");
            return bir;
        }

        public (CSharpHlsStageCheckpoint Bir, byte[] Architecture, byte[] Hwir) OpenPhysical(CSharpHlsSavedRamVariant saved, CancellationToken token)
        {
            var identity = Identity(saved);
            var receipt = workspace.Rebind(identity, token);
            using var bound = workspace.ReopenVariant(receipt, context(receipt.Source.CaptureSha256, saved.Result.RequestSha256), token);
            CheckVariantRequest(bound, saved, receipt.Source);
            var project = receipt.Variant;
            byte[] Open(string? pin) => workspace.OpenCheckpoint(project,
                identity.Roots.Single(x => x.StageKeySha256 == pin), token).Bytes.ToArray();
            return (OpenBir(saved, project,
                    identity.Roots.Single(x => x.StageKeySha256 == saved.BirCheckpointSha256), token),
                Open(saved.Architecture.ArchitectureCheckpointSha256),
                Open(saved.Architecture.HwirCheckpointSha256));
        }

        private static void CheckVariantRequest(BoundRequest bound, CSharpHlsSavedRamVariant saved,
            CoreHlsProjectRetentionV1 source)
        {
            if (bound.CaptureSha256 != saved.CaptureSha256 || bound.SnapshotSha256 != source.SnapshotSha256 ||
                !string.Equals(bound.RequestSha256, saved.Result.RequestSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Reopened physical variant differs from the saved request.");
        }

        public void Release(CSharpHlsSavedRamVariant saved, CancellationToken token) =>
            workspace.Release(Identity(saved), token);
    }

    /// <summary>Only accepts output from the approved launcher. The SDK verifies the full
    /// evaluated graph, launch identities, target receipts, response bytes and child processes.</summary>
    public BoundRequest BindObservedGraph(CoreHlsNodeObservationInputV1 root,
        IReadOnlyList<CoreHlsNodeObservationInputV1> references, ReadOnlyMemory<byte> evaluatedCapture,
        string captureSha256, CoreHlsRequestInputV2 context, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(references);
        token.ThrowIfCancellationRequested();
        if (references.Count > 64 || evaluatedCapture.Length is < 1 or > CSharpHlsProducerHost.MaximumRequestBytes)
            throw new InvalidDataException("Capture graph exceeds the supported bounds.");
        byte[] capture = evaluatedCapture.ToArray();
        CheckDigest(capture, captureSha256);
        long remaining = 64L * 1024 * 1024;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var primary = Freeze(root);
        var children = references.Take(65).Select(Freeze).ToArray();
        if (children.Length != references.Count || children.Length > 64)
            throw new InvalidDataException("Capture graph changed while reading.");
        var bound = bridge.CaptureAndBindWithObservation(primary.HostLog, primary.HostLogSha256,
            primary.TargetInputReceipt, primary.ResponseSnapshot, capture, captureSha256, context,
            primary.Observation, primary.Pins, token, children);
        return Admit(bound.Request, captureSha256, children.Length, token);

        CoreHlsNodeObservationInputV1 Freeze(CoreHlsNodeObservationInputV1 node)
        {
            token.ThrowIfCancellationRequested();
            if (node is not { ProjectId.Length: > 0 and <= 256, HostLog.Length: > 0 and <= 4194304,
                TargetInputReceipt.Length: > 0 and <= 2097152, ResponseSnapshot.Length: > 0 and <= 2097152,
                Observation.Length: > 0 and <= 2097152, Pins.Inputs: not null } || !ids.Add(node.ProjectId))
                throw new InvalidDataException("Missing, oversized or duplicate graph observation.");
            remaining -= node.HostLog.Length + node.TargetInputReceipt.Length + node.ResponseSnapshot.Length + node.Observation.Length;
            if (remaining < 0) throw new InvalidDataException("Graph observations exceed 64 MiB.");
            var inputs = node.Pins.Inputs.Take(HardwareBridgeCscFileIoObservationV2Reader.MaximumInputCount + 1).ToImmutableArray();
            if (inputs.Length > HardwareBridgeCscFileIoObservationV2Reader.MaximumInputCount ||
                inputs.Length != node.Pins.Inputs.Count || inputs.Any(input => input is null))
                throw new InvalidDataException("Invalid file observation input count.");
            return node with { HostLog = node.HostLog.ToArray(), TargetInputReceipt = node.TargetInputReceipt.ToArray(),
                ResponseSnapshot = node.ResponseSnapshot.ToArray(), Observation = node.Observation.ToArray(),
                Pins = node.Pins with { Inputs = inputs } };
        }
    }

    public BoundRequest Reopen(CoreHlsProjectRetentionV1 expected, CoreHlsRequestInputV2 context, CancellationToken token)
    {
        var request = bridge.ReopenProject(expected, context, token);
        return Admit(request, expected.CaptureSha256, null, token);
    }

    private BoundRequest ReopenVariant(CoreHlsVariantRetentionV1 receipt, CoreHlsRequestInputV2 context,
        CancellationToken token)
    {
        var request = bridge.ReopenPhysicalVariant(receipt, context, token);
        return Admit(request, receipt.Source.CaptureSha256, null, token);
    }

    private BoundRequest Admit(CoreHlsCompilationRequestV1 request, string capture, int? children, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (request.Run.CaptureSha256 != capture || request.RequestBytes.Length is < 1 or > CSharpHlsProducerHost.MaximumRequestBytes ||
                children.HasValue && (request.Run.FileObservation is null || request.Run.Evidence is null ||
                    request.Run.ReferencedNodeObservations.Count != children.Value) ||
                !children.HasValue && (request.Run.FileObservation is not null || request.Run.Evidence is not null ||
                    request.Run.ReferencedNodeObservations.Count != 0))
                throw new InvalidDataException("Unexpected capture identity or observation scope.");
            CheckDigest(request.RequestBytes, request.RequestSha256);
            CSharpHlsProducerHost.ValidateLegacyRequestVersion(request.RequestBytes);
            token.ThrowIfCancellationRequested();
            return new(bridge, request);
        }
        catch (Exception primary)
        {
            ReleaseAfterFailure(primary, () => bridge.Release(request.Run));
            throw;
        }
    }

    // Cleanup has a separate authority outcome. Preserve the original exception
    // and its observation so callers can still classify cancellation or CommitUnknown.
    private static void ReleaseAfterFailure(Exception primary, Action release)
    {
        try { release(); }
        catch (Exception cleanup) when (cleanup is not OutOfMemoryException)
        {
            primary.Data["CircuitWeave.Studio.BridgeReleaseFailure"] = cleanup;
        }
    }

    private static void CheckDigest(byte[] data, string pin)
    {
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(data)), pin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("HardwareBridge bytes differ from their SHA-256 pin.");
    }

    public sealed class BoundRequest : IDisposable
    {
        private readonly CoreHlsCaptureEngineV1 owner;
        private readonly CoreHlsCompilationRequestV1 request;
        private readonly object gate = new();
        private bool released;

        internal BoundRequest(CoreHlsCaptureEngineV1 owner, CoreHlsCompilationRequestV1 request)
        {
            this.owner = owner;
            this.request = request;
        }

        public string RequestSha256 => request.RequestSha256;
        public string SnapshotSha256 => request.Run.SnapshotSha256;
        public string CaptureSha256 => request.Run.CaptureSha256;
        public bool HasLaunchObservation => request.Run.FileObservation is not null;
        public int ReferencedObservationCount => request.Run.ReferencedNodeObservations.Count;

        internal CSharpHlsProducerHost.ObservedLease TransferLease(CoreHlsProjectRetentionV1 project,
            string pin, CSharpHlsProjectCaptureHostReceipt receipt, CoreHlsRequestInputV2 input,
            Func<CancellationToken, IDisposable?> deployment, CSharpHlsProducerHost.ObservedPin acceptedPin)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                var engine = owner;
                var run = request.Run;
                var root = input.Root with { ParameterTypes = input.Root.ParameterTypes.ToImmutableArray() };
                var intent = input.Intent;
                var target = input.Target;
                var companion = input.CanonicalCompanionJson.ToArray();
                // Only the run changes owner. Do not retain the original serialized request or its artifact.
                var lease = new CSharpHlsProducerHost.ObservedLease(receipt, pin, token =>
                {
                    using var protection = deployment(token);
                    // A long-lived dialog may outlast its original lease. Only HB
                    // can renew a live run. Expiry is a refusal, never a recapture.
                    engine.RenewLease(run, token);
                    var result = engine.ReuseProjectRequest(project, run, pin, root, intent, target, companion, token);
                    if (!ReferenceEquals(result.Run, run) || result.RequestSha256 != pin)
                        throw new InvalidDataException("HB returned a different lease or scalar identity.");
                    return result.RequestBytes;
                }, () => engine.Release(run))
                {
                    Pin = acceptedPin
                };
                released = true;
                return lease;
            }
        }

        internal CoreHlsProjectPinV1 ReplaceProjectPin(CoreHlsProjectPinV1 expected, CancellationToken token)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                token.ThrowIfCancellationRequested();
                var committed = owner.ReplaceProjectPin(expected, request.Run, token);
                ValidateCommit(expected, committed);
                return committed;
            }
        }
#if STUDIO_BRIDGE_PROJECT_PIN_MEASUREMENTS_V1
        internal CoreHlsProjectPinV1 ReplaceProjectPin(CoreHlsProjectPinV1 expected, Guid correlationId,
            out CoreHlsProjectPinMeasurementV1? measurement, CancellationToken token)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                token.ThrowIfCancellationRequested();
                var committed = owner.ReplaceProjectPin(expected, request.Run, correlationId, out measurement, token);
                ValidateCommit(expected, committed);
                return committed;
            }
        }
#endif
        private CoreHlsProjectRetentionV1 ValidateCommit(CoreHlsProjectPinV1 before, CoreHlsProjectPinV1 after)
        {
            if (!ValidRevision(after, before.ProjectId, owner.WorkspaceTrust) ||
                after.Retention is not { } pin || pin.ProjectId != before.ProjectId ||
                pin.SnapshotSha256 != SnapshotSha256 || pin.CaptureSha256 != CaptureSha256 ||
                pin.CompilerGraphSha256 is not { Length: 64 } graph || !graph.All(char.IsAsciiHexDigitLower) ||
                (before.Generation is null) != (after.Generation is null) ||
                (before != after && (before.LedgerSha256 == after.LedgerSha256 || after.Generation <= before.Generation)))
                throw new InvalidDataException("HB returned a mismatched project or ledger revision.");
            return pin;
        }

        internal CoreHlsProjectPinV1 ReconcileProjectRequest(CoreHlsProjectPinV1 before,
            CoreHlsAdvanceUncertainException pending, CoreHlsRequestInputV2 input, CancellationToken token)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                var method = owner.GetType().GetMethod("ReconcileProjectRequest",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, null,
                    [typeof(CoreHlsProjectPinV1), typeof(CoreHlsAdvanceUncertainException),
                        typeof(CoreHlsCompilationRequestV1), typeof(CoreHlsRequestInputV2), typeof(CancellationToken)], null);
                var parameterTypes = new[] { typeof(CoreHlsProjectPinV1), typeof(CoreHlsAdvanceUncertainException),
                    typeof(CoreHlsCompilationRequestV1), typeof(CoreHlsRequestInputV2), typeof(CancellationToken) };
                if (method?.ReturnType != typeof(CoreHlsProjectPinV1) || method.ContainsGenericParameters ||
                    !method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameterTypes))
                    throw new MissingMethodException("Exact HB project request reconciliation API is unavailable.");
                var reconcile = method.CreateDelegate<Func<CoreHlsProjectPinV1, CoreHlsAdvanceUncertainException,
                    CoreHlsCompilationRequestV1, CoreHlsRequestInputV2, CancellationToken, CoreHlsProjectPinV1>>(owner);
                var current = reconcile(before, pending, request, input, token);
                var pin = ValidateCommit(before, current);
                return current;
            }
        }

        public CoreHlsProjectRetentionV1 RetainProject(string id, (string Snapshot, string Capture)? expected, CancellationToken token)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                return owner.RetainProject(id, request.Run, expected, token);
            }
        }

        public Task<CSharpHlsProducerRunPreview> PrepareAsync(CSharpHlsProducerRuntimeProfile profile,
            YosysWslRuntimeProfile system, CancellationToken token, CSharpHlsScheduledInput? scheduled = null,
            CSharpHlsMemoryBirInput? memory = null, CSharpHlsGeneratorRouteRun? generator = null,
            StudioCSharpHlsValidationMode? requestedMode = null)
        {
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
            token.ThrowIfCancellationRequested();
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                CheckDigest(request.RequestBytes, RequestSha256);
                return CSharpHlsProducerHost.PrepareAsync(profile, system, request.RequestBytes, token,
                    generatorRouteRun: generator, scheduled: scheduled, memoryBir: memory, requestedMode: requestedMode);
            }
        }

        /// <summary>Find a single retained RAM BIR for an admitted catalog variant. Only Core
        /// can validate compatibility of that candidate with the current compiler inputs.</summary>
        public Task<CSharpHlsProducerRunPreview> PrepareRetainedRamAsync(
            CSharpHlsProducerRuntimeProfile profile, YosysWslRuntimeProfile system,
            CoreHlsProjectRetentionV1 project, CSharpHlsSavedRamVariant baseline,
            IReadOnlyList<string> corePrefixArtifacts, CSharpHlsMemoryBirInput intent,
            CancellationToken token, CSharpHlsGeneratorRouteRun? generator = null,
            StudioCSharpHlsValidationMode? requestedMode = null)
        {
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
            token.ThrowIfCancellationRequested();
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(released, this);
                if (!profile.EnableStageCheckpoints || intent.ResumeCheckpoint is not null ||
                    project.CaptureSha256 != CaptureSha256 || project.SnapshotSha256 != SnapshotSha256 ||
                    !string.Equals(RequestSha256, baseline.Result.RequestSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Discovery requires the exact retained project and RAM request.");
                var workspace = new CSharpHlsBridgeWorkspace(owner);
                var checkpoint = workspace.FindRamBir(project, baseline, corePrefixArtifacts, token);
                token.ThrowIfCancellationRequested();
                return PrepareAsync(profile, system, token, memory: intent with { ResumeCheckpoint = checkpoint },
                    generator: generator, requestedMode: requestedMode);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (released) return;
                released = true;
            }
            owner.Release(request.Run);
        }
    }

    /// <summary>Only the exact source identity, retention id and workspace-owned roots
    /// are restart inputs. A receipt from another engine is never accepted for release.</summary>
    public sealed record VariantIdentity(CoreHlsProjectRetentionV1 Source, string VariantProjectId,
        Guid RetentionId, ImmutableArray<CoreHlsCompilerStageRootV1> Roots);

    public VariantIdentity Retain(CoreHlsProjectRetentionV1 project, string variantProjectId,
        IReadOnlyList<CoreHlsCompilerStageRootV1> selected, CancellationToken token, bool deferClaim = false)
    {
        var roots = selected.Take(257).ToArray();
        if (roots.Length is < 1 or > 256 || roots.Length != selected.Count || roots.Distinct().Count() != roots.Length)
            throw new InvalidDataException("Expected a bounded, distinct set of retained compiler roots.");
        var current = bridge.GetCompilerStageRoots(project, token).ToHashSet();
        if (roots.Any(root => root is not { WorkspaceOwned: true } || !current.Contains(root)))
            throw new InvalidDataException("Selection is outside the retained project.");
        CoreHlsVariantRetentionV1 receipt;
        try { receipt = bridge.RetainPhysicalVariant(project, variantProjectId, roots, token); }
        catch (CoreHlsAdvanceUncertainException error)
        {
            CoreHlsVariantRetentionV1 ReadOriginal(CancellationToken readToken)
            {
                readToken.ThrowIfCancellationRequested();
                var method = bridge.GetType().GetMethod("ReconcilePhysicalVariant",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, null,
                    [typeof(CoreHlsAdvanceUncertainException), typeof(CancellationToken)], null);
                if (method?.ReturnType != typeof(CoreHlsVariantRetentionV1) || method.ContainsGenericParameters ||
                    !method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(
                        new[] { typeof(CoreHlsAdvanceUncertainException), typeof(CancellationToken) }))
                    throw new MissingMethodException("Physical variant reconciliation is unavailable.");
                var reconcile = method.CreateDelegate<Func<CoreHlsAdvanceUncertainException, CancellationToken,
                    CoreHlsVariantRetentionV1>>(bridge);
                var confirmed = reconcile(error, readToken);
                if (!MatchesVariantReceipt(confirmed, project, variantProjectId, roots))
                    throw new InvalidDataException("Reconciled physical variant receipt differs from the request.");
                return confirmed;
            }
            if (deferClaim && !token.IsCancellationRequested)
            {
                int claimStarted = 0;
                throw Unconfirmed(error, readToken =>
                {
                    readToken.ThrowIfCancellationRequested();
                    if (Interlocked.Exchange(ref claimStarted, 1) != 0)
                        throw new InvalidOperationException("The original physical retention has already been claimed.");
                    var exact = ReadOriginal(readToken);
                    return new(project.ProjectId, variantProjectId, exact.RetentionId, project.CaptureSha256,
                        project.SnapshotSha256, project.CompilerGraphSha256,
                        exact.Roots.Select(x => new CSharpHlsVariantRoot(x.Stage, x.StageKeySha256,
                            x.ArtifactSha256)).ToImmutableArray());
                });
            }

            try
            {
                // Reconciliation can establish ownership after cancellation. Return the
                // confirmed receipt so the caller can release it through its normal path.
                using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                receipt = ReadOriginal(recovery.Token);
            }
            catch (Exception reconciliationError) when (reconciliationError is not OutOfMemoryException)
            {
                throw Unconfirmed(new AggregateException(error, reconciliationError), null);
            }

            BridgeRetentionException Unconfirmed(Exception cause, Func<CancellationToken, CSharpHlsVariantPin>? read) =>
                new(BridgeRetentionStatus.CommitUnknown,
                    $"Physical variant {variantProjectId} retention is unconfirmed at proposed generation " +
                    $"{error.ProposedGeneration}, ledger {error.ProposedLedgerSha256}.", cause)
                {
                    UncertainAdvance = new(error.ProposedGeneration, error.ProposedLedgerSha256, null, null),
                    ReadOriginalVariant = read
                };
        }
        // The SDK retains the source identity under the new project ID and returns
        // the selected workspace-owned roots. Admit only that exact receipt.
        if (!MatchesVariantReceipt(receipt, project, variantProjectId, roots))
            throw new BridgeRetentionException(BridgeRetentionStatus.CommitUnknown,
                $"Physical variant {variantProjectId} has no matching retention receipt.");
        return new(receipt.Source, receipt.Variant.ProjectId, receipt.RetentionId, receipt.Roots.ToImmutableArray());
    }

    private CoreHlsVariantRetentionV1 Rebind(VariantIdentity selection, CancellationToken token)
    {
        if (selection.RetentionId == Guid.Empty || selection.Roots.IsDefaultOrEmpty || selection.Roots.Length > 256 ||
            selection.Roots.Distinct().Count() != selection.Roots.Length ||
            selection.Roots.Any(root => root is not { WorkspaceOwned: true }))
            throw new InvalidDataException("Incomplete retained variant identity.");
        var receipt = bridge.ReacquirePhysicalVariant(selection.Source, selection.VariantProjectId,
            selection.RetentionId, selection.Roots, token);
        if (receipt.RetentionId != selection.RetentionId ||
            !MatchesVariantReceipt(receipt, selection.Source, selection.VariantProjectId, selection.Roots))
            throw new InvalidDataException("HardwareBridge returned a different retained variant identity.");
        return receipt;
    }

    private static bool MatchesVariantReceipt(CoreHlsVariantRetentionV1 receipt,
        CoreHlsProjectRetentionV1 source, string variantProjectId, IReadOnlyList<CoreHlsCompilerStageRootV1> roots) =>
        receipt.Source == source && receipt.Variant == (source with { ProjectId = variantProjectId }) &&
        receipt.RetentionId != Guid.Empty && receipt.Roots.Count == roots.Count &&
        receipt.Roots.All(root => root is { WorkspaceOwned: true }) && roots.ToHashSet().SetEquals(receipt.Roots);

    public CoreHlsProjectRetentionV1 Reacquire(VariantIdentity selection, CancellationToken token) =>
        Rebind(selection, token).Variant;

    public void Release(VariantIdentity selection, CancellationToken token) =>
        bridge.ReleasePhysicalVariant(Rebind(selection, token), token);

    /// <summary>The prefix contains HB artifact addresses supplied by Core, never graph
    /// digests or manifest hashes. The SDK performs the authoritative intersection.</summary>
    public ImmutableArray<CoreHlsCompilerStageRootV1> FindCheckpoints(CoreHlsProjectRetentionV1 project,
        IReadOnlyList<string> corePrefixArtifacts, CancellationToken token)
    {
        var prefix = corePrefixArtifacts.Take(257).ToArray();
        if (prefix.Length > 256 || prefix.Length != corePrefixArtifacts.Count ||
            prefix.Any(p => p is not { Length: 64 } || !p.All(char.IsAsciiHexDigitLower)))
            throw new InvalidDataException("Invalid compiler prefix addresses.");
        if (prefix.Distinct(StringComparer.Ordinal).Count() != prefix.Length)
            throw new InvalidDataException("Duplicate compiler prefix address.");
        var found = bridge.FindCompilerCheckpoints(project, prefix, token);
        if (found.Roots.Count > 1024 || found.Roots.Any(root => root is not
                { WorkspaceOwned: true, Stage: "checkpoint", StageKeySha256: { Length: 64 } digest } ||
                !digest.All(char.IsAsciiHexDigitLower)) ||
            found.Roots.Select(root => root.StageKeySha256).Distinct(StringComparer.Ordinal).Count() != found.Roots.Count)
            throw new InvalidDataException("Invalid authoritative compiler checkpoint selection.");
        return found.Roots.ToImmutableArray();
    }

    private CSharpHlsStageCheckpoint FindRamBir(CoreHlsProjectRetentionV1 project,
        CSharpHlsSavedRamVariant baseline, IReadOnlyList<string> corePrefixArtifacts, CancellationToken token)
    {
        var candidates = FindCheckpoints(project, corePrefixArtifacts, token);
        long remaining = 128L * 1024 * 1024;
        CSharpHlsStageCheckpoint? found = null;
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (baseline.BirCheckpointSha256 is { } manifest &&
                !string.Equals(manifest, candidate.StageKeySha256, StringComparison.OrdinalIgnoreCase)) continue;
            if (!bridge.WithRetainedCompilerCheckpoint(project, candidate.StageKeySha256, bytes =>
            {
                // HB holds the project lock here. Never call back into the engine.
                remaining -= bytes.Length;
                if (remaining < 0) throw new InvalidDataException("RAM discovery byte budget exceeded.");
                CheckDigest(bytes, candidate.StageKeySha256);
                var pins = CSharpHlsProducerHost.InspectRamBir(bytes, discovery: true, token: token);
                if (pins is null || !string.Equals(pins.BoundarySha256, baseline.Architecture.RamBirSha256,
                    StringComparison.OrdinalIgnoreCase)) return;
                if (pins.SemanticSnapshotSha256 is { } snapshot && !string.Equals(snapshot,
                    baseline.Result.CoreSnapshotSha256, StringComparison.OrdinalIgnoreCase))
                {
                    if (baseline.BirCheckpointSha256 is not null)
                        throw new InvalidDataException("The selected RAM BIR belongs to another semantic snapshot.");
                    return;
                }
                if (found is not null)
                    throw new BridgeRetentionException(BridgeRetentionStatus.Ambiguous,
                        "Ambiguous RAM BIR. Select an explicit retained checkpoint.");
                found = new(candidate.StageKeySha256, bytes.ToArray());
            }, token))
                throw new InvalidDataException("The retained checkpoint closure changed during discovery.");
        }
        token.ThrowIfCancellationRequested();
        return found ?? throw new BridgeRetentionException(BridgeRetentionStatus.Missing,
            "No retained RAM BIR matches the selected variant.");
    }

    public CSharpHlsStageCheckpoint OpenCheckpoint(CoreHlsProjectRetentionV1 project,
        CoreHlsCompilerStageRootV1 selected, CancellationToken token)
    {
        if (selected is not { Stage: "checkpoint", WorkspaceOwned: true } ||
            !bridge.GetCompilerStageRoots(project, token).Contains(selected))
            throw new InvalidDataException("Checkpoint is not retained by this project.");
        byte[]? frozen = null;
        if (!bridge.WithRetainedCompilerCheckpoint(project, selected.StageKeySha256, bytes =>
        {
            if (bytes.Length is < 1 or > 64 * 1024 * 1024) throw new InvalidDataException("Oversized compiler checkpoint.");
            CheckDigest(bytes, selected.StageKeySha256);
            frozen = bytes.ToArray();
        }, token) || frozen is null)
            throw new InvalidDataException("Retained checkpoint closure is unavailable.");
        token.ThrowIfCancellationRequested();
        return new(selected.StageKeySha256, frozen);
    }
}
#endif
