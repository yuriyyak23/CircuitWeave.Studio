# S01 · C# Sources и исходная идентичность — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [01-SOURCES.md](../01-SOURCES.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Roslyn ownership и per-member admission остаются у producer; локальные исходники не подменяют publication.

## Current Core intake gate · 2026-11-23

Studio ConsumerE2E accepts the latest available clean-baseline MultiplyWord manifest (SHA-256 `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`) with 17 checks; this is not a publication from current dirty Core. The current Core root/source join receipt (`processor-root-source-capture-join-20261124/receipt.json`, SHA-256 `04bc1b1e9c8dbb2c4da07058de94035c319c55a3812b1c286c8d405fab819ab0`) is `MismatchRequiresReview` / `NotAdmitted`: claimed `ScalarAluOps.cs` SHA differs from the raw captured source SHA. Studio's non-publication ConsumerE2E rejects it with 3 checks and creates no session. Keep Source↔HWIR↔RTL `Unmapped`; do not add a receipt parser or infer provenance from the staged Csc closure. Unlock this stage with a corrected Core-owned root/source binding to pinned PE/PDB and raw capture, followed by a bounded admitted Studio publication. Stage evidence and commands: [External Tools queue](../../../../../docs/roadmap/External_Tools_Integration_Queue.md).

## Source admission summary · 2026-11-24

S01 now shows the already admitted source-inventory metadata in Projects: disposition, captured source identities, producer-reported listed-input/root-project/import claims, producer-declared type-stage row count, source-only blocking-reason count, generated-source provenance, Roslyn/Csc admission and source reachability. All producer statements are explicitly unqualified; missing states say `Not established` or `Not published`. Native UIA on the current Core dispatch publication showed 1,239 captured source identities, 1,576 producer-reported checked files, 138 imports / 6 projects / 821 occurrences, 3,183 unqualified producer type-stage rows, no generated-source provenance, and no source reachability. Roslyn/Csc admission remains `Not established`. This is **Partial** for T03: bounded summary and source-only blocking counts are exposed, but producer warning detail and complete owner admission remain upstream; no raw argv/capture parsing was added. Narrator, High Contrast and DPI are `NotRun`.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/SourceWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Source/SourceEditorUiState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceEditorUiState.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Source/SourceWorkspaceIndex.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceWorkspaceIndex.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **S01-SOURCES-T01.** Сохранить существующий принятый read-only редактор и typed source-file tabs; не создавать второй редактор.
- [ ] **S01-SOURCES-T02.** Перенести из старого Explorer навигацию assembly/type/member/partial declarations, nested types, dependencies и source reachability в контекстные панели нового S01.
- [~] **S01-SOURCES-T03.** Частично: Projects показывает producer type-stage summary, source-only blocking-reason count, generator provenance и отсутствие Roslyn/Csc admission; детальные producer warnings и полное admission остаются upstream.
- [ ] **S01-SOURCES-T04.** Реализовать переход в исходный захваченный документ лишь при единственной точной паре repository/commit/path/span/digest.
- [ ] **S01-SOURCES-T05.** Связать S01 с общими artifact-tabs/split и локальным сравнением двух SHA-bound source captures.
- [ ] **S01-SOURCES-T06.** Дополнить безопасный copy diagnostics, фильтрацию, bounded поиск, понятную потерю focus на смене ревизии.
- [ ] **S01-SOURCES-T07.** Проверить утерю данных, duplicate symbols, partial class, неверный digest, NoProject/Stale и native keyboard/focus.

## 4. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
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

## Инкремент Draft PR: explicit template import (18.11.2026)

S01 остаётся **read-only** на основе ранее принятого `StudioWorkspaceSession`.
`SourceWorkspacePage`, `SourceEditorUiState`, `SourceWorkspaceIndex`,
`SourceSymbolFacts` и `SourceSnapshotComparison` **не заменены**:
существующие member/location facts и bounded compare относятся к опубликованному
inventory/capture, не к новому локальному C# импорту. Новый независимый
`ImportTemplateWorkflow` сканирует только выбранный вручную файл .cs и не
добавляет результаты в S01, source map, HWIR или evidence.

Состояние T01/T03/T05/T06: existing S01 implementation; incremental changes
**NotChanged**. T02/T04/T07 и native QA остаются открытыми, включая
producer-qualified per-member admission, реальные source-map spans, UIA и
полную проверку публикации на Windows. Вся импортная функциональность
учитывается в `PLAN_UXV2-IMPORT.md`; отсутствие локальной сборки не является
PASS и не означает завершения S01.

## SOURCES-01 · Partial type declaration navigation

