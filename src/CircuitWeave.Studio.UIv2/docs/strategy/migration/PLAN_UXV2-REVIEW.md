# UXV2-REVIEW · Review Bookmarks и Safe Report Export UX19 — план переноса и закрытия UX-фазы

**Приоритет:** P2. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Ни review, ни пользовательские notes не повышают confidence hardware evidence.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/WorkbenchDocuments.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchDocuments.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchLayoutStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchLayoutStore.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/TraceabilityExplorer.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityExplorer.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/VerificationDashboard.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/VerificationDashboard.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [refactoring/UX19-review-workspace.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/refactoring/UX19-review-workspace.md) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Review/ReviewBookmark.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Review/ReviewBookmark.cs) | Актуальный компонент / архитектурная точка интеграции |
| [State/ArtifactDocumentIdentity.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/ArtifactDocumentIdentity.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/VerificationWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/VerificationWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-REVIEW-T01.** Это новое направление по UX19 roadmap, не заявлять готовый old Review Workspace если его не было.
- [ ] **UXV2-REVIEW-T02.** Добавить user-created review session с exact project/revision/artifact SHA/selected object без модификации публикации.
- [ ] **UXV2-REVIEW-T03.** Сделать bounded bookmarks, curated findings и local notes в отдельном UI-only store с sanitization/privacy.
- [ ] **UXV2-REVIEW-T04.** Показывать orphaned/stale annotations после смены публикации, не пытаться открыть чужой path или подменить SHA.
- [ ] **UXV2-REVIEW-T05.** Генерировать preview summary с точным provenance и видимым UNQUALIFIED/NOT SIGNOFF disclaimer.
- [ ] **UXV2-REVIEW-T06.** Перед export Markdown/JSON дать явный user consent и preview sensitive absolute paths, code, tool logs, license/IP.
- [ ] **UXV2-REVIEW-T07.** Выполнять collision-safe write только через выбранный локальный Save Picker, cancellation must not write a file.
- [ ] **UXV2-REVIEW-T08.** Проверить malicious notes, wrong project, symlink path, export denial, leakage, UIA/accessibility.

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


## Adjacent COMPARE preview slice (18.11.2026 · Draft PR)

**UXV2-REVIEW is still Planned / Partial reference only.**
The adjacent independent comparison page offers an explicit redacted
Markdown **preview** and a separate **Copy reviewed preview** action.
Reports are labeled UNQUALIFIED · UI REVIEW ONLY · NOT PROOF/SIGNOFF.
No paths, code, user notes or logs enter that preview; project IDs/digests
are visibly disclosed before the clipboard action. There is no Save Picker,
disk export, publication writer, local review note store or automatic writing.

| Review task | Status |
|---|---|
| T01 | Existing minimal ReviewBookmark stays unchanged |
| T02–T04 | Blocked / not implemented: versioned local user-only annotations, SHA orphan detection |
| T05 | Partial: comparison inventory summary preview, not a Review Session |
| T06 | Partial: privacy warning and opt-in clipboard; no arbitrary selected excerpts |
| T07 | Not implemented: safe new-file-only picker/export remains a separate PR |
| T08 | NotRun: malicious annotations/path/symlink tests and native UIA gate |

The next P2 PR must design a bounded versioned store under local user scope,
never the producer manifest, and reject orphaned project/revision/artifact SHA.
Do not repurpose the old WorkbenchLayoutStore as a trusted hardware record.


## REVIEW-01 · Session-local comparison bookmarks

T02–T04 partial. Artifact rows in Comparison can be bookmarked with an optional
local note. Each bookmark requires one exact inspected artifact with matching
SHA-256 and declared size in an admitted comparison pin. The exact session and
revision determine whether a saved bookmark is pinned or orphaned. Swapping
pins preserves the bookmark, while removing or replacing a pin leaves it
visible as orphaned. The view keeps up to eight notes of 400 characters in
memory. Disk persistence, selected-object findings and file export remain
open. The existing comparison clipboard preview excludes these notes.

Three smoke assertions cover pin replacement, digest/size refusal and note
bounds. Windows build, smoke and native acceptance require execution evidence.
