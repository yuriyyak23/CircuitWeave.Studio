namespace CircuitWeave.Studio.UIv2.Accessibility;

/// <summary>
/// Source wiring inventory; native keyboard/UIA/Narrator acceptance remains NotRun.
/// Shell owns only the listed chords; Ctrl+F belongs to the active editor/view.
/// </summary>
public static class KeyboardReference
{
    public static IReadOnlyDictionary<string, string> WiredInSource { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Ctrl+O"] = "Native publication picker",
            ["Ctrl+Tab"] = "Switch to most recently used other document",
            ["Ctrl+Shift+Tab"] = "Switch to least recent other document",
            ["Ctrl+W"] = "Close active non-Overview document",
            ["Ctrl+P"] = "Quick Open known views",
            ["Ctrl+Shift+P"] = "UI-only Command Palette",
            ["Esc"] = "Dismiss quick navigation when open",
            ["Alt+Left"] = "Back in open stage tab history",
            ["Alt+Right"] = "Forward in open stage tab history"
        };

    public static IReadOnlyDictionary<string, string> Planned { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Ctrl+O"] = "Open publication",
            ["Ctrl+Tab"] = "Next document",
            ["Ctrl+Shift+Tab"] = "Previous document",
            ["Ctrl+W"] = "Close active document",
            ["Alt+Left"] = "Back in open stage tab history",
            ["Alt+Right"] = "Forward in open stage tab history",
            ["Ctrl+Shift+P"] = "Commands",
            ["Ctrl+F"] = "Find in active document",
            ["F12"] = "Go to exact published source location only"
        };
}

