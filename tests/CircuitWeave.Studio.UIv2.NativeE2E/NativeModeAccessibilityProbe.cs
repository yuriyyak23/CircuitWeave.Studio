using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// Read-only observations for the dedicated Windows test account. UIA
// semantics and system High Contrast are not proof of Narrator speech or
// actual foreground/background contrast in a rendered application.
internal static class NativeModeAccessibilityProbe
{
    private const uint SpiGetHighContrast = 0x0042;
    private const uint HighContrastOn = 0x00000001;

    internal static void RequireContrast(bool expected)
    {
        if (!Environment.UserInteractive)
            throw new InvalidOperationException("High Contrast observation requires an interactive test desktop.");
        HighContrast state = new() { Size = (uint)Marshal.SizeOf<HighContrast>() };
        if (!SystemParametersInfo(SpiGetHighContrast, state.Size, ref state, 0))
            throw new InvalidOperationException("Cannot read actual High Contrast state (Win32 " +
                Marshal.GetLastWin32Error() + ").");
        bool actual = (state.Flags & HighContrastOn) != 0;
        if (actual != expected)
            throw new InvalidOperationException($"Actual system High Contrast={actual} differs from explicit host case={expected}.");
        Console.WriteLine($"INFO system High Contrast={actual} (SPI_GETHIGHCONTRAST, flags=0x{state.Flags:X8}).");
    }

    // One coherent observation: check both selected and unselected exact names
    // for every choice; do not allow an additional hidden/duplicate control in
    // the UIA control view or infer selection from foreground/background color.
    // The caller retries transient UIA states with its existing bounded wait.
    internal static bool TryObserveModeRow(AutomationElement shell, string[] titles,
        string? selectedTitle, bool russian, string expectedStatus)
    {
        int pid = shell.Current.ProcessId;
        if (titles.Length != 4 || titles.Distinct(StringComparer.Ordinal).Count() != 4 ||
            (selectedTitle is not null && !titles.Contains(selectedTitle, StringComparer.Ordinal)))
            throw new ArgumentException("Expected the four exact mode titles and a valid selected title or null.");
        string prefix = russian ? "Выбрать " : "Choose ";
        string suffix = russian ? ", выбрано" : ", selected";
        var runtimeIds = new HashSet<string>(StringComparer.Ordinal);
        int selectedCount = 0;
        foreach (string title in titles)
        {
            string unselected = prefix + title;
            string selected = unselected + suffix;
            AutomationElementCollection matches = shell.FindAll(TreeScope.Descendants,
                new AndCondition(Automation.ControlViewCondition,
                    new OrCondition(new PropertyCondition(AutomationElement.NameProperty, unselected),
                        new PropertyCondition(AutomationElement.NameProperty, selected))));
            if (matches.Count != 1) return false;
            AutomationElement button = matches[0];
            var current = button.Current;
            if (current.ProcessId != pid || current.ControlType != ControlType.Button ||
                !current.IsControlElement || !current.IsEnabled || !current.IsKeyboardFocusable ||
                !button.TryGetCurrentPattern(InvokePattern.Pattern, out _))
                return false;
            if (!runtimeIds.Add(string.Join(",", button.GetRuntimeId()))) return false;
            bool isSelected = current.Name.Equals(selected, StringComparison.Ordinal);
            if (isSelected != string.Equals(title, selectedTitle, StringComparison.Ordinal)) return false;
            if (isSelected) selectedCount++;
            // Offscreen choices are allowed in this semantic observation; the
            // actual focus/viewport scenario independently checks reachability.
        }
        if (selectedCount != (selectedTitle is null ? 0 : 1)) return false;

        // A contradictory stale status is a failure even if the expected
        // text is also present. The existing labels are the UI contract, not
        // a new SelectionItemPattern requirement for ordinary WinUI buttons.
        string statusPrefix = russian ? "Выбранный запрос: " : "Selected request: ";
        string otherPrefix = russian ? "Selected request: " : "Выбранный запрос: ";
        AutomationElement[] statuses = shell.FindAll(TreeScope.Descendants,
                new AndCondition(Automation.ControlViewCondition,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
            .Cast<AutomationElement>().Where(element =>
            {
                string name = element.Current.Name;
                return name.StartsWith(statusPrefix, StringComparison.Ordinal) ||
                    name.StartsWith(otherPrefix, StringComparison.Ordinal);
            }).ToArray();
        return statuses.Length == 1 && statuses[0].Current.ProcessId == pid &&
            statuses[0].Current.IsControlElement &&
            statuses[0].Current.Name.Equals(expectedStatus, StringComparison.Ordinal);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HighContrast
    {
        public uint Size, Flags;
        public IntPtr DefaultScheme; // borrowed OS pointer: never read or free it
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter,
        ref HighContrast data, uint flags);
}
