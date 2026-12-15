using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Integration;
using System.Text.Json;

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

    internal static async Task<byte[]> ReadSemanticContextAsync(string contextPath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var stream = new FileStream(contextPath, FileMode.Open, FileAccess.Read,
            FileShare.Read, 8192, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = stream.Length;
        if (length is < 1 or > CSharpHlsProducerHost.MaximumSemanticContextBytes)
            throw new InvalidDataException("Semantic context must be a non-empty JSON file no larger than 12 MiB.");
        byte[] bytes = new byte[(int)length];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Semantic context changed length while reading.");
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
        try
        {
            using JsonDocument document = JsonDocument.Parse(frozen,
                new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schemaVersion", out JsonElement schema) ||
                schema.ValueKind != JsonValueKind.String ||
                schema.GetString() != "circuitweave.csharp-hls-semantic-context/v1" ||
                !root.TryGetProperty("configuration", out JsonElement config) ||
                config.ValueKind != JsonValueKind.String || config.GetString() is not ("Debug" or "Release"))
                throw new InvalidDataException("Semantic context must be v1 and explicitly select Debug or Release.");
            configuration = config.GetString()!;
        }
        catch (JsonException ex) { throw new InvalidDataException("Semantic context JSON refused.", ex); }
        return new(Path.GetFullPath(readRoot), Path.GetFullPath(projectPath), relative, configuration, frozen);
    }

    // These are current host-supported manual hints, not discovered project TFMs.
    internal static bool IsSupportedTargetHint(string? targetFramework) =>
        targetFramework is "net10.0" or "net11.0";

    internal string RequireTargetHint(string? targetFramework) =>
        IsSupportedTargetHint(targetFramework) ? targetFramework! :
            throw new InvalidDataException("Explicitly select a supported Core capture target framework.");

    // Caller receives a copy; changing its array cannot rewrite the draft.
    internal byte[] CopySemanticContext() => _semanticContext.ToArray();
}

/// <summary>Runs one frozen Core request after the wizard has shown and obtained one-use approval.</summary>
internal static class CSharpHlsBuildCoordinator
{
    public static async Task<CSharpHlsProducerRun?> RunApprovedFromCaptureAsync(
        CSharpHlsProducerRuntimeProfile producerProfile, YosysWslRuntimeProfile hostProfile,
        ReadOnlyMemory<byte> capture, string captureSha256, ReadOnlyMemory<byte> semanticContext,
        Func<CSharpHlsProducerRunPreview, Task<bool>> approve, CancellationToken cancellationToken,
        StudioCSharpHlsValidationMode? requestedMode,
        CSharpHlsProjectCaptureHostReceipt? projectCaptureReceipt = null)
    {
        CSharpHlsRunPolicyCompatibility.RequireAvailableRoute(requestedMode);
        ArgumentNullException.ThrowIfNull(approve);
        await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareFromCaptureAsync(
            producerProfile, hostProfile, capture, captureSha256, semanticContext, cancellationToken,
            projectCaptureReceipt);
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
        StudioCSharpHlsValidationMode? requestedMode = null)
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
                capture.HostReceipt, route).ConfigureAwait(false);
            if (!await approveProducer(preview).ConfigureAwait(false)) return null;
            cancellationToken.ThrowIfCancellationRequested();
            return await CSharpHlsProducerHost.RunAsync(preview, preview.ApproveOnce(),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        return await RunApprovedFromCaptureAsync(producerProfile, hostProfile,
            capture.CaptureBytes, capture.CaptureSha256, semanticContext, approveProducer,
            cancellationToken, requestedMode: requestedMode,
            projectCaptureReceipt: capture.HostReceipt).ConfigureAwait(false);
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
