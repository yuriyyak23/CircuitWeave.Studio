using CircuitWeave.Studio.WinUI.DesignSystem;
namespace CircuitWeave.Studio.WinUI.Accessibility;

/// <summary>
/// UI-only shortcuts. The caller owns focus and never delegates a shortcut to a
/// compiler, filesystem scanner or ToolProvider. No artifact identifiers are parsed.
/// </summary>
internal enum Ux14Shortcut
{
    None, QuickOpen, Commands, Find, NextTab, Definition, Back, Forward, Escape
}

internal static class Ux14Keyboard
{
    internal static Ux14Shortcut Resolve(string key, bool control, bool shift, bool alt)
    {
        if (control && !alt)
            return key switch
            {
                "P" => shift ? Ux14Shortcut.Commands : Ux14Shortcut.QuickOpen,
                "F" when !shift => Ux14Shortcut.Find,
                "Tab" when !shift => Ux14Shortcut.NextTab,
                _ => Ux14Shortcut.None
            };
        if (alt && !control && !shift)
            return key switch
            {
                "Left" => Ux14Shortcut.Back,
                "Right" => Ux14Shortcut.Forward,
                _ => Ux14Shortcut.None
            };
        if (!control && !alt && !shift)
            return key switch
            {
                "F12" => Ux14Shortcut.Definition,
                "Escape" => Ux14Shortcut.Escape,
                _ => Ux14Shortcut.None
            };
        return Ux14Shortcut.None;
    }
}

/// <summary>
/// Selects the actual keyboard-navigation owner. UX02 document history and MRU
/// must not be blocked by the legacy navigation history or tab count.
/// These methods are pure and can be tested without WinUI/EDA.
/// </summary>
internal static class Ux14ShortcutPolicy
{
    internal static bool CanCycle(bool useDocuments, int legacyTabs, int documentTabs) =>
        (useDocuments ? documentTabs : legacyTabs) > 1;

    internal static bool CanTravel(bool useDocuments, bool documentHasDestination,
        bool legacyHistoryCurrent, bool legacyHasDestination) =>
        useDocuments ? documentHasDestination : legacyHistoryCurrent && legacyHasDestination;
}

/// <summary>
/// Bounded back/forward navigation per accepted snapshot revision. This state
/// never participates in identity/provenance validation and cannot launch tools.
/// </summary>
internal sealed record Ux14History(
    IReadOnlyList<string> Back, IReadOnlyList<string> Forward, long Revision)
{
    internal const int Limit = 32;
    internal static Ux14History Empty(long revision) =>
        new(Array.Empty<string>(), Array.Empty<string>(), revision);

    internal Ux14History Push(string current, string next, long revision)
    {
        Ux14History safe = revision == Revision ? this : Empty(revision);
        if (string.Equals(current, next, StringComparison.Ordinal))
            return safe;
        return safe with
        {
            Back = safe.Back.Append(current).TakeLast(Limit).ToArray(),
            Forward = Array.Empty<string>()
        };
    }

    internal (Ux14History History, string? Destination) Travel(
        string current, long revision, bool backwards)
    {
        Ux14History safe = revision == Revision ? this : Empty(revision);
        IReadOnlyList<string> source = backwards ? safe.Back : safe.Forward;
        if (source.Count == 0) return (safe, null);
        string destination = source[^1];
        string[] remaining = source.Take(source.Count - 1).ToArray();
        if (backwards)
            return (safe with
            {
                Back = remaining,
                Forward = safe.Forward.Append(current).TakeLast(Limit).ToArray()
            }, destination);
        return (safe with
        {
            Back = safe.Back.Append(current).TakeLast(Limit).ToArray(),
            Forward = remaining
        }, destination);
    }
}

/// <summary>Only user-facing shell text is translated; stable panel IDs are not.</summary>
internal static class Ux14ShellText
{
    internal static string Panel(string identifier, bool russian) =>
        !russian ? identifier : identifier switch
        {
            "Architecture" => "Архитектура",
            "HWIR Graph" => "Граф HWIR",
            "Traceability" => "Прослеживаемость",
            "Physical" => "Физические отчёты",
            "Engineering Analytics" => "Инженерная аналитика",
            "Source Map" => "Карта исходников",
            "SystemVerilog" => "SystemVerilog",
            "Waveforms" => "Сигналы",
            "Retire Traces" => "Трассы retire",
            "CPU Inspector" => "Инспектор CPU",
            "Verification" => "Верификация",
            "IP Providers" => "Поставщики IP",
            "Diagnostics" => "Диагностика",
            "Settings" => "Настройки",
            _ => identifier
        };

    internal static string Label(string english, string russian, bool useRussian) =>
        useRussian ? russian : english;

    // Spoken status definitions are UI-only. They never classify evidence.
    internal static string StatusMeaning(StudioDisplayStatus status) => status switch
    {
        StudioDisplayStatus.NoProject => "Нет загруженного и проверенного опубликованного проекта.",
        StudioDisplayStatus.NoArtifact => "В принятой публикации нет этого артефакта.",
        StudioDisplayStatus.StructuralOnly => "Доступна только структура; независимое подтверждение оборудования отсутствует.",
        StudioDisplayStatus.NotRun => "Проверка или действие ещё не выполнялись.",
        StudioDisplayStatus.Unqualified => "Наблюдение или квитанция инструмента не являются независимой верификацией.",
        StudioDisplayStatus.Blocked => "Предусловие, политика безопасности или согласование блокирует действие.",
        StudioDisplayStatus.Stale => "Сохранён предыдущий принятый снимок; актуальность файлов не подтверждена.",
        StudioDisplayStatus.Truncated => "Показана ограниченная часть данных; полнота не подразумевается.",
        StudioDisplayStatus.Unsupported => "Для этих данных нет поддерживаемого представления.",
        StudioDisplayStatus.Error => "Чтение или действие завершилось ошибкой; новый снимок не принят.",
        _ => "Нет поддерживаемой классификации; успех не следует предполагать."
    };
}
