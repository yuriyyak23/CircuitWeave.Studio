using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5 / V2-UX1 / V2-NATIVE-01, D-only. Independent explicit cases.
// Existing BASE pinned Launch, menu callbacks and orderly cleanup only.
// No new runner, launch consent, artifact editing or active tool action.
internal static class NativeShellContextScenario
{
    private const string Title = "HybridCPU Studio examples — NOT VERIFIED";
    private const string Trust = "Structural only · not verified";
    private const string Add = "hwir:scalar:add32";
    private const string Extend = "hwir:scalar:sext";
    private const string GraphSha = "a0fa18a8e88d61e81b57e9bee12f75da07a0a96d89e3aedaac46101f14b36d53";
    private const string NoInspector = "No object inspector for this stage. Published HWIR selection is not a selection in another stage.";
    private static readonly string[] Stages = ["C# Sources", "Bindings & IP", "HWIR", "Optimization",
        "SystemVerilog", "Simulation", "Verification", "Physical Design"];
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    internal static void RunExplorer(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string manifestPath, string manifestSha256,
        string profilePath, string profileSha256, Action closeActive,
        Func<HashSet<string>> captureKnownProcesses)
    {
        ArgumentNullException.ThrowIfNull(closeActive);
        var probe = new Observation(shell, ownedProcess, disposableAccountConfirmed, apphostPath,
            apphostSha256, manifestPath, manifestSha256, profilePath, profileSha256, captureKnownProcesses);
        probe.Pins(checkGraph: true);
        probe.Wait(() => probe.Tab("Project Overview") && probe.Labels().Contains("PROJECT EXPLORER") &&
            probe.Labels().Contains(NoInspector), "wide Overview with Explorer and Inspector");
        if (probe.Tabs().Length != 1)
            throw new InvalidOperationException("Fresh Overview-only document baseline required.");

        // Actual Explorer stage buttons, not a model-only open or callback.
        for (int i = 0; i < Stages.Length; i++)
        {
            string stage = Stages[i];
            probe.Invoke($"{i + 1:00}  {stage}");
            probe.Wait(() => probe.Tab(stage) && probe.Tabs().Length == i + 2 &&
                Stages.Take(i + 1).All(s => probe.Tabs().Count(t => t == s) == 1),
                "stage selected with retained unique document tabs: " + stage);
            probe.Pins(checkGraph: true);
        }
        probe.SelectTab("HWIR");
        probe.Wait(() => probe.Tab("HWIR") && probe.Labels().Contains("INSPECTOR · HWIR") &&
            probe.Button("Select published node " + Add) is not null &&
            probe.Button("Select published node " + Extend) is not null, "HWIR Explorer node inventory");
        if (probe.Edit("Search published graph nodes").Current.Value != "")
            throw new InvalidOperationException("Fresh Explorer query required.");

        void Filter(string query, string? exactNode)
        {
            probe.SetEdit("Search published graph nodes", query);
            probe.Invoke("Apply Explorer node search");
            probe.Wait(() => probe.Tab("HWIR") &&
                probe.Edit("Search published graph nodes").Current.Value == query &&
                (exactNode is null
                    ? probe.Labels().Contains("No unique published nodes match.") && probe.NodeButtons().Length == 0
                    : probe.Labels().Contains("1 matches · page 1/1") &&
                      probe.NodeButtons().SequenceEqual(new[] { "Select published node " + exactNode })),
                "exact Explorer filter: " + query);
        }

        void Inspect(string id, string other)
        {
            probe.Invoke("Select published node " + id);
            probe.Wait(() =>
            {
                string[] labels = probe.Labels();
                return probe.Tab("HWIR") && labels.Contains("INSPECTOR · HWIR") &&
                    labels.Count(n => n == "Node ID: " + id) == 1 &&
                    !labels.Contains("Node ID: " + other) &&
                    labels.Contains("Source map: Unmapped · missing/ambiguous digest-bound association; navigation blocked.") &&
                    labels.Contains("F12 Blocked: no unique digest-pinned source-map/default graph/location.") &&
                    labels.Any(n => n.StartsWith("Trust: ", StringComparison.Ordinal) &&
                        n.EndsWith(" · independent proof: NotRun", StringComparison.Ordinal));
            }, "exact outer Inspector identity and negative map: " + id);
            probe.Pins(checkGraph: true);
        }

        Filter(Add, Add);
        Inspect(Add, Extend);
        Filter("qa-no-node-match-7dc49f9d1c5b", null);
        // Filtering is presentation only, not a selection mutation.
        probe.Wait(() => probe.Labels().Contains("Node ID: " + Add), "filter did not mutate selected node");
        Filter(Extend, Extend);
        Inspect(Extend, Add);
        probe.Invoke("Clear Explorer node search");
        probe.Wait(() => probe.Edit("Search published graph nodes").Current.Value == "" &&
            probe.Button("Select published node " + Add) is not null &&
            probe.Button("Select published node " + Extend) is not null, "clear restores exact node controls");
        Inspect(Add, Extend);

        // A stage change removes the graph scope and graph-only Inspector facts.
        probe.SelectTab("Project Overview");
        probe.Wait(() => probe.Tab("Project Overview") && probe.Labels().Contains(NoInspector) &&
            !probe.Labels().Any(n => n.StartsWith("Node ID: ", StringComparison.Ordinal)) &&
            probe.NodeButtons().Length == 0, "HWIR facts not projected in Overview");
        probe.SelectTab("HWIR");
        probe.Wait(() => probe.Tab("HWIR") && probe.Button("Select published node " + Extend) is not null,
            "return to current HWIR inventory");
        Inspect(Extend, Add);
        probe.Owner();
        closeActive(); // existing Window > Close active document, never close the process
        probe.Wait(() => !probe.Tabs().Contains("HWIR") && probe.Tabs().Contains("Project Overview") &&
            probe.Tabs().Length == Stages.Length, "only active HWIR document closed");
        probe.Invoke("03  HWIR");
        probe.Wait(() => probe.Tab("HWIR") && probe.Tabs().Length == Stages.Length + 1 &&
            probe.Tabs().Count(t => t == "HWIR") == 1, "reopen exact stage without duplicate tab");
        probe.SelectTab("Project Overview");
        probe.Wait(() => probe.Tab("Project Overview") && probe.Labels().Contains(NoInspector),
            "final Overview");
        probe.Pins(checkGraph: true);
        probe.Emit(new { kind = "native-shell-context-observation", stages = Stages.Length,
            explorerFilter = "positive/empty/clear", inspector = "A-B-A and stage isolation",
            tabCloseReopen = true, revision = 1, acceptance = "NotEstablished" });
        // Not a test of focus traversal, rapid A/B publication replacement,
        // full layout, narrow panes, or artifact tab split/pinning.
    }

