namespace CircuitWeave.Studio.UIv2.Accessibility;

/// <summary>
/// UIv2-DOCS has native source bindings for Ctrl+O, Ctrl+Tab, Ctrl+Shift+Tab,
/// Ctrl+W and Alt+Left/Right; Windows UIA/Narrator QA remains NotRun.
/// Other listed shortcuts are still strategy only, not implemented or approved.
/// </summary>
public static class KeyboardReference
{
    public static IReadOnlyDictionary<string, string> Planned { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Ctrl+O"] = "Open publication",
            ["Ctrl+Tab"] = "Next document",
            ["Ctrl+Shift+Tab"] = "Previous document",
            ["Ctrl+W"] = "Close active document",
            ["Alt+Left"] = "Back in open tab history",
            ["Alt+Right"] = "Forward in open tab history",
            ["Ctrl+Shift+P"] = "Commands",
            ["Ctrl+F"] = "Find in active document",
            ["F12"] = "Go to exact published source location only"
        };
}

