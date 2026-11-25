# S03 · HWIR Graph, hierarchy и source-bound navigation — план развития и закрытия UX-фазы

**Приоритет:** P1. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. Старый `CircuitWeave.Studio.WinUI` сохранён только как исторический справочник и исключён из дальнейшей модернизации. **Нормативная стратегия:** [03-HWIR.md](../03-HWIR.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Развивать пользовательские возможности `CircuitWeave.Studio.UIv2` **аддитивно**: существующие рабочие экраны не переписывать, закрывать подтверждённые недостающие сценарии. Старый `CircuitWeave.Studio.WinUI` допустим только как исторический справочник уже существовавшего поведения и исключён из дальнейшей модернизации. Факт наличия C# кода не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** HWIR semantics, compilation и Graphviz executor не принадлежат Studio.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/HwirWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/HwirWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Graph](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Graph) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ProjectExplorerPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ProjectExplorerPanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Traceability/ExactSourceTarget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Traceability/ExactSourceTarget.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. UIv2 не создаёт альтернативные loader, parser, tool bridge или provider registry; старый WinUI не портируется и остаётся только историческим справочником.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **S03-HWIR-T01.** Сохранить существующие bounded graph projection, directed layout, exact SHA/size gate и выбор уникального node ID.
- [ ] **S03-HWIR-T02.** Довести virtualized hierarchy, kind/port/clock filters, table fallback и object neighborhood на крупных проектах до проверенного UIv2 сценария.
- [ ] **S03-HWIR-T03.** Усовершенствовать 10k узлов: поиск/fit/zoom/pan, отмена layout, viewport budget и visual recycling без работы в Render.
- [ ] **S03-HWIR-T04.** Добавить typed artifact-tab state с независимым viewport/focus и split сравнения двух открытых graph artifacts.
- [ ] **S03-HWIR-T05.** Источник по F12 показывать только при unique digest-bound source-map и exact node, а RTL jump оставить disabled без backend relation.
- [ ] **S03-HWIR-T06.** Показать Graphviz только как optional existing approved host handoff, export с меткой visualization-not-proof.
- [ ] **S03-HWIR-T07.** Пройти native 884/10k-node, duplicate IDs, wrong digest, stale и keyboard/UIA/HiDPI QA.
- [x] **S03-HWIR-T08 (partial).** Пропустить сохранённый `UiLanguage` в HWIR и локализовать базовые режимы, поиск, масштаб, область, фокус и фильтры; graph identities, producer labels/diagnostics остаются verbatim. Smoke покрывает RU/EN и passthrough. Остальные подписи Inspector/иерархии/пустых состояний, native locale/Narrator и UIA проверка остаются открытыми.

## 4. План поставки отдельными PR

1. **UIv2 inventory + contracts:** проверить текущие API, состояния и producer contracts; составить матрицу «есть / partial / blocked», зафиксировать owner. Исторические заметки старого UI не являются задачей модернизации. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 6. Подтверждённый прогресс 23.11.2026

Добавлена частичная локализация UI chrome HWIR через `HwirUiStrings` и сохранённую настройку языка: режимы, поиск, масштаб, scope/focus, фильтры и фиксированные подписи Inspector. UIv2 smoke PASS: 1041 проверка; Release x64 UIv2 build PASS: 83 предупреждения, 0 ошибок. Наиболее свежая локальная synthetic 10k projection запись в smoke: p95 33,58 ms за 8 запусков, retained memory delta 1 894 544 bytes; это test-only результат и не native GUI acceptance. Native zoom/pan/focus/cancellation, UIA/Narrator, DPI, real HybridCPU graph и producer-owned semantic cross-probe — NotRun/Blocked как указано выше.

## 5. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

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

## HWIR-02 · Direct bounded graph-window navigation

The current filtered graph reports its window count and accepts a one-based
window number. A 10k-node scope can jump directly to its last window. An
out-of-range or malformed number leaves the current projection in place. The
jump field is bound to the displayed window, and stale or replaced captures
cannot issue a jump. Buttons and Page Up/Down use the same bounded navigation.
Two active smoke assertions cover first/last navigation and invalid input.
Native keyboard, UIA, and large-graph performance acceptance remain open.

## HWIR-03 · Fixed graph viewport

The native graph region clips its canvas to the measured viewport, including
when a graph window is taller than the document pane. The backdrop, input
region and structural status stay fixed while the canvas pans. Fit uses the
measured dimensions and supports a scale below 25% for tall or wide slices.
Two smoke assertions cover compact fan-out fit and the subsequent wheel zoom.
Native pointer, resize, split pane and DPI acceptance remain open.

## Компактный обзор плотных окон HWIR

Если в одном слое больше 12 узлов, Graph показывает сетку. Выбор карточки открывает инспектор и показывает её связи внутри окна. Show all window edges включает все связи этого окна, а Focus node ограничивает просмотр окрестностью узла. Для длинных имён карточка сохраняет начало и конец имени. Полные сведения доступны в подсказке и инспекторе.

На Windows проверены первое окно HybridCPU stage-aware fault winner с 56 узлами, выбор узла и показ рёбер. Smoke проверяет компоновку, сохранение идентичности и направления рёбер. Полная приёмка DPI и Narrator остаётся NotRun.
## S03 graph capture exact manifest membership · 2026-11-25

`HwirGraphCapture.Inspect` now rejects a graph artifact when its ID is shared across artifact kinds, absent from the accepted manifest, duplicated in the manifest, or not an exact manifest record with matching declared SHA/size. This shared gate protects HWIR, comparison, analytics and F12 consumers. UIv2 pure smoke passed **1,112**; dispatch-v7 ConsumerE2E **21/21**; Release x64 UIv2 build **0 errors / 63 warnings**. Native UI and accessibility acceptance remain `NotRun`.
