namespace CircuitWeave.Studio.UIv2.Accessibility;

/// <summary>
/// Planned default accelerators. Actual native bindings are phased in with UIA QA;
/// recording a shortcut here does not imply keyboard acceptance was tested.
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
            ["Ctrl+Shift+P"] = "Commands",
            ["Ctrl+F"] = "Find in active document",
            ["F12"] = "Go to exact published source location only"
        };
}

