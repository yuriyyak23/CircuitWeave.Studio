# S08 · Physical Reports, Timing и PPA — план переноса и закрытия UX-фазы

**Приоритет:** P2. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [08-PHYSICAL.md](../08-PHYSICAL.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Версионированный physical producer schema и signoff verification пока gated; не домысливать числа.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/PhysicalDashboard.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/PhysicalDashboard.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/PhysicalDashboardModel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/PhysicalDashboardModel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/EngineeringAnalyticsPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/EngineeringAnalyticsProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/InstallationReportPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/InstallationReportPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/PhysicalWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/PhysicalWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Physical](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Physical) | Актуальный компонент / архитектурная точка интеграции |
| [Tooling/ToolReadiness.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Tooling/ToolReadiness.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **S08-PHYSICAL-T01.** Сохранить существующий S08 prerequisites, candidates, exact host-pinned EXT13 metrics и неподтверждённое сравнение.
- [ ] **S08-PHYSICAL-T02.** Перенести старую композицию Timing/Area/Power/Placement/Route/DRC/LVS как отдельные read-only вкладки с NoData для отсутствующих источников.
- [ ] **S08-PHYSICAL-T03.** Все WNS/TNS/path/area/power values допускать только по producer report binding: runId/top/target/PDK/corner/units/constraints/RTL and report SHA.
- [ ] **S08-PHYSICAL-T04.** Раздельно показывать observed candidate, unqualified parsed measurement и qualified signoff без заимствования статуса.
- [ ] **S08-PHYSICAL-T05.** Сравнение двух reports допускать лишь при совместимом target/corner/units/constraints и независимых run IDs.
- [ ] **S08-PHYSICAL-T06.** Обеспечить bounded metrics, histogram fallback, exact source references и copy/export marked unqualified.
- [ ] **S08-PHYSICAL-T07.** Не внедрять layout engine/OpenROAD process; внешний viewer handoff только с explicit host authorization и native QA.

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

## Draft-инкремент physical comparison gate, 18.11.2026

- **Partial, not merged:** `PhysicalObservationProjection.Compare` now refuses unrelated accepted sessions/revisions; already existing `Build` enforces exact EXT13 report and manifest/size/SHA, explicit OpenSTA time-unit config, ASIC Liberty / OpenROAD technology or FPGA device. No default session report admission from a candidate.
- **Blocked:** versioned producer-side signoff tuple (target/PDK/corner/constraints/library/units/method/run) and independent evidence gate; power, timing-path/STA path IDs, placements, thermal/DRC/LVS and qualified signoff. Dedicated UXV2-COMPARE dual-session workflow is a separate owner/dependency; report delta is UI arithmetic, not equivalence.
- **Checks (test-only, NotRun at authoring):** absent time unit + configuration produces no physical metric; mismatched accepted session scope produces no PPA delta. Windows/.NET 11 CI log, UIA/Narrator, DPI and zero-external-process confirmation must be recorded separately after actual jobs/gates.

## PHYS-01 · Bounded physical observation copy

Partial T06. The existing inspector offers an explicit clipboard action for
an admitted host-bound EXT13 report. The summary is marked Unqualified and
includes the digests, scope and display units already validated by the
projection. Raw report body, paths and inferred measurements are excluded.
The read-only report selection and comparison picks are scoped to the exact
accepted session and revision. There are two targeted checks in the active
PhysicalWorkspaceSmoke entry point. Windows build, smoke and clipboard
acceptance remain NotRun until their steps are observed. Histogram fallback
and producer-owned signoff inputs remain open.
