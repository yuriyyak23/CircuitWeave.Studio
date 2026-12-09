using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5 / D-only negative control. BASE owns explicit opt-in registration, pinned
// apphost/profile launch, orderly close and failure cleanup. Use only a fresh
// English LegacyStrict disposable interactive desktop and the repository sample.
// F12 is a published Traceability association, NOT a C# editor jump.
// No SourceMap in this fixture; a positive mapped control is separate.
internal static class NativeUnmappedDefinitionScenario
{
    private const string Title = "HybridCPU Studio examples — NOT VERIFIED";
    private const string Node = "hwir:scalar:add32";
    private const string Artifact = "hwir-preview";
    private const string GraphFile = "scalar_addw.structural.hwir.json";
    private const string GraphSha = "a0fa18a8e88d61e81b57e9bee12f75da07a0a96d89e3aedaac46101f14b36d53";
    private const string GraphButton = "HWIR Operation " + Node + ", selected";
    private const string Blocked = "F12 Blocked: requires active HWIR, unique admitted source-map row, positive line, exact manifest/graph SHA and current revision.";

    internal static void Run(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string manifestPath, string manifestSha256, Action openHwir, Func<HashSet<string>> captureKnownProcesses)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !disposableAccountConfirmed)
            throw new InvalidOperationException("F12 case requires a confirmed dedicated interactive Windows desktop.");
        ArgumentNullException.ThrowIfNull(openHwir);
        ArgumentNullException.ThrowIfNull(captureKnownProcesses);
        _ = ownedProcess.Handle;
        int pid = ownedProcess.Id;
        DateTime start = ownedProcess.StartTime.ToUniversalTime();
        IntPtr hwnd = new(shell.Current.NativeWindowHandle);

        void RequireOwner()
        {
            ownedProcess.Refresh();
            if (ownedProcess.HasExited || ownedProcess.StartTime.ToUniversalTime() != start ||
                hwnd == IntPtr.Zero || ownedProcess.MainWindowHandle != hwnd ||
                new IntPtr(shell.Current.NativeWindowHandle) != hwnd || shell.Current.ProcessId != pid ||
                GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out uint windowPid) == 0 ||
                windowPid != (uint)pid)
                throw new InvalidOperationException("F12 observation lost original foreground shell/process.");
            if (captureKnownProcesses().Count != 0)
                throw new InvalidOperationException("Passive F12 requires zero known EDA processes at checkpoints.");
        }

        AutomationElement[] Find(AutomationElement root, ControlType type, string? name = null) =>
            root.FindAll(TreeScope.Descendants, new AndCondition(Automation.ControlViewCondition,
                new PropertyCondition(AutomationElement.ControlTypeProperty, type)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == pid &&
                    (name is null || e.Current.Name.Equals(name, StringComparison.Ordinal))).ToArray();

        AutomationElement? Unique(AutomationElement root, ControlType type, string name)
        {
            AutomationElement[] matches = Find(root, type, name);
            if (matches.Length > 1)
                throw new InvalidOperationException("Ambiguous native control: " + name);
            return matches.SingleOrDefault();
        }

        string[] Labels() => Find(shell, ControlType.Text).Select(e => e.Current.Name).ToArray();

        bool SampleCurrent(string[] labels) => labels.Contains(Title, StringComparer.Ordinal) &&
            labels.Count(n => n == "Snapshot 1") == 1 &&
            labels.Count(n => n.StartsWith("Snapshot ", StringComparison.Ordinal)) == 1 &&
            labels.Contains("Structural only · not verified", StringComparer.Ordinal) &&
            !labels.Any(n => n == "Loading" || n.StartsWith("REFUSED:", StringComparison.Ordinal) ||
                n.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal));

        bool HwirSelected()
        {
            AutomationElement? tabs = Unique(shell, ControlType.Tab, "Engineering document tabs");
            if (tabs is null) return false;
            AutomationElement[] selected = Find(tabs, ControlType.TabItem).Where(e =>
                e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern) &&
                ((SelectionItemPattern)pattern).Current.IsSelected).ToArray();
            return selected.Length == 1 && selected[0].Current.Name == "HWIR";
        }

        void WaitFor(Func<bool> observation, string description)
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.Elapsed < TimeSpan.FromSeconds(15))
            {
                RequireOwner();
                try { if (observation() && timer.Elapsed < TimeSpan.FromSeconds(15)) return; }
                catch (ElementNotAvailableException) { }
                catch (COMException) { }
                Thread.Sleep(100);
            }
            throw new TimeoutException("Native F12 observation not established: " + description);
        }

        void InvokeButton(string name)
        {
            AutomationElement? button = null;
            WaitFor(() =>
            {
                button = Unique(shell, ControlType.Button, name);
                return button is not null && button.Current.IsEnabled && !button.Current.IsOffscreen;
            }, name);
            RequireOwner();
            if (button is null || !button.Current.IsEnabled || button.Current.IsOffscreen ||
                !button.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
                throw new InvalidOperationException("Native control unavailable: " + name);
            ((InvokePattern)invoke).Invoke();
        }

        bool ExactGraphObserved(string[] labels) => SampleCurrent(labels) && HwirSelected() &&
            labels.Contains("ID: " + Node, StringComparer.Ordinal) &&
            labels.Contains("Artifact: " + Artifact, StringComparer.Ordinal) &&
            labels.Contains("Graph top ID: module:scalar", StringComparer.Ordinal) &&
            labels.Contains("SHA-256: " + GraphSha, StringComparer.Ordinal) &&
            labels.Contains("Source: candidate hint only · cross-probe unavailable", StringComparer.Ordinal);

        RequireOwner();
        CheckFixture(manifestPath, manifestSha256);
        WaitFor(() => SampleCurrent(Labels()), "fresh admitted sample");
        // Caller uses only the existing passive Stages > 03 · HWIR action.
        openHwir();
        WaitFor(HwirSelected, "actual HWIR selected document tab");
        InvokeButton("HWIR table view");
        InvokeButton("Inspect HWIR node on canvas " + Node);
        WaitFor(() => ExactGraphObserved(Labels()) &&
            Unique(shell, ControlType.Button, GraphButton) is not null,
            "exact selected operation and graph inspector identity");
        if (Labels().Any(n => n.StartsWith("F12 Blocked:", StringComparison.Ordinal)))
            throw new InvalidOperationException("Preexisting refusal cannot prove new F12 dispatch.");

        AutomationElement target = Unique(shell, ControlType.Button, GraphButton) ??
            throw new InvalidOperationException("Exact selected HWIR button unavailable.");
        if (!target.Current.IsEnabled || !target.Current.IsKeyboardFocusable)
            throw new InvalidOperationException("Selected node cannot receive keyboard focus.");
        if (target.Current.IsOffscreen &&
            target.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
            ((ScrollItemPattern)scroll).ScrollIntoView();
        RequireOwner();
        target.SetFocus();

        bool ExactFocus()
        {
            AutomationElement? live = Unique(shell, ControlType.Button, GraphButton);
            AutomationElement? focus = AutomationElement.FocusedElement;
            return live is not null && focus is not null && focus.Current.ProcessId == pid &&
                focus.Current.ControlType == ControlType.Button && focus.Current.Name == GraphButton &&
                focus.Current.HasKeyboardFocus && focus.Current.IsEnabled &&
                focus.Current.IsKeyboardFocusable && !focus.Current.IsOffscreen &&
                focus.GetRuntimeId().SequenceEqual(live.GetRuntimeId()) &&
                focus.GetRuntimeId().SequenceEqual(target.GetRuntimeId());
        }
        WaitFor(ExactFocus, "actual keyboard focus on exact selected node");
        RequireOwner();
        if (!ExactGraphObserved(Labels()) || Labels().Any(n => n.StartsWith("F12 Blocked:", StringComparison.Ordinal)))
            throw new InvalidOperationException("F12 baseline changed before dispatch.");
        foreach (int key in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C, 0x7B })
            if ((GetAsyncKeyState(key) & 0x8000) != 0)
                throw new InvalidOperationException("F12 input refused: modifier or F12 already held.");
        RequireOwner();
        if (!ExactFocus())
            throw new InvalidOperationException("F12 input refused: focus changed before dispatch.");

        NativeInput[] inputs = [F12(false), F12(true)];
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>());
        if (sent != (uint)inputs.Length)
        {
            int error = Marshal.GetLastWin32Error();
            // Release only on the same foreground test window, never retry F12.
            if (sent == 1 && GetForegroundWindow() == hwnd &&
                GetWindowThreadProcessId(hwnd, out uint currentPid) != 0 && currentPid == (uint)pid)
                _ = SendInput(1, [F12(true)], Marshal.SizeOf<NativeInput>());
            throw new InvalidOperationException("Incomplete F12 input; reset isolated desktop. Win32 " + error);
        }

        WaitFor(() =>
        {
            string[] labels = Labels();
            if (labels.Any(n => n.StartsWith("Exact published source location", StringComparison.Ordinal)))
                throw new InvalidOperationException("Unmapped fixture incorrectly reported exact source navigation.");
            return ExactGraphObserved(labels) && labels.Contains(Blocked, StringComparer.Ordinal) &&
                Unique(shell, ControlType.Button, GraphButton) is not null;
        }, "new F12 refusal and retained exact HWIR selection/snapshot");
        CheckFixture(manifestPath, manifestSha256);
        RequireOwner();
        if (!ExactGraphObserved(Labels()) || !Labels().Contains(Blocked, StringComparer.Ordinal))
            throw new InvalidOperationException("F12 refusal or accepted graph changed during final check.");
        Console.WriteLine("PASS scoped F12 missing-SourceMap refusal; real F12 after UIA focus anchor, same active HWIR tab, node/graph/snapshot/trust labels and pinned manifest/graph bytes; no known EDA process at checkpoints.");
        Console.WriteLine("NotRun: positive mapped Traceability, stale/ambiguous map, exact C# editor jump, continuous process/OS isolation, actual producer and release acceptance.");
    }

    private static void CheckFixture(string manifestPath, string manifestSha256)
    {
        string path = Path.GetFullPath(manifestPath);
        if (!Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase) ||
            manifestSha256.Length != 64 || !manifestSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("Independently pinned repository sample manifest required.");
        using FileStream manifest = File.OpenRead(path);
        if (manifest.Length is <= 0 or > 65536)
            throw new InvalidDataException("Unexpected bounded sample manifest length.");
        byte[] bytes = new byte[checked((int)manifest.Length)];
        manifest.ReadExactly(bytes);
        if (manifest.ReadByte() != -1 || !Convert.ToHexString(SHA256.HashData(bytes))
            .Equals(manifestSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Sample manifest pin mismatch.");
        using JsonDocument document = JsonDocument.Parse(bytes);
        JsonElement root = document.RootElement;
        if (root.GetProperty("schemaVersion").GetString() != "cwstudio.project/v1" ||
            root.GetProperty("projectId").GetString() != "hybridcpu-studio-examples" ||
            root.GetProperty("title").GetString() != Title ||
            root.GetProperty("defaultGraphArtifactId").GetString() != Artifact)
            throw new InvalidDataException("Wrong negative-control project identity.");
        JsonElement[] artifacts = root.GetProperty("artifacts").EnumerateArray().ToArray();
        JsonElement[] graph = artifacts.Where(a => a.GetProperty("id").GetString() == Artifact).ToArray();
        if (artifacts.Any(a => string.Equals(a.GetProperty("kind").GetString(), "sourceMap", StringComparison.OrdinalIgnoreCase)) ||
            graph.Length != 1 || graph[0].GetProperty("kind").GetString() != "hardwareIr" ||
            graph[0].GetProperty("relativePath").GetString() != GraphFile ||
            graph[0].GetProperty("byteLength").GetInt64() != 797 ||
            graph[0].GetProperty("sha256").GetString() != GraphSha)
            throw new InvalidDataException("Expected exact repository HWIR and missing SourceMap.");
        using FileStream graphStream = File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!, GraphFile));
        if (graphStream.Length != 797 ||
            !Convert.ToHexString(SHA256.HashData(graphStream)).Equals(GraphSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Sample graph byte pin mismatch.");
    }

    private static NativeInput F12(bool up) => new()
    {
        Type = 1,
        Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = 0x7B, Flags = up ? 2u : 0u } }
    };

    // INPUT requires the full native union for correct x64 layout.
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public UIntPtr ExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx, Dy;
        public uint MouseData, Flags, Time;
        public UIntPtr ExtraInfo;
    }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] NativeInput[] inputs, int size);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
