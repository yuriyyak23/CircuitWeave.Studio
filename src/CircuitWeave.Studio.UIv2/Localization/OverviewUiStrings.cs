using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Navigation;

namespace CircuitWeave.Studio.UIv2.Localization;

/// <summary>Russian presentation strings for the UI-owned Project Overview copy.</summary>
public static class OverviewUiStrings
{
    private static readonly IReadOnlyDictionary<string, string> Russian = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Project Overview"] = "Обзор проекта", ["Import C# Template… (local new file)"] = "Импорт шаблона C#… (новый локальный файл)",
        ["Explicitly open local C sharp authoring template wizard"] = "Явно открыть мастер локального шаблона C#",
        ["Start with a published Studio project"] = "Начните с опубликованного проекта Studio",
        ["Open studio.project.json using the native picker. The existing loader revalidates publication bytes; no build or EDA starts."] = "Выберите studio.project.json в системном диалоге. Загрузчик повторно проверит байты публикации; сборка и EDA не запускаются.",
        ["Open published studio.project.json"] = "Открыть опубликованный studio.project.json",
        ["Open validated Studio project manifest"] = "Открыть проверенный манифест проекта Studio",
        ["Settings & Setup · Recent publications"] = "Настройки и мастер · Недавние публикации",
        ["Open accessible setup wizard and recent publications"] = "Открыть мастер настройки и недавние публикации",
        ["Recent entries are untrusted local hints; reopening uses the validated loader. A bundled demonstration is not available yet."] = "Недавние записи — недоверенные локальные подсказки; повторное открытие проверяет загрузчик. Встроенная демонстрация пока недоступна.",
        ["Open repository sample · StructuralOnly"] = "Открыть тестовый проект · только структурные данные",
        ["Explicitly open HybridCPU repository sample; no tools or producer are started"] = "Явно открыть тестовый проект HybridCPU; инструменты и producer не запускаются",
        ["HybridCPU Studio examples is a repository test sample, not producer output. It is opened explicitly through the validated publication loader; no tools or producer start."] = "HybridCPU Studio examples — тестовый образец репозитория, а не результат producer. Он открывается только по явной команде через проверяющий загрузчик; инструменты и producer не запускаются.",
        ["The repository sample is unavailable in this installation. Recent entries are untrusted local hints; reopening uses the validated loader."] = "В этой установке тестовый проект не найден. Недавние записи — недоверенные локальные подсказки; повторное открытие проверяет загрузчик.",
        ["Accepted read-only snapshot · status axes do not imply compilation, equivalence or signoff."] = "Принятый снимок только для чтения · статусы не подтверждают компиляцию, эквивалентность или signoff.",
        ["ARTIFACT COHERENCE UNAVAILABLE · unpinned publication"] = "ЦЕЛОСТНОСТЬ АРТЕФАКТОВ НЕ ПОДТВЕРЖДЕНА · публикация без закреплённых хешей",
        ["Artifact SHA-256 or byte length is missing or does not match the inspection. The files may belong to different publication generations."] = "SHA-256 или размер артефакта отсутствует либо не совпадает с проверкой. Файлы могут относиться к разным поколениям публикации.",
        ["STALE · previous accepted capture retained"] = "УСТАРЕЛО · сохранён предыдущий принятый снимок",
        ["Open the publication again to revalidate bytes. Old selections and evidence cannot become current by navigation."] = "Откройте публикацию повторно, чтобы проверить байты. Навигация не делает старые выборы и данные актуальными.",
        ["Watch publication manifest"] = "Следить за манифестом публикации",
        ["Stop watching publication manifest"] = "Остановить наблюдение за манифестом",
        ["Start watching accepted studio.project.json; never reload automatically"] = "Начать наблюдение за принятым studio.project.json; автоматической перезагрузки нет",
        ["Stop watching accepted studio.project.json"] = "Остановить наблюдение за принятым studio.project.json",
        ["Monitoring is off until you enable it for an accepted publication."] = "Наблюдение выключено. Включите его для принятой публикации.",
        ["Monitoring stopped; the accepted snapshot requires revalidation."] = "Наблюдение остановлено: принятый снимок требует повторной проверки.",
        ["Manifest monitoring stopped. The accepted capture was not changed."] = "Наблюдение остановлено. Принятый снимок не изменён.",
        ["Watching studio.project.json only. A change never reloads or accepts data automatically."] = "Наблюдается только studio.project.json. Изменение не перезагружает и не принимает данные автоматически.",
        ["Manifest monitoring could not start. The snapshot was not changed."] = "Не удалось начать наблюдение за манифестом. Снимок не изменён.",
        ["Manifest monitoring failed; the accepted capture is retained as stale. Re-open it explicitly to revalidate."] = "Наблюдение за манифестом завершилось ошибкой; принятый снимок помечен устаревшим. Откройте его явно повторно для проверки.",
        ["The publication manifest changed; the accepted capture is retained as stale. Re-open it explicitly to revalidate."] = "Манифест публикации изменился; принятый снимок помечен устаревшим. Откройте его явно повторно для проверки.",
        ["Re-open publication…"] = "Открыть публикацию повторно…", ["Guided tasks"] = "Рекомендуемые действия",
        ["Pipeline workspaces · inspect the published data, not a computed completion score"] = "Рабочие области этапов · просмотр опубликованных данных, без расчётной оценки завершения",
        ["WORKSPACE"] = "ОБЛАСТЬ", ["ARTIFACT"] = "АРТЕФАКТ", ["EXECUTION"] = "ВЫПОЛНЕНИЕ", ["EVIDENCE"] = "ДАННЫЕ", ["TOOL"] = "ИНСТРУМЕНТ", ["VIEW"] = "ОТКРЫТЬ",
        ["Exact admitted artifacts · separate document tabs"] = "Точно допущенные артефакты · отдельные вкладки документов",
        ["Open only exact SHA/byte-length admissions; a stage tab is not an artifact tab."] = "Открываются только артефакты с точными SHA и размером; вкладка этапа не является вкладкой артефакта.",
        ["Only the first 16 inspected artifacts are shown in this bounded picker."] = "В этом ограниченном списке показаны первые 16 проверенных артефактов.",
        ["Presence means inspected data only. Execution needs scoped producer observations; evidence needs independent authority; tool readiness needs an approved profile."] = "Наличие означает только проверенные данные. Для выполнения нужны наблюдения производителя с заданной областью; для подтверждения — независимое основание; для инструмента — одобренный профиль.",
        ["Open"] = "Открыть", ["workspace"] = "рабочую область", ["Artifact"] = "Артефакт", ["Artifact status"] = "Состояние артефакта", ["Execution"] = "Выполнение", ["Evidence"] = "Подтверждение", ["Tool"] = "Инструмент", ["Not inspected"] = "Не проверен", ["NotInspected"] = "Не проверен",
        ["No project"] = "Нет проекта",
        ["Open an accepted studio.project.json before inspecting this stage."] = "Откройте принятый studio.project.json, чтобы изучить этот этап.",
        ["Revalidate the publication; retained data is not a current selection."] = "Повторно проверьте публикацию: сохранённые данные не являются текущим выбором.",
        ["Inspect the published data in this read-only workspace; no proof is implied."] = "Изучите опубликованные данные в рабочей области только для чтения; это не является доказательством.",
        ["Inspect target, corner and report prerequisites inside Physical Design."] = "Проверьте цель, corner и требования к отчёту в разделе Physical Design.",
        ["HWIR unavailable: "] = "HWIR недоступен: ",
        ["NoProject"] = "Нет проекта", ["Stale"] = "Устарело", ["NotAssessed"] = "Не оценивалось", ["Absent"] = "Отсутствует", ["Inspected"] = "Проверено", ["Unknown"] = "Неизвестно", ["Unqualified"] = "Не квалифицировано",
        ["Open exact inspected artifact"] = "Открыть точно проверенный артефакт",
        ["Explore hardware structure"] = "Изучить структуру аппаратуры", ["Browse source inventory"] = "Просмотреть список исходников", ["Inspect the VCD preview"] = "Проверить предварительный просмотр VCD", ["Browse published SystemVerilog"] = "Просмотреть опубликованный SystemVerilog", ["Review published report metadata"] = "Проверить метаданные опубликованного отчёта", ["Review physical report prerequisites"] = "Проверить требования к физическому отчёту",
        ["Choose a node in the published structural graph."] = "Выберите узел в опубликованном структурном графе.", ["Browse published symbols or captured source. Opening text requires an exact capture."] = "Просмотрите опубликованные символы или сохранённый исходный текст. Для открытия текста нужен точный снимок.",
        ["Inspect captured VCD signals in the bounded timeline."] = "Просмотрите сигналы захваченного VCD в ограниченной временной шкале.", ["Requires a captured VCD timeline with signals. FST and retire traces cannot supply this preview."] = "Требуется захваченная временная шкала VCD с сигналами. Трассы FST и retire не подходят для этого просмотра.",
        ["Inspect the published artifact inventory and any captured SystemVerilog text."] = "Просмотрите список опубликованных артефактов и сохранённый текст SystemVerilog.", ["Requires an inspected SystemVerilog artifact with matching manifest SHA and size."] = "Нужен проверенный артефакт SystemVerilog с совпадающими SHA и размером в манифесте.",
        ["Review report metadata and its independent evidence status."] = "Просмотрите метаданные отчёта и статус независимого подтверждения.", ["Requires an inspected verification report with matching manifest SHA and size."] = "Нужен проверенный отчёт верификации с совпадающими SHA и размером в манифесте.", ["Review the required target, corner, constraints and report scope."] = "Проверьте требуемые цель, corner, ограничения и область отчёта.",
        ["Publish a source inventory or captured C# text."] = "Опубликуйте список исходников или захваченный текст C#.", ["Publish a manifest-bound HardwareBindings artifact."] = "Опубликуйте артефакт HardwareBindings, связанный с манифестом.", ["Publish an admitted graph with exact nodes."] = "Опубликуйте допущенный граф с точными узлами.", ["Publish MLIR; absence does not mean a pass failed."] = "Опубликуйте MLIR; его отсутствие не означает сбой прохода.", ["Publish a SystemVerilog artifact."] = "Опубликуйте артефакт SystemVerilog.", ["Publish a VCD, FST or retire trace."] = "Опубликуйте трассу VCD, FST или retire.", ["Publish a report; independent verification remains separate."] = "Опубликуйте отчёт; независимая проверка остаётся отдельной.",
    };

    public static string Translate(string text, UiLanguage language) =>
        language == UiLanguage.Russian && Russian.TryGetValue(text, out string? translated) ? translated : text;

    public static string StageTitle(StageId id, UiLanguage language)
    {
        if (language != UiLanguage.Russian) return StageCatalog.All.First(x => x.Id == id).Title;
        return id switch
        {
            StageId.Sources => "Исходники", StageId.Bindings => "Связи", StageId.Hwir => "HWIR",
            StageId.Optimization => "Оптимизация", StageId.Rtl => "RTL", StageId.Simulation => "Симуляция",
            StageId.Verification => "Верификация", StageId.Physical => "Физический этап", _ => StageCatalog.All.First(x => x.Id == id).Title
        };
    }

    public static string StageSubtitle(StageId id, string fallback, UiLanguage language) => language != UiLanguage.Russian
        ? fallback : id switch
        {
            StageId.Sources => "C# и исходный код", StageId.Bindings => "IP и аппаратные привязки", StageId.Hwir => "Граф аппаратной структуры",
            StageId.Optimization => "Проходы и MLIR", StageId.Rtl => "Опубликованный SystemVerilog", StageId.Simulation => "Симуляция и временные диаграммы",
            StageId.Verification => "Отчёты и подтверждения", StageId.Physical => "Физический дизайн", _ => fallback
        };

    public static string ArtifactSummary(StageOverviewRow row, UiLanguage language)
    {
        if (language != UiLanguage.Russian) return row.ArtifactSummary;
        string text = row.ArtifactSummary;
        if (text.StartsWith("Present · ", StringComparison.Ordinal))
        {
            string quantity = text[10..];
            int separator = quantity.IndexOf(' ');
            string count = separator < 0 ? quantity : quantity[..separator];
            if (quantity.EndsWith(" source items", StringComparison.Ordinal)) return "Исходников: " + count;
            if (quantity.EndsWith(" graph nodes", StringComparison.Ordinal)) return "Узлов графа: " + count;
            if (quantity.EndsWith(" artifacts", StringComparison.Ordinal)) return "Артефактов: " + count;
            return "Есть · " + quantity;
        }
        return Translate(text, language);
    }

    public static string TranslateDynamic(string text, UiLanguage language)
    {
        if (language != UiLanguage.Russian) return text;
        const string hwirPrefix = "HWIR unavailable: ";
        if (text.StartsWith(hwirPrefix, StringComparison.Ordinal))
            return "HWIR недоступен: " + text[hwirPrefix.Length..];
        return Translate(text, language);
    }

    public static string WorkspaceAutomationName(StageId id, UiLanguage language) => language == UiLanguage.Russian
        ? $"Открыть рабочую область «{StageTitle(id, language)}»"
        : $"Open {StageTitle(id, language)} workspace";
    public static string State(string state, UiLanguage language) => Translate(state, language);
}