T02 now shows the individually published declaration coordinates of a partial
type in the existing virtualized Sources outline. Selecting a declaration
uses the existing captured-file tab and requires its exact declared path,
coordinate and raw SHA in the admitted revision. Duplicate coordinates appear
once with an Ambiguous status and cannot open a file. Inventory-only declarations
remain inspectable as metadata. Native keyboard/focus and Windows build/smoke
remain NotRun until execution is observed. Nested type relationships and typed
reachability remain separate work. No per-member Roslyn admission is inferred.

## SOURCES-02 · Bounded dependency paging

T02 exposes all of the first 32 admitted producer dependency observations in
pages of eight in the existing source facts panel. Selecting another symbol or
refreshing the accepted snapshot resets the pager. The panel distinguishes an
explicitly empty observation list from an unpublished list and retains the
truncation notice. Dependency rows remain source-only metadata. Typed nested
relationships and transitive reachability still require producer data.
The active Sources smoke checks cover overflow, the last page and empty versus
unpublished observations. Windows and native focus acceptance remain NotRun
until execution is observed.

## SOURCES-03 · Search published dependency observations

T02/T06 add bounded case-insensitive filtering by kind, target, assembly or
path in the existing source facts panel. The filter covers captured rows only,
keeps producer order and resets the page when the query or accepted selection
changes. Copy facts still exports the bounded selection report, including
observations outside the current filter. No nested or transitive relationship
is inferred. Two active smoke checks cover bounded matching, stale state and
oversize input. Windows build, smoke and native focus remain NotRun.

## SOURCES-04 · Editor-first layout

Kept the source outline and code search visible while moving line jump, font,
copy, compare, facts and inspector commands under More actions. The outline
uses compact labels with the full bounded label in a tooltip. Global Project
Explorer shows graph nodes in HWIR and keeps stage navigation throughout.
Sources uses either the bottom facts panel or the global inspector, freeing
space for code. Inspector labels and values wrap within the pane.

No native acceptance result yet. Check keyboard search and secondary actions,
Facts ↔ Details switching, and long published identifiers at 1366×768/1440×900
with 100–200% DPI before recording native PASS.

## C# Sources · браузер и подсветка

В левой панели доступны Symbols и Projects. Projects показывает корневой проект из принятого инвентаря и позволяет добавить или убрать до 32 локальных путей `.sln`, `.slnx` и `.csproj` через системный диалог. Список хранится в памяти для текущей ревизии публикации. Добавление регистрирует путь для просмотра. Раскрываемое дерево описано ниже. Исходники для просмотра по-прежнему поступают из принятого захвата.

Подсветка использует синтаксический разбор Roslyn в фоне над ограниченным захватом. Цвет применяется к видимым фрагментам, включая продолжения многострочных комментариев. Копирование использует исходную модель строк. При High Contrast отображаются системные цвета.

## Открытый долг C# authoring

- [~] **Локальный C# Solution Explorer — Partial.** Есть добавление до 32 выбранных `.sln`, `.slnx`, `.csproj`, bounded дерево, поиск, удаление и повторное чтение. Список живёт только в редакторском состоянии; повторное открытие из конфигурации и виртуальные папки решения остаются открытыми. Просмотр не вычисляет MSBuild imports и не запускает сборки, генераторы или hooks. Результат сборки и принадлежность символа к компиляции устанавливает producer.
- [ ] **Единая JSON-конфигурация проекта Studio.** Спроектировать версионированный редактируемый файл настроек, где перечислены C# входы, модули и выбранные части проекта, их зависимости, IP/CSR bindings, параметры целей и конфигурации стадий. Отдельно определить поля путей и схему миграции, атомарное сохранение, валидацию ссылок и неизвестных версий. Существующий `studio.project.json` остаётся контрактом опубликованного снимка. Машинные профили инструментов и одноразовые разрешения остаются вне проектного JSON.

Локальная проверка Windows (историческая): на публикации HybridCPU видны цвета ключевых слов и строк, корневой проект показан в Projects. Нативным диалогом добавлены `.slnx` и `.csproj`, обе записи видны в списке. Тогда smoke выполнил 834 проверки, включая многострочный комментарий на границе страниц. Dark, High Contrast и CI отдельно не проверялись.

## Локальный Solution Explorer

Режим Projects показывает раскрываемые решения, проекты, объявленные зависимости и папки с C# файлами на диске. Добавлены поиск и повторное чтение. Перечень файлов отражает содержимое папок, а состав компиляции определяет producer. Просмотр ограничен каталогом выбранного входа и бюджетом элементов. MSBuild не вычисляется. В долге остаются сохранение списка в JSON и отображение виртуальных папок решения.

## S01 · Partial ru-RU chrome (23.11.2026)

