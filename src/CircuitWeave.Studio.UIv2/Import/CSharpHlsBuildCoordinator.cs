using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Integration;
using System.Text.Json;
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Settings;

namespace CircuitWeave.Studio.UIv2.Import;

/// <summary>Local authoring intent, not evaluated MSBuild facts, a capture,
/// an approval, or an accepted publication. The existing pinned host still
/// validates filesystem containment, links, runtime and actual project data.</summary>
internal sealed class CSharpHlsProjectCaptureDraft
{
    private readonly byte[] _semanticContext;
    private CSharpHlsProjectCaptureDraft(string readRoot, string projectPath,
        string relativeProject, string configuration, byte[] semanticContext)
    {
        ReadRoot = readRoot;
        ProjectPath = projectPath;
        RelativeProject = relativeProject;
        Configuration = configuration;
        _semanticContext = semanticContext;
    }

    internal string ReadRoot { get; }
    internal string ProjectPath { get; }
    internal string RelativeProject { get; }
    internal string Configuration { get; }
    internal string Component { get; private init; } = "";

    internal static string ResolveRelativeProject(string readRoot, string projectPath)
    {
        if (!Path.IsPathFullyQualified(readRoot) || !Path.IsPathFullyQualified(projectPath))
            throw new InvalidDataException("Choose an absolute approved read root and project path.");
        string fullProject = Path.GetFullPath(projectPath);
        string relative = Path.GetRelativePath(Path.GetFullPath(readRoot), fullProject).Replace('\\', '/');
        if (relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) ||
            Path.IsPathRooted(relative) || !Path.GetExtension(relative).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a .csproj inside the approved read root.");
        return relative;
    }

    internal static Task<byte[]> ReadSemanticContextAsync(string contextPath, CancellationToken token) =>
        ReadPinnedInputAsync(contextPath, CSharpHlsProducerHost.MaximumSemanticContextBytes, token);

    internal static async Task<byte[]> ReadPinnedInputAsync(string path, int maximum, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException("Select an absolute input path.");
        using StudioSecureFileTree tree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(Path.GetDirectoryName(path)!);
        await using FileStream stream = tree.OpenRegularRead(Path.GetFileName(path));
        long length = stream.Length;
        if (length < 1 || length > maximum)
            throw new InvalidDataException($"Input must contain 1 to {maximum} bytes.");
        byte[] bytes = new byte[(int)length];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Selected input changed length while reading.");
        return bytes;
    }

    internal static CSharpHlsProjectCaptureDraft Create(string readRoot, string projectPath,
        ReadOnlyMemory<byte> semanticContext)
    {
        string relative = ResolveRelativeProject(readRoot, projectPath);
        if (semanticContext.Length is < 1 or > CSharpHlsProducerHost.MaximumSemanticContextBytes)
            throw new InvalidDataException("Semantic context must be a non-empty JSON file no larger than 12 MiB.");
        byte[] frozen = semanticContext.ToArray();
        string configuration;
        string component;
        try
        {
            using JsonDocument document = JsonDocument.Parse(frozen,
                new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schemaVersion", out JsonElement schema) ||
                schema.ValueKind != JsonValueKind.String ||
                schema.GetString() != "circuitweave.csharp-hls-semantic-context/v1" ||
                !root.TryGetProperty("configuration", out JsonElement config) ||
                config.ValueKind != JsonValueKind.String || config.GetString() is not ("Debug" or "Release"))
                throw new InvalidDataException("Semantic context must be v1 and explicitly select Debug or Release.");
            configuration = config.GetString()!;
            component = StudioCSharpHlsRequestCaptureScope.DescribeComponent(root);
        }
        catch (JsonException ex) { throw new InvalidDataException("Semantic context JSON refused.", ex); }
        return new(Path.GetFullPath(readRoot), Path.GetFullPath(projectPath), relative, configuration, frozen)
            { Component = component };
    }

