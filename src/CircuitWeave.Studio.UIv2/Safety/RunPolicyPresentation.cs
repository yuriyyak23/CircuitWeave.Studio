using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Settings;

namespace CircuitWeave.Studio.UIv2.Safety;

// Vocabulary only: no parsing of hardware intent or inferring support from a trust mode.
internal enum HlsExecutionModel { Combinational, CycleExact, FixedLatency, AutoScheduled, Pipelined, Elastic }

internal static class RunPolicyPresentation
{
    public static string RefusalDetails(StudioPolicyRefusal refusal)
    {
        string checks = refusal.Checks.Count == 0 ? "Unavailable" :
            string.Join(", ", refusal.Checks.Select(check => $"{check.Id}={check.Outcome}"));
        string stages = refusal.Stages.Count == 0 ? "Unavailable" :
            string.Join(", ", refusal.Stages.Select(stage => $"{stage.Id}={stage.Outcome}"));
        return $"CWHLS2010 · requested={refusal.RequestedMode} · effective=null · {refusal.ReasonCode}" +
            $" · run={refusal.RunId} · session={refusal.SessionSha256 ?? "Unavailable"}" +
            $" · result={refusal.ResultSha256 ?? "EvidenceUnavailable"} · policy={refusal.PolicySha256}" +
            $" · publication={refusal.PublicationOutcome} · verification={refusal.VerificationOutcome}" +
            $" · independent receipts=Unavailable · checks=[{checks}] · stages=[{stages}]" +
            $" · missing authorities=[{string.Join(", ", refusal.MissingAuthorities)}]";
    }

    // Explicit modes are currently unavailable on the production route.
    public static IReadOnlyList<StudioCSharpHlsValidationMode> Modes =>
        CSharpHlsRunPolicyCompatibility.ConnectedExplicitModes;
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

    // The full passive assessment is frozen for the dialog. Do not reduce
    // it to a bare requested mode: null with policy data is NOT legacy intent.
    // The caller supplies independent expectations or leaves them absent.
    public static StudioRunPolicyCapabilityAssessment AssessImportProducer(
        StudioCSharpHlsValidationMode? requestedMode, DateTimeOffset now,
        StudioRunPolicyCapabilityScope? scope = null, StudioRunPolicyCapabilityPins? expectedPins = null,
        StudioRunPolicyPassiveCapability? observation = null) =>
        CSharpHlsRunPolicyCapability.Assess(requestedMode, scope, expectedPins, observation, now);

    public static bool CanStartImportProducer(StudioRunPolicyCapabilityAssessment? assessment) =>
        assessment is { RouteStatus: StudioRunPolicyRouteStatus.LegacyStrictRouteSupported,
            Diagnostic: StudioRunPolicyCapabilityDiagnostic.LegacyRouteOnly };

    public static string ImportProducerReason(StudioRunPolicyCapabilityAssessment? assessment, UiLanguage language)
    {
        string route = assessment?.RouteStatus switch
        {
            StudioRunPolicyRouteStatus.LegacyStrictRouteSupported when CanStartImportProducer(assessment) => UiStrings.Label(
                "Existing strict producer actions only; action-specific prerequisites and checks still apply.",
                "Только существующие строгие маршруты; обязательны отдельные предусловия и проверки запуска.", language),
            StudioRunPolicyRouteStatus.PolicyPublicationUnavailable => UiStrings.Label(
                "Blocked · NotRun. Producer action unavailable for this requested mode. No automatic fallback.",
                "Заблокирован · NotRun. Запуск недоступен для запрошенного режима. Без автоматического fallback.", language),
            _ => UiStrings.Label(
                "Refused · invalid requested mode or inconsistent policy data. Reopen import with a valid intent. No automatic fallback.",
                "Отказ · недопустимый режим или противоречивые данные политики. Откройте импорт с допустимым запросом. Без автоматического fallback.", language)
        };
        return route + " · " + (assessment is null
            ? UiStrings.Label("AssessmentUnavailable: no assessment.", "AssessmentUnavailable: оценка отсутствует.", language)
            : assessment.Diagnostic + ": " + CapabilityDiagnosticReason(assessment.Diagnostic, language));
    }

