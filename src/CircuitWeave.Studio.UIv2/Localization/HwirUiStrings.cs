namespace CircuitWeave.Studio.UIv2.Localization;

/// <summary>HWIR workspace chrome only; graph identities, labels and producer data stay verbatim.</summary>
internal static class HwirUiStrings
{
    private static readonly IReadOnlyDictionary<string, string> Russian =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Graph"] = "Граф",
            ["Hierarchy"] = "Иерархия",
            ["Table"] = "Таблица",
            ["HWIR graph view"] = "Представление графа HWIR",
            ["HWIR hierarchy view"] = "Представление иерархии HWIR",
            ["HWIR table view"] = "Табличное представление HWIR",
            ["HWIR ID / name / kind"] = "ID / имя / тип HWIR",
            ["Search admitted HWIR node IDs, Control F"] = "Поиск ID принятых узлов HWIR, Ctrl+F",
            ["Find"] = "Найти",
            ["Find first matching published HWIR node, Enter"] = "Найти первый подходящий опубликованный узел HWIR, Enter",
            ["Previous matching HWIR node, Shift F3"] = "Предыдущий подходящий узел HWIR, Shift+F3",
            ["Next matching HWIR node, F3"] = "Следующий подходящий узел HWIR, F3",
            ["Fit"] = "Вписать",
            ["Zoom out HWIR"] = "Уменьшить масштаб HWIR",
            ["Zoom in HWIR"] = "Увеличить масштаб HWIR",
            ["Top scope"] = "Верхний модуль",
            ["Exit focus"] = "Выйти из фокуса",
            ["Focus node"] = "Фокус на узле",
            ["Toggle bounded graph neighbourhood"] = "Переключить ограниченное окружение узла",
            ["Filters"] = "Фильтры",
            ["Show HWIR graph filters"] = "Показать фильтры графа HWIR",
            ["Hide details"] = "Скрыть сведения",
            ["Inspect"] = "Инспектор",
            ["Toggle HWIR context inspector"] = "Переключить контекстный инспектор HWIR",
            ["Depth "] = "Глубина ",
            ["Fan-in"] = "Входящие связи",
            ["Fan-out"] = "Исходящие связи",
            ["Both directions"] = "Оба направления",
            ["Ports"] = "Порты",
            ["Clock edges"] = "Тактовые связи",
            ["Reset edges"] = "Связи сброса",
            ["All types"] = "Все типы",
            ["Selected edges"] = "Связи выбранного узла",
            ["All edges"] = "Все связи",
            ["Clear filters"] = "Сбросить фильтры",
            ["Directed edge"] = "Направленное ребро",
            ["ID: "] = "ID: ",
            ["Kind: "] = "Тип: ",
            ["Pin / bus width: Unknown (not published)"] = "Разрядность pin / шины: неизвестна (не опубликована)",
            ["Label: "] = "Метка: ",
            ["Unknown"] = "Неизвестно",
            ["From · "] = "От · ",
            ["To · "] = "К · ",
            ["Node · "] = "Узел · ",
            ["Module: "] = "Модуль: ",
            ["Width: "] = "Разрядность: ",
            ["Source: candidate hint only · cross-probe unavailable"] = "Источник: только подсказка candidate · cross-probe недоступен",
            ["Published incident edges: "] = "Опубликованные смежные рёбра: ",
            ["Inspect published edge "] = "Проверить опубликованное ребро ",
            ["Select a published node or edge on the canvas."] = "Выберите опубликованный узел или ребро на схеме.",
            ["Selected edge is outside the bounded slice; select its endpoint or narrow the scope."] = "Выбранное ребро вне ограниченного среза; выберите его конец или сузьте область.",
            ["Graph Inspector"] = "Инспектор графа",
            ["Close HWIR Inspector"] = "Закрыть инспектор HWIR",
            ["Snapshot: "] = "Снимок: ",
            ["Artifact: "] = "Артефакт: ",
            ["SHA-256: "] = "SHA-256: ",
            ["Unresolved/ambiguous edges: "] = "Неразрешённые/неоднозначные рёбра: ",
            ["No exact source/RTL relation admitted in this view."] = "В этом представлении нет допущенной точной связи Source/RTL.",
        };

    internal static string Translate(string value, UiLanguage language) =>
        language == UiLanguage.Russian && Russian.TryGetValue(value, out string? translated)
            ? translated
            : value;
}
