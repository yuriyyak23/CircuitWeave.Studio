using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5.5 / V2-UX2, D-only. Two independent passive stage observations, using
// BASE-owned pinned Launch, menu callbacks and orderly close. No new runner.
// English repository sample, wide viewport; unsupported UIA patterns fail,
// not a fallback or proof of rendering, simulation, equivalence or OS isolation.
internal static class NativeRtlWaveformStageBenchmark
{
    private const string Title = "HybridCPU Studio examples — NOT VERIFIED";
    private const string Trust = "Structural only · not verified";
    private const string RtlId = "scalar_addw.sample.sv";
    private const string RtlSha = "dda2da1cf022c84a18c56ba05dbb85dfbcb8372acb9110c3537878133d3f4ed4";
    private const string WaveId = "wave-demo";
    private const string WaveFile = "scalar_addw.sample.vcd";
    private const string WaveSha = "6a05c4fd9b470ecd35932a7f3176dc7b9c0fe51f9131a452acc0680fb205da0b";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    internal static void RunRtl(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string manifestPath, string manifestSha256,
        string profilePath, string profileSha256, int warmupCount, int sampleCount,
        Action openOverview, Action openRtl, Func<HashSet<string>> captureKnownProcesses) =>
        Run(shell, ownedProcess, disposableAccountConfirmed, apphostPath, apphostSha256, manifestPath,
            manifestSha256, profilePath, profileSha256, warmupCount, sampleCount, openOverview, openRtl,
            captureKnownProcesses, true);

    internal static void RunWaveform(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string manifestPath, string manifestSha256,
        string profilePath, string profileSha256, int warmupCount, int sampleCount,
        Action openOverview, Action openSimulation, Func<HashSet<string>> captureKnownProcesses) =>
        Run(shell, ownedProcess, disposableAccountConfirmed, apphostPath, apphostSha256, manifestPath,
            manifestSha256, profilePath, profileSha256, warmupCount, sampleCount, openOverview, openSimulation,
            captureKnownProcesses, false);

