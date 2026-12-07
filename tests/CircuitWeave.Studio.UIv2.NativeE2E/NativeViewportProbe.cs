using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// Explicit host case, not an instruction to change the desktop's display settings.
internal sealed record NativeViewportCase(int DisplayWidth, int DisplayHeight, int Dpi);

internal static class NativeViewportProbe
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(15);
    private static readonly IntPtr PerMonitorV2 = new(-4);
    private const int Restore = 9, Maximize = 3;
    private const uint NoZOrder = 0x0004, NoActivate = 0x0010, AsyncWindowPos = 0x4000;

    // Run only inside the confirmed disposable native Settings scenario.
    // The callback performs passive UIA checks at each actual window size.
    internal static void Run(AutomationElement shell, NativeViewportCase expected,
        bool disposableAccountConfirmed, Action inspectModeControls)
    {
        if (!disposableAccountConfirmed || !Environment.UserInteractive)
            throw new InvalidOperationException("Viewport probe requires a confirmed dedicated interactive test account.");
        if (!((expected.DisplayWidth == 1366 && expected.DisplayHeight == 768) ||
            (expected.DisplayWidth == 1440 && expected.DisplayHeight == 900)) ||
            expected.Dpi is not (96 or 120 or 144 or 192))
            throw new ArgumentException("Expected a strategy display resolution and DPI (96/120/144/192).", nameof(expected));

        IntPtr hwnd = new(shell.Current.NativeWindowHandle);
        int pid = shell.Current.ProcessId;
        RequireForeground(hwnd, pid);
        if (IsIconic(hwnd))
            throw new InvalidOperationException("Viewport probe cannot begin with a minimized shell.");
        // Use physical screen coordinates; do not modify process/system display settings.
        IntPtr previousContext = SetThreadDpiAwarenessContext(PerMonitorV2);
        if (previousContext == IntPtr.Zero)
            throw NativeFailure("SetThreadDpiAwarenessContext");
        try
        {
            if (GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(hwnd)) != 2)
                throw new InvalidOperationException("Actual shell is not per-monitor DPI aware; cannot establish DPI case.");
            IntPtr monitor = MonitorFromWindow(hwnd, 0);
            if (monitor == IntPtr.Zero)
                throw new InvalidOperationException("No monitor for QA shell.");
            MonitorInfo info = new() { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info))
                throw NativeFailure("GetMonitorInfo");
            if (info.Monitor.Width != expected.DisplayWidth || info.Monitor.Height != expected.DisplayHeight)
                throw new InvalidOperationException($"Actual monitor {info.Monitor.Width}x{info.Monitor.Height} does not match requested matrix case {expected.DisplayWidth}x{expected.DisplayHeight}.");
            RequireCase(hwnd, pid, monitor, expected);
            WindowPlacement original = new() { Length = (uint)Marshal.SizeOf<WindowPlacement>() };
            if (!GetWindowPlacement(hwnd, ref original))
                throw NativeFailure("GetWindowPlacement");
            Rect originalBounds = Bounds(hwnd);
            bool originalMaximized = IsZoomed(hwnd);
            bool changed = false;
            try
            {
                changed = true; // restore placement even after a partially completed request
                if (!originalMaximized && !ShowWindowAsync(hwnd, Maximize))
                    throw NativeFailure("ShowWindowAsync maximize");
                WaitFor(() =>
                {
                    RequireCase(hwnd, pid, monitor, expected);
                    return IsZoomed(hwnd);
                }, "maximized shell");
                Rect max = Bounds(hwnd);
                Observe(hwnd, pid, monitor, expected, "maximized", inspectModeControls);

                RequireCase(hwnd, pid, monitor, expected);
                if (!ShowWindowAsync(hwnd, Restore))
                    throw NativeFailure("ShowWindowAsync restore");
                WaitFor(() =>
                {
                    RequireCase(hwnd, pid, monitor, expected);
                    return !IsZoomed(hwnd) && !IsIconic(hwnd);
                }, "normal shell");

                // Three quarters of the actual work area is only resize stimulus,
                // not an acceptance threshold or an invented layout budget.
                Rect work = info.Work;
                Rect restored = Bounds(hwnd);
                int width = work.Width * 3 / 4, height = work.Height * 3 / 4;
                if (restored.Width == width && restored.Height == height)
                {
                    width = work.Width * 2 / 3;
                    height = work.Height * 2 / 3;
                }
                int x = work.Left + (work.Width - width) / 2;
                int y = work.Top + (work.Height - height) / 2;
                RequireCase(hwnd, pid, monitor, expected);
                if (!SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, NoZOrder | NoActivate | AsyncWindowPos))
                    throw NativeFailure("SetWindowPos");
                WaitFor(() =>
                {
                    RequireCase(hwnd, pid, monitor, expected);
                    Rect current = Bounds(hwnd);
                    return !IsZoomed(hwnd) && !IsIconic(hwnd) &&
                        current.Width > 0 && current.Height > 0 &&
                        current.Width <= max.Width && current.Height <= max.Height &&
                        (current.Width < max.Width || current.Height < max.Height) &&
                        (current.Width != restored.Width || current.Height != restored.Height) &&
                        work.Contains(current);
                }, "smaller, on-work-area normal shell");
                Console.WriteLine($"INFO viewport resize stimulus: {width}x{height} physical outer pixels; actual geometry follows.");
                Observe(hwnd, pid, monitor, expected, "resized normal", inspectModeControls);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL viewport case: " + ex.Message);
                throw;
            }
            finally
            {
                if (changed)
                {
                    // Do not manipulate a different/focus-lost window. The owning
                    // harness must close/reset the disposable shell on failure.
                    RequireForeground(hwnd, pid);
                    if (!SetWindowPlacement(hwnd, ref original))
                        throw NativeFailure("SetWindowPlacement restore original");
                    WaitFor(() =>
                    {
                        RequireCase(hwnd, pid, monitor, expected);
                        return IsZoomed(hwnd) == originalMaximized && !IsIconic(hwnd) &&
                            Bounds(hwnd).SameAs(originalBounds);
                    }, "original shell placement");
                    Console.WriteLine("INFO viewport original shell placement restored.");
                }
            }
        }
        finally
        {
            if (SetThreadDpiAwarenessContext(previousContext) == IntPtr.Zero)
                throw NativeFailure("Restore thread DPI awareness context");
        }
        Console.WriteLine($"PASS scoped Settings viewport case {expected.DisplayWidth}x{expected.DisplayHeight} at {expected.Dpi} DPI; actual maximize/resize, mode-control focus, original placement restored.");
        Console.WriteLine("NotRun: full stage central-content geometry, screenshot review, Narrator/High Contrast, system DPI transitions, other matrix cases, native benchmark and release acceptance.");
    }

    private static void Observe(IntPtr hwnd, int pid, IntPtr monitor, NativeViewportCase expected,
        string phase, Action inspectModeControls)
    {
        RequireCase(hwnd, pid, monitor, expected);
        Rect before = Bounds(hwnd);
        if (!GetClientRect(hwnd, out Rect client) || client.Width <= 0 || client.Height <= 0)
            throw new InvalidOperationException("Cannot observe positive client geometry.");
        Console.WriteLine($"INFO viewport {phase}: monitor={expected.DisplayWidth}x{expected.DisplayHeight}; window DPI={GetDpiForWindow(hwnd)}; outer={before.Width}x{before.Height}; client={client.Width}x{client.Height}");
        inspectModeControls();
        RequireCase(hwnd, pid, monitor, expected);
        if (!Bounds(hwnd).SameAs(before))
            throw new InvalidOperationException("Shell geometry changed during scoped viewport observation.");
    }

    private static void RequireCase(IntPtr hwnd, int pid, IntPtr monitor, NativeViewportCase expected)
    {
        RequireForeground(hwnd, pid);
        if (MonitorFromWindow(hwnd, 0) != monitor || GetDpiForWindow(hwnd) != (uint)expected.Dpi)
            throw new InvalidOperationException("Actual monitor or per-monitor window DPI differs from the requested case.");
    }

    private static void RequireForeground(IntPtr hwnd, int pid)
    {
        if (hwnd == IntPtr.Zero || GetForegroundWindow() != hwnd ||
            GetWindowThreadProcessId(hwnd, out uint actualPid) == 0 || actualPid != (uint)pid)
            throw new InvalidOperationException("Viewport operation refused: expected native shell is not foreground.");
    }

    private static Rect Bounds(IntPtr hwnd) =>
        GetWindowRect(hwnd, out Rect rect) ? rect : throw NativeFailure("GetWindowRect");

    private static void WaitFor(Func<bool> predicate, string description)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < WaitLimit)
        {
            if (predicate()) return;
            Thread.Sleep(100);
        }
        throw new TimeoutException("Native viewport observation not established: " + description);
    }

    private static InvalidOperationException NativeFailure(string operation) =>
        new(operation + " failed (Win32 " + Marshal.GetLastWin32Error() + ").");

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public readonly bool Contains(Rect r) =>
            r.Left >= Left && r.Top >= Top && r.Right <= Right && r.Bottom <= Bottom;
        public readonly bool SameAs(Rect r) =>
            Left == r.Left && Top == r.Top && Right == r.Right && Bottom == r.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public uint Length, Flags, ShowCommand;
        public Point MinPosition, MaxPosition;
        public Rect NormalPosition;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(IntPtr hwnd, ref WindowPlacement placement);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPlacement(IntPtr hwnd, ref WindowPlacement placement);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);
}
