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
    public static async Task<CSharpHlsCompileResponse> DeliverAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string selectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        Func<CSharpHlsReopenedStage.ExpectedContext> readHostContext,
        Func<CSharpHlsReopenedStage, bool> decide, CancellationToken token = default)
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

        return await CSharpHlsCompileService.CompileReopenedAndDeliverAsync(engine, deployment,
            approvedRevision, approved, selectionSha256, inputs, context, workspace, options,
            (response, deadline, revalidate, deliveryToken) =>
            {
                if (!CSharpHlsReopenedStage.DeliverForHost(response.ReopenedStageBytes.AsMemory(),
                        readHostContext(), deadline, revalidate, decide, deliveryToken))
                    throw new InvalidDataException("The workspace owner refused the reopened stage.");
                return Task.CompletedTask;
            }, token).ConfigureAwait(false);
    }
}
#endif
