using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// Cancel only an observed Windows Open picker whose native root owner is
// the exact dedicated test shell. Broker-owned pickers without that observable
// ownership relationship are unsupported by this probe; never guess by title.
internal static class NativePickerCancellationProbe
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(15);
    private static readonly string[] OpenNames = ["Open", "Открытие", "Открыть"];
    private static readonly string[] CancelNames = ["Cancel", "Отмена"];
    private const uint GaRootOwner = 3;

    internal static void CancelOwnedPicker(AutomationElement shell, Action openPicker) =>
        ObserveAndCancel(shell, openPicker, null, null, null);

    // Explicit terminal case only. Post a normal WM_CLOSE to the already
    // owned shell, not to the dialog or a title-matched arbitrary window.
    internal static void CloseWithPendingPicker(AutomationElement shell, Process ownedProcess,
        Action openPicker, Action whileDraining, Action processCheckpoint)
    {
        ArgumentNullException.ThrowIfNull(ownedProcess);
        ArgumentNullException.ThrowIfNull(whileDraining);
        ArgumentNullException.ThrowIfNull(processCheckpoint);
        ObserveAndCancel(shell, openPicker, ownedProcess, whileDraining, processCheckpoint);
    }

    private static void ObserveAndCancel(AutomationElement shell, Action openPicker,
        Process? shutdownProcess, Action? whileDraining, Action? processCheckpoint)
    {
        if (!Environment.UserInteractive)
            throw new InvalidOperationException("Picker observation requires the dedicated interactive test desktop.");
        IntPtr owner = new(shell.Current.NativeWindowHandle);
        uint ownerPid = (uint)shell.Current.ProcessId;
        RequireOwner(owner, ownerPid);
        if (GetForegroundWindow() != owner)
            throw new InvalidOperationException("Refusing to open picker: test shell not foreground.");

        if (shutdownProcess is not null)
        {
            _ = shutdownProcess.Handle;
            shutdownProcess.Refresh();
            if (shutdownProcess.HasExited || shutdownProcess.Id != (int)ownerPid ||
                shutdownProcess.MainWindowHandle != owner)
                throw new InvalidOperationException("Close requires the original caller-owned process and window.");
        }
        openPicker();
        IntPtr picker = IntPtr.Zero;
        uint pickerPid = 0;
        AutomationElement? cancel = null;
        WaitFor(() =>
        {
            RequireOwner(owner, ownerPid);
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == owner ||
                GetAncestor(foreground, GaRootOwner) != owner ||
                !IsWindowVisible(foreground))
                return false;
            if (GetWindowThreadProcessId(foreground, out uint pid) == 0)
                return false;
            AutomationElement dialog = AutomationElement.FromHandle(foreground);
            if (dialog.Current.NativeWindowHandle != foreground.ToInt64() ||
                dialog.Current.ProcessId != (int)pid ||
                !OpenNames.Contains(dialog.Current.Name, StringComparer.OrdinalIgnoreCase))
                return false;
            AutomationElement[] matches = dialog.FindAll(TreeScope.Descendants,
                new AndCondition(Automation.ControlViewCondition,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new OrCondition(CancelNames.Select(name => (Condition)new PropertyCondition(
                        AutomationElement.NameProperty, name)).ToArray())))
                .Cast<AutomationElement>().ToArray();
            if (matches.Length != 1) return false;
            AutomationElement candidate = matches[0];
            if (candidate.Current.ProcessId != (int)pid || !candidate.Current.IsEnabled ||
                candidate.Current.IsOffscreen || !candidate.TryGetCurrentPattern(InvokePattern.Pattern, out _))
                return false;
            picker = foreground;
            pickerPid = pid;
            cancel = candidate;
            return true;
        }, "foreground Open picker owned by exact shell with unique enabled visible Cancel");

        bool SamePendingPicker() => GetForegroundWindow() == picker &&
            GetAncestor(picker, GaRootOwner) == owner && IsWindowVisible(picker) &&
            GetWindowThreadProcessId(picker, out uint pid) != 0 && pid == pickerPid;

        if (shutdownProcess is not null)
        {
            RequireOwner(owner, ownerPid);
            if (shutdownProcess.HasExited || !SamePendingPicker())
                throw new InvalidOperationException("Pending picker or owned process disappeared before close.");
            processCheckpoint!();
            if (shutdownProcess.HasExited || !SamePendingPicker())
                throw new InvalidOperationException("Pending picker changed before close dispatch.");
            const uint WmClose = 0x0010;
            if (!PostMessage(owner, WmClose, IntPtr.Zero, IntPtr.Zero))
                throw new InvalidOperationException("WM_CLOSE post failed (Win32 " + Marshal.GetLastWin32Error() + ").");
            const string closing = "Closing · waiting for owned operations and viewer jobs to return. Dismiss any open native file picker.";
            // A successful post is NOT evidence the handler ran. Observe the
            // actual shell message while the very same picker is still pending.
            WaitFor(() =>
            {
                if (shutdownProcess.HasExited || !SamePendingPicker())
                    throw new InvalidOperationException("Owned process or picker disappeared before Closing/drain observation.");
                RequireOwner(owner, ownerPid);
                processCheckpoint!();
                var messages = shell.FindAll(TreeScope.Descendants,
                    new AndCondition(Automation.ControlViewCondition,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                        new PropertyCondition(AutomationElement.NameProperty, closing)));
                return messages.Count == 1 && messages[0].Current.ProcessId == (int)ownerPid &&
                    !shutdownProcess.HasExited && SamePendingPicker();
            }, "actual Closing/drain status with original picker still pending");
            whileDraining!();
            if (shutdownProcess.HasExited || !SamePendingPicker())
                throw new InvalidOperationException("Original pending picker did not remain open through drain checkpoint.");
            Console.WriteLine("INFO one WM_CLOSE observed by shell; pending owned picker remains open and process remains alive before Cancel.");
        }

        RequireOwner(owner, ownerPid);
        if (GetForegroundWindow() != picker || GetAncestor(picker, GaRootOwner) != owner ||
            !IsWindowVisible(picker) || GetWindowThreadProcessId(picker, out uint currentPid) == 0 ||
            currentPid != pickerPid || cancel is null)
            throw new InvalidOperationException("Picker identity changed before cancellation.");
        // Re-read the exact candidate from the same live dialog and verify its
        // runtime identity immediately before Invoke. No filename or Open click.
        AutomationElement liveDialog = AutomationElement.FromHandle(picker);
        AutomationElement[] liveCandidates = liveDialog.FindAll(TreeScope.Descendants,
            new AndCondition(Automation.ControlViewCondition,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new OrCondition(CancelNames.Select(name => (Condition)new PropertyCondition(
                    AutomationElement.NameProperty, name)).ToArray())))
            .Cast<AutomationElement>().ToArray();
        if (liveCandidates.Length != 1 ||
            !liveCandidates[0].GetRuntimeId().SequenceEqual(cancel.GetRuntimeId()) ||
            liveCandidates[0].Current.ProcessId != (int)pickerPid ||
            !liveCandidates[0].Current.IsEnabled || liveCandidates[0].Current.IsOffscreen ||
            !liveCandidates[0].TryGetCurrentPattern(InvokePattern.Pattern, out object pattern) ||
            GetForegroundWindow() != picker || GetAncestor(picker, GaRootOwner) != owner)
            throw new InvalidOperationException("Picker Cancel identity changed; refusing invocation.");
        Console.WriteLine($"INFO owned Open picker observed: hwnd=0x{picker.ToInt64():X}, pid={pickerPid}; owner hwnd=0x{owner.ToInt64():X}, pid={ownerPid}.");
        ((InvokePattern)pattern).Invoke();
        if (shutdownProcess is not null)
        {
            // No second close, force termination or fabricated completion.
            // Failure cleanup belongs exclusively to the outer owned harness.
            WaitFor(() =>
            {
                processCheckpoint!();
                return shutdownProcess.HasExited &&
                    (!IsWindow(picker) || !IsWindowVisible(picker));
            }, "original owned process exited and pending picker dismissed after Cancel");
            if (shutdownProcess.ExitCode != 0)
                throw new InvalidOperationException("Owned process exited nonzero after picker drain: " + shutdownProcess.ExitCode);
            return;
        }
        WaitFor(() =>
        {
            RequireOwner(owner, ownerPid);
            return GetForegroundWindow() == owner &&
                (!IsWindow(picker) || !IsWindowVisible(picker));
        }, "picker dismissed and original shell naturally foreground");
    }

    private static void RequireOwner(IntPtr owner, uint pid)
    {
        if (owner == IntPtr.Zero || !IsWindow(owner) ||
            GetWindowThreadProcessId(owner, out uint currentPid) == 0 || currentPid != pid)
            throw new InvalidOperationException("Owned shell identity no longer observed.");
    }

    private static void WaitFor(Func<bool> observation, string description)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < WaitLimit)
        {
            try { if (observation()) return; }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }
            Thread.Sleep(100);
        }
        throw new TimeoutException("Native picker observation not established: " + description);
    }

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
}
