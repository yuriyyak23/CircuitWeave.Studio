using System.ComponentModel;
using System.Diagnostics;

namespace CircuitWeave.Studio.WaveformViewers;

/// <summary>
/// Native-only handoff; no shell, PATH search, environment expansion or metadata-supplied flags.
/// Startup observation is bounded; a running GUI is intentionally left open for the user.
/// </summary>
public sealed class NativeViewerProcessRunner : IViewerProcessRunner
{
    public async Task<ViewerProcessOutcome> RunAsync(
        ViewerProcessInvocation invocation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        if (!Path.IsPathFullyQualified(invocation.ExecutablePath) ||
            invocation.Arguments.Count != 1 ||
            !Path.IsPathFullyQualified(invocation.Arguments[0]) ||
            invocation.StartupObservation <= TimeSpan.Zero ||
            invocation.StartupObservation > TimeSpan.FromSeconds(5))
            throw new InvalidDataException("Invalid or unbounded process invocation.");

        cancellationToken.ThrowIfCancellationRequested();
        ProcessStartInfo start = new ProcessStartInfo
        {
            FileName = invocation.ExecutablePath,
            UseShellExecute = false,
            CreateNoWindow = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
            WorkingDirectory = Path.GetDirectoryName(invocation.ExecutablePath)!
        };
        start.ArgumentList.Add(invocation.Arguments[0]);

        using Process process = new Process { StartInfo = start };
        try
        {
            if (!process.Start())
                return new ViewerProcessOutcome(-1, "Process startup failed.");
        }
        catch (Win32Exception)
        {
            return new ViewerProcessOutcome(-1, "Native viewer could not start.");
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(invocation.StartupObservation);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return new ViewerProcessOutcome(process.ExitCode);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // GUI is still running. Do not terminate a user-authorized interactive viewer.
            return new ViewerProcessOutcome(null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            throw;
        }
    }
}
