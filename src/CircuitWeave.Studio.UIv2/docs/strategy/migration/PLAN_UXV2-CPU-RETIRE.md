# UXV2-CPU-RETIRE · HybridCPU Inspector и Retire Timeline UX08 — план переноса и закрытия UX-фазы

**Приоритет:** P0. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** HybridCPU trace producer/oracle и simulator upstream, UI read-only observations.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/Ux08Views.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux08Views.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Ux08Projection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux08Projection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchContent.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchContent.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/SimulationWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SimulationWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Waveforms/ObservedTimelineModel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Waveforms/ObservedTimelineModel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/HwirWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/HwirWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-CPU-RETIRE-T01.** Перенести CPU block browser и отдельный Retire Explorer из UX08, не смешивая с VCD signal catalog.
- [ ] **UXV2-CPU-RETIRE-T02.** Использовать только уже захваченные StudioWorkspaceSession.RetireTraces и validated candidate trace schema с provenance/revision.
- [ ] **UXV2-CPU-RETIRE-T03.** Добавить фильтрацию PC/instruction/sequence/observed SMT context/source, sort, incomplete records и bounded paged table.
- [ ] **UXV2-CPU-RETIRE-T04.** Показать per-source retire timeline с exact cycle/sequence только если время опубликовано; отсутствие cycle не считать нулём.
- [ ] **UXV2-CPU-RETIRE-T05.** Оставить 4 SMT×8 typed lane matrix как NoData/NotRun до producer probe schema, slotClass не приравнивать lane ID.
- [ ] **UXV2-CPU-RETIRE-T06.** Golden-vs-RTL alignment/first mismatch только по независимому typed mapping и scope, не выводить доказательство из candidate records.
- [ ] **UXV2-CPU-RETIRE-T07.** Создать строгую link-to-waveform action лишь при опубликованной clock/timebase/RTL digest relation, negative QA for wrong source/ID/revision.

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

[PROMPT_07-SIM-CPU.md](prompts/PROMPT_07-SIM-CPU.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_07-SIM-CPU.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.