    // Localized diagnostic vocabulary, not another capability resolver.
    // Never infer installation, support, approval, effective mode or qualification.
    public static string CapabilityDiagnosticReason(StudioRunPolicyCapabilityDiagnostic diagnostic, UiLanguage language) => diagnostic switch
    {
        StudioRunPolicyCapabilityDiagnostic.LegacyRouteOnly => UiStrings.Label(
            "No explicit policy data; existing strict route only.", "Нет явных данных политики; только существующий строгий маршрут.", language),
        StudioRunPolicyCapabilityDiagnostic.InvalidRequestedMode => UiStrings.Label(
            "Invalid mode or policy data supplied with legacy intent.", "Недопустимый режим или данные политики при legacy-запросе.", language),
        StudioRunPolicyCapabilityDiagnostic.ScopeNotSelected => UiStrings.Label(
            "No exact capability scope selected.", "Точная область capability не выбрана.", language),
        StudioRunPolicyCapabilityDiagnostic.InvalidScope => UiStrings.Label(
            "Selected capability scope is invalid.", "Выбранная область capability недопустима.", language),
        StudioRunPolicyCapabilityDiagnostic.UnsupportedPolicySchema => UiStrings.Label(
            "Policy schema is unsupported.", "Версия схемы политики не поддерживается.", language),
        StudioRunPolicyCapabilityDiagnostic.ExpectedPinsUnavailable => UiStrings.Label(
            "Independent expected runtime pins are missing or invalid.", "Независимые ожидаемые pins среды отсутствуют или недопустимы.", language),
        StudioRunPolicyCapabilityDiagnostic.PassiveObservationUnavailable => UiStrings.Label(
            "No passive observation supplied.", "Пассивное наблюдение не предоставлено.", language),
        StudioRunPolicyCapabilityDiagnostic.InvalidPassiveObservation => UiStrings.Label(
            "Passive observation is invalid.", "Пассивное наблюдение недопустимо.", language),
        StudioRunPolicyCapabilityDiagnostic.ScopeMismatch => UiStrings.Label(
            "Observed scope differs from the selected scope.", "Наблюдаемая область отличается от выбранной.", language),
        StudioRunPolicyCapabilityDiagnostic.RuntimePinsMismatch => UiStrings.Label(
            "Observed runtime pins differ from independent expectations.", "Наблюдаемые pins среды отличаются от независимых ожиданий.", language),
        StudioRunPolicyCapabilityDiagnostic.ObservationNotCurrent => UiStrings.Label(
            "Passive observation is not current; freshness is not authorization.", "Пассивное наблюдение неактуально; актуальность не является разрешением.", language),
        StudioRunPolicyCapabilityDiagnostic.PassiveMatchUnapproved => UiStrings.Label(
            "Passive match only; no approved capability or execution grant.", "Только пассивное совпадение; нет утверждённой capability или разрешения запуска.", language),
        _ => UiStrings.Label("Unknown capability diagnostic; no approval established.", "Неизвестная диагностика capability; разрешение не установлено.", language)
    };

    // Preserve the assessed route and diagnostic through the actual action gate.
    // The delegate includes the entire action, including its exclusive lease.
    public static Task RunImportProducerActionAsync(StudioRunPolicyCapabilityAssessment? assessment,
        Func<Task> action, Action<string> refuse, UiLanguage language)
    {
        if (!CanStartImportProducer(assessment))
        {
            refuse(ImportProducerReason(assessment, language));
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
        session?.CSharpHlsDesignIndex is not null || session?.CSharpHlsProducerReceipt is not null ||
        session?.AppliedRunPublication is not null;

    public static string LegacyRoute(UiLanguage language) => UiStrings.Label(
        "Supported C# HLS route: existing strict semantics; pinned runtime and explicit approval still required. Not a Qualification result.",
        "Поддерживаемый маршрут C# HLS: существующая строгая семантика; обязательны pinned runtime и явное разрешение. Не результат Qualification.", language);

    public static string ReaderOnly(UiLanguage language) => UiStrings.Label(
        "Policy v1: reader only. P/E/Q launch blocked until Core binds the result to the publication and the pair is validated. No automatic fallback.",
        "Policy v1: только чтение. Запуск P/E/Q заблокирован до привязки результата к публикации в Core и проверки совместимой пары. Без автоматического fallback.", language);

    public static string Availability(StudioCSharpHlsValidationMode mode, UiLanguage language) =>
        CSharpHlsRunPolicyCompatibility.AssessRoute(mode) switch
        {
            StudioRunPolicyRouteStatus.PolicyPublicationUnavailable =>
                UiStrings.Label("Preflight blocked · NotRun", "Запуск заблокирован до исполнения · NotRun", language) +
                " · CWHLS2010 · " + StudioPolicyRefusal.PublicationBlocker(mode),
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
    public static string AcceptedPolicy(UiLanguage language, StudioWorkspaceSession? session = null) =>
        session?.AppliedRunPublication is not null ? UiStrings.Label(
        "Applied-run documents captured · effectiveMode=null · independent execution pins unavailable",
        "Документы applied-run захвачены · effectiveMode=null · независимые pins исполнения недоступны", language) : UiStrings.Label(
        "Accepted snapshot · requestedMode unknown · effectiveMode=null (no admitted policy binding)",
        "Принятый снимок · requestedMode неизвестен · effectiveMode=null (нет принятой привязки политики)", language);

    public static string CompactAcceptedPolicy(UiLanguage language, StudioWorkspaceSession? session = null) =>
        session?.AppliedRunPublication is not null ? UiStrings.Label(
        "Applied policy EvidenceUnavailable · effectiveMode=null", "Применённая политика EvidenceUnavailable · effectiveMode=null", language) :
        UiStrings.Label("Policy NotEstablished · effectiveMode=null", "Политика NotEstablished · effectiveMode=null", language);

    public static string AcceptedExecution(UiLanguage language) => UiStrings.Label(
        "Execution model: not resolved by policy v1. No inference from validation mode or semantic profile.",
        "Модель исполнения: policy v1 её не определяет. Не выводится из режима строгости или semantic profile.", language);
}
