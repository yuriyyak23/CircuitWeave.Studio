# S01-UX-NEXT — C# Sources: IDE-grade source workspace

Status: **Proposed / implementation not started**. Baseline Studio master `ec3532439d84c7ddf83e0f460efa3020e2f44edf`, inspected 2026-11-27. This is a modernization specification and executable task prompt, not Windows acceptance or implementation evidence.

## Результат аудита

Скриншот локального draft emu8080: кнопки вместо строк дерева, кнопки вместо gutter, обрезанные длинные заголовки source-<hash>.cs, повторяющиеся global::, пустая площадь редактора, тяжёлый Inspector. Visual Studio Solution Explorer — ориентир поведения, не требование копировать дизайн. Текущее дерево и редактор уже используют VirtualList: заменить визуальную грамматику, не терять bounded virtualization. SourceWorkspacePage: дерево HStack/Button (27 символов, itemHeight 38), номера строк Button шириной 54, itemHeight max(28,fontSize+14), ручные страницы 120 строк, fixed outline 258 DIP, facts 170 DIP, самодельные табы; SourceWorkspaceIndex выводит полные идентификаторы в Label. PassiveSourceExport намеренно генерирует безопасные физические имена source-<hash>.cs; export-manifest.json хранит Source/Target/Project/digests, но current local draft publication содержит только inventory/capturedSources, а не сам manifest как отдельный admitted artifact. Нельзя автоматически доверять соседнему manifest или живому исходнику. Draft inventory содержит типы без members; не выдавать локальный синтаксический outline за producer member IDs.

---

# Промпт: роль / вводные / задачи

## Роль

Ты — Principal .NET 11 / C# 15 / WinUI 3 / Microsoft.UI.Reactor IDE UX Architect, Senior Roslyn Source Navigation Engineer и ответственный интегратор модернизации Stage 01 C# Sources в CircuitWeave.Studio.UIv2. Результат — реально работающая, компактная, нативная IDE-область для инспекции C# и аппаратного происхождения данных. Visual Studio Solution Explorer и code editor использовать как референс привычного взаимодействия, не копировать слепо. Не создавать второй shell, вторую систему идентификации или компилятор.

Активно используй субагентов (если инструменты доступны): A — Explorer/иконки/display projection; B — editor/gutter/syntax/scroll; C — TabView/navigation/commands/layout; D — Inspector/facts/diagnostics и draft provenance; E — theme/accessibility/performance/regression QA. Сначала согласовать контракты, границы файлов и зависимости; единый интегратор владеет SourceWorkspacePage, shell seams и итоговым PR. Субагенты не меняют общий файл параллельно, не создают конфликтующие ветки и не сливают PR. Если субагенты недоступны, зафиксировать это и выполнять пакеты последовательно.

## Вводные

Рабочий репозиторий https://github.com/yuriyyak23/CircuitWeave.Studio ; Core https://github.com/yuriyyak23/CircuitWeave ; предметные источники https://github.com/yuriyyak23/HybridCPU-v2 и https://github.com/yuriyyak23/HybridCPU-Compilers . До работы git fetch origin --prune, проверить origin/master, текущие SHA, открытые PR и changed files, решение, CI и фактический SDK/NuGet. Baseline настоящего задания: ec3532439d84c7ddf83e0f460efa3020e2f44edf; не считать его актуальным автоматически.

Текущий стек по проверенному csproj: net11.0-windows10.0.22621.0, Windows x64 unpackaged, Microsoft.UI.Reactor 0.1.0-preview.18, Microsoft.WindowsAppSDK 2.7.0, Microsoft.CodeAnalysis.CSharp 5.12.0. Проверить global.json и Directory.Build.props; не обновлять платформу без отдельного ADR. Проверять API по реально восстановленным assemblies/официальной версии. Нативный wrapper через существующий seam допустим при отсутствии Reactor API; без WPF/WinForms/MAUI/WebView2.

### Нормативные ссылки Studio

- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/README.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/docs/current
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/architecture/SECURITY_AND_UI.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/architecture/FORMATS_AND_EVIDENCE.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/architecture/PROVIDERS.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/whitebook/06_Provenance_and_SourceMap.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/implementation/SOURCE_ADMISSION_CORE_DISPATCH_2026-11-24.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.UIv2/docs/strategy
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/01-SOURCES.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/SHARED-UX.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/DATA-AND-TRUST.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/ACCEPTANCE.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/DELIVERY-PLAN.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S01-SOURCES.md
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-IMPORT.md

### Исходники и тесты (обязательная сверка)

- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.UIv2/Source (SourceWorkspaceIndex, SolutionOutline, SourceDocumentModel/Identity, SourceOpenDocument, SourceEditorUiState, SourceWorkspaceLayoutProjection, CSharpSyntaxColors, SourceSymbolFacts, SourceAdmissionProjection, BridgeHwirDigestProjection, SourceSnapshotComparison)
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.UIv2/DesignSystem
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Localization/SourceUiStrings.cs
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.UIv2/Shell (DocumentTabHost, WorkspaceLayout, MainMenuBar, StatusBar)
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.UIv2/Navigation
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Traceability/ExactSourceTarget.cs
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.SourceExport
- https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Import/HardwareSourceExportDialog.cs
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.Integration
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/src/CircuitWeave.Studio.SourceNavigation
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/tests/CircuitWeave.Studio.UIv2.Smoke (SourceEditorS01Checks, SourceStageThreeChecks, SourceStageFourChecks, SourceWorkspaceLayoutSmoke, SourceLocalizationSmoke)
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/tests/CircuitWeave.Studio.UIv2.NativeE2E
- https://github.com/yuriyyak23/CircuitWeave.Studio/tree/master/tests/CircuitWeave.Studio.SourceExport.Tests
- https://github.com/yuriyyak23/CircuitWeave/tree/master/src/CircuitWeave.Frontend.Roslyn
- https://github.com/yuriyyak23/CircuitWeave/tree/master/src/CircuitWeave.Visualization.Publishing

### Технологические референсы

- https://learn.microsoft.com/visualstudio/ide/use-solution-explorer
- https://learn.microsoft.com/visualstudio/ide/using-the-visual-studio-editor
- https://learn.microsoft.com/windows/apps/design/controls/tree-view
- https://learn.microsoft.com/windows/apps/design/controls/listview-and-gridview
- https://learn.microsoft.com/windows/apps/design/controls/tab-view
- https://learn.microsoft.com/windows/apps/design/controls/command-bar
- https://learn.microsoft.com/windows/apps/design/controls/icons
- https://learn.microsoft.com/windows/apps/design/accessibility/accessibility
- https://github.com/microsoft/Microsoft.UI.Reactor
- https://learn.microsoft.com/windows/apps/winui/winui3/
- https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/
- https://github.com/dotnet/roslyn

## Задачи

### S01-UX-01 — P0. Архитектура, аудит, decomposition

Зафиксировать реальные controls и причины визуальных дефектов. Разделить SourceWorkspacePage на feature-local Explorer, DocumentTabs, CodeViewer, NavigationBar, Inspector/Facts, Problems/Find Results и чистые presentation projections. Сохранить существующие state/identity/selection guards, возможности и тесты. Изменения общих Shell/DesignSystem допускаются только для необходимых швов; не менять UX остальных стадий. Зафиксировать ADR выбора редактора и virtualization.

### S01-UX-02 — P0. Нативный Solution/Source Explorer

Вместо кнопок — TreeView либо виртуализированный ListView/ItemsRepeater/существующий VirtualList с доступными tree semantics, плоскими selectable rows, chevron и consistent selection/hover/focus. Не считать TreeView автоматически виртуализированным. Измерить крупные деревья, сохранить exact keys и expansion state. Высота строки ориентир 22–26 DIP compact, 28–32 comfortable; без постоянных рамок/теней у строк, line numbers и chevron. Icon 16 DIP: solution/project/reference/folder/file/class/struct/interface/enum/record/delegate/method/property/field/event, overlays только по реальным данным. Использовать native glyphs, не копировать чужие icon assets.

Режимы Projects/Files и Symbols/Types с понятной семантикой. Реальная иерархия Solution → Project → Dependencies/Folders → C# file → Types → Members, альтернативная Assembly → Namespace → Types → Members. Не строить ложную файловую иерархию при отсутствии исходных path facts. Partial/nested/generic, overloads, assembly collision. Отдельно показать local passive input и accepted captured publication; labels не становятся join keys. Search, clear, collapse all, expand bounded, reveal active file, grouping, sort, filter, контекстное меню (open, copy exact name/path, inspect, navigate only if allowed). Keyboard Up/Down/Left/Right/Enter, Home/End, type-to-search, UIA selection/expand semantics. Не создавать тысячи Button.

### S01-UX-03 — P0. Человекочитаемые имена

