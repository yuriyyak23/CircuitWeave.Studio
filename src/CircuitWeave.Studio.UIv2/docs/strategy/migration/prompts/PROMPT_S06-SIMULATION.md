# Исполнительный промпт — S06 · Waveforms, VCD/FST и trace visualization

## Роль

Ты — **Principal VCD time-series/waveform engineer and safe external viewer integration lead**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **S06-SIMULATION**, приоритет **P1**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S06-SIMULATION.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S06-SIMULATION.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/WaveformTimelinePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelinePanel.cs)
  - [Components/WaveformTimelineProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelineProjection.cs)
  - [Components/WaveformSignalHierarchy.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformSignalHierarchy.cs)
  - [Components/WaveformTimelineProjectionChecks.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelineProjectionChecks.cs)
  - [Components/ExternalTools/WaveformViewerPreviewPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveformViewerPreviewPanel.cs)
  - [Components/ExternalTools/GtkWavePanelCancellation.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/GtkWavePanelCancellation.cs)
  - [Components/ExternalTools/WaveCruxCsvPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveCruxCsvPanel.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Views/SimulationWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SimulationWorkspacePage.cs)
  - [Waveforms](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Waveforms)
  - [Integrations/ExternalViewerContract.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **S06-SIMULATION-T01.** Сохранить уже реализованные индексированный VCD viewport, cursor tick, сигнал и search; не дублировать VCD reader.
- [ ] **S06-SIMULATION-T02.** Перенести старую иерархию сигналов, группировки, pin/unpin, ruler/unknown-state, быстрые переходы к переходам и fallback таблицы.
- [ ] **S06-SIMULATION-T03.** Показать различие manifest SHA-bound VCD, operator-selected local file и DEMO, не выдавая выбранный файл за producer capture.
- [ ] **S06-SIMULATION-T04.** Добавить bounded visible-range CSV/SVG export как UI-derived visualization после явного согласия, с source SHA и предупреждением.
- [ ] **S06-SIMULATION-T05.** Вернуть безопасный GTKWave one-use viewer handoff через готовый профиль/runtime и cancellation; Surfer/FST оставить gated до проверки профиля и reader.
- [ ] **S06-SIMULATION-T06.** Retire/Golden alignment оформить смежной зависимостью UXV2-CPU-RETIRE, не выводить тактовую связь из совпадения timestamps.
- [ ] **S06-SIMULATION-T07.** Проверить VCD huge/sparse/X/Z/timescale/wrong SHA, stale cancel и native 100k viewport/perf.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Симулятор, формирование VCD и Golden oracle не создаются UI**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
