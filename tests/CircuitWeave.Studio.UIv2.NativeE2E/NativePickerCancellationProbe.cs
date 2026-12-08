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

    internal static void CancelOwnedPicker(AutomationElement shell, Action openPicker)
    {
        if (!Environment.UserInteractive)
            throw new InvalidOperationException("Picker observation requires the dedicated interactive test desktop.");
        IntPtr owner = new(shell.Current.NativeWindowHandle);
        uint ownerPid = (uint)shell.Current.ProcessId;
        RequireOwner(owner, ownerPid);
        if (GetForegroundWindow() != owner)
            throw new InvalidOperationException("Refusing to open picker: test shell not foreground.");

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
