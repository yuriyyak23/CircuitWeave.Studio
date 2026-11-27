namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Runs one pinned WSL guest command in a disposable resource cgroup and confirms host cleanup.</summary>
internal static class WslCgroupProcessRunner
{
    private const long MemoryLimitBytes = 4L * 1024 * 1024 * 1024;
    private const int MaximumCapturedCleanupBytes = 4096;
    public const string BoundaryDescription = "WSL cgroup v2 · RAM≤4096 MiB · swap=0 · PIDs≤64 · CPU≤2 cores";

    public static async Task<ToolProcessResult> RunAsync(IToolProcessRunner runner, string wslExe,
        string distribution, string runtimeRootWsl, string loaderWsl, string libraryWsl, string dashWsl,
        IReadOnlyList<string> guestArguments, string workingDirectory,
        IReadOnlyDictionary<string, string> environment, int maximumOutputBytes,
        TimeSpan wallBudget, CancellationToken token, long? memoryLimitBytes = null,
        string? shellLoaderWsl = null, string? shellLibraryWsl = null,
        Action<string>? cleanupOutputObserver = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        long memoryLimit = memoryLimitBytes ?? MemoryLimitBytes;
        if (memoryLimit is < 64L * 1024 * 1024 or > 16L * 1024 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(memoryLimitBytes));
        string groupName = "cw-studio-" + Guid.NewGuid().ToString("N");
        string groupPath = "/sys/fs/cgroup/" + groupName;
        string cgroupShellLoader = shellLoaderWsl ?? loaderWsl;
        string cgroupShellLibrary = shellLibraryWsl ?? libraryWsl;
        string guestCommand = string.Join(" ", guestArguments.Select(Quote));
        string setup = "set -eu\n" +
            "group=" + groupPath + "\n" +
            Quote(runtimeRootWsl + "/usr/bin/cw-cgroup-dir") + " mkdir \"$group\"\n" +
            "[ -w \"$group/cgroup.procs\" ] && [ -w \"$group/memory.max\" ] && " +
                "[ -w \"$group/memory.swap.max\" ] && [ -w \"$group/pids.max\" ] && " +
                "[ -w \"$group/cpu.max\" ] || exit 125\n" +
            "echo " + memoryLimit.ToString(System.Globalization.CultureInfo.InvariantCulture) + " > \"$group/memory.max\"\n" +
            "echo 0 > \"$group/memory.swap.max\"\n" +
            "echo 64 > \"$group/pids.max\"\n" +
            "echo '200000 100000' > \"$group/cpu.max\"\n" +
            "echo 1 > \"$group/memory.oom.group\"\n" +
            "echo $$ > \"$group/cgroup.procs\"\n" +
            Quote(runtimeRootWsl + "/usr/bin/cw-run-nobody") + " exec-openroad-loader " + guestCommand;
        List<string> launchArguments = ["-d", distribution, "--user", "root", "--exec",
            cgroupShellLoader, "--library-path", cgroupShellLibrary, dashWsl, "-c", setup];
        ToolLaunchSpec launch = new(wslExe, workingDirectory, launchArguments, environment,
            maximumOutputBytes, "", 0);
        Exception? runFailure = null;
        ToolProcessResult? result = null;
        try
        {
            using CancellationTokenSource timeout = new(wallBudget);
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
            try
            {
                result = await runner.RunAsync(launch, linked.Token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (timeout.IsCancellationRequested) throw new TimeoutException("WSL cgroup guest run exceeded its wall budget.");
            }
            catch (Exception ex)
            {
                runFailure = ex is OperationCanceledException && timeout.IsCancellationRequested &&
                    !token.IsCancellationRequested
                    ? new TimeoutException("WSL cgroup guest run exceeded its wall budget.", ex)
                    : ex;
            }
        }
        finally
        {
            await CleanupAsync(runner, wslExe, distribution, runtimeRootWsl, loaderWsl, libraryWsl,
                cgroupShellLoader, cgroupShellLibrary, dashWsl, groupPath, workingDirectory, environment,
                cleanupOutputObserver).ConfigureAwait(false);
        }
        if (runFailure is OperationCanceledException cancelled) throw cancelled;
        if (runFailure is TimeoutException timeoutFailure) throw timeoutFailure;
        if (runFailure is not null) throw new InvalidOperationException("WSL cgroup guest launch failed.", runFailure);
        return result ?? throw new InvalidOperationException("WSL cgroup guest returned no process result.");
    }

    private static async Task CleanupAsync(IToolProcessRunner runner, string wslExe,
        string distribution, string runtimeRootWsl, string loaderWsl, string libraryWsl,
        string shellLoaderWsl, string shellLibraryWsl, string dashWsl,
        string groupPath, string workingDirectory, IReadOnlyDictionary<string, string> environment,
        Action<string>? cleanupOutputObserver)
    {
        string command = "set -eu\n" +
            "group=" + groupPath + "\n" +
            "if [ -d \"$group\" ]; then\n" +
            "  while IFS=' ' read -r key value; do [ \"$key\" = oom_kill ] && printf 'cgroup-oom-kill=%s\\n' \"$value\"; done < \"$group/memory.events\"\n" +
            "  echo 1 > \"$group/cgroup.kill\"\n" +
            "  attempts=0\n" +
            "  while [ -s \"$group/cgroup.procs\" ] && [ \"$attempts\" -lt 500 ]; do attempts=$((attempts + 1)); /usr/bin/sleep 0.01; done\n" +
            "  [ ! -s \"$group/cgroup.procs\" ] || exit 125\n" +
            "  attempts=0\n" +
            "  while ! " + Quote(runtimeRootWsl + "/usr/bin/cw-cgroup-dir") + " rmdir \"$group\" 2>/dev/null; do\n" +
            "    attempts=$((attempts + 1))\n" +
            "    [ \"$attempts\" -lt 300 ] || { " + Quote(runtimeRootWsl + "/usr/bin/cw-cgroup-dir") + " rmdir \"$group\"; exit 125; }\n" +
            "    [ -d \"$group\" ] || break\n" +
            "    /usr/bin/sleep 0.01\n" +
            "  done\n" +
            "fi\n" +
            "[ ! -e \"$group\" ] || exit 125";
        ToolLaunchSpec launch = new(wslExe, workingDirectory,
            ["-d", distribution, "--user", "root", "--exec", shellLoaderWsl,
                "--library-path", shellLibraryWsl, dashWsl, "-c", command],
            environment, MaximumCapturedCleanupBytes, "", 0);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));
        ToolProcessResult result;
        try { result = await runner.RunAsync(launch, timeout.Token).ConfigureAwait(false); }
        catch (Exception ex)
        { throw new InvalidOperationException("WSL cgroup cleanup could not be confirmed.", ex); }
        if (result.OutputTruncated || result.ExitCode != 0 || result.StandardError.Length != 0)
        {
            string diagnostic = (System.Text.Encoding.UTF8.GetString(result.StandardError) + " " +
                System.Text.Encoding.UTF8.GetString(result.StandardOutput)).Trim();
            if (diagnostic.Length > 512) diagnostic = diagnostic[..512];
            throw new InvalidOperationException("WSL cgroup cleanup could not be confirmed (exit=" +
                result.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                ", truncated=" + result.OutputTruncated.ToString() + ", output=" + diagnostic + ").");
        }
        cleanupOutputObserver?.Invoke(result.StdoutText);
    }

    private static string Quote(string value)
    {
        if (value.IndexOfAny(['\0', '\n', '\r']) >= 0)
            throw new InvalidDataException("Invalid WSL cgroup command argument.");
        return "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }
}
