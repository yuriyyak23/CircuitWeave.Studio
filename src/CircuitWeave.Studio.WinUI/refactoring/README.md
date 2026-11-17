# CircuitWeave.Studio — пофазный UI/UX рефакторинг (WinUI 3 + Microsoft.UI.Reactor)

> **Статус:** документационный roadmap, **не реализованный код**. Исходный audit baseline: `75ba2038bfd0024244429c43110f83c466304462`; обновлённый `master` после слияния PR #1: `03ca4721cde668081edbd2f348c35d8a046428a6` (15.11.2026). **350 пронумерованных задач в 20 фазах**, все фазовые checkboxes открыты. Расширение UX15–UX19 и уточнения оформлены отдельным документационным PR.

## Главная цель

Сделать CircuitWeave.Studio **единым read-only инженерным слоем прослеживаемости и анализа между разнородными компиляторами, EDA-инструментами и физическими результатами**. Пользовательский путь: **выбрать объект → увидеть контекст → точные связи → подтверждённые артефакты → безопасное действие**.

Приложение не должно становиться вторым C#→RTL компилятором, waveform engine, SystemVerilog parser, физическим place-and-route, formal authority или исполнителем произвольных команд.

## Чёткая граница изменений

- Допустимые будущие исходные изменения: **только** `src/CircuitWeave.Studio.WinUI/**`. Документационные PR изменяют **только** `src/CircuitWeave.Studio.WinUI/refactoring/*.md`.
- WinUI 3 + `Microsoft.UI.Reactor` **обязательны**; не переходить на WPF, Avalonia, Blazor, Electron или React-web и не менять их на другой UI framework.
- Никаких изменений в других `src/CircuitWeave.Studio.*`, `CircuitWeave`, `HybridCPU`, schema/producer, external tool packages, toolchain pins, security policy и сторонних репозиториях.
- Существующие `StudioWorkspaceSession`, `StudioGraphSnapshot`, `WorkbenchNavigation`, `WorkbenchLoadGate`, ToolProviders и exact mappings используются **только через текущие публичные API**.
- `StructuralOnly`, `Unqualified`, `NotRun`, `Blocked`, `Stale`, `Truncated` не являются `Verified`. UI не подменяет hardware evidence.
- Никаких I/O, Roslyn compilation, external launch, parsing huge VCD, ToolBridge или computer-intensive passes внутри Reactor `Render()`.
- Действующие блокировки Yosys/Slang source execution и физического GUI handoff нельзя обходить ради UX.
- Если для пункта нужны отсутствующие данные/контракты другой подсистемы, реализовать **честную заглушку/disabled affordance** в WinUI и задокументировать невозможность полного сценария без изменения другого проекта; не расширять scope втихую.

## Каталог независимых фаз

Каждый фазовый Markdown — отдельный scope и самостоятельный пул задач с implementation steps, Definition of Done, fail-closed проверками и rollback. Рекомендуемый приоритет не превращает их в обязательную линейную зависимость: работа над любой фазой возможна отдельно с сохранением существующих контролов как fallback.

