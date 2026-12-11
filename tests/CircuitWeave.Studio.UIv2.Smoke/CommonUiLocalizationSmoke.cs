using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Safety;

internal static class CommonUiLocalizationSmoke
{
    // BASE registers this isolated pure suite in the existing smoke entry point.
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Common UI localization: " + name);
            checks++;
        }

        void Pair(Func<UiLanguage, string> label, string en, string ru)
        {
            Check(label(UiLanguage.English) == en, "English: " + en);
            Check(label(UiLanguage.Russian) == ru, "Russian: " + en);
            Check(label((UiLanguage)12345) == en, "Unknown language fallback: " + en);
        }

        Pair(UiStrings.NoProject, "No project", "Нет проекта");
        Pair(UiStrings.NoPublication, "No publication", "Нет публикации");
        Pair(UiStrings.Loading, "Loading", "Загрузка");
        Pair(UiStrings.StructuralOnlyNotVerified, "Structural only · not verified",
            "Только структурные данные · не верифицировано");
        Pair(UiStrings.InventoryOnly, "Inventory only", "Только инвентаризация");
        Pair(UiStrings.ApprovalNotRun, "Approval: NotRun", "Допуск: NotRun");
        Pair(UiStrings.PreviousPage, "Previous page", "Предыдущая страница");
        Pair(UiStrings.NextPage, "Next page", "Следующая страница");
        Pair(UiStrings.OpenValidatedPublication, "Open validated CircuitWeave publication",
            "Открыть проверенную публикацию CircuitWeave");
        Pair(language => UiStrings.SnapshotRevision(0, language), "Snapshot 0", "Снимок 0");
        Pair(language => UiStrings.SnapshotRevision(long.MaxValue, language),
            "Snapshot 9223372036854775807", "Снимок 9223372036854775807");

        // A producer identity that happens to match a UI label must not be translated.
        // Include diagnostic codes, Unicode, whitespace, and formatting punctuation.
        foreach (string value in new[] { "Loading", "NotRun", "CWHLS1017",
            "node:Ω/0 {0}", "  exact-id  ", "" })
        {
            Pair(language => UiStrings.OpenEngineeringStage(value, language),
                "Open engineering stage " + value, "Открыть инженерный этап " + value);
            Pair(language => UiStrings.InspectPublishedGraphNode(value, language),
                "Inspect published graph node " + value, "Просмотреть опубликованный узел графа " + value);
            Pair(language => UiStrings.CloseDocument(value, language),
                "Close document " + value, "Закрыть документ " + value);
        }

        // Existing common labels remain available and unchanged.
        Pair(UiStrings.Overview, "Project Overview", "Обзор проекта");
        Pair(UiStrings.Settings, "Settings & Setup", "Настройки и мастер");
        Pair(UiStrings.Recent, "Recent publications", "Недавние публикации");
        Pair(UiStrings.NoArtifact, "No published artifact", "Нет опубликованного артефакта");

        // Existing trust semantics must remain distinct in both languages.
        var states = new (DisplayTrust State, string RussianLabel, string RussianDetail)[]
        {
            (DisplayTrust.NoProject, "Нет проекта", "Проверенный studio.project.json не загружен."),
            (DisplayTrust.StructuralOnly, "Только структурные данные", "Доступна опубликованная структура, а не независимая верификация."),
            (DisplayTrust.Unqualified, "Без квалификации", "Захваченный артефакт или receipt не является аппаратным доказательством."),
            (DisplayTrust.NotRun, "Не запускалось", "Квалифицированный запуск не наблюдался."),
            (DisplayTrust.Blocked, "Заблокировано", "Требуемая возможность или проверка безопасности недоступна."),
            (DisplayTrust.Stale, "Устаревший снимок", "Может отображаться только предыдущий принятый снимок."),
            ((DisplayTrust)12345, "Неизвестно", "Полномочия отсутствуют")
        };
        foreach (var state in states)
        {
            Pair(language => UiStrings.TrustLabel(state.State, language),
                TrustPresentation.Label(state.State), state.RussianLabel);
            Pair(language => UiStrings.TrustDetail(state.State, language),
                TrustPresentation.Detail(state.State), state.RussianDetail);
            Check(!TrustPresentation.GrantsHardwareVerification(state.State),
                "No hardware verification grant: " + state.State);
        }
        Check(states.Select(state => UiStrings.TrustLabel(state.State, UiLanguage.Russian))
            .Distinct(StringComparer.Ordinal).Count() == states.Length,
            "Russian trust states are distinct");
        Check(states.Select(state => UiStrings.TrustLabel(state.State, UiLanguage.English))
            .Distinct(StringComparer.Ordinal).Count() == states.Length,
            "English trust states are distinct");

        // Test the shared DIP defaults without implying native layout acceptance.
        var compact = DensityMetrics.For(VisualDensity.Compact);
        var balanced = DensityMetrics.For(VisualDensity.Balanced);
        var comfortable = DensityMetrics.For(VisualDensity.Comfortable);
        Check(compact == new DensityMetrics(4, 8, 7), "Compact density metrics");
        Check(balanced == new DensityMetrics(8, 16, 10), "Balanced legacy metrics");
        Check(comfortable == new DensityMetrics(12, 24, 14), "Comfortable density metrics");
        Check(DensityMetrics.For((VisualDensity)12345) == balanced, "Unknown density fallback");
        Check(DensityMetrics.For(AppearancePreferences.Default.Density) == balanced,
            "Default appearance remains balanced");
        Check(compact.Gap < balanced.Gap && balanced.Gap < comfortable.Gap,
            "Density gap ordering");
        Check(compact.Padding < balanced.Padding && balanced.Padding < comfortable.Padding,
            "Density padding ordering");
        Check(compact.SettingsSpacing < balanced.SettingsSpacing &&
            balanced.SettingsSpacing < comfortable.SettingsSpacing, "Settings spacing ordering");

        // Source-wired descriptions preserve EN wording and do not claim native acceptance.
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.OpenPublication, language),
            "Native publication picker", "Системный диалог выбора публикации");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.NextRecent, language),
            "Switch to most recently used other document", "Перейти к другому последнему использованному документу");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.PreviousRecent, language),
            "Switch to least recent other document", "Перейти к другому наименее недавно использованному документу");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.CloseActive, language),
            "Close active non-Overview document", "Закрыть активный документ, кроме обзора");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.QuickOpen, language),
            "Quick Open known views", "Быстрое открытие известных представлений");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.CommandPalette, language),
            "UI-only Command Palette", "Палитра команд только интерфейса");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.DismissPalette, language),
            "Dismiss quick navigation when open", "Закрыть быструю навигацию, если она открыта");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.Back, language),
            "Back in open stage tab history", "Назад по истории открытых вкладок этапов");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.Forward, language),
            "Forward in open stage tab history", "Вперёд по истории открытых вкладок этапов");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.ExactDefinition, language),
            "Go to exact published source location in Traceability (current HWIR only)", "Перейти к точному опубликованному положению исходника в Traceability (только актуальный HWIR)");
        Pair(language => UiStrings.ShortcutDescription(WorkspaceShortcut.None, language),
            "No shell shortcut", "Нет команды оболочки");
        Pair(language => UiStrings.ShortcutDescription((WorkspaceShortcut)12345, language),
            "Unknown shell shortcut", "Неизвестная команда оболочки");
        Check(WorkspaceShortcutIndex.Resolve("F12", false, false, false) == WorkspaceShortcut.ExactDefinition,
            "F12 remains source-wired");
        Check(WorkspaceShortcutIndex.Resolve("F", true, false, false) == WorkspaceShortcut.None,
            "Ctrl+F remains view-local");
        Check(WorkspaceShortcutIndex.Resolve("F12", true, false, false) == WorkspaceShortcut.None,
            "Modified F12 is not the exact definition command");
        return checks;
    }
}
