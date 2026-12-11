using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Settings;

internal static class SettingsLocalizationSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Settings localization smoke: " + name);
        }

        Check(SettingsUiStrings.ChoiceAutomationName("Тёмная", true, UiLanguage.Russian) ==
            "Выбрать Тёмная, выбрано" &&
            SettingsUiStrings.ChoiceAutomationName("Dark", true, UiLanguage.English) ==
            "Choose Dark, selected", "choice names follow the selected UI language");
        Check(SettingsUiStrings.PathPickerAutomationName("Корень установки", UiLanguage.Russian) ==
            "Выбрать: Корень установки" &&
            SettingsUiStrings.StepAutomationName(3, UiLanguage.Russian) == "Шаг настройки 3 из 6",
            "path picker and wizard step automation names are localized");
        Check(SettingsUiStrings.AutomationName("Discard setup changes; preserve accepted publication", UiLanguage.Russian) ==
            "Отменить изменения настройки; сохранить принятую публикацию" &&
            SettingsUiStrings.AutomationName("Discard setup changes; preserve accepted publication", UiLanguage.English) ==
            "Discard setup changes; preserve accepted publication", "wizard action name is localized");
        Check(SettingsUiStrings.ThemeValue(UiThemeChoice.Dark, UiLanguage.Russian) == "Тёмная" &&
            SettingsUiStrings.ThemeValue(UiThemeChoice.Dark, UiLanguage.English) == "Dark" &&
            SettingsUiStrings.ThemeValue(UiThemeChoice.System, UiLanguage.Russian) == "Системная" &&
            SettingsUiStrings.ThemeValue(UiThemeChoice.Light, UiLanguage.Russian) == "Светлая" &&
            SettingsUiStrings.DensityValue(VisualDensity.Balanced, UiLanguage.Russian) == "Сбалансированная" &&
            SettingsUiStrings.DensityValue(VisualDensity.Balanced, UiLanguage.English) == "Balanced" &&
            SettingsUiStrings.DensityValue(VisualDensity.Comfortable, UiLanguage.Russian) == "Свободная" &&
            SettingsUiStrings.DensityValue(VisualDensity.Compact, UiLanguage.Russian) == "Компактная" &&
            SettingsUiStrings.BooleanValue(true, UiLanguage.Russian) == "Да" &&
            SettingsUiStrings.BooleanValue(false, UiLanguage.Russian) == "Нет" &&
            SettingsUiStrings.BooleanValue(true, UiLanguage.English) == "Yes" &&
            SettingsUiStrings.BooleanValue(false, UiLanguage.English) == "No" &&
            SettingsUiStrings.EmptyPathValue("Not selected", UiLanguage.Russian) == "Не выбрано" &&
            SettingsUiStrings.EmptyPathValue("Default hint", UiLanguage.Russian) == "Подсказка по умолчанию" &&
            SettingsUiStrings.EmptyPathValue("producer supplied value", UiLanguage.Russian) == "producer supplied value",
            "Settings summary values and empty path fallbacks follow UI language while unknown values pass through");
        Check(SettingsUiStrings.InspectionCopy("Downloaded", UiLanguage.Russian) == "Загружено" &&
            SettingsUiStrings.InspectionCopy("Declared", UiLanguage.Russian) == "Объявлено" &&
            SettingsUiStrings.InspectionCopy("Configured", UiLanguage.Russian) == "Настроено" &&
            SettingsUiStrings.InspectionCopy("Inspected", UiLanguage.Russian) == "Проверено" &&
            SettingsUiStrings.InspectionCopy("profile only", UiLanguage.Russian) == "только профиль" &&
            SettingsUiStrings.InspectionCopy("Not inspected", UiLanguage.Russian) == "Не проверено",
            "fixed passive inspection labels and fallbacks are localized");
        Check(SettingsUiStrings.InspectionCopy("Approved", UiLanguage.Russian) == "Одобрено" &&
            SettingsUiStrings.InspectionCopy("NO", UiLanguage.Russian) == "НЕТ" &&
            SettingsUiStrings.InspectionCopy("Launch", UiLanguage.Russian) == "Запуск" &&
            SettingsUiStrings.InspectionCopy("NOT ALLOWED", UiLanguage.Russian) == "НЕ РАЗРЕШЁН" &&
            SettingsUiStrings.InspectionCopy("Downloaded", UiLanguage.English) == "Downloaded",
            "approval and launch copy is localized while English remains stable");
        const string producerStatus = "TOOL_PROFILE_CONFIGURED_NOT_APPROVED";
        Check(SettingsUiStrings.AutomationName(producerStatus, UiLanguage.Russian) == producerStatus,
            "unknown producer status is preserved verbatim");
        Check(SettingsUiStrings.InspectionCopy(producerStatus, UiLanguage.Russian) == producerStatus,
            "unknown inspection/profile state is preserved verbatim");
        Check(SettingsCategoryPolicy.Search("").SequenceEqual(new[] { 0, 1, 2, 5, 3, 4 }) &&
            SettingsCategoryPolicy.Search("   ").SequenceEqual(new[] { 0, 1, 2, 5, 3, 4 }),
            "all six independently selectable categories in stable order");
        Check(SettingsCategoryPolicy.Normalize(-1) == 0 && SettingsCategoryPolicy.Normalize(6) == 0 &&
            SettingsCategoryPolicy.Search("").All(id => SettingsCategoryPolicy.Normalize(id) == id),
            "invalid category falls back to General; all valid category IDs remain stable");
        Check(SettingsCategoryPolicy.Label(1, UiLanguage.English) == "Appearance" &&
            SettingsCategoryPolicy.Label(1, UiLanguage.Russian) == "Внешний вид",
            "category labels follow language without changing identity");
        Check(SettingsCategoryPolicy.Search("ТЕМА").SequenceEqual(new[] { 1 }) &&
            SettingsCategoryPolicy.Search("dark theme").SequenceEqual(new[] { 1 }) &&
            SettingsCategoryPolicy.Search("Qualification").SequenceEqual(new[] { 5 }),
            "bilingual search finds Appearance and HLS independently");
        Check(SettingsCategoryPolicy.Search("installation-report.json").SequenceEqual(new[] { 3 }) &&
            SettingsCategoryPolicy.Search("пассивная диагностика").SequenceEqual(new[] { 4 }),
            "tool path hints and passive diagnostics searchable independently");
        Check(SettingsCategoryPolicy.Search("not-an-existing-setting").Count == 0 &&
            SettingsCategoryPolicy.BoundQuery(new string('x', 500)).Length == SettingsCategoryPolicy.MaxQueryLength &&
            SettingsCategoryPolicy.Search(null).Count == 6,
            "search handles no results, bounded input and null");
        var baseline = UiUserPreferences.Default;
        var draft = baseline with { Theme = UiThemeChoice.Dark };
        Check(!SettingsWizardDraftPolicy.HasChanges(baseline, baseline with { Recent = new[] { "different" } }) &&
            SettingsWizardDraftPolicy.HasChanges(baseline, draft) &&
            !SettingsWizardDraftPolicy.HasChanges(baseline, draft with { Theme = baseline.Theme }),
            "dirty state tracks editable values, ignores external Recent and clears on revert");
        var current = baseline with { Language = UiLanguage.Russian, Recent = new[] { "current" } };
        var plan = SettingsWizardDraftPolicy.PlanCommit(baseline, draft, current);
        Check(plan.CanCommit && plan.RequiresWrite && plan.Candidate is { } merged &&
            merged.Theme == UiThemeChoice.Dark && merged.Language == UiLanguage.Russian &&
            merged.Recent.SequenceEqual(current.Recent),
            "disjoint external edit and latest Recent survive commit planning");
        var conflict = SettingsWizardDraftPolicy.PlanCommit(baseline, draft,
            baseline with { Theme = UiThemeChoice.Light });
        Check(!conflict.CanCommit && !conflict.RequiresWrite && conflict.Candidate is null &&
            conflict.Conflicts.SequenceEqual(new[] { nameof(UiUserPreferences.Theme) }),
            "divergent same-field edits are refused rather than silently overwritten");
        var same = SettingsWizardDraftPolicy.PlanCommit(baseline, draft, draft);
        Check(same.CanCommit && !same.RequiresWrite && same.Conflicts.Count == 0,
            "same edit made elsewhere is idempotent");
        var clean = SettingsWizardDraftPolicy.PlanCommit(baseline, baseline, current);
        Check(clean.CanCommit && !clean.RequiresWrite && clean.Candidate!.Recent.SequenceEqual(current.Recent),
            "clean draft does not overwrite external state");
        var profile = baseline with { ProfilePath = "A" };
        var profileDraft = profile with { ProfilePath = "B" };
        var profileConflict = SettingsWizardDraftPolicy.PlanCommit(profile, profileDraft,
            profile with { ProfilePath = "C" });
        Check(!profileConflict.CanCommit &&
            profileConflict.Conflicts.SequenceEqual(new[] { nameof(UiUserPreferences.ProfilePath) }) &&
            SettingsWizardDraftPolicy.HasChanges(profile, profile with { ProfilePath = "a" }),
            "profile conflict is explicit and exact serialized path changes are not ignored");
        var invalid = baseline with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Invalid };
        var invalidPlan = SettingsWizardDraftPolicy.PlanCommit(invalid,
            invalid with { Theme = UiThemeChoice.Dark }, invalid);
        Check(invalidPlan.CanCommit && invalidPlan.Candidate!.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Invalid,
            "unrelated edit never promotes invalid requested mode");
        var changedMode = SettingsWizardDraftPolicy.PlanCommit(invalid,
            invalid with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Prototype }, invalid);
        Check(changedMode.CanCommit && changedMode.RequiresWrite &&
            changedMode.Candidate!.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Prototype,
            "explicit requested mode remains a local preference only");
        var modeConflict = SettingsWizardDraftPolicy.PlanCommit(invalid,
            invalid with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Qualification },
            invalid with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Engineering });
        Check(!modeConflict.CanCommit &&
            modeConflict.Conflicts.Contains(nameof(UiUserPreferences.CSharpHlsRequestedMode)),
            "competing requested modes do not downgrade or promote each other");
        var choices = new[] { UiThemeChoice.System, UiThemeChoice.Light, UiThemeChoice.Dark };
        Check(!SettingsCategoryPolicy.TrySelect(choices, -1, UiThemeChoice.System, out var ignored) &&
            ignored == UiThemeChoice.System &&
            !SettingsCategoryPolicy.TrySelect(choices, 3, UiThemeChoice.System, out _) &&
            !SettingsCategoryPolicy.TrySelect(choices, 0, UiThemeChoice.System, out _) &&
            SettingsCategoryPolicy.TrySelect(choices, 2, UiThemeChoice.System, out var selected) &&
            selected == UiThemeChoice.Dark, "native selection ignores rebinding and invalid indices");
        Check(!SettingsCategoryPolicy.UseSidebar(double.NaN) && !SettingsCategoryPolicy.UseSidebar(double.PositiveInfinity) &&
            !SettingsCategoryPolicy.UseSidebar(739) && SettingsCategoryPolicy.UseSidebar(740),
            "responsive layout switches only at a finite supported viewport");
        Check(SettingsCategoryPolicy.Search("темная").SequenceEqual(new[] { 1 }) &&
            SettingsCategoryPolicy.Search("startup").Count == 0 &&
            SettingsCategoryPolicy.BoundQuery(new string('x', 127) + "😀").Length == 127,
            "Russian spelling, unsupported startup and bounded Unicode search");
        return checks;
    }
}
