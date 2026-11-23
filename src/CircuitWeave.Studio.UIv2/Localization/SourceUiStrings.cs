namespace CircuitWeave.Studio.UIv2.Localization;

/// <summary>UI-owned Sources workbench chrome; captured source and producer data stay verbatim.</summary>
internal static class SourceUiStrings
{
    private static readonly IReadOnlyDictionary<string, string> Russian =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["C# Sources"] = "Исходный код C#",
            ["No accepted project"] = "Нет принятого проекта",
            ["Open a producer-published studio.project.json. No local C# file is scanned."] = "Откройте studio.project.json, опубликованный producer. Локальные файлы C# не сканируются.",
            ["Open publication…"] = "Открыть публикацию…",
            ["Open a validated Studio publication"] = "Открыть проверенную публикацию Studio",
            ["Published root project"] = "Корневой проект публикации",
            ["Solution Explorer"] = "Обозреватель решений",
            ["Add solution or project"] = "Добавить решение или проект",
            ["Add solution or project (.sln, .slnx, .csproj)"] = "Добавить решение или проект (.sln, .slnx, .csproj)",
            ["Choose a .sln, .slnx or .csproj file."] = "Выберите файл .sln, .slnx или .csproj.",
            ["Find project or file"] = "Найти проект или файл",
            ["Search C# solution trees"] = "Поиск по дереву решений C#",
            ["Clear solution search"] = "Очистить поиск по решениям",
            ["Clear search"] = "Очистить поиск",
            ["Symbols"] = "Символы",
            ["Editor"] = "Редактор",
            ["Show captured source editor"] = "Показать редактор захваченного исходного кода",
            ["Show source outline; Projects is available in the outline"] = "Показать дерево исходников; проекты доступны в дереве",
            ["Projects"] = "Проекты",
            ["Find symbol or file"] = "Найти символ или файл",
            ["Search exact C# symbol IDs, assemblies and files"] = "Поиск по точным ID символов C#, сборкам и файлам",
            ["By type"] = "По типу",
            ["Group by file"] = "Группировать по файлу",
            ["Toggle file grouping of published source symbols"] = "Переключить группировку опубликованных символов по файлам",
            ["Show all"] = "Показать все",
            ["Blocking only"] = "Только блокирующие",
            ["Filter source entries by published blocking reasons"] = "Фильтр исходников по опубликованным причинам блокировки",
            ["Expand or collapse "] = "Развернуть или свернуть ",
            ["Select "] = "Выбрать ",
            ["Virtualized accepted C# outline"] = "Виртуализированное дерево принятого исходного кода C#",
            ["Hide browser"] = "Скрыть обозреватель",
            ["Show browser"] = "Показать обозреватель",
            ["Toggle C# symbols outline pane"] = "Переключить панель дерева символов C#",
            ["Captured C#"] = "Захваченный исходный код C#",
            ["STALE · prior accepted snapshot"] = "УСТАРЕЛО · предыдущий принятый снимок",
            ["No decoded text"] = "Нет декодированного текста",
            ["Read-only · accepted bytes"] = "Только чтение · принятые байты",
            ["Find text · Ctrl+F / F3"] = "Найти текст · Ctrl+F / F3",
            ["Find literal text in captured C# editor"] = "Поиск точного текста в редакторе захваченного C#",
            ["Find previous literal source match, Shift F3"] = "Найти предыдущее точное совпадение, Shift+F3",
            ["Find next literal source match, F3"] = "Найти следующее точное совпадение, F3",
            ["More actions"] = "Дополнительно",
            ["Hide actions"] = "Скрыть действия",
            ["Toggle secondary source editor actions"] = "Переключить дополнительные действия редактора",
            ["Line"] = "Строка",
            ["Go"] = "Перейти",
            ["Go to exact captured source line"] = "Перейти к точной строке захваченного исходника",
            ["Copy visible"] = "Копировать видимое",
            ["Copy exact visible decoded captured C# and EOL"] = "Копировать видимый декодированный C# и окончания строк",
            ["◀ Lines"] = "◀ Строки",
            ["No captured lines"] = "Нет захваченных строк",
            ["Lines ▶"] = "Строки ▶",
            ["Published source facts"] = "Опубликованные сведения об исходнике",
            ["Close facts"] = "Закрыть сведения",
            ["Copy facts"] = "Копировать сведения",
            ["Filter observed dependencies"] = "Фильтр наблюдавшихся зависимостей",
            ["No matches in captured dependency rows."] = "В захваченных зависимостях совпадений нет.",
            ["Previous"] = "Назад",
            ["Next"] = "Далее",
            ["added · current snapshot only"] = "добавлено · только для текущего снимка",
            [" · first 25,000 only"] = " · только первые 25 000",
            ["ambiguous identities"] = "неоднозначных идентичностей",
            ["Hits · "] = "Совпадения · ",
            ["Lines "] = "Строки ",
            ["Dependencies "] = "Зависимости ",
            ["Observed edge "] = "Наблюдаемая связь ",
            [" · PARTIAL"] = " · ЧАСТИЧНО",
            ["Hide hits"] = "Скрыть результаты",
            ["Toggle bounded source search results"] = "Переключить ограниченные результаты поиска исходника",
            ["Pin baseline"] = "Закрепить исходную версию",
            ["Pin accepted captured source version for comparison"] = "Закрепить принятую захваченную версию исходника для сравнения",
            ["Pinned this accepted source in memory for cross-revision comparison."] = "Эта принятая версия исходника закреплена в памяти для сравнения ревизий.",
            ["Editor"] = "Редактор",
            ["Compare"] = "Сравнить",
            ["Compare two independently accepted exact C# source identities"] = "Сравнить две независимо принятые точные идентичности исходника C#",
            ["Hide facts"] = "Скрыть сведения",
            ["Facts"] = "Сведения",
            ["Toggle exact published source-only facts pane"] = "Переключить панель точных опубликованных сведений только об исходнике",
            ["Details"] = "Подробности",
            ["Open exact source provenance in global Inspector"] = "Открыть точное происхождение исходника в общем инспекторе",
            ["Open HWIR"] = "Открыть HWIR",
            ["Activate accepted C# file"] = "Активировать принятый файл C#",
            ["Close local C# file tab"] = "Закрыть вкладку локального файла C#",
            ["HWIR cross probe blocked: exact member relation unpublished"] = "Переход к HWIR заблокирован: точная связь с элементом не опубликована",
            ["Line is outside the bounded accepted text projection."] = "Строка находится за пределами ограниченного представления принятого текста.",
            ["Stale publication: revalidate before a new file selection."] = "Публикация устарела: перед выбором нового файла проверьте её повторно.",
            ["Duplicate exact symbol/location identity. Selection blocked."] = "Обнаружена повторяющаяся точная идентичность символа и расположения. Выбор заблокирован.",
            ["Selected published metadata only · exact captured text unavailable."] = "Выбраны только опубликованные метаданные · точный захваченный текст недоступен.",
            ["Source tab blocked: stale or ambiguous published identity."] = "Вкладка исходника заблокирована: опубликованная идентичность устарела или неоднозначна.",
            ["No match in displayed captured prefixes."] = "Совпадений в отображаемых захваченных фрагментах нет.",
            ["Copy blocked: no current read-only source document."] = "Копирование заблокировано: нет актуального доступного только для чтения документа исходника.",
            ["Copied exact accepted source-only observations · not Roslyn admission/evidence."] = "Точные принятые наблюдения только об исходнике скопированы · это не допуск Roslyn и не evidence.",
            ["No such captured line; cannot jump past truncation."] = "Такой захваченной строки нет; переход за границу усечения невозможен.",
            ["This file is already listed."] = "Этот файл уже добавлен в список.",
            ["Could not add the selected C# input."] = "Не удалось добавить выбранный входной файл C#.",
            ["Decoded-text comparison · NOT equivalence"] = "Сравнение декодированного текста · НЕ эквивалентность",
            ["Comparison blocked"] = "Сравнение заблокировано",
            ["Added"] = "Добавлено",
            ["Removed"] = "Удалено",
            ["Changed"] = "Изменено",
            [" · PARTIAL / bounded"] = " · ЧАСТИЧНО / ограничено",
            ["Open a second accepted revision of the same exact member to compare."] = "Откройте вторую принятую ревизию того же точного элемента для сравнения.",
            ["Current source identity unavailable"] = "Текущая идентичность исходника недоступна",
            ["Baseline rev "] = "Исходная ревизия ",
            [" · raw SHA "] = " · исходный SHA ",
            ["Current rev "] = "Текущая ревизия ",
            ["No published source entries"] = "Нет опубликованных исходников",
            ["Ambiguous published member identity"] = "Опубликованная идентичность элемента неоднозначна",
            ["Open a publication with a source inventory and captured C#."] = "Откройте публикацию с инвентарём исходников и захваченным C#.",
            ["Raw captured bytes may be valid but UTF-8 is invalid or decoded text is unavailable. No live file fallback."] = "Захваченные байты могут быть корректны, но UTF-8 недействителен или декодированный текст недоступен. Чтение локального файла не выполняется.",
            ["Publication has source metadata only or a blocked captured document. Open an accepted capture with valid UTF-8."] = "В публикации есть только метаданные исходника либо захваченный документ заблокирован. Откройте принятую копию с корректным UTF-8.",
            ["Go to source search hit "] = "Перейти к результату поиска исходника ",
            ["Select captured source line "] = "Выбрать строку захваченного исходника ",
            ["… partial line"] = "… неполная строка",
            ["Search results"] = "Результаты поиска",
            ["Virtualized read-only captured C# editor with line numbers"] = "Виртуализированный редактор захваченного C# только для чтения с номерами строк",
            ["Close source facts pane"] = "Закрыть панель сведений об исходнике",
            ["Copy exact source-only producer observations"] = "Копировать точные наблюдения producer только об исходнике",
            ["Filter captured dependency kind, assembly, target or path"] = "Фильтр захваченных зависимостей по виду, сборке, цели или пути",
            ["Previous published source dependency page"] = "Предыдущая страница опубликованных зависимостей исходника",
            ["Next published source dependency page"] = "Следующая страница опубликованных зависимостей исходника",
            ["Bounded source-only compiler facts; not verification"] = "Ограниченные сведения компилятора только об исходнике; не подтверждение",
            [" · NoText"] = " · Нет текста",
            [" · Inventory"] = " · Только инвентарь",
            [" · Unsupported"] = " · Не поддерживается",
            [" · Ambiguous"] = " · Неоднозначно",
            [" · blocked"] = " · заблокировано",
            ["Assembly"] = "Сборка",
            ["Namespace"] = "Пространство имён",
            ["Type"] = "Тип",
            ["Declaration"] = "Объявление",
            ["Member"] = "Элемент",
            ["File"] = "Файл",
            ["Available"] = "Доступно",
            ["NoText"] = "Нет текста",
            ["InventoryOnly"] = "Только инвентарь",
            ["Unsupported"] = "Не поддерживается",
            ["Ambiguous"] = "Неоднозначно",
            ["Search result"] = "Результат поиска",
            ["Bounded UI-only decoded source comparison"] = "Ограниченное сравнение декодированного исходника только в интерфейсе",
            ["Read-only decoded captured C# line "] = "Строка декодированного захваченного C# только для чтения ",
            [" · duplicate reference"] = " · повторная ссылка",
            [" · unavailable"] = " · недоступно",
            ["duplicate reference"] = "повторная ссылка",
            ["Unsupported project type"] = "Тип проекта не поддерживается",
            ["Preview limit reached"] = "Достигнут предел предпросмотра",
            ["No C# projects declared"] = "В решении не объявлены проекты C#",
            ["Missing, unsupported or outside the selected scope"] = "Отсутствует, не поддерживается или находится вне выбранной области",
            ["The solution declares this project path more than once; project preview is ambiguous."] = "Решение объявляет этот путь проекта несколько раз; предпросмотр неоднозначен.",
            ["Cannot read solution within preview limits"] = "Не удалось прочитать решение в пределах лимитов предпросмотра",
            ["Folder depth limit"] = "Достигнут предел глубины каталогов",
            ["Declared dependencies"] = "Объявленные зависимости",
            ["C# files on disk"] = "Файлы C# на диске",
            ["Refresh"] = "Обновить",
            ["Collapse all"] = "Свернуть всё",
            ["Remove from list"] = "Удалить из списка",
            ["Collapse "] = "Свернуть ",
            ["Expand "] = "Развернуть ",
            ["Reading "] = "Чтение ",
            ["No matches in "] = "Нет совпадений в "
        };

    internal static string EntrySummary(int entries, int treeRows, int ambiguous,
        bool truncated, UiLanguage language)
    {
        if (language != UiLanguage.Russian)
            return $"{entries} {(entries == 1 ? "entry" : "entries")} · {treeRows} tree rows" +
                (truncated ? " · first 25,000 only" : "") +
                (ambiguous == 0 ? "" : $" · {ambiguous} ambiguous identities");

        return $"Записи: {entries} · Строки дерева: {treeRows}" +
            (truncated ? " · Показаны первые 25 000" : "") +
            (ambiguous == 0 ? "" : $" · Неоднозначные идентичности: {ambiguous}");
    }

    internal static string Translate(string english, UiLanguage language)
    {
        if (language != UiLanguage.Russian) return english;
        if (english.StartsWith("Copy blocked: ", StringComparison.Ordinal))
            return "Копирование заблокировано: " + english["Copy blocked: ".Length..];
        if (english.StartsWith("Clipboard unavailable: ", StringComparison.Ordinal))
            return "Буфер обмена недоступен: " + english["Clipboard unavailable: ".Length..];
        if (english.StartsWith("Activate accepted C# file ", StringComparison.Ordinal))
            return "Активировать принятый файл C# " + english["Activate accepted C# file ".Length..];
        if (english.StartsWith("Close local C# file tab ", StringComparison.Ordinal))
            return "Закрыть вкладку локального файла C# " + english["Close local C# file tab ".Length..];
        if (english.StartsWith("Go to source search hit ", StringComparison.Ordinal))
            return "Перейти к результату поиска исходника " + english["Go to source search hit ".Length..];
        if (english.StartsWith("Select captured source line ", StringComparison.Ordinal))
            return "Выбрать строку захваченного исходника " + english["Select captured source line ".Length..];
        return Russian.TryGetValue(english, out string? translated) ? translated : english;
    }
}