    // These are current host-supported manual hints, not discovered project TFMs.
    internal static bool IsSupportedTargetHint(string? targetFramework) =>
        targetFramework is not null && CSharpHlsProducerHost.CaptureTargetFrameworks.Contains(targetFramework, StringComparer.Ordinal);

    internal string RequireTargetHint(string? targetFramework) =>
        IsSupportedTargetHint(targetFramework) ? targetFramework! :
            throw new InvalidDataException("Explicitly select a supported Core capture target framework.");

    // Caller receives a copy; changing its array cannot rewrite the draft.
    internal byte[] CopySemanticContext() => _semanticContext.ToArray();
}

/// <summary>Runs one frozen Core request after the wizard has shown and obtained one-use approval.</summary>
internal static class CSharpHlsBuildCoordinator
{
    internal sealed record PolicyAttempt(StudioCSharpHlsValidationMode? Mode,
        QualificationRunProfile? Profile, OperationTicket Ticket, long ProjectRevision, Guid AttemptId,
        string? Refusal, DateTimeOffset ObservedUtc);

    internal static PolicyAttempt PreparePolicyAttempt(StudioCSharpHlsValidationMode? mode,
        QualificationRunProfile? profile, OperationTicket ticket, long projectRevision, CancellationToken token)
    {
        ticket.Token.ThrowIfCancellationRequested();
        token.ThrowIfCancellationRequested();
        string? refusal = AssessPolicyRefusal(mode, profile);
        if (refusal is null)
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(mode);
        return new(mode, profile, ticket, projectRevision, Guid.NewGuid(), refusal, DateTimeOffset.UtcNow);
    }

    internal static string? AssessPolicyRefusal(StudioCSharpHlsValidationMode? mode, QualificationRunProfile? profile) =>
        (mode, profile) switch
        {
            (null, null) => null,
            (null, _) or (_, null) => "InvalidPolicyRequest",
            ({ } value, _) when !Enum.IsDefined(value) => "InvalidPolicyRequest",
            (_, { } value) when !Enum.IsDefined(value) => "InvalidPolicyRequest",
            (StudioCSharpHlsValidationMode.Prototype, QualificationRunProfile.StrictIndependent) => "InvalidPolicyRequest",
            (_, QualificationRunProfile.StrictIndependent) => "PolicyProviderUnavailable",
            _ => "AppliedRunAuthorityUnavailable"
        };
    // Owned by one import dialog. An explicit replay targets the frozen project,
    // even if the source tree has since changed. No execution grants are cached.
    internal sealed class ProjectSnapshot : IDisposable
    {
        private readonly object gate = new();
        private bool disposed;
        private long generation;
        private bool retaining;

