# Промпт 03-SOURCES-IMPORT — C# Sources и отдельный Template Import Wizard

## Роль

Ты — **Principal .NET/Roslyn source presentation and explicit authoring-wizard UX engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P1/P2.
- Планы соответствующих фаз: [S01-SOURCES](../PLAN_S01-SOURCES.md), [UXV2-IMPORT](../PLAN_UXV2-IMPORT.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** S01 имеет read-only capture editor, символы, текстовый поиск и внутренние вкладки C#; НЕ копировать редактор целиком. Import Wizard из старой версии пишет **новые шаблоны**, а не публикует проверенный HWIR.

## Код старой версии, который изучить для переноса

- [`Components/CodeWorkbench.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeWorkbench.cs)
- [`Components/CodeDocumentView.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeDocumentView.cs)
- [`Components/CodeViewerModel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeViewerModel.cs)
- [`Components/WorkbenchSidePanels.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs)
- [`Components/ImportWizard/ImportModels.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/ImportModels.cs)
- [`Components/ImportWizard/ImportWizardWorkflow.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/ImportWizardWorkflow.cs)
- [`Components/ImportWizard/ImportWizardWindow.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/ImportWizardWindow.cs)
- [`Components/ImportWizard/TemplatePreviewPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/TemplatePreviewPanel.cs)
- [`StudioFilePicker.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/StudioFilePicker.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/SourceWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs)
- [`Source/SourceEditorUiState.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceEditorUiState.cs)
- [`Source/SourceWorkspaceIndex.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceWorkspaceIndex.cs)
- [`Source/SourceOpenDocument.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceOpenDocument.cs)
- [`Source/SourceDocumentModel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceDocumentModel.cs)
- [`Source/SourceSnapshotComparison.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Source/SourceSnapshotComparison.cs)
- [`Services/ProjectPicker.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)

## Какие классы переносить / импортировать

Старые `SourceAnalyzer`, `SourceFile`, `SourceType`, `ImportWizardWorkflow`, `ImportPlannedArtifact`, `ImportArtifactWriter`, `WizardSourceStep/TypesStep/ReadinessStep/TemplateStep/ResultStep`, `ImportWizardWindow` — **internal; переносить только строго необходимую логику в UIv2 в отдельное namespace/папку**, не `using` старой сборки. UIv2 уже имеет `SourceWorkspacePage`, `SourceEditorUiState` и безопасный проектный picker, но для мастера C# template нужен **отдельный** file/folder picker.

## Задачи и полная обвязка

1. S01: довести member/span diagnostics, source-only facts и bounded compare; Roslyn admission/semantic authority остаётся producer. Не читать live file под видом captured source.
2. Import C# Template wizard запускать только по explicit menu/Welcome action, отдельная модальная/страничная форма: выбор `.cs` → bounded Roslyn syntax scan → type/warnings → manual readiness → template preview → destination → explicit create → result. Никакого C#→RTL или HWIR.
3. До записи re-read и text SHA check для выбранных источников; require new-file-only destination без reparse/link, collision-safe names, no overwrites, Cancel no writes; показывать список точных output paths.
4. Подключить `StudioRoot`/menu/Welcome, операцию отмены и отдельный state; не менять immutable accepted publication, а новые template files не принимать автоматически как evidence. Уточнить Windows picker ownership; не использовать static `OwnerWindow` как shortcut cross-window.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 2 проверки: изменился C# source после анализа => Blocked; cancel/имя занято => immutable публикация не изменяется.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