    internal static void RunOutput(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string manifestPath, string manifestSha256,
        string profilePath, string profileSha256, int expectedDiagnosticCount,
        Action toggleOutput, Func<HashSet<string>> captureKnownProcesses)
    {
        ArgumentNullException.ThrowIfNull(toggleOutput);
        if (expectedDiagnosticCount < 0 || expectedDiagnosticCount > 20_000)
            throw new ArgumentOutOfRangeException(nameof(expectedDiagnosticCount));
        var probe = new Observation(shell, ownedProcess, disposableAccountConfirmed, apphostPath,
            apphostSha256, manifestPath, manifestSha256, profilePath, profileSha256, captureKnownProcesses);
        probe.Pins(checkGraph: false);
        string total = "Published snapshot diagnostics: " + expectedDiagnosticCount;
        probe.Wait(() => probe.Tab("Project Overview") && probe.Labels().Contains("OUTPUT / DIAGNOSTICS") &&
            probe.Labels().Contains(total), "visible Output baseline independently expected diagnostic count");
        if (probe.Edit("Search published diagnostics").Current.Value != "")
            throw new InvalidOperationException("Fresh unfiltered Output baseline required.");
        const string noMatch = "qa-no-diagnostic-match-7dc49f9d1c5b";
        probe.SetEdit("Search published diagnostics", noMatch);
        probe.Invoke("Find");
        string filtered = "Matches in scanned text: 0 · Scanned " + expectedDiagnosticCount + "/" + expectedDiagnosticCount;
        probe.Wait(() =>
        {
            string[] labels = probe.Labels();
            return probe.Tab("Project Overview") && labels.Contains(filtered) &&
                labels.Contains("No rows in this page.") &&
                !labels.Contains("Search incomplete: row/character budget or long entries.") &&
                !labels.Contains(total);
        }, "complete negative diagnostic search");
        probe.Invoke("Clear");
        probe.Wait(() => probe.Edit("Search published diagnostics").Current.Value == "" &&
            probe.Labels().Contains(total) && !probe.Labels().Contains(filtered), "unfiltered diagnostics restored");

        probe.Owner();
        toggleOutput();
        probe.Wait(() => probe.Tab("Project Overview") && !probe.Labels().Contains("OUTPUT / DIAGNOSTICS") &&
            probe.Find(ControlType.Edit, "Search published diagnostics").Length == 0, "Output unmounted");
        probe.Owner();
        toggleOutput();
        probe.Wait(() => probe.Tab("Project Overview") && probe.Labels().Contains("OUTPUT / DIAGNOSTICS") &&
            probe.Labels().Contains(total) && probe.Edit("Search published diagnostics").Current.Value == "",
            "Output remounted in original accepted context");
        probe.Pins(checkGraph: false);
        probe.Emit(new { kind = "native-output-observation", expectedDiagnosticCount,
            negativeSearch = true, clear = true, hideReopen = true, revision = 1,
            liveLaneCancellation = "NotRun", acceptance = "NotEstablished" });
        // The current shell does not supply live OperationsView. No active
        // tool operation, cancellation, Problems/Tool Log or completeness
        // assertion beyond this independently counted bounded sample.
    }

