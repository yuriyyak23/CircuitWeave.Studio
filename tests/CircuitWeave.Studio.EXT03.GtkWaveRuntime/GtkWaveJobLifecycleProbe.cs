using CircuitWeave.Studio.ToolProviders.External;
using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class GtkWaveJobLifecycleProbe
{
    public static async Task RunHelperAsync(string[] args)
    {
        if (args[0] == "--cw-job-test-root")
        {
            ProcessStartInfo start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            start.ArgumentList.Add("--cw-job-test-child");
            start.ArgumentList.Add(args[1]);
            start.ArgumentList.Add(args[2]);
            using Process child = Process.Start(start) ?? throw new IOException("Synthetic child did not start.");
            Console.WriteLine("root-exit");
            Console.Out.Flush();
            return;
        }
        if (args[0] == "--cw-job-test-child")
        {
            using FileStream held = new FileStream(args[1], FileMode.Open, FileAccess.Read, FileShare.None);
            await File.WriteAllTextAsync(args[1] + ".ready", "ready");
            Console.WriteLine("child-held-file");
            Console.Out.Flush();
            await Task.Delay(int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        if (args[0] == "--cw-job-test-child-idle")
        {
            await Task.Delay(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        if (args[0] == "--cw-job-test-noisy-root")
        {
            string staged = args[1];
            int delayMs = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
            int outputBytes = int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
            ProcessStartInfo start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            start.ArgumentList.Add("--cw-job-test-child");
            start.ArgumentList.Add(staged);
            start.ArgumentList.Add(delayMs.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using Process child = Process.Start(start) ?? throw new IOException("Noisy fixture child did not start.");
            string ready = staged + ".ready";
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (!File.Exists(ready) && DateTime.UtcNow < deadline) await Task.Delay(20);
            if (!File.Exists(ready)) throw new IOException("Noisy fixture child did not acquire the staged-file handle.");
            Console.Write(new string('N', outputBytes));
            Console.Out.Flush();
            return;
        }
        if (args[0] == "--cw-job-test-fanout-root")
        {
            string marker = args[1];
            int requested = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
            int delayMs = int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
            int started = 0;
            for (int i = 0; i < requested; i++)
            {
                try
                {
                    ProcessStartInfo start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
                    start.ArgumentList.Add("--cw-job-test-child-idle");
                    start.ArgumentList.Add(delayMs.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    using Process child = Process.Start(start) ?? throw new IOException("Synthetic fanout child did not start.");
                    started++;
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    await File.WriteAllTextAsync(marker, "refused:" + started.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Console.WriteLine("overflow-refused");
                    return;
                }
            }
            await File.WriteAllTextAsync(marker, "accepted:" + started.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        throw new ArgumentException("Unknown synthetic GTKWave job helper mode.");
    }

    public static async Task RunAsync()
    {
        string parent = Path.Combine(Path.GetTempPath(), "cw-gtkwave-job-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent);
        string homePath = Path.Combine(parent, "owned-home");
        string foreignPath = Path.Combine(parent, "cw-gtkwave-home-foreign-unmarked");
        Directory.CreateDirectory(homePath);
        Directory.CreateDirectory(foreignPath);
        string staged = Path.Combine(homePath, "waveform.vcd");
        await File.WriteAllTextAsync(staged, "fixture");
        await File.WriteAllTextAsync(Path.Combine(homePath, "nested-cache.txt"), "cache");
        await File.WriteAllTextAsync(Path.Combine(foreignPath, "keep.txt"), "foreign");
        string processPath = Environment.ProcessPath ?? throw new InvalidOperationException("Test apphost path unavailable.");
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") ?? throw new InvalidOperationException("SystemRoot unavailable."),
            ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? string.Empty
        };
        var dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(dotnetRoot)) environment["DOTNET_ROOT"] = dotnetRoot;
        WindowsGtkWaveJobProcess? process = null;
        try
        {
            process = StartChildJob(processPath, staged, 1800, homePath, environment);
            await WaitForRootExitAsync(process, TimeSpan.FromSeconds(5));
            if (await process.IsQuiescentAsync()) throw new Exception("Child escaped or was not assigned to the private job.");
            DateTime readyDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (!File.Exists(staged + ".ready") && DateTime.UtcNow < readyDeadline) await Task.Delay(20);
            if (!File.Exists(staged + ".ready")) throw new Exception("Synthetic child did not report opening its staged-file handle.");
            try
            {
                using FileStream _ = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.None);
                throw new Exception("Synthetic child did not retain its staged-file handle.");
            }
            catch (IOException) { }

            Task copy = process.StandardOutput.CopyToAsync(Stream.Null);
            if (await Task.WhenAny(copy, Task.Delay(200)) == copy)
                throw new Exception("Child-held stdout pipe closed before child exit.");
            await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(7));
            await copy.WaitAsync(TimeSpan.FromSeconds(2));
            process.CloseOutputPipes();
            process.Dispose();
            process = null;
            if (!GtkWaveInvocationCleanup.Delete(new DirectoryInfo(homePath), staged))
                throw new Exception("Exact invocation-owned home cleanup failed.");
            if (Directory.Exists(homePath) || File.Exists(staged)) throw new Exception("Invocation home survived quiescent cleanup.");
            if (!File.Exists(Path.Combine(foreignPath, "keep.txt"))) throw new Exception("Foreign/unmarked temp directory was removed.");
            Console.WriteLine("PASS root-exits-with-child, child-held pipe/file handles, exact-home cleanup, foreign directory preserved");

            await RequireReparseRefusalAsync(parent);
            await RequireCleanupBoundsAsync(parent);
            await RequireInterruptedJobCleanupAsync(processPath, parent, environment, cancelled: true);
            await RequireInterruptedJobCleanupAsync(processPath, parent, environment, cancelled: false);
            await RequireJobProcessLimitAsync(processPath, parent, environment);
            await RequireOutputLimitJobCleanupAsync(processPath, parent, environment);
        }
        finally
        {
            if (process is not null)
            {
                try { process.Terminate(); await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)); }
                catch (Exception ex) when (ex is IOException or TimeoutException or ObjectDisposedException) { }
                process.Dispose();
            }
            try { Directory.Delete(parent, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static WindowsGtkWaveJobProcess StartChildJob(string executable, string staged, int delayMs,
        string workingDirectory, IReadOnlyDictionary<string, string> environment) =>
        WindowsGtkWaveJobProcess.Start(executable,
            ["--cw-job-test-root", staged, delayMs.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            workingDirectory, environment);

    private static async Task WaitForRootExitAsync(WindowsGtkWaveJobProcess process, TimeSpan timeout)
    {
        DateTime limit = DateTime.UtcNow + timeout;
        while (!process.RootHasExited && DateTime.UtcNow < limit) await Task.Delay(20);
        if (!process.RootHasExited) throw new TimeoutException("Synthetic root process did not exit.");
    }

    private static async Task RequireReparseRefusalAsync(string parent)
    {
        string home = Path.Combine(parent, "reparse-home");
        string external = Path.Combine(parent, "external-sentinel");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(external);
        string sentinel = Path.Combine(external, "keep.txt");
        await File.WriteAllTextAsync(sentinel, "do not delete");
        string link = Path.Combine(home, "foreign-link");
        string command = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
        ProcessStartInfo junction = new ProcessStartInfo(command,
            "/d /c mklink /J \"" + link + "\" \"" + external + "\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using (Process creator = Process.Start(junction) ?? throw new IOException("Could not start junction fixture command."))
        {
            await creator.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            if (creator.ExitCode != 0) throw new IOException("Could not create test junction: " + await creator.StandardError.ReadToEndAsync());
        }
        if ((File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0)
            throw new Exception("Synthetic link was not a reparse point.");
        if (GtkWaveInvocationCleanup.Delete(new DirectoryInfo(home), null))
            throw new Exception("Invocation cleanup followed or deleted a reparse point.");
        if (!File.Exists(sentinel) || !Directory.Exists(home)) throw new Exception("Reparse refusal modified linked or owned test data.");
        Directory.Delete(link);
        if (!GtkWaveInvocationCleanup.Delete(new DirectoryInfo(home), null)) throw new Exception("Reparse-free test home did not clean after link removal.");
        Console.WriteLine("PASS reparse substitution refuses cleanup and preserves external sentinel");
    }

    private static async Task RequireCleanupBoundsAsync(string parent)
    {
        string home = Path.Combine(parent, "locked-cache-home");
        Directory.CreateDirectory(home);
        string cache = Path.Combine(home, "locked-cache.bin");
        await File.WriteAllBytesAsync(cache, [1, 2, 3]);
        using (FileStream held = new FileStream(cache, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var timer = Stopwatch.StartNew();
            if (GtkWaveInvocationCleanup.Delete(new DirectoryInfo(home), null, out string? refusal))
                throw new Exception("Cleanup removed a cache file while an unrelated handle was open.");
            if (timer.Elapsed > TimeSpan.FromSeconds(6) || !File.Exists(cache) || !Directory.Exists(home))
                throw new Exception("Held-file cleanup was not bounded and fail-closed: " + refusal);
        }
        if (!GtkWaveInvocationCleanup.Delete(new DirectoryInfo(home), null))
            throw new Exception("Exact home was not removed after the held cache handle closed.");

        string deepHome = Path.Combine(parent, "deep-cache-home");
        Directory.CreateDirectory(deepHome);
        string current = deepHome;
        for (int i = 0; i < 34; i++)
        {
            current = Path.Combine(current, "d");
            Directory.CreateDirectory(current);
        }
        if (GtkWaveInvocationCleanup.Delete(new DirectoryInfo(deepHome), null) || !Directory.Exists(deepHome))
            throw new Exception("Over-depth cache tree was not refused before cleanup.");
        Directory.Delete(deepHome, recursive: true);
        Console.WriteLine("PASS cleanup refuses held files and over-depth trees, then retries exact home after release");
    }

    private static async Task RequireInterruptedJobCleanupAsync(string executable, string parent,
        IReadOnlyDictionary<string, string> environment, bool cancelled)
    {
        string home = Path.Combine(parent, cancelled ? "cancel-home" : "timeout-home");
        Directory.CreateDirectory(home);
        string staged = Path.Combine(home, "waveform.vcd");
        await File.WriteAllTextAsync(staged, "fixture");
        using WindowsGtkWaveJobProcess process = StartChildJob(executable, staged, 30_000, home, environment);
        await WaitForRootExitAsync(process, TimeSpan.FromSeconds(5));
        if (cancelled)
        {
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));
            try { await process.WaitForQuiescenceAsync(cts.Token); throw new Exception("Cancellation was ignored."); }
            catch (OperationCanceledException) { }
        }
        else
        {
            try { await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMilliseconds(150)); throw new Exception("Timeout was ignored."); }
            catch (TimeoutException) { }
        }
        process.Terminate();
        await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        process.CloseOutputPipes();
        if (!GtkWaveInvocationCleanup.Delete(new DirectoryInfo(home), staged, out string? refusal))
            throw new Exception("Interrupted exact-owned job resources were not cleaned after quiescence: " + refusal);
        if (Directory.Exists(home)) throw new Exception("Interrupted job home remains after confirmed quiescence.");
        Console.WriteLine(cancelled ? "PASS cancellation terminates job before cleanup" : "PASS timeout terminates job before cleanup");
    }

    private static async Task RequireJobProcessLimitAsync(string executable, string parent,
        IReadOnlyDictionary<string, string> environment)
    {
        string home = Path.Combine(parent, "process-limit-home");
        Directory.CreateDirectory(home);
        string marker = Path.Combine(home, "overflow.marker");
        using WindowsGtkWaveJobProcess process = WindowsGtkWaveJobProcess.Start(executable,
            ["--cw-job-test-fanout-root", marker, "40", "30000"], home, environment);
        await WaitForRootExitAsync(process, TimeSpan.FromSeconds(10));
        DateTime markerDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!File.Exists(marker) && DateTime.UtcNow < markerDeadline) await Task.Delay(20);
        if (!File.Exists(marker) || !File.ReadAllText(marker).StartsWith("refused:", StringComparison.Ordinal))
            throw new Exception("Job active-process ceiling did not refuse excess children.");
        uint active = process.ActiveProcessCount;
        if (active is < 1 or > WindowsGtkWaveJobProcess.MaximumActiveProcesses)
            throw new Exception("GTKWave job active-process count exceeded its configured ceiling: " + active);
        process.Terminate();
        await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        process.CloseOutputPipes();
        if (!GtkWaveInvocationCleanup.Delete(new DirectoryInfo(home), null, out string? refusal))
            throw new Exception("Process-limit fixture home did not clean after quiescence: " + refusal);
        Console.WriteLine("PASS job active-process ceiling and overflow refusal");
    }

    private static async Task RequireOutputLimitJobCleanupAsync(string executable, string parent,
        IReadOnlyDictionary<string, string> environment)
    {
        string home = Path.Combine(parent, "output-limit-home");
        Directory.CreateDirectory(home);
        string staged = Path.Combine(home, "waveform.vcd");
        await File.WriteAllTextAsync(staged, "fixture");
        using WindowsGtkWaveJobProcess process = WindowsGtkWaveJobProcess.Start(executable,
            ["--cw-job-test-noisy-root", staged, "30000", "8192"], home, environment);
        Task stderr = process.StandardError.CopyToAsync(Stream.Null);
        try
        {
            await GtkWaveApprovedHandoff.DrainOutputAsync(process.StandardOutput, 256, process);
            throw new Exception("GTKWave output limit did not terminate the job.");
        }
        catch (IOException ex) when (ex.Message.Contains("output limit", StringComparison.OrdinalIgnoreCase)) { }
        await WaitForRootExitAsync(process, TimeSpan.FromSeconds(5));
        await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        if (process.ActiveProcessCount != 0) throw new Exception("Output overflow returned before the job became quiescent.");
        await stderr.WaitAsync(TimeSpan.FromSeconds(2));
        try
        {
            using FileStream _ = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        catch (IOException) { throw new Exception("Staged file remained locked after output-limit job termination."); }
        process.CloseOutputPipes();
        if (!GtkWaveInvocationCleanup.Delete(new DirectoryInfo(home), staged, out string? refusal))
            throw new Exception("Output-limit cleanup failed after confirmed job quiescence: " + refusal);
        if (Directory.Exists(home) || File.Exists(staged)) throw new Exception("Output-limit run home survived cleanup.");
        Console.WriteLine("PASS output overflow terminated root+child before staged/cache cleanup");
    }
}
