# Промпт 04-BINDINGS-IP — Bindings/IP/CSR read-only matrix

## Роль

Ты — **Principal hardware binding/IP qualification contract and WinUI read-only inspector engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P1.
- Планы соответствующих фаз: [S02-BINDINGS](../PLAN_S02-BINDINGS.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** UIv2 уже имеет bindings matrix/triage/lock comparison. Остальное — отдельные passive CSR/IP imports и условия producer evidence; не создавать resolver.

## Код старой версии, который изучить для переноса

- [`Components/ExternalTools/IpBindingExamplePanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/IpBindingExamplePanel.cs)
- [`Components/ExternalTools/CsrAccessReceiptPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/CsrAccessReceiptPanel.cs)
- [`Components/ExternalTools/SystemRdlSourcePanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/SystemRdlSourcePanel.cs)
- [`Components/ExternalTools/PeakRdlDumpPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/PeakRdlDumpPanel.cs)
- [`Components/ExternalTools/FuseSocCorePanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/FuseSocCorePanel.cs)
- [`Components/WorkbenchSidePanels.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/BindingsWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/BindingsWorkspacePage.cs)
- [`Views/BindingsLockComparePanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/BindingsLockComparePanel.cs)
- [`Bindings/BindingMatrixProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Bindings/BindingMatrixProjection.cs)
- [`Bindings/BindingLockComparisonProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Bindings/BindingLockComparisonProjection.cs)
- [`Bindings/AcceptedBindingsReader.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Bindings/AcceptedBindingsReader.cs)
- [`Panels/ObjectInspectorPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)

## Какие классы переносить / импортировать

Старые `IpBindingExamplePanel`, `CsrAccessReceiptPanel`, `SystemRdlSourcePanel`, `PeakRdlDumpPanel`, `FuseSocCorePanel` — внутренние UI-only образцы. UIv2: `BindingsWorkspacePage`, `BindingsLockComparePanel`, `BindingMatrixSnapshot`, `ObjectInspectorPanel`; проверить namespace и API через файл, не импортировать old WinUI.

## Задачи и полная обвязка

1. Привязать панель контрактов и lock diff к точным independently admitted SHA/size; разделить accepted/resolved/qualified и missing/ambiguous.
2. Перенести read-only source/report card для SystemRDL, FuseSoC и CSR receipts только из уже захваченных артефактов/публичных reader; без исполнения генераторов/линтера.
3. Подключить selection ↔ Inspector ↔ document navigation на typed ID; смена manifest очищает старые вложенные выборы.
4. Схема v0.3/lock и независимая IP qualification остаются у owner; показывать NotAvailable вместо guessed semantic compatibility.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 2 проверки: wrong manifest/lock pair -> Blocked, и смена accepted selection очищает inspector.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