    // Shared only within this QA slice; no new application service or runner.
    private sealed class Observation
    {
        private readonly AutomationElement _shell;
        private readonly Process _process;
        private readonly int _pid;
        private readonly DateTime _started;
        private readonly IntPtr _hwnd;
        private readonly string _app, _appSha, _manifest, _manifestSha, _profile, _profileSha;
        private readonly Func<HashSet<string>> _known;
        private readonly string _run = Guid.NewGuid().ToString("N");

        internal Observation(AutomationElement shell, Process process, bool confirmed, string app,
            string appSha, string manifest, string manifestSha, string profile, string profileSha,
            Func<HashSet<string>> known)
        {
            if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !confirmed)
                throw new InvalidOperationException("Confirmed dedicated interactive Windows desktop required.");
            ArgumentNullException.ThrowIfNull(known);
            _shell = shell; _process = process; _pid = process.Id; _ = process.Handle;
            _started = process.StartTime.ToUniversalTime(); _hwnd = new(shell.Current.NativeWindowHandle);
            _app = app; _appSha = appSha; _manifest = manifest; _manifestSha = manifestSha;
            _profile = profile; _profileSha = profileSha; _known = known;
            Owner();
        }

        internal void Owner()
        {
            _process.Refresh();
            if (_process.HasExited || _process.StartTime.ToUniversalTime() != _started ||
                _hwnd == IntPtr.Zero || _process.MainWindowHandle != _hwnd ||
                new IntPtr(_shell.Current.NativeWindowHandle) != _hwnd || _shell.Current.ProcessId != _pid ||
                GetForegroundWindow() != _hwnd || GetWindowThreadProcessId(_hwnd, out uint windowPid) == 0 ||
                windowPid != (uint)_pid || _known().Count != 0)
                throw new InvalidOperationException("Lost original foreground process or passive process checkpoint.");
        }

