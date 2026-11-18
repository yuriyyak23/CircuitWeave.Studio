# UXV2-TRACE · Traceability Explorer UX06 и F12 — план переноса и закрытия UX-фазы

**Приоритет:** P0. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Producer source map и Roslyn provenance — authority вне UI.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/TraceabilityExplorer.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityExplorer.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/TraceabilityProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/TraceabilitySourceDocument.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilitySourceDocument.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Accessibility/Ux14ExactDefinition.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14ExactDefinition.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Traceability/ExactSourceTarget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Traceability/ExactSourceTarget.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/HwirWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/HwirWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/SourceWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-TRACE-T01.** Создать общий read-only Traceability Workspace на producer-published map с SHA/size/unique graph/project identity.
- [ ] **UXV2-TRACE-T02.** Перенести relation table Source/HWIR/RTL/Physical с точными statuses ExactPublished/Ambiguous/Unmapped/NotAvailable и explanatory reasons.
- [ ] **UXV2-TRACE-T03.** Добавить filter/group/pagination, coverage-unknown denominator и контекстный Inspector с digest/commit/path/span.
- [ ] **UXV2-TRACE-T04.** Сделать comparison двух captured source map sets только при точном scope с bounded Added/Removed и без inferred links.
- [ ] **UXV2-TRACE-T05.** Связать F12 definition с unique source-map artifact SHA, единственным node row, positive line и accepted revision; иначе disabled.
- [ ] **UXV2-TRACE-T06.** Использовать настоящее typed cross-stage navigation only if both endpoint digests published and matched, никогда displayName join.
- [ ] **UXV2-TRACE-T07.** Проверить duplicate source location, wrong source SHA, stale graph, 1:N, mismatched commit, unresolved physical, accessibility.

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

[PROMPT_08-VERIFY-TRACE.md](prompts/PROMPT_08-VERIFY-TRACE.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_08-VERIFY-TRACE.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.

## Implementation ledger · Draft UXV2-TRACE F12 slice (18.11.2026)

Branch `feat/uiv2-s07-trace-strict-f12` from `master` `9eb44128`; **not merged / CI NotRun until observed**.
See [implementation ledger](../../implementation/UXV2_TRACE_F12_STRICT_20261118.md).

- **T01/T02/T03 Partial:** `TraceabilityProjector` uses accepted SourceMap/default graph inspected SHA+size, one source node/location, explicit ExactPublished/Unmapped/Ambiguous/NotAvailable and 24-row paging; no invented proof denominator.
- **T04 Partial:** pinned UI-only same-project projection diff (bounded; no equivalence or RTL inference).
- **T05 Partial:** WinUI F12 and disabled Edit menu via `StudioRoot` → `ExactSourceTargets`, refuses duplicate, wrong SHA, stale/no source line. Exact definition reveals captured published location in trace view only.
- **T06 Blocked:** typed Source→RTL/physical navigation and read-only source editor cursor transfer need upstream endpoint contracts.
- **T07 Partial/NotRun:** 2 negative TEST-ONLY smoke assertions added; Windows GUI/UIA/DPI and real publisher QA still NotRun.

## TRACE-01 · Filter by correspondence status

The existing Traceability Explorer combines node/path/symbol search with an
Exact published, Ambiguous, Unmapped or Not available status filter. Changing
a filter returns to the first page. Selection uses the current projected row
instance; an ordinal reused by a new snapshot cannot select its details.
An external definition selection must pass the active filter to show details.
The exact F12 gate and producer-owned RTL correspondence dependency still apply.
Two smoke assertions cover duplicate locations and selection scope. Windows
build, smoke and native focus acceptance require executed CI or native evidence.