Ввести отдельную display projection. В tree short names: emu8080.Core → Bus → Interrupt(bool), а не global::emu8080.Core.Bus. Prefix global:: убрать только из visual labels; не менять exact TypeSymbol, MemberId, keys, hashes или содержимое C#. Generic/nested/overload signatures сохранять; при неоднозначности показать assembly/path/namespace. Не ограничивать имя 27/16 символами независимо от ширины. Использовать TextTrimming, tooltip, selectable full details.

Exported filenames source-<hash>.cs не переименовывать и не менять digest contracts. Оригинальное имя показывать только при уникальном проверенном соответствии project + source/target + export digest/length из принятого versioned origin mapping. Текущий export-manifest.json не включён в список draft publication artifacts; не читать его молча как authoritative. При необходимости предложить аддитивный versioned local-draft mapping, валидируемый loader, или безопасную явную проверку отдельного manifest с узкой authority. Fallback — display label типа + явное "exported file"/реальное имя в tooltip, не выдавать выдуманный Bus.cs за исходный путь.

### S01-UX-04 — P0. Read-only code editor и gutter

Единая моноширинная типографика Cascadia Mono (fallback Consolas), line height ориентир 18–22 DIP при 13 DIP font; zoom масштабирует текст и gutter. Gutter: right-aligned plain numbers, active line highlight, узкая полоса markers, folding chevrons при реальном syntax region. Без кнопок/квадратов, теней и лишних пустых строк. Непрерывная вертикальная и горизонтальная прокрутка, синхронизация gutter, сохранение cursor/selection/scroll при смене документов. При сохраняемом ограничении PageLines сделать бесшовный windowed scroll; не материализовать весь файл. Явный partial/truncated status, не показывать omitted bytes как прочитанные.

Нативная многострочная selection/copy с Ctrl+A/C, copy line/selection, read-only semantics. Если выбранный virtualized renderer не может обеспечить selection across rows, реализовать bounded exact range-copy через модель и обозначить gap до нативной приёмки. Search literal Ctrl+F/F3/Shift+F3, highlights, count, find results, Ctrl+G, line/column indicator. Code folding по Roslyn syntax только в captured text, свернутые регионы не меняют номера строк или bytes. Tabs/spaces, CRLF/LF, Unicode, длинные строки. Одна общая scrollbar, без скролла внутри каждой строки.

### S01-UX-05 — P0/P1. Syntax и локальный outline

Сохранить CSharpSyntaxColors и SyntaxThemeObserver, расширить contextual keywords, identifier/type/declaration, comments/XML docs, directives, strings/numbers, disabled text; без неподтверждённой semantic classification. Light/Dark/System/High Contrast, контраст, нейтральные theme resources, не только цвет для статуса. Для draft без members сделать опциональный bounded Roslyn syntax-only outline методов/полей/свойств/nested types по captured text вне Render. Своя UI identity (file + raw digest + syntax span + revision), явная маркировка Syntax only; не создавать producer MemberId, dependency facts или HWIR join. Не исполнять generators/analyzers/MSBuild.

### S01-UX-06 — P0. Document tabs и навигация

Реальный TabView/TabViewItem или подтверждённый native wrapper с close, overflow, pin при поддержке, reopen closed, MRU, dedup по SourceOpenDocument.KeyFor, tooltips с полным origin; short display titles. Не создавать второй document host глобального уровня. Breadcrumb/навигационная строка project/file/type/member, ComboBox для type/member внутри файла, Go to definition только по точной доступной связи, back/forward, Ctrl+P/Ctrl+Tab/Ctrl+W (согласовать с shell shortcuts). Внутренняя и глобальная навигация не конкурируют. Текущий лимит 4 документа не отменять без bounded state/performance решения. Сохранить compare baseline identity.

### S01-UX-07 — P0. Workbench layout и toolbar

Центральный код доминирует. Stage Explorer сохраняется, но сворачивается; в S01 доступен быстрый show/reveal Source Explorer. Resizable left/right/bottom regions, минимум/максимум, compact layout и reset, auto-collapse на узком окне; не ломать другие стадии. Source Explorer ориентир 240–320 DIP, Inspector 280–340 DIP, editor star; при узком окне приоритет editor и переключение панелей. Не требовать GridSplitter из отсутствующего пакета — native accessible resize seam либо ширинные пресеты. Toolbar в одну строку: reveal, search, filter, collapse, go-to, navigation, zoom, compare, facts; overflow/context menu для редких команд. Добавлять только осмысленные работающие controls. Disabled + reason для недоступных действий; не дублировать File/Edit/View.

### S01-UX-08 — P0/P1. Inspector, Problems, Dependencies, Evidence

