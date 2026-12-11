using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Settings;

internal sealed record SettingsSetupProps(
    UiUserPreferences Draft, int Step, string? CurrentProject, string Message,
    PassiveSetupInspection Inspection, IReadOnlyList<string> Recent,
    Action<int> GoToStep, Action<UiUserPreferences> SetDraft,
    Action OpenPublication, Action<string> OpenRecent, Action<string> PickPath,
    Action Inspect, Action CopyPin, Action OpenInstructions,
    Action Finish, Action Cancel);

/// <summary>A single Settings document; categories are independent and all edits are staged until Save. No disk access in Render.</summary>
internal sealed class SettingsSetupPage : Component<SettingsSetupProps>
{
    public override Element Render()
    {
        var (query, setQuery) = UseState("");
        var (viewportWidth, setViewportWidth) = UseState(0d);
        int category = SettingsCategoryPolicy.Normalize(Props.Step);
        IReadOnlyList<int> matches = SettingsCategoryPolicy.Search(query);
        UiUserPreferences d = Props.Draft;
        string T(string en, string ru) => UiStrings.Label(en, ru, d.Language);
        void Change(UiUserPreferences updated) => Props.SetDraft(updated);
        int spacing = d.Density switch { VisualDensity.Comfortable => 14,
            VisualDensity.Compact => 7, _ => 10 };
        Element Choice(string title, bool active, Action choose) =>
            Button((active ? "● " : "○ ") + title, choose)
                .AutomationName(SettingsUiStrings.ChoiceAutomationName(title, active, d.Language));
        Element field(string title, string? path, string kind) =>
            VStack(4,
                TextBlock(title).Bold(),
                TextBlock(path ?? T("Not selected · local hint only", "Не выбрано · только локальная подсказка"))
                    .FontSize(12).Opacity(0.8),
                Button(T("Choose with Windows picker…", "Выбрать через Windows…"),
                    () => Props.PickPath(kind)).AutomationName(SettingsUiStrings.PathPickerAutomationName(title, d.Language)));

        Element body = category switch
        {
            0 => VStack(spacing,
                TextBlock(T("General · published hardware", "Общие · публикации HW")).Bold().FontSize(20),
                TextBlock(T("Studio inspects existing publications. Settings never compiles, downloads, installs or launches tools.",
                    "Studio просматривает готовые публикации. Настройки не компилируют, не скачивают и не запускают инструменты.")),
                Button(T("Open published studio.project.json…", "Открыть опубликованный studio.project.json…"),
                    Props.OpenPublication).AutomationName(SettingsUiStrings.AutomationName("Open validated publication with Windows picker", d.Language)),
                TextBlock(T("Open uses the single StudioWorkspaceLoader and rechecks published bytes.",
                    "Открытие использует единый StudioWorkspaceLoader с проверкой байтов."))),
            1 => VStack(spacing,
                TextBlock(T("Interface preferences", "Настройки интерфейса")).Bold().FontSize(20),
                TextBlock(T("Language · UI only", "Язык · только интерфейс")).Bold(),
                HStack(6,
                    Choice("English", d.Language == UiLanguage.English, () => Change(d with { Language = UiLanguage.English })),
                    Choice("Русский", d.Language == UiLanguage.Russian, () => Change(d with { Language = UiLanguage.Russian }))),
                TextBlock(T("Theme", "Тема")).Bold(),
                HStack(6,
                    Choice(T("System", "Системная"), d.Theme == UiThemeChoice.System, () => Change(d with { Theme = UiThemeChoice.System })),
                    Choice(T("Light", "Светлая"), d.Theme == UiThemeChoice.Light, () => Change(d with { Theme = UiThemeChoice.Light })),
                    Choice(T("Dark", "Тёмная"), d.Theme == UiThemeChoice.Dark, () => Change(d with { Theme = UiThemeChoice.Dark }))),
                TextBlock(T("The workspace previews the theme immediately. Save stores it for later.",
                    "Тема применяется в предпросмотре сразу. Сохраните её кнопкой «Сохранить»."))
                    .FontSize(12),
                TextBlock(T("Visual density", "Плотность интерфейса")).Bold(),
                VStack(6,
                    Choice(T("Comfortable", "Свободная"), d.Density == VisualDensity.Comfortable,
                        () => Change(d with { Density = VisualDensity.Comfortable })),
                    Choice(T("Balanced", "Сбалансированная"), d.Density == VisualDensity.Balanced,
                        () => Change(d with { Density = VisualDensity.Balanced })),
                    Choice(T("Compact", "Компактная"), d.Density == VisualDensity.Compact,
                        () => Change(d with { Density = VisualDensity.Compact }))),
                Button(d.ReducedMotion ? T("Reduced motion: ON", "Уменьшение анимации: ВКЛ") :
                    T("Reduced motion: OFF", "Уменьшение анимации: ВЫКЛ"),
                    () => Change(d with { ReducedMotion = !d.ReducedMotion }))
                    .AutomationName(SettingsUiStrings.AutomationName("Toggle reduced motion preference", d.Language)),
                TextBlock(T("Only shell labels and presentation change. C#, SystemVerilog and tool receipts remain verbatim.",
                    "Меняются только подписи и отображение. C#, SystemVerilog и отчёты инструментов неизменны."))
                    .FontSize(12)),
            2 => VStack(spacing,
                TextBlock(T("Project location & recent publications", "Проект и недавние публикации")).Bold().FontSize(20),
                TextBlock(T("Accepted project: ", "Принятый проект: ") + (Props.CurrentProject ?? T("No project", "Нет проекта"))),
                Button(T("Choose publication with Windows picker…", "Выбрать публикацию через Windows…"),
                    Props.OpenPublication),
                TextBlock(T("Recent · untrusted path hints; each click performs full validation",
                    "Недавние · недоверенные пути; каждый выбор проходит полную проверку")).Bold(),
                Props.Recent.Count == 0 ? TextBlock(T("No recent publications.", "Нет недавних публикаций.")) :
                    VStack(5, ForEach(Props.Recent.Take(6), path =>
                        VStack(4,
                            TextBlock(UiSafetyPolicy.Preview(path, 116)).TextWrapping(TextWrapping.Wrap),
                            Button(T("Revalidate & open", "Проверить и открыть"), () => Props.OpenRecent(path))
                                .AutomationName(SettingsUiStrings.AutomationName("Revalidate recent publication", d.Language)))
                        .WithKey(path)))),
            3 => VStack(spacing,
                TextBlock(T("Local external tools · paths only", "Локальные инструменты · только пути"))
                    .Bold().FontSize(20),
                field(T("external-tools.local.json · profile pins", "external-tools.local.json · пины"), d.ProfilePath, "profile"),
                field(T("installation-report.json · declaration hint", "installation-report.json · подсказка"), d.ReportPath, "report"),
                field(T("Installation root · not a download cache", "Корень установки · не кэш загрузок"), d.InstallRoot, "root"),
                Button(T("Open setup instructions", "Открыть инструкции по настройке"), Props.OpenInstructions)
                    .AutomationName(SettingsUiStrings.AutomationName("Open external tools setup instructions in browser", d.Language)),
                TextBlock(T("Only external-tools.local.json supplies id/version/executable/SHA-256 and typed runtime pins. " +
                    "The selected report/root are UI hints; the profile chooses its own report for inspection.",
                    "Только external-tools.local.json содержит id/version/executable/SHA-256 и runtime. " +
                    "Путь отчёта/каталога — подсказка; источник отчёта задаёт сам профиль.")).FontSize(12)),
            4 => VStack(spacing,
                TextBlock(T("Passive setup diagnostics", "Пассивная диагностика")).Bold().FontSize(20),
                Button(T("Inspect selected local profile (no launch)", "Проверить выбранный профиль (без запуска)"),
                    Props.Inspect).AutomationName(SettingsUiStrings.AutomationName("Inspect external tool setup without running tools", d.Language)),
                TextBlock(Props.Inspection.Status).Bold(),
                TextBlock(SettingsUiStrings.InspectionCopy("Downloaded", d.Language) + ": " + Props.Inspection.Downloaded +
                    "  |  " + SettingsUiStrings.InspectionCopy("Declared", d.Language) + ": " + Props.Inspection.Declared +
                    "  |  " + SettingsUiStrings.InspectionCopy("Configured", d.Language) + ": " + Props.Inspection.Configured),
                TextBlock(SettingsUiStrings.InspectionCopy("Inspected", d.Language) + ": " +
                    SettingsUiStrings.InspectionCopy(Props.Inspection.ProfileInspected ? "profile only" : "No", d.Language) +
                    "  |  " + SettingsUiStrings.InspectionCopy("Approved", d.Language) + ": " +
                    SettingsUiStrings.InspectionCopy("NO", d.Language) + "  |  " +
                    SettingsUiStrings.InspectionCopy("Launch", d.Language) + ": " +
                    SettingsUiStrings.InspectionCopy("NOT ALLOWED", d.Language)),
                TextBlock(T("Profile used: ", "Выбранный профиль: ") +
                    (Props.Inspection.ProfilePath.Length == 0 ? SettingsUiStrings.InspectionCopy("Not inspected", d.Language) : Props.Inspection.ProfilePath)),
                TextBlock(T("Report from profile: ", "Отчёт из профиля: ") +
                    (Props.Inspection.ReportPath.Length == 0 ? SettingsUiStrings.InspectionCopy("Not inspected", d.Language) : Props.Inspection.ReportPath)),
                TextBlock(Props.Inspection.Guidance).FontSize(12),
                TextBlock(Props.Inspection.PinCommand is null ?
                    T("Setup scripts unavailable here (or no installation root selected). Use a source checkout.",
                      "Скрипты установки недоступны здесь (либо не выбран корень). Нужен исходный checkout.") :
                    Props.Inspection.PinCommand),
                Props.Inspection.PinCommand is null ? Empty() :
                    Button(T("Copy pin-generation command", "Копировать команду генерации пинов"), Props.CopyPin)
                        .AutomationName(SettingsUiStrings.AutomationName("Copy command, do not execute", d.Language))),
            _ => VStack(spacing,
                TextBlock(T("C# / HLS", "C# / HLS")).Bold().FontSize(20),
                TextBlock(T("C# HLS requested route · local preference only", "Запрашиваемый маршрут C# HLS · только локальная настройка")).Bold(),
                TextBlock(T("A preference is not evidence or approval. P/E/Q remain blocked until a compatible Core/HardwareBridge route is published; no automatic fallback.",
                    "Настройка не является доказательством или разрешением. P/E/Q заблокированы до совместимого маршрута Core/HardwareBridge; автоматического перехода нет.")).FontSize(12),
                VStack(6,
                    Choice(T("Legacy strict", "Старый строгий маршрут"),
                        d.CSharpHlsRequestedMode == UiCSharpHlsModePreference.LegacyStrict,
                        () => Change(d with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.LegacyStrict })),
                    Choice("Prototype", d.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Prototype,
                        () => Change(d with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Prototype })),
                    Choice("Engineering", d.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Engineering,
                        () => Change(d with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Engineering })),
                    Choice("Qualification", d.CSharpHlsRequestedMode == UiCSharpHlsModePreference.Qualification,
                        () => Change(d with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Qualification }))),
                TextBlock(T("Selected request: ", "Выбранный запрос: ") +
                    RunPolicyPresentation.RequestedMode(d.CSharpHlsRequestedMode, d.Language) +
                    " · " + RunPolicyPresentation.RequestedAvailability(d.CSharpHlsRequestedMode, d.Language)),
                TextBlock(T("C# HLS run-policy compatibility", "Совместимость политики C# HLS")).Bold(),
                TextBlock(RunPolicyPresentation.LegacyRoute(d.Language)).FontSize(12),
                TextBlock(RunPolicyPresentation.ReaderOnly(d.Language)).FontSize(12),
                ForEach(RunPolicyPresentation.Modes, mode => VStack(3,
                    TextBlock(mode.ToString() + " · " + RunPolicyPresentation.Availability(mode, d.Language)).Bold(),
                    TextBlock(RunPolicyPresentation.ModePurpose(mode, d.Language)).FontSize(12)).WithKey(mode.ToString())),
                TextBlock(RunPolicyPresentation.ExecutionVocabulary(d.Language)).FontSize(12))
        };
        Element CategoryButton(int id)
        {
            string label = SettingsCategoryPolicy.Label(id, d.Language);
            return Button((id == category ? "● " : "○ ") + label, () =>
                {
                    Props.GoToStep(id);
                    setQuery("");
                })
                .AutomationName(SettingsUiStrings.ChoiceAutomationName(label, id == category, d.Language))
                .WithKey("settings-category-" + id);
        }

        Element navigation = VStack(5,
            TextBlock(T("Categories", "Категории")).Bold(),
            TextBox(query, value => setQuery(SettingsCategoryPolicy.BoundQuery(value)),
                placeholderText: T("Search settings", "Поиск настроек"))
                .AutomationName(T("Search settings", "Поиск настроек")),
            matches.Count == 0
                ? TextBlock(T("No matching settings.", "Настройки не найдены.")).TextWrapping(TextWrapping.Wrap)
                : VStack(4, ForEach(matches, CategoryButton)));
        Element selected = matches.Contains(category)
            ? Border(body).Padding(12).Background(Theme.CardBackground)
            : TextBlock(T("Choose a matching category to view its settings.",
                "Выберите найденную категорию, чтобы открыть настройки.")).TextWrapping(TextWrapping.Wrap);
        Element layout = viewportWidth >= 740
            ? Grid(columns: [GridSize.Auto, GridSize.Star()], rows: [GridSize.Auto],
                navigation.Grid(row: 0, column: 0),
                selected.Grid(row: 0, column: 1))
            : VStack(12, navigation, selected);

        return ScrollView(VStack(12,
            TextBlock(T("Settings", "Настройки")).Bold().FontSize(24),
            TextBlock(T("Only user-interface settings; no execution consent.",
                "Только UI-настройки; без разрешения на запуск.")).TextWrapping(TextWrapping.Wrap),
            layout,
            Props.Message.Length == 0 ? Empty() : TextBlock(Props.Message).Bold()
                .TextWrapping(TextWrapping.Wrap)
                .AutomationName(SettingsUiStrings.AutomationName("Setup feedback", d.Language)),
            TextBlock(T("Save stores UI hints only. Cancel discards staged changes; existing publication stays accepted.",
                "Сохранить — только настройки интерфейса. Отмена не меняет принятую публикацию."))
                .FontSize(12).TextWrapping(TextWrapping.Wrap),
            VStack(6,
                Button(T("Save · local UI settings", "Сохранить · настройки интерфейса"), Props.Finish)
                    .AutomationName(SettingsUiStrings.AutomationName("Save local UI preferences only", d.Language)),
                Button(T("Cancel · discard changes", "Отмена · не сохранять"), Props.Cancel)
                    .AutomationName(SettingsUiStrings.AutomationName("Discard setup changes; preserve accepted publication", d.Language)))
        ).Padding(14)).OnSizeChanged((_, args) =>
        {
            double nextWidth = args.NewSize.Width;
            if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                setViewportWidth(nextWidth);
        });
    }
}
