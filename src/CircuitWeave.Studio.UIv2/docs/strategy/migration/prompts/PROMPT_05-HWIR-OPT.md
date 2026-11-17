# Промпт 05-HWIR-OPT — HWIR Graph и Optimization Pass Timeline

## Роль

Ты — **Principal deterministic hardware graph and pass-provenance WinUI engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P1.
- Планы соответствующих фаз: [S03-HWIR](../PLAN_S03-HWIR.md), [S04-OPTIMIZATION](../PLAN_S04-OPTIMIZATION.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** UIv2 уже имеет bounded graph/viewport/search/hierarchy и read-only MLIR diff. Новые задачи — exact cross-document state, большой viewport и producer-owned pass journal.

## Код старой версии, который изучить для переноса

- [`Components/HwirGraphCanvasPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/HwirGraphCanvasPanel.cs)
- [`Components/HwirGraphPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/HwirGraphPanel.cs)
- [`Components/HwirGraphProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/HwirGraphProjection.cs)
- [`Components/TraceabilityProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityProjection.cs)
- [`Components/CodeWorkbench.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeWorkbench.cs)
- [`Components/Ux13VirtualizedPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13VirtualizedPanel.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/HwirWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/HwirWorkspacePage.cs)
- [`Views/OptimizationWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/OptimizationWorkspacePage.cs)
- [`Graph/HwirGraphCapture.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Graph/HwirGraphCapture.cs)
- [`Graph/HwirDirectedLayout.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Graph/HwirDirectedLayout.cs)
- [`Graph/HwirViewportModel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Graph/HwirViewportModel.cs)
- [`Optimization/OptimizationWorkbenchProjector.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Optimization/OptimizationWorkbenchProjector.cs)
- [`Optimization/OptimizationPreviewProjector.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Optimization/OptimizationPreviewProjector.cs)
- [`Navigation/StageOverviewProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Navigation/StageOverviewProjection.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)

## Какие классы переносить / импортировать

В старом UI брать только алгоритмы/UX из `HwirGraphProjection`, `HwirGraphCanvasPanel`, `Ux13VirtualizedPanel` (internal). В UIv2 повторно использовать собственные HWIR/Optimization projection modules и shared accepted artifact identity, без второго SV/MLIR parser.

## Задачи и полная обвязка

1. HWIR: поддержать точные document keys и immutable selection, hierarchy/bounded edges, 10k-node coarse viewport с table fallback; экспорт графа как UI-visualization, не как proof.
2. Optimization: pass timeline только если настоящий producer journal содержит упорядоченные input/output digests/receipts; иначе NotAvailable, не синтезировать историю из имён MLIR.
3. Связь HWIR→RTL/source только по validated unique relation; существующий Graphviz approved external host — отдельная tool/security фаза.
4. Синхронизировать focus и stale cancellation между страницами в shell; прогресс тяжёлых проекций off Render.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 2 проверки: duplicate graph node -> Unmapped; missing pass digest -> no fabricated completed pass.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