Правый Inspector: компактная selected symbol summary, property grid Name/Kind/Assembly/Location, вкладки/секции Overview, Dependencies, Admission, Provenance. SHA и длинные paths в раскрываемых Details, copy exact, не обрезать copied identity. Нижняя collapsible область Problems/Find Results/Compiler Facts/Comparison с таблицами severity/code/file/line/message, dependency source/target/kind/location и независимой прокруткой. Разделять локальную синтаксическую диагностику и опубликованные producer diagnostics. Unknown != zero; показать unavailable reasons. Не делать вторую копию Inspector снизу. Preserve existing exact source/HWIR cross-probe, leave blocked while member-ID + digest relation absent. F12 только при подтверждённой связи; иначе disabled + reason.

### S01-UX-09 — P0. Draft/source export integration

Поддержать реальный существующий HardwareSourceExportDialog, PassiveSourceExport и локальный draft без HWIR. Import/Export Hardware Sources явная команда, не автообработка. Draft banner: Local C# draft · dependencies incomplete · compiler not run · no HWIR. "Accepted captured bytes" означает только валидированное чтение; не producer admission. При открытии draft отобразить доступные файлы/типы, syntax outline и точный origin если опубликован. Существующие published source, metadata-only, NoProject, stale, missing/corrupt/ambiguous capture и no members имеют отдельные состояния. Никакой автоматической сборки, restore, EDA, чтения live paths, записи в publication или смены authority.

### S01-UX-10 — P0. QA, regression и производительность

Обязательные fixtures: emu8080-like семь файлов и draft с hash filenames, real producer publication, metadata-only, partial/nested/generic/overloads, одинаковые display names и разные IDs, Unicode/CRLF/long line/truncated, stale/reload/close selection, wrong digest, duplicate origin mapping, missing origin, hostile path, no HWIR. Безопасные test-only данные, без claims аппаратной верификации.

Pure smoke: display label не меняет exact keys; display-name collisions не дают неверной навигации; valid/invalid origin mapping; syntax-only node не даёт HWIR mapping; независимые tab state/scroll; search/filter/expand/collapse; line/gutter projection; copy exact original text, truncation; stale cancellation. Native E2E: open draft, expand Projects/Symbols, select file, search, switch/close tabs, reveal selected, select/copy across lines, fold, resize/hide inspector, keyboard, compare, blocked HWIR. Native UIA names/focus, Narrator, High Contrast, Light/Dark/System; 1366×768 / 1440×900 / 1920×1080, DPI 100/125/150/200%. Benchmark 1000+ symbols и bounded large file до действующих caps: измерить realized controls, peak memory, P95 navigation/search/scroll, no UI freeze, baseline vs new. Не ослаблять caps; no I/O/compilation in Render, cancellation/generation guards, zero unintended external process start. Скриншоты только реального Windows запуска.

### S01-UX-11 — P0. Интеграция, документация, PR

Обновить S01 strategy, migration plan, SHARED-UX/ACCEPTANCE при необходимости, STATUS/BLOCKERS с честной матрицей implementation vs acceptance. Сохранять действующие tests и архитектурные security guards. Рабочая ветка feat/s01-source-workspace-ide-ux; самостоятельный Draft PR в CircuitWeave.Studio (base актуальный master), без merge. Изменения Core только отдельным PR при явно необходимом producer contract. Проверить git diff --check, actual changed paths, пересечения с открытыми PR, dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release -p:Platform=x64 -r win-x64, UIv2 solution build, SourceExport.Tests, UIv2.Smoke, NativeE2E и consumer/security/reload tests по действующим workflow. Записать конкретные команды/exit codes, SHA, CI links, measured metrics, реальные скриншоты before/after и ограничения. При недоступной Windows/SDK/runner — NotRun/Blocked, не объявлять PASS.

## Acceptance / Definition of Done

- P0: никаких обычных Button-рамок на каждой строке дерева или gutter; compact native row selection, нормальные icons/chevrons; display labels без лишнего global::; безопасные fallback для hashed files.
- P0: код виден сразу, непрерывная прокрутка, coherent tabs, поиск и навигация, no clipping; inspector compact, provenance по запросу.
- P0: локальный draft и accepted publication различаются, exact identity и read-only protection не ослаблены, отсутствующие сведения не выдумываются, no implicit execution.
- P0: native Windows build и smoke/QA, результаты записаны; незакрытые gates явно помечены. P1 folding/expanded syntax and rich navigation допускаются отдельным follow-up только с честным scope.
- Вернуть URL PR, head SHA, changed paths, таблицу требований/реализации/проверок/рисков, скриншоты реального запуска. Не merge.
