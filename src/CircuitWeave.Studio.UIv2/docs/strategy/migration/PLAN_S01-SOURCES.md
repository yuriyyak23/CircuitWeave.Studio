# S01 · C# Sources и исходная идентичность — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [01-SOURCES.md](../01-SOURCES.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Roslyn ownership и per-member admission остаются у producer; локальные исходники не подменяют publication.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/CodeWorkbench.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeWorkbench.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/CodeDocumentView.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeDocumentView.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/CodeViewerModel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeViewerModel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/TraceabilitySourceDocument.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilitySourceDocument.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/SourceWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Source/SourceEditorUiState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceEditorUiState.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Source/SourceWorkspaceIndex.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceWorkspaceIndex.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **S01-SOURCES-T01.** Сохранить существующий принятый read-only редактор и typed source-file tabs; не создавать второй редактор.
- [ ] **S01-SOURCES-T02.** Перенести из старого Explorer навигацию assembly/type/member/partial declarations, nested types, dependencies и source reachability в контекстные панели нового S01.
- [ ] **S01-SOURCES-T03.** Показать состояние producer type stage, source warnings, provenance generator и missing Roslyn admission, не превращая source inventory в HWIR.
- [ ] **S01-SOURCES-T04.** Реализовать переход в исходный захваченный документ лишь при единственной точной паре repository/commit/path/span/digest.
- [ ] **S01-SOURCES-T05.** Связать S01 с общими artifact-tabs/split и локальным сравнением двух SHA-bound source captures.
- [ ] **S01-SOURCES-T06.** Дополнить безопасный copy diagnostics, фильтрацию, bounded поиск, понятную потерю focus на смене ревизии.
- [ ] **S01-SOURCES-T07.** Проверить утерю данных, duplicate symbols, partial class, неверный digest, NoProject/Stale и native keyboard/focus.

## 5. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 6. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## 7. Исполнительный промпт

[PROMPT_03-SOURCES-IMPORT.md](prompts/PROMPT_03-SOURCES-IMPORT.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_03-SOURCES-IMPORT.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.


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
