namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Runs one pinned WSL guest command in a disposable resource cgroup and confirms host cleanup.</summary>
internal static class WslCgroupProcessRunner
{
    private const long MemoryLimitBytes = 4L * 1024 * 1024 * 1024;
    private const int MaximumCapturedCleanupBytes = 4096;
    public const int MaximumReadOnlyBindDataSources = 256;
    public const string BoundaryDescription = "WSL cgroup v2 · RAM≤4096 MiB · swap=0 · PIDs≤64 · CPU≤2 cores";

    public static async Task<ToolProcessResult> RunAsync(IToolProcessRunner runner, string wslExe,
        string distribution, string runtimeRootWsl, string loaderWsl, string libraryWsl, string dashWsl,
        IReadOnlyList<string> guestArguments, string workingDirectory,
        IReadOnlyDictionary<string, string> environment, int maximumOutputBytes,
        TimeSpan wallBudget, CancellationToken token, long? memoryLimitBytes = null,
        string? shellLoaderWsl = null, string? shellLibraryWsl = null,
        Action<string>? cleanupOutputObserver = null,
        IReadOnlyList<(string Path, string Sha256)>? readOnlyBindDataSources = null,
        string? unprivilegedLauncherWsl = null,
        IReadOnlyList<string>? runtimeExecutablePaths = null,
        string? shellDashWsl = null,
        IReadOnlyList<string>? writableOutputDirectoriesWsl = null, byte[]? deliveryKey = null, string? publicationClaimChallenge = null, Func<Guid, bool>? authorizePublicationClaim = null)
        => await RunCoreAsync(runner, wslExe, distribution, runtimeRootWsl, loaderWsl, libraryWsl,
            dashWsl, guestArguments, workingDirectory, environment, maximumOutputBytes, wallBudget,
            token, memoryLimitBytes, shellLoaderWsl, shellLibraryWsl, cleanupOutputObserver,
            readOnlyBindDataSources, unprivilegedLauncherWsl, rootRoute: false,
            normalRuntimeExecutablePaths: runtimeExecutablePaths, shellDashWsl: shellDashWsl,
            writableOutputDirectoriesWsl: writableOutputDirectoriesWsl, deliveryKey: deliveryKey,
            publicationClaimChallenge: publicationClaimChallenge,
            authorizePublicationClaim: authorizePublicationClaim).ConfigureAwait(false);

