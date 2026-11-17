namespace CircuitWeave.Studio.Export.GraphLayouts;

/// <summary>Fixed one-argument Graphviz action with bounded optional standard input.</summary>
public sealed record GraphvizProcessRequest(string ExecutablePath, string WorkingDirectory,
    string Argument, byte[]? StandardInput, int MaximumStandardOutputBytes);

public sealed record GraphvizProcessResult(int ExitCode, byte[] StandardOutput,
    byte[] StandardError, bool OutputTruncated);

/// <summary>Host-owned bridge; implementations must apply their own pin and approval policy.</summary>
public interface IGraphvizProcessRunner
{
    Task<GraphvizProcessResult> RunAsync(GraphvizProcessRequest request,
        CancellationToken cancellationToken = default);
}
