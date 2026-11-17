# Промпт 08-VERIFY-TRACE — Verification, Evidence, Traceability Explorer и F12

## Роль

Ты — **Principal verification-evidence UX and source-map provenance architect**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P0/P1.
- Планы соответствующих фаз: [S07-VERIFICATION](../PLAN_S07-VERIFICATION.md), [UXV2-TRACE](../PLAN_UXV2-TRACE.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** UIv2 имеет Evidence Matrix и report reader, но не полный Traceability Explorer и native F12 strict gate. Существующий `ExactSourceTargets.Resolve` сам по себе не эквивалент старого полного digest validation.

## Код старой версии, который изучить для переноса

- [`Components/TraceabilityExplorer.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityExplorer.cs)
- [`Components/TraceabilityProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityProjection.cs)
- [`Components/TraceabilitySourceDocument.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilitySourceDocument.cs)
- [`Components/VerificationDashboard.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/VerificationDashboard.cs)
- [`Components/VerificationProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/VerificationProjection.cs)
- [`Accessibility/Ux14ExactDefinition.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14ExactDefinition.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/VerificationWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/VerificationWorkspacePage.cs)
- [`Evidence/EvidenceMatrixProjector.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Evidence/EvidenceMatrixProjector.cs)
- [`Evidence/EvidenceReportReader.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Evidence/EvidenceReportReader.cs)
- [`Evidence/EvidenceTableProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Evidence/EvidenceTableProjection.cs)
- [`Traceability/ExactSourceTarget.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Traceability/ExactSourceTarget.cs)
- [`Panels/ObjectInspectorPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)

## Какие классы переносить / импортировать

Старые `TraceabilityProjection`, `TraceabilityExplorer`, `Ux14ExactDefinition` — internal examples (не импортируем из old UI); `ExactSourceTargets` + текущий Evidence Reader — расширяем в UIv2. Cross-probe разрешён лишь при единственном admitted source-map с exact manifest/inspected SHA и unique row/location.

## Задачи и полная обвязка

1. Сделать unified Traceability Explorer: Source→HWIR→RTL candidate rows, explicit Exact/Unmapped/Ambiguous, source-map vs graph SHA, diff двух pinned mapping projections, bounded pages.
2. Подключить F12/definition команду через `WorkspaceShortcutIndex`/`StudioRoot` и только по строго проверенному `ExactSourceTarget`; unsupported routes -> disabled с причиной.
3. Verification: method/scope/toolchain/witness/assumptions/first mismatch показывать из independently admitted evidence, raw PASS не повышать trust.
4. Back/forward и selected object для trace/read-only reports ограничены accepted session/revision/digest; никакого source-name matching.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 3 проверки: duplicate mapping blocks F12, mismatched digest blocks F12, raw PASS remains Unqualified.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
