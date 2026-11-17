# Инварианты UI-рефакторинга и обязательные регрессии

> **Нормативное ограничение для каждой UX00–UX19 фазы:** изменять только `src/CircuitWeave.Studio.WinUI/**`. Данный PR документационный и не меняет C# код.

## 1. Архитектура

```text
Microsoft.UI.Reactor (Render/UseState)
  ├─ EngineeringShell + Navigation + tabs (только UI state)
  ├─ Native WinUI 3 controls / локальные Reactor adapters
  ├─ Visual projects (immutable StudioWorkspaceSession, StudioGraphSnapshot)
  ├─ Typed props / bounded projections / cancelled async UI work
  └─ Existing ToolProviders & existing approvals (никакой новой execution authority)

Contracts / Integration / Traces / Presentation / ToolProviders / CircuitWeave producer
  └─ остаются без изменений, используются только через имеющиеся публичные API
```

### Запрещено
- Замена WinUI 3/Microsoft.UI.Reactor другим UI framework; изменение packages/Contracts/producer ради UI.
- Чтение untrusted файлов, компиляция, tool launch, VCD/FST parsing или тяжёлое layout computation внутри `Render`.
- Обход `WorkbenchLoadGate`, one-use consent, tool pins, исходных security gates, cancellation или bounded limits.
- Создание в UI собственных verification results, RTL, inferred nets, отсутствующих physical mappings.
- Автоматическое восстановление внешних URL/path/run commands из непроверенных артефактов.

## 2. Данные и семантика

| Источник | UI может | UI не может |
|---|---|---|
| StudioGraphSnapshot | фильтр, поиск, layout, выбор существующих nodes/edges | добавлять fictitious hardware edges и promoted proof |
| SourceInventory/Bridge | показать декларации, зависимости, provenance | выдавать C# inventory за аппаратную модель |
| RTL/MLIR | просматривать, подсвечивать лексически, копировать точные байты/строки | делать универсальный SV parser или semantic admission |
| VCD/traces | ограниченно визуализировать существующие transitions | интерполировать X/Z, изобретать такты или CPU state |
| ToolReceipts | отображать статус и diagnostic | трактовать CompletedUnqualified как Verified |
| PhysicalReports | показывать существующие metrics/corners | изобретать IR/thermal heatmap без пространственных данных |

## 3. Состояние и конкурентность

- Selection привязывается к `WorkspaceIdentity` + `SnapshotRevision` + точному объекту.
- `WorkbenchNavigation.SelectNode(...expectedSnapshotRevision)` и `ReconcileSnapshot` сохраняют семантику.
- Watcher reload не имеет приоритета над ручной загрузкой; предыдущий принятый snapshot сохраняется при ошибке.
- Восстановленные tabs/favorites/search history — **локальные предпочтения**, не часть hardware evidence.
- Когда API не предоставляет точных relationships, показать Unmapped/Unavailable; не создавать новый model-layer внутри WinUI.

## 4. UX & performance gates

- Reusable theme tokens, High Contrast/Light/Dark/System, RU/EN shell, статус текстом и accessible name.
- Для больших tables/trees: bounded viewport, `ListView`/`TreeView`/local native adapters, stable keys, lazy materialization.
- Не оборачивать виртуализированный список в неограниченный вертикальный outer `ScrollView`.
- Canvas/RTL/timeline ограничивать видимым количеством данных; весь 100k node graph не рендерить сразу.
- Реальная клавиатура: Tab/Shift+Tab, Ctrl+Tab, Escape, search, back, arrow navigation; Windows Narrator и 100–200% DPI.
- Новые native WinUI controls внутри локальных Reactor components; проверить поддержку в pinned `Microsoft.UI.Reactor 0.1.0-preview.18`.

## 5. Проверки каждого отдельного PR

1. **Scope:** список файлов в PR, отсутствие изменений других проектов, схем, samples, tool installers.
2. **Build:** `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` в подходящей Windows/.NET 11 среде.
3. **Existing smoke:** `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` — запускать там, где доступен и сборка применима; фиксировать actual result.
4. **Snapshots:** loaded/empty/corrupt/stale/watcher-cancelled; статус не повышается до Verified.
5. **UI:** keyboard, Narrator, DPI, theme changes, focus, lazy tabs, viewport resize.
6. **Large data:** сравнить до/после по p95 UI latency, visual elements, allocated memory, scrolling, filtering.
7. **Tool safety:** открыть/закрыть Tools, RTL, Waveforms/Physical не инициируя external process; Blocked actions остаются Blocked.
8. **Evidence:** screenshot/recording test состояния, статусы успеха/неуспеха, открытые known limitations.

