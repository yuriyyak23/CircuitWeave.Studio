# S06 · Waveforms, VCD/FST и trace visualization — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [06-SIMULATION.md](../06-SIMULATION.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Симулятор, формирование VCD и Golden oracle не создаются UI.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/SimulationWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SimulationWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Waveforms](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Waveforms) | Актуальный компонент / архитектурная точка интеграции |
| [Integrations/ExternalViewerContract.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **S06-SIMULATION-T01.** Сохранить уже реализованные индексированный VCD viewport, cursor tick, сигнал и search; не дублировать VCD reader.
- [ ] **S06-SIMULATION-T02.** Перенести старую иерархию сигналов, группировки, pin/unpin, ruler/unknown-state, быстрые переходы к переходам и fallback таблицы.
- [ ] **S06-SIMULATION-T03.** Показать различие manifest SHA-bound VCD, operator-selected local file и DEMO, не выдавая выбранный файл за producer capture.
- [ ] **S06-SIMULATION-T04.** Добавить bounded visible-range CSV/SVG export как UI-derived visualization после явного согласия, с source SHA и предупреждением.
- [x] **S06-SIMULATION-T05 · implemented, acceptance partial.** UIv2 provides a prepare-only GTKWave preview and a separate explicit open action bound to accepted session/revision, unique admitted VCD ID/SHA and inspected executable/runtime identity; cancellation and stale/profile/revision invalidation are wired. Surfer/FST remain gated. Native keyboard/focus/UIA/Narrator/High Contrast/DPI, installed-process cleanup and explicit action acceptance remain deferred in [technical debt](../../../../../docs/technical-debt/TODO.md#uiv2-td-05--gtkwave-handoff-in-uiv2-simulation).
- [ ] **S06-SIMULATION-T06.** Retire/Golden alignment оформить смежной зависимостью UXV2-CPU-RETIRE, не выводить тактовую связь из совпадения timestamps.
- [ ] **S06-SIMULATION-T07.** Проверить VCD huge/sparse/X/Z/timescale/wrong SHA, stale cancel и native 100k viewport/perf.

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

## SIM-02 / S06-T04 · Copy a static transition SVG

The current SHA-bound indexed row can be copied as static SVG markup. At most
128 observed transitions become event markers labelled with raw tick, event
order and bits. The markup includes the source SHA and Unqualified status.
SVG and CSV share the completeness and export bounds. Inferred levels, carry-in
and file writes are excluded. Smoke covers same-tick event order, partial rows
and an invalid source SHA. Native clipboard and Windows smoke are NotRun until
observed on the intended runner.

## SIM-03 / S06-T02 · Raw-tick A/B navigation

The VCD workspace can jump to either snapped marker and zoom the shared axis
between A and B. Marker and explicit selection zoom share interval validation.
Actions require the current accepted session and revision. Coincident, absent
and out-of-range endpoints cannot zoom. The ordinary zoom uses full-width
integer arithmetic for the unsigned VCD tick range. Two active smoke assertions
cover bounds and full-range zoom. Windows build and native focus remain NotRun
until execution is observed.

## SIM-04 / S06-T04 · Save bounded transitions

The selected complete indexed row can be saved as CSV or static SVG through
an explicit owner-bound Save Picker. The output is the same bounded UI-derived,
Unqualified projection used by clipboard, including signal name and source SHA.
Cancel and a changed session, revision, signal or viewport refuse the write.
This exports the earlier SHA-bound indexed observation; it does not rehash the
source after the picker. The UI requires a new local file and rejects paths
inside the publication and reparse-point directories. Directory checks are not
an atomic boundary against concurrent filesystem changes. Native picker, accessibility and concurrent filesystem mutation
acceptance remain NotRun; this is not an evidence or signoff export.
