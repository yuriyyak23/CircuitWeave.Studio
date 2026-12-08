using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Settings;

namespace CircuitWeave.Studio.UIv2.Safety;

// Vocabulary only: no parsing of hardware intent or inferring support from a trust mode.
internal enum HlsExecutionModel { Combinational, CycleExact, FixedLatency, AutoScheduled, Pipelined, Elastic }

internal static class RunPolicyPresentation
{
    public static IReadOnlyList<StudioCSharpHlsValidationMode> Modes { get; } =
        Array.AsReadOnly(Enum.GetValues<StudioCSharpHlsValidationMode>());
    public static IReadOnlyList<HlsExecutionModel> ExecutionModels { get; } =
        Array.AsReadOnly(Enum.GetValues<HlsExecutionModel>());

    public static StudioCSharpHlsValidationMode? ToCoordinatorMode(UiCSharpHlsModePreference preference) => preference switch
    {
        UiCSharpHlsModePreference.LegacyStrict => null,
        UiCSharpHlsModePreference.Prototype => StudioCSharpHlsValidationMode.Prototype,
        UiCSharpHlsModePreference.Engineering => StudioCSharpHlsValidationMode.Engineering,
        UiCSharpHlsModePreference.Qualification => StudioCSharpHlsValidationMode.Qualification,
        // Preserve an unknown persisted request as an invalid explicit request. The
        // coordinator rejects it before opening a host or invoking approval.
        _ => (StudioCSharpHlsValidationMode)99
    };

    // Eligibility for existing strict import actions, not a run grant.
    // Preserve the typed refusal; never reinterpret an explicit mode as omission.
    public static StudioRunPolicyRouteStatus AssessImportProducer(StudioCSharpHlsValidationMode? requestedMode) =>
        CSharpHlsRunPolicyCompatibility.AssessRoute(requestedMode);

    public static bool CanStartImportProducer(StudioRunPolicyRouteStatus route) =>
        route == StudioRunPolicyRouteStatus.LegacyStrictRouteSupported;

    public static string ImportProducerReason(StudioRunPolicyRouteStatus route, UiLanguage language) => route switch
    {
        StudioRunPolicyRouteStatus.LegacyStrictRouteSupported => UiStrings.Label(
            "Existing strict producer actions only; action-specific prerequisites and checks still apply.",
            "Только существующие строгие маршруты; обязательны отдельные предусловия и проверки запуска.", language),
        StudioRunPolicyRouteStatus.PolicyPublicationUnavailable => UiStrings.Label(
            "Blocked · NotRun. Producer action unavailable for this requested mode. No automatic fallback.",
            "Заблокирован · NotRun. Запуск недоступен для запрошенного режима. Без автоматического fallback.", language),
        _ => UiStrings.Label(
            "Refused · invalid requested mode. Choose a valid preference and reopen import. No automatic fallback.",
            "Отказ · недопустимый запрошенный режим. Выберите допустимую настройку и откройте импорт заново. Без автоматического fallback.", language)
    };

    // The delegate includes the entire action, including its exclusive lease.
    // No action-specific picker, profile read, export or host on refusal.
    public static Task RunImportProducerActionAsync(StudioRunPolicyRouteStatus route,
        Func<Task> action, Action<string> refuse, UiLanguage language)
    {
        if (!CanStartImportProducer(route))
        {
            refuse(ImportProducerReason(route, language));
            return Task.CompletedTask;
        }
        return action();
    }

    public static string RequestedAvailability(UiCSharpHlsModePreference preference, UiLanguage language) => preference switch
    {
        UiCSharpHlsModePreference.LegacyStrict => LegacyRoute(language),
        UiCSharpHlsModePreference.Prototype => Availability(StudioCSharpHlsValidationMode.Prototype, language),
        UiCSharpHlsModePreference.Engineering => Availability(StudioCSharpHlsValidationMode.Engineering, language),
        UiCSharpHlsModePreference.Qualification => Availability(StudioCSharpHlsValidationMode.Qualification, language),
        _ => UiStrings.Label("Refused · unknown persisted mode", "Отказ · неизвестный сохранённый режим", language)
    };

