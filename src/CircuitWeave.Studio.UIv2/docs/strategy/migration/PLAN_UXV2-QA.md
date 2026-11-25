# UXV2-QA · Native Accessibility, Perf и Visual Regression UX18 — план переноса и закрытия UX-фазы

> Миграционный материал. Для текущей точки входа, действий и приёмки используйте [STATUS](../../../../../docs/current/STATUS.md), [действующий контракт инструментов](../../../../../docs/architecture/PROVIDERS.md) и [задачи владельцев](../../../../../docs/current/BLOCKERS.md). Приведённые ниже чеки относятся к своему снимку, окружению и входам.

**Native source-rich overview route check · 2026-11-24:** Opened Core assist-reservation manifest SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC` in a separate current Release x64 UIv2 window. UIA exposed enabled `Просмотреть опубликованный SystemVerilog` and `Проверить предварительный просмотр VCD` routes. The window title retained `STRUCTURAL ONLY — NOT VERIFIED`. This is a native overview/route check only; the RTL and VCD content views, tool actions, Narrator, High Contrast, DPI and keyboard/focus acceptance were not completed here. No known external-tool process was running.

**Native no-waveform state on exact Core publication · 2026-11-24:** Read the current UIA tree of the Release x64 UIv2 app opened with Core dispatch-v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`. Simulation → Waveforms reported `No admitted waveform` and directed the user to open a publication containing VCD; it did not imply that simulation ran. The app remained `STRUCTURAL ONLY — NOT VERIFIED`; the live process inventory contained no known EDA tools. This confirms the native empty-VCD path for this exact publication only. Keyboard/focus acceptance was not completed in this observation; UIA/Narrator, High Contrast and DPI remain `NotRun`.

