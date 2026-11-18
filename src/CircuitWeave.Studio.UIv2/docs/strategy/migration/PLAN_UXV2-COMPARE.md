# UXV2-COMPARE · Independent Publication Comparison UX15 — план переноса и закрытия UX-фазы

**Приоритет:** P0. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Structural delta ≠ semantic equivalence, qualified evidence или PPA causality.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/Comparison/ComparisonPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Comparison/ComparisonPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Comparison/ComparisonProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Comparison/ComparisonProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchDocuments.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchDocuments.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/EngineeringAnalyticsPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Comparison/ComparisonScope.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Comparison/ComparisonScope.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Application/StudioRoot.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Shell/DocumentTabHost.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/DocumentTabHost.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-COMPARE-T01.** Добавить самостоятельный Comparison Workspace с двумя независимо принятыми read-only snapshots и явной Pin Primary/Browse Secondary/Validate.
- [ ] **UXV2-COMPARE-T02.** Оба выбора используют существующий StudioWorkspaceLoader, отдельные cancellable tickets; отказ и stale не заменяют сохранённую пару.
- [ ] **UXV2-COMPARE-T03.** Вернуть side-by-side provenance cards, counts node/edge/artifact, exact SHA and source-map scope, Swap/Reset.
- [ ] **UXV2-COMPARE-T04.** Перенести фильтры Added/Removed/Changed/Ambiguous/Unmapped, bounded paged delta table и UI-derived labels.
- [ ] **UXV2-COMPARE-T05.** Единственный paired navigation только при accepted unique source-map identity с совместимым source SHA; никакой связи по одинаковым именам.
- [ ] **UXV2-COMPARE-T06.** Добавить read-only SV/MLIR decoded code compare, per-side selected object and independent focus; physical comparable только с matched corner/constraints/units.
- [ ] **UXV2-COMPARE-T07.** Тестировать wrong manifest, 1:N mapping, digest divergence, stale watcher, cancellation race, >10k pages и native UIA.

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

[PROMPT_10-COMPARE-REVIEW.md](prompts/PROMPT_10-COMPARE-REVIEW.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_10-COMPARE-REVIEW.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.


## Source increment · independent inventory comparison (Draft PR, 18.11.2026)

**Status: Partial source implementation; CI NotRun until a workflow has executed steps.**
The initial UIv2 slice uses the existing StudioRoot and ReadOnlyProjectGateway
with a distinct ProjectLoadGate for secondary. Its new WorkbenchView.Comparison
route is reached through **Project → Compare publications · read-only**, the
existing TabView and Quick Open; ProjectPicker.PickAsync chooses only an
explicit studio.project.json. Current root admission is pinned only after
success; secondary admission is independent. Pin, Swap and Reset retain
immutable sessions, including during failed/cancelled secondary load. Root
replacement makes a former pinned primary visibly *historical*.

ComparisonProjection produces bounded per-side artifact ID, declared SHA-256
and byte length summaries, graph counts and arithmetic deltas; no node, edge,
source-map or artifact Changed/Added/Removed pairing is claimed. An exact
graph byte-coincidence label requires the **same project, artifact ID,
inspected declared SHA and size** on both sides; even this cannot authorize
object navigation. Digest-unbound content is explicitly Unqualified. A
privacy-reviewed Markdown preview excludes all manifest/absolute paths, raw
code, tool logs and notes. Copy requires a second deliberate action, writes
only to clipboard and never to publication or filesystem.

| Task | Current source status | Next gate |
|---|---|---|
| T01 / T02 | Partial: independent admission, separate cancellation, retained pins | stale watcher / refresh races on native Windows |
| T03 | Partial: independent provenance, counts, digest, Swap/Reset | richer source-map scope and larger viewport |
| T04 | Partial: bounded inventory rows and count deltas | owner-qualified row correspondence/filters, paging |
| T05 / T06 | Blocked: no accepted cross-snapshot unique relation or PPA tuple | producer contracts and future UI PR |
| T07 | 3 targeted smoke assertions added, **NotRun**: Actions jobs had zero steps (Infrastructure/Unknown) | genuine fixtures, Windows keyboard/UIA/Narrator/DPI |

**Not implemented:** any disk export, persistent notes/bookmarks, semantic
equivalence, paired node navigation, or EDA execution. Unknown/NotRun is
not a PASS. Native release acceptance remains separate.

## COMPARE-01 · Unmapped inventory paging

The existing Comparison Workspace displays a side filter and pages of up to 24
artifact rows for independently admitted publications within the existing
12,000-item per-side budget. Changing side resets the page. A replaced or
swapped inventory cannot reuse an old page cursor. The redacted clipboard
preview remains limited to the first 24 entries per side.

T04 remains Partial. Added/Removed/Changed/Ambiguous and paired navigation
require producer-owned, admitted cross-snapshot correspondence. Wrong SHA or
size never grants digest-bound status. Build, smoke and native QA remain
NotRun until execution evidence is available.
