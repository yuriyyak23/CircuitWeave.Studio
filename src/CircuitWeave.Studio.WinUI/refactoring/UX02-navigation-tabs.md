# UX02 — NavigationView, Tabs, Breadcrumbs, History и Command Palette

> **Состояние:** план / задачи не выполнены. **Приоритет:** P0. **Тип поставки:** отдельный небольший PR. **Владение:** исключительно `src/CircuitWeave.Studio.WinUI/**`. 
> **Независимость:** пакет можно реализовывать отдельно при сохранении текущих public contracts. Если иной UX-пакет отсутствует, использовать существующий UI как fallback.

## Цель и результат
Перевести 11 плоских представлений в группированную систему навигации с настоящими рабочими вкладками.

## Привязка к коду (`master` на дату аудита)
- `Components/WorkbenchNavigation.cs (AvailablePanels, snapshot revision)`
- `Components/WorkbenchTabs.cs (42 строки; сейчас кнопки вместо TabView)`
- `StudioWorkbench.cs (flat WorkbenchNavigationBar)`

## Выявленные проблемы, закрываемые фазой
- 11 вкладок в длинном горизонтальном наборе кнопок.
- WorkbenchTabs определён, но в основной композиции не используется.
- Потеря контекста при переходе между панелями.

## Независимый пул UX-задач
- [ ] **UX-002** — Создать иерархическую навигацию по рабочим разделам, сохранив доступ к 11 существующим панелям.
- [ ] **UX-003** — Использовать WinUI TabView через Reactor/локальный адаптер с корректной семантикой вкладок.
- [ ] **UX-004** — Разрешить несколько вкладок одного типа по разным published artifacts с уникальным UI-key.
- [ ] **UX-005** — Добавить pin/unpin tabs и защиту закреплённых вкладок от случайного закрытия.
- [ ] **UX-006** — Поддержать перестановку вкладок и предсказуемое сохранение порядка.
- [ ] **UX-007** — Добавить split workspace на два независимо прокручиваемых представления.
- [ ] **UX-008** — Реализовать Ctrl+Tab/Ctrl+Shift+Tab для истории активных документов.
- [ ] **UX-009** — Ввести Back/Forward по истории UI-only переходов.
- [ ] **UX-010** — Показывать breadcrumb path Project → Module → Object → View.
- [ ] **UX-012** — Добавить избранные пользовательские виды и объекты, с привязкой к snapshot identity.
- [ ] **UX-013** — Создать searchable Command Palette для открытия views и разрешённых UI-действий.
- [ ] **UX-015** — Восстанавливать вкладки, filter/layout state из локальных предпочтений, не доверяя им как evidence.
- [ ] **UX-017** — Отображать Availability/NotRun/Blocked/NoData у каждого view, не создавать результат искусственно.

## Технические задачи реализации
- [ ] Внести отдельно serializable UI-only DocumentKey (view kind, snapshot identity, artifact identity, optional selection).
- [ ] Сохранить проверку WorkbenchNavigation.SelectNode(expectedSnapshotRevision) и ReconcileSnapshot; stale selection не применяется.
- [ ] Для API Reactor 0.1.0-preview.18 использовать доступные factories, а отсутствующие WinUI controls обернуть только локальным Component.
- [ ] Сохранить корректное закрытие последней вкладки и accessibility-name у TabView controls.
- [ ] Command Palette не должна отправлять произвольные команды процессам или изменять HardwareBridge/Compiler state.

## Приёмка и регрессии
- [ ] Все прежние AvailablePanels открываются и закрываются; восстановление не позволяет подменять snapshot ID.
- [ ] Ctrl+Tab, Back/Forward, Escape, клавиатура и screen reader работают.
- [ ] Разные views одного artifact не инициируют повторную компиляцию и не объявляют proof.
- [ ] При смене проекта history, pins и selection не перескакивают между несовместимыми snapshots.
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

## Уточнение аудита — встроенный Reactor navigation-first

- [ ] Проверить нативные Reactor `NavigationView`, `TabView`, `BreadcrumbBar`, `UseNavigation` / `NavigationHost` из официальной документации preview.18.
- [ ] Сохранить `WorkbenchNavigation` как источник UX-семантики выбора и `SnapshotRevision`; не заводить вторую независимую навигационную authority без явной reconciliation strategy.
- [ ] При оценке DockManager соблюдать разницу `DocumentArea` и `ToolWindowStrip`; не переносить tool-approval state в пользовательский layout JSON.
- [ ] Восстановление вкладок должно проходить schema validation и **не** открывать автоматически файл, process или URL, даже когда session-state был сохранён ранее.
- [ ] Проектировать тесты back/forward отдельно от смены активной вкладки; navigation history и open tabs — разные модели.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Дополнение к существующим UX-ID, без перенумерации. UI-only scope; при отсутствии producer/Contracts или разрешённого native API оставить `Blocked (outside UI scope)` и реализовать безопасный read-only fallback.

- [ ] DocumentKey, history и breadcrumbs должны быть привязаны к snapshot/artifact/selection; нельзя восстанавливать cross-project переход по одному имени.
- [ ] `Go to` включается лишь при exact relation с подходящим semantic scope; `Ambiguous/Unmapped/Blocked` показывают причину и не открывают целевой файл автоматически.
- [ ] Навигационный переход не объявляется доказательством equivalence; копируемый link содержит исходный relation kind/provenance, где они доступны.
- [ ] **Отрицательная приёмка:** одинаковые имена при чужом digest, stale snapshot и недоступный exact relation не дают ложный cross-probe/Verified; зафиксировать `UI implemented`, `Windows QA`, `upstream Blocked`, `NotRun` раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
