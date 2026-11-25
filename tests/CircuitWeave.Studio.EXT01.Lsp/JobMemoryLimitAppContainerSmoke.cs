using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>Host-positive and AppContainer-negative process-memory limit probe.</summary>
[SupportedOSPlatform("windows")]
internal static class JobMemoryLimitAppContainerSmoke
{
    private const ulong AllocationBytes = 128UL * 1024 * 1024;
    private const ulong TestJobLimitBytes = 64UL * 1024 * 1024;
    private const ulong HardJobLimitBytes = 2UL * 1024 * 1024 * 1024;

    public static async Task RunAsync(string fixturePath)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The Job Object memory probe requires Windows x64.");
        string executable = Path.GetFullPath(fixturePath);
        if (!File.Exists(executable) || !string.Equals(Path.GetFileName(executable),
                "job-memory-limit-probe.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pass the locally built job-memory-limit-probe.exe fixture.");

        DirectoryInfo stage = Directory.CreateTempSubdirectory("cw-job-memory-");
        try
        {
            string amount = AllocationBytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using Process host = new();
            host.StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = stage.FullName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            host.StartInfo.ArgumentList.Add("--allocate");
            host.StartInfo.ArgumentList.Add(amount);
            if (!host.Start()) throw new InvalidOperationException("Could not start host allocation control.");
            using (CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15)))
            {
                Task<string> stdoutTask = host.StandardOutput.ReadToEndAsync(deadline.Token);
                Task<string> stderrTask = host.StandardError.ReadToEndAsync(deadline.Token);
                try { await host.WaitForExitAsync(deadline.Token); }
                catch (OperationCanceledException)
                {
                    try { host.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                    throw new TimeoutException("Host allocation control exceeded its deadline.");
                }
                string stdout = await stdoutTask;
                string stderr = await stderrTask;
                if (host.ExitCode != 42 || stderr.Length != 0 ||
                    !stdout.StartsWith("allocation_succeeded=" + amount, StringComparison.Ordinal))
                    throw new InvalidDataException("Host memory allocation positive control failed: " + stdout + stderr);
            }
            Console.WriteLine("PASS host positive control committed and released the 128MiB allocation");

            string digest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
            ToolLaunchSpec launch = new(executable, stage.FullName, [], new Dictionary<string, string>(),
                maximumOutputBytesPerStream: 4096, executableSha256: digest, maximumInputBytes: 0);
            using CancellationTokenSource appContainerDeadline = new(TimeSpan.FromSeconds(15));
            ToolProcessResult confined = await WindowsPinnedToolAppContainer.RunAsync(launch,
                "job-memory-limit-probe.exe", "cw-job-memory-", "--allocate " + amount,
                appContainerDeadline.Token, testOnlyJobMemoryLimitBytes: TestJobLimitBytes);
            if (confined.OutputTruncated || confined.ExitCode != 43 ||
                !confined.StdoutText.StartsWith("allocation_refused=", StringComparison.Ordinal))
                throw new InvalidDataException("AppContainer Job Object did not enforce its 64MiB test limit: exit=" +
                    confined.ExitCode + ", stdout=" + confined.StdoutText + ", stderr=" + confined.StderrText);
            Console.WriteLine("PASS AppContainer Job Object refused a 128MiB commit under the 64MiB test ceiling");

            ToolProcessResult tempPositive = await WindowsPinnedToolAppContainer.RunAsync(launch,
                "job-memory-limit-probe.exe", "cw-job-memory-", "--temp-write 131072",
                appContainerDeadline.Token);
            if (tempPositive.OutputTruncated || tempPositive.ExitCode != 44 ||
                !tempPositive.StdoutText.Contains("temp_write_succeeded=131072", StringComparison.Ordinal))
                throw new InvalidDataException("AppContainer writable temporary directory positive control failed: " +
                    "exit=" + tempPositive.ExitCode + ", truncated=" + tempPositive.OutputTruncated + ", " +
                    tempPositive.StdoutText + tempPositive.StderrText);
            Console.WriteLine("PASS AppContainer tool wrote 128KiB to its private TEMP while staged inputs remained read-only");

            using CancellationTokenSource tempQuotaDeadline = new(TimeSpan.FromSeconds(15));
            ToolProcessResult tempOverflow = await WindowsPinnedToolAppContainer.RunAsync(launch,
                "job-memory-limit-probe.exe", "cw-job-memory-", "--temp-write 8388608",
                tempQuotaDeadline.Token, testOnlyMaximumPrivateTempBytes: 1024 * 1024);
            if (!tempOverflow.OutputTruncated)
                throw new InvalidDataException("AppContainer private TEMP quota did not terminate an over-limit writer.");
            Console.WriteLine("PASS AppContainer private TEMP writer was terminated above the 1MiB test quota and journal cleanup completed");

            using (Process waitControl = Process.Start(new ProcessStartInfo
            {
                FileName = executable, WorkingDirectory = stage.FullName, UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "--wait" }
            }) ?? throw new InvalidOperationException("Host wait positive control failed to start."))
            {
                string? marker = await waitControl.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(2));
                if (marker != "waiting" || waitControl.HasExited)
                    throw new InvalidDataException("Host wait positive control did not expose its live marker.");
                waitControl.Kill(entireProcessTree: true);
                await waitControl.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                if (waitControl.ExitCode == 0)
                    throw new InvalidDataException("Host wait positive control did not stop before its 30s completion.");
            }
            Console.WriteLine("PASS host positive control remained in WAIT mode until externally stopped");

            using (Process spamControl = Process.Start(new ProcessStartInfo
            {
                FileName = executable, WorkingDirectory = stage.FullName, UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "--spam" }
            }) ?? throw new InvalidOperationException("Host spam positive control failed to start."))
            {
                string output = await spamControl.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5));
                string error = await spamControl.StandardError.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5));
                await spamControl.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                if (spamControl.ExitCode != 0 || output.Length != 32768 || error.Length != 0)
                    throw new InvalidDataException("Host spam positive control did not produce the exact bounded fixture output.");
            }
            Console.WriteLine("PASS host positive control emitted exactly 32KiB stdout");

            using (CancellationTokenSource waitDeadline = new(TimeSpan.FromSeconds(2)))
            {
                bool timedOut = false;
                try
                {
                    _ = await WindowsPinnedToolAppContainer.RunAsync(launch,
                        "job-memory-limit-probe.exe", "cw-job-memory-", "--wait", waitDeadline.Token);
                }
                catch (OperationCanceledException) when (waitDeadline.IsCancellationRequested) { timedOut = true; }
                if (!timedOut) throw new InvalidDataException("AppContainer runner did not enforce its caller deadline.");
                Console.WriteLine("PASS AppContainer runner deadline cancelled and stopped the WAIT child");
            }

            using (CancellationTokenSource cancelDeadline = new())
            {
                bool cancelled = false;
                Task<ToolProcessResult> pending = WindowsPinnedToolAppContainer.RunAsync(launch,
                    "job-memory-limit-probe.exe", "cw-job-memory-", "--wait", cancelDeadline.Token);
                await Task.Delay(500);
                cancelDeadline.Cancel();
                try
                {
                    _ = await pending;
                }
                catch (OperationCanceledException) when (cancelDeadline.IsCancellationRequested) { cancelled = true; }
                if (!cancelled) throw new InvalidDataException("AppContainer caller cancellation was not propagated.");
                Console.WriteLine("PASS AppContainer caller cancellation stopped the WAIT child");
            }

            ToolLaunchSpec floodLaunch = new(executable, stage.FullName, [], new Dictionary<string, string>(),
                maximumOutputBytesPerStream: 4096, executableSha256: digest, maximumInputBytes: 0);
            ToolProcessResult flood = await WindowsPinnedToolAppContainer.RunAsync(floodLaunch,
                "job-memory-limit-probe.exe", "cw-job-memory-", "--spam", CancellationToken.None);
            if (!flood.OutputTruncated || flood.StandardOutput.Length > 4096 || flood.ExitCode == 0)
                throw new InvalidDataException("AppContainer output quota did not stop the 32KiB flood: exit=" +
                    flood.ExitCode + ", bytes=" + flood.StandardOutput.Length + ", truncated=" + flood.OutputTruncated);
            Console.WriteLine("PASS AppContainer output quota stopped the fixed 32KiB stdout flood");

            foreach (ulong invalidLimit in new[] { 0UL, HardJobLimitBytes + 1 })
            {
                using CancellationTokenSource invalidDeadline = new(TimeSpan.FromSeconds(15));
                try
                {
                    _ = await WindowsPinnedToolAppContainer.RunAsync(launch,
                        "job-memory-limit-probe.exe", "cw-job-memory-", "--allocate " + amount,
                        invalidDeadline.Token, testOnlyJobMemoryLimitBytes: invalidLimit);
                    throw new InvalidDataException($"Invalid Job Object memory ceiling {invalidLimit} was accepted.");
                }
                catch (ArgumentOutOfRangeException) { }
            }
            Console.WriteLine("PASS zero and above-hard-ceiling Job Object limits fail closed before child resume");

            uint interruptedChildPid = 0;
            string? interruptedInstallDirectory = null;
            string? interruptedJournalDirectory = null;
            string? interruptedProfile = null;
            try
            {
                using CancellationTokenSource injectedDeadline = new(TimeSpan.FromSeconds(15));
                _ = await WindowsPinnedToolAppContainer.RunAsync(launch,
                    "job-memory-limit-probe.exe", "cw-job-memory-", "--allocate " + amount,
                    injectedDeadline.Token, testOnlyJobMemoryLimitBytes: TestJobLimitBytes,
                    testOnlyAfterProcessCreate: (pid, installDirectory, _, profile) =>
                    {
                        interruptedChildPid = pid;
                        interruptedInstallDirectory = installDirectory;
                        interruptedJournalDirectory = Path.GetDirectoryName(installDirectory);
                        interruptedProfile = profile;
                        if (!profile.StartsWith("CircuitWeave.Tool.", StringComparison.Ordinal))
                            throw new InvalidDataException("Test hook received a foreign AppContainer profile name.");
                        throw new InjectedPostCreateFailureException();
                    });
                throw new InvalidDataException("Injected post-create failure did not abort the runner.");
            }
            catch (InjectedPostCreateFailureException) { }
            if (interruptedChildPid == 0)
                throw new InvalidDataException("The post-create failure hook did not observe the suspended child PID.");
            try
            {
                using Process leakedChild = Process.GetProcessById((int)interruptedChildPid);
                if (!leakedChild.WaitForExit(5000))
                    throw new InvalidDataException("Post-create failure left its suspended AppContainer child alive.");
            }
            catch (ArgumentException) { }
            string journalRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CircuitWeaveStudio", "appcontainer-runs");
            if (interruptedInstallDirectory is null || interruptedJournalDirectory is null || interruptedProfile is null ||
                !string.Equals(Path.GetFileName(Path.GetDirectoryName(interruptedJournalDirectory)), "appcontainer-runs", StringComparison.Ordinal) ||
                !string.Equals(Path.GetDirectoryName(interruptedJournalDirectory), journalRoot, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFileName(interruptedInstallDirectory), "install", StringComparison.Ordinal) ||
                Directory.Exists(interruptedInstallDirectory) || Directory.Exists(interruptedJournalDirectory))
                throw new InvalidDataException("Post-create failure left its exact runner-owned journal resources behind.");
            AssertProfileWasRemoved(interruptedProfile);
            Console.WriteLine("PASS injected post-create/pre-verification failure terminated the job-assigned suspended child and completed exact journal cleanup");

            string? cleanupPendingJournal = null;
            string? cleanupPendingInstall = null;
            string? cleanupPendingStage = null;
            string? cleanupPendingProfile = null;
            string? unexpectedJournalEntry = null;
            try
            {
                using CancellationTokenSource pendingDeadline = new(TimeSpan.FromSeconds(15));
                _ = await WindowsPinnedToolAppContainer.RunAsync(launch, "job-memory-limit-probe.exe",
                    "cw-job-memory-", "--allocate 1048576", pendingDeadline.Token,
                    testOnlyBeforeProcessCreate: (installDirectory, privateStage, profile) =>
                    {
                        cleanupPendingInstall = installDirectory;
                        cleanupPendingJournal = Path.GetDirectoryName(installDirectory);
                        cleanupPendingStage = privateStage;
                        cleanupPendingProfile = profile;
                        unexpectedJournalEntry = Path.Combine(cleanupPendingJournal!, "preserve-me.txt");
                        File.WriteAllText(unexpectedJournalEntry, "unexpected entry blocks cleanup");
                    });
                throw new InvalidDataException("Journal cleanup accepted an unexpected direct entry.");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("unexpected journal-directory entry", StringComparison.OrdinalIgnoreCase)) { }
            if (cleanupPendingJournal is null || cleanupPendingInstall is null || cleanupPendingStage is null ||
                cleanupPendingProfile is null || unexpectedJournalEntry is null ||
                !File.Exists(unexpectedJournalEntry) || !Directory.Exists(cleanupPendingInstall) ||
                !Directory.Exists(cleanupPendingStage))
                throw new InvalidDataException("Fail-closed normal cleanup did not preserve the unexpected entry and exact resources.");
            File.Delete(unexpectedJournalEntry);
            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (Directory.Exists(cleanupPendingJournal) || Directory.Exists(cleanupPendingInstall) ||
                Directory.Exists(cleanupPendingStage))
                throw new InvalidDataException("A released cleanup-pending journal could not be recovered in its still-live owner process.");
            AssertProfileWasRemoved(cleanupPendingProfile);
            Console.WriteLine("PASS normal cleanup validates unknown journal entries before deletion and recovery retries after its run lock is released");

            var stopwatch = Stopwatch.StartNew();
            using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(500));
            try
            {
                _ = await WindowsPinnedToolAppContainer.RunAsync(launch,
                    "job-memory-limit-probe.exe", "cw-job-memory-", "--wait",
                    cancellation.Token, testOnlyJobMemoryLimitBytes: TestJobLimitBytes);
                throw new InvalidDataException("The AppContainer child ignored caller cancellation.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            if (stopwatch.Elapsed > TimeSpan.FromSeconds(5))
                throw new TimeoutException("AppContainer Job Object cancellation exceeded five seconds.");
            Console.WriteLine("PASS cancellation terminated the AppContainer Job Object before the 30s wait completed");
            await RunAbruptTerminationAsync(executable, digest);
            await RunPartialStageAbruptTerminationAsync(executable);
        }
        finally { stage.Delete(recursive: true); }
    }

    public static async Task RunCrashWorkerAsync(string fixturePath, string sourceStage, string recordPath)
    {
        string executable = Path.GetFullPath(fixturePath);
        string digest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable)));
        ToolLaunchSpec launch = new(executable, sourceStage, [], new Dictionary<string, string>(),
            maximumOutputBytesPerStream: 4096, executableSha256: digest, maximumInputBytes: 0);
        await WindowsPinnedToolAppContainer.RunAsync(launch, "job-memory-limit-probe.exe", "cw-job-memory-",
            "--wait", CancellationToken.None,
            testOnlyBeforeProcessCreate: (install, privateStage, profile) =>
                WriteCrashRecord(recordPath, new CrashRunRecord(0, install, privateStage, sourceStage, profile, digest)),
            testOnlyAfterProcessCreate: (pid, install, privateStage, profile) =>
            {
                WriteCrashRecord(recordPath, new CrashRunRecord(pid, install, privateStage, sourceStage, profile, digest));
                Thread.Sleep(Timeout.Infinite);
            });
        throw new InvalidOperationException("Crash worker unexpectedly returned instead of waiting for supervisor termination.");
    }

    public static async Task RunPartialStageCrashWorkerAsync(string fixturePath, string sourceStage, string recordPath)
    {
        string executable = Path.GetFullPath(fixturePath);
        Dictionary<string, string> pins = new(StringComparer.OrdinalIgnoreCase);
        foreach (string source in Directory.GetFiles(sourceStage))
            pins[Path.GetFileName(source)] = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(source)));
        AppContainerInputTreeManifest manifest = new(pins, [""]);
        ToolLaunchSpec launch = new(executable, sourceStage, [], new Dictionary<string, string>(),
            maximumOutputBytesPerStream: 4096,
            executableSha256: Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(executable))),
            maximumInputBytes: 0, manifest);
        await WindowsPinnedToolAppContainer.RunAsync(launch, "job-memory-limit-probe.exe", "cw-job-memory-",
            "--wait", CancellationToken.None,
            testOnlyAfterPrivateStageFileCopied: (install, privateStage, profile) =>
            {
                WriteCrashRecord(recordPath, new CrashRunRecord(0, install, privateStage, sourceStage,
                    profile, launch.ExecutableSha256));
                Thread.Sleep(Timeout.Infinite);
            });
        throw new InvalidOperationException("Partial-stage crash worker unexpectedly returned.");
    }

    private static async Task RunAbruptTerminationAsync(string fixturePath, string digest)
    {
        string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        string id = Guid.NewGuid().ToString("N");
        string recordPath = Path.Combine(tempRoot, "cw-job-crash-" + id + ".json");
        DirectoryInfo sourceStage = Directory.CreateTempSubdirectory("cw-job-memory-");
        DirectoryInfo unrelated = Directory.CreateTempSubdirectory("cw-job-crash-control-");
        string unrelatedMarker = Path.Combine(unrelated.FullName, "preserve.txt");
        await File.WriteAllTextAsync(unrelatedMarker, "unrelated resource survives recovery");

        Process? worker = null;
        CrashRunRecord? record = null;
        bool interrupted = false;
        bool resourcesCleaned = false;
        try
        {
            string processImage = Environment.ProcessPath ?? throw new InvalidOperationException("Worker process image is unavailable.");
            ProcessStartInfo start = new()
            {
                FileName = processImage,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            if (string.Equals(Path.GetFileNameWithoutExtension(processImage), "dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(JobMemoryLimitAppContainerSmoke).Assembly.Location);
            start.ArgumentList.Add("--job-memory-crash-worker");
            start.ArgumentList.Add(fixturePath);
            start.ArgumentList.Add(sourceStage.FullName);
            start.ArgumentList.Add(recordPath);
            worker = Process.Start(start) ?? throw new InvalidOperationException("Could not start crash-test worker.");

            using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(20));
            while (true)
            {
                deadline.Token.ThrowIfCancellationRequested();
                if (File.Exists(recordPath))
                {
                    try { record = JsonSerializer.Deserialize<CrashRunRecord>(await File.ReadAllTextAsync(recordPath, deadline.Token)); }
                    catch (JsonException) { }
                    if (record is { ChildPid: > 0 }) break;
                }
                if (worker.HasExited)
                    throw new InvalidOperationException("Crash worker exited before recording its suspended child (exit " + worker.ExitCode + ").");
                await Task.Delay(50, deadline.Token);
            }

            Process child = Process.GetProcessById(checked((int)record!.ChildPid));
            using (child)
            {
                if (!child.Threads.Cast<ProcessThread>().Any(thread => thread.ThreadState == System.Diagnostics.ThreadState.Wait &&
                        thread.WaitReason == ThreadWaitReason.Suspended))
                    throw new InvalidDataException("Crash-test child was not suspended at the pre-resume checkpoint.");
                if (!Directory.Exists(record.InstallDirectory) || !Directory.Exists(record.PrivateStage))
                    throw new InvalidDataException("Crash-test resources were not present before terminating their owner.");
            }
            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (!Directory.Exists(record.JournalDirectory) || !Directory.Exists(record.InstallDirectory) ||
                !Directory.Exists(record.PrivateStage))
                throw new InvalidDataException("Recovery touched resources owned by a live runner.");

            // Kill only the dedicated runner host. Do not request tree termination: the
            // Job Object's KILL_ON_JOB_CLOSE behavior must terminate its confined child.
            worker.Kill(entireProcessTree: false);
            using CancellationTokenSource workerExitDeadline = new(TimeSpan.FromSeconds(5));
            await worker.WaitForExitAsync(workerExitDeadline.Token);
            interrupted = true;
            if (IsProcessAlive(record.ChildPid) && !WaitForProcessExit(record.ChildPid, 5000))
                throw new InvalidDataException("Confined child survived abrupt owner-process termination.");
            if (!Directory.Exists(record.InstallDirectory) || !Directory.Exists(record.PrivateStage))
                throw new InvalidDataException("Abrupt termination unexpectedly ran the host finally cleanup.");

            string unexpected = Path.Combine(record.JournalDirectory, "preserve-me.txt");
            await File.WriteAllTextAsync(unexpected, "unknown journal content must survive recovery");
            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (!File.Exists(unexpected) || !Directory.Exists(record.InstallDirectory) ||
                !Directory.Exists(record.PrivateStage))
                throw new InvalidDataException("Recovery deleted unrecorded journal content or touched resources before validation.");
            File.Delete(unexpected);
            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (Directory.Exists(record.JournalDirectory) || Directory.Exists(record.InstallDirectory) ||
                Directory.Exists(record.PrivateStage))
                throw new InvalidDataException("Production recovery left its exact runner-owned resources.");
            if (!Directory.Exists(record.SourceStage))
                throw new InvalidDataException("Production recovery deleted the caller-owned source stage.");
            AssertProfileWasRemoved(record.ProfileName);
            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            RunMalformedJournalNegativeControl();
            resourcesCleaned = true;
            if (!File.Exists(unrelatedMarker) || await File.ReadAllTextAsync(unrelatedMarker) != "unrelated resource survives recovery")
                throw new InvalidDataException("Exact crash cleanup modified the unrelated positive-control directory.");
            Console.WriteLine("PASS forced runner-host termination closed the Job Object and killed its suspended child; exact temp/profile artifacts were reaped while unrelated resources survived");
        }
        finally
        {
            if (worker is not null)
            {
                if (!worker.HasExited)
                {
                    try { worker.Kill(entireProcessTree: false); } catch (InvalidOperationException) { }
                    try { worker.WaitForExit(5000); } catch (InvalidOperationException) { }
                    interrupted = worker.HasExited;
                }
                worker.Dispose();
            }
            if (record is null && File.Exists(recordPath))
            {
                try { record = JsonSerializer.Deserialize<CrashRunRecord>(await File.ReadAllTextAsync(recordPath)); }
                catch (JsonException) { }
            }
            if (record is not null)
            {
                if (record.ChildPid > 0 && IsProcessAlive(record.ChildPid))
                {
                    try
                    {
                        using Process child = Process.GetProcessById(checked((int)record.ChildPid));
                        child.Kill();
                        child.WaitForExit(5000);
                    }
                    catch (ArgumentException) { }
                }
                if (interrupted && !resourcesCleaned)
                    _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            }
            if (File.Exists(recordPath)) File.Delete(recordPath);
            if (Directory.Exists(sourceStage.FullName)) sourceStage.Delete(recursive: true);
            if (Directory.Exists(unrelated.FullName)) unrelated.Delete(recursive: true);
        }
    }

    private static async Task RunPartialStageAbruptTerminationAsync(string fixturePath)
    {
        DirectoryInfo sourceStage = Directory.CreateTempSubdirectory("cw-job-memory-");
        DirectoryInfo unrelated = Directory.CreateTempSubdirectory("cw-job-crash-control-");
        string recordPath = Path.Combine(Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
            "cw-job-crash-partial-" + Guid.NewGuid().ToString("N") + ".json");
        string unrelatedMarker = Path.Combine(unrelated.FullName, "preserve.txt");
        await File.WriteAllTextAsync(Path.Combine(sourceStage.FullName, "a.sv"), "module a; endmodule\n");
        await File.WriteAllTextAsync(Path.Combine(sourceStage.FullName, "b.sv"), "module b; endmodule\n");
        await File.WriteAllTextAsync(unrelatedMarker, "unrelated resource survives partial recovery");
        Process? worker = null;
        CrashRunRecord? record = null;
        bool reaped = false;
        try
        {
            string processImage = Environment.ProcessPath ?? throw new InvalidOperationException("Worker process image is unavailable.");
            ProcessStartInfo start = new() { FileName = processImage, UseShellExecute = false, CreateNoWindow = true };
            if (string.Equals(Path.GetFileNameWithoutExtension(processImage), "dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(JobMemoryLimitAppContainerSmoke).Assembly.Location);
            start.ArgumentList.Add("--job-memory-partial-crash-worker");
            start.ArgumentList.Add(fixturePath);
            start.ArgumentList.Add(sourceStage.FullName);
            start.ArgumentList.Add(recordPath);
            worker = Process.Start(start) ?? throw new InvalidOperationException("Could not start partial-stage crash worker.");

            using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(20));
            while (true)
            {
                deadline.Token.ThrowIfCancellationRequested();
                if (File.Exists(recordPath))
                {
                    try { record = JsonSerializer.Deserialize<CrashRunRecord>(await File.ReadAllTextAsync(recordPath, deadline.Token)); }
                    catch (JsonException) { }
                    if (record is { ChildPid: 0 } && Directory.Exists(record.PrivateStage) &&
                        Directory.GetFiles(record.PrivateStage).Length == 1) break;
                }
                if (worker.HasExited)
                    throw new InvalidOperationException("Partial-stage worker exited before the copy barrier (exit " + worker.ExitCode + ").");
                await Task.Delay(50, deadline.Token);
            }

            string[] partialFiles = Directory.GetFiles(record!.PrivateStage);
            if (partialFiles.Length != 1 || Directory.GetFiles(record.SourceStage).Length != 2)
                throw new InvalidDataException("Partial-copy positive control did not retain one of two expected staged files.");
            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (!Directory.Exists(record.JournalDirectory) || !Directory.Exists(record.PrivateStage))
                throw new InvalidDataException("Recovery touched a partial stage owned by a live runner.");
            // No AppContainer child has been created at this barrier; terminate the isolated worker tree
            // so every runtime host process holding the active lease is closed.
            worker.Kill(entireProcessTree: true);
            await worker.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token);
            if (!Directory.Exists(record.PrivateStage))
                throw new InvalidDataException("Owner finally cleanup ran after forced process termination.");

            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (Directory.Exists(record.JournalDirectory) || Directory.Exists(record.InstallDirectory) ||
                Directory.Exists(record.PrivateStage))
                throw new InvalidDataException("Production recovery did not remove the bounded partial private stage.");
            if (!Directory.Exists(record.SourceStage) || !File.Exists(unrelatedMarker) ||
                await File.ReadAllTextAsync(unrelatedMarker) != "unrelated resource survives partial recovery")
                throw new InvalidDataException("Partial-stage recovery modified a caller-owned or unrelated directory.");
            AssertProfileWasRemoved(record.ProfileName);
            reaped = true;
            Console.WriteLine("PASS abrupt owner death after first of two private-stage files; recovery removed partial runner-owned trees and preserved caller/unrelated controls");
        }
        finally
        {
            if (worker is not null)
            {
                if (!worker.HasExited)
                {
                    try { worker.Kill(entireProcessTree: false); } catch (InvalidOperationException) { }
                    try { worker.WaitForExit(5000); } catch (InvalidOperationException) { }
                }
                worker.Dispose();
            }
            if (record is null && File.Exists(recordPath))
            {
                try { record = JsonSerializer.Deserialize<CrashRunRecord>(await File.ReadAllTextAsync(recordPath)); }
                catch (JsonException) { }
            }
            if (record is not null && !reaped)
                _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (File.Exists(recordPath)) File.Delete(recordPath);
            if (Directory.Exists(sourceStage.FullName)) sourceStage.Delete(recursive: true);
            if (Directory.Exists(unrelated.FullName)) unrelated.Delete(recursive: true);
        }
    }

    private static bool IsProcessAlive(uint pid)
    {
        try { using Process process = Process.GetProcessById(checked((int)pid)); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }

    private static bool WaitForProcessExit(uint pid, int milliseconds)
    {
        try { using Process process = Process.GetProcessById(checked((int)pid)); return process.WaitForExit(milliseconds); }
        catch (ArgumentException) { return true; }
    }

    private static void RunMalformedJournalNegativeControl()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", "appcontainer-runs");
        string malformedId = Guid.NewGuid().ToString("N");
        string invalidPidId = Guid.NewGuid().ToString("N");
        string malformedDirectory = Path.Combine(root, malformedId);
        string invalidPidDirectory = Path.Combine(root, invalidPidId);
        Directory.CreateDirectory(malformedDirectory);
        Directory.CreateDirectory(invalidPidDirectory);
        string malformedRecord = Path.Combine(malformedDirectory, "run.json");
        string malformedSentinel = Path.Combine(malformedDirectory, "preserve.txt");
        string invalidPidRecord = Path.Combine(invalidPidDirectory, "run.json");
        string invalidPidSentinel = Path.Combine(invalidPidDirectory, "preserve.txt");
        File.WriteAllText(malformedRecord, "{\"schema\":1,\"resources\":null}");
        string currentSid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ??
            throw new InvalidOperationException("Current Windows SID is unavailable for malformed-record test.");
        File.WriteAllText(invalidPidRecord, JsonSerializer.Serialize(new
        {
            Schema = 1,
            RunId = invalidPidId,
            UserSid = currentSid,
            OwnerPid = -1,
            OwnerCreationFileTime = 1L,
            ChildPid = (uint?)null,
            ChildCreationFileTime = (long?)null,
            Resources = Array.Empty<object>(),
            ProfileName = (string?)null
        }));
        File.WriteAllText(malformedSentinel, "malformed record is not cleanup authority");
        File.WriteAllText(invalidPidSentinel, "invalid owner PID is not cleanup authority");
        try
        {
            _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser();
            if (!Directory.Exists(malformedDirectory) || !File.Exists(malformedSentinel) ||
                File.ReadAllText(malformedSentinel) != "malformed record is not cleanup authority" ||
                !Directory.Exists(invalidPidDirectory) || !File.Exists(invalidPidSentinel) ||
                File.ReadAllText(invalidPidSentinel) != "invalid owner PID is not cleanup authority")
                throw new InvalidDataException("Malformed journal unexpectedly authorized cleanup.");
            Console.WriteLine("PASS null and invalid-owner-PID journals plus sentinels were retained without blocking recovery");
        }
        finally
        {
            foreach (string directory in new[] { malformedDirectory, invalidPidDirectory })
            {
                foreach (string entry in Directory.GetFileSystemEntries(directory)) File.Delete(entry);
                Directory.Delete(directory, recursive: false);
            }
        }
    }

    private static void AssertProfileWasRemoved(string profileName)
    {
        int hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profileName, profileName,
            "CircuitWeave recovery deletion assertion", IntPtr.Zero, 0, out IntPtr sid);
        if (hr != 0)
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            if (hr == unchecked((int)0x800700B7))
                throw new InvalidDataException("AppContainer profile still exists after recovery.");
            Marshal.ThrowExceptionForHR(hr);
        }
        WindowsSlangAppContainerRunner.Native.FreeSid(sid);
        int cleanup = WindowsSlangAppContainerRunner.Native.DeleteAppContainerProfile(profileName);
        if (cleanup != 0) Marshal.ThrowExceptionForHR(cleanup);
    }

    private static void WriteCrashRecord(string path, CrashRunRecord record)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(record));
        File.Move(temp, path, overwrite: true);
    }

    private sealed record CrashRunRecord(uint ChildPid, string InstallDirectory, string PrivateStage,
        string SourceStage, string ProfileName, string FixtureSha256)
    {
        public string JournalDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", "appcontainer-runs", ProfileName[(ProfileName.LastIndexOf('.') + 1)..]);
    }

    private sealed class InjectedPostCreateFailureException : Exception { }
}
