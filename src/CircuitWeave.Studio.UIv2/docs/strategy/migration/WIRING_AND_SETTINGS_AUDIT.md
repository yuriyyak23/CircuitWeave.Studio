# Проверенная обвязка UIv2 ↔ старый WinUI: классы, настройки, wizard, внешние программы

**Назначение:** это карта **реальных** точек импорта/переноса на срезе master 18.11.2026. Перед кодированием проверить новейший master. `internal` старого WinUI нельзя использовать cross-project просто с `using`.

| Сценарий | Старый рабочий референс (внутренние классы, не импортировать напрямую) | UIv2/публичный общий контракт — куда подключать | Граница |
|---|---|---|---|
| Shell/документы | `WorkbenchDocuments`, `WorkbenchDocumentKey`, `WorkbenchLayoutStore`, `EngineeringShell`, `ShellLayoutState` | `StudioRoot`, `DocumentWorkspace`, `DocumentTabHost`, `WorkspaceLayout`, `ArtifactDocumentIdentity`, `UiLayoutState` | Фокус, split и вкладки только UI-only. Snapshot SHA обязателен |
| UI theme/English/Русский | `StudioAppearanceStore`, `StudioAppearance`, `StudioThemeChoice`, `StudioDensity`, `Ux14ShellText` | `UiStrings`/`UiLanguage`, `VisualDensity`/`AppearancePreferences`, новый bounded UI-only preference store | Язык не изменяет raw C#/SV/JSON/tool output. Нет готовой персистентной language setting |
| Welcome/Recent/Watcher | `OnboardingPanel`, `OnboardingAssessment`, `OnboardingRecentStore`, `OnboardingHintsStore`, старый `StudioWorkbench` watcher | `ProjectOverviewPage`, `StudioRoot`, `ReadOnlyProjectGateway`; общий `StudioProjectWatcher` только после race audit | Recent — untrusted hint, каждый Open всегда проходит loader |
| C# authoring wizard | `ImportWizardWindow`, `WizardSourceStep/TypesStep/ReadinessStep/TemplateStep/ResultStep`, `SourceAnalyzer`, `ImportWizardWorkflow`, `ImportArtifactWriter`, `StudioFilePicker` | **новая отдельная** команда Import C# Template/preview в UIv2 (не stage Source editor); `StudioRoot` / native picker | Это explicit NEW FILES workflow, не read-only publication, не C#→RTL |
| Tool setup/profile | `ToolCenterPanel`, `ToolCenterProjection`, `ToolCenterHostSession`, `InstallationReportPanel`; старый `Program` | UIv2 `ToolCenterWorkspacePage`, `ToolRouteCatalog`; **public** `ExternalToolStartupSettingsLoader.LoadForInspectionAsync`, `ExternalToolProfileReader.ReadAsync`, `ExternalToolSetupGuidance`, `ExternalToolStartupSettings`, `InstallationReportPathHint` | Не копировать host/runner/registry; profile path != approval |
| Exact F12 | `Ux14ExactDefinition`, `TraceabilityProjection`, `TraceabilityExplorer` | UIv2 `ExactSourceTargets`, `WorkspaceShortcutIndex`, `StudioRoot`, `ObjectInspectorPanel` | Require admitted SourceMap SHA, one row and source line; else disabled |
| CPU/retire | `Ux08Projection`, `Ux08RetireExplorer`, `Ux08ProcessorOverview` | UIv2 `SimulationWorkspacePage`, accepted `StudioWorkspaceSession.RetireTraces` | Не придумывать 4×8 lane/context mapping |
| Две публикации | `ComparisonPanel`, `ComparisonProjection`, `ComparisonPair` | UIv2 `ComparisonScope`, `StudioRoot`, отдельный `ReadOnlyProjectGateway` load gate | Independently validated captures, no name-only joins |

