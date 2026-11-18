# S06 · Waveforms, VCD/FST и trace visualization — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [06-SIMULATION.md](../06-SIMULATION.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Симулятор, формирование VCD и Golden oracle не создаются UI.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/WaveformTimelinePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelinePanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WaveformTimelineProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelineProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WaveformSignalHierarchy.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformSignalHierarchy.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WaveformTimelineProjectionChecks.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelineProjectionChecks.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/WaveformViewerPreviewPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveformViewerPreviewPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/GtkWavePanelCancellation.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/GtkWavePanelCancellation.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/WaveCruxCsvPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveCruxCsvPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/SimulationWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SimulationWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Waveforms](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Waveforms) | Актуальный компонент / архитектурная точка интеграции |
| [Integrations/ExternalViewerContract.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **S06-SIMULATION-T01.** Сохранить уже реализованные индексированный VCD viewport, cursor tick, сигнал и search; не дублировать VCD reader.
- [ ] **S06-SIMULATION-T02.** Перенести старую иерархию сигналов, группировки, pin/unpin, ruler/unknown-state, быстрые переходы к переходам и fallback таблицы.
- [ ] **S06-SIMULATION-T03.** Показать различие manifest SHA-bound VCD, operator-selected local file и DEMO, не выдавая выбранный файл за producer capture.
- [ ] **S06-SIMULATION-T04.** Добавить bounded visible-range CSV/SVG export как UI-derived visualization после явного согласия, с source SHA и предупреждением.
- [ ] **S06-SIMULATION-T05.** Вернуть безопасный GTKWave one-use viewer handoff через готовый профиль/runtime и cancellation; Surfer/FST оставить gated до проверки профиля и reader.
- [ ] **S06-SIMULATION-T06.** Retire/Golden alignment оформить смежной зависимостью UXV2-CPU-RETIRE, не выводить тактовую связь из совпадения timestamps.
- [ ] **S06-SIMULATION-T07.** Проверить VCD huge/sparse/X/Z/timescale/wrong SHA, stale cancel и native 100k viewport/perf.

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

## S06 / UX08 · bounded retire increment (Draft, 18.11.2026)

- **Implemented in proposed branch only:** `SimulationStagePage` routes the existing
  `SimulationWorkspacePage` without replacing its indexed VCD reader, and opens a separate
  `RetireWorkspacePage` subview over accepted in-memory candidate traces. Source kind,
  exact source-document ordinal, PC/instruction/sequence, context, incomplete and paged
  trace-local cycle inspection are available in the UI source.
- **Existing, unchanged:** VCD multirow/cursor/edge workers and SHA-bound
  `PinnedVcdIndex`; existing Smoke checks cancelled VCD viewport reads and stale SHA.
- **Blocked / owner = UXV2-TOOLS + existing approved host:** GTKWave/Surfer/FST
  one-use pinned handoff. `ExternalViewerPolicy.IsAuthorizedForLaunch` remains false;
  no profile/picker, EDA launcher, or new FST reader was added here.
- **Blocked / owner = producer contract:** independent retire↔VCD timebase/clock,
  artifact-ID trace association, first-mismatch authority. Same displayed cycle
  in two trace documents is never treated as clock equivalence.
- **Acceptance:** 3 new portable assertions plus existing VCD smoke;
  CI outcome must come from actual GitHub Actions jobs. Native UIA/Narrator,
  keyboard, High Contrast and DPI stay release acceptance NotRun until executed.

## SIM-01 / S06-T04 · Copy visible indexed transitions

The Simulation workspace now offers explicit clipboard CSV for the selected
indexed signal in the current visible window. Export requires a current
SHA-bound indexed row and a complete, nonempty page of at most 128 transitions.
It preserves raw ticks and same-tick order, labels the output UI-derived and
Unqualified, and includes the source SHA-256 and selected signal. The on-screen
notice identifies the data that will enter the clipboard. Carry-in values,
missing intervals and preview-only rows are not exported. File export and SVG
remain open. Windows build, smoke and clipboard/UIA acceptance are NotRun until
observed on the intended runner.

## SIM-01 / S06-T02 · Reveal exact pinned signal

Selecting a result in the signal browser pins it if needed and reveals the
page that contains its exact hierarchical name. Existing pins have a separate
unpin action. Removing a pin selects its nearest remaining neighbor or
clears selection when the viewport is empty. Reordering across page boundaries
follows the moved row. Actions recheck the accepted session and revision.
Two active waveform smoke assertions cover the ninth pin and removal at the
page boundary. Windows build, smoke, keyboard and UIA remain NotRun pending
runner evidence.