        internal void Pins(bool checkGraph)
        {
            Owner();
            string image = _process.MainModule?.FileName ?? throw new InvalidOperationException("Missing apphost image.");
            if (!Path.GetFullPath(image).Equals(Path.GetFullPath(_app), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Wrong apphost path.");
            Pin(image, _appSha); Pin(_profile, _profileSha);
            string manifest = Path.GetFullPath(_manifest);
            using FileStream stream = File.OpenRead(manifest);
            if (stream.Length is <= 0 or > 65536) throw new InvalidDataException("Unexpected manifest size.");
            byte[] raw = new byte[checked((int)stream.Length)];
            stream.ReadExactly(raw);
            if (stream.ReadByte() != -1 || !Matches(SHA256.HashData(raw), _manifestSha))
                throw new InvalidDataException("Manifest pin mismatch.");
            using JsonDocument doc = JsonDocument.Parse(raw);
            JsonElement root = doc.RootElement;
            if (root.GetProperty("schemaVersion").GetString() != "cwstudio.project/v1" ||
                root.GetProperty("projectId").GetString() != "hybridcpu-studio-examples" ||
                root.GetProperty("title").GetString() != Title)
                throw new InvalidDataException("Wrong repository sample.");
            if (checkGraph)
            {
                JsonElement[] artifacts = root.GetProperty("artifacts").EnumerateArray().ToArray();
                JsonElement[] graph = artifacts.Where(a => a.GetProperty("id").GetString() == "hwir-preview").ToArray();
                if (root.GetProperty("defaultGraphArtifactId").GetString() != "hwir-preview" ||
                    artifacts.Any(a => a.GetProperty("kind").GetString() == "sourceMap") ||
                    graph.Length != 1 || graph[0].GetProperty("kind").GetString() != "hardwareIr" ||
                    graph[0].GetProperty("relativePath").GetString() != "scalar_addw.structural.hwir.json" ||
                    graph[0].GetProperty("sha256").GetString() != GraphSha ||
                    graph[0].GetProperty("byteLength").GetInt64() != 797)
                    throw new InvalidDataException("Expected exact unmapped graph sample.");
                Pin(Path.Combine(Path.GetDirectoryName(manifest)!, "scalar_addw.structural.hwir.json"), GraphSha, 797);
            }
        }

        private AutomationElement[] FindIn(AutomationElement root, ControlType type, string? name = null) =>
            root.FindAll(TreeScope.Descendants, new AndCondition(Automation.ControlViewCondition,
                new PropertyCondition(AutomationElement.ControlTypeProperty, type)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == _pid &&
                    (name is null || e.Current.Name == name)).ToArray();
        internal AutomationElement[] Find(ControlType type, string name) => FindIn(_shell, type, name);
        private static AutomationElement? Unique(AutomationElement[] rows, string name)
        {
            if (rows.Length > 1) throw new InvalidOperationException("Ambiguous native control: " + name);
            return rows.SingleOrDefault();
        }
        internal string[] Labels() => FindIn(_shell, ControlType.Text).Select(e => e.Current.Name).ToArray();
        internal string[] NodeButtons() => FindIn(_shell, ControlType.Button).Select(e => e.Current.Name)
            .Where(n => n.StartsWith("Select published node ", StringComparison.Ordinal)).ToArray();
        private AutomationElement[] TabItems()
        {
            AutomationElement? host = Unique(Find(ControlType.Tab, "Engineering document tabs"), "document tabs");
            return host is null ? [] : FindIn(host, ControlType.TabItem);
        }
        internal string[] Tabs() => TabItems().Select(t => t.Current.Name).ToArray();
        internal bool Tab(string name)
        {
            AutomationElement[] active = TabItems().Where(t =>
                t.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern) &&
                ((SelectionItemPattern)pattern).Current.IsSelected).ToArray();
            return active.Length == 1 && active[0].Current.Name == name;
        }

        private bool Current()
        {
            string[] labels = Labels();
            string[] revisions = labels.Where(n => n.StartsWith("Snapshot ", StringComparison.Ordinal)).ToArray();
            if (revisions.Length > 1 || revisions.Length == 1 && revisions[0] != "Snapshot 1" ||
                labels.Any(n => n == "STALE" || n.StartsWith("REFUSED:", StringComparison.Ordinal) ||
                    n.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal)))
                throw new InvalidOperationException("Accepted snapshot changed or became stale/refused.");
            return revisions.Length == 1 && labels.Contains(Title) && labels.Contains(Trust) &&
                !labels.Contains("Loading");
        }

        internal void Wait(Func<bool> predicate, string description)
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.Elapsed < Limit)
            {
                Owner();
                try { if (Current() && predicate() && timer.Elapsed < Limit) return; }
                catch (ElementNotAvailableException) { }
                catch (COMException) { }
                Thread.Sleep(100);
            }
            throw new TimeoutException("Native shell observation not established: " + description);
        }

        internal AutomationElement? Button(string name) => Unique(Find(ControlType.Button, name), name);
        private void Reach(AutomationElement element)
        {
            Owner();
            if (element.Current.IsOffscreen && element.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
                ((ScrollItemPattern)scroll).ScrollIntoView();
            Owner();
            if (!element.Current.IsEnabled || element.Current.IsOffscreen || element.Current.ProcessId != _pid || !Current())
                throw new InvalidOperationException("Control not reachable in current accepted shell.");
        }
        internal void Invoke(string name)
        {
            Wait(() => Button(name)?.Current.IsEnabled == true, name);
            AutomationElement element = Button(name) ?? throw new InvalidOperationException("Button disappeared.");
            Reach(element);
            if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern))
                throw new InvalidOperationException("Missing InvokePattern: " + name);
            ((InvokePattern)pattern).Invoke();
        }
        internal ValuePattern Edit(string name)
        {
            AutomationElement edit = Unique(Find(ControlType.Edit, name), name) ??
                throw new InvalidOperationException("Edit missing: " + name);
            if (!edit.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern) ||
                ((ValuePattern)pattern).Current.IsReadOnly)
                throw new InvalidOperationException("Expected writable ValuePattern: " + name);
            return (ValuePattern)pattern;
        }
        internal void SetEdit(string name, string value)
        {
            Wait(() => Find(ControlType.Edit, name).Length == 1, name);
            Reach(Find(ControlType.Edit, name).Single());
            Edit(name).SetValue(value);
            Wait(() => Edit(name).Current.Value == value, "exact search query");
        }
        internal void SelectTab(string name)
        {
            Wait(() => Tabs().Count(t => t == name) == 1, name);
            AutomationElement tab = TabItems().Single(t => t.Current.Name == name);
            Reach(tab);
            if (!tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern))
                throw new InvalidOperationException("Missing tab SelectionItemPattern.");
            ((SelectionItemPattern)pattern).Select();
            Wait(() => Tab(name), "actual selected tab " + name);
        }
        internal void Emit<T>(T observation) => Console.WriteLine(JsonSerializer.Serialize(new
        {
            run = _run, pid = _pid, started = _started, apphostSha256 = _appSha,
            manifestSha256 = _manifestSha, profileSha256 = _profileSha, observation
        }));
    }

    private static bool Matches(byte[] hash, string expected) => expected.Length == 64 &&
        expected.All(Uri.IsHexDigit) && Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase);
    private static void Pin(string path, string expected, long? size = null)
    {
        using FileStream stream = File.OpenRead(path);
        if ((size is long exact && stream.Length != exact) || !Matches(SHA256.HashData(stream), expected))
            throw new InvalidDataException("Pinned file identity mismatch.");
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
