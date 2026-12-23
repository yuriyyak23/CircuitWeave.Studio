#if STUDIO_CORE_REOPEN
using System.Reflection;
using System.Security.Cryptography;
using CircuitWeave.Cli;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>In-process caller for a provisioned Core and the Host's existing approved inputs.</summary>
public static class CSharpHlsReopenedStageHost
{
    public static Task<CSharpHlsCompileResponse> DeliverAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string selectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        Func<CSharpHlsReopenedStage.ExpectedContext> readHostContext,
        Func<CSharpHlsReopenedStage, bool> decide, CancellationToken token = default) =>
        DeliverCoreAsync(engine, deployment, approvedRevision, approved, selectionSha256, inputs,
            context, workspace, options, null, readHostContext, decide, token);

    public static Task<CSharpHlsCompileResponse> ResumeScalarAndDeliverAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string selectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        ScalarResumeInputV1 selection, Func<CSharpHlsReopenedStage.ExpectedContext> readHostContext,
        Func<CSharpHlsReopenedStage, bool> decide, CancellationToken token = default) =>
        DeliverCoreAsync(engine, deployment, approvedRevision, approved, selectionSha256, inputs,
            context, workspace, options, selection ?? throw new ArgumentNullException(nameof(selection)),
            readHostContext, decide, token);

    /// <summary>One Host-owned scalar delivery. Retain the handle across acknowledgement retries.</summary>
    public sealed class ScalarDelivery
    {
        private readonly Lazy<Task<CSharpHlsCompileResponse>> outcome;

        internal ScalarDelivery(Func<Task<CSharpHlsCompileResponse>> execute) =>
            outcome = new(execute, LazyThreadSafetyMode.ExecutionAndPublication);

        /// <summary>Wait for the original outcome. Cancelling this wait leaves the Host operation running.</summary>
        public Task<CSharpHlsCompileResponse> ReadOutcomeAsync(CancellationToken waitToken = default)
        {
            waitToken.ThrowIfCancellationRequested();
            return outcome.Value.WaitAsync(waitToken);
        }
    }

    public static ScalarDelivery PrepareScalarDelivery(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string selectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        ReadOnlyMemory<byte> selectionBytes, string approvedSelectionSha256,
        Func<CSharpHlsReopenedStage.ExpectedContext> readHostContext,
        Func<CSharpHlsReopenedStage, bool> decide, CancellationToken hostToken = default)
    {
        hostToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(readHostContext);
        ArgumentNullException.ThrowIfNull(decide);
        var selection = ScalarResumeInputV1.ReadPinned(selectionBytes.Span, approvedSelectionSha256);
        var frozenOptions = new Dictionary<string, string>(options, StringComparer.Ordinal);
        return new(() => ResumeScalarAndDeliverAsync(engine, deployment, approvedRevision, approved,
            selectionSha256, inputs, context, workspace, frozenOptions, selection, readHostContext, decide, hostToken));
    }

    private static async Task<CSharpHlsCompileResponse> DeliverCoreAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string selectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        ScalarResumeInputV1? selection, Func<CSharpHlsReopenedStage.ExpectedContext> readHostContext,
        Func<CSharpHlsReopenedStage, bool> decide, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(readHostContext);
        ArgumentNullException.ThrowIfNull(decide);
        token.ThrowIfCancellationRequested();
        CSharpHlsBridgeWorkspace.VerifySdk(engine);
        string? pin = typeof(CSharpHlsReopenedStageHost).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(attribute => attribute.Key == "CoreReopenAssemblySha256")?.Value;
        var core = typeof(CSharpHlsCompileService).Assembly;
        if (core.GetName().Name != "CircuitWeave.Cli" || string.IsNullOrEmpty(core.Location) || pin is not { Length: 64 })
            throw new InvalidDataException("A file-backed Core CLI with a deployment pin is required.");
        using var image = File.Open(core.Location, FileMode.Open, FileAccess.Read, FileShare.Read);
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(image, token).ConfigureAwait(false));
        if (!string.Equals(actual, pin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Runtime Core CLI differs from the deployment pin.");

        return await (selection is null
            ? CSharpHlsCompileService.CompileReopenedAndDeliverAsync(engine, deployment,
                approvedRevision, approved, selectionSha256, inputs, context, workspace, options, Consume, token)
            : CSharpHlsCompileService.ResumeScalarAndDeliverAsync(engine, deployment,
                approvedRevision, approved, selectionSha256, inputs, context, workspace, options, selection, Consume, token))
            .ConfigureAwait(false);

        Task<bool> Consume(CSharpHlsCompileResponse response, DateTimeOffset deadline,
            Action revalidate, CancellationToken deliveryToken)
        {
            var expected = readHostContext()
                ?? throw new InvalidDataException("The Host did not supply the approved delivery context.");
            if (expected.Project != approvedRevision.ProjectId ||
                expected.Ledger != approvedRevision.LedgerSha256 ||
                expected.Generation != approvedRevision.Generation ||
                expected.Request != approved.RequestSha256)
                throw new InvalidDataException("The Host delivery context differs from the approved reopen inputs.");

            return Task.FromResult(CSharpHlsReopenedStage.DeliverForHost(
                response.ReopenedStageBytes.AsMemory(), expected, deadline, revalidate, decide, deliveryToken));
        }
    }
}
#endif
