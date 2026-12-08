using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5.5 / V2-UX2, D-only. BASE owns opt-in registration, pinned Launch,
// CloseOrderly and failure cleanup. Each callback launch must register its
// owned process before waiting for UIA. This helper never starts or kills
// a process directly, changes OS cache state, or writes preferences/files.
// Fresh process startup on the same host, NOT a cold OS-cache benchmark:
// preflight hashing and previous launches can warm filesystem caches.
internal static class NativePassiveStartupBenchmark
{
    private const string SampleTitle = "HybridCPU Studio examples — NOT VERIFIED";
    private const string Trust = "Structural only · not verified";
    private static readonly TimeSpan ReadyObservationLimit = TimeSpan.FromSeconds(30);

    internal static void Run(bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string manifestPath, string manifestSha256,
        string profilePath, string profileSha256, int warmupCount, int sampleCount,
        Func<(Process OwnedProcess, AutomationElement Shell)> launch,
        Action<Process> closeOrderly, Func<HashSet<string>> captureKnownProcesses)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !disposableAccountConfirmed)
            throw new InvalidOperationException("Startup benchmark requires a confirmed dedicated interactive Windows desktop.");
        if (warmupCount is < 0 or > 10 || sampleCount is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(sampleCount), "Explicit 0–10 warmups and 1–100 samples required.");
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(closeOrderly);
        ArgumentNullException.ThrowIfNull(captureKnownProcesses);
        string app = Path.GetFullPath(apphostPath);
        string manifest = Path.GetFullPath(manifestPath);
        string profile = Path.GetFullPath(profilePath);
        string processName = Path.GetFileNameWithoutExtension(app);
        if (!processName.Equals("CircuitWeave.Studio.UIv2", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(manifest).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected exact UIv2 apphost and sample manifest paths.");

        void CheckProcesses()
        {
            if (captureKnownProcesses().Count != 0)
                throw new InvalidOperationException("Passive startup requires zero known EDA processes at checkpoints.");
        }

        void RequireNoApphost()
        {
            Process[] running = Process.GetProcessesByName(processName);
            try
            {
                if (running.Length != 0)
                    throw new InvalidOperationException("Fresh-process observation requires no existing UIv2 apphost.");
            }
            finally
            {
                foreach (Process item in running) item.Dispose();
            }
            CheckProcesses();
        }

        void CheckPins()
        {
            RequirePin(app, apphostSha256, "apphost");
            RequirePin(manifest, manifestSha256, "manifest");
            RequirePin(profile, profileSha256, "profile");
        }

        string run = Guid.NewGuid().ToString("N");
        HashSet<(int Pid, DateTime Start)> seen = [];
        List<double> samples = [];
        (int Width, int Height, uint Dpi)? commonViewport = null;
        RequireNoApphost();
        CheckPins();
        Emit(new { kind = "startup-benchmark-start", run, os = Environment.OSVersion.ToString(),
            runtime = Environment.Version.ToString(), architecture = RuntimeInformation.OSArchitecture.ToString(),
            apphostSha256, manifestSha256, profileSha256, warmupCount, sampleCount,
            cache = "Uncontrolled OS cache; preflight hashing may warm inputs",
            scope = "fresh process, existing pinned launch to observed idle sample; includes harness/UIA work" });

        for (int i = 0; i < warmupCount + sampleCount; i++)
        {
            bool warmup = i < warmupCount;
            int index = warmup ? i + 1 : i - warmupCount + 1;
            string phase = "preflight";
            Stopwatch? timer = null;
            int? observedPid = null;
            try
            {
                RequireNoApphost();
                CheckPins();
                phase = "launch";
                timer = Stopwatch.StartNew();
                (Process process, AutomationElement shell) = launch();
                double launchReturnedMs = timer.Elapsed.TotalMilliseconds;
                _ = process.Handle;
                int pid = process.Id;
                observedPid = pid;
                DateTime started = process.StartTime.ToUniversalTime();
                IntPtr hwnd = new(shell.Current.NativeWindowHandle);
                if (!seen.Add((pid, started)))
                    throw new InvalidOperationException("Startup callback reused a previously observed process.");

                void RequireOwner()
                {
                    process.Refresh();
                    if (process.HasExited || process.StartTime.ToUniversalTime() != started ||
                        hwnd == IntPtr.Zero || process.MainWindowHandle != hwnd ||
                        new IntPtr(shell.Current.NativeWindowHandle) != hwnd || shell.Current.ProcessId != pid ||
                        GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out uint windowPid) == 0 ||
                        windowPid != (uint)pid)
                        throw new InvalidOperationException("Startup observation lost the original foreground shell/process.");
                    CheckProcesses();
                }

                bool ObserveReady()
                {
                    RequireOwner();
                    string[] labels = shell.FindAll(TreeScope.Descendants,
                        new AndCondition(Automation.ControlViewCondition,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
                        .Cast<AutomationElement>().Where(e => e.Current.ProcessId == pid)
                        .Select(e => e.Current.Name).ToArray();
                    if (labels.Any(n => n.StartsWith("REFUSED:", StringComparison.Ordinal) ||
                        n.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal)))
                        throw new InvalidOperationException("Startup observed refused/stale publication.");
                    string[] revisions = labels.Where(n => n.StartsWith("Snapshot ", StringComparison.Ordinal)).ToArray();
                    if (revisions.Length > 1 || revisions.Length == 1 && revisions[0] != "Snapshot 1")
                        throw new InvalidOperationException("Startup observed ambiguous or noninitial revision.");
                    return revisions.Length == 1 && labels.Contains(SampleTitle, StringComparer.Ordinal) &&
                        labels.Contains(Trust, StringComparer.Ordinal) &&
                        !labels.Contains("Loading", StringComparer.Ordinal);
                }

                phase = "ready-observation";
                Stopwatch readyWait = Stopwatch.StartNew();
                bool ready = false;
                while (readyWait.Elapsed < ReadyObservationLimit)
                {
                    try
                    {
                        if (ObserveReady() && readyWait.Elapsed < ReadyObservationLimit)
                        {
                            ready = true;
                            break;
                        }
                    }
                    catch (ElementNotAvailableException) { }
                    catch (COMException) { }
                    Thread.Sleep(100);
                }
                timer.Stop();
                if (!ready)
                    throw new TimeoutException("Initial admitted idle Snapshot 1 not observed after launch callback.");
                double readyMs = timer.Elapsed.TotalMilliseconds;
                RequireOwner();
                string image = process.MainModule?.FileName ??
                    throw new InvalidOperationException("Cannot inspect owned apphost image path.");
                if (!Path.GetFullPath(image).Equals(app, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Owned process image differs from pinned apphost path.");
                RequirePin(image, apphostSha256, "process image file");

                uint dpi = GetDpiForWindow(hwnd);
                if (dpi == 0 || !GetClientRect(hwnd, out NativeRect rect) ||
                    rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                    throw new InvalidOperationException("Cannot observe actual client size/DPI.");
                var viewport = (Width: rect.Right - rect.Left, Height: rect.Bottom - rect.Top, Dpi: dpi);
                if (commonViewport is { } previous && previous != viewport)
                    throw new InvalidOperationException("Client size or DPI changed between startup samples.");
                commonViewport = viewport;
                RequireOwner();
                if (!ObserveReady())
                    throw new InvalidOperationException("Initial admitted idle snapshot no longer observed before close.");
                process.Refresh();
                long workingSet = process.WorkingSet64;
                long privateBytes = process.PrivateMemorySize64;
                long peakWorkingSet = process.PeakWorkingSet64;

                phase = "orderly-close";
                Stopwatch closeTimer = Stopwatch.StartNew();
                closeOrderly(process); // existing caller-owned normal close; never kill here
                closeTimer.Stop();
                if (!process.HasExited || process.ExitCode != 0)
                    throw new InvalidOperationException("Startup sample did not end with original process zero exit.");
                phase = "post-close-pins";
                RequireNoApphost();
                CheckPins();
                Emit(new { kind = "startup-sample", run, warmup, index, pid, started,
                    launchReturnedMs, readyMs, closeReturnedMs = closeTimer.Elapsed.TotalMilliseconds,
                    clientWidthPx = viewport.Width, clientHeightPx = viewport.Height, dpi = viewport.Dpi,
                    workingSet, privateBytes, lifetimePeakWorkingSetAtReady = peakWorkingSet,
                    exitCode = 0, observed = true });
                if (!warmup) samples.Add(readyMs);
            }
            catch (Exception error)
            {
                timer?.Stop();
                Emit(new { kind = "startup-sample-failed", run, warmup, index, phase, observedPid,
                    elapsedToReadyOrFailureMs = timer?.Elapsed.TotalMilliseconds, errorType = error.GetType().Name });
                throw; // caller retains ownership for failure cleanup; no retry or partial summary
            }
        }

        RequireNoApphost();
        CheckPins();
        double[] sorted = samples.OrderBy(x => x).ToArray();
        double mean = sorted.Average();
        Emit(new { kind = "startup-observation-summary", run, n = sorted.Length, warmupCount,
            medianMs = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2,
            p95NearestRankMs = sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1],
            populationVarianceMs2 = sorted.Average(x => (x - mean) * (x - mean)),
            minimumMs = sorted[0], maximumMs = sorted[^1],
            cache = "Uncontrolled", budget = "NotEvaluated", acceptance = "NotEstablished" });
        // No mapped-image, artifact integrity, continuous process/OS isolation,
        // GUI responsiveness, cold OS cache, or release claim. Caller retains
        // host/build/pins/command/exit and the complete raw log. Warmup exclusion
        // is not a cache-state guarantee; no native-call deadline is implied.
    }

    private static void RequirePin(string path, string expected, string label)
    {
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new ArgumentException("Independently recorded SHA-256 required: " + label);
        using FileStream stream = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Startup benchmark pin mismatch: " + label);
    }

    private static void Emit<T>(T record) => Console.WriteLine(JsonSerializer.Serialize(record));

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
}
