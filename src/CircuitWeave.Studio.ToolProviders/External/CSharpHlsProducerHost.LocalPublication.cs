#if STUDIO_BRIDGE_LOCAL_PUBLICATION_V2
using CircuitWeave.Studio.Integration;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;

namespace CircuitWeave.Studio.ToolProviders.External;

public static partial class CSharpHlsProducerHost
{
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
        ArgumentNullException.ThrowIfNull(authorize);
        ArgumentNullException.ThrowIfNull(consume);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedWorkspace);
        CSharpHlsBridgeWorkspace.VerifySdk(workspace);
        return LocalProjectHost.RunForPublicationAsync(project, sdk, graph, core, outputParent, token,
            contextPath, contextSha, workspace, projectId, claimId, retain, policyPin, producerProvenancePin,
            authorize, stagedWorkspace, consume);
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
}
#endif
