# Baseline — выявленные проблемы WinUI и владельцы исправлений

> Источник: просмотр `CircuitWeave.Studio/master` на `75ba2038bfd0024244429c43110f83c466304462`. Это список проблем проектирования/эргономики, **не** утверждение об ошибке компиляции или нарушении безопасности. Исходные C# файлы в рамках данного PR не изменяются.

## Матрица проблем → независимые UX-фазы

| ID | Проблема | Кодовые точки | Владельцы | Наблюдение | Целевое улучшение |
|---|---|---|---|---|---|
| P-01 | Плоская горизонтальная навигация | `WorkbenchTabs.cs; WorkbenchNavigation.cs; StudioWorkbench.cs` | UX01, UX02 | 11 панелей как кнопки; контекст и режимы не группируются. | Навигационные разделы доступны, открытые views — в независимых TabView. |
| P-02 | Реализация вкладок не подключена | `WorkbenchTabs.cs; StudioWorkbench.cs` | UX02 | WorkbenchTabs есть, но в shell используется другая горизонтальная лента. | Табы открываются/закрываются, keyed snapshot identity, focus, history. |
| P-03 | Жёсткие боковые размеры | `StudioWorkbench.cs` | UX01 | Explorer = 256px, Inspector = 282px. | Splitter/dock и min/max bounds, сохранение локального layout. |
| P-04 | Негодная узкая компоновка | `StudioWorkbench.cs` | UX01, UX14 | При narrow layout Explorer/Inspector занимают полосы по 150px. | Narrow адаптация с collapsible/flyout panels, content priority. |
| P-05 | Плотность карточек вместо таблиц | `WorkbenchContent.cs; WorkbenchSidePanels.cs` | UX00, UX03, UX09, UX13 | Повторяющиеся Card/VStack/ForEach на больших списках. | Summary cards только для агрегатов; rows/tree виртуализированы. |
| P-06 | HWIR без инженерного canvas | `HwirGraphPanel.cs` | UX04 | ComboBox и отдельные списки nodes/edges вместо связной схемы. | Graph/Hierarchy/Table modes по реальному StudioGraphSnapshot. |
| P-07 | RTL-код отображается упрощённо | `SystemVerilogCodeView.cs` | UX05 | Regex + RichTextBlock без развитых line-oriented функций. | Read-only code nav/search/line numbers/diff, точные source spans. |
| P-08 | Waveforms преимущественно текстовые | `WorkbenchContent.cs; WaveformViewerPreviewPanel.cs` | UX07 | Пагинированные списки signals/transitions. | Bounded VCD timeline + signal hierarchy + approved external handoff. |
| P-09 | Перегруженный Project Explorer | `WorkbenchSidePanels.cs` | UX03, UX13 | Множество независимых page/filter/selection state в одном Render. | Раздельные виртуализированные trees, Inspector и lazy rendering. |
| P-10 | EDA-инструменты представлены формами | `ExternalTools/*.cs; StudioWorkbench.cs` | UX11 | Поля absolute paths/hash/version доминируют над функциями. | Capabilities first, advanced pin details, disabled/blocked explainers. |
| P-11 | Нет полноценного Physical Workbench | `WorkbenchContent.cs; внешние PhysicalReportProjection/PhysicalGuiHandoff (read-only)` | UX10 | Только bounded read-only contracts; GUI handoff намеренно Blocked. | PPA/timing tables с точными контекстами и честными blocked actions. |
| P-12 | Смешанная локализация | `StudioWorkbench.cs; WorkbenchContent.cs; ExternalTools/*.cs` | UX00, UX14 | RU/EN shell labels смешаны, технические статусы неодинаковы. | Единые строки UI и статусы на RU/EN, неизменённый artifact content. |
| P-13 | Жёсткая светлая тема/цвета | `StudioWorkbench.cs; SystemVerilogCodeView.cs; YosysConnectivityView.cs` | UX00, UX14 | Часть hard-coded цветов не следует теме/High Contrast. | Light/Dark/System, contrast, adaptive token brushes. |
| P-14 | Поиск разрознен по панелям | `WorkbenchSidePanels.cs; HwirGraphPanel.cs; ExternalTools/*.cs` | UX02, UX03, UX13 | Многие локальные поля поиска без единого navigation flow. | Command Palette + Find within view + shared search behavior. |
| P-15 | Cross-probe не является сквозным UX | `WorkbenchContent.cs (Source Map); WorkbenchSidePanels.cs` | UX06 | Группы соответствий без ясного Exact/Ambiguous/Unmapped navigation. | Exact relation viewer и ясный scope/missing edges. |
| P-16 | Evidence может быть неверно интерпретирован | `WorkbenchContent.cs; FormalReportPanel.cs` | UX00, UX09 | Unqualified и NotRun могут восприниматься как подтверждённый PASS. | Отдельные evidence, tool receipt и verification statuses. |
| P-17 | CPU Inspector преимущественно инвентарь | `WorkbenchContent.cs` | UX08 | Нет удобного retire и временного контекста. | Таблица реальных retire/probe data, никакого fake CPU state. |
| P-18 | Import Wizard с плоским шаговым UI | `ImportWizardWindow.cs; TemplatePreviewPanel.cs` | UX12 | Строка шагов, длинные списки, 8080-specific presentation. | Stepper, previews, clear template-only status, stable picker/cancel. |
| P-19 | Вложенные ScrollView и рендеринг | `WorkbenchContent.cs; WorkbenchSidePanels.cs` | UX13 | Глобальная прокрутка может ломать виртуализацию; много controls. | Ограниченные viewports, lazy/memoized rows, измеренные p95/RSS. |
| P-20 | Недостаточно системного keyboard UX | `WorkbenchTabs.cs; ExternalTools/*.cs; ImportWizardWindow.cs` | UX14 | Множество кнопок, разная фокусировка и доступность. | Keyboard shortcuts, UIA, Narrator, 100–200% DPI. |
| P-21 | Нужно сохранить безопасность процессов | `YosysNetlistPanel.cs; SlangDefinitionPanel.cs; ExternalTools/*.cs` | UX00, UX11, UX14 | Нативный execution может быть Blocked; UI не вправе открывать его. | UI не обходит одинарное consent, pinned tools и sandbox. |
| P-22 | Нет управляемого жизненного цикла split views | `WorkbenchNavigation.cs; StudioWorkbench.cs` | UX01, UX02, UX13 | Нет устойчивой многооконной компоновки и восстановления state. | Split/navigation state UI-only, snapshot-aware lifecycle. |
| P-23 | Нет полноценного сравнения двух публикаций | `StudioWorkbench.cs; WorkbenchNavigation.cs` | UX15 | Workbench держит одну активную StudioWorkspaceSession; нет bounded side-by-side session сравнения. | Второй валидированный снимок через существующий loader, явная пара, diff только по exact identities. |
| P-24 | Первый запуск ориентирован на формы, а не задачи | `StudioWorkbench.cs; InstallationReportPanel.cs` | UX16 | NoProject и Tool catalog требуют знаний внутренних форматов/paths. | Guided tasks, prerequisites, честные NotAvailable/Blocked, discoverable navigation. |
| P-25 | Нет единого инженерного аналитического dashboard | `WorkbenchContent.cs; FormalReportPanel.cs; physical projections` | UX17 | Числовые значения разбросаны по cards/reports без source-aware визуальных сводок. | Charts/tables с единицами, provenance, правильными corner scopes и no-data. |
| P-26 | Недостаточная воспроизводимая UI/UX регрессия | `Workbench.Smoke (вне WinUI); docs/implementation/ImportWizard_UX.md` | UX18 | Smoke state tests не подтверждают реальные native pickers, DPI, focus, screenshots и perf. | WinUI-only QA harness, ручные Windows UIA/Narrator/screenshot/performance gates. |
| P-27 | Нет локального инженерного review flow | `WorkbenchNavigation.cs; WorkbenchSidePanels.cs` | UX19 | User selections нет удобной сборки в локальный review/report без изменения публикации. | Review sessions, bookmarks, безопасный явный export с privacy и artifact identities. |

