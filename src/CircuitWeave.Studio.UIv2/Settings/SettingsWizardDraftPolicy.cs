using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Settings;

/// <summary>Choosing Settings again resumes an open tab's staged draft; new tabs start from saved preferences.</summary>
internal static class SettingsWizardDraftPolicy
{
    internal static UiUserPreferences SelectDraft(
        bool settingsTabAlreadyOpen, UiUserPreferences? stagedDraft, UiUserPreferences savedPreferences) =>
        settingsTabAlreadyOpen && stagedDraft is not null ? stagedDraft : savedPreferences;
}

// The existing shell owns the integer selection and draft lifetime. Keep the
// category map with this linked Settings policy until BASE approves a file split.
internal static class SettingsCategoryPolicy
{
    internal const int MaxQueryLength = 128;
    private static readonly (int Id, string English, string Russian, string Terms)[] Categories =
    [
        (0, "General", "Общие", "published hardware open publication startup публикация открытие"),
        (1, "Appearance", "Внешний вид", "theme system light dark language english russian density reduced motion тема светлая тёмная язык плотность анимация"),
        (2, "Projects", "Проекты", "accepted project recent publications revalidate проект недавние публикации проверка"),
        (5, "C# / HLS", "C# / HLS", "requested mode legacy strict prototype engineering qualification run policy compatibility режим политика совместимость"),
        (3, "External Tools", "Внешние инструменты", "profile pins report installation root instructions external-tools.local.json installation-report.json профиль пины отчёт корень установка инструкции"),
        (4, "Advanced", "Дополнительно", "passive diagnostics inspect profile downloaded declared configured approval launch copy pin command пассивная диагностика проверка профиль скачано объявлено настроено запуск разрешение команда")
    ];

    internal static int Normalize(int category) => Categories.Any(item => item.Id == category) ? category : 0;

    internal static string Label(int category, UiLanguage language)
    {
        var item = Categories.First(item => item.Id == Normalize(category));
        return language == UiLanguage.Russian ? item.Russian : item.English;
    }

    internal static string BoundQuery(string? query) =>
        query is null ? "" : query[..Math.Min(query.Length, MaxQueryLength)];

    internal static IReadOnlyList<int> Search(string? query)
    {
        string[] tokens = BoundQuery(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return Categories.Where(item =>
        {
            string searchable = item.English + " " + item.Russian + " " + item.Terms;
            return tokens.All(token => searchable.Contains(token, StringComparison.OrdinalIgnoreCase));
        }).Select(item => item.Id).ToArray();
    }
}
