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
        return checks;
    }
}
