namespace CircuitWeave.Studio.Contracts;

public sealed record StudioLoadResult<T>(T? Value, string? Error)
{
    public bool Success => Value is not null && Error is null;
}

public interface IStudioProjectReader
{
    Task<StudioLoadResult<StudioProjectManifest>> ReadAsync(
        string projectPath, CancellationToken cancellationToken = default);
}
public interface IStudioGraphReader
{
    Task<StudioLoadResult<StudioGraphSnapshot>> ReadAsync(
        string graphPath, CancellationToken cancellationToken = default);
}
public interface IStudioGraphExporter
{
    string Format { get; }
    string Export(StudioGraphSnapshot snapshot);
}
public interface IStudioSourceNavigator
{
    Task<bool> OpenAsync(StudioSourceLocation location,
        CancellationToken cancellationToken = default);
}
public interface IStudioArtifactLocator
{
    string ResolveExistingPath(string projectDirectory, StudioArtifactReference artifact);
}
public interface IStudioDocumentationSource
{
    IReadOnlyList<StudioVerificationItem> LoadStages(string artifactPath);
}
public interface IStudioToolExecutor
{
    Task<StudioToolResult> RunAsync(StudioToolRequest request,
        CancellationToken cancellationToken = default);
}
public sealed record StudioToolRequest(
    string ToolId, IReadOnlyList<string> Arguments, string Workspace,
    TimeSpan Timeout, byte[]? StandardInput = null, string? InputTreeSha256 = null);
public sealed record StudioToolResult(
    string ToolId, int ExitCode, string ExecutableSha256, bool OutputTruncated,
    string DiagnosticSummary);
