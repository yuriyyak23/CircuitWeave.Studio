using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// Reader-only baseline. BASE owns opt-in Program registration. No producer invocation,
// preference-file mutation, simulated receipt, or native acceptance claim.
internal static class BlockedModePreferenceScenario
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(15);
    private static readonly string[] ExplicitModes = ["Prototype", "Engineering", "Qualification"];
    private const string LegacyEn = "Legacy strict";
    private const string LegacyRu = "Старый строгий маршрут";
    // Exact current repository manifest title (StatusBar preview cap is 40).
    private const string SampleTitle = "HybridCPU Studio examples — NOT VERIFIED";

    // Fresh English LegacyStrict disposable account, admitted repository sample,
    // Settings tab closed, dedicated foreground interactive test desktop.
    // Use existing shell action and harness process probe. No keyboard input
    // without the caller's explicit confirmation of the disposable account.
    internal static void RunDraftCancellation(
        AutomationElement shell, bool disposableAccountConfirmed, Action openSettings,
        Func<HashSet<string>> captureKnownProcesses, NativeViewportCase? viewportCase = null,
        bool? expectedHighContrast = null)
    {
        if (!disposableAccountConfirmed || !Environment.UserInteractive)
            throw new InvalidOperationException("Keyboard scenario requires a confirmed disposable interactive test account.");
        AssertAcceptedSample(shell);
        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        void Checkpoint()
        {
            if (expectedHighContrast is bool expected)
                NativeModeAccessibilityProbe.RequireContrast(expected);
            AssertAcceptedSample(shell);
            AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        }
        Checkpoint();
        string preferencePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", "uiv2-preferences.v1.json");
        var savedBytes = ObservePreferenceBytes(preferencePath);
        OpenPreferences(shell, openSettings, exerciseSearch: true);
        AssertSelection(shell, LegacyEn, false, false);
        if (viewportCase is not null)
        {
            NativeViewportProbe.Run(shell, viewportCase, disposableAccountConfirmed, () =>
            {
                AssertSelection(shell, LegacyEn, false, false);
                foreach (string mode in ExplicitModes)
                {
                    FocusModeButton(shell, "Choose " + mode);
                    Choose(shell, mode, false);
                    AssertSelection(shell, mode, false, true);
                    FocusModeButton(shell, "Choose " + mode + ", selected");
                    Checkpoint();
                }
                FocusModeButton(shell, "Choose " + LegacyEn);
                Choose(shell, LegacyEn, false);
                AssertSelection(shell, LegacyEn, false, false);
                Checkpoint();
            });
        }
        else Console.WriteLine("NotRun: no explicit native viewport matrix case supplied.");
        // One explicit UIA focus anchor; the subsequent mode traversal and
        // activation use real keyboard input, never InvokePattern or SetFocus.
        FocusModeAnchor(shell);
        string previous = LegacyEn;
        foreach (string mode in ExplicitModes)
        {
            TraverseAndActivateMode(shell, previous, mode, reverse: false);
            Checkpoint();
            previous = mode;
        }
        TraverseAndActivateMode(shell, "Qualification", "Engineering", reverse: true);
        Checkpoint();
        TraverseAndActivateMode(shell, "Engineering", "Prototype", reverse: true);
        Checkpoint();
        TraverseAndActivateMode(shell, "Prototype", LegacyEn, reverse: true);
        Checkpoint();
        // Keep the existing independent RU UIA draft/selection controls.
        Choose(shell, "Qualification", false);
        AssertSelection(shell, "Qualification", false, true);
        // Actual picker cancel while a blocked preference is still a draft.
        // Repeat the English picker to observe that another browse is possible.
        CancelPublicationPickerWithDraft(shell, "Qualification", false, 2, Checkpoint);
        NavigateCategory(shell, "Appearance", "Interface preferences", russian: false);
        var appearance = ObserveAppearance(shell);
        string draftTheme = appearance.Theme == "Dark" ? "Light" : "Dark";
        string draftDensity = appearance.Density == "Compact" ? "Comfortable" : "Compact";
        SelectAppearanceItem(shell, "Theme", appearance.Theme, draftTheme);
        SelectAppearanceItem(shell, "Visual density", appearance.Density, draftDensity);
        if (ObserveAppearance(shell) != (draftTheme, draftDensity))
            throw new InvalidOperationException("Staged appearance selectors did not retain both choices.");
        Checkpoint();
        RequirePreferenceBytes(preferencePath, savedBytes, "appearance draft");
        SelectRussianLanguage(shell);
        NavigateCategory(shell, "C# / HLS", "Запрашиваемый маршрут C# HLS · только локальная настройка", russian: true);
        AssertSelection(shell, "Qualification", true, true);
        foreach (string mode in ExplicitModes.Reverse())
        {
            if (mode != "Qualification") Choose(shell, mode, true);
            AssertSelection(shell, mode, true, true);
            Checkpoint();
        }
        Choose(shell, LegacyRu, true);
        AssertSelection(shell, LegacyRu, true, false);
        Choose(shell, "Prototype", true);
        AssertSelection(shell, "Prototype", true, true);
        CancelPublicationPickerWithDraft(shell, "Prototype", true, 1, Checkpoint);
        Invoke(shell, "Отменить изменения настройки; сохранить принятую публикацию");
        RequireSettingsClosed(shell);
        Checkpoint();
        RequirePreferenceBytes(preferencePath, savedBytes, "RU draft cancellation");

        // Reopening, not merely seeing the old status bar, checks draft discard.
        OpenPreferences(shell, openSettings);
        AssertSelection(shell, LegacyEn, false, false);
        NavigateCategory(shell, "Appearance", "Interface preferences", russian: false);
        if (ObserveAppearance(shell) != appearance)
            throw new InvalidOperationException("Cancel failed to restore saved appearance selection.");
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireSettingsClosed(shell);
        Checkpoint();
        RequirePreferenceBytes(preferencePath, savedBytes, "reopen and discard");
        Console.WriteLine("INFO native appearance draft Theme/Density selections restored after Cancel and reopen; local preference byte identity unchanged at checkpoints. No rendered-theme or restart claim.");
        Console.WriteLine("PASS scoped English mode-row keyboard traversal/activation after UIA anchor, EN/RU UIA draft and cancellation, sample status-bar retention; no new known EDA process at checkpoints.");
        if (expectedHighContrast is bool verifiedContrast)
            Console.WriteLine("PASS scoped EN/RU mode-row UIA semantic checks with observed system High Contrast=" + verifiedContrast + " at checkpoints.");
        else Console.WriteLine("NotRun: no explicit High Contrast host case supplied.");
        Console.WriteLine("PASS owned publication picker cancellation (two EN, one RU), actual focus restored, accepted path and snapshot labels retained, blocked draft retained before explicit discard.");
        Console.WriteLine("NotRun: close while picker pending, timed loader cancellation, superseded ticket, actual Narrator speech, visual contrast/focus rendering, keyboard-only entry/exit of full Settings document, RU keyboard traversal, central stage viewport and full DPI/resize matrix, full process lifetime/isolation, persisted restart, artifact-byte retention, live producer and release acceptance.");
    }

    private static void CancelPublicationPickerWithDraft(AutomationElement shell,
        string requestedMode, bool russian, int repetitions, Action checkpoint)
    {
        AssertSelection(shell, requestedMode, russian, true);
        string picker = russian ? "Выбрать публикацию через Windows…" : "Choose publication with Windows picker…";
        string pathPrefix = russian ? "Принятый проект: " : "Accepted project: ";
        string projects = russian ? "Проекты" : "Projects";
        string projectsBody = russian ? "Проект и недавние публикации" : "Project location & recent publications";
        NavigateCategory(shell, projects, projectsBody, russian);
        string acceptedPath = ReadAcceptedPathLabel(shell, pathPrefix);
        for (int attempt = 1; attempt <= repetitions; attempt++)
        {
            // Establish the invoking control's actual focus before opening; no
            // SetFocus or foreground activation after cancellation.
            FocusModeButton(shell, picker);
            NativePickerCancellationProbe.CancelOwnedPicker(shell, () => Invoke(shell, picker));
            WaitFocusedButton(shell, picker);
            RequireCategory(shell, projects, projectsBody, russian);
            if (!ReadAcceptedPathLabel(shell, pathPrefix).Equals(acceptedPath, StringComparison.Ordinal))
                throw new InvalidOperationException("Accepted path label changed after cancelled picker.");
            checkpoint();
            Console.WriteLine($"INFO owned publication picker cancelled ({(russian ? "RU" : "EN")} {attempt}/{repetitions}); invoking button focus returned and accepted path label unchanged.");
        }
        NavigateCategory(shell, "C# / HLS", russian ?
            "Запрашиваемый маршрут C# HLS · только локальная настройка" :
            "C# HLS requested route · local preference only", russian);
        AssertSelection(shell, requestedMode, russian, true);
        checkpoint();
    }

    // Terminal opt-in case: caller owns the exact launched, pinned process
    // and its failure cleanup. Do not call the ordinary idle-close path after
    // this method returns; success requires the original process already exited.
    internal static void RunPendingPickerShutdown(AutomationElement shell, Process ownedProcess,
        bool disposableAccountConfirmed, Action openSettings, Func<HashSet<string>> captureKnownProcesses)
    {
        if (!disposableAccountConfirmed || !Environment.UserInteractive)
            throw new InvalidOperationException("Pending picker shutdown requires a confirmed dedicated interactive account.");
        _ = ownedProcess.Handle;
        ownedProcess.Refresh();
        if (ownedProcess.HasExited || ownedProcess.Id != shell.Current.ProcessId ||
            ownedProcess.MainWindowHandle != new IntPtr(shell.Current.NativeWindowHandle))
            throw new InvalidOperationException("Pending picker shutdown requires the exact caller-owned shell process.");
        RequireForeground(shell);
        AssertAcceptedSample(shell);
        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        if (baseline.Count != 0)
            throw new InvalidOperationException("Pending picker shutdown requires no existing known EDA processes.");
        void CheckProcesses() => AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        OpenPreferences(shell, openSettings);
        AssertSelection(shell, LegacyEn, false, false);
        Choose(shell, "Qualification", false);
        AssertSelection(shell, "Qualification", false, true);
        NavigateCategory(shell, "Projects", "Project location & recent publications", russian: false);
        string path = ReadAcceptedPathLabel(shell, "Accepted project: ");
        const string picker = "Choose publication with Windows picker…";
        FocusModeButton(shell, picker);
        AssertAcceptedSample(shell);
        CheckProcesses();
        NativePickerCancellationProbe.CloseWithPendingPicker(shell, ownedProcess,
            () => Invoke(shell, picker), () =>
            {
                AssertAcceptedSample(shell);
                if (!ReadAcceptedPathLabel(shell, "Accepted project: ").Equals(path, StringComparison.Ordinal))
                    throw new InvalidOperationException("Accepted path changed while close was draining the pending picker.");
                CheckProcesses();
            }, CheckProcesses);
        if (!ownedProcess.HasExited || ownedProcess.ExitCode != 0)
            throw new InvalidOperationException("Pending picker shutdown did not observe normal owned process exit.");
        CheckProcesses();
        Console.WriteLine("PASS pending publication picker shutdown: observed Closing/drain while picker remained pending, same snapshot/path labels before dismiss, then natural zero-exit of original owned process after Cancel; no second close or kill.");
        Console.WriteLine("NotRun: internal lease counts, preference bytes after exit, timed loader cancellation, late commit, superseded ticket, active provider/viewer cleanup, continuous process/OS isolation and release acceptance.");
    }

    private static string ReadAcceptedPathLabel(AutomationElement shell, string prefix)
    {
        string? value = null;
        WaitUntil(() =>
        {
            var labels = shell.FindAll(TreeScope.Descendants,
                new AndCondition(Automation.ControlViewCondition,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == shell.Current.ProcessId &&
                    e.Current.Name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (labels.Length != 1) return false;
            string label = labels[0].Current.Name;
            string path = label[prefix.Length..];
            if (!Path.IsPathFullyQualified(path) ||
                !Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
                return false;
            value = label;
            return true;
        }, "exactly one accepted publication path label");
        return value!;
    }

    // Only the English mode row is keyboard-driven. Initial setup/open and
    // the anchor are UIA, so this is not full keyboard-only application acceptance.
    private static void FocusModeAnchor(AutomationElement shell) =>
        FocusModeButton(shell, "Choose " + LegacyEn + ", selected");

    private static void FocusModeButton(AutomationElement shell, string name)
    {
        RequireForeground(shell);
        AutomationElement anchor = FindButton(shell, name);
        if (!anchor.Current.IsEnabled || !anchor.Current.IsKeyboardFocusable)
            throw new InvalidOperationException("Mode focus anchor unavailable: " + name);
        if (anchor.Current.IsOffscreen &&
            anchor.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
            ((ScrollItemPattern)scroll).ScrollIntoView();
        RequireForeground(shell);
        anchor.SetFocus();
        WaitFocusedButton(shell, name);
    }

    private static void TraverseAndActivateMode(AutomationElement shell,
        string previous, string next, bool reverse)
    {
        string previousName = "Choose " + previous + ", selected";
        string nextName = "Choose " + next;
        SendFocusedKeys(shell, previousName, reverse
            ? [Key(VkShift), Key(VkTab), Key(VkTab, up: true), Key(VkShift, up: true)]
            : [Key(VkTab), Key(VkTab, up: true)]);
        WaitFocusedButton(shell, nextName);
        // Never activate an unexpected element; require the exact unselected
        // mode button in the same foreground window immediately before Space.
        SendFocusedKeys(shell, nextName, [Key(VkSpace), Key(VkSpace, up: true)]);
        AssertSelection(shell, next, russian: false, blocked: next != LegacyEn);
        WaitFocusedButton(shell, nextName + ", selected");
        _ = FindButton(shell, "Choose " + previous);
        Console.WriteLine("INFO keyboard " + (reverse ? "Shift+Tab" : "Tab") +
            " + Space: " + previous + " -> " + next + "; selected button retains focus.");
    }

    private static void RequireForeground(AutomationElement shell)
    {
        int handle = shell.Current.NativeWindowHandle;
        if (handle == 0 || GetForegroundWindow() != new IntPtr(handle))
            throw new InvalidOperationException("Keyboard input refused: exact QA shell is not foreground.");
    }

    private static bool IsFocusedButton(AutomationElement shell, string name)
    {
        RequireForeground(shell);
        AutomationElement? focused = AutomationElement.FocusedElement;
        if (focused is null || focused.Current.ProcessId != shell.Current.ProcessId)
            throw new InvalidOperationException("Keyboard focus left the QA app.");
        if (focused.Current.ControlType != ControlType.Button ||
            !focused.Current.Name.Equals(name, StringComparison.Ordinal) ||
            !focused.Current.HasKeyboardFocus || !focused.Current.IsEnabled ||
            !focused.Current.IsKeyboardFocusable || focused.Current.IsOffscreen)
            return false;
        AutomationElementCollection matches = shell.FindAll(TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.NameProperty, name),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)));
        return matches.Count == 1 &&
            matches[0].GetRuntimeId().SequenceEqual(focused.GetRuntimeId());
    }

    private static void WaitFocusedButton(AutomationElement shell, string name) =>
        WaitUntil(() => IsFocusedButton(shell, name), "actual keyboard focus on " + name);

    private static void SendFocusedKeys(AutomationElement shell, string expectedFocus, NativeInput[] inputs)
    {
        if (!IsFocusedButton(shell, expectedFocus))
            throw new InvalidOperationException("Keyboard input refused: focus differs from " + expectedFocus);
        foreach (int key in new[] { VkShift, VkControl, VkAlt, VkLeftWin, VkRightWin, VkTab, VkSpace })
            if ((GetAsyncKeyState(key) & 0x8000) != 0)
                throw new InvalidOperationException("Keyboard input refused: modifier or test key already held.");
        RequireForeground(shell);
        if (!IsFocusedButton(shell, expectedFocus))
            throw new InvalidOperationException("Keyboard input refused: focus changed before dispatch.");
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>());
        if (sent != (uint)inputs.Length)
        {
            int error = Marshal.GetLastWin32Error();
            // Partial insertion may leave a key held. Only send key-up cleanup
            // when the same QA window is still foreground; never activate again.
            if (GetForegroundWindow() == new IntPtr(shell.Current.NativeWindowHandle))
            {
                NativeInput[] releases = [Key(VkTab, up: true), Key(VkSpace, up: true), Key(VkShift, up: true)];
                _ = SendInput((uint)releases.Length, releases, Marshal.SizeOf<NativeInput>());
            }
            throw new InvalidOperationException($"Keyboard input incomplete ({sent}/{inputs.Length}, Win32 {error}); stop and reset test desktop.");
        }
    }

    private const ushort VkTab = 0x09, VkShift = 0x10, VkControl = 0x11, VkAlt = 0x12,
        VkSpace = 0x20, VkLeftWin = 0x5B, VkRightWin = 0x5C;

    private static NativeInput Key(ushort virtualKey, bool up = false) => new()
    {
        Type = 1, // INPUT_KEYBOARD
        Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = virtualKey, Flags = up ? 2u : 0u } }
    };

    // Native INPUT contains the entire union, including MOUSEINPUT, even
    // for keyboard events. Sequential alignment plus the full union preserves
    // the Win32 x64 layout; no hard-coded cbSize.
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        public uint Type;
        public InputData Data;
    }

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
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    // Each run starts with an English LegacyStrict disposable account and a freshly
    // admitted exact repository sample. BASE owns real close/drain, re-launch with
    // the same pinned fixture/profile, and cleanup of every spawned app on failure.
    // The returned root is the final restarted shell, not the original window.
    internal static AutomationElement RunPersistedRestart(
        AutomationElement shell, string requestedMode, string expectedApphostSha256,
        bool disposableAccountConfirmed, Action<AutomationElement> openSettings,
        Func<AutomationElement, AutomationElement> restartApp,
        Func<HashSet<string>> captureKnownProcesses)
    {
        if (!disposableAccountConfirmed)
            throw new InvalidOperationException("Persistence scenario requires an explicitly confirmed disposable test account.");
        if (!ExplicitModes.Contains(requestedMode, StringComparer.Ordinal))
            throw new ArgumentException("Expected a blocked explicit mode.", nameof(requestedMode));
        if (expectedApphostSha256.Length != 64 || !expectedApphostSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("Require independently recorded apphost SHA-256.", nameof(expectedApphostSha256));

        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        AssertAcceptedSample(shell);
        using (Process initial = Process.GetProcessById(shell.Current.ProcessId))
            AssertApphost(initial, expectedApphostSha256);
        OpenPreferences(shell, () => openSettings(shell));
        AssertSelection(shell, LegacyEn, false, false);
        Choose(shell, requestedMode, false);
        AssertSelection(shell, requestedMode, false, true);
        SaveEnglishPreference(shell, requestedMode, blocked: true);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);

        shell = RestartChecked(shell, restartApp, expectedApphostSha256);
        AssertAcceptedSample(shell);
        OpenPreferences(shell, () => openSettings(shell));
        AssertSelection(shell, requestedMode, false, true);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);

        // Explicitly restore strict through the actual UI; no fallback or direct file write.
        Choose(shell, LegacyEn, false);
        AssertSelection(shell, LegacyEn, false, false);
        SaveEnglishPreference(shell, LegacyEn, blocked: false);
        AssertAcceptedSample(shell);
        shell = RestartChecked(shell, restartApp, expectedApphostSha256);
        AssertAcceptedSample(shell);
        OpenPreferences(shell, () => openSettings(shell));
        AssertSelection(shell, LegacyEn, false, false);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireSettingsClosed(shell);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        Console.WriteLine("PASS reader-only " + requestedMode + " preference survived verified process replacement; explicit LegacyStrict restoration survived a second replacement.");
        Console.WriteLine("NotRun: live producer, continuous process/OS isolation evidence, actual artifact-byte retention and release acceptance.");
        return shell;
    }

    // Owner prepares a malformed/unknown requested-mode fixture only in a disposable
    // account before startup. Do not repair or overwrite the user's settings file.
    // A caller must separately record fixture bytes and the startup binary/command.
    internal static void RunInvalidPreferenceCancellation(
        AutomationElement shell, bool disposableAccountConfirmed, Action openSettings,
        Func<HashSet<string>> captureKnownProcesses)
    {
        if (!disposableAccountConfirmed)
            throw new InvalidOperationException("Invalid preference scenario requires a disposable test account.");
        AssertAcceptedSample(shell);
        HashSet<string> baseline = new(captureKnownProcesses(), StringComparer.OrdinalIgnoreCase);
        OpenPreferences(shell, openSettings);
        AssertInvalidSelection(shell);
        Choose(shell, LegacyEn, false);
        AssertSelection(shell, LegacyEn, false, false);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireSettingsClosed(shell);
        OpenPreferences(shell, openSettings);
        AssertInvalidSelection(shell);
        Invoke(shell, "Discard setup changes; preserve accepted publication");
        RequireSettingsClosed(shell);
        AssertAcceptedSample(shell);
        AssertNoNewObservedProcesses(baseline, captureKnownProcesses);
        Console.WriteLine("PASS invalid persisted preference requires explicit choice; cancel did not convert it to LegacyStrict in the UI.");
    }

    private static void AssertInvalidSelection(AutomationElement shell)
    {
        const string status = "Selected request: Invalid persisted mode · explicit choice required · Refused · unknown persisted mode";
        AssertModeRowAccessibility(shell, null, false, status);
    }

    private static AutomationElement RestartChecked(AutomationElement previous,
        Func<AutomationElement, AutomationElement> restartApp, string expectedApphostSha256)
    {
        using Process oldProcess = Process.GetProcessById(previous.Current.ProcessId);
        AssertApphost(oldProcess, expectedApphostSha256);
        int oldPid = oldProcess.Id;
        DateTime oldStart = oldProcess.StartTime.ToUniversalTime();
        // Keep a handle to the old process across restart; do not identify exit by PID alone.
        _ = oldProcess.Handle;
        AutomationElement next = restartApp(previous);
        if (!oldProcess.HasExited)
            throw new InvalidOperationException("Restart did not close the old UI process.");
        using Process newProcess = Process.GetProcessById(next.Current.ProcessId);
        DateTime newStart = newProcess.StartTime.ToUniversalTime();
        if (newProcess.Id == oldPid && newStart == oldStart)
            throw new InvalidOperationException("Restart returned the previous process identity.");
        AssertApphost(newProcess, expectedApphostSha256);
        Console.WriteLine($"INFO native process replacement: {oldPid}@{oldStart:O} -> {newProcess.Id}@{newStart:O}");
        return next;
    }

    private static void AssertApphost(Process process, string expectedSha256)
    {
        string path = process.MainModule?.FileName ??
            throw new InvalidOperationException("Cannot inspect the UI process image path.");
        using FileStream stream = File.OpenRead(path);
        string actual = Convert.ToHexString(SHA256.HashData(stream));
        if (!actual.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("UI process image file differs from the independently pinned apphost SHA-256.");
        // This is the on-disk image path digest, not a loaded-memory or isolation attestation.
        Console.WriteLine("INFO apphost image file SHA-256=" + actual);
    }

    private static void OpenPreferences(AutomationElement shell, Action openSettings, bool exerciseSearch = false)
    {
        RequireSettingsClosed(shell);
        RequireForeground(shell);
        openSettings();
        WaitUntil(() => SettingsTabState(shell, open: true), "actual selected Settings document tab");
        RequireCategory(shell, "General", "General · published hardware", russian: false);
        if (exerciseSearch) ExerciseCategorySearch(shell);
        else NavigateCategory(shell, "C# / HLS", "C# HLS requested route · local preference only", russian: false);
    }

    private static void SaveEnglishPreference(AutomationElement shell, string mode, bool blocked)
    {
        RequireCategory(shell, "C# / HLS", "C# HLS requested route · local preference only", russian: false);
        AssertSelection(shell, mode, false, blocked);
        Invoke(shell, "Save local UI preferences only");
        RequireSettingsClosed(shell);
    }

    private static AutomationElement[] NamedControls(AutomationElement root, ControlType type, string name) =>
        root.FindAll(TreeScope.Descendants, new AndCondition(Automation.ControlViewCondition,
            new PropertyCondition(AutomationElement.ControlTypeProperty, type),
            new PropertyCondition(AutomationElement.NameProperty, name)))
            .Cast<AutomationElement>().Where(e => e.Current.ProcessId == root.Current.ProcessId).ToArray();

    private static bool SettingsTabState(AutomationElement shell, bool open)
    {
        AutomationElement[] hosts = NamedControls(shell, ControlType.Tab, "Engineering document tabs");
        if (hosts.Length != 1) return false;
        AutomationElement[] settings = NamedControls(hosts[0], ControlType.TabItem, "Settings");
        if (!open)
            return settings.Length == 0 &&
                NamedControls(shell, ControlType.Button, "Save local UI preferences only").Length == 0 &&
                NamedControls(shell, ControlType.Button, "Сохранить только локальные настройки интерфейса").Length == 0 &&
                NamedControls(shell, ControlType.Button, "Discard setup changes; preserve accepted publication").Length == 0 &&
                NamedControls(shell, ControlType.Button, "Отменить изменения настройки; сохранить принятую публикацию").Length == 0;
        return settings.Length == 1 &&
            settings[0].TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern) &&
            ((SelectionItemPattern)pattern).Current.IsSelected;
    }

    private static void RequireSettingsClosed(AutomationElement shell) =>
        WaitUntil(() => SettingsTabState(shell, open: false), "Settings tab and Save/Cancel controls absent");

    private static string CategoryName(string label, bool russian, bool selected) =>
        (russian ? "Выбрать " : "Choose ") + label +
        (selected ? russian ? ", выбрано" : ", selected" : "");

    private static void RequireCategory(AutomationElement shell, string category, string heading, bool russian) =>
        WaitUntil(() => SettingsTabState(shell, open: true) &&
            NamedControls(shell, ControlType.Button, CategoryName(category, russian, true)).Length == 1 &&
            NamedControls(shell, ControlType.Button, CategoryName(category, russian, false)).Length == 0 &&
            NamedControls(shell, ControlType.Text, heading).Length == 1,
            "selected Settings category and actual content: " + category);

    private static void NavigateCategory(AutomationElement shell, string category, string heading, bool russian)
    {
        RequireForeground(shell);
        WaitUntil(() => SettingsTabState(shell, open: true) &&
            NamedControls(shell, ControlType.Button, CategoryName(category, russian, true)).Length +
            NamedControls(shell, ControlType.Button, CategoryName(category, russian, false)).Length == 1,
            "unique category control " + category);
        if (NamedControls(shell, ControlType.Button, CategoryName(category, russian, false)).Length == 1)
            Invoke(shell, CategoryName(category, russian, false));
        RequireCategory(shell, category, heading, russian);
    }

    private static ValuePattern SettingsSearch(AutomationElement shell)
    {
        RequireForeground(shell);
        AutomationElement[] edits = NamedControls(shell, ControlType.Edit, "Search settings");
        if (edits.Length != 1 || !edits[0].Current.IsEnabled)
            throw new InvalidOperationException("Expected unique enabled Settings search.");
        if (edits[0].Current.IsOffscreen &&
            edits[0].TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
            ((ScrollItemPattern)scroll).ScrollIntoView();
        if (edits[0].Current.IsOffscreen ||
            !edits[0].TryGetCurrentPattern(ValuePattern.Pattern, out object pattern) ||
            ((ValuePattern)pattern).Current.IsReadOnly)
            throw new InvalidOperationException("Settings search is not accessible through writable UIA ValuePattern.");
        return (ValuePattern)pattern;
    }

    private static void ExerciseCategorySearch(AutomationElement shell)
    {
        string[] categories = ["General", "Appearance", "Projects", "C# / HLS", "External Tools", "Advanced"];
        int CountCategory(string category) =>
            NamedControls(shell, ControlType.Button, CategoryName(category, false, false)).Length +
            NamedControls(shell, ControlType.Button, CategoryName(category, false, true)).Length;
        WaitUntil(() => categories.All(category => CountCategory(category) == 1), "six unfiltered categories");
        if (SettingsSearch(shell).Current.Value != "")
            throw new InvalidOperationException("Expected fresh empty Settings search.");
        const string noMatch = "qa-no-settings-match-7dc49f9d1c5b";
        SettingsSearch(shell).SetValue(noMatch);
        WaitUntil(() => SettingsSearch(shell).Current.Value == noMatch &&
            NamedControls(shell, ControlType.Text, "No matching settings.").Length == 1 &&
            categories.All(category => CountCategory(category) == 0),
            "negative Settings search hides every category");
        AssertAcceptedSample(shell);
        SettingsSearch(shell).SetValue("qualification");
        WaitUntil(() => SettingsSearch(shell).Current.Value == "qualification" &&
            CountCategory("C# / HLS") == 1 &&
            categories.Where(category => category != "C# / HLS").All(category => CountCategory(category) == 0),
            "exact HLS category via qualification search");
        NavigateCategory(shell, "C# / HLS", "C# HLS requested route · local preference only", russian: false);
        WaitUntil(() => SettingsSearch(shell).Current.Value == "" &&
            categories.All(category => CountCategory(category) == 1), "category click restores unfiltered navigation");
        Console.WriteLine("INFO Settings category search: negative result, exact HLS result, direct selection and restored category list.");
    }

    // Read-only, bounded observation after initial sample admission. A missing
    // file is distinct from an unreadable or oversized one. No fixture creation,
    // permission change, file repair, or preference writer in the QA helper.
    private sealed record PreferenceBytes(bool Exists, long Length, string? Sha256);

    private static PreferenceBytes ObservePreferenceBytes(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            if (stream.Length is < 0 or > 16 * 1024)
                throw new InvalidDataException("Preference file outside bounded QA observation.");
            byte[] bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("Preference file changed during observation.");
            return new(true, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
        }
        catch (FileNotFoundException) { return new(false, 0, null); }
        catch (DirectoryNotFoundException) { return new(false, 0, null); }
    }

    private static void RequirePreferenceBytes(string path, PreferenceBytes expected, string checkpoint)
    {
        if (ObservePreferenceBytes(path) != expected)
            throw new InvalidOperationException("Local preference bytes changed during " + checkpoint);
        Console.WriteLine("INFO preference byte checkpoint: " + checkpoint +
            "; exists=" + expected.Exists + "; length=" + expected.Length + "; SHA-256=" +
            (expected.Sha256 ?? "Absent"));
    }

    private static AutomationElement AppearanceCombo(AutomationElement shell, string name)
    {
        RequireForeground(shell);
        AutomationElement[] combos = NamedControls(shell, ControlType.ComboBox, name);
        if (combos.Length != 1 || !combos[0].Current.IsEnabled)
            throw new InvalidOperationException("Expected unique enabled native appearance selector: " + name);
        return combos[0];
    }

    private static string SelectedAppearanceItem(AutomationElement shell, string name)
    {
        AutomationElement combo = AppearanceCombo(shell, name);
        if (!combo.TryGetCurrentPattern(SelectionPattern.Pattern, out object pattern))
            throw new InvalidOperationException("Missing native SelectionPattern: " + name);
        AutomationElement[] selected = ((SelectionPattern)pattern).Current.GetSelection();
        if (selected.Length != 1 || selected[0].Current.ProcessId != shell.Current.ProcessId ||
            !selected[0].TryGetCurrentPattern(SelectionItemPattern.Pattern, out object item) ||
            !((SelectionItemPattern)item).Current.IsSelected)
            throw new InvalidOperationException("Expected one actual selected appearance item: " + name);
        return selected[0].Current.Name;
    }

    private static (string Theme, string Density) ObserveAppearance(AutomationElement shell)
    {
        RequireCategory(shell, "Appearance", "Interface preferences", russian: false);
        string theme = SelectedAppearanceItem(shell, "Theme");
        string density = SelectedAppearanceItem(shell, "Visual density");
        if (theme is not ("System" or "Light" or "Dark") ||
            density is not ("Comfortable" or "Balanced" or "Compact"))
            throw new InvalidOperationException("Unexpected appearance selection vocabulary.");
        return (theme, density);
    }

    private static void SelectAppearanceItem(AutomationElement shell, string name, string before, string after)
    {
        RequireForeground(shell);
        if (before == after || SelectedAppearanceItem(shell, name) != before)
            throw new InvalidOperationException("Appearance selector baseline changed: " + name);
        AutomationElement combo = AppearanceCombo(shell, name);
        if (combo.Current.IsOffscreen && combo.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
            ((ScrollItemPattern)scroll).ScrollIntoView();
        RequireForeground(shell);
        if (combo.Current.IsOffscreen || !combo.Current.IsEnabled ||
            !combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object expand) ||
            ((ExpandCollapsePattern)expand).Current.ExpandCollapseState != ExpandCollapseState.Collapsed)
            throw new InvalidOperationException("Expected reachable collapsed appearance ComboBox: " + name);
        ((ExpandCollapsePattern)expand).Expand();
        WaitUntil(() => NamedControls(combo, ControlType.ListItem, after).Length == 1,
            "exact appearance item " + name + "/" + after);
        AutomationElement item = NamedControls(combo, ControlType.ListItem, after).Single();
        RequireForeground(shell);
        if (!item.Current.IsEnabled || item.Current.IsOffscreen ||
            !item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object selection))
            throw new InvalidOperationException("Appearance item not reachable/selectable: " + name);
        ((SelectionItemPattern)selection).Select();
        WaitUntil(() => SelectedAppearanceItem(shell, name) == after,
            "actual selected appearance item " + name + "/" + after);
        // Some providers leave the drop-down open after UIA selection. Close only
        // the same owned selector, never send a global key or use another control.
        AutomationElement live = AppearanceCombo(shell, name);
        if (!live.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object liveExpand))
            throw new InvalidOperationException("Appearance selector lost expansion pattern.");
        var state = (ExpandCollapsePattern)liveExpand;
        if (state.Current.ExpandCollapseState == ExpandCollapseState.Expanded)
        {
            RequireForeground(shell);
            state.Collapse();
        }
        WaitUntil(() => AppearanceCombo(shell, name).TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object p) &&
            ((ExpandCollapsePattern)p).Current.ExpandCollapseState == ExpandCollapseState.Collapsed &&
            SelectedAppearanceItem(shell, name) == after, "closed selected appearance ComboBox");
    }

    private static void SelectRussianLanguage(AutomationElement shell)
    {
        // Current direct Settings uses buttons. The separately reviewed native
        // selector modernization may expose a ComboBox instead. Require exactly
        // one supported shape, and never retry with a different shape after an
        // unsuccessful action. Both must produce the actual RU category/body.
        const string label = "Language · UI only";
        WaitUntil(() => NamedControls(shell, ControlType.Button, "Choose Русский").Length +
            NamedControls(shell, ControlType.ComboBox, label).Length == 1, "unique language selector");
        RequireForeground(shell);
        if (NamedControls(shell, ControlType.Button, "Choose Русский").Length == 1)
        {
            RequireName(shell, "Choose English, selected");
            Choose(shell, "Русский", false);
            Console.WriteLine("INFO language selection through named Settings choice button.");
        }
        else
        {
            AutomationElement combo = NamedControls(shell, ControlType.ComboBox, label).Single();
            if (!combo.Current.IsEnabled || !combo.TryGetCurrentPattern(SelectionPattern.Pattern, out object selection) ||
                ((SelectionPattern)selection).Current.GetSelection() is not { Length: 1 } initial ||
                initial[0].Current.Name != "English" ||
                !combo.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object expand))
                throw new InvalidOperationException("Expected English selection and expandable native language selector.");
            if (combo.Current.IsOffscreen && combo.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
                ((ScrollItemPattern)scroll).ScrollIntoView();
            RequireForeground(shell);
            if (combo.Current.IsOffscreen) throw new InvalidOperationException("Language selector not reachable.");
            ((ExpandCollapsePattern)expand).Expand();
            WaitUntil(() => NamedControls(combo, ControlType.ListItem, "Русский").Length == 1,
                "same selector's Russian language item");
            AutomationElement item = NamedControls(combo, ControlType.ListItem, "Русский").Single();
            RequireForeground(shell);
            if (!item.Current.IsEnabled || !item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object choice))
                throw new InvalidOperationException("Russian language item not selectable.");
            ((SelectionItemPattern)choice).Select();
            Console.WriteLine("INFO language selection through native Settings ComboBox.");
        }
        RequireCategory(shell, "Внешний вид", "Настройки интерфейса", russian: true);
    }

    // Caller opens actual import window using existing source picker; no launch.
    internal static void AssertLegacyImportWindow(AutomationElement wizard)
    {
        RequireName(wizard, "Requested validation mode: LegacyStrict · effective mode: NotEstablished until a run receipt is admitted");
        RequireTextPart(wizard, "pinned runtime and explicit approval still required. Not a Qualification result.");
    }

    // Positive control must precede the blocked checks with the same actual profile.
    // No action invocation; a missing host is not proof of mode-specific refusal.
    internal static void AssertReadyLegacyImportWindow(AutomationElement wizard)
    {
        AssertLegacyImportWindow(wizard);
        RequireEnabled(wizard, "Build from Core request…");
        RequireEnabled(wizard, "Capture project and build Core C# HLS…");
    }

    internal static void AssertReadyLegacySpecializedAdd(AutomationElement wizard) =>
        RequireEnabled(wizard, "Export and run Intel 8080 ADD candidate");

    // Requires independent strict control with ready profiles and enabled Core
    // buttons; missing profiles alone cannot establish mode-specific blocking.
    internal static void AssertBlockedImportWindow(AutomationElement wizard, string requestedMode)
    {
        if (!ExplicitModes.Contains(requestedMode, StringComparer.Ordinal))
            throw new ArgumentException("Expected an explicit reader-only mode.", nameof(requestedMode));
        RequireName(wizard, "Requested validation mode: " + requestedMode +
            " · effective mode: NotEstablished until a run receipt is admitted · route Blocked / NotRun; no automatic fallback");
        RequireTextPart(wizard, "Policy v1: reader only. P/E/Q launch blocked until Core binds the result to the publication and the pair is validated. No automatic fallback.");
        RequireDisabled(wizard, "Build from Core request…");
        RequireDisabled(wizard, "Capture project and build Core C# HLS…");
    }

    // Invoke only after the same eligible disposable ADD export plan was
    // independently established under LegacyStrict. Never click the action.
    internal static void AssertBlockedSpecializedAdd(AutomationElement wizard) =>
        RequireDisabled(wizard, "Export and run Intel 8080 ADD candidate");

    private static void AssertAcceptedSample(AutomationElement shell)
    {
        RequireName(shell, SampleTitle);
        RequireName(shell, "Snapshot 1");
        RequireName(shell, "Structural only · not verified");
    }

    private static void AssertSelection(AutomationElement shell, string title, bool russian, bool blocked)
    {
        string prefix = (russian ? "Выбранный запрос: " : "Selected request: ") + title + " · ";
        string status = blocked
            ? russian ? "Заблокирован · NotRun" : "Blocked · NotRun"
            : russian
                ? "Поддерживаемый маршрут C# HLS: существующая строгая семантика; обязательны pinned runtime и явное разрешение. Не результат Qualification."
                : "Supported C# HLS route: existing strict semantics; pinned runtime and explicit approval still required. Not a Qualification result.";
        AssertModeRowAccessibility(shell, title, russian, prefix + status);
    }

    private static void AssertModeRowAccessibility(AutomationElement shell, string? selectedTitle,
        bool russian, string status)
    {
        string[] titles = [russian ? LegacyRu : LegacyEn, .. ExplicitModes];
        WaitUntil(() => NativeModeAccessibilityProbe.TryObserveModeRow(shell, titles,
            selectedTitle, russian, status), "unique accessible mode controls and status: " + status);
        Console.WriteLine("INFO UIA mode row: " + status +
            "; four unique named enabled focusable buttons with InvokePattern; selected count=" +
            (selectedTitle is null ? "0" : "1") + "; status exposed as control-view text.");
    }

    private static void Choose(AutomationElement root, string title, bool russian) =>
        Invoke(root, (russian ? "Выбрать " : "Choose ") + title);

    private static void Invoke(AutomationElement root, string name)
    {
        RequireForeground(root);
        AutomationElement element = FindButton(root, name);
        if (!element.Current.IsEnabled || !element.Current.IsKeyboardFocusable)
            throw new InvalidOperationException("Native action disabled or not keyboard focusable: " + name);
        if (element.Current.IsOffscreen &&
            element.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
            ((ScrollItemPattern)scroll).ScrollIntoView();
        RequireForeground(root);
        if (element.Current.ProcessId != root.Current.ProcessId || !element.Current.IsEnabled ||
            !element.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
            throw new InvalidOperationException("Missing owned enabled UIA InvokePattern: " + name);
        ((InvokePattern)invoke).Invoke();
    }

    private static void RequireEnabled(AutomationElement root, string name)
    {
        WaitUntil(() => root.FindFirst(TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.NameProperty, name),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.IsEnabledProperty, true))) is not null,
            "ready strict positive control " + name);
    }

    private static void RequireDisabled(AutomationElement root, string name)
    {
        if (FindButton(root, name).Current.IsEnabled)
            throw new InvalidOperationException("Blocked route still exposes enabled launch control: " + name);
    }

    private static void RequireName(AutomationElement root, string name) =>
        WaitUntil(() => root.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.NameProperty, name)) is not null,
            "UIA element named " + name);

    private static void RequireTextPart(AutomationElement root, string part) =>
        WaitUntil(() => root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
            .Cast<AutomationElement>().Any(element => element.Current.Name.Contains(part, StringComparison.Ordinal)),
            "accessible text containing " + part);

    private static AutomationElement FindButton(AutomationElement root, string name)
    {
        AutomationElement? match = null;
        WaitUntil(() =>
        {
            AutomationElement[] matches = NamedControls(root, ControlType.Button, name);
            if (matches.Length != 1) return false;
            match = matches[0];
            return true;
        }, "exactly one UIA button named " + name);
        return match!;
    }

    private static void WaitUntil(Func<bool> predicate, string description)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < WaitLimit)
        {
            try { if (predicate()) return; }
            catch (ElementNotAvailableException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            Thread.Sleep(100);
        }
        throw new TimeoutException("Native UIA observation not established: " + description);
    }

    private static void AssertNoNewObservedProcesses(
        HashSet<string> baseline, Func<HashSet<string>> captureKnownProcesses)
    {
        string[] added = captureKnownProcesses().Where(p => !baseline.Contains(p)).ToArray();
        if (added.Length != 0)
            throw new InvalidOperationException("Unexpected known EDA process at passive checkpoint: " + string.Join(", ", added));
    }
}
