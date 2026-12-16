using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Import;

/// <summary>Runs one frozen Core request after the wizard has shown and obtained one-use approval.</summary>
internal static class CSharpHlsBuildCoordinator
{
    public static async Task<CSharpHlsProducerRun?> RunApprovedFromCaptureAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> capture, string captureSha256, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken cancellationToken,
        StudioCSharpHlsValidationMode? requestedMode,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt = null, CSharpHlsScheduledInput? scheduled = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(approve);
        await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareFromCaptureAsync(
            producerProfile, hostProfile, capture, captureSha256, semanticContext, cancellationToken,
            projectCaptureReceipt, scheduled);
        if (!await approve(preview)) return null;
        cancellationToken.ThrowIfCancellationRequested();
        CSharpHlsRunApproval grant = preview.ApproveOnce();
        return await CSharpHlsProducerHost.RunAsync(preview, grant,
            cancellationToken: cancellationToken);
    }

    public static async Task<CSharpHlsProducerRun?> RunApprovedProjectCaptureAndProduceAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        CSharpHlsCaptureRuntimeProfile captureProfile, string projectRoot, string projectRelativePath,
        string targetFramework, string configuration, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProjectCapturePreview, Task<CSharpHlsProjectCaptureApproval?>> approveCapture,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approveProducer,
        CancellationToken cancellationToken,
        CSharpHlsGeneratorRouteProfile? generatorRouteProfile = null,
        Func<CSharpHlsGeneratorRoutePreview, Task<CSharpHlsGeneratorRouteApproval?>>? approveGeneratorRoute = null,
        StudioCSharpHlsValidationMode? requestedMode = null, CSharpHlsScheduledInput? scheduled = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(approveCapture);
        ArgumentNullException.ThrowIfNull(approveProducer);
        CSharpHlsProjectCaptureRun? capture = await CSharpHlsProducerHost.RunApprovedProjectCaptureAsync(
            producerProfile, hostProfile, captureProfile, projectRoot, projectRelativePath,
            targetFramework, configuration, approveCapture, cancellationToken).ConfigureAwait(false);
        if (capture is null) return null;
        cancellationToken.ThrowIfCancellationRequested();
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        CSharpHlsGeneratorRouteNeed routeNeed = CSharpHlsGeneratorRouteHost.ClassifyCapture(capture.CaptureBytes);
        if (routeNeed is CSharpHlsGeneratorRouteNeed.RequiredForRoot or CSharpHlsGeneratorRouteNeed.RequiredForProjectGraph)
        {
            if (generatorRouteProfile is null || approveGeneratorRoute is null)
                throw new InvalidDataException("CWHLS1017: this capture requires the pinned, approved root generator route.");
            CSharpHlsGeneratorRouteRun? route = await CSharpHlsGeneratorRouteHost.RunApprovedAsync(
                generatorRouteProfile, producerProfile, capture.CaptureBytes, semanticContext,
                approveGeneratorRoute, cancellationToken).ConfigureAwait(false);
            if (route is null) return null;
            cancellationToken.ThrowIfCancellationRequested();
            CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
            await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareAsync(
                producerProfile, hostProfile, route.FinalRequestBytes, cancellationToken,
                capture.HostReceipt, route, scheduled).ConfigureAwait(false);
            if (!await approveProducer(preview).ConfigureAwait(false)) return null;
            cancellationToken.ThrowIfCancellationRequested();
            return await CSharpHlsProducerHost.RunAsync(preview, preview.ApproveOnce(),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        return await RunApprovedFromCaptureAsync(producerProfile, hostProfile,
            capture.CaptureBytes, capture.CaptureSha256, semanticContext, approveProducer,
            cancellationToken, requestedMode: requestedMode,
            projectCaptureReceipt: capture.HostReceipt, scheduled: scheduled).ConfigureAwait(false);
    }

    public static async Task<CSharpHlsProducerRun?> RunApprovedAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> request, Func<CSharpHlsProducerRunPreview, Task<bool>> approve,
        CancellationToken cancellationToken, StudioCSharpHlsValidationMode? requestedMode = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(approve);
        await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareAsync(
            producerProfile, hostProfile, request, cancellationToken);
        if (!await approve(preview)) return null;
        cancellationToken.ThrowIfCancellationRequested();
        CSharpHlsRunApproval grant = preview.ApproveOnce();
        return await CSharpHlsProducerHost.RunAsync(preview, grant,
            cancellationToken: cancellationToken);
    }
}
