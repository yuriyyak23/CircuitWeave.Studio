# UXV2-QA · Native Accessibility, Perf и Visual Regression UX18 — план переноса и закрытия UX-фазы

**Приоритет:** P0. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Synthetic QA не подтверждает правильность hardware или реальную performance до измерений.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/Ux18QaLab.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux18QaLab.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Ux13VirtualizedPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13VirtualizedPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Ux13ViewportProbe.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13ViewportProbe.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Qa/Invoke-Ux18WindowsQa.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Invoke-Ux18WindowsQa.ps1) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Qa/Get-Ux18CaptureMatrix.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Get-Ux18CaptureMatrix.ps1) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Qa/Compare-Ux18Screenshots.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Compare-Ux18Screenshots.ps1) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Qa/Test-Ux18FixtureContract.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Test-Ux18FixtureContract.ps1) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Qa/README.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/README.md) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [DesignSystem/StudioVisuals.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioVisuals.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Qa/ScenarioCatalog.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Qa/ScenarioCatalog.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Accessibility/AccessibleLabels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Accessibility/AccessibleLabels.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Performance/ViewportBudget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Performance/ViewportBudget.cs) | Актуальный компонент / архитектурная точка интеграции |
| [DesignSystem/UiTokens.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/DesignSystem/UiTokens.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-QA-T01.** Перенести UX18 developer-only synthetic QA Lab, а не фиктивный hardware benchmark; добавить view-local fixture matrix.
- [ ] **UXV2-QA-T02.** Адаптировать сценарии screenshots, screenshot baseline compare, DPI/HighContrast/theme/font/density и Narrator/UIA для UIv2.
- [ ] **UXV2-QA-T03.** Покрыть NoProject→real producer accepted→stale/wrongSHA/cancel→tabs/split→all eight stages и optional tool inventory.
- [ ] **UXV2-QA-T04.** Измерять FPS/latency/p95 memory/viewport recycling на 10/100/884/10k nodes, 20k VCD signals и тысячи source rows.
- [ ] **UXV2-QA-T05.** Проверять native focus restoration, keyboard collisions, UIAutomation names, contrast, tooltip, screen-reader and 1366×768/1440×900.
- [ ] **UXV2-QA-T06.** Зафиксировать отсутствие новых EDA child processes на render/navigation; approval harness отдельно.
- [ ] **UXV2-QA-T07.** Публиковать артефакты CI and results как PASS/FAIL/NotRun, не утверждать успешный smoke по наличию C# fixtures.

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

[PROMPT_12-QA-RELEASE.md](prompts/PROMPT_12-QA-RELEASE.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_12-QA-RELEASE.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.

## P1 small increment: CI evidence truthfulness (proposed Draft PR, 18.11.2026)

**Implemented in proposed branch, not yet merged:** `Qa/CiEvidenceGate` (test-only CI observation classifier), one targeted assertion in existing UIv2 Smoke; [implementation/QA ledger](../../implementation/UXV2_QA_CI_EVIDENCE_GATE.md). No new UI route or automation harness; no changes to immutable-session admission.

**T07 — Partial:** normalized PASS / FAIL / NotRun / InfrastructureUnknown for observed build+smoke steps. Actual evidence must still be fetched from GitHub; source-only tests and job conclusion without steps cannot be reported as PASS. Historical runs `44199854545` / `44196216267`: GitHub failure, job step arrays empty, logs 404 → Infrastructure/Unknown. New branch CI NotRun until jobs execute.

**T01/T04 — Deferred:** old DEBUG-only `Ux18QaLab` and `Ux13ViewportProbe` remain design references, not ported runtime features. A future optional UIv2 developer lab may use bounded *TEST-ONLY* 0/100/10k fixture rows, never live EDA or asserted hardware/performance evidence. **T02/T03/T05/T06 — Deferred:** one shared Windows native release gate with 1366×768 / 1440×900, DPI 100/125/150/200, keyboard/TabView, UIA/Narrator, real High Contrast, negative project SHA/stale/cancel, and zero ambient EDA processes. Real screenshot baseline approval/p95 requires the actual Windows host.

**Mini manual QA:** happy = explicitly open a real admitted publication and navigate Overview/stage without EDA; negative = cancel picker or wrong-SHA publication cannot change accepted snapshot. Both **NotRun** for this proposal. Release native QA is separate from PR creation.

## QA-01 · Smoke project source dependencies

The existing UIv2 smoke project compiles its checks through the SDK default
source glob. Its curated links missed required pure UIv2 bindings, artifact
layout and RTL projection source files. Link those dependencies explicitly
and reference the existing Schematic project used by RTL netlist checks.
The test entry point and runtime projects are untouched. This edit is based
on source dependency review. Windows restore, build, smoke and native
acceptance remain NotRun pending runner evidence.
