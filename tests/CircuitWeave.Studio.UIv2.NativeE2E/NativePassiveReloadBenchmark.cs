using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5.5 / V2-UX2, D-only. BASE owns separate explicit opt-in registration.
// Use existing pinned Launch and failure cleanup, English LegacyStrict admitted
// sample, disposable interactive desktop. Caller supplies ONLY its existing
// File > Refresh validated publication action. No process starts or file writes.
// Timing includes menu action and UIA polling, not internal loader timing or a
// native-call deadline. In-process reloads only, no cold OS-cache/startup claim.
internal static class NativePassiveReloadBenchmark
{
    private const string SampleTitle = "HybridCPU Studio examples — NOT VERIFIED";
    private const string Trust = "Structural only · not verified";
    private const string Prefix = "Snapshot ";
    private static readonly TimeSpan ObservationLimit = TimeSpan.FromSeconds(30);

    internal static void Run(AutomationElement shell, Process ownedProcess,
        bool disposableAccountConfirmed, string apphostPath, string apphostSha256,
        string manifestPath, string manifestSha256, string profilePath, string profileSha256,
        int warmupCount, int sampleCount, Action invokeRefresh,
        Func<HashSet<string>> captureKnownProcesses)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !disposableAccountConfirmed)
            throw new InvalidOperationException("Reload benchmark requires a confirmed dedicated interactive Windows account.");
        if (warmupCount is < 0 or > 10 || sampleCount is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(sampleCount), "Explicit 0–10 warmups and 1–100 samples required.");
        ArgumentNullException.ThrowIfNull(invokeRefresh);
        ArgumentNullException.ThrowIfNull(captureKnownProcesses);
        _ = ownedProcess.Handle;
        int pid = ownedProcess.Id;
        DateTime startTime = ownedProcess.StartTime.ToUniversalTime();
        IntPtr hwnd = new(shell.Current.NativeWindowHandle);
        string run = Guid.NewGuid().ToString("N");

        void RequireOwner()
        {
            ownedProcess.Refresh();
            if (ownedProcess.HasExited || ownedProcess.StartTime.ToUniversalTime() != startTime ||
                hwnd == IntPtr.Zero || ownedProcess.MainWindowHandle != hwnd ||
                new IntPtr(shell.Current.NativeWindowHandle) != hwnd || shell.Current.ProcessId != pid ||
                GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out uint windowPid) == 0 ||
                windowPid != (uint)pid)
                throw new InvalidOperationException("Reload observation lost the original foreground shell/process.");
        }

        void CheckProcesses()
        {
            if (captureKnownProcesses().Count != 0)
                throw new InvalidOperationException("Passive reload requires zero known EDA processes at each checkpoint.");
        }

        void CheckPins()
        {
            RequireOwner();
            string imagePath = ownedProcess.MainModule?.FileName ??
                throw new InvalidOperationException("Cannot inspect owned apphost image path.");
            if (!Path.GetFullPath(imagePath).Equals(Path.GetFullPath(apphostPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Owned process image path differs from pinned apphost path.");
            RequirePin(imagePath, apphostSha256, "apphost");
            RequirePin(manifestPath, manifestSha256, "manifest");
            RequirePin(profilePath, profileSha256, "profile");
        }

        (int Width, int Height, uint Dpi) Viewport()
        {
            RequireOwner();
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi == 0 || !GetClientRect(hwnd, out NativeRect rect) ||
                rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                throw new InvalidOperationException("Cannot observe actual client size/DPI.");
            return (rect.Right - rect.Left, rect.Bottom - rect.Top, dpi);
        }

        var viewport = Viewport();
        void CheckViewport()
        {
            if (Viewport() != viewport)
                throw new InvalidOperationException("Client size or DPI changed during reload series.");
        }

        (long Revision, bool Loading) Observe()
        {
            CheckViewport();
            CheckProcesses();
            string[] labels = shell.FindAll(TreeScope.Descendants,
                new AndCondition(Automation.ControlViewCondition,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == pid)
                .Select(e => e.Current.Name).ToArray();
            string[] revisions = labels.Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).ToArray();
            if (revisions.Length != 1 ||
                !long.TryParse(revisions[0].AsSpan(Prefix.Length), NumberStyles.None,
                    CultureInfo.InvariantCulture, out long revision) || revision < 1 ||
                !labels.Contains(SampleTitle, StringComparer.Ordinal) ||
                !labels.Contains(Trust, StringComparer.Ordinal) ||
                labels.Any(n => n.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal) ||
                    n.StartsWith("REFUSED:", StringComparison.Ordinal) || n == "STALE"))
                throw new InvalidOperationException("Expected unambiguous admitted sample revision/trust without stale/refused labels.");
            return (revision, labels.Contains("Loading", StringComparer.Ordinal));
        }

        CheckPins();
        var initial = Observe();
        if (initial.Revision != 1 || initial.Loading)
            throw new InvalidOperationException("Benchmark requires a fresh admitted, idle Snapshot 1.");
        Emit(new { kind = "reload-benchmark-start", run, pid, startTime, os = Environment.OSVersion.ToString(),
            runtime = Environment.Version.ToString(), apphostSha256, manifestSha256, profileSha256,
            clientWidthPx = viewport.Width, clientHeightPx = viewport.Height, dpi = viewport.Dpi,
            warmupCount, sampleCount, observation = "UIA exact snapshot, sampled known-EDA checks",
            cache = "Uncontrolled; pin hashing outside timed interval may warm caches",
            memoryScope = "apphost endpoints and process lifetime peak; not tree or per-action peak" });

        List<double> samples = [];
        long current = initial.Revision;
        for (int i = 0; i < warmupCount + sampleCount; i++)
        {
            bool warmup = i < warmupCount;
            int index = warmup ? i + 1 : i - warmupCount + 1;
            long expected = checked(current + 1);
            string phase = "preflight";
            Stopwatch? timer = null;
            try
            {
                CheckPins();
                var before = Observe();
                if (before.Revision != current || before.Loading)
                    throw new InvalidOperationException("Reload benchmark baseline changed between samples.");
                ownedProcess.Refresh();
                long beforeWorkingSet = ownedProcess.WorkingSet64;
                long beforePrivate = ownedProcess.PrivateMemorySize64;
                phase = "reload";
                timer = Stopwatch.StartNew();
                invokeRefresh();
                bool observed = false;
                while (timer.Elapsed < ObservationLimit)
                {
                    var state = Observe();
                    if (state.Revision != current && state.Revision != expected)
                        throw new InvalidOperationException("Unexpected reload revision; possible supersession or duplicate admission.");
                    if (state.Revision == expected && !state.Loading && timer.Elapsed < ObservationLimit)
                    {
                        observed = true;
                        break;
                    }
                    Thread.Sleep(100);
                }
                timer.Stop();
                if (!observed)
                    throw new TimeoutException("Next admitted idle snapshot not observed within reload observation limit.");
                phase = "postflight";
                CheckViewport();
                CheckProcesses();
                ownedProcess.Refresh();
                long afterWorkingSet = ownedProcess.WorkingSet64;
                long afterPrivate = ownedProcess.PrivateMemorySize64;
                long lifetimePeak = ownedProcess.PeakWorkingSet64;
                CheckPins();
                var after = Observe();
                if (after.Revision != expected || after.Loading)
                    throw new InvalidOperationException("Reload snapshot changed during postflight.");
                Emit(new { kind = "reload-sample", run, warmup, index, fromRevision = current,
                    toRevision = expected, elapsedMs = timer.Elapsed.TotalMilliseconds,
                    beforeWorkingSet, afterWorkingSet, beforePrivate, afterPrivate,
                    lifetimePeakWorkingSet = lifetimePeak, observed = true });
                if (!warmup) samples.Add(timer.Elapsed.TotalMilliseconds);
                current = expected;
            }
            catch (Exception error)
            {
                timer?.Stop();
                Emit(new { kind = "reload-sample-failed", run, warmup, index, phase, fromRevision = current,
                    expectedRevision = expected, elapsedMs = timer?.Elapsed.TotalMilliseconds,
                    errorType = error.GetType().Name });
                throw; // no retry, fallback, partial summary or cleanup-as-success
            }
        }

        CheckPins();
        var final = Observe();
        if (final.Revision != current || final.Loading)
            throw new InvalidOperationException("Final observed snapshot no longer matches benchmark.");
        double[] sorted = samples.OrderBy(x => x).ToArray();
        double median = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
        double mean = sorted.Average();
        Emit(new { kind = "reload-observation-summary", run, n = sorted.Length, warmupCount,
            medianMs = median, p95NearestRankMs = sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1],
            populationVarianceMs2 = sorted.Average(x => (x - mean) * (x - mean)),
            minimumMs = sorted[0], maximumMs = sorted[^1],
            budget = "NotEvaluated", acceptance = "NotEstablished" });
        // Caller rechecks pins after orderly owned exit and retains raw log,
        // host/build/fixture identity, exact command and exit status. File hashes
        // are not mapped-image proof; visible snapshot is not artifact proof.
        // Cold startup/search/graph/waveform/capture bytes hashed/cancel drain,
        // OS-wide isolation and independent evidence remain separate.
    }

    private static void RequirePin(string path, string expected, string label)
    {
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new ArgumentException("Independently recorded SHA-256 required: " + label);
        using FileStream stream = File.OpenRead(path);
        string actual = Convert.ToHexString(SHA256.HashData(stream));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Reload benchmark pin mismatch: " + label);
    }

    private static void Emit<T>(T record) => Console.WriteLine(JsonSerializer.Serialize(record));

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