## Вывод последующей проверки

Исходные **P-01–P-22** остались без потерь. Новые **P-23–P-27** получены при аудите полноты коммерчески пригодных engineering workflows. Наличие задачи UX не означает, что функция уже реализована. Разделение ошибок/рисков по важности приведено в [AUDIT_2026-11-15.md](AUDIT_2026-11-15.md).

## Области, в которых особенно важно не исказить данные

- **Нет проекта:** показывать явный NoProject, не изображать концептуальный процессор как импортированный hardware.
- **NotRun/Unqualified/Blocked:** не отображать green success или Verified; отдельные числовые counters — не evidence.
- **Cross-probe:** не строить source/RTL/physical связи по сходству имён, указывать неточный/неизвестный scope.
- **Large datasets:** осмысленная виртуализация/preview без увеличения доверительных лимитов importer.
- **Physical:** наличие OpenROAD/OpenSTA в каталоге/отчёте установки — не наличие physical signoff.
- **Tools:** открытие вкладки не инициирует execution, source execution остаётся заблокированным.
- **Accessibility:** каждое визуальное представление получает эквивалентную текстовую навигацию.
- **Project switch / watcher:** асинхронный UI не применяет события от старого SnapshotRevision.

## Базовый список экранов для регрессионной проверки

`Architecture`, `HWIR Graph`, `Source Map`, `SystemVerilog`, `Waveforms`, `Retire Traces`, `CPU Inspector`, `Verification`, `IP Providers`, `Diagnostics`, `Settings`.

Эти 11 представлений нельзя терять при переносе в новый NavigationView/TabView.
