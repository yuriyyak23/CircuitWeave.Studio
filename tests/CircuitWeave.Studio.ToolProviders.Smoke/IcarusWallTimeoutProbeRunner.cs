using System.Diagnostics;
using CircuitWeave.Studio.ToolProviders;

internal sealed class IcarusWallTimeoutProbeRunner(string distribution, int wallLimitSeconds,
    bool captureCgroupCpuUsage = false, TimeSpan? guestProbeInterval = null) : IToolProcessRunner
{
    private readonly BoundedProcessRunner _inner = new();
    private readonly TimeSpan _guestProbeInterval = guestProbeInterval ?? TimeSpan.FromSeconds(1);
    private int _guestWslProcessId = -1;
    private long _guestWslProcessStartTicks;

    public int Calls { get; private set; }
    public int CleanupCalls { get; private set; }
    public bool ObservedGuestVvpProcess { get; private set; }
    public int GuestProbeCalls { get; private set; }
    public string LastGuestProbe { get; private set; } = "not started";
    public string CleanupOutput { get; private set; } = "";
    public long? CgroupCpuUsageMicroseconds { get; private set; }
    public long? CgroupCpuThrottledPeriods { get; private set; }
    public long? CgroupCpuThrottledMicroseconds { get; private set; }
    public string PrimaryOutput { get; private set; } = "";
    public string PrimaryError { get; private set; } = "";
    public int? PrimaryExitCode { get; private set; }

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Calls++;
        if (launch.Arguments.Any(argument => argument.Contains("memory.events", StringComparison.Ordinal)))
        {
            CleanupCalls++;
            ToolLaunchSpec cleanupLaunch = launch;
            if (captureCgroupCpuUsage)
            {
                string[] arguments = launch.Arguments.ToArray();
                string command = arguments[^1];
                const string oomRead = "  while IFS=' ' read -r key value; do [ \"$key\" = oom_kill ]";
                int insertion = command.IndexOf(oomRead, StringComparison.Ordinal);
                if (insertion < 0)
                    throw new InvalidOperationException("Could not instrument the pinned cgroup cleanup command for CPU evidence.");
                string cpuRead = "  while IFS=' ' read -r key value; do case \"$key\" in " +
                    "usage_usec) printf 'cgroup-cpu-usage-usec=%s\\n' \"$value\" ;; " +
                    "nr_throttled) printf 'cgroup-cpu-throttled-periods=%s\\n' \"$value\" ;; " +
                    "throttled_usec) printf 'cgroup-cpu-throttled-usec=%s\\n' \"$value\" ;; " +
                    "esac; done < \"$group/cpu.stat\"\n";
                arguments[^1] = command.Insert(insertion, cpuRead);
                cleanupLaunch = new ToolLaunchSpec(launch.ExecutablePath, launch.WorkingDirectory, arguments,
                    launch.Environment, launch.MaximumOutputBytesPerStream, launch.ExecutableSha256,
                    launch.MaximumInputBytes, standardInput: launch.StandardInput);
            }
            ToolProcessResult cleanup = await _inner.RunAsync(cleanupLaunch, cancellationToken).ConfigureAwait(false);
            CleanupOutput = cleanup.StdoutText;
            System.Text.RegularExpressions.Match cpuUsage = System.Text.RegularExpressions.Regex.Match(CleanupOutput,
                @"(?m)^cgroup-cpu-usage-usec=([0-9]+)$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (cpuUsage.Success && long.TryParse(cpuUsage.Groups[1].Value, out long microseconds))
                CgroupCpuUsageMicroseconds = microseconds;
            System.Text.RegularExpressions.Match throttledPeriods = System.Text.RegularExpressions.Regex.Match(
                CleanupOutput, @"(?m)^cgroup-cpu-throttled-periods=([0-9]+)$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (throttledPeriods.Success && long.TryParse(throttledPeriods.Groups[1].Value, out long periods))
                CgroupCpuThrottledPeriods = periods;
            System.Text.RegularExpressions.Match throttledTime = System.Text.RegularExpressions.Regex.Match(
                CleanupOutput, @"(?m)^cgroup-cpu-throttled-usec=([0-9]+)$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (throttledTime.Success && long.TryParse(throttledTime.Groups[1].Value, out long throttledUsec))
                CgroupCpuThrottledMicroseconds = throttledUsec;
            return cleanup;
        }

        HashSet<(int Id, long StartTicks)> before = SnapshotWslProcesses();
        using CancellationTokenSource monitorStop = new();
        Task monitor = MonitorGuestAsync(before, monitorStop.Token);
        try
        {
            ToolProcessResult result = await _inner.RunAsync(launch, cancellationToken).ConfigureAwait(false);
            PrimaryOutput = result.StdoutText;
            PrimaryError = result.StderrText;
            PrimaryExitCode = result.ExitCode;
            return result;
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
        if (_guestWslProcessId < 0) return false;
        try
        {
            using Process process = Process.GetProcessById(_guestWslProcessId);
            return process.ProcessName.Equals("wsl", StringComparison.OrdinalIgnoreCase) &&
                process.StartTime.ToUniversalTime().Ticks == _guestWslProcessStartTicks;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private async Task MonitorGuestAsync(HashSet<(int Id, long StartTicks)> before,
        CancellationToken monitorToken)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(wallLimitSeconds + 30);
        while (!monitorToken.IsCancellationRequested && DateTime.UtcNow < deadline)
        {
            if (await IsGuestVvpRunningAsync(monitorToken).ConfigureAwait(false))
            {
                ObservedGuestVvpProcess = true;
                foreach ((int id, long startTicks) in SnapshotWslProcesses())
                {
                    if (!before.Contains((id, startTicks)))
                    {
                        _guestWslProcessId = id;
                        _guestWslProcessStartTicks = startTicks;
                        break;
                    }
                }
                return;
            }
            // WSL startup is comparatively expensive. Polling every 100 ms created
            // hundreds of competing distro launches during the production probe.
            await Task.Delay(_guestProbeInterval, monitorToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> IsGuestVvpRunningAsync(CancellationToken monitorToken)
    {
        GuestProbeCalls++;
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("SystemRoot is unavailable.");
        ToolLaunchSpec launch = new(Path.Combine(systemRoot, "System32", "wsl.exe"), Path.GetTempPath(),
            ["-d", distribution, "--user", "root", "--exec", "/usr/bin/pgrep", "-f", "--",
                "^/runtime/openroad/lib64/ld-linux-x86-64.so.2 .* /runtime/icarus/usr/bin/vvp /output/sample.vvp$"],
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
