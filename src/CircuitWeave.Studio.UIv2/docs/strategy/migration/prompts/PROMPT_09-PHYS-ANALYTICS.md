# Промпт 09-PHYS-ANALYTICS — Physical Reports + Engineering Analytics

## Роль

Ты — **Principal physical/PPA report UX and deterministic engineering analytics architect**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P1/P2.
- Планы соответствующих фаз: [S08-PHYSICAL](../PLAN_S08-PHYSICAL.md), [UXV2-ANALYTICS](../PLAN_UXV2-ANALYTICS.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** UIv2 умеет report inventory и conditional typed EXT13 metrics, но общего Analytics Workspace нет. В обычном loader нет полной independently admitted target/corner/unit signoff tuple.

## Код старой версии, который изучить для переноса

- [`Components/PhysicalDashboard.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/PhysicalDashboard.cs)
- [`Components/PhysicalDashboardModel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/PhysicalDashboardModel.cs)
- [`Components/EngineeringAnalyticsPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsPanel.cs)
- [`Components/EngineeringAnalyticsProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsProjection.cs)
- [`Components/ProducerRunReceiptProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ProducerRunReceiptProjection.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/PhysicalWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/PhysicalWorkspacePage.cs)
- [`Physical/PhysicalObservationProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Physical/PhysicalObservationProjection.cs)
- [`Physical/PhysicalWorkspaceProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Physical/PhysicalWorkspaceProjection.cs)
- [`Views/DiagnosticsWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/DiagnosticsWorkspacePage.cs)
- [`Pages/WorkspaceRouter.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/WorkspaceRouter.cs)

## Какие классы переносить / импортировать

Старые `EngineeringAnalyticsProjection`, `EngineeringAnalyticsReport`, `EngineeringAnalyticsPanel`, `PhysicalDashboardModel` — internal UI projection references. UIv2 `PhysicalWorkspacePage`/`PhysicalObservationProjection` уже есть; не писать semantic physical parser/solver.

## Задачи и полная обвязка

1. Analytics workspace: source/graph node counts, diagnostic distribution, VCD coverage и сравнение structural counts как UI-derived; provenance drilldown и table fallback.
2. Physical: area/STA/PPA только из exact typed target/corner/constraints/library/units digest-bound report; show candidates not signoff otherwise.
3. Версионированный producer physical contract — отдельный owner, не компенсировать guessed time units/PDK.
4. Связать stage content с read-only Comparison Workspace только при independent dual-session gates; не подставлять semantic equality.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 2 проверки: absent physical units => no metric, mismatched scope => no PPA delta.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
