using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Services;

// Ordinary loader evidence is independent of receipt admission. A receipt
// refusal cannot publish a replacement, but observed bytes can affect freshness.
internal sealed record ProducerPublicationLoad(
    StudioLoadResult<StudioWorkspaceSession> Result, StudioWorkspaceSession? ObservedPublication);

/// <summary>Never parse/guess publications in UIv2; delegate to the existing admitted loader.</summary>
internal sealed class ReadOnlyProjectGateway
{
    private readonly StudioWorkspaceLoader _loader = new();

    public Task<StudioLoadResult<StudioWorkspaceSession>> OpenAsync(
        string path, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(path) ||
            !Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose an absolute studio.project.json", nameof(path));
        return _loader.OpenAsync(path, token);
    }

    public async Task<ProducerPublicationLoad> OpenCSharpHlsAsync(
        string path, string requestSha256, ReadOnlyMemory<byte> producerReceipt,
        CancellationToken token)
    {
        StudioLoadResult<StudioWorkspaceSession> result = await OpenAsync(path, token).ConfigureAwait(false);
        if (!result.Success || result.Value is null) return new(result, null);
        StudioWorkspaceSession observed = result.Value;
        try
        {
            StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(
                producerReceipt, requestSha256, result.Value);
            return new(result with { Value = observed with { CSharpHlsProducerReceipt = receipt } }, observed);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or
            ArgumentException or InvalidOperationException or OverflowException)
        {
            return new(new(null, "Core C# HLS receipt rejected: " + ex.Message), observed);
        }
    }
}

