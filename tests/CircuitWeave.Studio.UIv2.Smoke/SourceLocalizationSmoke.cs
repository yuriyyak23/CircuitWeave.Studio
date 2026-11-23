using CircuitWeave.Studio.UIv2.Localization;

internal static class SourceLocalizationSmoke
{
    public static int Run()
    {
        string[] labels =
        [
            "C# Sources",
            "Solution Explorer",
            "Symbols",
            "Projects",
            "Find symbol or file",
            "Group by file",
            "Blocking only",
            "Find text · Ctrl+F / F3",
            "Published source facts",
            "No accepted project",
            "Pin baseline",
            "Compare",
            "Facts",
            "Details",
            "Open HWIR",
            "No published source entries",
            "Bounded UI-only decoded source comparison",
            " · duplicate reference",
            "Unsupported project type",
            "Preview limit reached",
            "No C# projects declared",
            "Declared dependencies",
            "C# files on disk",
            "Collapse all",
            "Comparison blocked",
            "Stale publication: revalidate before a new file selection.",
            "This file is already listed.",
            "No such captured line; cannot jump past truncation.",
            "Lines ",
            "Dependencies "
        ];

        foreach (string label in labels)
        {
            if (SourceUiStrings.Translate(label, UiLanguage.Russian) == label)
                throw new InvalidOperationException("Source localization missing: " + label);
            if (SourceUiStrings.Translate(label, UiLanguage.English) != label)
                throw new InvalidOperationException("English source label changed: " + label);
        }

        const string producerValue = "GeneratedSourceName<T> — producer detail";
        if (SourceUiStrings.Translate(producerValue, UiLanguage.Russian) != producerValue)
            throw new InvalidOperationException("Unrecognized source/producer data must stay verbatim.");
        const string path = "C:\\project\\src\\File.cs";
        if (SourceUiStrings.Translate("Activate accepted C# file " + path, UiLanguage.Russian) !=
            "Активировать принятый файл C# " + path)
            throw new InvalidOperationException("Artifact paths must remain verbatim in localized accessibility names.");
        const string refusal = "producer refusal detail";
        if (SourceUiStrings.Translate("Copy blocked: " + refusal, UiLanguage.Russian) !=
            "Копирование заблокировано: " + refusal)
            throw new InvalidOperationException("Dynamic producer refusal detail must remain verbatim.");

        if (SourceUiStrings.EntrySummary(1, 3, 0, false, UiLanguage.Russian) !=
            "Записи: 1 · Строки дерева: 3")
            throw new InvalidOperationException("Russian source inventory summary should be clear and grammatical.");
        if (SourceUiStrings.EntrySummary(1, 3, 0, false, UiLanguage.English) !=
            "1 entry · 3 tree rows")
            throw new InvalidOperationException("English source inventory summary should preserve singular grammar.");

        return labels.Length * 2 + 5;
    }
}
