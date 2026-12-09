using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5.5 D-only, small repository fixture. BASE owns the pinned Launch,
// explicit opt-in registration, orderly close and failure cleanup.
// Measure Overview -> HWIR on one admitted snapshot, not internal layout,
// rendering pixels, a cold cache, or large-graph/producer acceptance.
internal static class NativeHwirStageBenchmark
{
    private const string SampleTitle = "HybridCPU Studio examples — NOT VERIFIED";
    private const string Trust = "Structural only · not verified";
    private const string Artifact = "hwir-preview";
    private const string GraphFile = "scalar_addw.structural.hwir.json";
    private const string GraphSha = "a0fa18a8e88d61e81b57e9bee12f75da07a0a96d89e3aedaac46101f14b36d53";
    private const long GraphBytes = 797;
    private const string Node = "hwir:scalar:add32";
    private const string NodeButton = "HWIR Operation " + Node;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    internal static void Run(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string manifestPath, string manifestSha256,
        string profilePath, string profileSha256, int warmupCount, int sampleCount,
        Action openOverview, Action openHwir, Func<HashSet<string>> captureKnownProcesses)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !disposableAccountConfirmed)
            throw new InvalidOperationException("HWIR observation requires a confirmed dedicated interactive Windows desktop.");
        if (warmupCount is < 0 or > 10 || sampleCount is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(sampleCount), "Explicit 0–10 warmups and 1–100 samples required.");
        ArgumentNullException.ThrowIfNull(openOverview);
        ArgumentNullException.ThrowIfNull(openHwir);
        ArgumentNullException.ThrowIfNull(captureKnownProcesses);
        _ = ownedProcess.Handle;
        int pid = ownedProcess.Id;
        DateTime started = ownedProcess.StartTime.ToUniversalTime();
        IntPtr hwnd = new(shell.Current.NativeWindowHandle);
        string run = Guid.NewGuid().ToString("N");

        void RequireOwner()
        {
            ownedProcess.Refresh();
            if (ownedProcess.HasExited || ownedProcess.StartTime.ToUniversalTime() != started ||
                hwnd == IntPtr.Zero || ownedProcess.MainWindowHandle != hwnd ||
                new IntPtr(shell.Current.NativeWindowHandle) != hwnd || shell.Current.ProcessId != pid ||
                GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out uint windowPid) == 0 ||
                windowPid != (uint)pid)
                throw new InvalidOperationException("HWIR observation lost original foreground shell/process.");
            if (captureKnownProcesses().Count != 0)
                throw new InvalidOperationException("Passive HWIR requires zero known EDA processes at checkpoints.");
        }

        (int Width, int Height, uint Dpi) Viewport()
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi == 0 || !GetClientRect(hwnd, out NativeRect rect) ||
                rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                throw new InvalidOperationException("Cannot observe actual client size/DPI.");
            return (rect.Right - rect.Left, rect.Bottom - rect.Top, dpi);
        }

        void CheckPins()
        {
            RequireOwner();
            string image = ownedProcess.MainModule?.FileName ??
                throw new InvalidOperationException("Cannot inspect owned apphost image path.");
            if (!Path.GetFullPath(image).Equals(Path.GetFullPath(apphostPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Owned process image path differs from pinned apphost.");
            RequirePin(image, apphostSha256, "apphost");
            RequirePin(profilePath, profileSha256, "profile");
            CheckFixture(manifestPath, manifestSha256);
        }

        AutomationElement[] Find(AutomationElement root, ControlType type) =>
            root.FindAll(TreeScope.Descendants, new AndCondition(Automation.ControlViewCondition,
                new PropertyCondition(AutomationElement.ControlTypeProperty, type)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == pid).ToArray();

        AutomationElement? Unique(IEnumerable<AutomationElement> elements, string description)
        {
            AutomationElement[] matches = elements.Take(2).ToArray();
            if (matches.Length > 1)
                throw new InvalidOperationException("Ambiguous native control: " + description);
            return matches.SingleOrDefault();
        }

        string[] Labels() => Find(shell, ControlType.Text).Select(e => e.Current.Name).ToArray();

        bool SampleCurrent(string[] labels)
        {
            if (labels.Any(n => n.StartsWith("REFUSED:", StringComparison.Ordinal) ||
                n.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal) || n == "STALE"))
                throw new InvalidOperationException("Refused or stale snapshot during passive stage observation.");
            string[] revisions = labels.Where(n => n.StartsWith("Snapshot ", StringComparison.Ordinal)).ToArray();
            if (revisions.Length > 1 || revisions.Length == 1 && revisions[0] != "Snapshot 1")
                throw new InvalidOperationException("Expected unambiguous original Snapshot 1.");
            return revisions.Length == 1 && labels.Contains(SampleTitle, StringComparer.Ordinal) &&
                labels.Contains(Trust, StringComparer.Ordinal) && !labels.Contains("Loading", StringComparer.Ordinal);
        }

        bool SelectedTab(string expected)
        {
            AutomationElement? tabs = Unique(Find(shell, ControlType.Tab).Where(e =>
                e.Current.Name == "Engineering document tabs"), "Engineering document tabs");
            if (tabs is null) return false;
            AutomationElement[] selected = Find(tabs, ControlType.TabItem).Where(e =>
                e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern) &&
                ((SelectionItemPattern)pattern).Current.IsSelected).ToArray();
            return selected.Length == 1 && selected[0].Current.Name == expected;
        }

        AutomationElement? GraphNode() => Unique(Find(shell, ControlType.Button).Where(e =>
            e.Current.Name == NodeButton || e.Current.Name == NodeButton + ", selected"), NodeButton);

        bool GraphReady()
        {
            string[] labels = Labels();
            if (!SampleCurrent(labels) || !SelectedTab("HWIR")) return false;
            if (labels.Any(n => n is "Graph rejected" or "Projection rejected" or "HWIR unavailable"))
                throw new InvalidOperationException("HWIR view rejected the admitted sample.");
            AutomationElement? node = GraphNode();
            return labels.Contains("StructuralOnly · Unqualified", StringComparer.Ordinal) &&
                labels.Contains("STRUCTURAL · UNQUALIFIED", StringComparer.Ordinal) &&
                node is not null && node.Current.IsEnabled && !node.Current.IsOffscreen;
        }

        void WaitFor(Func<bool> observation, string description)
        {
            Stopwatch wait = Stopwatch.StartNew();
            while (wait.Elapsed < Limit)
            {
                RequireOwner();
                try { if (observation() && wait.Elapsed < Limit) return; }
                catch (ElementNotAvailableException) { }
                catch (COMException) { }
                Thread.Sleep(100);
            }
            throw new TimeoutException("Native HWIR observation not established: " + description);
        }

        CheckPins();
        var viewport = Viewport();
        void CheckViewport()
        {
            if (Viewport() != viewport)
                throw new InvalidOperationException("Client size or DPI changed during HWIR series.");
        }
        bool OverviewReady() => SampleCurrent(Labels()) && SelectedTab("Project Overview") &&
            (GraphNode() is not { } graph || graph.Current.IsOffscreen);
        WaitFor(OverviewReady, "initial idle Overview without visible graph");
        Emit(new { kind = "hwir-stage-benchmark-start", run, pid, started, os = Environment.OSVersion.ToString(),
            runtime = Environment.Version.ToString(), apphostSha256, manifestSha256, profileSha256,
            projectId = "hybridcpu-studio-examples", revision = 1, artifactId = Artifact,
            graphSha256 = GraphSha, graphBytes = GraphBytes, nodeId = Node,
            clientWidthPx = viewport.Width, clientHeightPx = viewport.Height, dpi = viewport.Dpi,
            warmupCount, sampleCount, scope = "passive Overview to visible native HWIR graph node; UIA observation",
            cache = "Uncontrolled; revisit, not guaranteed reindex or cold view" });

        List<double> samples = [];
        for (int i = 0; i < warmupCount + sampleCount; i++)
        {
            bool warmup = i < warmupCount;
            int index = warmup ? i + 1 : i - warmupCount + 1;
            string phase = "preflight";
            Stopwatch? timer = null;
            try
            {
                CheckPins();
                CheckViewport();
                if (!OverviewReady())
                    throw new InvalidOperationException("Overview baseline changed before stage navigation.");
                ownedProcess.Refresh();
                long beforeWorkingSet = ownedProcess.WorkingSet64;
                long beforePrivate = ownedProcess.PrivateMemorySize64;

                phase = "open-hwir";
                timer = Stopwatch.StartNew();
                openHwir(); // existing passive Stages > 03 · HWIR menu action
                double menuReturnedMs = timer.Elapsed.TotalMilliseconds;
                WaitFor(GraphReady, "active HWIR tab and visible exact graph node");
                timer.Stop();
                double readyMs = timer.Elapsed.TotalMilliseconds;
                RequireOwner();
                CheckViewport();
                ownedProcess.Refresh();
                long afterWorkingSet = ownedProcess.WorkingSet64;
                long afterPrivate = ownedProcess.PrivateMemorySize64;
                long lifetimePeak = ownedProcess.PeakWorkingSet64;

                // Verify the identity of the observed graph after timing. This
                // is a separate checkpoint, not part of graph-ready latency.
                phase = "inspect-exact-graph";
                AutomationElement button = GraphNode() ??
                    throw new InvalidOperationException("Exact graph node disappeared before inspection.");
                RequireOwner();
                if (!GraphReady() || !button.Current.IsEnabled || button.Current.IsOffscreen ||
                    !button.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke) ||
                    GraphNode() is not { } live || !button.GetRuntimeId().SequenceEqual(live.GetRuntimeId()))
                    throw new InvalidOperationException("Graph node changed before inspection.");
                ((InvokePattern)invoke).Invoke();
                bool ExactIdentity()
                {
                    if (!GraphReady()) return false;
                    string[] labels = Labels();
                    return GraphNode()?.Current.Name == NodeButton + ", selected" &&
                        labels.Contains("Graph Inspector", StringComparer.Ordinal) &&
                        labels.Contains("ID: " + Node, StringComparer.Ordinal) &&
                        labels.Contains("Artifact: " + Artifact, StringComparer.Ordinal) &&
                        labels.Contains("Graph top ID: module:scalar", StringComparer.Ordinal) &&
                        labels.Contains("SHA-256: " + GraphSha, StringComparer.Ordinal);
                }
                WaitFor(ExactIdentity, "selected graph inspector node/artifact/top/SHA");
                CheckPins();
                CheckViewport();
                if (!ExactIdentity())
                    throw new InvalidOperationException("Exact graph identity changed during validation.");

                phase = "return-overview";
                openOverview(); // existing passive File > Project Overview
                WaitFor(OverviewReady, "return to same accepted Overview");
                CheckPins();
                CheckViewport();
                Emit(new { kind = "hwir-stage-sample", run, warmup, index, visit = i + 1,
                    menuReturnedMs, readyMs, beforeWorkingSet, afterWorkingSet,
                    beforePrivate, afterPrivate, lifetimePeakWorkingSetAtReady = lifetimePeak,
                    graphIdentityObserved = true, revision = 1 });
                if (!warmup) samples.Add(readyMs);
            }
            catch (Exception error)
            {
                timer?.Stop();
                Emit(new { kind = "hwir-stage-sample-failed", run, warmup, index, phase,
                    elapsedToReadyOrFailureMs = timer?.Elapsed.TotalMilliseconds, errorType = error.GetType().Name });
                throw; // no retry, fallback, partial summary, or cleanup-as-success
            }
        }

        CheckPins();
        CheckViewport();
        if (!OverviewReady())
            throw new InvalidOperationException("Final Overview identity no longer observed.");
        double[] sorted = samples.OrderBy(x => x).ToArray();
        double mean = sorted.Average();
        Emit(new { kind = "hwir-stage-observation-summary", run, n = sorted.Length, warmupCount,
            medianMs = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2,
            p95NearestRankMs = sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1],
            populationVarianceMs2 = sorted.Average(x => (x - mean) * (x - mean)),
            minimumMs = sorted[0], maximumMs = sorted[^1],
            budget = "NotEvaluated", acceptance = "NotEstablished" });
        // Caller still owns orderly zero-exit close, post-close pins, raw log
        // and host/build receipt. No paint, UI responsiveness, full graph,
        // continuous process isolation, RTL/VCD or release claim.
    }

    private static void CheckFixture(string manifestPath, string expected)
    {
        string path = Path.GetFullPath(manifestPath);
        if (!Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase) ||
            expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new ArgumentException("Independently pinned repository sample manifest required.");
        using FileStream stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 65536)
            throw new InvalidDataException("Unexpected bounded manifest length.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 ||
            !Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Manifest pin mismatch.");
        using JsonDocument document = JsonDocument.Parse(bytes);
        JsonElement root = document.RootElement;
        if (root.GetProperty("schemaVersion").GetString() != "cwstudio.project/v1" ||
            root.GetProperty("projectId").GetString() != "hybridcpu-studio-examples" ||
            root.GetProperty("title").GetString() != SampleTitle ||
            root.GetProperty("defaultGraphArtifactId").GetString() != Artifact)
            throw new InvalidDataException("Wrong sample project identity.");
        JsonElement[] graph = root.GetProperty("artifacts").EnumerateArray().Where(a =>
            a.GetProperty("id").GetString() == Artifact).Take(2).ToArray();
        if (graph.Length != 1 || graph[0].GetProperty("kind").GetString() != "hardwareIr" ||
            graph[0].GetProperty("relativePath").GetString() != GraphFile ||
            graph[0].GetProperty("byteLength").GetInt64() != GraphBytes ||
            graph[0].GetProperty("sha256").GetString() != GraphSha)
            throw new InvalidDataException("Wrong exact manifest graph identity.");
        using FileStream graphStream = File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!, GraphFile));
        if (graphStream.Length != GraphBytes ||
            !Convert.ToHexString(SHA256.HashData(graphStream)).Equals(GraphSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Graph byte pin mismatch.");
    }

    private static void RequirePin(string path, string expected, string label)
    {
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new ArgumentException("Independently recorded SHA-256 required: " + label);
        using FileStream stream = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("HWIR benchmark pin mismatch: " + label);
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
