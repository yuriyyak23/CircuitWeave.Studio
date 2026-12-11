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
        return checks;
    }
}