        internal long BeginCapture()
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (retaining || pendingLease is not null) throw new InvalidOperationException("HardwareBridge pin update in progress.");
                return ++generation;
            }
        }
        private volatile CSharpHlsProjectCaptureRun? frozen;
        private CSharpHlsProducerHost.ObservedLease? lease;
        // A new draft must neither release the last confirmed lease nor replay
        // it as if it belonged to the new capture. Keep at most one predecessor.
        private CSharpHlsProducerHost.ObservedLease? predecessor, pendingLease;
        private CSharpHlsProjectCaptureRun? predecessorCapture;
        private byte[]? predecessorSemanticPin;
        private bool draftPending;
        private CSharpHlsProducerHost.ObservedPin? previousPin;
        internal CSharpHlsProducerHost.ObservedPin? PreviousPin
        {
            get { lock (gate) return disposed ? null : CSharpHlsProducerHost.LastConfirmedPin ?? previousPin; }
        }
        private byte[]? semanticPin;
        public string? CaptureSha256 => frozen?.CaptureSha256;
        internal CSharpHlsProjectCaptureHostReceipt? Receipt => frozen?.HostReceipt;
        private (StudioBridgeCommitMeasurement Measurement, CSharpHlsProducerHost.ObservedPin Pin)? pendingCommit;
        internal (StudioBridgeCommitMeasurement Measurement, CSharpHlsProducerHost.ObservedPin Pin)? PendingCommitMeasurement
        {
            get { lock (gate) return disposed ? null : pendingCommit; }
        }

        internal async Task RetainObservedAsync(CSharpHlsProducerRunPreview approved, CancellationToken token,
            CSharpHlsProducerHost.ObservedPin? approvedPrevious = null)
        {
            CSharpHlsProjectCaptureRun capture;
            long ticket;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                token.ThrowIfCancellationRequested();
                if (lease is not null || pendingLease is not null) throw new InvalidOperationException("The capture is already leased.");
                if (!ReferenceEquals(approvedPrevious, CSharpHlsProducerHost.LastConfirmedPin ?? previousPin))
                    throw new InvalidOperationException("Project pin changed after approval.");
                capture = frozen ?? throw new InvalidOperationException("No captured project is available.");
                if (retaining) throw new InvalidOperationException("HardwareBridge pin update in progress.");
                retaining = true;
                ticket = ++generation;
            }
            CSharpHlsProducerHost.ObservedLease? acquired = null;
            try
            {
                acquired = await CSharpHlsProducerHost.LeaseObservedProjectAsync(capture, approved, approvedPrevious, token)
                    .ConfigureAwait(false);
                lock (gate)
                {
                    // Releasing a live capture cannot undo HB's durable commit.
                    if (!disposed) previousPin = acquired.Pin;
                    token.ThrowIfCancellationRequested();
                    if (ticket != generation || !ReferenceEquals(frozen, capture) || disposed)
                        throw new InvalidOperationException("The selected capture changed during HardwareBridge retention.");
                    // Telemetry cannot veto a durable commit or authorize a publication.
                    var expectedOperation = approvedPrevious is null
                        ? StudioBridgeCommitOperation.Retain : StudioBridgeCommitOperation.Replace;
                    pendingCommit = acquired.Pin is { } pin && pin.CaptureSha256 == capture.CaptureSha256 &&
                        acquired.CommitMeasurement is { RequestSha256: { } request } measurement &&
                        measurement.Origin is { } origin && origin.CorrelationId != Guid.Empty &&
                        origin.ProjectId == pin.ProjectId && origin.CaptureSha256 == pin.CaptureSha256 &&
                        ReferenceEquals(origin.ReviewedPin, approvedPrevious) &&
                        CSharpHlsProducerHost.ObservedPin.SameRevision(measurement.ConfirmedPin, pin) &&
                        measurement.Operation == expectedOperation &&
                        string.Equals(request, approved.RequestSha256, StringComparison.OrdinalIgnoreCase)
                        ? (measurement, pin) : null;
                    pendingLease = acquired;
                    acquired = null;
                }
            }
            finally
            {
                lock (gate) retaining = false;
                acquired?.Dispose();
            }
        }

        // HB owns the durable pin. Only a successful Studio handoff promotes
        // its live lease for replay and retires the previous accepted lease.
        internal Task FinishRetentionAsync(bool accepted)
        {
            CSharpHlsProducerHost.ObservedLease? release;
            lock (gate)
            {
                if (retaining) throw new InvalidOperationException("HardwareBridge retention is still running.");
                release = accepted ? predecessor : pendingLease;
                if (accepted)
                {
                    if (pendingLease is not null) lease = pendingLease;
                    predecessor = null;
                    predecessorCapture = null;
                    predecessorSemanticPin = null;
                    draftPending = false;
                }
                else RestorePredecessor();
                pendingLease = null;
                pendingCommit = null;
            }
            // Disposal is deliberately independent of the cancelled operation.
            return release is null ? Task.CompletedTask : Task.Run(release.Dispose);
        }

        private void RestorePredecessor()
        {
            if (!draftPending) return;
            frozen = predecessorCapture;
            semanticPin = predecessorSemanticPin;
            lease = predecessor;
            predecessor = null;
            predecessorCapture = null;
            predecessorSemanticPin = null;
            draftPending = false;
            ++generation;
        }

        internal enum ReplayRoute { FrozenCapture, ObservedLease, ChangedSemanticContext }

        internal ReplayRoute AssessReplay(ReadOnlySpan<byte> contextDigest)
        {
            lock (gate)
            {
                if (frozen is null || semanticPin is null)
                    throw new InvalidDataException("The selected capture was released.");
                if (retaining || pendingLease is not null || CSharpHlsProducerHost.RequiresProjectReopen)
                    throw new InvalidOperationException(retaining ? "HB project update in progress." :
                        "Unconfirmed HB update. Reopen using the authoritative project pins before replay.");
                if (lease is not null && !ReferenceEquals(lease.Pin, CSharpHlsProducerHost.LastConfirmedPin))
                    throw new InvalidOperationException("The last accepted capture no longer owns the durable HB pin. Reopen before replay.");
                if (!contextDigest.SequenceEqual(semanticPin)) return ReplayRoute.ChangedSemanticContext;
                return lease is null ? ReplayRoute.FrozenCapture : ReplayRoute.ObservedLease;
            }
        }

        internal CSharpHlsProducerHost.ObservedLease? ForReplay(ReadOnlyMemory<byte> context,
            CSharpHlsProjectCaptureHostReceipt expected)
        {
            byte[] digest = System.Security.Cryptography.SHA256.HashData(context.Span);
            lock (gate)
            {
                if (!ReferenceEquals(frozen?.HostReceipt, expected))
                    throw new InvalidDataException("The retained project changed during request preparation.");
                return AssessReplay(digest) == ReplayRoute.ObservedLease ? lease : null;
            }
        }

        internal void Retain(CSharpHlsProjectCaptureRun capture, ReadOnlyMemory<byte> context, long ticket, CancellationToken token)
        {
            CSharpHlsProjectCaptureRun next = capture with { CaptureBytes = capture.CaptureBytes.ToArray() };
            byte[] pin = System.Security.Cryptography.SHA256.HashData(context.Span);
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                token.ThrowIfCancellationRequested();
                if (ticket != generation || retaining || pendingLease is not null)
                    throw new InvalidOperationException("Capture superseded during preparation.");
                if (!draftPending && frozen is not null)
                {
                    predecessorCapture = frozen;
                    predecessorSemanticPin = semanticPin;
                    predecessor = lease;
                }
                lease = null;
                if (previousPin?.ProjectId != CSharpHlsProducerHost.ObservedProjectId)
                    previousPin = null;
                semanticPin = pin;
                frozen = next;
                draftPending = true;
            }
        }

        public void Dispose() => Clear(retire: true);

        internal void Clear() => Clear(retire: false);

        private void Clear(bool retire)
        {
            CSharpHlsProducerHost.ObservedLease? released, pending;
            lock (gate)
            {
                disposed |= retire;
                ++generation;
                released = lease ?? predecessor;
                pending = pendingLease;
                lease = predecessor = pendingLease = null;
                pendingCommit = null;
                predecessorCapture = null;
                predecessorSemanticPin = null;
                draftPending = false;
                semanticPin = null;
                if (retire) previousPin = null;
                frozen = null;
            }
            try { pending?.Dispose(); }
            finally { released?.Dispose(); }
        }

        internal async Task<CSharpHlsProjectCaptureRun> ReopenAsync(CSharpHlsCaptureRuntimeProfile profile,
            string root, string project, string framework, string configuration, CancellationToken token)
        {
            CSharpHlsProjectCaptureRun capture;
            long ticket;
            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (retaining || pendingLease is not null || disposed || CSharpHlsProducerHost.RequiresProjectReopen)
                    throw new InvalidDataException("Project replay unavailable during retention, retirement or unresolved HB commit.");
                ticket = generation;
                capture = frozen ?? throw new InvalidDataException("No project snapshot is retained.");
            }
            CSharpHlsProjectCaptureHostReceipt receipt = capture.HostReceipt;
            if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),
                    Path.TrimEndingDirectorySeparator(receipt.ProjectSourceRoot), StringComparison.OrdinalIgnoreCase) ||
                project != receipt.ProjectRelativePath || framework != receipt.TargetFramework ||
                configuration != receipt.Configuration || capture.CaptureBytes.LongLength != receipt.CaptureBytes ||
                !string.Equals(capture.CaptureSha256, receipt.CaptureSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select the retained project and configuration or request a fresh capture.");
            CSharpHlsCaptureRuntimeSnapshot runtime = await CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(profile, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!string.Equals(runtime.IdentitySha256, receipt.CaptureRuntimeIdentitySha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(capture.CaptureBytes)),
                    receipt.CaptureSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Retained capture or SDK runtime identity changed.");
            CSharpHlsProjectCaptureRun reopened = capture with { CaptureBytes = capture.CaptureBytes.ToArray() };
            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (ticket != generation || !ReferenceEquals(frozen, capture))
                    throw new InvalidDataException("The selected capture was released during replay.");
                return reopened;
            }
        }
    }

    public static Task<CSharpHlsProducerRun?> RunApprovedFromCaptureAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> capture, string captureSha256, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken cancellationToken,
        StudioCSharpHlsValidationMode? requestedMode,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt = null, CSharpHlsScheduledInput? scheduled = null) =>
        RunFromCaptureAsync(producerProfile, hostProfile, capture, captureSha256, semanticContext, approve,
            cancellationToken, requestedMode, projectCaptureReceipt, scheduled, RunPublicationAsync);

    public static Task<CSharpHlsStageObservation?> BuildStageAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> capture, string captureSha256, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken cancellationToken,
        StudioCSharpHlsValidationMode? requestedMode,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt = null, CSharpHlsScheduledInput? scheduled = null) =>
        RunFromCaptureAsync(producerProfile, hostProfile, capture, captureSha256, semanticContext, approve,
            cancellationToken, requestedMode, projectCaptureReceipt, RequireStage(scheduled), RunStageAsync);

    private static async Task<TResult?> RunFromCaptureAsync<TResult>(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> capture, string captureSha256, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken cancellationToken,
        StudioCSharpHlsValidationMode? requestedMode, CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt,
        CSharpHlsScheduledInput? scheduled,
        Func<CSharpHlsProducerRunPreview, CSharpHlsRunApproval, CancellationToken, Task<TResult>> run)
        where TResult : class
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(approve);
        await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareFromCaptureAsync(
            producerProfile, hostProfile, capture, captureSha256, semanticContext, cancellationToken,
            projectCaptureReceipt, scheduled, requestedMode);
        return await RunAfterApprovalAsync(preview, approve, cancellationToken, run).ConfigureAwait(false);
    }

    public static Task<CSharpHlsProducerRun?> RunApprovedProjectCaptureAndProduceAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        CSharpHlsCaptureRuntimeProfile captureProfile, string projectRoot, string projectRelativePath,
        string targetFramework, string configuration, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProjectCapturePreview, Task<CSharpHlsProjectCaptureApproval?>> approveCapture,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approveProducer,
        CancellationToken cancellationToken,
        CSharpHlsGeneratorRouteProfile? generatorRouteProfile = null,
        Func<CSharpHlsGeneratorRoutePreview, Task<CSharpHlsGeneratorRouteApproval?>>? approveGeneratorRoute = null,
        StudioCSharpHlsValidationMode? requestedMode = null, CSharpHlsScheduledInput? scheduled = null,
        ProjectSnapshot? snapshot = null, bool reuseSnapshot = false) =>
        RunProjectAsync(producerProfile, hostProfile, captureProfile, projectRoot, projectRelativePath,
            targetFramework, configuration, semanticContext, approveCapture, approveProducer, cancellationToken,
            generatorRouteProfile, approveGeneratorRoute, requestedMode, scheduled, snapshot, reuseSnapshot,
            RunPublicationAsync);

    public static Task<CSharpHlsStageObservation?> BuildProjectStageAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        CSharpHlsCaptureRuntimeProfile captureProfile, string projectRoot, string projectRelativePath,
        string targetFramework, string configuration, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProjectCapturePreview, Task<CSharpHlsProjectCaptureApproval?>> approveCapture,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approveProducer,
        CancellationToken cancellationToken,
        CSharpHlsGeneratorRouteProfile? generatorRouteProfile = null,
        Func<CSharpHlsGeneratorRoutePreview, Task<CSharpHlsGeneratorRouteApproval?>>? approveGeneratorRoute = null,
        StudioCSharpHlsValidationMode? requestedMode = null, CSharpHlsScheduledInput? scheduled = null,
        ProjectSnapshot? snapshot = null, bool reuseSnapshot = false) =>
        RunProjectAsync(producerProfile, hostProfile, captureProfile, projectRoot, projectRelativePath,
            targetFramework, configuration, semanticContext, approveCapture, approveProducer, cancellationToken,
            generatorRouteProfile, approveGeneratorRoute, requestedMode, RequireStage(scheduled), snapshot,
            reuseSnapshot, RunStageAsync);

    private static async Task<TResult?> RunProjectAsync<TResult>(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        CSharpHlsCaptureRuntimeProfile captureProfile, string projectRoot, string projectRelativePath,
        string targetFramework, string configuration, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProjectCapturePreview, Task<CSharpHlsProjectCaptureApproval?>> approveCapture,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approveProducer, CancellationToken cancellationToken,
        CSharpHlsGeneratorRouteProfile? generatorRouteProfile,
        Func<CSharpHlsGeneratorRoutePreview, Task<CSharpHlsGeneratorRouteApproval?>>? approveGeneratorRoute,
        StudioCSharpHlsValidationMode? requestedMode, CSharpHlsScheduledInput? scheduled,
        ProjectSnapshot? snapshot, bool reuseSnapshot,
        Func<CSharpHlsProducerRunPreview, CSharpHlsRunApproval, CancellationToken, Task<TResult>> run)
        where TResult : class
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(approveCapture);
        ArgumentNullException.ThrowIfNull(approveProducer);
        cancellationToken.ThrowIfCancellationRequested();
        if (semanticContext.Length is < 1 or > CSharpHlsProducerHost.MaximumSemanticContextBytes)
            throw new InvalidDataException("Invalid project semantic context length.");
        // The picker and capture approval can outlive buffers owned by the caller.
        semanticContext = semanticContext.ToArray();
        if (scheduled is not null)
        {
            if (scheduled.Bytes.Length is < 1 or > 1024 * 1024 ||
                scheduled.ElasticReplay is { Bytes.Length: < 1 or > CSharpHlsProducerHost.MaximumStageCheckpointBytes } ||
                scheduled.ElasticParent is { Bytes.Length: < 1 or > CSharpHlsProducerHost.MaximumStageCheckpointBytes } ||
                scheduled.ResumeCheckpoint is { Bytes.Length: < 1 or > CSharpHlsProducerHost.MaximumStageCheckpointBytes } ||
                scheduled.ResumeSchedule is { Bytes.Length: < 1 or > CSharpHlsProducerHost.MaximumStoredScheduleBytes })
                throw new InvalidDataException("Scheduled inputs exceed the approved Host bounds.");
            scheduled = scheduled with
            {
                Bytes = scheduled.Bytes.ToArray(),
                ElasticReplay = scheduled.ElasticReplay is { } elastic ? elastic with { Bytes = elastic.Bytes.ToArray() } : null,
                ElasticParent = scheduled.ElasticParent is { } parent ? parent with { Bytes = parent.Bytes.ToArray() } : null,
                ResumeCheckpoint = scheduled.ResumeCheckpoint is { } stage ? stage with { Bytes = stage.Bytes.ToArray() } : null,
                ResumeSchedule = scheduled.ResumeSchedule is { } entry ? entry with { Bytes = entry.Bytes.ToArray() } : null
            };
        }
        long captureTicket = reuseSnapshot ? 0 : snapshot?.BeginCapture() ?? 0;
        CSharpHlsProjectCaptureRun? capture = reuseSnapshot
            ? await (snapshot ?? throw new InvalidDataException("Missing capture owner.")).ReopenAsync(
                captureProfile, projectRoot, projectRelativePath, targetFramework, configuration, cancellationToken)
                .ConfigureAwait(false)
            : await CSharpHlsProducerHost.RunApprovedProjectCaptureAsync(
                producerProfile, hostProfile, captureProfile, projectRoot, projectRelativePath,
                targetFramework, configuration, approveCapture, cancellationToken).ConfigureAwait(false);
        if (capture is null) return null;
        cancellationToken.ThrowIfCancellationRequested();
        CSharpHlsProducerHost.ValidateCaptureSemanticContext(capture.CaptureBytes, semanticContext);
        // This is a draft. Only RetainObservedAsync can commit an HB project pin.
        if (!reuseSnapshot) snapshot?.Retain(capture, semanticContext, captureTicket, cancellationToken);
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        CSharpHlsGeneratorRouteNeed routeNeed = CSharpHlsGeneratorRouteHost.ClassifyCapture(capture.CaptureBytes);
        if (routeNeed is CSharpHlsGeneratorRouteNeed.RequiredForRoot or CSharpHlsGeneratorRouteNeed.RequiredForProjectGraph)
        {
            if (generatorRouteProfile is null || approveGeneratorRoute is null)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.GeneratorAdmissionRefused,
                    "CWHLS1017: this capture requires a pinned, approved generator route covering all affected project nodes.");
            CSharpHlsGeneratorRouteRun? route = await CSharpHlsGeneratorRouteHost.RunApprovedAsync(
                generatorRouteProfile, producerProfile, capture.CaptureBytes, semanticContext,
                approveGeneratorRoute, cancellationToken).ConfigureAwait(false);
            if (route is null) return null;
            cancellationToken.ThrowIfCancellationRequested();
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
            await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareAsync(
                producerProfile, hostProfile, route.FinalRequestBytes, cancellationToken,
                capture.HostReceipt, route, scheduled, requestedMode: requestedMode).ConfigureAwait(false);
            return await RunAfterApprovalAsync(preview, approveProducer, cancellationToken, run).ConfigureAwait(false);
        }
        if (reuseSnapshot && snapshot?.ForReplay(semanticContext, capture.HostReceipt) is { } retained)
        {
            await using CSharpHlsProducerRunPreview preview = await retained.PrepareAsync(producerProfile, hostProfile,
                capture.HostReceipt, scheduled, cancellationToken, requestedMode).ConfigureAwait(false);
            return await RunAfterApprovalAsync(preview, approveProducer, cancellationToken, run).ConfigureAwait(false);
        }
        return await RunFromCaptureAsync(producerProfile, hostProfile,
            capture.CaptureBytes, capture.CaptureSha256, semanticContext, approveProducer,
            cancellationToken, requestedMode, capture.HostReceipt, scheduled, run).ConfigureAwait(false);
    }

    public static async Task<CSharpHlsProducerHost.RamExplorationRun?> ExploreMemoryAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> request, CSharpHlsMemoryBirInput intent,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken token,
        StudioCSharpHlsValidationMode? requestedMode,
        Func<CSharpHlsProducerHost.RamExplorationRun, Task<StudioRamStructuralReport.Variant?>>? choose = null,
        CSharpHlsProjectCaptureHostReceipt? captureReceipt = null,
        CancellationToken cooperativeStop = default, Action? cooperativeStopAvailable = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        await using CSharpHlsProducerRunPreview preview = await Task.Run(() => CSharpHlsProducerHost.PrepareAsync(
            producerProfile, hostProfile, request, token, captureReceipt, memoryBir: intent, requestedMode: requestedMode), token).ConfigureAwait(false);
        return await RunAfterApprovalAsync(preview, approve, token,
            (run, grant, ct) => CSharpHlsProducerHost.ExploreRamAsync(run, grant, cancellationToken: ct,
                choose: choose, cooperativeStop: cooperativeStop, cooperativeStopAvailable: cooperativeStopAvailable))
            .ConfigureAwait(false);
    }

    public static async Task<(CSharpHlsStageObservation? Stage, CSharpHlsProducerRun? Run)> RunMemoryAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> request, CSharpHlsMemoryBirInput intent,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken token,
        StudioCSharpHlsValidationMode? requestedMode, CSharpHlsProjectCaptureHostReceipt? captureReceipt = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(intent);
        await using CSharpHlsProducerRunPreview preview = await Task.Run(() => CSharpHlsProducerHost.PrepareAsync(
            producerProfile, hostProfile, request, token, captureReceipt, memoryBir: intent, requestedMode: requestedMode), token).ConfigureAwait(false);
        if (preview.StopAfter is not null)
            return (await RunAfterApprovalAsync(preview, approve, token, RunStageAsync), null);
        CSharpHlsProducerRun? candidate = await RunAfterApprovalAsync(preview, approve, token, RunPublicationAsync);
        if (candidate is null) return (null, null);
        try
        {
            token.ThrowIfCancellationRequested();
            if (candidate.TransitionResult?.PublicationStatus != StudioCSharpHlsTransitionPublicationStatus.CandidateOnly)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.PublicationFailed,
                    "No admitted RAM candidate publication.");
            return (null, candidate);
        }
        catch
        {
            await candidate.DisposeAsync();
            throw;
        }
    }

    internal static async Task<CSharpHlsProducerRun?> RunReopenedAsync(
        CSharpHlsProducerRuntimeProfile producer, YosysWslRuntimeProfile host,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken token,
        StudioCSharpHlsValidationMode? requestedMode)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareReopenedAsync(producer, host, token, requestedMode).ConfigureAwait(false);
        if (preview.ClockedProfile is not null || preview.IsDirectPacked)
            throw new InvalidDataException("This HardwareBridge reopen command accepts scalar publications only.");
        return await RunAfterApprovalAsync(preview, approve, token, RunPublicationAsync).ConfigureAwait(false);
    }

    public static async Task<CSharpHlsProducerRun?> RunApprovedAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> request, Func<CSharpHlsProducerRunPreview, Task<bool>> approve,
        CancellationToken cancellationToken, StudioCSharpHlsValidationMode? requestedMode = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(approve);
        await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareAsync(
            producerProfile, hostProfile, request, cancellationToken, requestedMode: requestedMode);
        return await RunAfterApprovalAsync(preview, approve, cancellationToken, RunPublicationAsync)
            .ConfigureAwait(false);
    }

    private static async Task<TResult?> RunAfterApprovalAsync<TResult>(
        CSharpHlsProducerRunPreview preview, Func<CSharpHlsProducerRunPreview, Task<bool>> approve,
        CancellationToken cancellationToken,
        Func<CSharpHlsProducerRunPreview, CSharpHlsRunApproval, CancellationToken, Task<TResult>> run)
        where TResult : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Production approvals dispatch with the operation token and hide on
        // cancellation. Keep the preview alive until that callback has drained.
        bool accepted = await approve(preview).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!accepted) return null;
        TResult result = await run(preview, preview.ApproveOnce(), cancellationToken).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            if (result is IAsyncDisposable owned) await owned.DisposeAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
        return result;
    }

    private static CSharpHlsScheduledInput RequireStage(CSharpHlsScheduledInput? scheduled) =>
        scheduled is { StopAfter: not null } ? scheduled :
        throw new InvalidDataException("Select a target compilation stage.");

    private static Task<CSharpHlsProducerRun> RunPublicationAsync(CSharpHlsProducerRunPreview preview,
        CSharpHlsRunApproval grant, CancellationToken token) =>
        CSharpHlsProducerHost.RunAsync(preview, grant, cancellationToken: token);

    private static Task<CSharpHlsStageObservation> RunStageAsync(CSharpHlsProducerRunPreview preview,
        CSharpHlsRunApproval grant, CancellationToken token) =>
        CSharpHlsProducerHost.RunStageAsync(preview, grant, cancellationToken: token);
}
