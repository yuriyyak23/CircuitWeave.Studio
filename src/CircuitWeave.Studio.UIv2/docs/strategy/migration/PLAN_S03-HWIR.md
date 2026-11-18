# S03 · HWIR Graph, hierarchy и source-bound navigation — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [03-HWIR.md](../03-HWIR.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** HWIR semantics, compilation и Graphviz executor не принадлежат Studio.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/HwirGraphCanvasPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/HwirGraphCanvasPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/HwirGraphPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/HwirGraphPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/HwirGraphProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/HwirGraphProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Ux13Projection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13Projection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Ux13VirtualizedPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13VirtualizedPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Ux13ViewportProbe.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13ViewportProbe.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/HwirWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/HwirWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Graph](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Graph) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ProjectExplorerPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ProjectExplorerPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Traceability/ExactSourceTarget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Traceability/ExactSourceTarget.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **S03-HWIR-T01.** Сохранить существующие bounded graph projection, directed layout, exact SHA/size gate и выбор уникального node ID.
- [ ] **S03-HWIR-T02.** Перенести старые virtualized hierarchy, kind/port/clock filters, таблицу fallback и object neighborhood для крупного проекта.
- [ ] **S03-HWIR-T03.** Усовершенствовать 10k узлов: поиск/fit/zoom/pan, отмена layout, viewport budget и visual recycling без работы в Render.
- [ ] **S03-HWIR-T04.** Добавить typed artifact-tab state с независимым viewport/focus и split сравнения двух открытых graph artifacts.
- [ ] **S03-HWIR-T05.** Источник по F12 показывать только при unique digest-bound source-map и exact node, а RTL jump оставить disabled без backend relation.
- [ ] **S03-HWIR-T06.** Показать Graphviz только как optional existing approved host handoff, export с меткой visualization-not-proof.
- [ ] **S03-HWIR-T07.** Пройти native 884/10k-node, duplicate IDs, wrong digest, stale и keyboard/UIA/HiDPI QA.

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

[PROMPT_05-HWIR-OPT.md](prompts/PROMPT_05-HWIR-OPT.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_05-HWIR-OPT.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.


## Draft PR increment · S03 exact source-map association (18.11.2026)

Source implemented, CI pending: `ExactSourceTargets.Resolve(session, revision, nodeId)` reuses `HwirGraphCapture` and shared `ArtifactDocumentIdentity`. Duplicate, absent, mismatched SHA/byte length or ambiguous association → Unmapped; inspection remains unqualified, no F12/RTL navigation.

Wiring: existing `StudioRoot` → `WorkspaceLayout` → HWIR `ObjectInspectorPanel`; existing session/revision/stale/selection. No route/menu/command/picker/profile/DI changes. 10k bounded windows preserved; native virtualization/perf, tool-host Graphviz and producer source→RTL mapping remain open.

One TEST-ONLY assertion (duplicate graph/wrong map SHA). GitHub Actions results must come from logs; native keyboard/UIA/Narrator/HC/DPI deferred.

## HWIR-01 · Scope member paging

Hierarchy now pages all members in the existing bounded graph window at up to
24 rows per page. Previous/Next graph window continues through the scope. A
new window, filter or publication takes the member view to its first page.
Selecting a scope leaves local graph focus. Member navigation still requires
an accepted current capture and exact admitted node ID.

T02/T03 remain Partial pending native focus, UIA and performance measurements.
Two active synthetic assertions cover complete member paging on a 10k-node
fixture and prevent rows from leaking across graph windows. CI build, smoke
and native acceptance remain NotRun until runner evidence is available.
