# UXV2-DOCS · Artifact Tabs, split, focus и keyboard UX — план переноса и закрытия UX-фазы

**Приоритет:** P0. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Artifact tabs не превращаются в hardware claims; никаких автоматических relation по displayName.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/WorkbenchDocuments.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchDocuments.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchArtifactDocumentPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchArtifactDocumentPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchTabs.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchTabs.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchNavigationSurface.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigationSurface.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchLayoutStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchLayoutStore.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Accessibility/Ux14ExactDefinition.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14ExactDefinition.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Accessibility/Ux14PalettePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14PalettePanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Navigation/DocumentWorkspace.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Navigation/DocumentWorkspace.cs) | Актуальный компонент / архитектурная точка интеграции |
| [State/ArtifactDocumentIdentity.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/ArtifactDocumentIdentity.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Shell/DocumentTabHost.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/DocumentTabHost.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Shell/ShellPalettePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/ShellPalettePanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Commands/CommandPaletteIndex.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Commands/CommandPaletteIndex.cs) | Актуальный компонент / архитектурная точка интеграции |
| [State/UiLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-DOCS-T01.** Сохранить уже внедрённые stage tabs/MRU/Back/Forward/Ctrl+P/Shift+P; не делать второй keyboard router.
- [ ] **UXV2-DOCS-T02.** Перенести full document key projectId/revision/artifactId/sha256/viewKind/selection с проверкой unique admitted artifact.
- [ ] **UXV2-DOCS-T03.** Добавить разные artifact tabs в общем TabView, pin/reorder/favorites и guards на stale/duplicate SHA, закрытие с MRU focus fallback.
- [ ] **UXV2-DOCS-T04.** Реализовать split-view с двумя независимо прокручиваемыми документами и независимым selection, без implicit cross-probe.
- [ ] **UXV2-DOCS-T05.** Сделать persist local UI-only layout/history с bounded JSON, symlink/reparse/ACL guard и повторной validation sha/size при restore.
- [ ] **UXV2-DOCS-T06.** Добавить deterministic focus restoration, Ctrl+Tab/MRU, command palette/Quick Open без tool execution; F12 лишь после unique exact source-map.
- [ ] **UXV2-DOCS-T07.** Тестировать lost focus, keyboard collisions, project A→B, refused reload, wrong SHA, popup cancellation, UIA/Narrator/DPI.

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

[PROMPT_01-SHELL-DOCS.md](prompts/PROMPT_01-SHELL-DOCS.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_01-SHELL-DOCS.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.

## UXV2-DOCS III · Draft artifact tabs increment (18.11.2026)

Base `master` `9eb44128`; **source-in-Draft, not merged / native QA NotRun**.
[T02–T05 partial] Five-part exact admitted identity, bounded pin/reorder/closed
artifact MRU, native split with independent per-key line selection, and explicit
UI-only Save/Restore/Reset with current accepted-session revalidation are
implemented in `ArtifactDocumentIdentity`, `ArtifactTabState`,
`DocumentWorkspace`, `DocumentTabHost`, `UiLayoutStore` and
`StudioRoot`. The existing Stage TabView, SourceWorkspacePage file tabs
and palette are reused, not replaced. Project Overview exposes the bounded
artifact picker; other artifact kinds stay NoData without an exact scoped viewer.
[T06 partial] Tab focus request is wired but native keyboard/UIA behavior is
NotRun. [T07 deferred] Windows UIA/Narrator/High Contrast/DPI, focus and
performance are the later acceptance gate. Read
[artifact tab implementation ledger](../../implementation/UXV2_DOCS_ARTIFACT_TABS_2026-11-18.md).
No producer/ToolBridge/evidence authority was added; source presence is not
Windows build PASS.



### DOCS-01 · Native TabView artifact reorder (P0)

Base `39962af87ba9b3696ceb34aa451d467ca6f10bec`. The existing native TabView
uses the same strip for stage and exact artifact tabs. During a native drag,
selection and close callbacks are paused because native indices can refer to
an order the model has not admitted. Completion accepts an in-range artifact
move only for the workspace that began the drag, then rebuilds the strip from
the authoritative order. Stage tabs retain their model order. Pin, active and
secondary identities stay attached to their documents. The existing root
artifact admission guard still checks the accepted session and revision.

Three synthetic smoke scenarios cover an artifact move preserving the active
and secondary identities, rejected stage/cross-section/outside drops, and a
drop after a replacement snapshot. Windows build/smoke depend on executed
Actions steps. Native pointer and keyboard focus, UIA, and Narrator are NotRun.
On Windows, open two artifact tabs and a split, drag within the artifact group,
then drag into the stage group and outside the strip. After each action, verify
that selecting and closing still act on the visible tab and that the active and
secondary documents retain their separate selected lines.
