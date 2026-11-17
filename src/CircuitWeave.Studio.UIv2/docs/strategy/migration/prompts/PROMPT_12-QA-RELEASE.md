# Промпт 12-QA-RELEASE — Compacted CI, native deferred gates, performance and regression

## Роль

Ты — **Principal release-quality and Windows UX regression engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P1.
- Планы соответствующих фаз: [UXV2-QA](../PLAN_UXV2-QA.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** CI runner не представляет локально доступную .NET 11 среду, а historically job может падать без steps; tests source != tests PASS. Свести gate в лёгкий checklist, не добавлять большие native harness в каждый функциональный PR.

## Код старой версии, который изучить для переноса

- [`Components/Ux18QaLab.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux18QaLab.cs)
- [`Components/Ux13Projection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13Projection.cs)
- [`Components/Ux13ViewportProbe.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13ViewportProbe.cs)
- [`Components/Ux13VirtualizedPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13VirtualizedPanel.cs)
- [`Qa/Invoke-Ux18WindowsQa.ps1`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Invoke-Ux18WindowsQa.ps1)
- [`Qa/Get-Ux18CaptureMatrix.ps1`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Get-Ux18CaptureMatrix.ps1)
- [`Qa/Compare-Ux18Screenshots.ps1`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Compare-Ux18Screenshots.ps1)
- [`Qa/UX18_REGRESSION_CHECKLIST.md`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/UX18_REGRESSION_CHECKLIST.md)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Qa/ScenarioCatalog.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Qa/ScenarioCatalog.cs)
- [`Performance/ViewportBudget.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Performance/ViewportBudget.cs)
- [`Accessibility/KeyboardReference.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Accessibility/KeyboardReference.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)
- [`CircuitWeave.Studio.UIv2.csproj`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj)

## Какие классы переносить / импортировать

Старые `Ux18QaLab`, `Ux13ViewportProbe`, UX18 PowerShell scripts и fixtures — образец developer-only visual QA. UIv2 `ScenarioCatalog`, `ViewportBudget`, `KeyboardReference` — существующие точки; не переписывать production страницы под тесты.

## Задачи и полная обвязка

1. Для каждой функциональной фазы достаточно 1–3 targeted assertions при риске; зафиксировать результат CI и мини-ручной тестовый сценарий (1 happy + 1 negative).
2. Один общий deferred Windows native test plan: 1366×768/1440×900, DPI 100/125/150/200, keyboard/TabView, UIA/Narrator, High Contrast, zero ambient EDA processes. Не превращать план в требование установить .NET 11 в текущей среде.
3. При CI failure без steps/logs фиксировать infrastructure/unknown, повторить при доступности; не заявлять сборку PASS и не проводить бессмысленный цикл тестов без SDK.
4. Developer QA Lab с **явным TEST-ONLY** designation (при необходимости): bounded synthetic 0/100/10k rows без runtime EDA. Native screenshots — только на подходящем Windows-runner, вручную/отдельно.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** Одна smoke проверка против подмены `NotRun` на `Passed` в CI report; остальные проверки — deferred checklist.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
