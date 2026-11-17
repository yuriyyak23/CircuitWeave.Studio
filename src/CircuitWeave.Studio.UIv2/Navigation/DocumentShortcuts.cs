namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>
/// Pure chord classifier. Native event routing lives in WorkspaceLayout/StudioRoot;
/// this model is independently smoke-testable without WinUI/Windows input APIs.
/// </summary>
public enum DocumentShortcut
{
    None, OpenPublication, CloseActive, NextTab, PreviousTab, Back, Forward
}

public static class DocumentShortcutResolver
{
    public static DocumentShortcut Resolve(string? key, bool control,
        bool shift, bool alt)
    {
        if (string.IsNullOrWhiteSpace(key)) return DocumentShortcut.None;
        if (alt && !control && !shift)
            return key switch
            {
                "Left" => DocumentShortcut.Back,
                "Right" => DocumentShortcut.Forward,
                _ => DocumentShortcut.None
            };
        if (!control || alt) return DocumentShortcut.None;
        return key switch
        {
            "O" when !shift => DocumentShortcut.OpenPublication,
            "W" when !shift => DocumentShortcut.CloseActive,
            "Tab" when shift => DocumentShortcut.PreviousTab,
            "Tab" => DocumentShortcut.NextTab,
            _ => DocumentShortcut.None
        };
    }
}
