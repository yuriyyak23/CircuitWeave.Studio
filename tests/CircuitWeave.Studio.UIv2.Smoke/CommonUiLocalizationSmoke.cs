using CircuitWeave.Studio.UIv2.Localization;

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
        return checks;
    }
}
