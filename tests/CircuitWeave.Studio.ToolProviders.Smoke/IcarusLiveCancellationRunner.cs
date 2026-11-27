using System.Diagnostics;
using CircuitWeave.Studio.ToolProviders;

internal sealed class IcarusLiveCancellationRunner(
    CancellationTokenSource cancellation, TimeSpan postStartDelay) : IToolProcessRunner
{
    private readonly BoundedProcessRunner _inner = new();
    private int _cancelledWslProcessId = -1;
    private long _cancelledWslProcessStartTicks;

    public int Calls { get; private set; }
    public int CleanupCalls { get; private set; }
    public bool ObservedWslProcess => _cancelledWslProcessId >= 0;
    public bool CancellationIssued { get; private set; }

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Calls++;
        if (Calls > 1)
        {
            CleanupCalls++;
            return await _inner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        }

        HashSet<(int Id, long StartTicks)> before = SnapshotWslProcesses();
        using CancellationTokenSource monitorStop = new();
        Task monitor = MonitorAndCancelAsync(before, monitorStop.Token);
        try
        {
            return await _inner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            monitorStop.Cancel();
            try { await monitor.ConfigureAwait(false); }
            catch (OperationCanceledException) when (monitorStop.IsCancellationRequested) { }
        }
    }

    public bool WslProcessStillPresent()
    {
        int expectedId = _cancelledWslProcessId;
        if (expectedId < 0) return false;
        try
        {
            using Process process = Process.GetProcessById(expectedId);
            return process.ProcessName.Equals("wsl", StringComparison.OrdinalIgnoreCase) &&
                process.StartTime.ToUniversalTime().Ticks == _cancelledWslProcessStartTicks;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private async Task MonitorAndCancelAsync(HashSet<(int Id, long StartTicks)> before,
        CancellationToken monitorToken)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(20);
        while (!monitorToken.IsCancellationRequested && DateTime.UtcNow < deadline)
        {
            foreach ((int id, long startTicks) in SnapshotWslProcesses())
            {
                if (before.Contains((id, startTicks))) continue;
                _cancelledWslProcessId = id;
                _cancelledWslProcessStartTicks = startTicks;
                await Task.Delay(postStartDelay, monitorToken).ConfigureAwait(false);
                if (monitorToken.IsCancellationRequested) return;
                CancellationIssued = true;
                cancellation.Cancel();
                return;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(20), monitorToken).ConfigureAwait(false);
        }
        if (!monitorToken.IsCancellationRequested)
        {
            CancellationIssued = true;
            cancellation.Cancel();
        }
    }

    private static HashSet<(int Id, long StartTicks)> SnapshotWslProcesses()
    {
        HashSet<(int Id, long StartTicks)> processes = [];
        foreach (Process process in Process.GetProcessesByName("wsl"))
        {
            using (process)
            {
                try { processes.Add((process.Id, process.StartTime.ToUniversalTime().Ticks)); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        return processes;
    }
}