    private static void Run(AutomationElement shell, Process ownedProcess, bool confirmed,
        string apphostPath, string apphostSha, string manifestPath, string manifestSha,
        string profilePath, string profileSha, int warmups, int count,
        Action openOverview, Action openStage, Func<HashSet<string>> captureKnownProcesses, bool rtl)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !confirmed)
            throw new InvalidOperationException("Confirmed dedicated interactive Windows desktop required.");
        if (warmups is < 0 or > 10 || count is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(count), "Explicit 0–10 warmups and 1–100 samples required.");
        ArgumentNullException.ThrowIfNull(openOverview);
        ArgumentNullException.ThrowIfNull(openStage);
        ArgumentNullException.ThrowIfNull(captureKnownProcesses);
        _ = ownedProcess.Handle;
        int pid = ownedProcess.Id;
        DateTime started = ownedProcess.StartTime.ToUniversalTime();
        IntPtr hwnd = new(shell.Current.NativeWindowHandle);
        string run = Guid.NewGuid().ToString("N");
        string stage = rtl ? "SystemVerilog" : "Simulation";
        string artifact = rtl ? RtlId : WaveId;
        string digest = rtl ? RtlSha : WaveSha;
        long bytes = rtl ? 262 : 404;
        string file = rtl ? RtlId : WaveFile;

        void Owner()
        {
            ownedProcess.Refresh();
            if (ownedProcess.HasExited || ownedProcess.StartTime.ToUniversalTime() != started ||
                hwnd == IntPtr.Zero || ownedProcess.MainWindowHandle != hwnd ||
                new IntPtr(shell.Current.NativeWindowHandle) != hwnd || shell.Current.ProcessId != pid ||
                GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out uint windowPid) == 0 ||
                windowPid != (uint)pid)
                throw new InvalidOperationException("Lost original foreground shell/process.");
            if (captureKnownProcesses().Count != 0)
                throw new InvalidOperationException("Passive observation requires zero known EDA processes at checkpoints.");
        }

        (int Width, int Height, uint Dpi) Viewport()
        {
            Owner();
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi == 0 || !GetClientRect(hwnd, out NativeRect rect) ||
                rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                throw new InvalidOperationException("Cannot observe actual client size/DPI.");
            return (rect.Right - rect.Left, rect.Bottom - rect.Top, dpi);
        }
        var viewport = Viewport();
        void CheckViewport()
        {
            if (Viewport() != viewport) throw new InvalidOperationException("Client size/DPI changed.");
        }

        void Pins()
        {
            CheckViewport();
            string image = ownedProcess.MainModule?.FileName ??
                throw new InvalidOperationException("Cannot inspect owned apphost image.");
            if (!Path.GetFullPath(image).Equals(Path.GetFullPath(apphostPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Owned image differs from pinned apphost.");
            Pin(image, apphostSha);
            Pin(profilePath, profileSha);
            string manifest = Path.GetFullPath(manifestPath);
            if (!Path.GetFileName(manifest).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected exact repository sample manifest.");
            using FileStream stream = File.OpenRead(manifest);
            if (stream.Length is <= 0 or > 65536) throw new InvalidDataException("Unexpected manifest size.");
            byte[] raw = new byte[checked((int)stream.Length)];
            stream.ReadExactly(raw);
            if (stream.ReadByte() != -1 || !Matches(SHA256.HashData(raw), manifestSha))
                throw new InvalidDataException("Manifest pin mismatch.");
            using JsonDocument doc = JsonDocument.Parse(raw);
            JsonElement root = doc.RootElement;
            if (root.GetProperty("schemaVersion").GetString() != "cwstudio.project/v1" ||
                root.GetProperty("projectId").GetString() != "hybridcpu-studio-examples" ||
                root.GetProperty("title").GetString() != Title)
                throw new InvalidDataException("Wrong sample identity.");
            JsonElement[] rows = root.GetProperty("artifacts").EnumerateArray()
                .Where(a => a.GetProperty("id").GetString() == artifact).Take(2).ToArray();
            if (rows.Length != 1 || rows[0].GetProperty("kind").GetString() !=
                (rtl ? "systemVerilog" : "vcdWaveform") ||
                rows[0].GetProperty("relativePath").GetString() != file ||
                rows[0].GetProperty("sha256").GetString() != digest ||
                rows[0].GetProperty("byteLength").GetInt64() != bytes)
                throw new InvalidDataException("Wrong exact stage artifact declaration.");
            Pin(Path.Combine(Path.GetDirectoryName(manifest)!, file), digest, bytes);
        }

        AutomationElement[] Find(AutomationElement root, ControlType? type = null) =>
            root.FindAll(TreeScope.Descendants, type is null ? Automation.ControlViewCondition :
                new AndCondition(Automation.ControlViewCondition,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, type)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == pid).ToArray();
        AutomationElement? Unique(IEnumerable<AutomationElement> items, string name)
        {
            AutomationElement[] matches = items.Take(2).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("Ambiguous native control: " + name);
            return matches.SingleOrDefault();
        }
        string[] Labels() => Find(shell, ControlType.Text).Select(e => e.Current.Name).ToArray();
        bool Current(string[] labels)
        {
            if (labels.Any(n => n == "STALE" || n.StartsWith("REFUSED:", StringComparison.Ordinal) ||
                n.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal)))
                throw new InvalidOperationException("Stale or refused snapshot.");
            string[] revisions = labels.Where(n => n.StartsWith("Snapshot ", StringComparison.Ordinal)).ToArray();
            if (revisions.Length > 1 || revisions.Length == 1 && revisions[0] != "Snapshot 1")
                throw new InvalidOperationException("Expected exact original Snapshot 1.");
            return revisions.Length == 1 && labels.Contains(Title) && labels.Contains(Trust) &&
                !labels.Contains("Loading");
        }
        bool Tab(string name)
        {
            AutomationElement? tabs = Unique(Find(shell, ControlType.Tab).Where(e =>
                e.Current.Name == "Engineering document tabs"), "document tabs");
            if (tabs is null) return false;
            AutomationElement[] selected = Find(tabs, ControlType.TabItem).Where(e =>
                e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern) &&
                ((SelectionItemPattern)pattern).Current.IsSelected).ToArray();
            return selected.Length == 1 && selected[0].Current.Name == name;
        }
        AutomationElement? Button(string name) => Unique(Find(shell, ControlType.Button)
            .Where(e => e.Current.Name == name), name);
        AutomationElement? Code() => Unique(Find(shell).Where(e =>
            e.Current.Name is "Read-only selectable RTL text" or
                "Read-only selectable RTL text. Use native selection and Ctrl+C."), "RTL text");
        AutomationElement? Signal() => Button("Inspect exact signal scalar_addw.clk");
        static bool Visible(AutomationElement? e) => e is not null && e.Current.IsEnabled && !e.Current.IsOffscreen;
        bool Overview() => Current(Labels()) && Tab("Project Overview") && !Visible(rtl ? Code() : Signal());

        bool Ready()
        {
            string[] labels = Labels();
            if (!Current(labels) || !Tab(stage)) return false;
            if (rtl)
            {
                return labels.Contains("Candidate · Unqualified · proof NotRun") &&
                    Visible(Button("Select RTL artifact " + RtlId + " selected")) && Visible(Code());
            }
            return labels.Contains("Sample VCD · demonstration only · raw ticks unless indexed timescale is SHA-checked") &&
                labels.Contains("Preview, no timebase") && Visible(Signal()) &&
                Visible(Button("Read SHA-checked VCD index; starts no simulator"));
        }

        void Wait(Func<bool> observation, string description)
        {
            Stopwatch wait = Stopwatch.StartNew();
            while (wait.Elapsed < Limit)
            {
                CheckViewport();
                try { if (observation() && wait.Elapsed < Limit) return; }
                catch (ElementNotAvailableException) { }
                catch (COMException) { }
                Thread.Sleep(100);
            }
            throw new TimeoutException("Native observation not established: " + description);
        }

        void Invoke(string name)
        {
            Wait(() => Visible(Button(name)), name);
            CheckViewport();
            AutomationElement button = Button(name) ?? throw new InvalidOperationException("Missing " + name);
            if (!Visible(button) || !button.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern))
                throw new InvalidOperationException("Unavailable InvokePattern: " + name);
            ((InvokePattern)pattern).Invoke();
        }

        void ValidateRtl()
        {
            AutomationElement code = Code() ?? throw new InvalidOperationException("RTL code unavailable.");
            string decoded;
            if (code.TryGetCurrentPattern(ValuePattern.Pattern, out object value))
            {
                ValuePattern.ValuePatternInformation state = ((ValuePattern)value).Current;
                if (!state.IsReadOnly) throw new InvalidOperationException("Published RTL exposes editable value.");
                decoded = state.Value;
            }
            else if (code.TryGetCurrentPattern(TextPattern.Pattern, out object text))
                decoded = ((TextPattern)text).DocumentRange.GetText(4096);
            else throw new InvalidOperationException("No readable UIA text pattern; no source-content observation.");
            if (!decoded.Contains("module scalar_addw_preview(", StringComparison.Ordinal) ||
                !decoded.Contains("assign sum = a + b;", StringComparison.Ordinal) ||
                !decoded.Contains("endmodule", StringComparison.Ordinal))
                throw new InvalidOperationException("Expected decoded sample RTL markers not observed.");
            bool opened = !Labels().Contains("EXACT IDENTITY");
            if (opened) Invoke("Toggle RTL provenance inspector");
            Wait(() =>
            {
                string[] labels = Labels();
                return Current(labels) && Tab(stage) && labels.Contains("EXACT IDENTITY") &&
                    labels.Contains("Inspected SHA-256") && labels.Contains(digest) &&
                    labels.Contains("Artifact") && labels.Contains(artifact) &&
                    labels.Contains("Bytes") && labels.Contains("262") &&
                    labels.Contains("Mapping: Unmapped — no accepted exact relation");
            }, "RTL inspector artifact/byte count/SHA and unmapped status");
            if (opened)
            {
                Invoke("Toggle RTL provenance inspector");
                Wait(() => !Labels().Contains("EXACT IDENTITY"), "restore closed RTL inspector");
            }
        }

        void ValidateWaveform()
        {
            // Preview only: do not index, export, or start a simulator.
            Invoke("Inspect exact signal scalar_addw.clk");
            Wait(() => Labels().Any(n => n.StartsWith("Signal scalar_addw.clk · code=! · width=1 · value@", StringComparison.Ordinal)),
                "selected exact clock identity");
            string details = "Project hybridcpu-studio-examples · Artifact " + artifact +
                " · SHA-256 " + digest + " · bytes 404";
            bool expandedByTest = false;
            bool openedDetails = false;
            if (!Labels().Contains(details))
            {
                AutomationElement expander = Unique(Find(shell).Where(e =>
                    e.Current.Name == "Transitions, range and export" &&
                    e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out _)), "waveform expander") ??
                    throw new InvalidOperationException("Waveform expander UIA pattern unavailable.");
                if (!expander.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object pattern))
                    throw new InvalidOperationException("Waveform expander changed.");
                var expansion = (ExpandCollapsePattern)pattern;
                if (expansion.Current.ExpandCollapseState == ExpandCollapseState.Collapsed)
                {
                    CheckViewport();
                    expansion.Expand();
                    expandedByTest = true;
                }
                Wait(() => Button("Details / provenance") is not null || Button("Hide details") is not null,
                    "waveform provenance controls");
                if (Button("Details / provenance") is not null)
                {
                    Invoke("Details / provenance");
                    openedDetails = true;
                }
                Wait(() => Labels().Contains(details), "waveform exact provenance");
                if (openedDetails)
                {
                    Invoke("Hide details");
                    Wait(() => !Labels().Contains(details), "restore hidden waveform details");
                }
                if (expandedByTest)
                {
                    CheckViewport();
                    expansion.Collapse();
                    Wait(() => expansion.Current.ExpandCollapseState == ExpandCollapseState.Collapsed,
                        "restore collapsed waveform expander");
                }
            }
        }

        Pins();
        Wait(Overview, "initial idle Overview");
        Emit(new { kind = "stage-benchmark-start", run, stage, pid, started, apphostSha256 = apphostSha,
            manifestSha256 = manifestSha, profileSha256 = profileSha, artifactId = artifact, sha256 = digest,
            byteLength = bytes, clientWidthPx = viewport.Width, clientHeightPx = viewport.Height, dpi = viewport.Dpi,
            os = Environment.OSVersion.ToString(), runtime = Environment.Version.ToString(),
            warmupCount = warmups, sampleCount = count, cache = "Uncontrolled revisit; not cold cache",
            scope = rtl ? "visible RTL UIA code and separate provenance/markers" :
                "visible waveform preview clock control and separate provenance; no index or simulator" });
        List<double> samples = [];
        for (int i = 0; i < warmups + count; i++)
        {
            bool warmup = i < warmups;
            int index = warmup ? i + 1 : i - warmups + 1;
            string phase = "preflight";
            Stopwatch? timer = null;
            try
            {
                Pins();
                if (!Overview()) throw new InvalidOperationException("Overview baseline changed.");
                ownedProcess.Refresh();
                long beforeWorkingSet = ownedProcess.WorkingSet64;
                long beforePrivate = ownedProcess.PrivateMemorySize64;
                phase = "stage-ready";
                timer = Stopwatch.StartNew();
                openStage();
                double menuMs = timer.Elapsed.TotalMilliseconds;
                Wait(Ready, "actual stage selected with visible sample control");
                timer.Stop();
                double readyMs = timer.Elapsed.TotalMilliseconds;
                CheckViewport();
                ownedProcess.Refresh();
                long afterWorkingSet = ownedProcess.WorkingSet64;
                long afterPrivate = ownedProcess.PrivateMemorySize64;
                long lifetimePeak = ownedProcess.PeakWorkingSet64;
                phase = "provenance";
                if (rtl) ValidateRtl(); else ValidateWaveform();
                Pins();
                Wait(Ready, "same stage readiness after provenance inspection");
                phase = "return-overview";
                openOverview();
                Wait(Overview, "same accepted Overview");
                Pins();
                Emit(new { kind = "stage-sample", run, stage, warmup, index, menuMs, readyMs,
                    beforeWorkingSet, afterWorkingSet, beforePrivate, afterPrivate,
                    lifetimePeakWorkingSetAtReady = lifetimePeak, provenanceObserved = true, revision = 1 });
                if (!warmup) samples.Add(readyMs);
            }
            catch (Exception error)
            {
                timer?.Stop();
                Emit(new { kind = "stage-sample-failed", run, stage, warmup, index, phase,
                    elapsedToReadyOrFailureMs = timer?.Elapsed.TotalMilliseconds, errorType = error.GetType().Name });
                throw;
            }
        }
        Pins();
        if (!Overview()) throw new InvalidOperationException("Final Overview identity changed.");
        double[] sorted = samples.OrderBy(x => x).ToArray();
        double mean = sorted.Average();
        Emit(new { kind = "stage-observation-summary", run, stage, n = sorted.Length, warmupCount = warmups,
            medianMs = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2,
            p95NearestRankMs = sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1],
            populationVarianceMs2 = sorted.Average(x => (x - mean) * (x - mean)),
            minimumMs = sorted[0], maximumMs = sorted[^1], budget = "NotEvaluated", acceptance = "NotEstablished" });
        // BASE caller still owes orderly exit 0, post-close pins, process checkpoint and raw receipt.
    }

    private static bool Matches(byte[] hash, string expected) =>
        expected.Length == 64 && expected.All(Uri.IsHexDigit) &&
        Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase);

    private static void Pin(string path, string expected, long? size = null)
    {
        using FileStream stream = File.OpenRead(path);
        if ((size is long exact && stream.Length != exact) ||
            !Matches(SHA256.HashData(stream), expected))
            throw new InvalidDataException("Pinned file identity mismatch.");
    }

    private static void Emit<T>(T record) => Console.WriteLine(JsonSerializer.Serialize(record));
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
}
