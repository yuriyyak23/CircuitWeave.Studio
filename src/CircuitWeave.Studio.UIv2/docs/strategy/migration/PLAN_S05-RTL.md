# S05 · SystemVerilog, netlist и диагностика — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [05-RTL.md](../05-RTL.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Развивать RTL viewer и диагностику непосредственно в `CircuitWeave.Studio.UIv2`, сохраняя текущие рабочие экраны и закрывая подтверждённые пробелы. Старый `CircuitWeave.Studio.WinUI` исключён из дальнейшей модернизации; исторические упоминания в записях не задают scope. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** SV compilation, compiler source-map authority и EDA host ownership вне UIv2.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/RtlWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/RtlWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Rtl](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Rtl) | Актуальный компонент / архитектурная точка интеграции |
| [Views/DiagnosticsWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/DiagnosticsWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **S05-RTL-T01.** Сохранить read-only RTL viewer, bounded lexical navigation, netlist connectivity и диагностику в UIv2.
- [~] **S05-RTL-T02.** UIv2 owns per-artifact tabs through shared DOCS host and includes bounded search/selection and syntax/diagnostic panels; producer-bound source spans and exact diagnostic navigation remain open.
- [ ] **S05-RTL-T03.** Подключить Yosys JSON connectivity только как validated producer artifact с bounded parser/reader текущего SDK, без универсального SV parser.
- [ ] **S05-RTL-T04.** Перенести ясную разницу between lint candidate, published diagnostics, accepted RTL и independently verified correspondence.
- [ ] **S05-RTL-T05.** Verible/Slang/Yosys выводить через existing pinned host только при явно разрешённой операции, source execution оставить Blocked по isolation gate.
- [ ] **S05-RTL-T06.** Связать source/HWIR/RTL сигналы только по exact typed mapping и двум sha, F12 при отсутствии relation disabled.
- [ ] **S05-RTL-T07.** Проверить malformed SV, duplicate module names, stale artifact, huge netlist, keyboard/UIA, no implicit launches.

## 4. План поставки отдельными PR

1. **Inventory + contracts:** сверять текущие UIv2 компоненты с опубликованными producer contracts; составить матрицу «есть / partial / blocked», зафиксировать owner. Старый WinUI не является scope модернизации. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 5. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## Инкремент S05-V — exact selection/stale read-only gate (Draft PR, 18.11.2026)

**Срез:** `master` `9eb44128f424d20407b4cd28d3354aa823e598ab`. Конкретный S05-RTL-T01/T02/T04/T06 subset,
не закрытие всей фазы. UIv2 `RtlArtifactSelection.Resolve` используется в
`RtlWorkspacePage`: только первый stage-entry может выбрать первый артефакт;
уже существующий выбранный artifactId+SHA+revision никогда не заменяется
другим при отсутствии exact match. При `Stale` текстовый Code viewer
отключается, даже если остался прежний immutable capture; invalid SHA/size
остаются `Blocked` по `RtlWorkspaceProjection.From`. Для будущего F12
`allowInitialSelection=false`: отсутствие exact target всегда означает
`Unmapped`, без перехода по имени. Отображаемый Problems остаётся
project-level unpositioned string list, не RTL-spans.

Старый `SystemVerilogCodeView` (regex/name-only, unqualified) и
`CodeWorkbench` (disabled diagnostic jump) используются только как references.
Старые Yosys/Verible/Slang panels не импортированы: есть read-only
`RtlNetlistProjection` и пассивные per-tool Blocked reasons из
`ToolRouteCatalog`; `ExternalViewerPolicy` запрещает launch.
Реальный per-artifact shared TabView/split — `UXV2-DOCS` отдельно.

**Checks:** два новых assertions в существующем `RtlS05Smoke`: bad RTL
SHA → no display; missing exact mapping/wrong SHA/stale → no jump.
Исходники тестов не означают PASS. Windows/.NET 11 build, headless smoke
и native UIA/Narrator/High Contrast/DPI — `NotRun` до проверенных logs.
Ни один source-only candidate/EDA exit 0 не доказывает RTL equivalence.
Подробный [phase ledger](PLAN_S05-RTL.md).

**Открытые gates:** producer-owned digest-bound RTL↔source span,
позиционные compiler diagnostics, shared artifact tabs/split,
UXV2-TOOLS approved one-use fixed command host, native Windows QA.

## Инкремент RTL-01 · поиск сообщений в Problems

Problems в RTL Workspace фильтрует отображаемые строки текущей принятой
публикации. Поиск ограничен первыми 4096 сообщениями и возвращает страницы
по 10 строк. Интерфейс показывает ограничение и сбрасывает страницу при
изменении запроса. Stale закрывает доступ к результатам. Это строки уровня
проекта. Позиционный переход остаётся недоступен до producer-контракта,
который привяжет диагностику к RTL-артефакту, SHA и диапазону текста.

Две проверки в существующем RtlS05Smoke покрывают ограничение поиска,
границу страницы, stale и чрезмерно длинный запрос. Windows build, smoke
и нативная приёмка остаются NotRun до появления результатов выполнения.

## RTL-02 · Страницы портов проверенного netlist

Netlist показывает до 40 портов выбранного модуля на страницу в порядке
опубликованных данных. Смена модуля или повторная инспекция сбрасывает
страницу. Порты, ячейки и числовые биты листаются независимо. Две проверки
в активном RtlS05Smoke покрывают хвост списка и пустой модуль. Сборка,
smoke и нативная приёмка требуют выполненного Windows CI.

## RTL-03 · Подсветка текста SystemVerilog

Вкладка Code выводит уже захваченные строки через нативный selectable WinUI
RichTextBlock. Цвета различают ключевые слова, комментарии, строки, числа и
неинтерпретированные директивы. Переходы по страницам сохраняют контекст
блочных комментариев. Обрезанные строки и High Contrast остаются простым
текстом. Координаты, копирование страницы и доверие к снимку сохраняются.
Добавлены две активные smoke-проверки. Нативные темы и выделение требуют
Windows-приёмки.

## Локальная проверка подсветки · 18.11.2026

Палитра подключается к фактически созданному элементу и обновляется при смене темы и High Contrast. Если регистрация системного события недоступна, состояние High Contrast считывается таймером до размонтирования. На Windows в Light визуально проверены SystemVerilog и MLIR на публикации stage-aware fault winner; CI, Dark и High Contrast acceptance остаются NotRun. Smoke проверяет границы страниц и сохранение текста. Подсветка лексическая и не является семантическим анализом.

## RTL-04 · Preserve read-only preview tab-stop policy (23.11.2026)

Release build analysis found `ReadOnlyText` setting `IsTabStop` through a raw
`.Set(...)` callback. Reactor resets pooled properties on return, so that value
could be lost on rerender and read-only code preview could re-enter keyboard
traversal. The helper now uses the `IsTabStop(!gutter)` modifier supported by
the control builder. Release x64 UIv2 project build passes with 83 warnings
and 0 errors; the prior `REACTOR_POOL_001` warning at this control is gone.
This is build/analyzer evidence, not native keyboard/UIA acceptance; RTL focus,
selection and keyboard traversal remain open.
