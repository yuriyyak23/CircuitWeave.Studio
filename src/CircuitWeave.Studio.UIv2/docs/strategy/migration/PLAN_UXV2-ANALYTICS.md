# UXV2-ANALYTICS · Engineering Analytics UX17 — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Аналитика никогда не является evidence/verification/signoff или вычислением новых EDA результатов.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/EngineeringAnalyticsPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/EngineeringAnalyticsProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ProducerRunReceiptProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ProducerRunReceiptProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Comparison/ComparisonPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Comparison/ComparisonPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Physical](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Physical) | Актуальный компонент / архитектурная точка интеграции |
| [Evidence](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Evidence) | Актуальный компонент / архитектурная точка интеграции |
| [Comparison/ComparisonScope.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Comparison/ComparisonScope.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-ANALYTICS-T01.** Создать отдельный Engineering Analytics Workspace с независимым bounded read-only projection из принятой session.
- [ ] **UXV2-ANALYTICS-T02.** Перенести data availability matrix и provenance-per-metric links на manifest artifact ID/SHA.
- [ ] **UXV2-ANALYTICS-T03.** Перенести counts graph nodes/edges/kinds, source groups, diagnostic severity, width distribution и VCD time buckets.
- [ ] **UXV2-ANALYTICS-T04.** Сохранить axis linear/log transforms, список/таблицу fallback и явный выбор chart datum с переходом к exact source.
- [ ] **UXV2-ANALYTICS-T05.** Сопоставление count deltas выполнять только для двух независимо принятых UXV2-COMPARE snapshots и подписывать UI-derived.
- [ ] **UXV2-ANALYTICS-T06.** Timing slack histogram, physical PPA scatter и power/area charts должны показывать NoData до producer numeric report с target/corner/units/constraints.
- [ ] **UXV2-ANALYTICS-T07.** Проверить missing and zero values, huge datasets, wrong source reference, stale snapshots, keyboard focus и high contrast.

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

[PROMPT_09-PHYS-ANALYTICS.md](prompts/PROMPT_09-PHYS-ANALYTICS.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_09-PHYS-ANALYTICS.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.

## Draft-инкремент UXV2-ANALYTICS / S08, 18.11.2026

- **Partial (code in draft branch, not merged):** `EngineeringAnalyticsProjection` + the table-first `DiagnosticsWorkspacePage` Engineering Analytics subview; one accepted `StudioWorkspaceSession`, bounded diagnostic literal-prefix rows, exact graph/source/VCD provenance and drilldown. **Menu:** Edit → Browse diagnostics / analytics; **route:** `WorkbenchView.Diagnostics` → `WorkspaceRouter` (`SessionPageProps.Revision`) → `DiagnosticsWorkspacePage` combo; current accepted revision is the state boundary. No new loader, DI registration or parser.
- **Partial:** S08 `PhysicalObservationProjection.Compare` refuses cross-session or cross-revision deltas in addition to existing target/corner/unit/constraint/library/netlist checks. No PPA chart, metric from raw format candidates or physical signoff.
- **Blocked (producer/UXV2-COMPARE owner):** two independently admitted session gates and dual-side compare workspace; versioned physical target/corner/constraints/library/units report contract, true diagnostics severity, temporal coverage mapping, source/graph cross-links. PPA stays NoData.
- **Smoke:** 2 targeted negative scenarios added to the existing UIv2 Smoke; execution **NotRun** at authoring, pending actual GitHub Actions jobs. Native WinUI keyboard/UIA/Narrator, High Contrast, DPI and process instrumentation are deferred acceptance gates, not claims of passing QA.

## ANALYTICS-01 · Published HWIR node kinds

The current Engineering Analytics table shows counts by published HWIR node
kind. The breakdown uses the existing graph budget and a bounded set of kind
buckets. Each row inherits its accepted graph artifact ID, SHA and size and
is labeled UI-derived / Unqualified. Wrong SHA, missing or ambiguous graph
admission, and stale sessions suppress the breakdown. Two active smoke
assertions cover exact origin, wrong SHA, and stale data. Windows build,
smoke and native acceptance require execution evidence.
