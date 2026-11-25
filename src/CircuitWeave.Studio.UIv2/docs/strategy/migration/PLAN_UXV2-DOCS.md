# UXV2-DOCS · Artifact Tabs, split, focus и keyboard UX — план развития и закрытия UX-фазы

> Миграционный материал. Для текущей точки входа, действий и приёмки используйте [STATUS](../../../../../docs/current/STATUS.md), [действующий контракт инструментов](../../../../../docs/architecture/PROVIDERS.md) и [задачи владельцев](../../../../../docs/current/BLOCKERS.md). Приведённые ниже чеки относятся к своему снимку, окружению и входам.

**Приоритет:** P0. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Развивать только `CircuitWeave.Studio.UIv2` по его действующим контрактам и пользовательским сценариям; старый `CircuitWeave.Studio.WinUI` исключён из дальнейшей модернизации. Оставшиеся ссылки на старую оболочку — архивный контекст, не план портирования. Наличие исходного кода не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Artifact tabs не превращаются в hardware claims; никаких автоматических relation по displayName.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Navigation/DocumentWorkspace.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Navigation/DocumentWorkspace.cs) | Актуальный компонент / архитектурная точка интеграции |
| [State/ArtifactDocumentIdentity.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/ArtifactDocumentIdentity.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Shell/DocumentTabHost.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/DocumentTabHost.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Shell/ShellPalettePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/ShellPalettePanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Commands/CommandPaletteIndex.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Commands/CommandPaletteIndex.cs) | Актуальный компонент / архитектурная точка интеграции |
| [State/UiLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. UIv2 не создаёт альтернативные loader, parser, tool bridge или provider registry; старый WinUI не портируется и остаётся только историческим справочником.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-DOCS-T01.** Сохранить уже внедрённые stage tabs/MRU/Back/Forward/Ctrl+P/Shift+P; не делать второй keyboard router.
- [ ] **UXV2-DOCS-T02.** Перенести full document key projectId/revision/artifactId/sha256/viewKind/selection с проверкой unique admitted artifact.
- [ ] **UXV2-DOCS-T03.** Добавить разные artifact tabs в общем TabView, pin/reorder/favorites и guards на stale/duplicate SHA, закрытие с MRU focus fallback.
- [ ] **UXV2-DOCS-T04.** Реализовать split-view с двумя независимо прокручиваемыми документами и независимым selection, без implicit cross-probe.
- [x] **UXV2-DOCS-T05a.** Реализовать bounded UI-only Save/Restore layout и exact artifact tabs с повторным admission artifact SHA/identity в текущей сессии; команды явные, автоматического восстановления при старте нет.
- [ ] **UXV2-DOCS-T05b.** Добавить, если требуется UX-контрактом, persistence stage/document MRU и историю навигации; отдельно провести native restart, ACL/reparse и отказ записи acceptance. Сохранённые подсказки не являются admission или разрешением.
- [ ] **UXV2-DOCS-T06.** Добавить deterministic focus restoration, Ctrl+Tab/MRU, command palette/Quick Open без tool execution; F12 лишь после unique exact source-map.
- [ ] **UXV2-DOCS-T07.** Тестировать lost focus, keyboard collisions, project A→B, refused reload, wrong SHA, popup cancellation, UIA/Narrator/DPI.

## 4. План поставки отдельными PR

1. **UIv2 inventory + contracts:** проверить текущие UIv2 API/state и producer contract; составить матрицу «есть / partial / blocked», зафиксировать владельца. Старый WinUI остаётся историческим справочником и не входит в план модернизации. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Проверка восстановления после смены revision (23.11.2026):** pure smoke теперь сериализует captured exact artifact-tab hints, создаёт новый `DocumentWorkspace` epoch и проверяет повторный admission текущим session с теми же SHA, artifact IDs и view kinds, включая порядок, pin, active и secondary. Неверный SHA и отсутствующий artifact отказывают целиком и не оставляют табов старой revision. Это contract-level evidence; native restart, focus и UIA/Narrator acceptance остаются `NotRun`.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 5. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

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
[artifact tab implementation ledger](PLAN_UXV2-DOCS.md).
No producer/ToolBridge/evidence authority was added; source presence is not
Windows build PASS.

23.11.2026 current workspace: bounded layout/artifact Save/Restore remains
explicit through the View menu and re-admits every exact artifact against the
currently accepted session. Reset currently resets the in-memory workspace;
the saved profile remains available to a later explicit Restore. Preference
settings are saved on Finish, and tool profiles are passively inspected from
the selected profile. Native restart, ACL, UIA/Narrator and keyboard acceptance
remain NotRun. See UXV2-DOCS-T05a/T05b for the split backlog.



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

### DOCS-02 · Document switcher content host (P0)

The native TabView owns the tab headers and selection. Its auto-sized row is
separate from the star-sized document body, so selecting a header cannot
replace the active body with an inactive placeholder while the model updates.
The accepted document model maps indices to stage or exact artifact identity.
The active body is keyed by that identity, and split keeps a separate secondary
body. Native drag/remount guards remain in place.

The smoke entry point covers mixed strip index resolution and stage activation
from an active artifact. Windows acceptance should reproduce the reported click
path between two stages and an exact artifact, then repeat using Ctrl+Tab,
close, drag and split. Verify the content below the strip, selected header and
keyboard focus after each switch. The limited local native observations are
recorded below; full Windows acceptance remains open.

### DOCS-02 · Native partial pass (23.11.2026)

On the current local Release x64 UIv2, opened the repository HybridCPU sample
through its explicit Overview action. Native UIA showed a non-empty Sources
editor, then a non-empty Bindings & IP matrix after stage navigation. With the
split open, Ctrl+Tab selected Bindings & IP while the secondary Project Overview
remained visible; Ctrl+W closed Bindings and returned the primary document to
Sources without clearing the secondary content. The visible tab strip and body
matched after these operations. This is one local pass at the current display
geometry using the sample fixture. Native drag/reorder, exact artifact tabs,
revision replacement, lost-focus restoration, UIA/Narrator semantics, High
Contrast, DPI and resize acceptance remain NotRun. The full DOCS-02 gate remains
open.

### Exact artifact tabs · native revision pass (23.11.2026)

Opened the existing `hybridcpu-multiplyword` candidate through the explicit
publication picker; no producer or EDA process was launched. Its five
manifest-declared artifacts had SHA-256 and byte length pins (independently
checked against the files before this UI pass). Opened exact `hwir` and
`source-map` documents. UIA exposed each tab's own artifact ID, kind, SHA-256
and inspected byte count (HWIR 11,657 bytes; source-map 6,938 bytes). Ctrl+Tab
switched primary/secondary identity between them; Ctrl+W closed the active tab
and retained the other exact tab. Loading the repository sample as Snapshot 2
removed the old revision's artifact tabs and left only Project Overview; no
automatic re-admission occurred.

The exact-tab shell and revision reset behaved consistently, but its generic
viewer returned `NoData` for decoded HWIR/SourceMap content. This is an explicit
content-viewer gap, not a failed artifact admission and not a reason to show
project-wide content in its place. Native pointer reorder was attempted but no
reorder was confirmed, so drag/reorder remains NotRun. This bounded candidate is
StructuralOnly and does not prove equivalence. Other native focus, DPI,
Narrator/UIA, High Contrast, and resize gates remain open.

### Exact artifact tabs · bounded text preview (23.11.2026)

Superseding the earlier `NoData` observation for the allowlisted text formats:
the rebuilt Release x64 UIv2 reopened the same candidate through the normal
picker and opened `scalar-mlir`. The native artifact tab showed kind `Mlir`,
artifact ID, pinned SHA-256, 1,053 inspected bytes, the bounded UTF-8 preview
notice, and actual read-only payload text. This confirms the exact viewer can
read and display a pinned supported text artifact in the native app.

The reader is limited to 256 KiB, checks the admitted artifact identity and
manifest pins, reopens the manifest-relative path through
`StudioSecureArtifactReader`, and fails closed on stale/missing/mismatched,
oversize, invalid UTF-8, or unsupported data. UIv2 smoke covers those cases
(PASS, 891 checks); Release x64 UIv2 build passed (84 warnings, 0 errors).
Native confirmation here covers `scalar-mlir` only. HWIR and SourceMap payload
previews, failure states in the native UI, and drag/reorder remain NotRun. This
preview is not verification evidence or permission to execute the artifact.

**Build follow-up:** the first full Release x64 UIv2 rebuild was blocked because
the native test window still held runtime DLLs. After closing that window, the
rebuild passed with 84 warnings and 0 errors. It exposed a nullable hook
dependency warning in `ArtifactDocumentPanel`; that warning was fixed by using
a stable non-null dependency sentinel. A fresh UIv2 Release rebuild then passed
with 83 warnings and 0 errors; the 82 remaining warnings are elsewhere in the
project and are outside this text-preview change.

### DOCS-02 · Stage split lifecycle follow-up (23.11.2026)

Code review confirmed that the previous split selection lived outside
`DocumentWorkspace`; closing or reactivating its secondary stage and accepting
a replacement snapshot could leave stale split state. Stage split ownership is
now in `DocumentWorkspace`: activation/close clears a matching secondary,
replacement snapshots clear the split, and shell transitions normalize an
invalid secondary. Smoke covers selection, close/reopen without split
resurrection, and new-snapshot clearing of stage and exact-artifact state
(UIv2 pure smoke: 963 checks; Release x64 UIv2 build: 83 warnings, 0 errors).

Native UIA spot check on the repository sample showed Overview and the captured
read-only `AddWordSample.cs` in independent primary/secondary panes. Closing
Sources removed the secondary pane; reopening Sources did not resurrect it.
This confirms only that local split lifecycle path. Native revision replacement,
artifact-tab focus recovery, drag/reorder, full Ctrl+Tab/close/split paths,
UIA/Narrator semantics, High Contrast, DPI, resize, and minimum-window behavior
remain NotRun; DOCS-02 and the overall native acceptance gate remain open.

### DOCS-02 · Current-window keyboard switch/close spot check (23.11.2026)

On the already-running local UIv2 Debug window, explicitly opened the bundled
HybridCPU example. Navigated Sources → HWIR → RTL through the stage explorer;
each selected tab matched its visible stage body. Ctrl+Tab returned to the
most-recent HWIR document, and Ctrl+W closed it and displayed RTL again. The
focused control after close was RTL's search field, a live control in the
selected document. The sample remains `NOT VERIFIED` and this interaction did
not invoke producer or EDA tools.

This confirms only those stage-tab selection and keyboard close transitions in
the current Debug window. It does not test exact artifact tab focus, split
keyboard traversal, drag/reorder, focus after a failed publication replacement,
or UIA/Narrator semantics; those remain NotRun, as do DPI and High Contrast.

### DOCS-02 · Exact artifact focus follow-up (23.11.2026)

The pinned `hybridcpu-golden-addword-raw` candidate was admitted through the
normal picker despite a zero-byte `.studio-publish.lock`; a read-only exclusive
open confirmed that no process held the lock, and every artifact SHA/length pin
matched before admission. UIv2 showed exact `hwir` and `scalar-mlir` tabs with
their own artifact IDs, kinds, SHA-256 values and byte counts, and rendered the
pinned UTF-8 text. This candidate remains StructuralOnly / NOT VERIFIED.

Native observation confirmed exact `hwir` admission and display: UIA showed the
separate `hwir · HardwareIr` tab, its manifest SHA-256 and 8,864 inspected
bytes; the rendered text was pinned and read-only. After opening that exact
artifact, UIA still reported focus on the root pane. The selected-header focus
request therefore remains an open defect. `DocumentTabHost` now delays focus
through two dispatcher turns, invalidates stale queued requests, tries the
TabView before its selected item, and queues one retry from a mount-only handler
after the first window activation (which can overwrite startup focus). The
handler unsubscribes after the first activation, so later app restores do not
steal focus. At that historical revision, the host used WinUI
`FocusManager.TryFocusAsync` and then fell back to the selected TabViewItem or
TabView. Native UIA re-check of that build reported root-pane focus both at
startup and after opening an exact `native-run-provenance` tab (its own ID,
SHA-256 and 3,225 inspected bytes were visible; that kind's decoded payload
correctly showed NoData). The later implementation below removes this fallback;
the historical native observation does not validate the current focus code.
Debug x64 build passed (84 warnings, 0 errors) and UIv2 pure smoke passed (999
checks). Exact-tab focus, keyboard navigation, Narrator/UIA semantics, High
Contrast and DPI remain open. A pointer reorder was attempted but no new order
was confirmed; drag/reorder remains NotRun.

### DOCS-02 · Focus lifecycle experiment (23.11.2026)

The latest source replaces the mount-only `Activated` subscription with
Reactor's `UseIsActive` hook, retains a pending focus request across inactive
startup, and retries once when the selected TabViewItem enters the loaded
visual tree. Selection identity excludes publication revision so background
revision changes alone do not move focus away from an editor. Pending Loaded
handlers are detached when a newer request supersedes them. Release x64 UIv2
build passed (84 warnings, 0 errors); pure UIv2 smoke passed (1000 checks).

A native observation of the intermediate activation-aware build still showed
the root pane focused at startup. The subsequent exact-tab transition could not
be exercised: Windows automation reported active user input in the target
window and blocked the click. Therefore this final Loaded-aware revision has
not received native focus confirmation, and DOCS-02 remains open. The exact
artifact, restore-after-revision, keyboard traversal, split, drag/reorder,
Narrator/UIA, High Contrast and DPI gates remain NotRun.

### DOCS-02 · Native focus recheck (23.11.2026)

The final Release x64 build was checked with the repository sample at 1426×746.
At startup UIA reported the root pane focused. Stage navigation to Sources
showed the matching read-only source body and focused its symbol search field.
Ctrl+Tab to Overview showed the correct body but returned focus to the root pane;
Ctrl+Tab back to Sources focused its search field. Thus stage content switching
works for this sample, while startup and Overview focus recovery are still
incorrect. The publication picker opened and was cancelled without changing the
accepted sample. A single process snapshot showed no direct Studio child or
scanned EDA process; it is not a continuous process audit. This supersedes the
previous note that the Loaded-aware build had no native observation, but it does
not close DOCS-02: exact artifact tabs, revision restore, split keyboard traversal,
drag/reorder, Narrator/UIA, High Contrast, DPI, and full keyboard/focus acceptance
remain open.

### DOCS-02 · Focus target follow-up (23.11.2026)

Current source now treats `TryFocusAsync.Succeeded` as target eligibility only:
`DocumentTabHost` checks `FocusManager.GetFocusedElement` and clears its pending
request only when actual focus is within the selected header. It no longer falls
back to the generic TabView/root pane; stage tabs defer focus ownership to their
page. `ProjectOverviewPage` declares an explicit action focus target, and
`ArtifactDocumentPanel` declares its bounded exact-artifact ScrollViewer target
with identity/revision scoping. These are implementation facts, not proof that
native focus moved. A native AX snapshot of the rebuilt Release process still
showed the root pane on Overview, so the Overview target hook has not resolved
the UIA-reported focus state. That window did not exercise an exact artifact;
exact-artifact focus on this revision is therefore **NotRun**. Header-versus-content
focus, exact-tab revision restore, split traversal,
drag/reorder, keyboard coverage, UIA/Narrator, High Contrast and DPI remain open.

### Stage 8 explicit Yosys experiment · 2026-11-25

Physical Overview now offers an explicit Run/Cancel workflow for the exact accepted RTL candidate when its top and pinned isolated WSL runtime are available. It reports generic cell count and byte/tool/runtime/output identity; the result stays `StructuralOnly`, with area/PPA, independent verification and producer lineage `NotRun`/`Unmapped`. UIv2 pure smoke passed 1,119 checks and the Debug x64 apphost opened the sample. Two native UI runs completed with stable output identities. A cancel click on this fast workload did not prove in-flight cancellation; accessibility, high contrast and DPI also remain `NotRun`. The product host adversarial boundary matrix is still required. See [Stage 8 evidence](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#studio-host-integration-iteration--2026-11-25).

### Stage 8 explicit Yosys experiment · 2026-11-25

Physical Overview now contains a user-requested Run/Cancel workflow for the exact accepted RTL candidate when its top and pinned isolated WSL runtime are available. It reports generic cell count and byte/tool/runtime/output identity; the result stays `StructuralOnly`, with area/PPA, independent verification and producer lineage `NotRun`/`Unmapped`. The UI project compiles. Native sample open, run, repeat and cancel interaction, accessibility, high contrast, and DPI are `NotRun`; the product host adversarial boundary matrix is also still required. See [Stage 8 evidence](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#studio-host-integration-iteration--2026-11-25).

### DOCS-02 · Current Overview focus verification (23.11.2026)

The input-observation gate was corrected after source review found that its
listeners were installed only after two dispatcher turns. Current
`ProjectOverviewPage` attaches them and captures the generation baseline before
dispatch; late attachment, a missing baseline, an intervening input generation,
or a changed XamlRoot fails closed. UIv2 pure smoke passed 1031 checks and the
Release x64 UIv2 project build passed with 83 warnings and 0 errors. On that
fresh binary, Windows UI Automation's `AutomationElement.FocusedElement`
reported the startup publication action as a focused Button. The computer-use
accessibility summary still reports the containing pane; this discrepancy is
specific to that summary and is not evidence that the button lacks keyboard
focus. Native confirmation after opening a sample, Ctrl+Tab return, early-input
cancellation, exact-artifact focus/revision restore, split traversal, reorder,
Narrator, High Contrast and DPI remain NotRun. DOCS-02 and QA-01 stay open.

### UXV2 DOCS · Stage 8 Yosys cancellation evidence

Product-host CLI отменяет активный analysis invocation: probe получил `Cancelled` без JSON и оставил чистые процессы/temp staging. Native UI Cancel всё ещё `NotRun`; UI cancellation feedback остаётся открытой проверкой. Generic Yosys результат остаётся structural-only. См. [boundary recheck](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#in-flight-host-cancellation-follow-up--2026-11-25).

### Stage 8 follow-up plan · Yosys iCE40 mapping

The sample has an isolated manual Yosys HX-family synthesis observation. Do not expose it as a UI action until the 269-file Yosys techlib tree, `yosys-abc`, `libbz2`, shell mapping and their transitive runtime are captured in the exact Studio profile snapshot and one-run staging; output must be shown as HX-family mapped cell counts with package/constraints absent. Then add an explicit Run/Cancel action and verify native repeat/cancel. Product-host outside include from the broad AppContainer-ACL Windows hosts file now refuses with Yosys' exact include-open error; remaining race/resource/cleanup probes stay open.

### Stage 8 experimental HX output copy · 2026-11-25

Physical Design includes an explicit HX-family mapping action; use “mapped cell count” and call out that no device/package utilization or physical area is available. Keep `StructuralOnly`, `Unmapped`, and `NotRun` labels visible. [Sample procedure and exact pins](../../../../../samples/HybridCPU/RTL-EXPERIMENT.md).
