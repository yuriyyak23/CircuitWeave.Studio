namespace CircuitWeave.Studio.UIv2.Qa;

/// <summary>Windows-native acceptance scenarios, not assertions of execution.</summary>
public static class ScenarioCatalog
{
    public static IReadOnlyList<string> Required { get; } =
    [
        "No project first launch",
        "Valid immutable publication",
        "Wrong SHA and length refusal",
        "Cancelled picker",
        "Cancelled and superseded load",
        "Project switch with stale selected node",
        "All eight workflow tiles",
        "MenuBar keyboard and mouse",
        "Tabs activate/close/no duplicate active",
        "1366x768 and 1440x900 window sizes",
        "100/125/150/200 percent DPI",
        "High Contrast and Narrator",
        "No EDA auto-launch on opening stages"
    ];
}