The saved `UiLanguage` now reaches `SourceWorkspacePage`. A dedicated
`SourceUiStrings` map localizes the no-project state, source/project browser
headings, core search/filter controls, editor navigation and accessibility
names. Captured C# text, IDs, producer facts and unrecognized refusal details
remain verbatim. English/Russian identity and verbatim passthrough have smoke
coverage; UIv2 smoke PASS 956 checks and Release x64 UIv2
rebuild PASS (83 warnings, 0 errors). The follow-up also localizes the bounded
inventory summary, source tree level/state labels, comparison and line
automation names, and UI-owned solution-preview statuses/details/actions.
Dynamic filesystem paths and captured/producer values remain verbatim. Native Release UIA spot check on the
repository sample showed localized Symbols/Projects, search placeholders,
grouping/filter controls, browser toggle, Sources Explorer heading and Add
action; captured `AddWordSample.cs` remained visible as read-only accepted
text. That native spot check predates the latest summary/solution-tree
localization and is not a native acceptance of the current build. Russian
chrome remains partial: some stage/tab captions, editor actions, dynamic
diagnostics and producer facts retain their source language by design or await
review. Narrator, keyboard, contrast, DPI/resize and filesystem acceptance
remain NotRun.

## Файл решения Studio

Файл `*.cwsolution` использует JSON-схему `cwstudio.solution/v1`. Команды меню «Файл» сохраняют и открывают ссылку на `studio.project.json`, список C#-входов, открытые вкладки стадий и активную вкладку. Studio заново проверяет публикацию, затем восстанавливает этот список и вкладки. Пути на том же диске записываются относительно файла решения. Публикация и исходные файлы остаются отдельными. Пользовательская компоновка и профиль инструментов по-прежнему хранятся локально, состояние отдельных редакторов не входит в v1. Настройки сборки, модулей и стадий остаются отдельной задачей.

## SOURCES-05 · Повторные project declarations

`SolutionOutline` previously removed repeated solution project paths with `Distinct`, hiding an ambiguous declaration as if the inventory were clean. Repeated declarations are now kept as explicit `duplicate reference` rows and their project trees are not read. The focused UIv2 contract smoke verifies that both declarations remain visible and neither is expanded as a project preview. `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Debug` passed 857 checks on 2026-11-23; it emitted existing nullable warnings in unrelated traceability, optimization, waveform, and smoke code. This closes only duplicate-reference handling in the local Solution Explorer. Native UI, filesystem race/ACL behavior, and the rest of the S01 backlog remain NotRun/open.

## Native Sources UIA spot-check (23.11.2026)

On the open stage-aware accepted snapshot, UIA exposed the Sources view summary `Records: 25000 · Tree rows: 25157 · first 25000 shown`, a read-only accepted C# editor, and lines 82–201 of 399. This confirms bounded UI projection presence for one runtime state; it does not establish capture identity correctness beyond the displayed read-only status, latency, memory, keyboard traversal, or Narrator speech. Keep GUI performance and complete native acceptance **NotRun** pending separate measurements. Navigation appeared after the computer-use bridge reported user input, so no test action is claimed as the cause.

## Bridge → HWIR byte-digest membership admission · 24.11.2026

Сравнение Bridge-reported HWIR digest требует, чтобы inspected artifact был единственной записью manifest с этим ID и единственной точной записью по kind/path/SHA/size. Orphan inspection, повторный ID и одноимённая manifest-запись с иными метаданными теперь fail closed. Это byte comparison, а не source lineage или compiler admission. UIv2 smoke прошёл **1,103 checks**, dispatch-v7 ConsumerE2E — **21/21**; native UIA/Narrator/keyboard/High Contrast/DPI после правки не запускались.

**Повторный ID в inspection inventory · 25.11.2026:** Закрыта вторая половина gate: один точный HWIR manifest member больше не даёт Bridge digest match, если полный `session.Artifacts` содержит ещё одну inspection с тем же ID под другим kind. UIv2 smoke **1,109**, dispatch-v7 ConsumerE2E **21/21**, Release x64 build **0 errors / 63 warnings**. Результат сравнения остаётся только byte digest; Source ↔ HWIR ↔ RTL lineage не выводится.
## SOURCES-06 · F12 graph/source-map artifact ID collision

The exact F12 resolver now rejects a graph or SourceMap artifact ID that also occurs under another kind in the accepted inspection list or project manifest. Both IDs must resolve to one exact, SHA/length-pinned manifest member before Source navigation is enabled. UIv2 smoke passed **1,111 checks**, including synthetic cross-kind collisions for both inventory sources; dispatch-v7 ConsumerE2E passed **21/21** and Release x64 build passed **0 errors / 63 warnings**. This secures document origin selection only: SourceMap v1 still lacks captured-source artifact bindings and exact Source↔RTL endpoint lineage. Native F12 keyboard/focus acceptance remains `NotRun`.
