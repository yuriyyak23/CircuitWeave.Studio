# UX05 — Source/RTL/MLIR: профессиональный read-only code viewer

> **Статус:** план, все задачи открыты. **Приоритет:** P1. **Отдельная поставка:** самостоятельный PR; UX-фаза не требует реализации остальных UX-фаз. **Разрешённые изменения:** только `src/CircuitWeave.Studio.WinUI/**`.

## Результат
Сделать исходный код и опубликованный RTL/MLIR удобными для чтения, не создавая второй HDL-parser или редактор аппаратуры.

## Исходные файлы/адаптеры
- `Components/SystemVerilogCodeView.cs (RichTextBlock + Regex highlighter)`
- `Components/WorkbenchContent.cs (SystemVerilog/source map views)`
- `Components/WorkbenchSidePanels.cs (Captured/Generated Sources)`

## Закрываемые проблемы
- RichTextBlock с regex не годится как полнофункциональный code viewer больших файлов.
- Нет устойчивой навигации по строкам, синхронизации с selection и сравнения версий.
- Моноширинный код часто принудительно переносится, теряя визуальное выравнивание.

## Независимый чек-лист пользовательского функционала
- [ ] **UX-102** — Добавить номера строк в read-only source/RTL view без изменения текста.
- [ ] **UX-103** — Показывать выбранную строку и активный диапазон только по точному доступному location.
- [ ] **UX-104** — Сделать локальный поиск по открытому файлу с bounded result list.
- [ ] **UX-105** — Добавить Go to Line и проверку границ для пользовательского ввода.
- [ ] **UX-106** — Подсвечивать совпадения поиска без изменения исходной строки.
- [ ] **UX-107** — Внедрить folding module/function/always по опубликованным spans или UI-only безопасной лексике без семантических выводов.
- [ ] **UX-108** — Добавить минимальную навигационную overview/minimap для длинных файлов.
- [ ] **UX-109** — Предоставить список найденных/опубликованных объявлений модулей, честно маркируя качество обнаружения.
- [ ] **UX-110** — Обеспечить переход по заголовкам и символам только с доступными точными location.
- [ ] **UX-111** — Копировать точный видимый диапазон **декодированного текста** с сохранением доступной EOL-семантики; не заявлять byte-for-byte исходных файлов без независимой повторной проверки исходных байтов.
- [ ] **UX-112** — Отобразить source→RTL location только при валидном published mapping.
- [ ] **UX-113** — Добавить независимое read-only представление MLIR из MlirPreviews.
- [ ] **UX-114** — Поддержать выбор локальной темы синтаксиса без override High Contrast.
- [ ] **UX-115** — Дать регулируемый monospace font size и spacing.
- [ ] **UX-116** — Обеспечить горизонтальную прокрутку без обязательного word-wrap.
- [ ] **UX-117** — Показывать diagnostics в отдельной панели с явными links-to-source.
- [ ] **UX-118** — Реализовать side-by-side compare двух опубликованных source artifacts как визуальный diff.
- [ ] **UX-119** — Отображать artifact SHA-256, размер, идентичность и provenance рядом с заголовком.
- [ ] **UX-120** — Всегда показывать Truncated/Partial preview с точным лимитом, не писать в файл.

## Задачи разработки
- [ ] Создать CodeDocumentView и CodeLineView, не переписывая существующий SystemVerilogCodeView.SelectModule.
- [ ] Не выдавать Regex highlight за полноценный SystemVerilog parser; LSP-интеграция — только через текущие APIs.
- [ ] Большой текст показывать сегментами/виртуализированными строками; избегать одного бесконечного RichTextBlock.
- [ ] Side-by-side diff — presentation-only; разные snapshots/файлы маркировать идентичностями и не утверждать equivalence.

## Проверяемые критерии готовности
- [ ] Открытие RTL с длинными строками сохраняет пробелы, X/Z и нумерацию; CRLF/LF определяется и сохраняется лишь если исходный decoded text действительно содержит эти разделители.
- [ ] Go to Line, highlight, copied decoded text совпадают с полученной проверенной строковой проекцией; byte-identical archive export не заявляется.
- [ ] Cross-probe не доступен без точной published mapping.
- [ ] Локальное выделение и search не инициируют Roslyn/Slang/Yosys процессы.
- [ ] Release `win-x64` WinUI build с текущими pinned packages и без изменений в остальных проектах.
- [ ] Позитивный/пустой/повреждённый/stale snapshot; UX остаётся read-only.
- [ ] Проверить keyboard, screen reader, light/dark/high-contrast, 100–200% DPI и крупный published dataset на Windows.
- [ ] Зафиксировать фактические тесты и screenshots в отдельном PR; непроведённые проверки оставить непроверенными.

## Неприкосновенные инварианты
- WinUI 3 + Microsoft.UI.Reactor. Существующие Contracts, ToolProviders, Traces, Integration и producer остаются неизменными.
- Никаких `Process.Start`, Roslyn, файловых IO, компиляции, симуляции или hardware mutations внутри Reactor `Render`.
- Только явно проверенные published relations и immutable snapshots; запрет inferred proof и invented cross-probe.
- Не повышать `NotRun` / `Blocked` / `Unqualified` / `StructuralOnly` до `Verified`.
- Никакого обхода one-use consent, tool pins, sandbox; отключённые actions остаются отключёнными.
- Rollback локален WinUI: вернуть предыдущий component/feature flag без изменения данных.

## Уточнение аудита — лексическая подсветка и доказуемость копирования

`SystemVerilogCodeView.Render` сейчас принимает `string?` и создаёт `RichTextBlock` из regex-токенов. Поэтому сохранение **исходных байтов** (BOM/encoding/EOL) не гарантируется этой API. `Copy` должен называться «Copy displayed text», а не «Export original bytes». Для byte-identical export требуется отдельная approved file identity/recheck boundary и отдельная приёмка; не изменять текущий reader/API ради этого PR.

Дополнительно: regex-based module excerpt не является доказательством точного source span и не должен активировать `Go to Definition` без published mapping.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Дополнение к существующим UX-ID, без перенумерации. UI-only scope; при отсутствии producer/Contracts или разрешённого native API оставить `Blocked (outside UI scope)` и реализовать безопасный read-only fallback.

- [ ] В заголовке отображать source origin, artifact SHA, preview truncation и limitations decoded text; `string`-API не доказывает byte-for-byte identity.
- [ ] Переход source↔HWIR↔RTL требует опубликованного exact span; regex lexer или похожие module names не создают relation.
- [ ] Объяснять недоступность перехода (`stale digest`, нет mapping, нет semantic scope) без запуска LSP/process для угадывания.
- [ ] **Отрицательная приёмка:** одинаковые имена при чужом digest, stale snapshot и недоступный exact relation не дают ложный cross-probe/Verified; зафиксировать `UI implemented`, `Windows QA`, `upstream Blocked`, `NotRun` раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
