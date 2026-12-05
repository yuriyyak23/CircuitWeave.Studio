using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Export.GraphLayouts;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Explicit host entry point for candidate-only Graphviz layout via the shared session bridge.</summary>
public sealed class GraphvizApprovedHost(ExternalToolHostSession session)
{
    private static readonly Regex ExactVersionPattern = new(
        "\\Adot - graphviz version (?<version>[A-Za-z0-9][A-Za-z0-9._+-]{0,63})(?: \\([A-Za-z0-9._+-]{1,63}\\))?\\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public async Task<GraphvizLayoutResult> RenderAsync(StudioGraphSnapshot graph,
        string exactVersionOutput, bool userApproved, CancellationToken cancellationToken = default)
    {
        if (!userApproved)
            return new(GraphvizLayoutOutcome.Blocked, null, null, null, null,
                "Blocked: explicit user approval is required.");
        try
        {
            ArgumentNullException.ThrowIfNull(session);
            if (!session.Registry.TryGet("graphviz", out ApprovedToolProvider? provider) ||
                session.GraphvizRuntime is null ||
                !provider.Actions.TryGetValue("version", out ApprovedToolAction? version) ||
                !provider.Actions.TryGetValue("render", out ApprovedToolAction? render) ||
                version.ExactArguments.Count != 1 || version.ExactArguments[0] != "-V" ||
                render.ExactArguments.Count != 1 || render.ExactArguments[0] != "-Tsvg")
                return new(GraphvizLayoutOutcome.Blocked, null, null, null, null,
                    "Blocked: no fixed Graphviz provider is registered in the trusted host session.");
            if (string.IsNullOrWhiteSpace(exactVersionOutput) || exactVersionOutput.Length > 160)
                return new(GraphvizLayoutOutcome.Blocked, null, null, null, null,
                    "Blocked: Graphviz version output must have the exact pinned version token.");
            Match versionMatch = ExactVersionPattern.Match(exactVersionOutput);
            if (!versionMatch.Success ||
                !versionMatch.Groups["version"].Value.Equals(provider.VersionPin, StringComparison.Ordinal))
                return new(GraphvizLayoutOutcome.Blocked, null, null, null, null,
                    "Blocked: Graphviz version output must have the exact pinned version token.");

            TimeSpan timeout = version.MaximumDuration < render.MaximumDuration
                ? version.MaximumDuration : render.MaximumDuration;
            GraphvizToolApproval approval = new GraphvizToolApproval(provider.AbsoluteExecutablePath,
                provider.ExecutableSha256, exactVersionOutput, timeout);
            GraphvizBridgeRunner runner = new GraphvizBridgeRunner(session, provider, session.GraphvizRuntime, version, render);
            return await new PinnedGraphvizLayoutProvider(runner)
                .RenderAsync(graph, approval, cancellationToken);
        }
        catch (ToolCleanupUnconfirmedException)
        { return new(GraphvizLayoutOutcome.CleanupUnconfirmed, null, null, null, null, "Graphviz cleanup unconfirmed."); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or FormatException or
            UnauthorizedAccessException or InvalidOperationException)
        {
            return new(GraphvizLayoutOutcome.Blocked, null, null, null, null,
                "Blocked: Graphviz host setup failed (" + ex.GetType().Name + ").");
        }
    }

    private sealed class GraphvizBridgeRunner(ExternalToolHostSession session,
        ApprovedToolProvider provider, GraphvizRuntimeProfile runtime, ApprovedToolAction version,
        ApprovedToolAction render) : IGraphvizProcessRunner
    {
        public async Task<GraphvizProcessResult> RunAsync(GraphvizProcessRequest request,
            CancellationToken cancellationToken)
        {
            if (!SafeToolPaths.Equal(request.ExecutablePath, provider.AbsoluteExecutablePath) ||
                !SafeToolPaths.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.WorkingDirectory)),
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))) ||
                request.Argument is not ("-V" or "-Tsvg"))
                throw new InvalidDataException("Graphviz action is outside the fixed host allowlist.");
            ApprovedToolAction action = request.Argument == "-V" ? version : render;
            await RequireRuntimeCurrentAsync(provider.AbsoluteExecutablePath, runtime, cancellationToken);
            StudioToolRequest toolRequest = new("graphviz", action.ExactArguments,
                // PinnedGraphvizLayoutProvider uses the OS temp directory internally.
                // Treat that fixed input as an implementation detail and route the actual
                // approved process into the host-selected trusted work directory.
                session.TrustedWorkingDirectory, action.MaximumDuration, request.StandardInput);
            session.Bridge.ApprovalGate.ApproveOnce(toolRequest, action.Id, action.Permission);
            ToolExecutionReceipt receipt = await session.Bridge.Executor.RunDetailedAsync(toolRequest,
                cancellationToken);
            if (receipt.Status == ToolRunStatus.CleanupUnconfirmed)
                throw new ToolCleanupUnconfirmedException("Graphviz cleanup unconfirmed.");
            await RequireRuntimeCurrentAsync(provider.AbsoluteExecutablePath, runtime, cancellationToken);
            if (receipt.Status == ToolRunStatus.Cancelled && cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);
            if (receipt.Status != ToolRunStatus.CompletedUnqualified)
                throw new InvalidDataException(receipt.Diagnostic);
            return new(receipt.ExitCode, Encoding.UTF8.GetBytes(receipt.CapturedStdout),
                Encoding.UTF8.GetBytes(receipt.CapturedStderr), receipt.OutputTruncated);
        }

        private static async Task RequireRuntimeCurrentAsync(string executablePath, GraphvizRuntimeProfile runtime,
            CancellationToken cancellationToken)
        {
            GraphvizRuntimeSnapshot captured = await GraphvizRuntimeSnapshot.CaptureAsync(
                executablePath, runtime.PluginDirectory, cancellationToken);
            if (captured.FileSha256.Count != runtime.FileSha256.Count ||
                captured.FileSha256.Any(x => !runtime.FileSha256.TryGetValue(x.Key, out string? pin) ||
                    !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        Convert.FromHexString(pin), Convert.FromHexString(x.Value))) ||
                !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(captured.IdentitySha256), Convert.FromHexString(runtime.IdentitySha256)))
                throw new InvalidDataException("STALE: Graphviz runtime differs from trusted profile pins.");
        }
    }
}
