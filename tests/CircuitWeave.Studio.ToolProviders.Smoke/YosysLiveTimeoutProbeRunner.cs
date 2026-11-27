using System.Diagnostics;
using CircuitWeave.Studio.ToolProviders;

internal sealed class YosysLiveTimeoutProbeRunner(string distribution) : IToolProcessRunner
{
    private readonly BoundedProcessRunner _inner = new();
    private readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(500);
    private int _guestWslProcessId = -1;
    private long _guestWslProcessStartTicks;

    public bool ObservedPinnedYosys { get; private set; }
    public int CleanupCalls { get; private set; }
    public string CleanupOutput { get; private set; } = "";
    public List<int> CleanupExitCodes { get; } = [];
    public List<string> CleanupErrors { get; } = [];
    public string LastGuestProbe { get; private set; } = "not started";
    public string? AnalysisWorkingDirectory { get; private set; }

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        if (launch.Arguments.Any(argument => argument.Contains("memory.events", StringComparison.Ordinal)))
        {
            CleanupCalls++;
            ToolProcessResult cleanup = await _inner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
            CleanupOutput = cleanup.StdoutText;
            CleanupExitCodes.Add(cleanup.ExitCode);
            CleanupErrors.Add(cleanup.StderrText);
            return cleanup;
        }

        bool isAnalysis = launch.Arguments.Any(argument => argument.Contains(
            "/runtime/usr/bin/yosys -Q -T -q -p", StringComparison.Ordinal));
        if (!isAnalysis) return await _inner.RunAsync(launch, cancellationToken).ConfigureAwait(false);

        HashSet<(int Id, long StartTicks)> before = SnapshotWslProcesses();
        AnalysisWorkingDirectory = launch.WorkingDirectory;
        using CancellationTokenSource monitorStop = new();
        Task monitor = MonitorGuestAsync(before, monitorStop.Token);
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

    public bool ObservedWslProcessExited()
    {
        if (_guestWslProcessId < 0) return false;
        try
        {
            using Process process = Process.GetProcessById(_guestWslProcessId);
            return !process.ProcessName.Equals("wsl", StringComparison.OrdinalIgnoreCase) ||
                process.StartTime.ToUniversalTime().Ticks != _guestWslProcessStartTicks;
        }
        catch (ArgumentException) { return true; }
        catch (InvalidOperationException) { return true; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }

    private async Task MonitorGuestAsync(HashSet<(int Id, long StartTicks)> before,
        CancellationToken monitorToken)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (!monitorToken.IsCancellationRequested && DateTime.UtcNow < deadline)
        {
            if (await IsPinnedYosysRunningAsync(monitorToken).ConfigureAwait(false))
            {
                ObservedPinnedYosys = true;
                foreach ((int id, long startTicks) in SnapshotWslProcesses().Except(before))
                {
                    _guestWslProcessId = id;
                    _guestWslProcessStartTicks = startTicks;
                    break;
                }
                return;
            }
            await Task.Delay(_pollInterval, monitorToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> IsPinnedYosysRunningAsync(CancellationToken monitorToken)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("SystemRoot is unavailable.");
        ToolLaunchSpec launch = new(Path.Combine(systemRoot, "System32", "wsl.exe"), Path.GetTempPath(),
            ["-d", distribution, "--user", "root", "--exec", "/usr/bin/pgrep", "-f", "--",
                "^/lib64/ld-linux-x86-64.so.2 --library-path /runtime/usr/lib/x86_64-linux-gnu /runtime/usr/bin/yosys -Q -T -q -p"],
            new Dictionary<string, string>
            {
                ["SystemRoot"] = systemRoot,
                ["WINDIR"] = systemRoot,
                ["PATH"] = Path.Combine(systemRoot, "System32")
            }, 4096, "", 0);
        using CancellationTokenSource probeTimeout = new(TimeSpan.FromSeconds(2));
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            monitorToken, probeTimeout.Token);
        try
        {
            ToolProcessResult result = await _inner.RunAsync(launch, linked.Token).ConfigureAwait(false);
            bool observed = result.ExitCode == 0 && !result.OutputTruncated && result.StdoutText
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Any(line => int.TryParse(line.Trim(), out int pid) && pid > 0);
            LastGuestProbe = "exit=" + result.ExitCode + "; stdout=" + result.StdoutText.Trim() +
                "; stderr=" + result.StderrText.Trim() + "; truncated=" + result.OutputTruncated;
            return observed;
        }
        catch (OperationCanceledException) when (probeTimeout.IsCancellationRequested && !monitorToken.IsCancellationRequested)
        {
            LastGuestProbe = "probe timed out after 2 s";
            return false;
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
