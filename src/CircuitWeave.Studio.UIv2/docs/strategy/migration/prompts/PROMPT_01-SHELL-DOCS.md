# Промпт 01-SHELL-DOCS — Shell, immutable artifact documents, split и layout

## Роль

Ты — **Principal WinUI 3/Reactor shell и document-state architect**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P0.
- Планы соответствующих фаз: [UXV2-BASE](../PLAN_UXV2-BASE.md), [UXV2-DOCS](../PLAN_UXV2-DOCS.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** Stage TabView/MRU/Command Palette и four-axis Project Overview уже есть. НЕ реализовывать второй shell/палитру или ещё одну identity для того же документа.

## Код старой версии, который изучить для переноса

- [`Components/WorkbenchDocuments.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchDocuments.cs)
- [`Components/WorkbenchArtifactDocumentPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchArtifactDocumentPanel.cs)
- [`Components/WorkbenchTabs.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchTabs.cs)
- [`Components/WorkbenchLayoutStore.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchLayoutStore.cs)
- [`Components/WorkbenchNavigationSurface.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigationSurface.cs)
- [`Shell/EngineeringShell.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/EngineeringShell.cs)
- [`Shell/ShellLayoutState.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/ShellLayoutState.cs)
- [`DesignSystem/StudioAppearanceStore.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioAppearanceStore.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)
- [`Navigation/DocumentWorkspace.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Navigation/DocumentWorkspace.cs)
- [`Shell/DocumentTabHost.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/DocumentTabHost.cs)
- [`Shell/WorkspaceLayout.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/WorkspaceLayout.cs)
- [`Shell/MainMenuBar.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/MainMenuBar.cs)
- [`Shell/ShellPalettePanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/ShellPalettePanel.cs)
- [`State/ArtifactDocumentIdentity.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/ArtifactDocumentIdentity.cs)
- [`State/UiLayoutState.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs)
- [`Pages/WorkspaceRouter.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/WorkspaceRouter.cs)

## Какие классы переносить / импортировать

`WorkbenchDocumentKey`, `WorkbenchDocuments`, `WorkbenchLayoutStore`, `ShellLayoutState` — **внутренние образцы для переноса модели**, а не import via using; UIv2: расширять `DocumentWorkspace`, `ArtifactDocumentIdentity`, `DocumentTabHost`, `WorkspaceRouter`, `UiLayoutState`. `StudioRoot` владеет accepted-session epoch и обратными вызовами.

## Задачи и полная обвязка

1. Открыть отдельные SHA-bound artifact tabs по точной пятёрке project/revision/artifactId/SHA/view kind, с валидированием наличия единственного admitted artifact и совместимого kind; stage-tab не подменять artifact-tab.
2. Pin/unpin, reorder, closed-tab MRU, tab-independent selection и split primary/secondary, не передавать selection вторичной панели в primary.
3. Подключить UI events → snapshot guard → DocumentWorkspace reducer → native TabView/WorkspaceRouter; на snapshot replacement закрыть stale artifact tabs.
4. UI-only layout preferences: bounds-safe restore с revalidation, keyboard focus restore и fallback при malformed/unwritable settings; доступ через View/Window menus.
5. Не изменять существующую SourceWorkspacePage внутреннюю систему C# document tabs: связать верхние artifact keys с внутренним состоянием, не дублировать редактор.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 3 проверки: wrong SHA/stale artifact не открывается; close split fallback; restore invalid layout безопасно сбрасывается.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
