# UX01 — Engineering Shell, зоны Workbench и адаптивная компоновка

> **Состояние:** план / задачи не выполнены. **Приоритет:** P0. **Тип поставки:** отдельный небольший PR. **Владение:** исключительно `src/CircuitWeave.Studio.WinUI/**`. 
> **Независимость:** пакет можно реализовывать отдельно при сохранении текущих public contracts. Если иной UX-пакет отсутствует, использовать существующий UI как fallback.

## Цель и результат
Создать шестизонную компоновку: Activity Bar, Explorer, Document Workspace, Context Inspector, Bottom Panel и Status Bar.

## Привязка к коду (`master` на дату аудита)
- `StudioWorkbench.cs (445 строк; layout Grid 256/282px; compact 150/150px)`
- `Components/WorkbenchContent.cs`
- `Components/WorkbenchSidePanels.cs`

## Выявленные проблемы, закрываемые фазой
- Фиксированные боковые панели 256/282 px и вертикальные полосы по 150 px при узком окне.
- Toolbar, workspace и diagnostics смешаны.
- Слишком много карточек и потеря основного рабочего пространства.

## Независимый пул UX-задач
- [ ] **UX-001** — Ввести Activity Bar с группами Project/Design/Sources/RTL/Simulation/Verification/Physical/Tools, без автоматического запуска tools.
- [ ] **UX-011** — Разместить контекстные команды в заголовке активного представления, а не в общей плоской строке.
- [ ] **UX-014** — Добавить готовые layout presets: Explore, Debug, Waveform, Verification, Fullscreen и Restore.
- [ ] **UX-016** — Обеспечить fullscreen/focus mode для графа, RTL и waveform с доступным выходом.
- [ ] **UX-018** — Переключать visual modes без повторного чтения manifest и потери snapshot/selection.

## Технические задачи реализации
- [ ] Создать EngineeringShell/ActivityBar/WorkspaceHeader/BottomPanelHost/ContextInspectorHost в WinUI; Reactor остаётся владельцем UI дерева.
- [ ] Заменить фиксированную ширину 256/282 px на user-resizable GridSplitter либо WinUI-адаптер, с min/max bounds и восстановлением размеров.
- [ ] На узких окнах не ставить Explorer и Inspector друг над другом как две 150 px области; убирать их в flyout/tab и отдавать центральной зоне ширину.
- [ ] Разнести состояния task progress, system status и artifact status по назначению.
- [ ] Не переписывать файл StudioWorkbench.cs целиком; выделять UI-only части, сохранив OpenAsync/WorkbenchLoadGate и watcher semantics.

## Приёмка и регрессии
- [ ] При desktop, narrow, 125/150/200% DPI кнопки не перекрываются, остается доступ к рабочей зоне.
- [ ] Можно скрыть/развернуть Explorer/Inspector/Bottom panel, размеры сохраняются без записи в evidence.
- [ ] Project Open, Refresh, Cancel, Watcher Reload ведут себя как до изменений.
- [ ] При переходе в focus mode не запускаются IO/ToolProviders.
- [ ] `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` на подходящем Windows/.NET 11 host; результат записать в PR.
- [ ] Проверить navigation/load-gate smoke там, где пакет затрагивает их, и выполнить UI keyboard/DPI/manual smoke; не считать непроведённый GUI тест пройденным.
- [ ] PR diff содержит исходные изменения **только внутри WinUI**; опубликованные файлы/другие проекты/схемы/EDA tools не изменены.

## Инварианты и запреты
- WinUI 3 + Microsoft.UI.Reactor сохраняются, новые элементы используют Reactors components или локальные WinUI adapters.
- `StudioWorkspaceSession` и immutable published artifacts — только чтение; не писать в HDL/HWIR/RTL/VCD/evidence.
- Не выполнять tool/IO в `Render()`, не обходить approval, provider registry, sandbox или текущие source-execution blocks.
- `NotRun`, `Unqualified`, `StructuralOnly`, `Blocked`, `Stale` не объявляются `Verified`.
- Rollback — удаление/отключение локального WinUI feature без необходимости отката других проектов.

## Выходные артефакты PR
Изменённый UI + проверенные screenshots/видео с реальными и пустыми данными + результаты smoke/build + текст о границах реализации. Этот Markdown — спецификация будущего пакета, не утверждение о выполнении.

## Уточнение аудита — не создавать альтернативный docking engine

- [ ] Провести короткий **compile/runtime compatibility spike** для штатного Reactor `DockManager` / `DockSplit` / `DockTabGroup` из документации версии `0.1.0-preview.18`.
- [ ] Проверить, требуется ли дополнительный `Microsoft.UI.Reactor.Advanced` пакет/регистрация для текущего `csproj`. Ничего не менять в других проектах, новую зависимость не добавлять без отдельной квалификации.
- [ ] Сначала рассмотреть имеющийся Reactor docking; если он недоступен/нестабилен в pin, использовать минимальный ограниченный WinUI layout fallback, **не разрабатывать новую систему tear-off/persistence**.
- [ ] Запретить rehydrate пользовательских dock layouts из непроверенных widget IDs, file paths, URLs, executable references; layout хранит только UI preferences и stable identifiers.
- [ ] Проверить закрытие окна с активным ImportWizard/watcher/tool pane, сохранение selection и disposed subscriptions.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Дополнение к существующим UX-ID, без перенумерации. UI-only scope; при отсутствии producer/Contracts или разрешённого native API оставить `Blocked (outside UI scope)` и реализовать безопасный read-only fallback.

- [ ] Отображать текущие project/snapshot revision и trust-state рядом с активным view; layout не является hardware evidence.
- [ ] Если reload отклонён или устарел, явно маркировать previous accepted snapshot; status соседней вкладки не переносить между ревизиями.
- [ ] Проверить путь selection → Inspector → raw evidence и возврат без потери admitted object identity.
- [ ] **Отрицательная приёмка:** одинаковые имена при чужом digest, stale snapshot и недоступный exact relation не дают ложный cross-probe/Verified; зафиксировать `UI implemented`, `Windows QA`, `upstream Blocked`, `NotRun` раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
