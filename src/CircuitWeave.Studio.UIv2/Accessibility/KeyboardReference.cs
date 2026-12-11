using System.Collections.ObjectModel;
using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Accessibility;

/// <summary>
/// Source wiring inventory; native keyboard/UIA/Narrator acceptance remains NotRun.
/// Shell owns only the listed chords; Ctrl+F belongs to the active editor/view.
/// F12 is source-wired but only resolves a current, exact published HWIR source target.
/// </summary>
public static class KeyboardReference
{
    // Do not change resolver behavior here. This is read-only presentation of
    // the existing WorkspaceShortcutIndex and StudioRoot dispatch.
    private static readonly (string Chord, WorkspaceShortcut Command)[] Wired =
    [
        ("Ctrl+O", WorkspaceShortcut.OpenPublication),
        ("Ctrl+Tab", WorkspaceShortcut.NextRecent),
        ("Ctrl+Shift+Tab", WorkspaceShortcut.PreviousRecent),
        ("Ctrl+W", WorkspaceShortcut.CloseActive),
        ("Ctrl+P", WorkspaceShortcut.QuickOpen),
        ("Ctrl+Shift+P", WorkspaceShortcut.CommandPalette),
        ("Esc", WorkspaceShortcut.DismissPalette),
        ("Alt+Left", WorkspaceShortcut.Back),
        ("Alt+Right", WorkspaceShortcut.Forward),
        ("F12", WorkspaceShortcut.ExactDefinition),
    ];

    // Historical design intent, including commands already implemented.
    // Preserve this API for callers; it is not a list of unimplemented commands.
    private static readonly (string Chord, string English, string Russian)[] Intended =
    [
        ("Ctrl+O", "Open publication", "Открыть публикацию"),
        ("Ctrl+Tab", "Next document", "Следующий документ"),
        ("Ctrl+Shift+Tab", "Previous document", "Предыдущий документ"),
        ("Ctrl+W", "Close active document", "Закрыть активный документ"),
        ("Alt+Left", "Back in open stage tab history", "Назад по истории открытых вкладок этапов"),
        ("Alt+Right", "Forward in open stage tab history", "Вперёд по истории открытых вкладок этапов"),
        ("Ctrl+Shift+P", "Commands", "Команды"),
        ("Ctrl+F", "Find in active document", "Поиск в активном документе"),
        ("F12", "Go to exact published source location only", "Перейти только к точному опубликованному положению исходника"),
    ];

    public static IReadOnlyDictionary<string, string> WiredInSource { get; } =
        BuildWired(UiLanguage.English);
    private static IReadOnlyDictionary<string, string> RussianWired { get; } =
        BuildWired(UiLanguage.Russian);

    public static IReadOnlyDictionary<string, string> Planned { get; } =
        BuildIntended(UiLanguage.English);
    private static IReadOnlyDictionary<string, string> RussianIntended { get; } =
        BuildIntended(UiLanguage.Russian);

    public static IReadOnlyDictionary<string, string> WiredInSourceFor(UiLanguage language) =>
        language == UiLanguage.Russian ? RussianWired : WiredInSource;

    public static IReadOnlyDictionary<string, string> PlannedFor(UiLanguage language) =>
        language == UiLanguage.Russian ? RussianIntended : Planned;

    private static IReadOnlyDictionary<string, string> BuildWired(UiLanguage language) =>
        new ReadOnlyDictionary<string, string>(Wired.ToDictionary(
            row => row.Chord, row => UiStrings.ShortcutDescription(row.Command, language), StringComparer.Ordinal));

    private static IReadOnlyDictionary<string, string> BuildIntended(UiLanguage language) =>
        new ReadOnlyDictionary<string, string>(Intended.ToDictionary(
            row => row.Chord, row => UiStrings.Label(row.English, row.Russian, language), StringComparer.Ordinal));
}
