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
    Action Finish, Action Cancel, SettingsCommitControls? Commit = null,
    SettingsReadinessControls? Readiness = null, string? ManifestInspection = null,
    string? CertificateInspection = null);

internal sealed record SettingsReadinessResult(UiUserPreferences Draft, long Revision,
    QualificationRunProfile Profile, DateTimeOffset ObservedUtc, string Status,
    IReadOnlyList<QualificationReadinessCheck> Checks, bool IsPending = false);

internal sealed record SettingsReadinessControls(SettingsReadinessResult? Result,
    Action<QualificationRunProfile> Check, Action Cancel);

// Optional SHELL-owned seam. Until wired, retain the existing Save/Cancel path;
// do not show Apply or a fabricated durable baseline.
internal sealed record SettingsCommitControls(UiUserPreferences Baseline,
    UiUserPreferences Current, bool IsSaving, Action Apply);

/// <summary>A single Settings document; categories are independent and all edits are staged until Save. No disk access in Render.</summary>
internal sealed class SettingsSetupPage : Component<SettingsSetupProps>
{
    public override Element Render()
    {
        (string? query, Action<string>? setQuery) = UseState("");
        (double viewportWidth, Action<double>? setViewportWidth) = UseState(0d);
        int category = SettingsCategoryPolicy.Normalize(Props.Step);
        IReadOnlyList<int> matches = SettingsCategoryPolicy.Search(query);
        UiUserPreferences d = Props.Draft;
        string T(string en, string ru) => UiStrings.Label(en, ru, d.Language);
        bool saving = Props.Commit?.IsSaving == true;
        SettingsCommitPlan? commitPlan = Props.Commit is { } controls
            ? SettingsWizardDraftPolicy.PlanCommit(controls.Baseline, d, controls.Current)
            : null;
        bool dirty = Props.Commit is { } state &&
            SettingsWizardDraftPolicy.HasChanges(state.Baseline, d);
        bool canSave = !saving && !d.UnsupportedPreferenceVersion &&
            d.QualificationTrust.IsCompatible(d.CSharpHlsRequestedMode) && (commitPlan?.CanCommit ?? true);
        void Change(UiUserPreferences updated)
        {
            if (!saving && SettingsWizardDraftPolicy.HasChanges(d, updated)) Props.SetDraft(updated);
        }
        Element Select<T>(string title, T[] values, string[] labels, T current, Action<T> change)
        {
            return ComboBox(labels, Array.IndexOf(values, current), i =>
                {
                    if (!saving && SettingsCategoryPolicy.TrySelect(values, i, current, out T next))
                        change(next);
                })
                .Header(title).AutomationName(title).IsEnabled(!saving);
        }
        DensityMetrics density = DensityMetrics.For(d.Density);
        int spacing = density.SettingsSpacing;
        UiUserPreferences defaultAppearance = SettingsWizardDraftPolicy.ResetAppearance(d);
        Element Choice(string title, UiCSharpHlsModePreference preference)
        {
            bool active = d.CSharpHlsRequestedMode == preference;
            return Button((active ? "● " : "○ ") + title,
                () => Change(d with { CSharpHlsRequestedMode = preference }))
                .IsEnabled(!saving && !d.UnsupportedPreferenceVersion)
                .AutomationName(SettingsUiStrings.ChoiceAutomationName(title, active, d.Language));
        }
        var references = d.QualificationTrust.References ?? new QualificationProviderReferences();
        Element ReferenceField(string label, string? value, Action<string?> update)
        {
            string current = value ?? "";
            return VStack(3,
                TextBlock(label).Bold(),
                TextBox(current, text =>
                {
                    if (saving || d.UnsupportedPreferenceVersion) return;
                    int limit = QualificationProviderReferences.MaximumIdentifierLength;
                    string bounded = text.Length > limit ? text[..(limit + 1)] : text;
                    string? next = bounded.Length == 0 ? null : bounded;
                    update(next);
                }, placeholderText: T("Opaque local identifier · max 128 characters", "Непрозрачный локальный идентификатор · до 128 символов"))
                    .IsEnabled(!saving && !d.UnsupportedPreferenceVersion)
                    .AutomationName(label + " opaque local identifier"),
                TextBlock(value is null ? T("Not selected", "Не выбрано") : T("Identifier configured", "Идентификатор задан"))
                    .FontSize(11).Opacity(0.7));
        }
        Element field(string title, string? path, string kind) =>
            VStack(4,
                TextBlock(title).Bold(),
                TextBlock(path is null ? T("Not selected · local hint only", "Не выбрано · только локальная подсказка")
                    : UiSafetyPolicy.Preview(path, 4096))
                    .TextWrapping(TextWrapping.Wrap).FontSize(12).Opacity(0.8),
                Button(T("Choose with Windows picker…", "Выбрать через Windows…"),
                    () => { if (!saving) Props.PickPath(kind); }).IsEnabled(!saving)
                    .AutomationName(SettingsUiStrings.PathPickerAutomationName(title, d.Language)),
                path is null ? Empty() : Button(T("Clear local hint", "Очистить локальную подсказку"),
                    () => Change(SettingsWizardDraftPolicy.ClearPathHint(d, kind)))
                    .IsEnabled(!saving)
                    .AutomationName(T("Clear local hint: ", "Очистить локальную подсказку: ") + title));

        Element Readiness()
        {
            if (Props.Readiness is not { } controls) return Empty();
            SettingsReadinessResult? result = controls.Result;
            bool pending = result?.IsPending == true;
            bool canCheck = !saving && !pending && !d.UnsupportedPreferenceVersion;
            string State(QualificationReadinessState state) => state switch
            {
                QualificationReadinessState.Available => T("Available", "Доступно"),
                QualificationReadinessState.Missing => T("Missing", "Отсутствует"),
                QualificationReadinessState.Incompatible => T("Incompatible", "Несовместимо"),
                _ => T("Not checked", "Не проверено")
            };
            return VStack(6,
                TextBlock(T("Readiness", "Готовность")).Bold(),
                Button(T("Check Standard readiness", "Проверить готовность Standard"),
                    () => controls.Check(QualificationRunProfile.Standard)).IsEnabled(canCheck),
                Button(T("Check Extended Local readiness", "Проверить готовность Extended Local"),
                    () => controls.Check(QualificationRunProfile.ExtendedLocal)).IsEnabled(canCheck),
                Button(T("Check Strict Independent readiness", "Проверить готовность Strict Independent"),
                    () => controls.Check(QualificationRunProfile.StrictIndependent))
                    .IsEnabled(canCheck),
                pending ? Button(T("Cancel readiness check", "Отменить проверку готовности"), controls.Cancel) : Empty(),
                result is null ? TextBlock(T("Not checked", "Не проверено")) : VStack(4,
                    TextBlock(result.Status).TextWrapping(TextWrapping.Wrap),
                    TextBlock($"{result.Draft.CSharpHlsRequestedMode} · {result.Profile} · " +
                        $"{T("requirements", "требования")} v{UiQualificationTrustPreferences.RequirementsVersion} · " +
                        $"{T("workspace revision", "ревизия workspace")} {result.Revision} · {result.ObservedUtc:u}")
                        .TextWrapping(TextWrapping.Wrap),
                    ForEach(result.Checks, item => TextBlock($"{item.Requirement} · {State(item.State)}")
                        .TextWrapping(TextWrapping.Wrap).WithKey(item.Requirement))));
        }

        Element body = category switch
        {
            0 => VStack(spacing,
                TextBlock(T("General · published hardware", "Общие · публикации HW")).Bold().FontSize(20),
                TextBlock(T("Studio inspects existing publications. Settings never compiles, downloads, installs or launches tools.",
                    "Studio просматривает готовые публикации. Настройки не компилируют, не скачивают и не запускают инструменты.")).TextWrapping(TextWrapping.Wrap),
                Button(T("Open published studio.project.json…", "Открыть опубликованный studio.project.json…"),
                    Props.OpenPublication).IsEnabled(!saving).AutomationName(SettingsUiStrings.AutomationName("Open validated publication with Windows picker", d.Language)),
                TextBlock(T("Open uses the single StudioWorkspaceLoader and rechecks published bytes.",
                    "Открытие использует единый StudioWorkspaceLoader с проверкой байтов.")).TextWrapping(TextWrapping.Wrap)),
            1 => VStack(spacing,
                TextBlock(T("Interface preferences", "Настройки интерфейса")).Bold().FontSize(20),
                Select(T("Language · UI only", "Язык · только интерфейс"),
                    new[] { UiLanguage.English, UiLanguage.Russian }, new[] { "English", "Русский" },
                    d.Language, value => Change(d with { Language = value })),
                Select(T("Theme", "Тема"), new[] { UiThemeChoice.System, UiThemeChoice.Light, UiThemeChoice.Dark },
                    new[] { SettingsUiStrings.ThemeValue(UiThemeChoice.System, d.Language),
                        SettingsUiStrings.ThemeValue(UiThemeChoice.Light, d.Language),
                        SettingsUiStrings.ThemeValue(UiThemeChoice.Dark, d.Language) },
                    d.Theme, value => Change(d with { Theme = value })),
                TextBlock(T("The workspace previews the theme immediately. Save stores it for later.",
                    "Тема применяется в предпросмотре сразу. Сохраните её кнопкой «Сохранить»."))
                    .FontSize(12).TextWrapping(TextWrapping.Wrap),
                Select(T("Visual density", "Плотность интерфейса"),
                    new[] { VisualDensity.Comfortable, VisualDensity.Balanced, VisualDensity.Compact },
                    new[] { SettingsUiStrings.DensityValue(VisualDensity.Comfortable, d.Language),
                        SettingsUiStrings.DensityValue(VisualDensity.Balanced, d.Language),
                        SettingsUiStrings.DensityValue(VisualDensity.Compact, d.Language) },
                    d.Density, value => Change(d with { Density = value })),
                Button(d.ReducedMotion ? T("Reduced motion: ON", "Уменьшение анимации: ВКЛ") :
                    T("Reduced motion: OFF", "Уменьшение анимации: ВЫКЛ"),
                    () => Change(d with { ReducedMotion = !d.ReducedMotion }))
                    .IsEnabled(!saving).AutomationName(SettingsUiStrings.AutomationName("Toggle reduced motion preference", d.Language)),
                Button(T("Reset appearance to defaults", "Сбросить внешний вид"),
                    () => Change(defaultAppearance))
                    .IsEnabled(!saving && SettingsWizardDraftPolicy.HasChanges(d, defaultAppearance))
                    .AutomationName(T("Reset staged appearance only", "Сбросить только черновик внешнего вида")),
                TextBlock(T("Only appearance is reset; Save commits the staged changes.",
                    "Сбрасывается только внешний вид; изменения сохраняются кнопкой «Сохранить»."))
                    .FontSize(12).TextWrapping(TextWrapping.Wrap),
                TextBlock(T("Only shell labels and presentation change. C#, SystemVerilog and tool receipts remain verbatim.",
                    "Меняются только подписи и отображение. C#, SystemVerilog и отчёты инструментов неизменны."))
                    .FontSize(12).TextWrapping(TextWrapping.Wrap)),
            2 => VStack(spacing,
                TextBlock(T("Project location & recent publications", "Проект и недавние публикации")).Bold().FontSize(20),
                TextBlock(T("Accepted project: ", "Принятый проект: ") + (Props.CurrentProject is null ? T("No project", "Нет проекта") : UiSafetyPolicy.Preview(Props.CurrentProject, 4096))).TextWrapping(TextWrapping.Wrap),
                Button(T("Choose publication with Windows picker…", "Выбрать публикацию через Windows…"),
                    Props.OpenPublication).IsEnabled(!saving),
                TextBlock(T("Recent · untrusted path hints; each click performs full validation",
                    "Недавние · недоверенные пути; каждый выбор проходит полную проверку")).Bold().TextWrapping(TextWrapping.Wrap),
                Props.Recent.Count == 0 ? TextBlock(T("No recent publications.", "Нет недавних публикаций.")) :
                    VStack(5, ForEach(Props.Recent.Take(6), path =>
                        VStack(4,
                            TextBlock(UiSafetyPolicy.Preview(path, 116)).TextWrapping(TextWrapping.Wrap),
                            Button(T("Revalidate & open", "Проверить и открыть"), () => Props.OpenRecent(path))
                                .IsEnabled(!saving).AutomationName(SettingsUiStrings.AutomationName("Revalidate recent publication", d.Language)))
                        .WithKey(path)))),
            3 => VStack(spacing,
                TextBlock(T("Local external tools · paths only", "Локальные инструменты · только пути"))
                    .Bold().FontSize(20),
                field(T("external-tools.local.json · profile pins", "external-tools.local.json · пины"), d.ProfilePath, "profile"),
                field(T("installation-report.json · declaration hint", "installation-report.json · подсказка"), d.ReportPath, "report"),
                field(T("Installation root · not a download cache", "Корень установки · не кэш загрузок"), d.InstallRoot, "root"),
                TextBlock(T("Clearing a hint does not delete files; normal default hint resolution applies after Save.",
                    "Очистка подсказки не удаляет файлы; после сохранения действует обычный выбор пути по умолчанию."))
                    .FontSize(12).TextWrapping(TextWrapping.Wrap),
                Button(T("Open setup instructions", "Открыть инструкции по настройке"), Props.OpenInstructions)
                    .IsEnabled(!saving).AutomationName(SettingsUiStrings.AutomationName("Open external tools setup instructions in browser", d.Language)),
                TextBlock(T("Only external-tools.local.json supplies id/version/executable/SHA-256 and typed runtime pins. " +
                    "The selected report/root are UI hints; the profile chooses its own report for inspection.",
                    "Только external-tools.local.json содержит id/version/executable/SHA-256 и runtime. " +
                    "Путь отчёта/каталога — подсказка; источник отчёта задаёт сам профиль.")).FontSize(12).TextWrapping(TextWrapping.Wrap)),
            4 => VStack(spacing,
                TextBlock(T("Passive setup diagnostics", "Пассивная диагностика")).Bold().FontSize(20),
                Button(T("Inspect selected local profile (no launch)", "Проверить выбранный профиль (без запуска)"),
                    Props.Inspect).IsEnabled(!saving).AutomationName(SettingsUiStrings.AutomationName("Inspect external tool setup without running tools", d.Language)),
                TextBlock(Props.Inspection.Status).Bold().TextWrapping(TextWrapping.Wrap),
                TextBlock(SettingsUiStrings.InspectionCopy("Downloaded", d.Language) + ": " + Props.Inspection.Downloaded +
                    "  |  " + SettingsUiStrings.InspectionCopy("Declared", d.Language) + ": " + Props.Inspection.Declared +
                    "  |  " + SettingsUiStrings.InspectionCopy("Configured", d.Language) + ": " + Props.Inspection.Configured).TextWrapping(TextWrapping.Wrap),
                TextBlock(SettingsUiStrings.InspectionCopy("Inspected", d.Language) + ": " +
                    SettingsUiStrings.InspectionCopy(Props.Inspection.ProfileInspected ? "profile only" : "No", d.Language) +
                    "  |  " + SettingsUiStrings.InspectionCopy("Approved", d.Language) + ": " +
                    SettingsUiStrings.InspectionCopy("NO", d.Language) + "  |  " +
                    SettingsUiStrings.InspectionCopy("Launch", d.Language) + ": " +
                    SettingsUiStrings.InspectionCopy("NOT ALLOWED", d.Language)).TextWrapping(TextWrapping.Wrap),
                TextBlock(T("Profile used: ", "Выбранный профиль: ") +
                    (Props.Inspection.ProfilePath.Length == 0 ? SettingsUiStrings.InspectionCopy("Not inspected", d.Language) : UiSafetyPolicy.Preview(Props.Inspection.ProfilePath, 4096))).TextWrapping(TextWrapping.Wrap),
                TextBlock(T("Report from profile: ", "Отчёт из профиля: ") +
                    (Props.Inspection.ReportPath.Length == 0 ? SettingsUiStrings.InspectionCopy("Not inspected", d.Language) : UiSafetyPolicy.Preview(Props.Inspection.ReportPath, 4096))).TextWrapping(TextWrapping.Wrap),
                TextBlock(Props.Inspection.Guidance).FontSize(12).TextWrapping(TextWrapping.Wrap),
                TextBlock(Props.Inspection.PinCommand is null ?
                    T("Setup scripts unavailable here (or no installation root selected). Use a source checkout.",
                      "Скрипты установки недоступны здесь (либо не выбран корень). Нужен исходный checkout.") :
                    Props.Inspection.PinCommand).TextWrapping(TextWrapping.Wrap),
                Props.Inspection.PinCommand is null ? Empty() :
                    Button(T("Copy pin-generation command", "Копировать команду генерации пинов"), Props.CopyPin)
                        .IsEnabled(!saving).AutomationName(SettingsUiStrings.AutomationName("Copy command, do not execute", d.Language))),
            _ => VStack(spacing,
                TextBlock(SettingsCategoryPolicy.Label(5, d.Language)).Bold().FontSize(20),
                TextBlock(T("Default Run Mode", "Режим запуска по умолчанию")).Bold(),
                VStack(6,
                    Choice(T("Legacy strict", "Старый строгий маршрут"), UiCSharpHlsModePreference.LegacyStrict),
                    Choice("Prototype", UiCSharpHlsModePreference.Prototype),
                    Choice("Engineering", UiCSharpHlsModePreference.Engineering),
                    Choice("Qualification", UiCSharpHlsModePreference.Qualification)),
                Select(T("Default Evidence Profile for v2 requests", "Профиль свидетельств по умолчанию для запросов v2"),
                    new[] { UiEvidenceProfile.Standard, UiEvidenceProfile.ExtendedLocal },
                    new[] { "Standard", "Extended Local" }, d.QualificationTrust.DefaultProfile,
                    profile =>
                    {
                        if (!d.UnsupportedPreferenceVersion)
                            Change(d with { QualificationTrust = d.QualificationTrust with { DefaultProfile = profile } });
                    }),
                TextBlock(d.QualificationTrust.DefaultProfile == UiEvidenceProfile.ExtendedLocal
                    ? T("Extended Local adds declared observations to the mandatory execution checks.",
                        "Extended Local добавляет заявленные наблюдения к обязательным проверкам запуска.")
                    : T("Standard records the mandatory local execution checks.",
                        "Standard фиксирует обязательные проверки локального запуска."))
                    .FontSize(12).TextWrapping(TextWrapping.Wrap),
                !d.QualificationTrust.IsCompatible(d.CSharpHlsRequestedMode)
                    ? TextBlock(T("Extended Local requires an explicit Run Mode.", "Для Extended Local выберите явный режим запуска."))
                        .TextWrapping(TextWrapping.Wrap) : Empty(),
                d.UnsupportedPreferenceVersion
                    ? TextBlock(T("The local settings version is unavailable for editing.", "Версия локальных настроек недоступна для редактирования."))
                        .TextWrapping(TextWrapping.Wrap) : Empty(),
                TextBlock(T("Strict Independent requires an explicit run and an independent provider. Provider readiness is unavailable.",
                    "Strict Independent требует явного запуска и независимого провайдера. Проверка готовности провайдера недоступна."))
                    .FontSize(12).TextWrapping(TextWrapping.Wrap),
                TextBlock(T("Local provider references", "Локальные ссылки на провайдеры")).Bold().FontSize(14),
                TextBlock(T("Enter local identifiers only. The Host must resolve them before use.",
                    "Укажите только локальные идентификаторы. Перед использованием Host должен сопоставить их с настройками среды."))
                    .FontSize(12).TextWrapping(TextWrapping.Wrap),
                ReferenceField(T("Local authority reference", "Ссылка на локальный authority"), references.LocalAuthority,
                    value => Change(d with { QualificationTrust = d.QualificationTrust with { References = references with { LocalAuthority = value } } })),
                ReferenceField(T("Independent provider reference", "Ссылка на независимый provider"), references.IndependentProvider,
                    value => Change(d with { QualificationTrust = d.QualificationTrust with { References = references with { IndependentProvider = value } } })),
                ReferenceField(T("Transport reference", "Ссылка на transport"), references.Transport,
                    value => Change(d with { QualificationTrust = d.QualificationTrust with { References = references with { Transport = value } } })),
                ReferenceField(T("Credential store reference", "Ссылка на credential store"), references.CredentialStore,
                    value => Change(d with { QualificationTrust = d.QualificationTrust with { References = references with { CredentialStore = value } } })),
                ReferenceField(T("Trust roots reference", "Ссылка на trust roots"), references.TrustRoots,
                    value => Change(d with { QualificationTrust = d.QualificationTrust with { References = references with { TrustRoots = value } } })),
                ReferenceField(T("Deployment manifest reference", "Ссылка на deployment manifest"), references.DeploymentManifest,
                    value => Change(d with { QualificationTrust = d.QualificationTrust with { References = references with { DeploymentManifest = value } } })),
                Button(T("Inspect deployment manifest…", "Проверить манифест развёртывания…"),
                    () => Props.PickPath("qualification-manifest")).IsEnabled(!saving),
                Props.ManifestInspection is { } manifestStatus
                    ? TextBlock(manifestStatus).TextWrapping(TextWrapping.Wrap) : Empty(),
                Button(T("Inspect public DER certificate…", "Просмотреть открытый DER-сертификат…"),
                    () => Props.PickPath("qualification-certificate")).IsEnabled(!saving),
                Props.CertificateInspection is { } certificateStatus
                    ? TextBlock(certificateStatus).TextWrapping(TextWrapping.Wrap) : Empty(),
                ReferenceField(T("Independent observer reference", "Ссылка на independent observer"), references.Observer,
                    value => Change(d with { QualificationTrust = d.QualificationTrust with { References = references with { Observer = value } } })),
                Button(T("Reset Qualification & Trust defaults", "Сбросить настройки квалификации и доверия"),
                    () => Change(d with
                    {
                        CSharpHlsRequestedMode = UiUserPreferences.Default.CSharpHlsRequestedMode,
                        QualificationTrust = UiQualificationTrustPreferences.Default
                    })).IsEnabled(!saving && !d.UnsupportedPreferenceVersion),
                TextBlock(T("Selected request: ", "Выбранный запрос: ") +
                    RunPolicyPresentation.RequestedMode(d.CSharpHlsRequestedMode, d.Language) +
                    " · " + RunPolicyPresentation.RequestedAvailability(d.CSharpHlsRequestedMode, d.Language)).TextWrapping(TextWrapping.Wrap),
                Readiness())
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
            ? Border(body).Padding(density.Padding).Background(Theme.CardBackground)
            : TextBlock(T("Choose a matching category to view its settings.",
                "Выберите найденную категорию, чтобы открыть настройки.")).TextWrapping(TextWrapping.Wrap);
        Element layout = SettingsCategoryPolicy.UseSidebar(viewportWidth)
            ? Grid(columns: [GridSize.Auto, GridSize.Star()], rows: [GridSize.Auto],
                navigation.Grid(row: 0, column: 0),
                selected.Grid(row: 0, column: 1))
            : VStack(spacing, navigation, selected);

        return ScrollView(VStack(spacing,
            TextBlock(T("Settings", "Настройки")).Bold().FontSize(UiTokens.TitleSize),
            TextBlock(T("Only user-interface settings; no execution consent.",
                "Только UI-настройки; без разрешения на запуск.")).TextWrapping(TextWrapping.Wrap),
            layout,
            Props.Message.Length == 0 ? Empty() : TextBlock(Props.Message).Bold()
                .TextWrapping(TextWrapping.Wrap)
                .AutomationName(SettingsUiStrings.AutomationName("Setup feedback", d.Language)),
            TextBlock(T("Save stores UI hints only. Cancel discards staged changes; existing publication stays accepted.",
                "Сохранить — только настройки интерфейса. Отмена не меняет принятую публикацию."))
                .FontSize(12).TextWrapping(TextWrapping.Wrap),
            Props.Commit is null ? Empty() : TextBlock(saving
                ? T("Saving local preferences…", "Сохранение локальных настроек…")
                : commitPlan?.CanCommit == false
                    ? T("Settings changed elsewhere. Cancel and reopen before saving.",
                        "Настройки изменились в другом месте. Отмените изменения и откройте настройки снова.") +
                    " · " + string.Join(", ", commitPlan!.Conflicts.Select(field => SettingsCategoryPolicy.ConflictLabel(field, d.Language)))
                    : dirty ? T("Unapplied changes", "Неприменённые изменения")
                        : T("No unapplied changes", "Нет неприменённых изменений"))
                .TextWrapping(TextWrapping.Wrap)
                .AutomationName(T("Settings draft status", "Состояние черновика настроек")),
            VStack(6,
                Props.Commit is { } applyControls
                    ? Button(T("Apply · keep Settings open", "Применить · не закрывать настройки"),
                        () => { if (canSave && dirty) applyControls.Apply(); })
                        .IsEnabled(canSave && dirty)
                        .AutomationName(T("Apply local UI preferences", "Применить локальные настройки интерфейса"))
                    : Empty(),
                Button(T("Save · local UI settings", "Сохранить · настройки интерфейса"),
                    () => { if (canSave) Props.Finish(); })
                    .IsEnabled(canSave)
                    .AutomationName(SettingsUiStrings.AutomationName("Save local UI preferences only", d.Language)),
                Button(T("Cancel · discard changes", "Отмена · не сохранять"),
                    () => { if (!saving) Props.Cancel(); })
                    .IsEnabled(!saving)
                    .AutomationName(SettingsUiStrings.AutomationName("Discard setup changes; preserve accepted publication", d.Language)))
        ).Padding(density.Padding)).OnSizeChanged((_, args) =>
        {
            double nextWidth = args.NewSize.Width;
            if (double.IsFinite(nextWidth) && Math.Abs(nextWidth - viewportWidth) >= 1)
                setViewportWidth(nextWidth);
        });
    }
}
