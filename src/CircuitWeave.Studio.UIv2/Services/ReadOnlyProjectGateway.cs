using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Services;

// The dialog validates host lineage before transferring this exact snapshot to the load gate.
internal sealed class PreparedScalarPublication
{
    private int _consumed;
    private readonly ReadOnlyMemory<byte> _receipt;
    public StudioWorkspaceSession Session { get; }
    public int SourceCount { get; }
    public ReadOnlyMemory<byte> ReceiptBytes => _receipt.ToArray();

    private PreparedScalarPublication(StudioWorkspaceSession session, ReadOnlyMemory<byte> receipt)
    {
        Session = session;
        SourceCount = session.CapturedSourceTexts?.Count ?? throw new InvalidDataException("Missing captured sources.");
        _receipt = receipt;
    }

    public static async Task<PreparedScalarPublication> CaptureAsync(CSharpHlsProducerRun run, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var receipt = run.ProducerReceipt;
        var host = run.HostReceipt;
        if (host.Schema != CSharpHlsProducerHost.HostReceiptSchema || host.ExitCode != 0 ||
            receipt.Length is < 1 or > CSharpHlsProducerReceiptReader.MaximumBytes ||
            run.AtomicReceiptSha256 is not { Length: 64 } ||
            run.ProducerResponse.Length is < 1 or > CSharpHlsProducerHost.MaximumOutputBytesPerStream ||
            !string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(run.ProducerResponse.Span)),
                host.StandardOutputSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Scalar Host receipt, outcome or response digest differs from the approved run.");
        var loaded = await new ReadOnlyProjectGateway().OpenPinnedAsync(
            run.PublicationPath, host.ManifestSha256, token).ConfigureAwait(false);
        if (!loaded.Success || loaded.Value is not { } session)
            throw new InvalidDataException("Studio loader refused the Core publication: " + loaded.Error);
        token.ThrowIfCancellationRequested();
        if (session.ArtifactSetCoherence != StudioArtifactSetCoherence.Pinned ||
            session.SourceInventory is null || session.CapturedSourceTexts is not { Count: > 0 } ||
            !session.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) ||
            !session.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog))
            throw new InvalidDataException("Core publication requires Sources, HWIR and RTL in one snapshot.");
        var parsed = CSharpHlsProducerReceiptReader.Read(receipt, host.RequestSha256, session,
            host.ProducerImageSha256, host.ProducerSourceSnapshotSha256, run.AtomicReceiptSha256);
        if (!string.Equals(host.ManifestSha256, parsed.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
            session.CSharpHlsDesignIndex?.Roots.SingleOrDefault(root => root.RootId == parsed.DefaultRootId)
                is not { Status: "CandidateHwirPublished", RtlStatus: "CandidateOnly", RtlArtifactId: not null })
            throw new InvalidDataException("The approved scalar root requires HWIR and candidate RTL in the host manifest.");
        token.ThrowIfCancellationRequested();
        if (host.ProjectCaptureReceipt is { } capture)
        {
            string approvedCapture = host.GeneratorRouteReceipt?.AttachedCaptureSha256 ?? capture.CaptureSha256;
            if (host.ProjectCaptureReceiptSha256 is not { Length: 64 } capturePin ||
                capture.Configuration != parsed.Configuration || capture.TargetFramework != parsed.TargetFramework ||
                !string.Equals(approvedCapture, parsed.CaptureSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Project capture, configuration or target differs from the scalar receipt.");
            parsed = parsed with
            {
                CaptureProjectRelativePath = capture.ProjectRelativePath,
                CaptureProjectTreeSha256 = capture.ProjectTreeSha256,
                CaptureHostReceiptSha256 = capturePin
            };
        }
        return new(session with { CSharpHlsProducerReceipt = parsed }, receipt);
    }

    public StudioWorkspaceSession Consume(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (path != Session.ProjectPath || Interlocked.Exchange(ref _consumed, 1) != 0)
            throw new InvalidDataException("Scalar publication path mismatch or handoff already consumed.");
        return Session;
    }
}

// Ordinary loader evidence is independent of receipt admission. A receipt
// refusal cannot publish a replacement, but observed bytes can affect freshness.
internal sealed record ProducerPublicationLoad(
    StudioLoadResult<StudioWorkspaceSession> Result, StudioWorkspaceSession? ObservedPublication);

/// <summary>Never parse/guess publications in UIv2; delegate to the existing admitted loader.</summary>
internal sealed class ReadOnlyProjectGateway
{
    private readonly Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> _open;

    internal ReadOnlyProjectGateway()
    {
        var loader = new StudioWorkspaceLoader();
        _open = (path, token) => Task.Run(() => loader.OpenAsync(path, token), token);
    }

    internal ReadOnlyProjectGateway(
        Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> openForTests) =>
        _open = openForTests ?? throw new ArgumentNullException(nameof(openForTests));

    public Task<StudioLoadResult<StudioWorkspaceSession>> OpenAsync(
        string path, CancellationToken token)
    {
        RequireManifestPath(path);
        // Opening the no-follow Windows directory chain and manifest is synchronous.
        token.ThrowIfCancellationRequested();
        return _open(path, token);
    }

    public Task<StudioLoadResult<StudioWorkspaceSession>> OpenPinnedAsync(
        string path, string expectedManifestSha256, CancellationToken token)
    {
        RequireManifestPath(path);
        token.ThrowIfCancellationRequested();
        var loader = new StudioWorkspaceLoader();
        return Task.Run(() => loader.OpenPinnedAsync(path, expectedManifestSha256, token), token);
    }

    private static void RequireManifestPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) ||
            !Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose an absolute studio.project.json", nameof(path));
    }

    public Task<ProducerPublicationLoad> OpenCSharpHlsAsync(
        string path, string requestSha256, ReadOnlyMemory<byte> producerReceipt,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new ProducerPublicationLoad(new(null,
            "Raw producer receipts cannot authorize publication. Open through the approved scalar host."), null));
    }
}
