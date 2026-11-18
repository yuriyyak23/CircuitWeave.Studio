namespace CircuitWeave.Studio.UIv2.Commands;

/// <summary>Native shell shortcuts never invoke published code or a tool.</summary>
public enum WorkspaceShortcut
{
    None, OpenPublication, NextRecent, PreviousRecent, CloseActive,
    QuickOpen, CommandPalette, DismissPalette, Back, Forward, ExactDefinition
}

public static class WorkspaceShortcutIndex
{
    public static WorkspaceShortcut Resolve(string? key, bool ctrl, bool shift, bool alt)
    {
        if (alt) return !ctrl && !shift ? key switch
        {
            "Left" => WorkspaceShortcut.Back,
            "Right" => WorkspaceShortcut.Forward,
            _ => WorkspaceShortcut.None
        } : WorkspaceShortcut.None;
        if (ctrl) return key switch
        {
            "O" when !shift => WorkspaceShortcut.OpenPublication,
            "Tab" when !shift => WorkspaceShortcut.NextRecent,
            "Tab" when shift => WorkspaceShortcut.PreviousRecent,
            "W" when !shift => WorkspaceShortcut.CloseActive,
            "P" when !shift => WorkspaceShortcut.QuickOpen,
            "P" when shift => WorkspaceShortcut.CommandPalette,
            // Ctrl+F is owned by the active editor/graph/waveform.
            _ => WorkspaceShortcut.None
        };
        return !shift && key == "Escape" ? WorkspaceShortcut.DismissPalette :
            !shift && key == "F12" ? WorkspaceShortcut.ExactDefinition : WorkspaceShortcut.None;
    }
}
