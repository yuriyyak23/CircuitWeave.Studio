using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Settings;

/// <summary>Choosing Settings again resumes an open tab's staged draft; new tabs start from saved preferences.</summary>
internal static class SettingsWizardDraftPolicy
{
    internal static UiUserPreferences SelectDraft(
        bool settingsTabAlreadyOpen, UiUserPreferences? stagedDraft, UiUserPreferences savedPreferences) =>
        settingsTabAlreadyOpen && stagedDraft is not null ? stagedDraft : savedPreferences;

    // Recent belongs to accepted workspace state, not the editable Settings form.
    internal static bool HasChanges(UiUserPreferences baseline, UiUserPreferences draft) =>
        baseline.Language != draft.Language || baseline.Theme != draft.Theme ||
        baseline.Density != draft.Density || baseline.ReducedMotion != draft.ReducedMotion ||
        baseline.CSharpHlsRequestedMode != draft.CSharpHlsRequestedMode ||
        !string.Equals(baseline.ProfilePath, draft.ProfilePath, StringComparison.Ordinal) ||
        !string.Equals(baseline.ReportPath, draft.ReportPath, StringComparison.Ordinal) ||
        !string.Equals(baseline.InstallRoot, draft.InstallRoot, StringComparison.Ordinal);

    /// <summary>Pure three-way plan for the sole preference writer. Recompute under
    /// its existing write gate; never persist or grant approval here. Recent comes from current.</summary>
    internal static SettingsCommitPlan PlanCommit(UiUserPreferences baseline,
        UiUserPreferences draft, UiUserPreferences current)
    {
        List<string> conflicts = [];
        T Merge<T>(string field, T original, T edited, T latest)
        {
            var comparer = EqualityComparer<T>.Default;
            if (comparer.Equals(original, edited)) return latest;
            if (comparer.Equals(original, latest) || comparer.Equals(edited, latest)) return edited;
            conflicts.Add(field);
            return latest;
        }
        var candidate = current with
        {
            Language = Merge(nameof(current.Language), baseline.Language, draft.Language, current.Language),
            Theme = Merge(nameof(current.Theme), baseline.Theme, draft.Theme, current.Theme),
            Density = Merge(nameof(current.Density), baseline.Density, draft.Density, current.Density),
            ReducedMotion = Merge(nameof(current.ReducedMotion), baseline.ReducedMotion, draft.ReducedMotion, current.ReducedMotion),
            CSharpHlsRequestedMode = Merge(nameof(current.CSharpHlsRequestedMode), baseline.CSharpHlsRequestedMode,
                draft.CSharpHlsRequestedMode, current.CSharpHlsRequestedMode),
            ProfilePath = Merge(nameof(current.ProfilePath), baseline.ProfilePath, draft.ProfilePath, current.ProfilePath),
            ReportPath = Merge(nameof(current.ReportPath), baseline.ReportPath, draft.ReportPath, current.ReportPath),
            InstallRoot = Merge(nameof(current.InstallRoot), baseline.InstallRoot, draft.InstallRoot, current.InstallRoot)
        };
        return conflicts.Count == 0
            ? new SettingsCommitPlan(candidate, [], HasChanges(current, candidate))
            : new SettingsCommitPlan(null, conflicts.ToArray(), false);
    }
}

internal sealed record SettingsCommitPlan(UiUserPreferences? Candidate,
    IReadOnlyList<string> Conflicts, bool RequiresWrite)
{
    internal bool CanCommit => Candidate is not null && Conflicts.Count == 0;
}


// The existing shell owns the integer selection and draft lifetime. Keep the
// category map with this linked Settings policy until BASE approves a file split.
internal static class SettingsCategoryPolicy
{
    internal const int MaxQueryLength = 128;
    private static readonly (int Id, string English, string Russian, string Terms)[] Categories =
    [
        (0, "General", "Общие", "published hardware open publication публикация открытие"),
        (1, "Appearance", "Внешний вид", "theme system light dark language english russian density reduced motion тема светлая тёмная системная язык плотность анимация уменьшение"),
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

    internal static bool UseSidebar(double viewportWidth) =>
        double.IsFinite(viewportWidth) && viewportWidth >= 740;

    // Native selection events may report -1 or repeat the current item during rebinding.
    internal static bool TrySelect<T>(IReadOnlyList<T> choices, int index, T current, out T next)
    {
        next = current;
        if ((uint)index >= (uint)choices.Count ||
            EqualityComparer<T>.Default.Equals(choices[index], current)) return false;
        next = choices[index];
        return true;
    }

    internal static string BoundQuery(string? query)
    {
        if (query is null) return "";
        int length = Math.Min(query.Length, MaxQueryLength);
        if (length < query.Length && length > 0 && char.IsHighSurrogate(query[length - 1])) length--;
        return query[..length];
    }

    private static string SearchText(string value) => value.Replace('ё', 'е').Replace('Ё', 'Е');

    internal static IReadOnlyList<int> Search(string? query)
    {
        string[] tokens = SearchText(BoundQuery(query)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return Categories.Where(item =>
        {
            string searchable = SearchText(item.English + " " + item.Russian + " " + item.Terms);
            return tokens.All(token => searchable.Contains(token, StringComparison.OrdinalIgnoreCase));
        }).Select(item => item.Id).ToArray();
    }
}