    /// <summary>
    /// Runs only Core's pinned generator-route entrypoint as root. The route itself requires root to
    /// read the root-owned signing key and private staging/budget directories. All resource limits,
    /// timeout, cancellation and post-run cgroup cleanup are shared with the ordinary guest path.
    /// </summary>
    public static Task<ToolProcessResult> RunRootGeneratorRouteAsync(IToolProcessRunner runner,
        string wslExe, string distribution, string runtimeRootWsl, string loaderWsl,
        string libraryWsl, string dashWsl, string pinnedPythonWsl, string driverRootWsl,
        string coordinatorWsl, IReadOnlyList<string> routeArguments, string workingDirectory,
        IReadOnlyList<string> executableRuntimePaths,
        IReadOnlyDictionary<string, string> environment, int maximumOutputBytes,
        TimeSpan wallBudget, CancellationToken token, long? memoryLimitBytes = null,
        string? shellLoaderWsl = null, string? shellLibraryWsl = null)
    {
        static bool IsCanonicalGuestPath(string value) => value.Length is > 1 and <= 4096 &&
            value[0] == '/' && !value.Any(char.IsControl) &&
            value.Split('/').Skip(1).All(part => part.Length > 0 && part is not ("." or ".."));
        static bool IsWithinGuestRoot(string path, string root) =>
            path.StartsWith(root.TrimEnd('/') + "/", StringComparison.Ordinal);
        if (!IsCanonicalGuestPath(runtimeRootWsl) || !IsCanonicalGuestPath(pinnedPythonWsl) ||
            !IsCanonicalGuestPath(driverRootWsl) ||
            !IsCanonicalGuestPath(coordinatorWsl) ||
            !IsWithinGuestRoot(pinnedPythonWsl, runtimeRootWsl) ||
            !IsWithinGuestRoot(driverRootWsl, runtimeRootWsl) ||
            !IsWithinGuestRoot(coordinatorWsl, driverRootWsl) ||
            !coordinatorWsl.EndsWith("/tools/linux/run-csharp-hls-generator-route.py", StringComparison.Ordinal))
            throw new InvalidDataException("Root WSL execution is restricted to the pinned Core generator-route coordinator.");
        ArgumentNullException.ThrowIfNull(routeArguments);
        ArgumentNullException.ThrowIfNull(executableRuntimePaths);
        if (executableRuntimePaths.Count is < 1 or > CSharpHlsGeneratorRouteRuntimeSnapshot.MaximumFileCount ||
            executableRuntimePaths.Any(path => path.Length is < 1 or > 1024 || path.StartsWith('/') ||
                path.Contains('\\') || path.Any(char.IsControl) ||
                path.Split('/').Any(part => part.Length == 0 || part is "." or "..")) ||
            executableRuntimePaths.Distinct(StringComparer.Ordinal).Count() != executableRuntimePaths.Count ||
            !executableRuntimePaths.Contains("usr/bin/python3", StringComparer.Ordinal) ||
            !executableRuntimePaths.Contains("capture/dotnet/dotnet", StringComparer.Ordinal) ||
            !executableRuntimePaths.Contains("usr/bin/bwrap", StringComparer.Ordinal))
            throw new InvalidDataException("Root route executable mode plan is incomplete or malformed.");
        byte[] executableModePlan = System.Text.Encoding.UTF8.GetBytes(
            string.Join('\n', executableRuntimePaths.Order(StringComparer.Ordinal)) + "\n");
        if (executableModePlan.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("Root route executable mode plan exceeds its bound.");
        string runtimeRoot = runtimeRootWsl.TrimEnd('/');
        string pythonLibrary = System.Text.Json.JsonSerializer.Serialize(runtimeRoot + "/usr/lib/python3.14");
        string pythonExtensions = System.Text.Json.JsonSerializer.Serialize(runtimeRoot + "/usr/lib/python3.14/lib-dynload");
        string pythonBootstrap = "import sys;sys.path[:]=[" + pythonLibrary + "," + pythonExtensions +"];" +
            "sys.argv=sys.argv[1:];import runpy;runpy.run_path(sys.argv[0],run_name='__main__')";
        string[] guestArguments = [pinnedPythonWsl, "-B", "-I", "-S", "-c", pythonBootstrap, coordinatorWsl, .. routeArguments];
        const string hostLoader = "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2";
        const string hostLibrary = "/usr/lib/x86_64-linux-gnu";
        const string hostDash = "/usr/bin/dash";
        return RunCoreAsync(runner, wslExe, distribution, runtimeRootWsl, hostLoader, hostLibrary,
            hostDash, guestArguments, workingDirectory, environment, maximumOutputBytes, wallBudget,
            token, memoryLimitBytes, hostLoader, hostLibrary, cleanupOutputObserver: null,
            readOnlyBindDataSources: null, unprivilegedLauncherWsl: null, rootRoute: true,
            rootRuntimeModePlan: executableModePlan, shellDashWsl: hostDash);
    }

    private static async Task<ToolProcessResult> RunCoreAsync(IToolProcessRunner runner, string wslExe,
        string distribution, string runtimeRootWsl, string loaderWsl, string libraryWsl, string dashWsl,
        IReadOnlyList<string> guestArguments, string workingDirectory,
        IReadOnlyDictionary<string, string> environment, int maximumOutputBytes,
        TimeSpan wallBudget, CancellationToken token, long? memoryLimitBytes,
        string? shellLoaderWsl, string? shellLibraryWsl, Action<string>? cleanupOutputObserver,
        IReadOnlyList<(string Path, string Sha256)>? readOnlyBindDataSources,
        string? unprivilegedLauncherWsl, bool rootRoute, byte[]? rootRuntimeModePlan = null,
        IReadOnlyList<string>? normalRuntimeExecutablePaths = null, string? shellDashWsl = null,
        IReadOnlyList<string>? writableOutputDirectoriesWsl = null, byte[]? deliveryKey = null, string? publicationClaimChallenge = null, Func<Guid, bool>? authorizePublicationClaim = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        token.ThrowIfCancellationRequested();
        if (wallBudget <= TimeSpan.Zero || wallBudget.TotalMilliseconds > uint.MaxValue - 1)
            throw new ArgumentOutOfRangeException(nameof(wallBudget));
        long memoryLimit = memoryLimitBytes ?? MemoryLimitBytes;
        if (memoryLimit is < 64L * 1024 * 1024 or > 16L * 1024 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(memoryLimitBytes));
        string groupName = "cw-studio-" + Guid.NewGuid().ToString("N");
        string groupPath = "/sys/fs/cgroup/" + groupName;
        string cgroupShellLoader = shellLoaderWsl ?? loaderWsl;
        string cgroupShellLibrary = shellLibraryWsl ?? libraryWsl;
        string guestCommand = string.Join(" ", guestArguments.Select(Quote));
        byte[]? bindDataSourcesInput = null;
        if ((publicationClaimChallenge is null) != (authorizePublicationClaim is null))
            throw new InvalidDataException("A live claim requires an approval check.");
        if (publicationClaimChallenge is not null &&
            (deliveryKey is null || publicationClaimChallenge.Length != 64 || !publicationClaimChallenge.All(char.IsAsciiHexDigitLower)))
            throw new InvalidDataException("A live claim requires a pinned delivery challenge and key.");
        if (deliveryKey is not null && (deliveryKey.Length != 32 || rootRoute ||
            readOnlyBindDataSources is not { Count: > 0 } || string.IsNullOrEmpty(unprivilegedLauncherWsl)))
            throw new InvalidDataException("Core delivery requires the pinned bind-data launcher.");
        if (readOnlyBindDataSources is { Count: > 0 })
        {
            if (readOnlyBindDataSources.Count > MaximumReadOnlyBindDataSources)
                throw new InvalidDataException("WSL read-only bind-data descriptor count exceeds its " +
                    MaximumReadOnlyBindDataSources.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-file limit.");
            System.Text.StringBuilder descriptors = new();
            for (int index = 0; index < readOnlyBindDataSources.Count; index++)
            {
                (string path, string sha) = readOnlyBindDataSources[index];
                if (path.Length is < 2 or > 4096 || path[0] != '/' || path.Any(char.IsControl) ||
                    path.Split('/').Any(part => part is "." or "..") ||
                    sha.Length != 64 || !sha.All(Uri.IsHexDigit))
                    throw new InvalidDataException("WSL read-only bind-data source must be a canonical absolute path.");
                descriptors.Append(path).Append(' ').Append(sha).Append('\n');
            }
            bindDataSourcesInput = System.Text.Encoding.ASCII.GetBytes(descriptors.ToString());
        }
        if (rootRoute && readOnlyBindDataSources is { Count: > 0 })
            throw new InvalidDataException("Root generator-route execution cannot use the unprivileged bind-data launcher.");
        if (rootRoute != (rootRuntimeModePlan is not null))
            throw new InvalidDataException("Root generator route requires its exact runtime executable mode plan.");
        if (rootRoute && normalRuntimeExecutablePaths is not null)
            throw new InvalidDataException("Root generator route cannot accept a second runtime mode plan.");
        if (normalRuntimeExecutablePaths is { Count: > 0 } executablePaths &&
            (executablePaths.Count > CSharpHlsGeneratorRouteRuntimeSnapshot.MaximumFileCount ||
             executablePaths.Distinct(StringComparer.Ordinal).Count() != executablePaths.Count ||
             executablePaths.Any(path => path.Length is < 1 or > 1024 || path.StartsWith('/') ||
                 path.Contains('\\') || path.Any(char.IsControl) ||
                 path.Split('/').Any(part => part.Length == 0 || part is "." or ".."))))
            throw new InvalidDataException("WSL staged runtime executable mode plan is malformed.");
        if (writableOutputDirectoriesWsl is { Count: > 0 } writableDirectories &&
            (rootRoute || writableDirectories.Count > 8 ||
             writableDirectories.Distinct(StringComparer.Ordinal).Count() != writableDirectories.Count ||
             writableDirectories.Any(path => path.Length is < 2 or > 4096 || path[0] != '/' ||
                 path.Any(char.IsControl) || path.Split('/').Any(part => part is "." or ".."))))
            throw new InvalidDataException("WSL writable output directory plan is malformed or unsupported for a root route.");
        string guestExecutionCommand = rootRoute ? guestCommand : readOnlyBindDataSources is { Count: > 0 }
            ? unprivilegedLauncherWsl is { Length: > 0 }
                ? Quote(unprivilegedLauncherWsl) + " exec-openroad-loader-bind-data " +
                    (publicationClaimChallenge is not null ? "--bind-data-stdin-delivery-v2 " :
                        deliveryKey is null ? "--bind-data-stdin " : "--bind-data-stdin-delivery-v1 ") +
                    readOnlyBindDataSources.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    " -- " + guestCommand
                : throw new InvalidDataException("A pinned WSL launcher is required for bubblewrap bind-data files.")
            : Quote(runtimeRootWsl + "/usr/bin/cw-run-nobody") + " exec-openroad-loader " + guestCommand;
        string setup = "set -eu\numask 077\n" +
            (rootRoute ? "export PATH=" + Quote(runtimeRootWsl.TrimEnd('/') + "/usr/bin") + "\n" +
                "export PYTHONHOME=" + Quote(runtimeRootWsl.TrimEnd('/') + "/usr") + "\n" : "") +
            (rootRoute ?
                "runtime=" + Quote(runtimeRootWsl) + "\n" +
                "/usr/bin/chmod -R go-w \"$runtime\" || { echo runtime-protection-failed >&2; exit 125; }\n" +
                "while IFS= read -r relative; do\n" +
                "  case \"$relative\" in ''|/*|*\\\\*|*..*) echo runtime-mode-path-invalid >&2; exit 125;; esac\n" +
                "  [ -f \"$runtime/$relative\" ] || { echo runtime-mode-path-missing:$relative >&2; exit 125; }\n" +
                "  /usr/bin/chmod 755 \"$runtime/$relative\" || { echo runtime-mode-chmod-failed:$relative >&2; exit 125; }\n" +
                "done\n" : normalRuntimeExecutablePaths is { Count: > 0 } normalPaths
                    ? "runtime=" + Quote(runtimeRootWsl) + "\n" +
                      "/usr/bin/chmod -R go-w \"$runtime\" || { echo runtime-protection-failed >&2; exit 125; }\n" +
                      "for relative in " + string.Join(' ', normalPaths.Select(Quote)) + "; do\n" +
                      "  [ -f \"$runtime/$relative\" ] || { echo runtime-mode-path-missing:$relative >&2; exit 125; }\n" +
                      "  /usr/bin/chmod 755 \"$runtime/$relative\" || { echo runtime-mode-chmod-failed:$relative >&2; exit 125; }\n" +
                      "done\n" : "") +
            (writableOutputDirectoriesWsl is { Count: > 0 } outputDirectories
                ? string.Concat(outputDirectories.Select((path, index) =>
                    "[ -d " + Quote(path) + " ] && [ ! -L " + Quote(path) + " ] || { echo output-directory-invalid:" +
                    index.ToString(System.Globalization.CultureInfo.InvariantCulture) + " >&2; exit 125; }\n" +
                    "/usr/bin/chmod 777 -- " + Quote(path) + " || { echo output-directory-mode-failed:" +
                    index.ToString(System.Globalization.CultureInfo.InvariantCulture) + " >&2; exit 125; }\n"))
                : "") +
            "group=" + groupPath + "\n" +
            Quote(runtimeRootWsl + "/usr/bin/cw-cgroup-dir") + " mkdir \"$group\" || { echo cgroup-create-failed >&2; exit 125; }\n" +
            "[ -w \"$group/cgroup.procs\" ] && [ -w \"$group/memory.max\" ] && " +
                "[ -w \"$group/memory.swap.max\" ] && [ -w \"$group/pids.max\" ] && " +
                "[ -w \"$group/cpu.max\" ] || { echo cgroup-controller-unavailable >&2; exit 125; }\n" +
            "echo " + memoryLimit.ToString(System.Globalization.CultureInfo.InvariantCulture) + " > \"$group/memory.max\"\n" +
            "echo 0 > \"$group/memory.swap.max\"\n" +
            "echo 64 > \"$group/pids.max\"\n" +
            "echo '200000 100000' > \"$group/cpu.max\"\n" +
            "echo 1 > \"$group/memory.oom.group\"\n" +
                "echo $$ > \"$group/cgroup.procs\"\n" + guestExecutionCommand;
        string outerDash = shellDashWsl ?? dashWsl;
        List<string> launchArguments = ["-d", distribution, "--user", "root", "--exec",
            cgroupShellLoader, "--library-path", cgroupShellLibrary, outerDash, "-c", setup];
        token.ThrowIfCancellationRequested();
        if (deliveryKey is not null) bindDataSourcesInput = [.. bindDataSourcesInput!, .. deliveryKey];
        ToolLaunchSpec launch;
        try
        {
            launch = new(wslExe, workingDirectory, launchArguments, environment,
                maximumOutputBytes, "", (rootRuntimeModePlan ?? bindDataSourcesInput)?.Length ?? 0,
                standardInput: rootRuntimeModePlan ?? bindDataSourcesInput)
            {
                PublicationClaimChallenge = publicationClaimChallenge,
                AuthorizePublicationClaim = authorizePublicationClaim
            };
        }
        finally
        {
            if (deliveryKey is not null) Array.Clear(bindDataSourcesInput!);
        }
        Exception? runFailure = null;
        ToolProcessResult? result = null;
        try
        {
            using CancellationTokenSource timeout = new(wallBudget);
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
            try
            {
                result = await runner.RunAsync(launch, linked.Token).ConfigureAwait(false);
                if (result.StartedAndRunning)
                    throw new WslCleanupUnconfirmedException("The WSL launcher returned without confirming exit.");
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
            if (deliveryKey is not null) launch.ClearStandardInput();
            await CleanupAsync(runner, wslExe, distribution, runtimeRootWsl, loaderWsl, libraryWsl,
                cgroupShellLoader, cgroupShellLibrary, outerDash, groupPath, workingDirectory, environment,
                cleanupOutputObserver).ConfigureAwait(false);
        }
        // Guest cgroup cleanup cannot confirm shutdown of the Windows launcher or its pipes.
        if (runFailure is ToolCleanupUnconfirmedException or WslCleanupUnconfirmedException)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(runFailure).Throw();
        if (runFailure is OperationCanceledException cancelled) throw cancelled;
        if (runFailure is TimeoutException timeoutFailure) throw timeoutFailure;
        if (runFailure is not null) throw new InvalidOperationException("WSL cgroup guest launch failed.", runFailure);
        // Cleanup is intentionally independent of user cancellation. Delivery
        // still belongs to the original token after that asynchronous interval.
        token.ThrowIfCancellationRequested();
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
        { throw new WslCleanupUnconfirmedException("WSL cgroup cleanup could not be confirmed.", ex); }
        if (timeout.IsCancellationRequested)
            throw new WslCleanupUnconfirmedException("WSL cgroup cleanup could not be confirmed before its wall limit.");
        if (result.StartedAndRunning)
            throw new WslCleanupUnconfirmedException("The WSL cleanup launcher is still running.");
        if (result.OutputTruncated || result.ExitCode != 0 || result.StandardError.Length != 0)
        {
            string diagnostic = (DecodeDiagnostic(result.StandardError) + " " +
                DecodeDiagnostic(result.StandardOutput)).Trim();
            if (diagnostic.Length > 512) diagnostic = diagnostic[..512];
            throw new WslCleanupUnconfirmedException("WSL cgroup cleanup could not be confirmed (exit=" +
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

    private static string DecodeDiagnostic(byte[] bytes)
    {
        if (bytes.Length >= 2 && (bytes.Length & 1) == 0)
        {
            int nulBytes = 0;
            for (int index = 1; index < bytes.Length; index += 2)
                if (bytes[index] == 0) nulBytes++;
            if (nulBytes >= bytes.Length / 8)
                return System.Text.Encoding.Unicode.GetString(bytes).TrimEnd('\0');
        }
        return System.Text.Encoding.UTF8.GetString(bytes);
    }
}
