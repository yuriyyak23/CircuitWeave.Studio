# Промпт 06-RTL — SystemVerilog / Netlist / diagnostics

## Роль

Ты — **Principal SystemVerilog read-only code and netlist integration engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P1.
- Планы соответствующих фаз: [S05-RTL](../PLAN_S05-RTL.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** UIv2 уже имеет RTL editor, named modules, diagnostics и bounded Yosys JSON connectivity. Не копировать второй SystemVerilog parser.

## Код старой версии, который изучить для переноса

- [`Components/SystemVerilogCodeView.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/SystemVerilogCodeView.cs)
- [`Components/CodeWorkbench.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeWorkbench.cs)
- [`Components/ExternalTools/YosysNetlistPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/YosysNetlistPanel.cs)
- [`Components/ExternalTools/YosysConnectivityView.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/YosysConnectivityView.cs)
- [`Components/ExternalTools/VeribleLintPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/VeribleLintPanel.cs)
- [`Components/ExternalTools/SlangDefinitionPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/SlangDefinitionPanel.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/RtlWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/RtlWorkspacePage.cs)
- [`Rtl/RtlWorkspaceProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Rtl/RtlWorkspaceProjection.cs)
- [`Rtl/RtlNetlistConnectivityIndex.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Rtl/RtlNetlistConnectivityIndex.cs)
- [`Rtl/RtlDocumentIdentity.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Rtl/RtlDocumentIdentity.cs)
- [`Views/DiagnosticsWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/DiagnosticsWorkspacePage.cs)
- [`Pages/WorkspaceRouter.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/WorkspaceRouter.cs)
- [`Integrations/ExternalViewerContract.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs)

## Какие классы переносить / импортировать

Старые `SystemVerilogCodeView`, `YosysNetlistPanel`, `YosysConnectivityView`, `VeribleLintPanel`, `SlangDefinitionPanel` — internal UI references. Новый viewer: `RtlWorkspacePage`; external lint/format only via existing qualified tools host from отдельной фазы, no direct `Process.Start`.

## Задачи и полная обвязка

1. Связать per-artifact RTL tabs и diagnostics, exact source span, stage identity; reject stale/unbound candidate text.
2. Сохранить read-only netlist inspection/table fallback, не делать netlist simulation или RTL acceptance.
3. Показать Verible/Slang/Yosys capabilities/blocked reasons; отдельный approved handoff с bounded fixed commands только после UXV2-TOOLS gate.
4. Не принимать exit 0 как equivalence; exporter/parser/writer остаются upstream.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 2 проверки: bad RTL SHA -> disabled view, no exact mapping -> no jump.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