    public static string RequestedMode(UiCSharpHlsModePreference preference, UiLanguage language) => preference switch
    {
        UiCSharpHlsModePreference.LegacyStrict => UiStrings.Label("Legacy strict", "Старый строгий маршрут", language),
        UiCSharpHlsModePreference.Prototype => "Prototype",
        UiCSharpHlsModePreference.Engineering => "Engineering",
        UiCSharpHlsModePreference.Qualification => "Qualification",
        _ => UiStrings.Label("Invalid persisted mode · explicit choice required", "Недопустимый сохранённый режим · выберите явно", language)
    };

    public static bool HasCSharpHls(StudioWorkspaceSession? session) =>
        session?.CSharpHlsDesignIndex is not null || session?.CSharpHlsProducerReceipt is not null;

    public static string LegacyRoute(UiLanguage language) => UiStrings.Label(
        "Supported C# HLS route: existing strict semantics; pinned runtime and explicit approval still required. Not a Qualification result.",
        "Поддерживаемый маршрут C# HLS: существующая строгая семантика; обязательны pinned runtime и явное разрешение. Не результат Qualification.", language);

    public static string ReaderOnly(UiLanguage language) => UiStrings.Label(
        "Policy v1: reader only. P/E/Q launch blocked until Core binds the result to the publication and the pair is validated. No automatic fallback.",
        "Policy v1: только чтение. Запуск P/E/Q заблокирован до привязки результата к публикации в Core и проверки совместимой пары. Без автоматического fallback.", language);

    public static string Availability(StudioCSharpHlsValidationMode mode, UiLanguage language) =>
        CSharpHlsRunPolicyCompatibility.AssessRoute(mode) switch
        {
            StudioRunPolicyRouteStatus.PolicyPublicationUnavailable => UiStrings.Label("Blocked · NotRun", "Заблокирован · NotRun", language),
            _ => UiStrings.Label("Refused · unknown mode", "Отказ · неизвестный режим", language)
        };

    public static string ModePurpose(StudioCSharpHlsValidationMode mode, UiLanguage language) => mode switch
    {
        StudioCSharpHlsValidationMode.Prototype => UiStrings.Label(
            "Planned local candidate; actual inputs, semantics, integrity and isolation remain required.",
            "Планируемый локальный кандидат; фактические входы, семантика, целостность и изоляция обязательны.", language),
        StudioCSharpHlsValidationMode.Engineering => UiStrings.Label(
            "Planned frozen session lock and scoped replay; not independent acceptance.",
            "Планируемый неизменяемый lock сессии и replay заданной области; не независимая приёмка.", language),
        StudioCSharpHlsValidationMode.Qualification => UiStrings.Label(
            "Planned explicit policy request with approved pins and independent acceptance; no implied qualification.",
            "Планируемый явный запрос политики с утверждёнными pins и независимой приёмкой; не доказательство квалификации.", language),
        _ => UiStrings.Label("Unknown mode; refused.", "Неизвестный режим; отказ.", language)
    };

    public static string ExecutionVocabulary(UiLanguage language) => UiStrings.Label(
        "Separate execution-model vocabulary (not an availability list): ",
        "Отдельный словарь моделей исполнения (не перечень доступных возможностей): ", language) +
        string.Join(", ", ExecutionModels);

    // Accepted publications have no admitted policy-v1 binding in this reader.
    // Do not infer either mode from the local UI/profile, a semanticProfile label or a receipt.
    public static string AcceptedPolicy(UiLanguage language) => UiStrings.Label(
        "Accepted snapshot · requested/effective validation mode: NotEstablished (no admitted policy binding)",
        "Принятый снимок · запрошенный/фактический режим: NotEstablished (нет принятой привязки политики)", language);

    public static string CompactAcceptedPolicy(UiLanguage language) =>
        UiStrings.Label("Policy mode: NotEstablished", "Режим: NotEstablished", language);

    public static string AcceptedExecution(UiLanguage language) => UiStrings.Label(
        "Execution model: not resolved by policy v1. No inference from validation mode or semantic profile.",
        "Модель исполнения: policy v1 её не определяет. Не выводится из режима строгости или semantic profile.", language);
}
