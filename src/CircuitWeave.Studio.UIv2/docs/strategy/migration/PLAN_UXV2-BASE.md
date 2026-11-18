# UXV2-BASE · Shell, Project Overview, explorer и appearance — план переноса и закрытия UX-фазы

**Приоритет:** P0. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** UI shell не создаёт producer evidence, локальный source parser или новую registry.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Shell/EngineeringShell.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/EngineeringShell.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Shell/ShellLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/ShellLayoutState.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchNavigationSurface.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigationSurface.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [DesignSystem/StudioAppearanceStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioAppearanceStore.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [DesignSystem/StudioDesignSystem.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioDesignSystem.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchLayoutStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchLayoutStore.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Application/StudioRoot.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ProjectExplorerPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ProjectExplorerPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Shell/WorkspaceLayout.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/WorkspaceLayout.cs) | Актуальный компонент / архитектурная точка интеграции |
| [State/UiLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-BASE-T01.** Не переписывать реализованные MenuBar/Overview four-axis states/ProjectExplorer/Inspector/Output, сохранить stage separation.
- [ ] **UXV2-BASE-T02.** Сделать контекстный Explorer с source inventory/nested types/dependencies/artifact tree и виртуализацией вместо top-40 graph nodes.
- [ ] **UXV2-BASE-T03.** Добавить resize/collapse explorer/inspector/output с пределами, multi-DPI сохранением UI-only layout.
- [ ] **UXV2-BASE-T04.** Восстановить preferences theme system/light/dark, density, reduce-motion, high contrast без чтения publication из Render.
- [ ] **UXV2-BASE-T05.** Использовать единый типизированный NoProject/NoArtifact/Blocked/NotRun/Unqualified/Stale и action hint.
- [ ] **UXV2-BASE-T06.** Открыть validated recent/demo только после явной переаттестации bytes; привязка к UXV2-WELCOME.
- [ ] **UXV2-BASE-T07.** Собрать native release checklist 1366×768/1440×900 and DPI 100/125/150/200, focus/UIA/perf no external processes.

## 5. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 6. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## 7. Исполнительный промпт

[PROMPT_02-SETTINGS-WELCOME.md](prompts/PROMPT_02-SETTINGS-WELCOME.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_02-SETTINGS-WELCOME.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.

## UXV2-BASE integration note · 18.11.2026

The UXV2-DOCS artifact-tab Draft increment reuses the existing `StudioRoot`,
`WorkspaceLayout`, Project Overview and native MenuBar; there is no second
shell/palette. It introduces bounded UI-only layout save/restore through
`UiLayoutStore` and View menu, but **does not** close UXV2-BASE T03 fully:
pointer-driven resize, DPI native acceptance and appearance/theme settings
remain open. Details:
[UXV2-DOCS III ledger](../../implementation/UXV2_DOCS_ARTIFACT_TABS_2026-11-18.md).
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
