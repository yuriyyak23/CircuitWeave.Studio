using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Export;

public enum VisualizationExportKind
{
    Dot, GraphvizSvg, YosysNetlistSvg, WaveDromSvg, VcdWaveform,
    FstWaveform, DigitalJsNetlist
}
public sealed record VisualizationExportRequest(
    VisualizationExportKind Kind, string InputArtifactId,
    string OutputRelativePath, IReadOnlyDictionary<string, string>? Options = null);
public sealed record VisualizationExportResult(
    bool Succeeded, string? OutputPath, string? Sha256,
    string? Diagnostic, bool SourceIsVerified);
public interface IStudioVisualizationPipeline
{
    Task<VisualizationExportResult> ExportAsync(
        VisualizationExportRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Legacy artifact-ID entry point has no approved binary/profile or validated
/// snapshot input. It must fail closed. S07's typed, pinned entry point is
/// GraphLayouts.PinnedGraphvizLayoutProvider.RenderAsync.
/// </summary>
public sealed class ExternalDiagramPipeline : IStudioVisualizationPipeline
{
    public Task<VisualizationExportResult> ExportAsync(
        VisualizationExportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new VisualizationExportResult(
            false, null, null,
            "Blocked: artifact-ID requests cannot authorize external tools. Supply an explicitly " +
            "approved native Graphviz profile and validated graph through the S07 typed provider.",
            false));
    }
}
