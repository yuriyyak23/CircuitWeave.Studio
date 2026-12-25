#if STUDIO_BRIDGE_LOCAL_PUBLICATION_V2
using CircuitWeave.Studio.Integration;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

public static partial class CSharpHlsProducerHost
{
    private sealed record LocalAdmissionBinding(string Sha256)
    {
        public static LocalAdmissionBinding From(LocalAdmissionContext admission)
        {
            byte[] snapshot = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.studio.local-admission-binding/v1",
                admission,
                approvedScalarSelectionSha256 = admission.Compilation.ApprovedScalarSelectionSha256
            }, JsonSerializerOptions.Web);
            return new(Convert.ToHexStringLower(SHA256.HashData(snapshot)));
        }
    }

    public delegate Task LocalScalarResumeRetentionObserver(LocalAdmissionContext admission,
        LocalPublicationScope.PublicationDocument stage, LocalPublicationScope.PublicationDocument selection,
        CancellationToken token);

    /// <summary>Bind one deployment-owned claim to the existing Local publication route.</summary>
    /// <remarks>The deployment supplies authority and pins. The same consumer remains bound
    /// to the claim throughout delivery and acknowledgement reconciliation.</remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static Task<int> RunClaimBoundLocalPublicationAsync(string project, string sdk, string graph,
        string core, string outputParent, CancellationToken token, string contextPath, string contextSha,
        CoreHlsCaptureEngineV1 workspace, string projectId, Guid claimId,
        Func<LocalPublicationScope, CancellationToken, Task> retain, LocalCompilerHost.ImagePin policyPin,
        LocalCompilerHost.ImagePin producerProvenancePin,
        Func<LocalPublicationScope.PublicationAuthorizationRequest, CancellationToken, Task<bool>> authorize,
        string stagedWorkspace,
        Func<LocalPublicationScope.ConfirmedPublicationContext, CancellationToken, Task<StudioWorkspaceSession>> loadWorkspace,
        IAcceptedPublicationConsumer consumer,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task> acceptWorkspace,
        LocalMsBuildCompiler.ScalarResumeSelectionApprover? approveSelection = null,
        LocalScalarResumeRetentionObserver? observePairedResume = null)
    {
        token.ThrowIfCancellationRequested();
        if (observePairedResume is not null && approveSelection is null)
            throw new ArgumentException("A paired-resume observer requires independent approval.", nameof(observePairedResume));

        LocalPublicationScope.PublicationConsumer consume = BindLocalPublicationConsumer(
            claimId, loadWorkspace, consumer, acceptWorkspace);
        return RunLocalPublicationAsync(project, sdk, graph, core, outputParent, token, contextPath,
            contextSha, workspace, projectId, claimId, retain, policyPin, producerProvenancePin,
            authorize, stagedWorkspace, consume, approveSelection, observePairedResume);
    }

    /// <summary>Run under an authority and input pins supplied by the owning deployment.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static Task<int> RunLocalPublicationAsync(string project, string sdk, string graph, string core,
        string outputParent, CancellationToken token, string contextPath, string contextSha,
        CoreHlsCaptureEngineV1 workspace, string projectId, Guid claimId,
        Func<LocalPublicationScope, CancellationToken, Task> retain, LocalCompilerHost.ImagePin policyPin,
        LocalCompilerHost.ImagePin producerProvenancePin,
        Func<LocalPublicationScope.PublicationAuthorizationRequest, CancellationToken, Task<bool>> authorize,
        string stagedWorkspace, LocalPublicationScope.PublicationConsumer consume)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(policyPin);
        ArgumentNullException.ThrowIfNull(producerProvenancePin);
        ArgumentNullException.ThrowIfNull(retain);
        ArgumentNullException.ThrowIfNull(authorize);
        ArgumentNullException.ThrowIfNull(consume);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedWorkspace);
        CSharpHlsBridgeWorkspace.VerifySdk(workspace);
        return LocalProjectHost.RunForPublicationAsync(project, sdk, graph, core, outputParent, token,
            contextPath, contextSha, workspace, projectId, claimId, retain, policyPin, producerProvenancePin,
            authorize, stagedWorkspace, consume);
    }

    /// <summary>Preserve the ordinary route unless the deployment supplies an independent X2 approval callback.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static Task<int> RunLocalPublicationAsync(string project, string sdk, string graph, string core,
        string outputParent, CancellationToken token, string contextPath, string contextSha,
        CoreHlsCaptureEngineV1 workspace, string projectId, Guid claimId,
        Func<LocalPublicationScope, CancellationToken, Task> retain, LocalCompilerHost.ImagePin policyPin,
        LocalCompilerHost.ImagePin producerProvenancePin,
        Func<LocalPublicationScope.PublicationAuthorizationRequest, CancellationToken, Task<bool>> authorize,
        string stagedWorkspace, LocalPublicationScope.PublicationConsumer consume,
        LocalMsBuildCompiler.ScalarResumeSelectionApprover? approveSelection,
        LocalScalarResumeRetentionObserver? observePairedResume)
    {
        if (approveSelection is null)
        {
            if (observePairedResume is not null)
                throw new ArgumentException("A paired-resume observer requires independent approval.", nameof(observePairedResume));
            return RunLocalPublicationAsync(project, sdk, graph, core, outputParent, token, contextPath, contextSha,
                workspace, projectId, claimId, retain, policyPin, producerProvenancePin, authorize, stagedWorkspace, consume);
        }
        return RunApprovedScalarResumeForLocalPublicationAsync(project, sdk, graph, core, outputParent, token,
            contextPath, contextSha, workspace, projectId, claimId, retain, policyPin, producerProvenancePin,
            authorize, stagedWorkspace, consume, approveSelection, observePairedResume);
    }

    /// <summary>Opt in to Host-owned X2 scalar resume after independent selection approval.</summary>
    /// <remarks>The callback must return an independently approved pin for the exact candidate bytes and deadline.
    /// This adapter does not create approval; a missing or refused approval remains a Host refusal.</remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static Task<int> RunApprovedScalarResumeForLocalPublicationAsync(string project, string sdk, string graph,
        string core, string outputParent, CancellationToken token, string contextPath, string contextSha,
        CoreHlsCaptureEngineV1 workspace, string projectId, Guid claimId,
        Func<LocalPublicationScope, CancellationToken, Task> retain, LocalCompilerHost.ImagePin policyPin,
        LocalCompilerHost.ImagePin producerProvenancePin,
        Func<LocalPublicationScope.PublicationAuthorizationRequest, CancellationToken, Task<bool>> authorize,
        string stagedWorkspace, LocalPublicationScope.PublicationConsumer consume,
        LocalMsBuildCompiler.ScalarResumeSelectionApprover approveSelection,
        LocalScalarResumeRetentionObserver? observePairedResume = null)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(policyPin);
        ArgumentNullException.ThrowIfNull(producerProvenancePin);
        ArgumentNullException.ThrowIfNull(retain);
        ArgumentNullException.ThrowIfNull(authorize);
        ArgumentNullException.ThrowIfNull(consume);
        ArgumentNullException.ThrowIfNull(approveSelection);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedWorkspace);
        CSharpHlsBridgeWorkspace.VerifySdk(workspace);

        async Task RetainAfterPairedResumeEvidenceAsync(LocalPublicationScope scope, CancellationToken retainToken)
        {
            var admission = scope.ReadAdmissionContext(retainToken);
            if (!admission.Compilation.VerifiedResumedCompile ||
                admission.Compilation.ApprovedScalarSelectionSha256 is not { } approvedSelectionSha256)
                throw new InvalidDataException("X2 retention requires a Host-admitted approved scalar resume.");

            // Read the stage and approval document together under one live admission revision before
            // allowing the deployment's normal retained callback to observe the scope.
            var paired = await scope.ReadAdmittedScalarResumeAsync(approvedSelectionSha256, retainToken)
                .ConfigureAwait(false);
            if (observePairedResume is not null)
                await observePairedResume(paired.Admission, paired.Stage, paired.Selection, retainToken)
                    .ConfigureAwait(false);
            await retain(scope, retainToken).ConfigureAwait(false);
        }

        return LocalProjectHost.RunApprovedScalarResumeForPublicationAsync(project, sdk, graph, core, outputParent,
            token, contextPath, contextSha, workspace, projectId, claimId, RetainAfterPairedResumeEvidenceAsync, policyPin,
            producerProvenancePin, authorize, stagedWorkspace, consume, approveSelection);
    }

    /// <summary>Bind the original Host CAS delivery to Studio's admitted workspace and owner.</summary>
    public static LocalPublicationScope.PublicationConsumer BindLocalPublicationConsumer(
        Func<LocalPublicationScope.ConfirmedPublicationContext, CancellationToken, Task<StudioWorkspaceSession>> loadWorkspace,
        IAcceptedPublicationConsumer consumer,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task> acceptWorkspace)
    {
        ArgumentNullException.ThrowIfNull(loadWorkspace);
        ArgumentNullException.ThrowIfNull(consumer);
        ArgumentNullException.ThrowIfNull(acceptWorkspace);
        return async (confirmed, revalidate, token) =>
        {
            token.ThrowIfCancellationRequested();
            var expected = confirmed.Expected;
            var raw = confirmed.Authorization;
            if (!Enum.TryParse(expected.Requested.Mode, ignoreCase: false, out StudioCSharpHlsValidationMode mode) ||
                !Enum.IsDefined(mode) || mode.ToString() != expected.Requested.Mode)
                throw new InvalidDataException("Local Host delivered an unsupported validation mode.");

            var context = new StudioAppliedRunV2ExpectedContext(
                new(expected.Documents.Policy, expected.Documents.Session, expected.Documents.Execution,
                    expected.Documents.Result, expected.Documents.Manifest, expected.Documents.Commit),
                expected.InvocationId, expected.AttemptId, expected.ClaimId,
                new(mode, expected.Requested.Profile, expected.Requested.RequirementsVersion, expected.Requested.ProviderIds),
                expected.RequestSha256, expected.SnapshotSha256, expected.SemanticProfile,
                expected.ProducerImageSha256, expected.ProducerSourceSnapshotSha256, expected.RuntimeInventorySha256,
                expected.CompilationSha256, expected.IsolationReceiptSha256, expected.DesignSetSha256,
                expected.WorkspaceManifestSha256, expected.PredecessorManifestSha256, expected.DeadlineUtc,
                expected.LedgerSha256, expected.Generation, expected.AuthorityScope, expected.CommitConfirmed);
            var delivery = new StudioTrustedPublicationAdapter.TrustedPublicationDelivery(
                new(raw.Policy.Bytes.ToArray(), raw.Session.Bytes.ToArray(), raw.Execution.Bytes.ToArray(),
                    raw.Result.Bytes.ToArray(), raw.AppliedRunManifest.Bytes.ToArray(), confirmed.Commit.Bytes.ToArray()),
                expected.WorkspaceManifestSha256, context);
            StudioWorkspaceSession workspace = await loadWorkspace(confirmed, token).ConfigureAwait(false);
            var adapter = new StudioTrustedPublicationAdapter(
                _ => Task.FromResult<StudioTrustedPublicationAdapter.TrustedPublicationDelivery?>(delivery),
                consumer, revalidate);
            await adapter.AcceptWorkspaceAsync(workspace, acceptWorkspace, token).ConfigureAwait(false);
        };
    }

    /// <summary>Bind the adapter lifetime to the Host-owned claim passed to one Local Host run.</summary>
    /// <remarks>Call once for each Host claim. The claim is checked against the confirmed Host context;
    /// distinct attempts bind distinct adapters, while a repeated delivery for this claim reuses its adapter.</remarks>
    public static LocalPublicationScope.PublicationConsumer BindLocalPublicationConsumer(Guid hostClaimId,
        Func<LocalPublicationScope.ConfirmedPublicationContext, CancellationToken, Task<StudioWorkspaceSession>> loadWorkspace,
        IAcceptedPublicationConsumer consumer,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task> acceptWorkspace)
    {
        if (hostClaimId == Guid.Empty)
            throw new ArgumentException("A Host-owned publication claim is required.", nameof(hostClaimId));
        ArgumentNullException.ThrowIfNull(loadWorkspace);
        ArgumentNullException.ThrowIfNull(consumer);
        ArgumentNullException.ThrowIfNull(acceptWorkspace);

        var serial = new SemaphoreSlim(1, 1);
        StudioTrustedPublicationAdapter.TrustedPublicationDelivery? activeDelivery = null;
        Action? activeRevalidate = null;
        LocalPublicationScope.ExpectedPublicationContext? firstHostContext = null;
        LocalAdmissionBinding? firstAdmissionBinding = null;
        Task<StudioTrustedPublicationAdapter.TrustedPublicationDelivery?> ReadDelivery(CancellationToken deliveryToken)
        {
            deliveryToken.ThrowIfCancellationRequested();
            return Task.FromResult(Volatile.Read(ref activeDelivery));
        }
        void RevalidateActiveHost() =>
            (Volatile.Read(ref activeRevalidate) ?? throw new InvalidOperationException(
                "The Local Host delivery context is unavailable.")).Invoke();
        var adapter = new StudioTrustedPublicationAdapter(ReadDelivery, consumer, RevalidateActiveHost);

        return async (confirmed, revalidate, token) =>
        {
            token.ThrowIfCancellationRequested();
            if (!await serial.WaitAsync(0, token).ConfigureAwait(false))
                throw new StudioTrustedPublicationAdapter.RefusedException(
                    StudioTrustedPublicationAdapter.RefusalReason.DuplicateClaim,
                    "The original Host claim is already being delivered.");
            try
            {
                token.ThrowIfCancellationRequested();
                var expected = confirmed.Expected;
                if (expected.ClaimId != hostClaimId)
                    throw new StudioTrustedPublicationAdapter.RefusedException(
                        StudioTrustedPublicationAdapter.RefusalReason.PinMismatch,
                        "The confirmed Host claim differs from the claim bound to this adapter.");
                var admissionBinding = LocalAdmissionBinding.From(confirmed.Authorization.Admission);
                var admission = confirmed.Authorization.Admission;
                var execution = admission.HostExecution;
                if (admission.InvocationId != expected.InvocationId || admission.AttemptId != expected.AttemptId ||
                    admission.ClaimId != expected.ClaimId || admission.IntentSha256 != expected.RequestSha256 ||
                    admission.DeadlineUtc != expected.DeadlineUtc ||
                    admission.Compilation.SemanticSnapshotSha256 != expected.SnapshotSha256 ||
                    admission.PredecessorManifestSha256 != expected.PredecessorManifestSha256 ||
                    admission.PolicySha256 != expected.Documents.Policy || execution is null ||
                    execution.CoreCliSha256 != expected.ProducerImageSha256 ||
                    execution.ProducerSourceSnapshotSha256 != expected.ProducerSourceSnapshotSha256 ||
                    execution.RuntimeInventorySha256 != expected.RuntimeInventorySha256 ||
                    execution.CandidateResultSha256 != expected.CompilationSha256 ||
                    execution.IsolationReceiptSha256 != expected.IsolationReceiptSha256 ||
                    admission.Compilation.DesignIndexSha256 != expected.DesignSetSha256)
                    throw new StudioTrustedPublicationAdapter.RefusedException(
                        StudioTrustedPublicationAdapter.RefusalReason.PinMismatch,
                        "The applied-run context differs from the original Host admission.");
                if (firstHostContext is null)
                {
                    firstHostContext = expected;
                    firstAdmissionBinding = admissionBinding;
                }
                else if (!SameBoundHostContext(firstHostContext, expected) || firstAdmissionBinding != admissionBinding)
                    throw new StudioTrustedPublicationAdapter.RefusedException(
                        StudioTrustedPublicationAdapter.RefusalReason.PinMismatch,
                        "The confirmed Host admission or publication context changed within the claim-bound adapter lifetime.");

                var raw = confirmed.Authorization;
                if (!Enum.TryParse(expected.Requested.Mode, ignoreCase: false, out StudioCSharpHlsValidationMode mode) ||
                    !Enum.IsDefined(mode) || mode.ToString() != expected.Requested.Mode)
                    throw new InvalidDataException("Local Host delivered an unsupported validation mode.");

                var context = new StudioAppliedRunV2ExpectedContext(
                    new(expected.Documents.Policy, expected.Documents.Session, expected.Documents.Execution,
                        expected.Documents.Result, expected.Documents.Manifest, expected.Documents.Commit),
                    expected.InvocationId, expected.AttemptId, expected.ClaimId,
                    new(mode, expected.Requested.Profile, expected.Requested.RequirementsVersion, expected.Requested.ProviderIds),
                    expected.RequestSha256, expected.SnapshotSha256, expected.SemanticProfile,
                    expected.ProducerImageSha256, expected.ProducerSourceSnapshotSha256, expected.RuntimeInventorySha256,
                    expected.CompilationSha256, expected.IsolationReceiptSha256, expected.DesignSetSha256,
                    expected.WorkspaceManifestSha256, expected.PredecessorManifestSha256, expected.DeadlineUtc,
                    expected.LedgerSha256, expected.Generation, expected.AuthorityScope, expected.CommitConfirmed);
                var delivery = new StudioTrustedPublicationAdapter.TrustedPublicationDelivery(
                    new(raw.Policy.Bytes.ToArray(), raw.Session.Bytes.ToArray(), raw.Execution.Bytes.ToArray(),
                        raw.Result.Bytes.ToArray(), raw.AppliedRunManifest.Bytes.ToArray(), confirmed.Commit.Bytes.ToArray()),
                    expected.WorkspaceManifestSha256, context);
                StudioWorkspaceSession workspace = await loadWorkspace(confirmed, token).ConfigureAwait(false);
                Volatile.Write(ref activeRevalidate, revalidate);
                Volatile.Write(ref activeDelivery, delivery);
                await adapter.AcceptWorkspaceAsync(workspace, acceptWorkspace, token).ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref activeDelivery, null);
                Volatile.Write(ref activeRevalidate, null);
                serial.Release();
            }
        };
    }

    private static bool SameBoundHostContext(LocalPublicationScope.ExpectedPublicationContext first,
        LocalPublicationScope.ExpectedPublicationContext current) =>
        first.Documents == current.Documents &&
        first.InvocationId == current.InvocationId &&
        first.AttemptId == current.AttemptId &&
        first.ClaimId == current.ClaimId &&
        first.Requested.Mode == current.Requested.Mode &&
        first.Requested.Profile == current.Requested.Profile &&
        first.Requested.RequirementsVersion == current.Requested.RequirementsVersion &&
        first.Requested.ProviderIds.IsDefault == current.Requested.ProviderIds.IsDefault &&
        (first.Requested.ProviderIds.IsDefault ||
            first.Requested.ProviderIds.SequenceEqual(current.Requested.ProviderIds, StringComparer.Ordinal)) &&
        first.RequestSha256 == current.RequestSha256 &&
        first.SnapshotSha256 == current.SnapshotSha256 &&
        first.SemanticProfile == current.SemanticProfile &&
        first.ProducerImageSha256 == current.ProducerImageSha256 &&
        first.ProducerSourceSnapshotSha256 == current.ProducerSourceSnapshotSha256 &&
        first.RuntimeInventorySha256 == current.RuntimeInventorySha256 &&
        first.CompilationSha256 == current.CompilationSha256 &&
        first.IsolationReceiptSha256 == current.IsolationReceiptSha256 &&
        first.DesignSetSha256 == current.DesignSetSha256 &&
        first.WorkspaceManifestSha256 == current.WorkspaceManifestSha256 &&
        first.PredecessorManifestSha256 == current.PredecessorManifestSha256 &&
        first.DeadlineUtc == current.DeadlineUtc &&
        first.LedgerSha256 == current.LedgerSha256 &&
        first.Generation == current.Generation &&
        first.AuthorityScope == current.AuthorityScope &&
        first.CommitConfirmed == current.CommitConfirmed;
}
#endif
