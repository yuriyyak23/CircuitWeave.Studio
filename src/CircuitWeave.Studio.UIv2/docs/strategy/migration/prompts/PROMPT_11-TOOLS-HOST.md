# Промпт 11-TOOLS-HOST — Tool Center, local profile path, approved external viewer handoff

## Роль

Ты — **Principal EDA tool-profile/runtime identity and approved-host UX engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P1.
- Планы соответствующих фаз: [UXV2-TOOLS](../PLAN_UXV2-TOOLS.md), [UXV2-SETTINGS-SETUP](../PLAN_UXV2-SETTINGS-SETUP.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** В UIv2 Tool Center — каталог названий, не inspector. Старый `ToolCenterHostSession` — `internal`, прямой cross-assembly import не работает; новый UIv2 `.csproj` не ссылается на `ToolProviders` и **это нужно проверить/разрешить отдельной адаптацией**. UIv2 Setup Wizard только задаёт путь и passive inspection; не выдаёт approval.

## Код старой версии, который изучить для переноса

- [`Program.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Program.cs)
- [`Components/ExternalTools/ToolCenterPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterPanel.cs)
- [`Components/ExternalTools/ToolCenterProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterProjection.cs)
- [`Components/ExternalTools/ToolCenterHostSession.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterHostSession.cs)
- [`Components/ExternalTools/InstallationReportPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/InstallationReportPanel.cs)
- [`Components/ExternalTools/ExternalToolCapabilitiesPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ExternalToolCapabilitiesPanel.cs)
- [`Components/ExternalTools/WaveformViewerPreviewPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveformViewerPreviewPanel.cs)
- [`Components/ExternalTools/VeribleLintPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/VeribleLintPanel.cs)
- [`Components/ExternalTools/YosysNetlistPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/YosysNetlistPanel.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Views/ToolCenterWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/ToolCenterWorkspacePage.cs)
- [`Integrations/ToolRouteCatalog.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ToolRouteCatalog.cs)
- [`Integrations/ExternalViewerContract.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs)
- [`Tooling/ToolReadiness.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Tooling/ToolReadiness.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)
- [`Shell/MainMenuBar.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/MainMenuBar.cs)
- [`CircuitWeave.Studio.UIv2.csproj`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj)

## Какие классы переносить / импортировать

Существующие **public ToolProviders**: `ExternalToolStartupSettingsLoader.LoadForInspectionAsync` для passive state, `ExternalToolProfileReader.ReadAsync`, `ExternalToolStartupSettings`, `ExternalToolProfile`, `ExternalToolHostSession`, `ExternalToolSetupGuidance.BuildMessage`, `InstallationReportPathHint`, `ExternalToolSetupDiagnostics`; путь в `src/CircuitWeave.Studio.ToolProviders/External/**`. Старые `ToolCenterPanel`, `ToolCenterHostSession`, `ToolCenterProjection` internal — **образцы UX/security flow**, не прямые `using`. Сначала проверить экспортируемые APIs и добавить разрешённый `ProjectReference` на существующий ToolProviders вместо копирования security runtime. `ApprovedCapabilityPanelSession`/one-use approval живут в существующем host; не создавать аналог.

## Задачи и полная обвязка

1. Tool setup settings screen (общее владение с Settings Wizard): File picker profile path/local installation root → passively inspect schema, report, executable ID/version/SHA/runtime DLL pins → reason code; never write per-tool JSON or override fixed command limits. Показать пути и их роль (installed root ≠ download root ≠ profile file ≠ report).
2. Привязать startup/refresh: `Program` и `StudioRoot` → bounded `ExternalToolStartupSettingsLoader.LoadForInspectionAsync` → ToolCenter UI. Show `NotFound/Configured/Inspected/HostAvailable/Blocked/Stale` отдельно. При отсутствии checkout показать документацию, не запускать scripts.
3. Настройка/установка: script guidance `eng/external-tools/Install-ExternalTools.ps1` (первый вызов plan-only, `-Install` только явное действие оператора), `New-ExternalToolProfile.ps1 -OutputPath ...` (хеширование без EDA). Брать API из `docs/architecture/EXTERNAL_TOOL_SETUP.md`; сначала проверять профиль, всё остальное через approved host.
4. Для GTKWave Graphviz Verible lint formatter, Yosys, CIRCT и др. описать capability gates: inspected pin+runtime/approval/fixed argv+cancel; не включать unsafe HDL source execution. Разнести `Inspect` и `Approve/Run` UI, no startup execution.
5. Если интерфейс approval host недоступен из нового UI, показывать `Blocked / external host unavailable` и создавать отдельный security-owned adapter PR; **не копировать** `ToolCenterHostSession` и `ApprovedToolRegistry` внутрь UIv2.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 3 проверки: bad/missing executable hash -> Blocked; no-profile startup -> no process; Cancel approval leaves NotRun.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
