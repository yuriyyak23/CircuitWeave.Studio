using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Settings;

namespace CircuitWeave.Studio.UIv2.Localization;

/// <summary>UI-owned Settings labels and automation names. Values from profiles and producers stay verbatim.</summary>
public static class SettingsUiStrings
{
    public static string ChoiceAutomationName(string title, bool selected, UiLanguage language) =>
        language == UiLanguage.Russian
            ? $"Выбрать {title}{(selected ? ", выбрано" : "")}" 
            : $"Choose {title}{(selected ? ", selected" : "")}";

    public static string PathPickerAutomationName(string title, UiLanguage language) =>
        language == UiLanguage.Russian ? "Выбрать: " + title : "Choose: " + title;

    public static string StepAutomationName(int step, UiLanguage language) =>
        language == UiLanguage.Russian ? $"Шаг настройки {step} из 6" : $"Setup step {step} of 6";

    public static string ThemeValue(UiThemeChoice theme, UiLanguage language) => language == UiLanguage.Russian
        ? theme switch
        {
            UiThemeChoice.System => "Системная",
            UiThemeChoice.Light => "Светлая",
            UiThemeChoice.Dark => "Тёмная",
            _ => theme.ToString()
        }
        : theme switch
        {
            UiThemeChoice.System => "System",
            UiThemeChoice.Light => "Light",
            UiThemeChoice.Dark => "Dark",
            _ => theme.ToString()
        };

    public static string DensityValue(VisualDensity density, UiLanguage language) => language == UiLanguage.Russian
        ? density switch
        {
            VisualDensity.Comfortable => "Свободная",
            VisualDensity.Balanced => "Сбалансированная",
            VisualDensity.Compact => "Компактная",
            _ => density.ToString()
        }
        : density switch
        {
            VisualDensity.Comfortable => "Comfortable",
            VisualDensity.Balanced => "Balanced",
            VisualDensity.Compact => "Compact",
            _ => density.ToString()
        };

    public static string BooleanValue(bool value, UiLanguage language) => language == UiLanguage.Russian
        ? value ? "Да" : "Нет"
        : value ? "Yes" : "No";

    public static string EmptyPathValue(string key, UiLanguage language) => language == UiLanguage.Russian
        ? key switch
        {
            "Not selected" => "Не выбрано",
            "Default hint" => "Подсказка по умолчанию",
            _ => key
        }
        : key;

    /// <summary>Fixed diagnostic copy only. Profile paths, counts and unknown states remain caller-owned.</summary>
    public static string InspectionCopy(string key, UiLanguage language)
    {
        if (language != UiLanguage.Russian) return key;
        return key switch
        {
            "Downloaded" => "Загружено",
            "Declared" => "Объявлено",
            "Configured" => "Настроено",
            "Inspected" => "Проверено",
            "profile only" => "только профиль",
            "No" => "Нет",
            "Approved" => "Одобрено",
            "NO" => "НЕТ",
            "Launch" => "Запуск",
            "NOT ALLOWED" => "НЕ РАЗРЕШЁН",
            "Not inspected" => "Не проверено",
            _ => key
        };
    }

    public static string AutomationName(string key, UiLanguage language)
    {
        if (language != UiLanguage.Russian) return key;
        return key switch
        {
            "Open validated publication with Windows picker" => "Открыть проверенную публикацию через Windows",
            "Toggle reduced motion preference" => "Переключить настройку уменьшения анимации",
            "Revalidate recent publication" => "Повторно проверить недавнюю публикацию",
            "Open external tools setup instructions in browser" => "Открыть инструкции по настройке внешних инструментов в браузере",
            "Inspect external tool setup without running tools" => "Проверить настройку внешних инструментов без запуска",
            "Copy command, do not execute" => "Скопировать команду, не выполнять",
            "Setup feedback" => "Сообщение мастера настройки",
            "Previous setup step" => "Предыдущий шаг настройки",
            "Next setup step" => "Следующий шаг настройки",
            "Save local UI preferences only" => "Сохранить только локальные настройки интерфейса",
            "Discard setup changes; preserve accepted publication" => "Отменить изменения настройки; сохранить принятую публикацию",
            _ => key
        };
    }
}