> Не писать «tests passed», если SDK, Windows GUI, runner или fixture реально недоступны.

## 6. Порядок PR и rollback

UX00/UX13/UX14/UX18 обеспечивают общие gates, UX01/UX02/UX03 формируют shell, UX04/UX06/UX07/UX15 — отличительную ценность; UX16/UX17/UX19 и остальные представления подключаются в самостоятельных ограниченных PR. Отдельный PR на фазу может быть разбит на небольшие UI-only инкременты. До прохождения acceptance сохранять старый view/fallback; откат не затрагивает producer, immutable snapshots и другие проекты.

## 7. Граница read-only и явно разрешённых пользовательских экспортов

- **Immutable publications**: `studio.project.json`, HWIR, RTL, waveform, evidence, source maps **никогда не изменяются** UI.
- **Import Wizard** уже содержит `ImportArtifactWriter.WriteNewFileAsync`: пользователь явно выбирает output path, создаются новые `.cwtemplate.json`/отчёты, записи не дают hardware authority.
- Новые **Review Reports** из UX19 допускаются только по explicit user request, в новом collision-safe output file вне принятого snapshot. Отказ доступа/отмена не перезаписывают существующие файлы.
- Copy в clipboard, local UI notes и user preferences — не evidence. Snapshot digests, source content и secrets не должны попадать в диагностику/отчёт без явного раскрытия пользователю.
- Подлинная **побайтовая идентичность** доступна только из подтверждённых байтов; decoded string в CodeView не равен оригинальному file byte stream по определению. Не обещать byte-perfect export без явной hash/recheck boundary.

## 8. Реальные зависимости UI

Нельзя назвать feature «complete» только потому, что его панель отображается. `DEPENDENCY_GATES.md` разделяет:
- **UI-local**: можно завершить внутри WinUI на существующих public APIs.
- **Read-only upstream data required**: интерфейс создаётся внутри WinUI, но реальные relations/metrics могут отсутствовать.
- **Blocked by native security**: source execution и physical GUI handoff остаются отключёнными, пока upstream policy не разрешает.
- **Cross-project CI wiring**: новые workflow вне WinUI запрещены данным scope. Допустимы WinUI-local QA harness и ручной Windows тест, но нельзя объявлять их полноценной независимой CI интеграцией без отдельного разрешения.

## 9. Reactor и нативные WinUI controls

- Версия в `CircuitWeave.Studio.WinUI.csproj`: `Microsoft.UI.Reactor 0.1.0-preview.18`; обязательна проверка фактической доступности `TabView`, `NavigationView`, `BreadcrumbBar`, collections/data system и их lifecycle.
- Документация Reactor 0.1.0-preview.18 уже описывает `DockManager`, `DockTabGroup`, `DockSplit` и сохранение layout. Это **optional advanced capability**, а не доказательство, что всё содержится в текущем установленном base package. Сначала выполнить compile/runtime spike и изучить package/sandbox/licensing; не создавать свой docking framework и не добавлять новую зависимость автоматически.
- `ItemsRepeater` не владеет прокруткой: для виртуализации нужен **конечный viewport** и контролируемый scrolling host. Не вкладывать `ListView`/repeater в неограниченный внешний `ScrollView`.
- UI preferences/deserialized layouts — недоверенные входы: bounded, schema-versioned, safe ID/path handling, никаких автоматических launch/deep-link действий.

Официальные источники:
- https://microsoft.github.io/microsoft-ui-reactor/0.1.0-preview.18/docking/
- https://microsoft.github.io/microsoft-ui-reactor/0.1.0-preview.18/navigation/
- https://learn.microsoft.com/en-us/windows/apps/develop/performance/optimize-gridview-and-listview
- https://learn.microsoft.com/en-us/windows/apps/design/accessibility/accessibility-testing

## Дополнительный критерий — инженерное утверждение и цепочка наблюдения (15.11.2026)

**Четыре независимые проверки:** (1) file/artifact bytes admitted; (2) explicit typed relation admitted; (3) separate independent qualified proof exists; (4) UI analytics derives a limited explanation. Успех любой предыдущей проверки не подразумевает следующую. В каждом view запрещено превращать name match, graph edge, tool PASS, однородную группу метрик или review note в новое доказательство. Для физического сравнения обязательны совпадающие target/PDK/corner/constraints и единицы. Missing API/issuer/coordinates — `Blocked/Unknown`, не диаграмма из предположений.

Уточнённый аудит: [TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
