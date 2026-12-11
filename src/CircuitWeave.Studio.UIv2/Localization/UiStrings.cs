using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Safety;

namespace CircuitWeave.Studio.UIv2.Localization;

public enum UiLanguage { English, Russian }

/// <summary>UI language only; never translate published artifact bytes.</summary>
public static class UiStrings
{
    public static string Label(string english, string russian, UiLanguage language) =>
        language == UiLanguage.Russian ? russian : english;

    public static string Overview(UiLanguage language) =>
        Label("Project Overview", "Обзор проекта", language);

    public static string Settings(UiLanguage language) =>
        Label("Settings & Setup", "Настройки и мастер", language);

    public static string NoProject(UiLanguage language) =>
        Label("No project", "Нет проекта", language);

    public static string Recent(UiLanguage language) =>
        Label("Recent publications", "Недавние публикации", language);

    public static string NoArtifact(UiLanguage language) =>
        Label("No published artifact", "Нет опубликованного артефакта", language);

    // Common presentation labels only. The caller owns the actual state and
    // must not use a label to imply admission, execution or verification.
    public static string NoPublication(UiLanguage language) =>
        Label("No publication", "Нет публикации", language);

    public static string Loading(UiLanguage language) =>
        Label("Loading", "Загрузка", language);

    public static string SnapshotRevision(long revision, UiLanguage language) =>
        Label("Snapshot ", "Снимок ", language) +
        revision.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string StructuralOnlyNotVerified(UiLanguage language) =>
        Label("Structural only · not verified", "Только структурные данные · не верифицировано", language);

    public static string InventoryOnly(UiLanguage language) =>
        Label("Inventory only", "Только инвентаризация", language);

    public static string ApprovalNotRun(UiLanguage language) =>
        Label("Approval: NotRun", "Допуск: NotRun", language);

    public static string PreviousPage(UiLanguage language) =>
        Label("Previous page", "Предыдущая страница", language);

    public static string NextPage(UiLanguage language) =>
        Label("Next page", "Следующая страница", language);

    // Translate the UI-owned prefix, not the supplied stage, node or document
    // identity. Producer values are never looked up as localization keys.
    public static string OpenEngineeringStage(string stage, UiLanguage language) =>
        Label("Open engineering stage ", "Открыть инженерный этап ", language) + stage;

    public static string InspectPublishedGraphNode(string id, UiLanguage language) =>
        Label("Inspect published graph node ", "Просмотреть опубликованный узел графа ", language) + id;

    public static string CloseDocument(string name, UiLanguage language) =>
        Label("Close document ", "Закрыть документ ", language) + name;

    public static string OpenValidatedPublication(UiLanguage language) =>
        Label("Open validated CircuitWeave publication", "Открыть проверенную публикацию CircuitWeave", language);

    // Existing DisplayTrust is presentation-only; it is not an execution result.
    // Keep its English wording as the single source and translate only the
    // closed UI vocabulary. In particular, unknown values cannot imply success.
    public static string TrustLabel(DisplayTrust status, UiLanguage language) =>
        language != UiLanguage.Russian ? TrustPresentation.Label(status) : status switch
        {
            DisplayTrust.NoProject => "Нет проекта",
            DisplayTrust.StructuralOnly => "Только структурные данные",
            DisplayTrust.Unqualified => "Без квалификации",
            DisplayTrust.NotRun => "Не запускалось",
            DisplayTrust.Blocked => "Заблокировано",
            DisplayTrust.Stale => "Устаревший снимок",
            _ => "Неизвестно"
        };

    public static string TrustDetail(DisplayTrust status, UiLanguage language) =>
        language != UiLanguage.Russian ? TrustPresentation.Detail(status) : status switch
        {
            DisplayTrust.NoProject => "Проверенный studio.project.json не загружен.",
            DisplayTrust.StructuralOnly => "Доступна опубликованная структура, а не независимая верификация.",
            DisplayTrust.Unqualified => "Захваченный артефакт или receipt не является аппаратным доказательством.",
            DisplayTrust.NotRun => "Квалифицированный запуск не наблюдался.",
            DisplayTrust.Blocked => "Требуемая возможность или проверка безопасности недоступна.",
            DisplayTrust.Stale => "Может отображаться только предыдущий принятый снимок.",
            _ => "Полномочия отсутствуют"
        };

    /// <summary>Source-wired shell command help only, not a capability or availability check.</summary>
    public static string ShortcutDescription(WorkspaceShortcut shortcut, UiLanguage language) => shortcut switch
    {
        WorkspaceShortcut.OpenPublication => Label("Native publication picker", "Системный диалог выбора публикации", language),
        WorkspaceShortcut.NextRecent => Label("Switch to most recently used other document", "Перейти к другому последнему использованному документу", language),
        WorkspaceShortcut.PreviousRecent => Label("Switch to least recent other document", "Перейти к другому наименее недавно использованному документу", language),
        WorkspaceShortcut.CloseActive => Label("Close active non-Overview document", "Закрыть активный документ, кроме обзора", language),
        WorkspaceShortcut.QuickOpen => Label("Quick Open known views", "Быстрое открытие известных представлений", language),
        WorkspaceShortcut.CommandPalette => Label("UI-only Command Palette", "Палитра команд только интерфейса", language),
        WorkspaceShortcut.DismissPalette => Label("Dismiss quick navigation when open", "Закрыть быструю навигацию, если она открыта", language),
        WorkspaceShortcut.Back => Label("Back in open stage tab history", "Назад по истории открытых вкладок этапов", language),
        WorkspaceShortcut.Forward => Label("Forward in open stage tab history", "Вперёд по истории открытых вкладок этапов", language),
        WorkspaceShortcut.ExactDefinition => Label("Go to exact published source location in Traceability (current HWIR only)", "Перейти к точному опубликованному положению исходника в Traceability (только актуальный HWIR)", language),
        WorkspaceShortcut.None => Label("No shell shortcut", "Нет команды оболочки", language),
        _ => Label("Unknown shell shortcut", "Неизвестная команда оболочки", language)
    };
}
