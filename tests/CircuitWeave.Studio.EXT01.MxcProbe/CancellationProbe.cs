using System.Diagnostics;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;

internal static class CancellationProbe
{
    private static TaskCompletionSource<bool> started = NewSignal();

    public static async Task RunAsync(ApprovedToolBridge bridge, StudioToolRequest request, ResearchRunner runner)
    {
        started = NewSignal();
        using var cancellation = new CancellationTokenSource();
        bridge.ApprovalGate.ApproveOnce(request, "definition", "studio.tools.language");
        Task<ToolExecutionReceipt> pending = bridge.Executor.RunDuplexAsync(request, WaitForCancellation, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        uint pid = runner.LastProcessId;
        Process? payload = null;
        if (runner.UsesLauncher)
        {
            uint payloadId = await runner.PayloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            payload = Process.GetProcessById(checked((int)payloadId));
            if (!string.Equals(payload.ProcessName, "payload", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected payload process identity.");
            _ = payload.Handle; // Retain a handle to this process, not a later PID reuse.
        }
        cancellation.Cancel();
        ToolExecutionReceipt result = await pending.WaitAsync(TimeSpan.FromSeconds(10));
        if (result.Status != ToolRunStatus.Cancelled || pid == 0 || IsRunning(pid) || (payload is not null && !payload.HasExited))
            throw new InvalidDataException("Cancellation did not stop the observed MXC root process.");
        payload?.Dispose();
        Console.WriteLine(runner.UsesLauncher ? "PASS cancellation stopped launcher and observed payload" :
            "PASS cancellation stopped observed MXC root process");
    }

    private static Task WaitForCancellation(Stream output, Stream input, CancellationToken cancellationToken)
    {
        started.TrySetResult(true);
        return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private static TaskCompletionSource<bool> NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static bool IsRunning(uint id)
    {
        try { using var process = Process.GetProcessById(checked((int)id)); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }
}
