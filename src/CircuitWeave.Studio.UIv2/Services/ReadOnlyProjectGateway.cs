using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Services;

// The dialog validates host lineage before transferring this exact snapshot to the load gate.
internal sealed class PreparedScalarPublication
{
    private int _consumed;
    private readonly byte[] _receipt;
    public StudioWorkspaceSession Session { get; }
    public int SourceCount { get; }
    public ReadOnlyMemory<byte> ReceiptBytes => _receipt.ToArray();

    private PreparedScalarPublication(StudioWorkspaceSession session, byte[] receipt)
    {
        Session = session;
        SourceCount = session.CapturedSourceTexts?.Count ?? throw new InvalidDataException("Missing captured sources.");
        _receipt = receipt;
    }

    public static async Task<PreparedScalarPublication> CaptureAsync(CSharpHlsProducerRun run, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (run.ProducerReceipt.Length is < 1 or > CSharpHlsProducerReceiptReader.MaximumBytes)
            throw new InvalidDataException("Missing or oversized producer receipt.");
        byte[] receipt = run.ProducerReceipt.ToArray();
        var host = run.HostReceipt;
        var loaded = await new ReadOnlyProjectGateway().OpenAsync(run.PublicationPath, token).ConfigureAwait(false);
        if (!loaded.Success || loaded.Value is not { } session)
            throw new InvalidDataException("Studio loader refused the Core publication: " + loaded.Error);
        if (session.SourceInventory is null || session.CapturedSourceTexts is not { Count: > 0 } ||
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
    private readonly StudioWorkspaceLoader _loader = new();
    private readonly Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>>? _openForTests;

    internal ReadOnlyProjectGateway() { }
    internal ReadOnlyProjectGateway(
        Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> openForTests) =>
        _openForTests = openForTests;

    public Task<StudioLoadResult<StudioWorkspaceSession>> OpenAsync(
        string path, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(path) ||
            !Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose an absolute studio.project.json", nameof(path));
        // Opening the no-follow Windows directory chain and manifest is synchronous.
        return Task.Run(() => _loader.OpenAsync(path, token), token);
    }

    public async Task<ProducerPublicationLoad> OpenCSharpHlsAsync(
        string path, string requestSha256, ReadOnlyMemory<byte> producerReceipt,
        CancellationToken token)
    {
        // The caller can own mutable backing storage. Freeze before the first await.
        byte[]? receipt = producerReceipt.Length is >= 1 and <= CSharpHlsProducerReceiptReader.MaximumBytes
            ? producerReceipt.ToArray() : null;
        StudioLoadResult<StudioWorkspaceSession> result = await
            (_openForTests ?? OpenAsync)(path, token).ConfigureAwait(false);
        if (!result.Success || result.Value is null) return new(result, null);
        StudioWorkspaceSession observed = result.Value;
        try
        {
            if (receipt is null) throw new InvalidDataException("Core C# HLS receipt exceeds its byte bound.");
            StudioCSharpHlsProducerReceipt parsed = CSharpHlsProducerReceiptReader.Read(
                receipt, requestSha256, result.Value);
            return new(result with { Value = observed with { CSharpHlsProducerReceipt = parsed } }, observed);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or
            ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException or FormatException)
        {
            return new(new(null, "Core C# HLS receipt rejected: " + ex.Message), observed);
        }
    }
}

