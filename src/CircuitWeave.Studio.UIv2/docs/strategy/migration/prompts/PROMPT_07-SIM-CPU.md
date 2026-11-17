# Промпт 07-SIM-CPU — Simulation VCD/FST, HybridCPU retire and context inspector

## Роль

Ты — **Principal simulation time-series and HybridCPU retire observation engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P0/P1.
- Планы соответствующих фаз: [S06-SIMULATION](../PLAN_S06-SIMULATION.md), [UXV2-CPU-RETIRE](../PLAN_UXV2-CPU-RETIRE.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** UIv2 VCD сигнал/viewport/probe сильно развит; отсутствуют полноценные HybridCPU Retire Explorer и CPU Inspector. Не называть slotClass lane identity и не выдумывать 4×8 SMT probes.

## Код старой версии, который изучить для переноса

- [`Components/WaveformTimelinePanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelinePanel.cs)
- [`Components/WaveformTimelineProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformTimelineProjection.cs)
- [`Components/WaveformSignalHierarchy.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WaveformSignalHierarchy.cs)
- [`Components/Ux08Views.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux08Views.cs)
- [`Components/Ux08Projection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux08Projection.cs)
- [`Components/ExternalTools/WaveformViewerPreviewPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveformViewerPreviewPanel.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/SimulationWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SimulationWorkspacePage.cs)
- [`Waveforms/ObservedTimelineModel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Waveforms/ObservedTimelineModel.cs)
- [`Waveforms/WaveformIndexedViewport.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Waveforms/WaveformIndexedViewport.cs)
- [`Waveforms/WaveformSignalSearch.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Waveforms/WaveformSignalSearch.cs)
- [`Pages/WorkspaceRouter.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/WorkspaceRouter.cs)
- [`Integrations/ExternalViewerContract.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs)

## Какие классы переносить / импортировать

Ориентиры старого UX08: `Ux08Projection`, `Ux08RetireExplorer`, `Ux08ProcessorOverview` (internal; выделить bounded projection из immutable `session.RetireTraces`). UIv2 `SimulationWorkspacePage` и `ObservedTimelineModel` не заменять старым VCD renderer.

## Задачи и полная обвязка

1. Добавить Retire Explorer как вкладку/subview: source kind golden|rtl, PC/instruction/sequence/context filters, timeline с честной неуказанной cycle/clock, selected event details.
2. Добавить CPU Inspector по реально опубликованным HWIR blocks/probes; отсутствующие SMT/lane публиковать NotAvailable. Не приравнивать context id и typed lane.
3. Golden/RTL compare — две независимые наблюдаемые последовательности, сначала candidate only; timebase/clock/retire ↔ VCD joins только при exact published relation.
4. Для FST и GTKWave/Surfer — explicit pinned viewer handoff из existing bridge через отдельный UXV2-TOOLS gate, без неявного процесса.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 3 проверки: missing cycle not zero; unequal clocks not aligned; cancelled/stale VCD reader cannot overwrite snapshot.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