| Фаза | Задачи | Область | Приоритет | ID покрытия |
|---|---:|---|:---:|---|
| [UX00](UX00-design-system.md) | 18 | Design System, trust states, Fluent styling | P0 | UX-019–UX-036 |
| [UX01](UX01-engineering-shell.md) | 5 | Adaptive Engineering Shell, workspace layout | P0 | UX-001, UX-011, UX-014, UX-016, UX-018 |
| [UX02](UX02-navigation-tabs.md) | 13 | Navigation, TabView, breadcrumbs, history | P0 | UX-002–UX-010, UX-012, UX-013, UX-015, UX-017 |
| [UX03](UX03-explorer-inspector.md) | 30 | Virtualized Explorer and Context Inspector | P0 | UX-037–UX-066 |
| [UX04](UX04-hwir-graph.md) | 20 | HWIR Graph, Hierarchy, Table | P0 | UX-067–UX-086 |
| [UX05](UX05-source-rtl-viewer.md) | 19 | Read-only source, SystemVerilog and MLIR | P1 | UX-102–UX-120 |
| [UX06](UX06-traceability.md) | 15 | Source/HWIR/RTL exact cross-probe | P0 | UX-087–UX-101 |
| [UX07](UX07-waveform.md) | 22 | Waveform timeline and signal navigation | P0 | UX-121–UX-142 |
| [UX08](UX08-cpu-retire.md) | 14 | CPU, SMT/lane and retire events | P1 | UX-143–UX-156 |
| [UX09](UX09-evidence-diagnostics.md) | 15 | Evidence Explorer and Problems table | P1 | UX-157–UX-171 |
| [UX10](UX10-physical-views.md) | 17 | Physical, timing and PPA reports | P1 | UX-172–UX-188 |
| [UX11](UX11-tool-center.md) | 19 | External Tool Management Center | P1 | UX-189–UX-207 |
| [UX12](UX12-import-wizard.md) | 15 | Source import and template wizard | P1 | UX-208–UX-222 |
| [UX13](UX13-performance.md) | 20 | Virtualization and rendering budgets | P0 | UX-223–UX-242 |
| [UX14](UX14-accessibility.md) | 20 | Keyboard, DPI, localization, accessibility | P0 | UX-243–UX-262 |
| [UX15](UX15-comparative-investigation.md) | 19 | Сопоставление независимых публикаций, структур и артефактов | P1 | UX-263–UX-281 |
| [UX16](UX16-onboarding-task-flows.md) | 15 | Первый запуск и guided engineering tasks | P1 | UX-282–UX-296 |
| [UX17](UX17-engineering-analytics.md) | 18 | Аналитические dashboard/charts из подтверждённых метрик | P1 | UX-297–UX-314 |
| [UX18](UX18-visual-qa-lab.md) | 19 | UI QA lab, screenshot regression, DPI/accessibility/perf | P0 | UX-315–UX-333 |
| [UX19](UX19-review-workspace.md) | 17 | Local review, bookmarks, annotations, safe report export | P2 | UX-334–UX-350 |
| **Итого** | **350** | **20 фаз (15 исходных + 5 дополнительных)** | | **UX-001…UX-350, ровно по одному разу** |

## Актуальные проблемы и контроль полноты

Прочитать [BASELINE_PROBLEMS.md](BASELINE_PROBLEMS.md) — матрицу всех выявленных UX/архитектурных проблем текущего Workbench, с точными файлами и фазами-владельцами.

Прочитать [ARCHITECTURE_GUARDS.md](ARCHITECTURE_GUARDS.md) — правила реализации и регрессии. Каждый PR на реализацию **обязан** сохранить эти инварианты.

Прочитать [AUDIT_2026-11-15.md](AUDIT_2026-11-15.md) — проверка полноты, технические уточнения, подтверждённые ограничения и официальный WinUI/Reactor evidence.

Прочитать [DEPENDENCY_GATES.md](DEPENDENCY_GATES.md) — soft/hard dependencies, out-of-scope blockers и достоверное значение «фазы независимы».

## Рекомендуемая последовательность

1. **Baseline + дизайн-система:** UX00, UX13 и UX14 — статусная семантика, виртуализация, accessibility gates; сначала принять метрики baseline.
2. **Главная оболочка:** UX01, UX02, UX03 — работоспособные activity/navigation, tabs, resizable panes, Explorer/Inspector.
3. **Основная ценность:** UX04, UX06, UX07 и UX15 — HWIR canvas, exact provenance/cross-probe, waveform timeline и сравнение двух независимо валидированных публикаций.
4. **Улучшение рабочих представлений:** UX05, UX08, UX09 — read-only code/MLIR, CPU/retire, formal/evidence.
5. **Расширение специализированных задач:** UX10, UX11, UX12 — физические наблюдения, управление EDA-инструментами, импорт.
6. **Профессиональные сценарии:** UX16, UX17, UX19 — onboarding, аналитика инженерных данных и локальные review sessions.
7. **Проверка качества:** UX18 совместно с UX13/UX14 для каждого пакета, на реальных, пустых, больших и повреждённых snapshots.

### Безопасная стратегия PR

- **Одна фаза = отдельный PR**, с небольшими вертикальными инкрементами при необходимости; не переписывать `StudioWorkbench.cs` целиком.
- В начале PR зафиксировать current-main baseline: исходные файлы, snapshot SHA, доступные sample artifacts, существующий smoke.
- Добавлять новые компоненты рядом с существующими, в один момент переключать UI-only routing и сохранять fallback до прохождения WinUI click-through.
- Не требовать изменений других проектов или расширения существующих security/byte/time budgets.
- В описании PR перечислить покрытые UX-ID, screenshot states, UI Automation/keyboard/DPI, large data metrics и точные тестовые команды.
- Завершённость: «реализовано», «подтверждено Windows UI», «автоматически протестировано», «блокировано внешним API» — разные поля отчётности, не один checkbox.

