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
        baseline.QualificationTrust != draft.QualificationTrust ||
        !string.Equals(baseline.ProfilePath, draft.ProfilePath, StringComparison.Ordinal) ||
        !string.Equals(baseline.ReportPath, draft.ReportPath, StringComparison.Ordinal) ||
        !string.Equals(baseline.InstallRoot, draft.InstallRoot, StringComparison.Ordinal);

    // A semantic match is not a disk receipt. Only the sole writer may supply
    // confirmedDurable, after a successful write or an independently accepted read.
    internal static bool MatchesPersistedValues(UiUserPreferences expected, UiUserPreferences? confirmedDurable) =>
        confirmedDurable is not null && !HasChanges(expected, confirmedDurable) &&
        expected.Recent is not null && confirmedDurable.Recent is not null &&
        expected.Recent.SequenceEqual(confirmedDurable.Recent, StringComparer.Ordinal);

    internal static UiUserPreferences ResetAppearance(UiUserPreferences draft) => draft with
    {
        Language = UiUserPreferences.Default.Language,
        Theme = UiUserPreferences.Default.Theme,
        Density = UiUserPreferences.Default.Density,
        ReducedMotion = UiUserPreferences.Default.ReducedMotion
    };

    internal static UiUserPreferences ClearPathHint(UiUserPreferences draft, string kind) => kind switch
    {
        "profile" => draft with { ProfilePath = null },
        "report" => draft with { ReportPath = null },
        "root" => draft with { InstallRoot = null },
        _ => draft
    };

    // Projection only: existing owner must check ticket/epoch under its write gate.
    // A stale completion is never authority to advance baseline or close a tab.
    internal static SettingsCommitCompletion? ConfirmCompletion(SettingsCommitPlan plan,
        UiUserPreferences? confirmedDurable, bool ownerStillCurrent, bool closeAfterSave)
    {
        if (!ownerStillCurrent || !plan.CanCommit || plan.Candidate is not { } expected ||
            !MatchesPersistedValues(expected, confirmedDurable)) return null;
        return new SettingsCommitCompletion(confirmedDurable!, closeAfterSave);
    }

    internal delegate bool PreferenceWriter(UiUserPreferences candidate, out string reason);

    // A session-value match is not a disk receipt. Even a clean draft requires
    // confirmation after a failed Recent/profile write.
    internal static SettingsCommitCompletion? CommitSettings(UiUserPreferences baseline,
        UiUserPreferences draft, UiUserPreferences current, Func<bool> ownerCurrent,
        PreferenceWriter write, bool closeAfterSave, out string reason)
    {
        if (!ownerCurrent())
        {
            reason = "Settings owner retired";
            return null;
        }
        SettingsCommitPlan plan = PlanCommit(baseline, draft, current);
        if (!plan.CanCommit || plan.Candidate is not { } candidate)
        {
            reason = "Conflicting local preferences";
            return null;
        }
        if (!write(candidate, out reason)) return null;
        SettingsCommitCompletion? completion = ConfirmCompletion(plan, candidate,
            ownerCurrent(), closeAfterSave);
        if (completion is null) reason = "Settings owner retired";
        return completion;
    }

    /// <summary>Pure three-way plan for the sole preference writer. Recompute under
    /// its existing write gate; never persist or grant approval here. Recent comes from current.</summary>
    internal static SettingsCommitPlan PlanCommit(UiUserPreferences baseline,
        UiUserPreferences draft, UiUserPreferences current)
    {
        List<string> conflicts = [];
        T Merge<T>(string field, T original, T edited, T latest)
        {
            global::System.Collections.Generic.EqualityComparer<T> comparer = EqualityComparer<T>.Default;
            if (comparer.Equals(original, edited)) return latest;
            if (comparer.Equals(original, latest) || comparer.Equals(edited, latest)) return edited;
            conflicts.Add(field);
            return latest;
        }
        UiUserPreferences candidate = current with
        {
            Language = Merge(nameof(current.Language), baseline.Language, draft.Language, current.Language),
            Theme = Merge(nameof(current.Theme), baseline.Theme, draft.Theme, current.Theme),
            Density = Merge(nameof(current.Density), baseline.Density, draft.Density, current.Density),
            ReducedMotion = Merge(nameof(current.ReducedMotion), baseline.ReducedMotion, draft.ReducedMotion, current.ReducedMotion),
            CSharpHlsRequestedMode = Merge(nameof(current.CSharpHlsRequestedMode), baseline.CSharpHlsRequestedMode,
                draft.CSharpHlsRequestedMode, current.CSharpHlsRequestedMode),
            QualificationTrust = Merge(nameof(current.QualificationTrust), baseline.QualificationTrust,
                draft.QualificationTrust, current.QualificationTrust),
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

    // RequiresWrite compares the candidate to current *session* values only.
    // This separate predicate is usable only with owner-confirmed durable values.
    internal bool CanSkipPersistence(UiUserPreferences? confirmedDurable) =>
        CanCommit && Candidate is { } candidate &&
        SettingsWizardDraftPolicy.MatchesPersistedValues(candidate, confirmedDurable);
}

internal sealed record SettingsCommitCompletion(UiUserPreferences Baseline, bool CloseSettings);

/// <summary>Single in-process, UI-thread preference owner. No navigation,
/// Reactor, project loading, approval, or additional persistence mechanism.
/// The caller supplies exact document/operation custody and renders snapshots.
/// Kept in the existing linked policy unit to avoid shared test registration edits.</summary>
internal sealed class SettingsPreferenceOwner(
    UiUserPreferences initial, SettingsWizardDraftPolicy.PreferenceWriter persist)
{
    internal UiUserPreferences Current { get; private set; } = initial;
    internal UiUserPreferences? Baseline { get; private set; }
    internal UiUserPreferences? Draft { get; private set; }
    internal bool IsWriting { get; private set; }

    internal bool Begin(bool tabAlreadyOpen)
    {
        if (IsWriting || (tabAlreadyOpen && Draft is not null)) return false;
        Baseline = Current;
        Draft = Current with { };
        return true;
    }

    internal bool TryChange(UiUserPreferences expected, UiUserPreferences next)
    {
        if (IsWriting || !ReferenceEquals(expected, Draft)) return false;
        Draft = next;
        return true;
    }

    internal void Discard()
    {
        if (IsWriting) return;
        Baseline = null;
        Draft = null;
    }

    internal SettingsCommitCompletion? Commit(UiUserPreferences expected,
        Func<bool> ownerCurrent, bool closeAfterSave, out string reason)
    {
        if (IsWriting || Draft is not { } draft || Baseline is not { } baseline ||
            !ReferenceEquals(expected, draft) || !ownerCurrent())
        {
            reason = "Settings owner retired or unavailable";
            return null;
        }
        UiUserPreferences current = Current;
        bool Owns() => ownerCurrent() && ReferenceEquals(Current, current) &&
            ReferenceEquals(Draft, draft) && ReferenceEquals(Baseline, baseline);
        IsWriting = true;
        try
        {
            SettingsCommitCompletion? completion = SettingsWizardDraftPolicy.CommitSettings(baseline, draft, current,
                Owns, persist, closeAfterSave, out reason);
            if (completion is null) return null;
            Current = completion.Baseline;
            Baseline = completion.Baseline;
            Draft = completion.Baseline with { };
            return completion;
        }
        finally { IsWriting = false; }
    }

    // Recent and profile selection intentionally retain session hints even on
    // refused persistence. They never alter the independently editable draft.
    internal bool RememberAccepted(string path, Func<bool> ownerCurrent, out string reason) =>
        WriteSessionHint(UiPreferenceStore.RememberAccepted(Current, path), ownerCurrent, out reason);

    internal SettingsProfileSelection? SelectProfile(string? path, Func<bool> ownerCurrent)
    {
        if (IsWriting || !ownerCurrent()) return null;
        UiUserPreferences? candidate = UiPreferenceStore.StagePickedPath(Current, "profile", path, isCurrent: true);
        if (candidate is null) return null;
        bool saved = WriteSessionHint(candidate, ownerCurrent, out string reason);
        return ReferenceEquals(Current, candidate) ? new(saved, reason) : null;
    }

    private bool WriteSessionHint(UiUserPreferences candidate, Func<bool> ownerCurrent, out string reason)
    {
        if (IsWriting || !ownerCurrent())
        {
            reason = "Preference writer unavailable";
            return false;
        }
        IsWriting = true;
        try
        {
            bool saved = persist(candidate, out reason);
            if (ownerCurrent()) Current = candidate;
            else
            {
                reason = "Preference owner retired";
                return false;
            }
            return saved;
        }
        finally { IsWriting = false; }
    }
}

internal sealed record SettingsProfileSelection(bool Persisted, string Reason);


// The existing shell owns the integer selection and draft lifetime. Keep the
// category map with this linked Settings policy until BASE approves a file split.
internal static class SettingsCategoryPolicy
{
    internal const int MaxQueryLength = 128;
    private static readonly (int Id, string English, string Russian, string Terms)[] Categories =
    [
        (0, "General", "Общие", "published hardware open publication публикация открытие"),
        (1, "Appearance", "Внешний вид", "theme system light dark language english russian density reduced motion reset appearance defaults тема светлая тёмная системная язык плотность анимация уменьшение сброс внешнего вида"),
        (2, "Projects", "Проекты", "accepted project recent publications revalidate проект недавние публикации проверка"),
        (5, "Qualification & Trust", "Квалификация и доверие", "C# HLS evidence profile standard extended local independent requested mode legacy strict prototype engineering qualification run policy compatibility режим профиль свидетельства политика совместимость"),
        (3, "External Tools", "Внешние инструменты", "profile pins report installation root clear path hint instructions external-tools.local.json installation-report.json профиль пины отчёт корень установка очистить путь инструкции"),
        (4, "Advanced", "Дополнительно", "passive diagnostics inspect profile downloaded declared configured approval launch copy pin command пассивная диагностика проверка профиль скачано объявлено настроено запуск разрешение команда")
    ];

    internal static int Normalize(int category) => Categories.Any(item => item.Id == category) ? category : 0;

    internal static string Label(int category, UiLanguage language)
    {
        (int Id, string English, string Russian, string Terms) item = Categories.First(item => item.Id == Normalize(category));
        return language == UiLanguage.Russian ? item.Russian : item.English;
    }

    internal static string ConflictLabel(string field, UiLanguage language) =>
        (field, language == UiLanguage.Russian) switch
        {
            (nameof(UiUserPreferences.Language), true) => "Язык",
            (nameof(UiUserPreferences.Language), false) => "Language",
            (nameof(UiUserPreferences.Theme), true) => "Тема",
            (nameof(UiUserPreferences.Theme), false) => "Theme",
            (nameof(UiUserPreferences.Density), true) => "Плотность интерфейса",
            (nameof(UiUserPreferences.Density), false) => "Visual density",
            (nameof(UiUserPreferences.ReducedMotion), true) => "Уменьшение анимации",
            (nameof(UiUserPreferences.ReducedMotion), false) => "Reduced motion",
            (nameof(UiUserPreferences.CSharpHlsRequestedMode), true) => "Запрошенный режим C# HLS",
            (nameof(UiUserPreferences.CSharpHlsRequestedMode), false) => "C# HLS requested mode",
            (nameof(UiUserPreferences.QualificationTrust), true) => "Квалификация и доверие",
            (nameof(UiUserPreferences.QualificationTrust), false) => "Qualification & Trust",
            (nameof(UiUserPreferences.ProfilePath), true) => "Путь профиля",
            (nameof(UiUserPreferences.ProfilePath), false) => "Profile path",
            (nameof(UiUserPreferences.ReportPath), true) => "Путь отчёта",
            (nameof(UiUserPreferences.ReportPath), false) => "Report path",
            (nameof(UiUserPreferences.InstallRoot), true) => "Корень установки",
            (nameof(UiUserPreferences.InstallRoot), false) => "Installation root",
            (_, true) => "Неизвестное поле настроек",
            _ => "Unknown settings field"
        };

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
