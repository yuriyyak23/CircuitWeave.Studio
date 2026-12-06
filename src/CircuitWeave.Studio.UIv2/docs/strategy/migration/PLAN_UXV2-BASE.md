# UXV2-BASE · Shell, Project Overview, explorer и appearance — план переноса и закрытия UX-фазы

**Приоритет:** P0. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** UI shell не создаёт producer evidence, локальный source parser или новую registry.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Application/StudioRoot.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ProjectExplorerPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ProjectExplorerPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Shell/WorkspaceLayout.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/WorkspaceLayout.cs) | Актуальный компонент / архитектурная точка интеграции |
| [State/UiLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-BASE-T01.** Не переписывать реализованные MenuBar/Overview four-axis states/ProjectExplorer/Inspector/Output, сохранить stage separation.
- [ ] **UXV2-BASE-T02.** Сделать контекстный Explorer с source inventory/nested types/dependencies/artifact tree и виртуализацией вместо top-40 graph nodes.
- [ ] **UXV2-BASE-T03.** Добавить resize/collapse explorer/inspector/output с пределами, multi-DPI сохранением UI-only layout.
- [ ] **UXV2-BASE-T04.** Восстановить preferences theme system/light/dark, density, reduce-motion, high contrast без чтения publication из Render.
- [ ] **UXV2-BASE-T05.** Использовать единый типизированный NoProject/NoArtifact/Blocked/NotRun/Unqualified/Stale и action hint.
- [ ] **UXV2-BASE-T06.** Открыть validated recent/demo только после явной переаттестации bytes; привязка к UXV2-WELCOME.
- [ ] **UXV2-BASE-T07.** Собрать native release checklist 1366×768/1440×900 and DPI 100/125/150/200, focus/UIA/perf no external processes.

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

## UXV2-BASE integration note · 18.11.2026

The UXV2-DOCS artifact-tab Draft increment reuses the existing `StudioRoot`,
`WorkspaceLayout`, Project Overview and native MenuBar; there is no second
shell/palette. It introduces bounded UI-only layout save/restore through
`UiLayoutStore` and View menu, but **does not** close UXV2-BASE T03 fully:
pointer-driven resize, DPI native acceptance and appearance/theme settings
remain open. Details:
[UXV2-DOCS III ledger](PLAN_UXV2-DOCS.md).
Source-in-Draft only; Windows evidence NotRun.



## BASE-01 · Pointer resizing

T03 now has pointer resize handles for visible Explorer, Inspector and Output
panes in the existing WorkspaceLayout. The handle owns one captured pointer;
release, cancellation or loss of capture ends dragging. Root coordinates and
the existing persisted dimensions use device-independent pixels. Pane bounds
are the same as layout normalization. The existing View → Save/Restore Layout
actions persist the resized state. Two pure smoke scenarios check direction,
bounds, hidden panes and non-finite deltas.

T03 remains Partial pending native focus/keyboard, scaling and small-window
acceptance. Windows build and smoke are NotRun until execution is observed.

## BASE-01 · Resize handle localization and accessibility names (23.11.2026)

The three existing resize handles now expose Russian AutomationName and HelpText
when Russian is the selected UI language, and English labels remain available
for English UI. The instructions identify the correct arrow direction for side
panes versus Output, explain Ctrl's 32-DIP step and Home/End limits, and report
pane size as DIP. The active Settings draft language is passed into the shell,
so preview changes are reflected before Finish. Three grouped pure smoke checks
cover pane names, directions and limits; UIv2 smoke passes 970 checks and the
Release x64 UIv2 build passes with 83 warnings and 0 errors. Native UIA on the
rebuilt app confirmed Russian Explorer label/help. Pointer drag, keyboard
activation, 1366×768/1440×900, DPI scaling and saved-layout restoration remain
NotRun.

## BASE-04 · Compact Tool Center (23.11.2026)

Tool Center switches below 760 DIP to a vertical command stack and stacked
cards for configured pins and descriptive catalog entries; existing columns
remain at 760 DIP and wider. A pure projection smoke covers compact, wide,
threshold and non-finite widths. The Release x64 UIv2 build and pure-contract
smoke passed (978 checks). This source/contract evidence does not replace native
acceptance at 680×360 or DPI/accessibility checks. Later BASE-05/06/07 entries
cover compact Bindings, Compare and Sources source/smoke layouts; their native
acceptance remains open. Simulation still needs focused width review.

## BASE-02 · Minimum window and OS-sized startup (23.11.2026)

The fixed 1480×920-DIP startup extent was removed because it exceeded the
available native desktop capture and clipped the window frame. UIv2 now lets
Windows choose the initial extent and declares a minimum of 680×360 DIP using
Reactor `WindowSpec`; no Win32 subclass or display settings change is involved.
Release x64 build passed (83 warnings, 0 errors). Native resize spot check on
the current build at 96 DPI confirmed the bound: a Win32 `SetWindowPos` request
for 500×250 pixels resulted in an outer window of 680×360 pixels. This proves
the clamp on this machine/display only. Below 960 DIP the transient narrow mode
replaces side-by-side panes with an accessible pane selector, so the saved
252-DIP Explorer no longer consumes document width. Overview switches to
stacked status rows below 760 DIP. Keep T03 Partial: native UIA on the sample
confirmed the selector and compact row fields at 680×360, but the full
workspace matrix, keyboard/focus and accessibility still need acceptance.
Bindings, Compare, Tool Center, Simulation and Sources also need width review
and possible wrapping or horizontal scrolling. The capture did not test other
DPI settings or work areas; at 200%,
680 DIP is approximately the full 1366-pixel display width before window chrome.
1366×768/1440×900, 100–200% DPI, keyboard-resize, layout-save, Narrator and
High Contrast acceptance remain NotRun.

## BASE-03 · Narrow viewport projection (23.11.2026)

`WorkspaceLayout` switches below 960 DIP to a pane selector for Documents,
Explorer, Inspector and Output. The selection is transient; it does not
overwrite saved pane visibility or dimensions. Project Overview switches to
compact stage rows below 760 DIP. Release x64 UIv2 build passed (84 warnings,
0 errors), and pure-contract smoke passed 978 checks. Native UIA on the
`NOT VERIFIED` HybridCPU test sample at 680×360 showed all four pane controls
and compact status fields for all eight stages; selecting Project showed
Explorer. Selected pane remains enabled and exposes the localized current-pane
AutomationName; native UIA reported `Текущая панель: Проект`. Selecting
Inspector and Output showed their corresponding panels. Widening to 1200
pixels restored the saved side-by-side Explorer layout. This is one 96-DPI
spot check, not full accessibility acceptance. Tool Center, Bindings, Compare
and Sources compact layouts lack native acceptance. Simulation still needs
focused width review and, where needed, wrapping or horizontal scrolling.
1366×768/1440×900, 100–200% DPI,
keyboard/focus, Narrator and High Contrast acceptance remain NotRun.

## BASE-05 · Compact Bindings Matrix (23.11.2026)

The Bindings contract matrix now switches below 760 DIP from the wide sortable
table to vertically stacked contract cards. Each card retains the exact row
selection action and exposes source, target, provider, width, clock/reset,
latency/II, lock, state, qualification, and reason. Search/provider/status
controls and explicit artifact-pair selection stack vertically at this width;
the existing table and columns remain at 760 DIP and wider. Native compact
acceptance, keyboard/focus, accessibility and 100–200% DPI checks are NotRun.
Other Bindings modes and Compare remain part of the outstanding narrow-width
review.

## BASE-06 · Compact Compare workspace (23.11.2026)

At widths below 760 DIP, Compare now stacks its command buttons and independently
loaded primary/secondary publication cards. At 760 DIP and wider, the existing
side-by-side layout remains. Independent admission, no name-based pairing, and
the explicit unqualified status are unchanged. Release x64 UIv2 build passed
with 0 warnings and 0 errors; pure smoke covers compact/wide threshold and
non-finite widths (combined UIv2 smoke: 984 checks). The latest build reported
84 warnings and 0 errors; warnings remain elsewhere in UIv2. Native narrow-window,
keyboard/focus, DPI and accessibility acceptance remain NotRun. Compare still
does not provide Added/Removed/Changed/Ambiguous semantic correspondence or
paired navigation; producer-owned typed relations remain a separate dependency.

## BASE-07 · Compact Sources outline/editor navigation (23.11.2026)

At widths below 760 DIP, Sources provides a transient Editor/Symbols selector;
the selected view takes the available workspace width. Symbols retains its
existing Symbols/Projects switch. At wider widths the existing outline plus
editor layout remains. The selector does not replace or reset source editor
state, open-document identity or revision checks. Russian labels and control
AutomationNames are provided. Release x64 UIv2 build passed with 84 warnings
and 0 errors; UIv2 pure smoke passed 987 checks. Native compact UIA, keyboard/
focus, DPI and accessibility acceptance remain NotRun. Simulation is covered
by the later BASE-08 entry; its compact native acceptance remains open.

## BASE-08 · Compact Simulation signal tree / waveform (23.11.2026)

At widths below 760 DIP, the Simulation workspace uses the existing Signals
control to switch between the signal browser and waveform, giving each the
full available workspace width. The current scope/search/page and pinned
signal state are retained while switching. At wider widths the existing
204-DIP signal browser remains beside the waveform. Long control and save/copy
rows keep their existing horizontal scrolling. No VCD admission, SHA check,
cancellation, bounded paging, export consent or external-viewer policy changed.
Release x64 UIv2 build passed with 84 warnings and 0 errors; pure smoke passed
990 checks. Native compact-window, UIA, keyboard/focus, DPI and accessibility
acceptance remain NotRun.

**Native compact-window spot check (23.11.2026):** the Release x64 UIv2 window
was reduced to approximately 680×360 DIP/pixels as reported by the local
capture; exact effective DPI was not measured. The narrow-shell selector
switched to Project and back to Document, and the Document area displayed the
Bindings workspace. UI Automation exposed the compact workspace, exact binding
sample, and its truthful `Blocked / PRODUCER_BLOCKED` and `Unqualified`
qualification states. The project sample title remained `NOT VERIFIED`; no
resolver or external tool was launched. This verifies only a local shell and
Bindings spot check at one narrow size. Other compact workspaces, keyboard and
focus, DPI scaling, Narrator, High Contrast, resizing and minimum-size
acceptance remain NotRun. A first capture was black, but a later capture
rendered the window; the initial black frame is inconclusive and is not treated
as a confirmed product defect.

### Unified U1 follow-up — UI-STATE-02 (2026-12-06)

Typed operation tickets and accepted session/revision identity, dispatch-time rejection of obsolete physical completions, shared invalidation on publication/root/profile changes. See [unified architecture](../../unified-refactoring/00_ARCHITECTURE.md). Pure regressions added; changed-revision execution and native acceptance remain NotRun until observed.

### Unified U1 follow-up — UI-STATE-03 (2026-12-06)

Accepted workspace, bindings, document revision and freshness now share a single immutable UI commit; path derived from accepted session. Guarded replacement and document mutations retain the prior data on refusal/cancel. See [unified architecture](../../unified-refactoring/00_ARCHITECTURE.md). Isolated state smoke added; changed-head and native acceptance NotRun until observed.

### Unified U1 follow-up — UI-STATE-04 (2026-12-06)

Typed workspace open preparation extracted into WorkspaceLoadCoordinator with existing gateway and binding reader; UI owns delivery classification and atomic commit. Dedicated isolated coordinator and accepted-state smoke in Windows CI before full smoke. See [unified architecture](../../unified-refactoring/00_ARCHITECTURE.md). Changed-head and native acceptance remain NotRun until observed.

### Unified U1 follow-up — UI-STATE-05 (2026-12-06)

Physical experiments share a typed operation lane separate from accepted workspace. Cancellation retains ownership through provider return/UI finalization; cleanup-unconfirmed quarantines further physical starts. Isolated lifecycle smoke and dedicated Windows CI step; remaining native shutdown and other tool lifecycles remain open. See [unified architecture](../../unified-refactoring/00_ARCHITECTURE.md).

### Unified U1 follow-up — UI-STATE-06 (2026-12-06)

Shared typed lifecycle across physical and remaining instrument lanes; cancel retains ownership, independent lane cleanup uncertainty preserved, committed viewer handoff distinct from viewer exit. AppWindow close waits for migrated provider tasks; forced unmount and already handed-off jobs/import dialog owners remain separate acceptance work. Isolated coordinator/viewer smoke and provider regressions added; changed-head and native acceptance NotRun. See [unified architecture](../../unified-refactoring/00_ARCHITECTURE.md).

### Unified U1 follow-up — UI-STATE-07 (2026-12-06)

Root and native import operation ownership through actual return and disposal; explicit UI-thread approvals, provider-owned viewer shutdown. Preserve owner's Graphviz SnapshotId correction from updated master; new isolated smoke and fake provider drain regression. See [unified architecture](../../unified-refactoring/00_ARCHITECTURE.md). Native acceptance remains NotRun.

### Unified U1 follow-up — UI-MODE-01 / UI-COMPAT-01 (2026-12-06)

Typed consumer pair reading and explicit fail-closed coordinator gate; Settings/Overview/import distinguish unavailable P/E/Q from available legacy strict semantics, separate six execution-model vocabulary. No policy publication route or preference activation until Core/HB paired capability. See [01](../../unified-refactoring/01_MODES_AND_CONTRACTS.md).