## Предложенная UI-структура (новые компоненты только WinUI)

```text
src/CircuitWeave.Studio.WinUI/
  DesignSystem/  StudioTheme, DesignTokens, StatusVisuals, Typography
  Shell/         EngineeringShell, ActivityBar, WorkspaceHeader,
                 ContextInspectorHost, BottomPanelHost, WorkspaceStatusBar
  Navigation/    NavigationTree, StudioDocumentTabs, Breadcrumbs,
                 CommandPalette, NavigationHistory
  Views/         Dashboard, Architecture, Hwir, Sources, Rtl,
                 Waveforms, Traceability, Verification, Physical,
                 Processor, ToolCenter
  Components/Common/ SectionHeader, EmptyState, SearchHeader,
                     VirtualizedDataView, PropertyGrid, DetailPanel
  refactoring/   README.md, BASELINE_PROBLEMS.md,
                 ARCHITECTURE_GUARDS.md, AUDIT_2026-11-15.md,
                 DEPENDENCY_GATES.md, UX00…UX19.md
```

Новые имена — **предлагаемая** структура, не существующие API. Проверять фактические Reactor factories в текущем `0.1.0-preview.18`; если control отсутствует, использовать локальную WinUI interop adapter без замены Reactors ownership. Не менять зависимости в других проектах.

## Типы информации → основная визуализация

| Тип | Представление |
|---|---|
| Project, artifacts | Overview + Explorer + status |
| Module/instance hierarchy | Virtualized TreeView |
| HWIR graph/netlist | Canvas/Connectivity/Hierarchy/Table, scoped subgraph |
| C#/SystemVerilog/MLIR | Read-only line-oriented code viewer |
| Source mapping/provenance | Exact relation table + context Inspector |
| VCD/retire data | Timeline + virtualized signal/event table |
| Formal/verification | Evidence dashboard + Problems/Raw report |
| Timing/PPA/physical | Bounded tables, real observations; external CAD handoff when approved |
| Tools | Capability center with explicit check/consent |
| IP/CSR | Register/property tables and safe navigation |

## Проверка полноты перед слиянием этого документационного PR

- [ ] В Git diff только файлы `src/CircuitWeave.Studio.WinUI/refactoring/*.md`.
- [ ] Существует 20 UX00–UX19 планов, а диапазон `UX-001…UX-350` представлен **ровно по одному разу** в фазовых checklist.
- [ ] Каждая фаза содержит конкретный scope, current-code anchors, задачи, приёмку, безопасность и откат.
- [ ] Все 27 проблем из [BASELINE_PROBLEMS.md](BASELINE_PROBLEMS.md) имеют владельцев.
- [ ] Все текущие `*.cs`, `*.csproj`, сэмплы, Contracts и внешние проекты остались без изменений.

## Область самостоятельности фаз

«Отдельный PR на фазу» означает **независимый review/change scope**, а не отсутствие runtime-зависимостей. Полный cross-probe/physical charts требуют уже опубликованные точные relations и метрики. Если upstream источник отсутствует, UI-фаза может быть частично реализована, но полная задача остаётся `Blocked (outside UI scope)`.

**WinUI-only Import Wizard** сохраняет отдельно разрешённый путь записи **новых пользовательских `.cwtemplate.json`/review exports**; это не разрешение редактировать опубликованные `studio.project.json`, HWIR, RTL, waveforms или evidence. Подробности — [ARCHITECTURE_GUARDS.md](ARCHITECTURE_GUARDS.md).

## Дополнение 15.11.2026 — Traceability & Intelligence audit

Проверено соответствие **UX01–UX19** формуле «точная межуровневая прослеживаемость + независимая доказательная модель + объяснимый анализ инженерных результатов». Все 19 фаз получили **дополнительные, не пронумерованные UX-ID критерии задач и отрицательной приёмки**, не меняющие основной пул **350 задач** и не объявляющие реализацию функций. Общая [матрица 19 фаз, upstream blockers и end-to-end gates](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md). UX00 остался неизменным; для каждой фазы сохраняются отдельный PR и WinUI-only implementation scope. Существующие физические отчёты не создают точных RTL→cell→timing→RC/IR mappings без нового producer evidence.
