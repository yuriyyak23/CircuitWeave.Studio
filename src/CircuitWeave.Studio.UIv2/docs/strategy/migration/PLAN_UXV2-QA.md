# UXV2-QA · Native Accessibility, Perf и Visual Regression UX18 — план переноса и закрытия UX-фазы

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