**Приоритет:** P0. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Развивать и принимать только `CircuitWeave.Studio.UIv2` по его контрактам. `CircuitWeave.Studio.WinUI` исключён пользователем из дальнейшей модернизации; ссылки на него в smoke source links или историческом контексте не являются областью разработки. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Synthetic QA не подтверждает правильность hardware или реальную performance до измерений.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Qa/ScenarioCatalog.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Qa/ScenarioCatalog.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Accessibility/AccessibleLabels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Accessibility/AccessibleLabels.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Performance/ViewportBudget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Performance/ViewportBudget.cs) | Актуальный компонент / архитектурная точка интеграции |
| [DesignSystem/UiTokens.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/DesignSystem/UiTokens.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-QA-T01.** Перенести UX18 developer-only synthetic QA Lab, а не фиктивный hardware benchmark; добавить view-local fixture matrix.
- [ ] **UXV2-QA-T02.** Адаптировать сценарии screenshots, screenshot baseline compare, DPI/HighContrast/theme/font/density и Narrator/UIA для UIv2.
- [ ] **UXV2-QA-T03.** Покрыть NoProject→real producer accepted→stale/wrongSHA/cancel→tabs/split→all eight stages и optional tool inventory.
- [ ] **UXV2-QA-T04.** Измерять FPS/latency/p95 memory/viewport recycling на 10/100/884/10k nodes, 20k VCD signals и тысячи source rows.
- [ ] **UXV2-QA-T05.** Проверять native focus restoration, keyboard collisions, UIAutomation names, contrast, tooltip, screen-reader and 1366×768/1440×900.
- [ ] **UXV2-QA-T06.** Зафиксировать отсутствие новых EDA child processes на render/navigation; approval harness отдельно.
- [ ] **UXV2-QA-T07.** Публиковать артефакты CI and results как PASS/FAIL/NotRun, не утверждать успешный smoke по наличию C# fixtures.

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

## P1 small increment: CI evidence truthfulness (proposed Draft PR, 18.11.2026)

**Implemented in proposed branch, not yet merged:** `Qa/CiEvidenceGate` (test-only CI observation classifier), one targeted assertion in existing UIv2 Smoke; [implementation/QA ledger](PLAN_UXV2-QA.md). No new UI route or automation harness; no changes to immutable-session admission.

**T07 — Partial:** normalized PASS / FAIL / NotRun / InfrastructureUnknown for observed build+smoke steps. Actual evidence must still be fetched from GitHub; source-only tests and job conclusion without steps cannot be reported as PASS. Historical runs `44199854545` / `44196216267`: GitHub failure, job step arrays empty, logs 404 → Infrastructure/Unknown. New branch CI NotRun until jobs execute.

**T01/T04 — Deferred:** old DEBUG-only `Ux18QaLab` and `Ux13ViewportProbe` remain design references, not ported runtime features. A future optional UIv2 developer lab may use bounded *TEST-ONLY* 0/100/10k fixture rows, never live EDA or asserted hardware/performance evidence. **T02/T03/T05/T06 — Deferred:** one shared Windows native release gate with 1366×768 / 1440×900, DPI 100/125/150/200, keyboard/TabView, UIA/Narrator, real High Contrast, negative project SHA/stale/cancel, and zero ambient EDA processes. Real screenshot baseline approval/p95 requires the actual Windows host.

**Mini manual QA:** happy = explicitly open a real admitted publication and navigate Overview/stage without EDA; negative = cancel picker or wrong-SHA publication cannot change accepted snapshot. Both **NotRun** for this proposal. Release native QA is separate from PR creation.

## QA-01 · Smoke project source dependencies

The existing UIv2 smoke project compiles its checks through the SDK default
source glob. Its curated links missed required pure UIv2 bindings, artifact
layout and RTL projection source files. Link those dependencies explicitly
and reference the existing Schematic project used by RTL netlist checks.
The test entry point and runtime projects are untouched. On 23.11.2026 the
workflow command sequence was run locally on Windows against the current
uncommitted tree: `dotnet restore CircuitWeave.Studio.UIv2.slnx` PASS;
Release x64 solution build PASS (83 warnings, 0 errors); UIv2 contract smoke
PASS (872 checks); WorkspaceReload smoke PASS; WorkspaceSecurity smoke PASS
(symbolic-link fixture skipped because privilege was unavailable); Studio
integration smoke PASS; repository-sample ConsumerE2E PASS (9 checks). This is
local evidence for the current working tree, not hosted CI for a pinned commit.
Native UIA/Narrator, High Contrast, DPI/resize, drag/reorder and complete
keyboard/focus acceptance remain NotRun.

**Follow-up 23.11.2026:** after the bounded exact-artifact text preview change,
the UIv2 smoke passed 891 checks and Release x64 project build passed with 0
errors. A subsequent S01 localization slice was followed by UIv2 smoke PASS
(912 checks) and Release x64 project rebuild PASS (83 warnings, 0 errors).
The rebuild also closed the UI process first after an initial attempt was
blocked by that process holding runtime DLLs. These targeted checks remain
narrower than the workflow sequence above:
WorkspaceReload, WorkspaceSecurity, Studio integration and ConsumerE2E were not
rerun after that change. A read-only hosted-CI check found `gh` unavailable and
unauthenticated GitHub API 404 for both run `44325647503` and the latest-runs
endpoint; hosted CI is therefore Unknown, not independently confirmed as failed
or passed. Native acceptance is unchanged and remains NotRun.

**QA-01 follow-up 23.11.2026:** after the S01 solution-preview/localization
changes, the full local Windows workflow sequence was rerun against the current
uncommitted tree: restore PASS; Release x64 solution build PASS (83 warnings,
0 errors); UIv2 pure-contract smoke PASS (956 checks); WorkspaceReload PASS;
WorkspaceSecurity PASS with the symbolic-link fixture skipped for missing
privilege; Studio integration PASS; repository ConsumerE2E PASS (9 checks).
This closes the local command sequence only. A read-only CI audit confirmed
that `gh` is unavailable and GitHub API, workflow, and run endpoints return
404, while the workflow file has local uncommitted changes. Hosted status,
logs, and hosted step visibility are therefore unavailable/unverified, not a
confirmed failure or pass.

The current Release UIv2 was opened natively and the explicit repository
HybridCPU sample action loaded the `NOT VERIFIED` / `StructuralOnly` fixture.
UIA exposed the read-only captured C# document and localized Sources summary;
Ctrl+Tab moved Overview → Sources and back with matching visible content. A
process snapshot during this interaction found no EDA process and no child
process under Studio. This is a bounded native spot check, not a process
monitoring gate. It was performed in the available 1466×913 window capture;
1366×768/1440×900, 100–200% DPI, keyboard coverage beyond Ctrl+Tab, drag/reorder,
focus recovery, Narrator, High Contrast, and visual regression remain NotRun.
The visible shell still mixes English labels with Russian content. No system
display/accessibility settings were changed.

**Post-SET-08 regression run 23.11.2026:** the entire local workflow was run
again after the Settings draft reconciliation fix: restore PASS; Release x64
solution build PASS (83 warnings, 0 errors); UIv2 smoke PASS (957);
WorkspaceReload PASS; WorkspaceSecurity PASS (symbolic-link privilege skip);
Studio integration PASS; ConsumerE2E PASS (9). Hosted CI and the native gates
above remain unchanged and unverified.

**QA-01 follow-up 23.11.2026 — post split lifecycle and Settings localization:**
current uncommitted tree passed `dotnet restore CircuitWeave.Studio.UIv2.slnx`,
Release x64 solution build (83 warnings, 0 errors), UIv2 pure-contract smoke
(967 checks), WorkspaceReload smoke, WorkspaceSecurity smoke, Studio integration
smoke and repository-sample ConsumerE2E (9 checks). The WorkspaceSecurity
symbolic-link fixture was skipped because the Windows privilege was unavailable;
junction, hard-link and directory replacement checks passed. Local native split
spot check confirms Overview and captured read-only Sources coexist, close of
Sources removes secondary state, and reopening Sources does not resurrect split.
This local workflow pass supersedes earlier smoke counts only. It is not hosted
CI or release qualification. UIA/Narrator, High Contrast, 1366×768/1440×900,
DPI 100–200%, full keyboard/focus, drag/reorder, visual regression and continuous
child-process observation remain NotRun. Hosted CI remains Unknown/unavailable.

**QA-01 targeted BASE follow-up 23.11.2026:** after resize-handle localization,
UIv2 pure-contract smoke passed 970 checks and direct UIv2 Release x64 project
build passed (83 warnings, 0 errors). Native UIA on the rebuilt binary exposed
Russian Explorer resize-handle AutomationName and Russian keyboard HelpText;
this did not exercise a pointer/keyboard resize or layout restore. Workspace
Reload/Security/Studio integration/ConsumerE2E were not rerun after this narrow
slice; their latest full workflow evidence is the preceding 967-check run.
Hosted CI, display matrix and Narrator/High Contrast remain NotRun/Unknown.

**QA-01 targeted WELCOME follow-up 23.11.2026:** Release x64 UIv2 build and
publish passed; UIv2 pure-contract smoke passed 972 checks. The 15-file
HybridCPU fixture and all 10 manifest artifact paths were present in build and
publish output. Native source and published executables both opened the sample
through the explicit Overview action and normal loader, displaying
`NOT VERIFIED`/StructuralOnly. The UI action calls the normal project loader;
this check did not monitor OS processes. This is a sample-path spot check, not
full QA or release qualification. Hosted CI, process monitoring, DPI, Narrator,
High Contrast and broader keyboard/focus remain NotRun/Unknown.

**QA-01 targeted BASE minimum-window follow-up 23.11.2026:** Release x64
UIv2 build passed (83 warnings, 0 errors); pure-contract smoke passed 972
checks before the minimum was raised. The startup now uses OS-selected
initial dimensions and Reactor `WindowSpec` minimum 680×360 DIP. The native
Win32 `SetWindowPos` negative test at 96 DPI requested 500×250 pixels and
observed 680×360 pixels, confirming the current clamp on this machine. Native
visual inspection at that size showed the narrow toolbar and Overview. Native
UIA exposed Document/Project/Inspector/Output controls; selecting Project
showed Explorer, and widening to 1200 pixels restored the saved side-by-side
Explorer. Compact Overview rows below 760 DIP exposed Artifact/Execution/
Evidence/Tool fields across all eight stages on the `NOT VERIFIED` sample.
Minimum-size enforcement and this narrow projection are PASS for one 96-DPI
native spot check. On the rebuilt binary the selected pane control remained
enabled and UIA named it `Текущая панель: Проект`; Project, Inspector and Output
selection showed their corresponding views. Other fixed-width workspaces still
need review. At 200%
scaling the minimum is
about 1360×720 physical pixels before non-client chrome, making validation at
1366×768 particularly important. The DPI matrix, 1440×900 layouts, keyboard
resizing, layout restore, Narrator and High Contrast remain NotRun. No system
display settings changed.

**QA-01 targeted BASE Tool Center compact-layout follow-up 23.11.2026:**
Tool Center command buttons and pinned-tool/catalog rows now switch to a
stacked presentation below 760 DIP. Pure smoke passed for compact, wide,
threshold and non-finite width cases; current total is 978 checks. Release x64
UIv2 build passed with 0 errors and 84 warnings. No native compact Tool Center
layout, DPI, UIA/Narrator or High Contrast acceptance was performed; those gates
remain NotRun.

**QA-01 targeted BASE Bindings/Compare/Sources follow-up 23.11.2026:** below
760 DIP, Bindings shows stacked contract cards and vertical filters; Compare
stacks controls and independent publication cards; Sources switches between
the captured editor and the Symbols/Projects outline. Release x64 UIv2 build
passed with 84 warnings and 0 errors; pure-contract smoke passed 987 checks.
`git diff --check` passed. This is code/projection evidence only: native compact
UIA, keyboard/focus, display sizes, DPI 100–200%, Narrator, High Contrast, and
complete current-tree workflow/hosted CI remain NotRun or Unknown.

**QA-01 targeted BASE Simulation follow-up 23.11.2026:** below 760 DIP the
existing Signals control switches between the full-width signal browser and
waveform. Signal search/scope/page/pin state persists; wide side-by-side view,
bounded paging, cancellation, SHA checks, and no-launch viewer policy are
unchanged. Release x64 UIv2 build passed with 84 warnings and 0 errors; pure
smoke passed 990 checks. Native narrow UIA, keyboard/focus, DPI, Narrator and
High Contrast have not been run.

**Native launch follow-up 23.11.2026:** the current Release x64 executable
opened the HybridCPU Studio examples project; the title and Overview reported
`NOT VERIFIED` / `Structural only`. At a narrow window size the shell selector
switched Project → Document, and the Bindings workspace rendered. UI Automation
exposed the exact sample binding and truthful `Blocked / PRODUCER_BLOCKED` and
`Unqualified` states. No resolver, producer, EDA tool, or viewer was launched.
A first capture was black, while a later capture rendered correctly; the first
frame is treated as inconclusive capture timing, not a confirmed product defect.
This is a narrow local spot check only. Full native acceptance remains NotRun:
100–200% DPI, 1366×768/1440×900, resize and minimum-size behavior, keyboard and
focus, UIA roles/values, Narrator, High Contrast, all compact workspaces and
process monitoring for prohibited implicit launches. Hosted CI remains
Unknown because the workflow run and logs were not accessible; current-tree
full workflow tests beyond the focused UIv2 build/smoke are NotRun.

**QA-01 follow-up 23.11.2026 — current local workflow:** restore, Release x64 solution build (84 warnings/0 errors), UIv2 pure-contract smoke (990), WorkspaceReload, WorkspaceSecurity, Studio integration and repository-sample ConsumerE2E (9) all passed. WorkspaceSecurity skipped only the symbolic-link fixture because the Windows privilege was unavailable; junction/hard-link/directory-replacement checks passed. After the workflow run, a focused Settings passive-diagnostic localization change was validated with UIv2 smoke PASS (993) and Release x64 UIv2 project build PASS (84 warnings/0 errors); dependent workflow smoke was not rerun after this small UI localization slice. This is local evidence, not hosted CI/native or release qualification. Hosted CI is Unknown/unavailable; native DPI/accessibility/process gates remain NotRun.

**QA-01 follow-up 23.11.2026 — opt-in stale notice:** the current local tree
passed restore, Release x64 solution build (84 warnings, 0 errors), UIv2 smoke
(999), WorkspaceReload, WorkspaceSecurity, Studio integration, and repository
ConsumerE2E (9). WorkspaceSecurity skipped only the symbolic-link fixture for
missing Windows privilege; other listed checks passed. UIv2 watch-policy smoke
covers default-off and stale callback scoping to accepted session, revision,
manifest path and watcher generation. Shared WorkspaceReload smoke exercises
manifest pointer notifications after a write/rename burst. Native enable/change/stale/reopen-cancel is spot-checked at default DPI in
the follow-up below; forced watcher overflow, broader accessibility/DPI and
continuous process monitoring remain NotRun. Hosted CI is unavailable and
remains Unknown; this is not release qualification.

**Native WELCOME-04 acceptance increment 23.11.2026:** Release UIv2 launched with a temporary copy of the repository fixture. UIA confirmed default-off; after explicit opt-in and a whitespace-only manifest update, the same `Snapshot 1` remained and the Overview became stale with guided actions disabled. Explicit re-open presented the standard picker; cancelling preserved stale/last-good state. No producer, EDA or viewer launch was seen in the post-interaction process snapshot (no direct Studio child and none of the scanned EDA process names). This is a one-host/default-DPI spot check, not a continuous process audit or forced-overflow/DPI/accessibility gate.

**QA-01 current-tree workflow 23.11.2026:** reran the exact root workflow commands against local HEAD `13bf533474f043d861063945c2f7f77cb559e1c0` and its uncommitted working tree. Root restore and Release x64 UIv2 solution build passed (84 warnings, 0 errors); UIv2 pure smoke passed 1008; WorkspaceReload passed; WorkspaceSecurity passed with only the Windows symbolic-link privilege fixture skipped; Studio integration passed; repository ConsumerE2E passed 9 checks. This is local evidence for this working tree. The branch is one commit ahead of `origin/master` and contains uncommitted changes; `gh` is unavailable and the public Actions page/API did not expose a run (404), so hosted status/logs for this exact state are Unknown. Native window/UIA/Narrator, DPI, High Contrast, full keyboard/focus, drag/reorder and continuous child-process monitoring remain NotRun. No release qualification is claimed.

**Native focus recheck 23.11.2026 — current Release x64:** launched the rebuilt UIv2 with the explicit repository HybridCPU sample (`NOT VERIFIED`). At startup UIA reported the root pane focused. Opening Sources via the stage explorer showed the accepted, read-only captured C# document and focused the Symbols search field. `Ctrl+Tab` selected Overview and showed its content, but focus returned to the root pane; another `Ctrl+Tab` selected Sources and restored its search field focus. This confirms stage content selection and one usable Sources focus path, while root focus remains after startup and on Overview. The publication picker opened and was cancelled without changing the accepted sample. Capture was 1426×746; DPI and accessibility modes were not identified or changed. One process snapshot showed no direct Studio child and no scanned EDA process name; this is not continuous monitoring. Exact artifact tabs, revision restoration, drag/reorder, Narrator, High Contrast, DPI and full native acceptance remain NotRun.

**QA-01 / DOCS-02 focus follow-up 23.11.2026:** inspected the running Release x64
process after the current binary was written. Its native AX snapshot still
reported the root pane focused on Overview, despite the new explicit Overview
focus target. This confirms the UIA-reported Overview focus issue persists; it
does not establish whether a visual keyboard cue is present. The window did not
open an exact artifact, so the new `ArtifactDocumentPanel` hook is **NotRun**.
Exact-artifact focus, revision recovery, split/reorder, full keyboard,
UIA/Narrator, High Contrast and DPI are **NotRun**. Keep this separate from
local build/smoke evidence; no release or accessibility qualification is
implied.

**QA-01 current-tree workflow rerun 23.11.2026:** reran the exact steps from `.github/workflows/ui-v2-windows.yml` on HEAD `13bf533474f043d861063945c2f7f77cb559e1c0` plus the existing uncommitted worktree. The running UIv2 process was closed through its window before build. `dotnet restore CircuitWeave.Studio.UIv2.slnx` passed; Release x64 solution build passed with 0 warnings and 0 errors; `UIv2.Smoke` passed 1009 checks; `WorkspaceReload.Smoke` passed; `WorkspaceSecurity.Smoke` passed with the Windows symbolic-link fixture skipped because the privilege was unavailable (junction, hard-link and directory-replacement checks passed); Studio integration smoke passed; repository-sample ConsumerE2E passed 9 checks. This is local workflow evidence for a dirty tree, not hosted CI or release qualification. `global.json` and `ui-v2-windows.yml` both pin SDK 11.0.100. Hosted CI for these uncommitted changes remains Unknown: local HEAD is one commit ahead of `origin/master`, `gh` is unavailable, and unauthenticated Actions API returned 404. Native UIA still reports root-pane focus on Overview in the rebuilt Release process; exact-artifact focus, full keyboard, split/reorder, Narrator, High Contrast, DPI and continuous process monitoring remain NotRun.

**QA-01 native follow-up 23.11.2026 — same rebuilt Release x64:** launched the output after the successful workflow build. Startup displayed the explicit Open-publication action with a visible keyboard focus outline while AX reported the root pane. The explicit repository HybridCPU test-project action opened through its normal loader as `NOT VERIFIED` / `Structural only`; Overview's Watch button also had a visible focus outline while AX again reported the root pane. Sources displayed the captured read-only `AddWordSample.cs` and AX focused its Symbols search field; `Ctrl+Tab` returned to Overview with AX root-pane focus. This confirms the visual keyboard cue and UIA focus report disagree on Overview; no Narrator run was made. An attempt to continue into the pinned exact-artifact fixture was stopped when the app reported ongoing user input; that fixture and its focus remain NotRun. This spot check did not change display/DPI/accessibility settings and is not full native acceptance.

**QA-01 Overview focus retry increment 23.11.2026:** added selected-route state, a generation-scoped focus request, XamlRoot key/pointer input tracking, a single retry while focus remains unclaimed, and pure policy coverage. UIv2 smoke passed 1024 checks; isolated Release x64 build passed with 84 warnings and 0 errors. Native test on that exact isolated build opened the repository sample as `NOT VERIFIED`, navigated Sources → Overview with `Ctrl+Tab`, and still reported UIA focus on the pane; a subsequent `Tab` focused the left stage-navigation buttons rather than the Overview action. On initial startup the action showed a visible focus outline while UIA still reported the pane. Thus the bounded source change does not close the native UIA focus defect; investigate the Reactor/WinUI focus provider and page activation lifecycle before claiming recovery. Narrator, High Contrast, DPI and full keyboard acceptance remain NotRun.

**QA-01 focus gate correction 23.11.2026:** code review found that the prior guard treated any non-target descendant of Overview (including generic scroll/pane containers) as user-owned focus and could skip `Button.Focus()` before trying. The guard now allows generic containers while retaining protection for tab-stop controls and the XamlRoot input-generation cancellation. A second review finding resets the remembered focus identity on deselection, so returning to the same project/revision can request focus again. UIv2 smoke remains PASS (1024); isolated Release x64 build after these corrections passed (84 warnings, 0 errors). Native test on that exact build opened the explicit HybridCPU sample through its UI action, correctly marked `NOT VERIFIED` / `Structural only`; however UIA still reported the root pane after load and after Tab. This correction therefore remains unconfirmed against native focus and QA-01 stays open. Resolve the visual cue/UIA discrepancy with a targeted focus trace or native accessibility inspection before changing more focus policy. Producer and EDA processes were not launched by the sample action.

**UIv2 sample-path persistence observation 23.11.2026:** explicit open of the repository HybridCPU sample in the isolated native UIv2 build wrote its validated sample path into `UiUserPreferences.Recent`. The current preferences hash is `030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE` (baseline before this native sample action was `50DFD38AAA87F8184EEF9CB4DCF945798C7A453E997446CAC406BFF460CA2AF8`). Inspection shows Language=Russian, Theme=Light, Density=Compact, ReducedMotion=false, and the original local tools ProfilePath are preserved; Recent now contains the temporary isolated-build sample paths. This confirms that the explicit sample loader updates local recent hints; it does not test Settings Finish/restart persistence. The paths remain untrusted hints and are revalidated on reopen.

**Separate native sample/profile recheck later on 23.11.2026:** do not combine its preference hashes or sample location with the preceding historical run. This Release x64 pass began with SHA `030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`, opened the app-local Release sample (not the repository sample), observed SHA `F32FAC91216A14F1E6713FBC1F2B1562F552AAF324B7D7E730B9F7FA1C382BE5` after Recent was updated, then closed the app and restored the original bytes; final SHA again matched `030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`. See [WELCOME-06](PLAN_UXV2-WELCOME.md), [TOOLS-05](PLAN_UXV2-TOOLS.md), and the [Studio refactoring plan](../../../../../docs/roadmap/Studio_Refactoring_Plan.md). The sample remains untrusted and `NOT VERIFIED`; this does not qualify producer output or continuous no-launch monitoring.

**QA-01 Overview focus lifecycle correction 23.11.2026:** the temporary native trace showed listener setup could run before the selected Overview target had a loaded `XamlRoot`; `inputAtRequest` then remained unset and the later request cancelled before `Button.Focus()`. Input listeners now attach/rebaseline immediately before the bounded focus attempt, after the target is loaded; the gate only preserves an interactive focus already inside Overview. On an isolated Release x64 build, the trace confirmed `FocusResult=True` and `FocusManager.GetFocusedElement` resolving to the target Button on startup, sample load, and `Ctrl+Tab` return from Sources. Native screenshots showed the focus cue on Watch after return; a subsequent Tab moved to the first Overview action. UIv2 pure smoke passed 1024; final non-instrumented Release x64 build passed (84 warnings, 0 errors). The CUA accessibility tree still reported the containing pane instead of the focused Button, so native UIA/Narrator acceptance is not closed and requires independent verification. Temporary diagnostic instrumentation was removed from source. The sample remains explicitly `NOT VERIFIED` / `Structural only`; no producer or EDA process was launched.

**QA-01 native inspector attempt 23.11.2026:** Windows SDK Inspect was present
at `<local root>\Windows Kits\10\bin\10.0.26100.0\x64\inspect.exe`,
but its UIAccess window was at a higher integrity level than the CUA helper;
the helper could not control its target-selection/focus-tracking UI. The SDK
`VisualUIAVerifyNative.exe` also could not start its verification workflow
because registration of global hotkey Ctrl+Shift+F5 failed. No independent
Inspect/UIAVerify result was obtained. Treat native UIA/Narrator and the
Overview visual-cue versus AX-focus discrepancy as **NotRun / unresolved**;
the helper's pane-only AX snapshot is not evidence of a product defect.

**QA-01 native Settings Cancel 23.11.2026:** on the isolated Release x64 build,
staged Dark while saved Theme was Light in Settings step 2/6 and pressed Cancel.
The wizard closed to Overview; preferences SHA-256 remained exactly
`030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`.
This confirms the Cancel discard path for Theme only. Other fields and UIA /
Narrator acceptance remain open.

**QA-01 bounded target-readiness retry 23.11.2026:** code review found that the
Overview focus effect stopped immediately when its action `ElementRef` was null;
only a found-but-unloaded Button received a Loaded retry. Input listeners are now
attached using the page ScrollViewer's `XamlRoot` when the action ref is not yet
available, and a single bounded target-readiness retry uses the same selected
route, active window, generation, unchanged-input and attempt-limit gates. Pure
UIv2 smoke passed 1029 checks; Release x64 UIv2 project build passed with 83
warnings and 0 errors. This is a lifecycle improvement based on source review,
not evidence that it resolves the native pane-vs-button AX discrepancy. Native
UIA/Narrator, keyboard, DPI and High Contrast remain NotRun; no focus defect is
closed by this change alone.

**QA-01 focus observation gap correction 23.11.2026:** review found that the
input listeners were attached only after two dispatcher turns, leaving an
unobserved interval where user input could be missed and later focus restoration
could steal focus. `ProjectOverviewPage` now subscribes to the XamlRoot content
before scheduling any dispatcher work, captures the input-generation baseline
there, and refuses automatic focus if the listener was late or its root changed.
Pure UIv2 smoke passed 1031 checks (including late/missing/lost-observation
negative cases); Release x64 UIv2 project build passed (83 warnings, 0 errors).
On that freshly built binary, Windows `AutomationElement.FocusedElement`
reported the startup target `Открыть проверенный манифест проекта Studio` as a
`ControlType.Button` with `HasKeyboardFocus=true`. The computer-use tree still
reported the containing pane, so that provider view is not a reliable focused
element query. This confirms initial focus only; the explicit sample-open,
Ctrl+Tab return, early-input cancellation, exact-artifact tabs and revision
recovery were not exercised on this build. Narrator, full keyboard, DPI and
High Contrast remain NotRun; QA-01/DOCS-02 stay open.


**Launch checkpoint 23.11.2026:** UIv2 native window title confirmed the MultiplyWord publication; clean archive plus local launch changes opened the sample via a path with spaces. This does not qualify keyboard, UIA/Narrator, High Contrast, DPI or GUI last-good. See [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**Native follow-up 23.11.2026 — stage-aware publication:** the current local Core artifact `stage-aware-fault-winner-studio-v4` was opened directly in Release UIv2. UIA exposed the project Overview and all eight stages; the published RTL preview was indexed and paginated, and the HWIR view reported StructuralOnly/Unqualified with 1,010 nodes across 19 bounded windows. `Ctrl+Tab` from HWIR search switched to the RTL tab and placed UIA focus in RTL search. This is partial native evidence only. Full keyboard traversal, focus restoration, Narrator, High Contrast, DPI, GUI last-good and child-process monitoring remain NotRun. File-only ConsumerE2E for this publication passed 14 assertions; its evidence and exact limitations are in the [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**Native last-good follow-up 23.11.2026:** in Release UIv2, opening a temporary malformed manifest after accepting the Core stage-aware publication left its identity visible as `STALE · previous accepted snapshot`, disabled stage actions and blocked stale RTL text. Reopening the original publication through the UI returned Snapshot 2 to `Validated publication bytes · Structural only · NOT VERIFIED`. This confirms the visible malformed-manifest retention/recovery path; cancellation, watcher races, full artifact-view coverage and process monitoring remain NotRun. Full trace and observed messages: [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**Keyboard follow-up 23.11.2026:** from the RTL search field, `Ctrl+Shift+Tab` returned to Overview. A generic pane remained the reported UIA focus although the screenshot showed a focus outline on Verification; pressing `Enter` opened Verification and UIA then reported focus in the evidence-matrix search field. The view correctly exposed absent independent evidence as `NotRun`. This validates one reverse-switch and keyboard activation path; full Tab/reverse traversal and Narrator remain NotRun. See [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

High Contrast remains NotRun: the system shortcut could not be activated through the available keyboard input bridge, and no accessibility setting was changed. Current-user registry flags/scheme are recorded in the checkpoint as context, not as native appearance acceptance evidence.

**Latest available Core publication 23.11.2026:** reran the explicit MultiplyWord ConsumerE2E mode against Core `integration-20261123/multiplyword-clean-baseline-e0fdfde/studio.project.json`; all 15 checks passed. Opened the same file in Release UIv2: Overview showed the exact project, HWIR showed 14 nodes / 25 edges and StructuralOnly/Unqualified, and source/RTL/formal/VCD remained absent. The manifest belongs to clean Core `9d0b4b9` + Bridge `e0fdfde`, not current dirty Core HEAD. Current-producer E2E stays blocked until the Core owner publishes from a declared exact revision/tree state and supplies manifest SHA and root; the dirty Core V3 path currently refuses before CWR3/studio publication. Exact hashes, timestamp, status and unblock condition: [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**High Contrast follow-up 23.11.2026:** Windows Settings initially showed `Нет`; the built-in `Сумерки` scheme was applied and its changed palette was visible. Both UIv2 windows were minimized and the computer-use host could not restore them, so app rendering in High Contrast is **NotRun**. Applied `Нет` to restore the original system appearance. The earlier shortcut-only note above is superseded by this attempt; no Narrator/DPI run is implied.

**ConsumerE2E repeat 23.11.2026:** on Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` plus the current dirty tree, reran both locally available publications. MultiplyWord passed 15 assertions; stage-aware fault-winner passed 14, including exact identity, StructuralOnly, candidate RTL remaining unevidenced/unexecuted, missing formal, and stale/missing admission projections. File-only loader checks; no GUI, EDA, current-dirty-Core publication, or hosted CI claim.

**Native Stage 8 publication follow-up 24.11.2026:** opened the current Core v7 publication in the Release UIv2 apphost using `--project` and its full path containing spaces. Manifest SHA-256: `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6B3FDB2A6342DB1`. Window title identified the HybridCPU partial scalar dispatch publication as `STRUCTURAL ONLY — NOT VERIFIED`. On Physical Design, UIA exposed `Unsupported · no admitted physical report`; execution/evidence `Unknown`, Yosys netlist `Absent`, constraints/libraries `Unknown`, physical reports and signoff `NotSupported`, and no pinned OpenSTA/OpenROAD/nextpnr target runtime. The UI explicitly described this page as report-only. A process-name snapshot found no nextpnr/OpenROAD/OpenSTA/Yosys/Magic/Netgen/Slang/Icarus/Verilator process; Studio itself remained open. This confirms the same publication opens and fails closed at Stage 8; it does not verify any EDA run or Stage 8 output. `Narrator`, full keyboard/focus, High Contrast, DPI and last-good under GUI error remain **NotRun**. See [Stage 8 publication contract gap](../../../../../docs/implementation/STAGE8_PUBLICATION_CONTRACT_GAP_2026-11-24.md).

**Local verification repeat 23.11.2026:** Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` plus dirty worktree Release x64 UIv2 project build passed with 0 warnings/errors; UIv2 pure smoke passed 1,041 checks; WorkspaceReload passed; WorkspaceSecurity passed with Windows symlink privilege fixture skipped (junction, hard-link and directory replacement passed); both explicit ConsumerE2E modes passed (15 + 14 assertions). Hosted CI for this dirty state remains Unknown. Graph-only p95 44.73 ms/8 runs is not a loader or GUI measurement. See the checkpoint for exact producer revisions and limitations.

**High Contrast UIv2 follow-up 23.11.2026:** on the open stage-aware publication's HWIR tab, Windows `Сумерки` produced visible high-contrast outlines for menu, tabs, controls, graph nodes, and inspector; text remained distinguishable and UIA remained available with focus in the HWIR search field. This closes only the HWIR-page visual spot-check. `Нет` was applied afterward and the original system/UI palette returned. Narrator, DPI, other pages/states, and complete keyboard acceptance remain NotRun. This supersedes the prior statement that app rendering could not be observed.

**Keyboard/UIA repeat 23.11.2026:** with the stage-aware publication open, `Ctrl+Tab` from SystemVerilog selected HWIR and UIA reported the HWIR search field; `Ctrl+Shift+Tab` selected Verification and reported the Evidence Matrix search field. After `Tab` + `Shift+Tab`, the screenshot showed a visible outline on the Verification tab while UIA still named the evidence search field. Route and landing-focus paths are usable, but exact focused-element reporting/traversal remains unresolved. Narrator, full keyboard, DPI and other native modes remain NotRun.

**Display-scale follow-up 23.11.2026:** Windows was 100% at 1920×1080; temporarily applied 125% with the stage-aware Verification view open. Its menu, stage navigator, tabs, evidence controls/card and footer remained visible without clipping in this viewport; UIA retained Verification controls and the Evidence Matrix search focus report. Returned to 100% and confirmed normal layout. This closes only the fixed-resolution 100%/125% spot-check; multi-monitor, resize, all-page and process-awareness checks and Narrator remain NotRun.

**Narrator launch follow-up 23.11.2026:** `Win+Ctrl+Enter` launched Narrator and showed its first-run welcome dialog. After dismissing it, UIv2 returned to stage-aware Verification and UIA exposed the Evidence Matrix search plus the expected `NotRun`/`UNQUALIFIED` state. Narrator was stopped and absence from the running-window list confirmed. This is launch/UIA availability evidence; speech output, announcement order, and screen-reader navigation remain NotRun. See the [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**UIA focus / Sources repeat 23.11.2026:** on Verification, a repeated Tab observation continued to report the Evidence Matrix search field; the screenshot did not provide a clear independent focus target. A later UIA refresh returned the Sources view with the 25,000-entry cap and a 25,157-row tree, but the computer-use bridge reported intervening user input, so the navigation is not attributed to this test. Record only the observed view; keyboard focus and GUI responsiveness stay NotRun pending a controlled repro and separate timing instrumentation. See the [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**Verification repeat 23.11.2026:** current dirty Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` Release x64 build passed (0 warnings/errors); UIv2 pure smoke passed 1,041 checks. ConsumerE2E passed 15 checks for Core's clean-baseline MultiplyWord manifest SHA `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`; this is not a current-dirty-Core publication. No local CI logs or `gh` CLI were available; exact-SHA public Actions API returned 404, so hosted CI remains Unknown. No GUI assertion follows from these runs. Exact command, producer state and scope: [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**Clean-source launcher follow-up 23.11.2026:** archived Studio HEAD plus the current tracked diff and the two required untracked UIv2 graph source files into a temporary path with spaces; verified it had no `bin/obj`, isolated app settings, then launched via the root `Run-CircuitWeave-Studio.cmd --project "<absolute Core studio.project.json path with spaces>"`. The visible UIv2 window showed the exact MultiplyWord publication as Snapshot 1 and `StructuralOnly · NOT VERIFIED`. The VS launch profile statically targets the same UIv2 project; Visual Studio itself was not started. Debug launch build produced 82 warnings and no build failure. Test process exited after closing its own window. This is clean-source/argument-forwarding evidence, not installer acceptance or an exact Git-clean checkout; continuous process monitoring remains NotRun. See the [checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md).

**Physical/focus follow-up 23.11.2026:** on MultiplyWord clean-baseline in Release UIv2, the `СОСТОЯНИЕ АРТЕФАКТА` Physical heading was visibly truncated at 100%; it now wraps and is fully readable. Tab traversal produced a screenshot/UIA mismatch: the visible outline moved across stage buttons while UIA still reported the Evidence Matrix search field. Enter on the visibly focused Physical Design button opened the expected view. This confirms keyboard activation but leaves exact focus reporting and Narrator behavior unresolved. See the implementation checkpoint for build/smoke results. Narrator speech, full tab order, DPI beyond prior spot-checks, and broad High Contrast acceptance remain NotRun.

**Focus repeat 23.11.2026:** a fresh run again showed the CUA UIA summary naming `Search evidence matrix` while Tab/Shift+Tab screenshots alternately showed a black outline on `08 Physical Design`; one further Tab removed the outline. The field itself had no visible outline in these screenshots. This is ambiguous between app focus reporting and the computer-use UIA adapter. Do not infer a focus defect or alter tab order yet. Independent native `AutomationElement.FocusedElement` sampling and Narrator speech capture are still required; these checks are `NotRun`.

**Stage-tab shortcut spot-check 23.11.2026:** on MultiplyWord clean-baseline in Release UIv2, with Overview, Verification and Physical Design open, `Ctrl+Tab` selected Verification, `Ctrl+Shift+Tab` selected Overview, and `Ctrl+W` closed active Physical Design and returned to Overview while Verification stayed open. This is one passing stage-tab path, not full MRU/order behavior. Artifact tabs, split selection/focus/close, resizing and narrow-window acceptance remain `NotRun`.

**Latest-publication native repeat 23.11.2026:** launched the Release x64 apphost with the latest available clean-baseline MultiplyWord `--project` manifest (SHA `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`). Overview showed the exact project, 14 HWIR nodes, no RTL/formal/waveform, and Unknown execution/evidence. Physical Design showed no admitted report, Synthesis netlist Absent, SDC/libraries Unknown, report/signoff NotSupported, and no pinned OpenROAD/OpenSTA. HWIR showed Graphviz disabled because the active profile lacks a pin. No EDA process appeared in the post-check snapshot. The CUA accessibility tree returned the full window; after Tab the screenshot outline and its `focused_element` summary diverged again (Overview root pane vs File/Explorer outline; HWIR search field vs `04 Optimization` outline). Per the prior independent focus audit, this remains adapter/product-attribution unresolved; do not change tab order without a native `AutomationElement.FocusedElement`/Narrator comparison. Physical Design's right inspector also clipped long text in the captured 1426×746 px window; tracked as UIV2-TD-04. High Contrast, display scale, Narrator speech, GUI last-good and broad responsive acceptance remain `NotRun`. Details: [CI/consumer and native acceptance note](../../../../../docs/implementation/CI_CONSUMER_RECHECK_2026-11-23.md) and [technical debt](../../../../../docs/technical-debt/TODO.md).

**Physical keyboard repeat 23.11.2026:** selected the existing Physical Design document tab on the same publication, then pressed Tab twice with a fresh UI Automation tree after each action. The visible focus outline moved to the split-document control and then to the Overview subpage combo box, while the CUA `focused_element` field reported the root pane both times. The page reported `Unsupported` physical artifact, `Unknown` execution/evidence, `Absent` synthesis netlist, `Unknown` SDC/libraries and `NotSupported` reports/signoff; it also explicitly stated that the page reads reports and cannot launch tools, with no OpenROAD/OpenSTA profile pin. The right inspector text was visibly clipped at the same 1426×746 px capture size. This repeats UIV2-TD-02/04 observations; the display scale, independent Windows `AutomationElement.FocusedElement`, Narrator speech, High Contrast, and DPI matrix remain `NotRun`.

**Native Windows UIA focus reconciliation 24.11.2026:** built the current dirty UIv2 source into a unique Release x64 temp output (87 warnings, 0 errors), opened the exact clean-baseline MultiplyWord publication (manifest SHA `441E9FB32D358B36D353CF225B2E08C6EA82B328E9DA7F7DD6443D622212581A`), and independently queried Windows `AutomationElement.FocusedElement`. After focusing `08 Physical Design`, native UIA reported that button; Tab moved focus to the Project Explorer width `Group`, then to the Engineering document `Tab`. `Ctrl+Tab` switched Physical Design to Overview; clicking `08 Physical Design` and pressing Enter returned to Physical Design with the stage button focused. The CUA summary continued to report the root pane, so that summary is not a reliable focused-descendant report on this app; native UIA resolves the earlier product-vs-adapter ambiguity without a tab-order change. The Physical page remained fail-closed (netlist Absent, SDC/libraries Unknown, reports/signoff NotSupported, run/evidence Unknown), and no EDA process was present after closing UIv2. Narrator, Space, selected-state query, visible-focus correlation, High Contrast and DPI remain `NotRun`.

**GTKWave action acceptance 23.11.2026:** UIv2 Simulation now has prepare-only preview and a separate explicit open action, with preview selection scoped to accepted session/revision, unique VCD artifact ID/SHA and inspected profile/runtime identity. Pure UIv2 smoke (1048 checks) and ToolProviders fake-runner smoke (260 assertions) pass; the host preview fixture confirms no runner call before explicit open. This turn did not activate the UI action or launch installed GTKWave. Keyboard-only activation, focus/UIA/Narrator, High Contrast, DPI, cancellation via native UI and real process-tree cleanup remain `NotRun`; see [UI technical debt](../../../../../docs/technical-debt/TODO.md#uiv2-td-05--gtkwave-handoff-in-uiv2-simulation).

**Physical page wrapping correction 23.11.2026:** the fixed-width inspector now lays out labels/values in a constrained grid and wraps bounded report text; prerequisite rows use fixed/fixed/star grid columns so long observations wrap inside their available width. The root CMD launcher opened the exact clean-baseline MultiplyWord publication (SHA `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`). At 1426×746 the empty inspector messages and Signoff evidence recommendation were fully visible after wrapping. No physical report candidates were present, so selected report/candidate details were not checked; display scale was not measured. UIv2 pure smoke passed 1048 checks and the launcher build exited without errors (83 warnings). No EDA process name matched the post-check snapshot. Keyboard focus, UIA/Narrator, High Contrast, selected-report text and full DPI/responsive matrix remain `NotRun`; see [UI technical debt](../../../../../docs/technical-debt/TODO.md#uiv2-td-04--physical-design-inspector-text-clipping).

**Stage 8 keyboard route · 24.11.2026:** a unique Release x64 apphost opened the current Core `shared-scalar-studio` publication through `--project` (manifest SHA `3C7B3305B9340B317BDE00513742081AE03DA636E177077C02C243DF4B104702`). From Overview, Tab reached the Physical requirements button and Space opened Physical Design. A keyboard focus outline was visible on focused buttons, but this CUA session's focus summary remained the root pane; full focus restoration/attribution is not claimed. UIA exposed accurate missing/unqualified Stage 8 state, and an EDA process inventory was empty. The temporary app was closed. Narrator, High Contrast and DPI remain `NotRun`. A follow-up now displays nextpnr package readiness on the Physical overview; pure smoke is 1,066 checks and Release x64 build is 0 errors / 65 warnings, but native visibility of that new line remains `NotRun`.

**Current workspace Release launch · 24.11.2026:** launched `src/CircuitWeave.Studio.UIv2/bin/Release/net11.0-windows10.0.22621.0/win-x64/CircuitWeave.Studio.UIv2.exe` via the app launcher. The current build opened Project Overview and UIA reported “No project” with stages 1–8 in Unknown state. Native open-publication acceptance was **NotRun**: CUA's UIA click reported `coordinate input geometry is unavailable`, and keyboard activation did not produce a file dialog. This is an automation adapter limitation; it does not establish a product interaction failure. The EDA version action was not invoked. No claim is made for current Tool Center action visibility, publication opening, Narrator, High Contrast or DPI.

**Dirty-tree integration/build replay · 2026-11-24:** On Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12` (104 status entries), Release x64 UIv2 built to an isolated temporary output with **0 errors / 64 warnings**. `WorkspaceReload.Smoke` passed; UIv2 pure contract smoke passed **1,072**; ToolProviders/S17 passed **299**; EXT10 passed **91 fake-runner assertions**; EXT13 physical passed **45**; ConsumerE2E passed **20/20** for Core dispatch v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`. This is build/contract/loader evidence only. The active Core inventory has 482 parseable project manifests but no netlist, verification-report or physical-stage artifact; physical execution, native opening in this build, Narrator, High Contrast, DPI and keyboard acceptance remain `NotRun`. No EDA process was launched. Exact owner unlock remains documented in the [External Tools queue](../../../../../docs/roadmap/External_Tools_Integration_Queue.md).

**RTL relation fail-closed correction · 2026-11-24:** Core `studio.source-map/v1` contains no exact RTL artifact ID/SHA, revision, endpoints or lineage. UIv2 therefore keeps every current RTL relation `Unmapped`; a non-empty signal name is shown only as a separate candidate hint on an exact Source→HWIR row, and ambiguous rows suppress the hint. UIv2 smoke passed **1,072 checks**. Release x64 build to an isolated temporary OutDir passed with **0 errors / 64 warnings**. Native UI label rendering and an owner-published exact RTL relation remain `NotRun`.

**Source endpoint clarification · 2026-11-24:** Traceability now distinguishes an inspected SourceMap→graph row from a source-byte relation. Source artifact relation stays `Unmapped` because SourceMap v1 has no captured-source artifact ID/SHA or digest-domain binding; its `SourceIdentityDigest` is labeled opaque. UIv2 pure smoke passes **1,072 checks**. Native rendering/accessibility remains `NotRun`.

**Verification closeout · 2026-11-24:** final UIv2 smoke passed **1,072 checks** and isolated Release x64 build passed **0 errors / 64 warnings** after the source-artifact status/label correction. Native Traceability rendering/accessibility and current producer schema upgrade remain `NotRun`.

**Live Source artifact status verification · 2026-11-24:** UIv2 `--traceability-publication` against dispatch v7 passed **1,080 checks** through the real loader. Results: 8,679 SourceMap→graph published rows, 240 graph-only unmapped rows, 0 ambiguous, 4 positive-span F12 locations; captured-source artifact links remain `Unmapped` and no RTL endpoint rows exist. Native UI rendering and EDA remain `NotRun`.

**Native UIv2 Stage 8 display · 2026-11-24:** Opened Core dispatch v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1` in isolated Release x64 UIv2. Physical Design rendered the correct absent/unknown/not-supported prerequisite states and no run action; no EDA process was launched. This scenario is verified for publication opening/status display. Keyboard/focus, UIA/Narrator, High Contrast and DPI stay `NotRun` as separate acceptance scenarios.

**Native source-rich publication acceptance · 2026-11-24:** UIv2 opened the same Core assist-reservation publication used by ConsumerE2E. Source Workspace displayed captured C# read-only bytes, RTL showed `Candidate · Unqualified · proof NotRun`, and Simulation showed the published VCD with raw ticks/no timescale and independent verification `NotRun`. Physical Design remained fail-closed and no tool was launched. The scenario verifies opening and status projection only; keyboard/focus, UIA/Narrator, High Contrast, DPI and reload/cancellation remain independent `NotRun` cases.

**Physical → Tool Center → keyboard stage navigation · 2026-11-24:** In the running Debug UIv2 window on Core dispatch v7, Physical Design showed synthesis netlist `Absent`, SDC and libraries/corners `Unknown`, reports and signoff `NotSupported`, and execution/evidence `Unknown`. Its Tool Center navigation opened the selected 11-pin nextpnr profile; the explicit fixed `--version` action was visible, while approval remained `NotRun` and no executable ran. From Tool Center, Tab/Enter activated the focused `01 C# Sources` stage button; the source workspace opened and UIA then reported focus in the symbol-search field. Before that activation the CUA focus summary reported only the root pane while screenshots showed the focus ring moving, so this confirms one keyboard route and landing focus but not full UIA focused-descendant reporting or Narrator. High Contrast, DPI, exhaustive keyboard traversal and physical launch remain `NotRun`.

**Current Release `--project` open · 2026-11-24:** Launched the current Release x64 apphost with `--project` and a manifest path containing spaces for Core dispatch v7 (manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`). UIA title showed the exact accepted project and structural-only status; the accessible tree exposed the eight stage buttons and no external tool was invoked. A read-only process inventory found the Studio apphost and zero known EDA processes. The CUA adapter could read the tree, but its element click failed with `coordinate input geometry is unavailable`; keyboard input left focus reported at the root pane, so navigation into Stage 8, descendant-focus accuracy, and keyboard acceptance are `NotRun` for this run. Narrator, High Contrast and DPI remain `NotRun`. This confirms launch argument/path handling and publication opening only, not physical-page acceptance or execution.

**Exact-publication Physical keyboard follow-up · 2026-11-24:** Rebuilt the current dirty Studio source into a unique Release x64 OutDir (0 errors / 64 warnings) and opened dispatch v7 through `--project`, exact manifest SHA `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`. UIA exposed the Physical Design prerequisite tree and accurate absent/unknown/not-supported states. Keyboard Tab reached the Physical Design document tab, split control and subpage combo; Space opened options, Down focused Timing in UIA, and Enter selected it. The Timing empty state accurately described missing SDC/Liberty/netlist/corner inputs. Early focus summary stayed at root while screenshots showed focus outlines; popup focus was attributed to the selected list item. Mark this keyboard path `Pass`, focus-provider parity `Partial`. Narrator, High Contrast, DPI and EDA execution are `NotRun`; no external process was found. Full evidence: [Stage 8 native replay](../../../../../docs/implementation/STAGE8_NATIVE_STATUS_RECHECK_2026-11-24.md#exact-publication-release-replay--2026-11-24).

**Source-rich Physical status replay · 24.11.2026:** Rebuilt dirty Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12` to isolated Release x64 output (0 errors / 65 warnings; apphost SHA-256 `EC74D9E02F5E76E7F61A9B0AD87F36E7927E60B1DD8D1BEF6BBC00F42B1E8E56`) and opened assist-reservation through `--project` (manifest SHA-256 `1EE5A059D1476F9DB23798044F31E88726A1A5CADB33AD321ADB3A5E464AE44C`). The exact project title matched; opening Physical Design showed netlist and structure `Absent`, constraints and libraries `Unknown`, reports/signoff `NotSupported`, and execution/evidence `Unknown`. UIA exposed those states plus the fixed one-use nextpnr `--version` action; it was not activated. Post-check found no known EDA process. Opening and UIA status display `Pass`; keyboard/focus, Narrator, High Contrast and DPI `NotRun`. See [native source-rich replay](../../../../../docs/roadmap/External_Tools_Integration_Queue.md).

**2026-11-25 sample launch follow-up:** Fixed the missing hash/length on the tracked sample's conceptual graph artifact. Exact-byte sample ConsumerE2E assertion added; sample ConsumerE2E **10/10** and UIv2 smoke **1,112**. Re-launched the tracked `HybridCPU Studio examples` profile and verified the integrity warning cleared while trust stayed `StructuralOnly` / `NOT VERIFIED`. Visual Studio F5 remains `NotRun`. [Checkpoint](../../../../../docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md#sample-artifact-pin-correction-and-native-profile-replay--2026-11-25).

### Stage 8 Yosys HX mode validation · 2026-11-25

Product-host CLI repeated HX-family mapping passed and runtime closure is profile-pinned. Native UI click-through and native cancellation of a long-running action remain `NotRun`; next replay should use the sample launcher, explicitly run HX mapping twice, observe result identity/counts, then exercise Cancel with a sufficiently long deterministic input. Broad-ACL outside include refusal passed. File substitution race, aggregate memory/process stress and cleanup-failure injection remain `NotRun`.

### Native HX action and repeat · 2026-11-25

Physical UI action has now been replayed twice through the sample CMD; exact source/tool/runtime/netlist identities and mapped counts match across runs. Mark native page load/action/repeat `Pass`. Native Cancel remains `NotRun` because the computer-use guard detected user activity in the window during the attempt; product-host cancellation remains `Pass`. Do not infer P&R, device utilization, or verified lineage.

### Native Stage 8 nextpnr experiment · 2026-11-25

Supersedes the previous nextpnr `NotRun` UX notes: in the active sample UIv2 session the top field showed `scalar_addw_preview`; Yosys HX was explicitly completed; nextpnr was explicitly run, cancelled once in flight (`Cancelled`, no artifact), then run twice to completion (`CompletedUnqualified`). Result details are below the Yosys block and require scrolling to inspect. Both runs showed exact input/netlist/runtime/tool/empty-PCF identities and matching ASC/report hashes; the UI reported 34/7680 HX8K-candidate `ICESTORM_LC`, 128/256 `SB_IO`, 0 RAM and 0 PLL. This confirms sample page launch, explicit action, repeat, cancellation and visible result. UIA/Narrator, keyboard/focus parity, High Contrast, DPI and automated end-to-end invocation remain separate checks. No clock, board pinout, timing, area/power, signoff or verified producer lineage is inferred.

### Stage 8 experiment capability copy alignment · 2026-11-25

After native nextpnr became a verified sample UI action, Physical Design still described all physical runs as unavailable and ToolRouteCatalog described nextpnr as `--version` only. The page now labels the pinned boardless HX8K experiment available after a matching Yosys HX netlist, while explicitly keeping Python-hook runtime/board constraints unqualified and the producer-bound qualified flow gated. UIv2 smoke covers the route policy and Russian copy; this is UX/status alignment, not a qualification change.

### Fresh native Stage 8 rendering and result · 2026-11-25

The latest isolated Debug x64 apphost opened the sample project/profile, rendered corrected capability copy, and after explicit top selection displayed successful Yosys HX and boardless nextpnr results. See [fresh boundary replay](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#fresh-isolated-uiv2-capability-copy-replay--2026-11-25). Native repeat/Cancel on this binary, UIA/Narrator, exhaustive keyboard/focus, High Contrast, DPI and automated E2E remain separate QA tasks. No timing/physical-area/power/signoff or producer lineage was established.
**Stage 8 current-build result rendering · 2026-11-25:** Shared Yosys/nextpnr result projection has smoke coverage for completed metrics and malformed-receipt fallback (UIv2 smoke 1,123 checks; Debug x64 build 0 errors / 63 warnings). Manual native apphost replay confirmed that project/profile loading stays passive and explicit HX/nextpnr actions render `CompletedUnqualified` with exact pins. Automated UI E2E, current-build repeat/cancel, UIA/Narrator, exhaustive keyboard/focus, High Contrast and DPI remain `NotRun` or partial; see the Stage 8 boundary recheck for exact experiment evidence and safety gaps.
**Stage 8 automated native E2E · 2026-11-25:** `tests/CircuitWeave.Studio.UIv2.NativeE2E` now verifies project/profile passive startup, actual native Physical navigation, explicit HX action/repeat, a cancelled nextpnr action with unavailable artifact hashes, then completed nextpnr/repeat and exact SHA/counts. Latest apphost run passed. Exact command and limits: [boundary recheck](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#automated-native-uiv2-e2e--2026-11-25). Generic Yosys, keyboard/focus, Narrator, High Contrast and DPI remain outside this automated scenario.
**2 GiB product-host stress · 2026-11-25:** ToolProviders smoke ran an actual 12M-bit Yosys elaboration under the normal 2 GiB/process ceiling; bounded allocation refusal, no JSON and temp-stage cleanup passed. WSL aggregate memory remains unlimited by cgroups; keep that resource bound `NotRun` until an aggregate host quota exists. Exact command/result: [boundary note](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#production-2-gib-per-process-yosys-memory-boundary--2026-11-25).

**Process cap/cancel + WSL cgroup lifecycle probe · 2026-11-25:** Product-host `--yosys-wsl-process-cap-probe` refused fork at `RLIMIT_NPROC=64`, left no child in its PID namespace and returned no JSON. `--yosys-wsl-inflight-cancel-probe` observed cancellation after launch, refused staged write/rename/directory substitution and returned no JSON. A separate root→setpriv→nobody feasibility probe saw real 3 GiB/0 swap/64 PID cgroup values, but the helper tools are not pinned in the staged runtime and host cleanup must be separate (bootstrap self-migration returned EIO). These findings do not claim aggregate quota enforcement; see the [boundary note](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#product-host-process-cap-and-in-flight-cancel-replay--2026-11-25).

**Native CMD + cgroup experiment · 2026-11-25:** Re-ran samples/HybridCPU/Open-HybridCPU-UIv2.cmd; the UI loaded HybridCPU Studio examples — NOT VERIFIED, and the accessibility tree exposed Stage 08 Physical Design. Automated UIA E2E on isolated apphost verifies passive startup, explicit/repeated Yosys HX and nextpnr actions, visible identity/counts, cancellation and no-artifact state. Product cgroup-v2 boundary, alias/broad-ACL, substitution, cancellation, process/memory-limit and cleanup-failure probes passed; exact commands/results are in the [boundary record](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#итог-product-wsl-cgroup-v2-и-stage-8-experiment--2026-11-25). This does not cover privileged raw-volume/reparse races or all DPI/contrast/accessibility configurations. Network isolation and the 4 GiB production quota have since been checked; follow up with privileged raw-volume and in-flight reparse cases and keyboard/focus/Narrator QA.

**Namespace and isolation-unavailable checks · 2026-11-25:** The bwrap --unshare-all guest exposed only loopback and had no IPv4 routes; a controller-unavailable injection returned before setpriv/EDA and cleaned the absent group. The direct check and its limits are recorded in the dated Stage 8 boundary note. The production 4 GiB stress is recorded below; continue with privileged raw-volume and in-flight reparse cases and keyboard/focus/Narrator QA.

**Production cgroup OOM · 2026-11-25:** Four concurrent pinned Yosys runs under 2 GiB/process each triggered the production 4 GiB aggregate cgroup, returned Blocked/no JSON, and passed independent cgroup/stage deletion checks. Exact reproducible command is in the [boundary note](../../../../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#production-4-gib-aggregate-quota-stress--2026-11-25). Remaining QA priority: privileged raw-volume and in-flight reparse cases and keyboard/focus/Narrator/DPI/High Contrast.

**Stage 8 runtime mutation follow-up · 2026-11-25:** The explicit Yosys/nextpnr actions now hold digest-checked read-only leases on every staged runtime file for the whole guest lifetime. Native UX and action shape are unchanged; in-flight cancellation probes attempt runtime executable write/rename and directory substitution, reject all changes and return no output artifact. ToolProviders 308 assertions, UIv2 1,123 checks; product HX Yosys and boardless nextpnr repeat pass. Pre-open path/reparse races and privileged raw-volume cases remain NotRun; see the dated boundary record. Keep visual width/wrapping adjustments in deferred technical debt.

**No-follow runtime open · 2026-11-25:** The in-flight Windows junction swap is now deterministic in smoke and rejected by the opened handle's reparse attributes; native handle leases pin staged runtime ancestry and file SHA. Product HX Yosys and nextpnr continue to run and cancel as before. ToolProviders 309 assertions; UIv2 1,123 checks. Ancestor-above-stage/volume alias and privileged raw-volume cases remain NotRun.

**Stage ancestor alias · 2026-11-25:** The Windows host resolves every opened no-follow handle and rejects a mismatch against its expected canonical path. Smoke forces an external junction at the staged parent after path validation; the redirected ordinary directory is refused. ToolProviders 310 assertions; product HX and nextpnr runs pass. UIA replay after this exact edit and ancestors/device/volume/raw-volume cases remain open.

**Native replay status · 2026-11-25:** The preceding note's “UIA replay after this exact edit” is superseded: the current resolved-path build passed the complete native Yosys/nextpnr action, cancel and repeat flow. UIv2 1,123 checks; ToolProviders 310; apphost/E2E builds 0 errors.

**Windows alias + current producer state · 2026-11-26:** An unprivileged SUBST Z: alias and two forced junction races are rejected and cleaned. ToolProviders smoke 311, UIv2 1,123, and current native E2E pass. Core/HardwareBridge current clean HEADs are recorded in the Stage 8 publication-gap note; Core provider remains descriptor-only/NotRun, so experiment lineage stays Unmapped. Raw-volume test was NotRun because additional fixed volumes have no mount point.

**Sample CMD native UIA · 2026-11-26:** The UIA harness now runs the actual Open-HybridCPU-UIv2.cmd, attaches to the spawned apphost, and verifies passive start/no WSL, explicit/repeated Yosys HX, nextpnr Cancel/no artifact, and completed/repeated nextpnr. Exact command is in samples/HybridCPU/README.md. Full pass; wrapper and app exited.

**Volume/device alias refusal · 2026-11-26:** Yosys path probe rejected the actual C: Volume GUID alias and \\.\PhysicalDrive0 before the process runner; WSL process set unchanged. Raw-volume I/O itself remains NotRun due missing volume mount points.

**SKY130 HD area action UX · 2026-11-26:** Physical Design exposes an explicit localized SKY130 HD Liberty area action only when the optional pinned library is present. Result projection shows source/Yosys/runtime/Liberty/stat SHA pins, 0.25 °C / 1.80 V typical corner, 982.192 µm² pre-placement area, and timing/power/P&R/signoff NotRun with lineage Unmapped. Starting any Yosys mode clears an old nextpnr result. UIv2 pure smoke passes 1,125 checks; actual sample CMD NativeE2E passed explicit/repeated area actions plus the existing HX/nextpnr repeat/cancel path.

**OpenROAD place probe UX gap · 2026-11-26:** The pinned manual sample script now proves a reproducible OpenROAD floorplan/place probe, but UIv2 does not expose it. Keep it a separate explicit action if integrated: display the arbitrary die/core assumptions, exact Yosys/OpenROAD/runtime/collateral pins, mapped area and placement counts, and state `NotRun` for SDC/timing/routing/power/signoff. Add cancel, repeated-run, absent-distro, pin-mismatch, and no-implicit-launch UIA cases before marking it available. The current Yosys UI action remains the user-facing RTL analysis path.