> **Post-merge update 18.11.2026:** `master e6749d7f…` содержит `Settings/UiPreferenceStore`, `Settings/SettingsSetupPage`, `Settings/PassiveSetupInspection`, Tool Center `Tooling/PassiveToolProfile` и общий `ToolProviders` reference (PR #44/#48). Ниже сохранена карта старого аудита: фразы «нет settings», «нет ToolProviders reference» — исторический baseline, не актуальный вывод. [Текущие остаточные задачи и доверие](OPEN_ITERATION_REGISTER_2026-11-18.md). **`eng/external-tools/Install-ExternalTools.ps1` отсутствует на этом HEAD**, хотя историческая ссылка ниже встречается; не предлагать UI запуск несуществующего installer. Прямого approved-host adapter/approval по-прежнему нет.

## Нормативная настройка путей и установки внешних программ

**Источники:** [External Tool Setup](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/architecture/EXTERNAL_TOOL_SETUP.md), [tool profile example](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/config/external-tools.example.json), [script generator](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/eng/external-tools/New-ExternalToolProfile.ps1), [installer](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/eng/external-tools/Install-ExternalTools.ps1), [startup loader](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.ToolProviders/External/ExternalToolStartupSettings.cs), [profile reader](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.ToolProviders/External/ExternalToolProfileReader.cs).

- **Профиль:** `%LOCALAPPDATA%/CircuitWeaveStudio/external-tools.local.json` — стандартная local path; альтернативный выбранный `config/external-tools.local.json` / `--external-tools-profile` только через уже существующий checked contract. `config/external-tools.example.json` — шаблон, не готовый local pin.
- **Исполняемые пути:** профиль содержит pin entry `id`, `version`, `executable`, `sha256`. Для провайдеров с DLL/runtime необходимы typed runtime maps (GTKWave/Yosys/CIRCT/firtool/Graphviz/vvp/Icarus/Verilator...). Простое поле executable path не подтверждает runtime readiness.
- **Installation report:** `installation-report.json` — reported declaration, не authority и не approval. Download report/staging — ещё слабее. Диалог показывает разные статусы (Downloaded / Declared / Configured / Inspected / HostAvailable / Blocked), не превращая их в Ready.
- **Мастер:** Welcome → appearance/language → project/Recent → selected tool profile + optional installation root/report → passive validate → copied setup commands/summary → Finish; `Cancel` не пишет в публикацию. Опциональный пользовательский выход во внешний процесс установки **не** реализовывать в UIv2: только показать команду/инструкцию, без `Process.Start`/PowerShell.
- **Installer:** сначала `Install-ExternalTools.ps1 -Profile core` **plan only**; `-Install` в *отдельном явном пользовательском действии вне UIv2*, затем `New-ExternalToolProfile.ps1 -OutputPath <profile>` (хеширование, без EDA). UIv2 не должен создавать host/registry или устанавливать программы.
- **Доступность:** если выбранный путь отсутствует, право отказано, schema/profile stale или приложение запущено вне checkout, отображать причину, не падать и не запускать scripts. Native file picker, owner window и cancel обязательны для реализации.

## Какие `using` и ProjectReference действительно допустимы

```csharp
// Уже существующие публичные сборки из UIv2 project references:
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

// Только ПОСЛЕ отдельной проверки/подключения существующего ToolProviders.csproj:
using CircuitWeave.Studio.ToolProviders.External;
// ExternalToolStartupSettingsLoader.LoadForInspectionAsync(...)
// ExternalToolProfileReader.ReadAsync(...)

// Недопустимо: using CircuitWeave.Studio.WinUI.Components.ExternalTools;
// Старые ToolCenterHostSession/ToolCenterPanel internal в другом UI assembly.
```

- Проект UIv2 использует .NET 11, WindowsAppSDK и Reactor; у него уже есть ProjectReference на `Contracts`, `Integration`, `EvidenceExplorer`, `BindingsExplorer`, `Traces`, `Schematic`, `Presentation`; **нет исходного автоматического доступа к internal `CircuitWeave.Studio.WinUI.Components.*`**.
- Tool Providers из `src/CircuitWeave.Studio.ToolProviders/External` — общий публичный контракт (точные методы сверять). Перед добавлением `ProjectReference` на ToolProviders проверить существующие зависимости, platform/WinUI/security boundaries и не создать cycle. Если approval wrapper закрыт `internal`, оставить inspector-only и создать отдельную задачу на безопасный adapter.
- SystemVerilog/VCD/Roslyn parsing/producer evidence не копировать из UI или sidecar. Держать typed `NoProject/NoArtifact/NotRun/Unqualified/Blocked/Stale`.

## Упрощённая проверка

Для каждого инкремента 1–3 целевых tests/assertions либо короткий manual checklist, запускаемый CI **когда доступен**. Не устанавливать локально .NET 11 ради работы с промптом, не объявлять `PASS` без фактических CI шагов. Отдельный Windows UIA/Narrator/High Contrast/DPI release gate остаётся открытым, но не блокирует оформление Draft PR.
