using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5 / V2-UX1 / V2-NATIVE-01 D-only. BASE owns explicit no-project
// launch (omit project argument; explicit pinned profile), cleanup and CLI.
// Only actual presentation gates and owned picker cancellation are observed.
internal static class NativeNoProjectScenario
{
    private const string OpenButton = "Open validated Studio project manifest";
    private const string SearchName = "Search quick navigation; Enter selects first match";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    internal static void Run(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string profilePath, string profileSha256,
        Action openCommands, Func<HashSet<string>> captureKnownProcesses)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !disposableAccountConfirmed)
            throw new InvalidOperationException("Confirmed dedicated interactive Windows desktop required.");
        ArgumentNullException.ThrowIfNull(openCommands);
        ArgumentNullException.ThrowIfNull(captureKnownProcesses);
        _ = ownedProcess.Handle;
        int pid = ownedProcess.Id;
        DateTime started = ownedProcess.StartTime.ToUniversalTime();
        IntPtr hwnd = new(shell.Current.NativeWindowHandle);
        string run = Guid.NewGuid().ToString("N");

        void Owner()
        {
            ownedProcess.Refresh();
            if (ownedProcess.HasExited || ownedProcess.StartTime.ToUniversalTime() != started ||
                hwnd == IntPtr.Zero || ownedProcess.MainWindowHandle != hwnd ||
                new IntPtr(shell.Current.NativeWindowHandle) != hwnd || shell.Current.ProcessId != pid ||
                GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out uint windowPid) == 0 ||
                windowPid != (uint)pid || captureKnownProcesses().Count != 0)
                throw new InvalidOperationException("Lost original foreground process or passive process checkpoint.");
        }

        void Pins()
        {
            Owner();
            string image = ownedProcess.MainModule?.FileName ??
                throw new InvalidOperationException("Cannot inspect owned apphost.");
            if (!Path.GetFullPath(image).Equals(Path.GetFullPath(apphostPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Owned image differs from pinned apphost.");
            Pin(image, apphostSha256);
            Pin(profilePath, profileSha256);
        }

        AutomationElement[] Find(AutomationElement root, ControlType type, string? name = null) =>
            root.FindAll(TreeScope.Descendants, new AndCondition(Automation.ControlViewCondition,
                new PropertyCondition(AutomationElement.ControlTypeProperty, type)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == pid &&
                    (name is null || e.Current.Name == name)).ToArray();
        AutomationElement? Unique(AutomationElement[] rows, string name)
        {
            if (rows.Length > 1) throw new InvalidOperationException("Ambiguous native control: " + name);
            return rows.SingleOrDefault();
        }
        AutomationElement? Named(ControlType type, string name) => Unique(Find(shell, type, name), name);
        string[] Labels() => Find(shell, ControlType.Text).Select(e => e.Current.Name).ToArray();
        bool NoProject()
        {
            string[] labels = Labels();
            if (labels.Any(n => n.StartsWith("Snapshot ", StringComparison.Ordinal) ||
                n == "Structural only · not verified" || n.StartsWith("REFUSED:", StringComparison.Ordinal)))
                throw new InvalidOperationException("Unexpected publication or refusal in empty workspace case.");
            AutomationElement? tabs = Named(ControlType.Tab, "Engineering document tabs");
            if (tabs is null) return false;
            AutomationElement[] documents = Find(tabs, ControlType.TabItem);
            return labels.Contains("No project") && labels.Contains("No publication") &&
                !labels.Contains("Loading") && labels.Contains("Start with a published Studio project") &&
                documents.Length == 1 && documents[0].Current.Name == "Project Overview" &&
                documents[0].TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern) &&
                ((SelectionItemPattern)pattern).Current.IsSelected &&
                Named(ControlType.Button, OpenButton)?.Current.IsEnabled == true;
        }

        void Wait(Func<bool> observation, string description)
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.Elapsed < Limit)
            {
                Owner();
                try { if (NoProject() && observation() && timer.Elapsed < Limit) return; }
                catch (ElementNotAvailableException) { }
                catch (COMException) { }
                Thread.Sleep(100);
            }
            throw new TimeoutException("Native empty-workspace observation not established: " + description);
        }

        AutomationElement Reach(ControlType type, string name)
        {
            Wait(() => Named(type, name)?.Current.IsEnabled == true, name);
            AutomationElement control = Named(type, name) ??
                throw new InvalidOperationException("Control disappeared: " + name);
            if (control.Current.IsOffscreen && control.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scroll))
                ((ScrollItemPattern)scroll).ScrollIntoView();
            Owner();
            if (!control.Current.IsEnabled || control.Current.IsOffscreen || !NoProject())
                throw new InvalidOperationException("Control not reachable in empty workspace: " + name);
            return control;
        }
        void Invoke(string name)
        {
            AutomationElement control = Reach(ControlType.Button, name);
            if (!control.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern))
                throw new InvalidOperationException("Missing InvokePattern: " + name);
            ((InvokePattern)pattern).Invoke();
        }

        ValuePattern Search()
        {
            AutomationElement edit = Reach(ControlType.Edit, SearchName);
            if (!edit.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern) ||
                ((ValuePattern)pattern).Current.IsReadOnly)
                throw new InvalidOperationException("Missing writable command search.");
            return (ValuePattern)pattern;
        }
        void Query(string value)
        {
            Owner();
            Search().SetValue(value);
            Wait(() =>
            {
                AutomationElement? edit = Named(ControlType.Edit, SearchName);
                return edit is not null && edit.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern) &&
                    ((ValuePattern)pattern).Current.Value == value;
            }, "exact command query");
        }
        void RequireCommand(string query, bool enabled)
        {
            Query(query);
            Wait(() =>
            {
                AutomationElement[] commands = Find(shell, ControlType.Button)
                    .Where(e => e.Current.Name.StartsWith("Perform UI action ", StringComparison.Ordinal)).ToArray();
                return commands.Length == 1 && commands[0].Current.Name == "Perform UI action " + query &&
                    commands[0].Current.IsEnabled == enabled;
            }, "unique command and presentation gate: " + query);
        }

        Pins();
        Wait(() => true, "fresh no-project Overview");
        // Read actual menu state via the native MenuBar item, not command model.
        // If a provider cannot expose this standard pattern, the case fails;
        // it does not substitute an inferred menu state from the palette.
        AutomationElement file = Reach(ControlType.MenuItem, "File");
        if (!file.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object expansion) ||
            ((ExpandCollapsePattern)expansion).Current.ExpandCollapseState != ExpandCollapseState.Collapsed)
            throw new InvalidOperationException("File menu does not expose a collapsed native menu pattern.");
        ((ExpandCollapsePattern)expansion).Expand();
        Wait(() => Named(ControlType.MenuItem, "Open publication…")?.Current.IsEnabled == true &&
            Named(ControlType.MenuItem, "Refresh validated publication")?.Current.IsEnabled == false &&
            Named(ControlType.MenuItem, "Cancel loading")?.Current.IsEnabled == false,
            "actual no-project File menu command gates");
        Owner();
        ((ExpandCollapsePattern)expansion).Collapse();
        Wait(() => ((ExpandCollapsePattern)expansion).Current.ExpandCollapseState == ExpandCollapseState.Collapsed,
            "File menu collapsed");

        Owner();
        openCommands(); // existing Edit > UI Commands, no other action
        Wait(() => Labels().Contains("UI Commands · read-only shell") &&
            Named(ControlType.Edit, SearchName) is not null, "actual command palette");
        RequireCommand("Refresh publication", enabled: false);
        RequireCommand("Cancel loading", enabled: false);
        RequireCommand("Open publication", enabled: true);
        Query("qa-no-ui-command-match-7dc49f9d1c5b");
        Wait(() => Labels().Contains("No matching UI routes or commands. No source files or tool binaries were searched.") &&
            !Find(shell, ControlType.Button).Any(e => e.Current.Name.StartsWith("Perform UI action ", StringComparison.Ordinal)),
            "negative allowlisted command query");
        Invoke("Close quick navigation");
        Wait(() => Named(ControlType.Edit, SearchName) is null && !Labels().Contains("UI Commands · read-only shell"),
            "command palette actually closed");
        Pins();

        // An actual Open picker cancellation must preserve the no-project
        // workspace and return keyboard focus to the invoking Overview button.
        for (int i = 0; i < 2; i++)
        {
            AutomationElement anchor = Reach(ControlType.Button, OpenButton);
            if (!anchor.Current.IsKeyboardFocusable)
                throw new InvalidOperationException("Overview open button cannot receive keyboard focus.");
            Owner();
            anchor.SetFocus();
            bool ExactFocus()
            {
                AutomationElement? live = Named(ControlType.Button, OpenButton);
                AutomationElement? focus = AutomationElement.FocusedElement;
                return live is not null && focus is not null && focus.Current.ProcessId == pid &&
                    focus.Current.Name == OpenButton && focus.Current.ControlType == ControlType.Button &&
                    focus.Current.HasKeyboardFocus && focus.Current.IsEnabled && !focus.Current.IsOffscreen &&
                    focus.GetRuntimeId().SequenceEqual(live.GetRuntimeId());
            }
            Wait(ExactFocus, "actual Overview open-button focus");
            NativePickerCancellationProbe.CancelOwnedPicker(shell, () =>
            {
                Owner();
                if (!ExactFocus()) throw new InvalidOperationException("Picker anchor focus changed.");
                Invoke(OpenButton);
            });
            Wait(ExactFocus, "actual restored focus after owned picker cancellation");
            Pins();
        }
        Console.WriteLine(JsonSerializer.Serialize(new { kind = "native-no-project-observation", run, pid, started,
            apphostSha256, profileSha256, menuGates = true, paletteGates = true, negativeQuery = true,
            ownedPickerCancellations = 2, restoredFocus = true, acceptance = "NotEstablished" }));
        // No actual publication import/admission, runtime gate invocation,
        // full keyboard-only traversal, or continuous process isolation claim.
    }

    private static void Pin(string path, string expected)
    {
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new ArgumentException("Independent SHA-256 required.");
        using FileStream stream = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pinned file identity mismatch.");
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
