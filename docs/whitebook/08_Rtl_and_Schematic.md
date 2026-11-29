# SystemVerilog, схема и переход к Physical Design

UIv2 читает опубликованный ограниченный UTF-8 HDL. Код, outline, pinned tool inputs и экспорт опираются на точный артефакт текущего снимка. Режим компактных путей сокращает длинные абсолютные пути только в визуализации лексических комментариев. Исходные байты, координаты, поиск и копирование исходной страницы сохраняют исходные данные. [Проекция отображения](../../src/CircuitWeave.Studio.UIv2/Rtl/RtlCommentPathDisplay.cs).

Явная команда из outline переносит допустимое простое имя `module` как подсказку top в Stage 8. Session/revision, artifact ID, raw SHA и условия текущего RTL selection проверяются при подготовке и использовании подсказки. Пользователь проверяет предложенный top и отдельно запускает нужное действие. Для C# HLS публикации текущий UI блокирует эксперимент, пока отсутствует потребляемый publication-bound target с нужными constraints и library. [Реализация перехода](../../src/CircuitWeave.Studio.UIv2/Rtl/RtlPhysicalHandoff.cs).

Yosys JSON допускается как bounded netlist preview со своим типом и пинами. Встроенная схема и Graphviz визуализируют структуру. Verible lint/format preview и Icarus compile-only требуют явного действия и актуального pinned input. [Контракты форматов](../architecture/FORMATS_AND_EVIDENCE.md) · [Политика инструментов](../architecture/PROVIDERS.md).
