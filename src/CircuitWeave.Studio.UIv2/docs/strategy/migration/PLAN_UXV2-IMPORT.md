# UXV2-IMPORT · C# Template Wizard UX12 (явно авторский workflow) — план переноса и закрытия UX-фазы

> Миграционный материал. Для текущей точки входа, действий и приёмки используйте [STATUS](../../../../../docs/current/STATUS.md), [действующий контракт инструментов](../../../../../docs/architecture/PROVIDERS.md) и [задачи владельцев](../../../../../docs/current/BLOCKERS.md). Приведённые ниже чеки относятся к своему снимку, окружению и входам.

**Приоритет:** P2. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Нельзя трактовать syntax-to-template как C#→HWIR/RTL/verified compilation.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Services/ProjectPicker.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/SourceWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-IMPORT-T01.** Ввести отдельную команду Import C# Template, которая никогда не запускается при открытии read-only publication.
- [ ] **UXV2-IMPORT-T02.** Перенести пятишаговый C# syntax-only wizard scan files→types/warnings→preview→plan→explicit Create с native owner-bound picker.
- [ ] **UXV2-IMPORT-T03.** Использовать существующий SourceAnalyzer/ImportWizardWorkflow из старого приложения либо выделенный reusable adapter без второго Roslyn admission/RTL compiler.
- [ ] **UXV2-IMPORT-T04.** Проверять content fingerprint после анализа и перед записью, merge scans с ручными выборками, exclude reparse roots, bounded scanning/cancel.
- [ ] **UXV2-IMPORT-T05.** Записывать только новые collision-safe files в явно выбранную локальную target directory; ни байта в immutable artifact tree.
- [ ] **UXV2-IMPORT-T06.** Показать результат Written/Skipped/Failed, безопасные diagnostics, Show Folder only user gesture, open preview as test-only template not Verified HW.
- [ ] **UXV2-IMPORT-T07.** Тестировать changed same-path source, ACL, symlink, owner HWND, cancel, duplicate type IDs and hostile path.

## 4. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 5. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## Инкремент Draft PR: один .cs → один новый template (18.11.2026)

Основа: проверен `master` `9eb44128f424d20407b4cd28d3354aa823e598ab`.
Это ограниченная вертикальная поставка, **не закрытие всего UXV2-IMPORT**.

| Задача | Статус этого инкремента |
|---|---|
| T01 | Implemented: только File → Import C# Template и явная кнопка Welcome/Overview |
| T02 | Partial: отдельный utility-tab со Source → Types → manual readiness → Preview → Destination → Create → Result; один выбранный .cs и один JSON, без folder source scan |
| T03 | Partial: новая изолированная syntax-only Roslyn 5.12 проекция, без ссылок на старую WinUI-сборку |
| T04 | Partial: bounded 512 KiB, максимум 24 типа, 8 ошибок; повторное чтение оригинальных байтов и SHA-256 на Create; source-folder enumeration и multi-file merge не реализованы |
| T05 | Implemented для одного файла: fixed-drive, no reparse destination, вне пересекающегося дерева принятой публикации, preplanned collision-safe name, `FileMode.CreateNew`, без overwrite |
| T06 | Partial: точный output path, статус Written/Blocked, отсутствие автоматического admission; Show Folder, per-file Skipped/Failed и multi-result ещё не реализованы |
| T07 | Partial: две отрицательные проверки в существующем UIv2 Smoke (changed input; occupied/cancel); ACL/link/race, native HWND/UIA deferred |

**Фактическая обвязка:** `StudioRoot` владеет `ImportTemplateUiState` и
отдельным `ProjectLoadGate`; `MainMenuBar` и `ProjectOverviewPage`
только явно открывают `WorkbenchView.ImportTemplate`.
`WorkspaceRouter` → `ImportTemplatePage` показывает отдельный utility-tab,
не второй shell/editor. `ImportTemplatePicker` получает фактический
`Microsoft.UI.Xaml.Window` через `StudioRoot` и создаёт
`Microsoft.Windows.Storage.Pickers.FileOpenPicker/FolderPicker(owner.AppWindow.Id)`;
`ProjectPicker` неизменен. Никаких DI, ToolBridge, registry, EDA или
профилей инструментов. Работа с файлами выполняется по пользовательским
действиям, не в `Render`. Никакого replay или открытия новых шаблонов как
проверенного HWIR.

**Старое → новое:** `SourceAnalyzer` + `ImportWizardWorkflow` +
`ImportPlannedArtifact` → ограниченный
`ImportTemplateWorkflow`/`ImportTemplateScan`/`ImportTemplatePlan`;
`ImportWizardWindow` и его шаги → `ImportTemplatePage` +
`ImportTemplateUiState`; `StudioFilePicker` → owner-bound
`ImportTemplatePicker`. `CodeWorkbench/CodeDocumentView/CodeViewerModel`
и `WorkbenchSidePanels` остаются функциональным референсом, а не
скопированным C# редактором.

**Проверки:** source-to-template changed bytes => Blocked; collision/cancel =>
без template write и без изменения тестового immutable manifest.
Результат CI: смотреть фактический GitHub Actions run PR; до завершения шагов
`NotRun/Unknown`. Native keyboard/focus/UIA/Narrator/High Contrast/DPI
отложены в Windows acceptance, не объявлены PASS.

## IMPORT-02 · Revalidate the explicit output plan

The local authoring workflow accepts only a canonical output candidate generated
for the scanned source name, filters Windows device stems, and rechecks the
fixed-drive/no-reparse/publication-overlap rules after the awaited source rehash.
It retains CreateNew for collision refusal. Existing smoke now covers an
in-directory forged filename, a destination overlapping the current publication,
and a successful normalized-directory write alongside an occupied candidate.
T07 remains open for native picker, ACL and concurrent reparse acceptance.
