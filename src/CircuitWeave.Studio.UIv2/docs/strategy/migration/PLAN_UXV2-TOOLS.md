# UXV2-TOOLS · Safe Tool Capability Inspector UX11 — план переноса и закрытия UX-фазы

> Миграционный материал. Для текущей точки входа, действий и приёмки используйте [STATUS](../../../../../docs/current/STATUS.md), [действующий контракт инструментов](../../../../../docs/architecture/PROVIDERS.md) и [задачи владельцев](../../../../../docs/current/BLOCKERS.md). Приведённые ниже чеки относятся к своему снимку, окружению и входам.

**Host action regression and CI lookup · 2026-11-24:** On dirty Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12`, ToolProviders/S17 passed **307 assertions** and EXT10 passed **91 fake-host assertions**, covering exact RTL input, explicit one-use approval, cancellation, stale revision, output bounds and cleanup. No EDA process ran; one symlink negative skipped because the host lacks link privilege. Remote CI is `NotRun`: no `gh` CLI is installed, and the Actions page fetch returned 404. This is unavailable evidence, not a green or failing CI result. Native UI/action behavior remains `NotRun`.

**RTL disabled-state guidance · 2026-11-24:** On Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12` (working tree already dirty), shared RTL readiness reports that tool actions are serialized while an action is active, distinguishes profile loading, and leaves pin/artifact guidance for ready state. `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release` passed **1,097 checks**. `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore` passed **0 errors / 64 warnings**; `git diff --check` passed (Git reported existing LF→CRLF notices). Native UI and EDA execution were not run. This is status clarity only; external-tool gate and Stage 8 dependencies remain open.

**RTL cross-tool concurrency correction · 2026-11-24:** Found that Icarus readiness included all three RTL action busy states, while Verible readiness and its immediate callback guards omitted an active Icarus run. UIv2 now derives one shared RTL busy state and refuses lint/format callbacks while any Icarus compile-only request is active, including before the next render updates button state. Smoke covers the idle positive case and each active-tool negative, plus Icarus closure during profile loading, workspace switch and stale revision. UIv2 pure smoke passed **1,096 checks**; isolated Release x64 build passed **0 errors / 64 warnings**. No external tool was launched. This validates serialization policy; native action execution/cancellation and Stage 8 remain open.

**Native source-rich route availability · 2026-11-24:** Started a separate Release x64 UIv2 window with the exact Core `assist-reservation-v1` manifest SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC`. Native UIA overview showed enabled routes for published SystemVerilog and VCD preview, alongside the structural-only/unverified title. This checks route availability on the accepted publication, not RTL/VCD rendering or tool output; no Verible, Icarus, simulation or physical action was activated. No known external-tool process was running. Actual tool actions remain subject to the separate one-use user gesture and host gate.

**Native RTL actions on Core publication · 2026-11-24:** UIv2 opened assist-reservation manifest SHA `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC`; RTL inspector showed exact artifact `assist-reservation-rtl`, rev 1, 63,811 bytes, SHA `d0320d2f56102dc11b2a1ffd94e0a1c7f9cf85a060c6c9c25a1d5b789ce7b9ec`, with Source span/mapping `Unmapped`. Selecting the 11-pin local profile (SHA `0DE956DD7F9A354066E33B78ACB02FE76EFF2C73780F0B7CBB8B54480104239E`) and passively inspecting the exact Verible lint/format and Icarus pins made their existing explicit actions available. No action was invoked and no EDA process ran. Native UI action execution, Narrator/UIA, High Contrast, DPI and cancellation remain `NotRun`; no physical inputs or lineage are available.

**Source-rich consumer replay · 2026-11-24:** Core assist-reservation manifest SHA `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC` passed generic ConsumerE2E **20/20** with candidate RTL/VCD admission and fail-closed physical status. No EDA action ran; the result does not establish RTL execution, verification, or Stage 8 readiness.

**Stage 8 entry point · 2026-11-24:** Physical Design now exposes the existing fixed nextpnr `--version` probe when its runtime pin is fresh and configured, plus a Cancel control while inspection runs. Both callbacks use the existing one-use host and inspection cancellation gate; design-run argv remains unavailable. A pure policy covers busy/loading, stale/blocked, missing callback and missing runtime cases. UIv2 smoke **1,093**, ToolProviders/S17 **306** (fake-runner cancellation/timeout/cleanup), Release x64 build **0 errors / 64 warnings**. Native UIA showed the enabled action with the selected nextpnr profile; action execution and live cancellation remain `NotRun`.

**Current passive-profile replay · 2026-11-24:** `<LOCALAPPDATA>\CircuitWeaveStudio\external-tools.local.json` passed `--validate-profile`: **10/10** executable pins and configured GTKWave/Yosys/CIRCT/firtool/Icarus/vvp/Verilator runtime maps match current bytes; Icarus has fixed version/compile-only actions, Verible lint/format sibling pins match. This **1,314.9 ms** startup recapture launched no executable and is not GUI latency. The active profile has no nextpnr/OpenROAD/OpenSTA pin, even though the local OSS CAD Suite package contains a nextpnr executable. Physical execution stays blocked by missing Core-published inputs/lineage and the script-free approved host; native RTL/Physical inspection remains read-only. See [current queue record](../../../../../docs/roadmap/External_Tools_Integration_Queue.md#active-external-tool-profile-recapture--2026-11-24).

**Guard replay · 2026-11-24:** Current dirty Studio source passed UIv2 pure contract smoke **1,068 checks** and ToolProviders smoke **292 assertions**. This covers policy/profile projections and fake-runner contracts only; no native GUI latency or EDA execution is inferred. The 10k-index projection probe reported 46.08 ms p95 over eight runs. Native accessibility/system-mode checks remain tracked as `NotRun` in [technical debt](../../../../../docs/technical-debt/TODO.md); cosmetic column-width and wrapping work stays deferred.

**Verilator route clarification · 2026-11-24:** Tool Center distinguishes the pinned, explicit one-use version probe from compile/simulation, which remain blocked. UIv2 route smoke locks this status; Release x64 build passed (**0 errors / 65 warnings**) and UIv2 pure smoke passed **1,064 checks**. No Verilator process was launched and no runtime qualification is implied.

**Route inventory correction · 2026-11-24:** Tool Center now describes Verible's existing pinned explicit lint/format actions on admitted RTL, with a UIv2 smoke assertion against the route metadata. This is descriptive alignment only; the existing Run actions/policies are unchanged. OpenROAD/OpenSTA/nextpnr/Magic/Netgen remain published-report-only. A fresh Core `studio.project.json` audit found zero publications of `cw.int16.sky130hd.stage-chain.v1` among 478 manifests, so that Core data-only inspector is not yet a Studio loader input; native Stage 8 execution remains unavailable.

**Functional integration iteration · 2026-11-24:** `StudioRoot.LoadToolsAsync` now dispatches profile startup/Refresh read and passive pinned-runtime recapture to a worker thread, keeping synchronous file enumeration/hash capture off the UI thread while preserving cancellation/epoch checks and UI-context state publication. Release x64 build passed (**0 errors / 65 warnings**); ToolProviders smoke and UIv2 pure contract smoke completed, including **1,062 UIv2 checks**. Native first-frame/Refresh latency remains **NotRun**, so no GUI performance claim is made. EDA tools were not launched. Column widths and wrapping remain deferred in [TODO](../../../../../docs/technical-debt/TODO.md); Stage 8 awaits owner-published physical inputs/lineage and a reviewed cancellable broker.

**Приоритет:** P1. **Статус:** *Partial · passive profile inventory and runtime declarations are implemented in UIv2; host approval, execution and viewer handoff remain blocked/security-owned; native acceptance is incomplete*. **Historical baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026); later entries below describe additional local implementation, not hosted CI. **Owner:** UIv2 read-only presentation; exceptions require their own owner. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Развивать passive External Tools workflow в `CircuitWeave.Studio.UIv2` аддитивно, сохраняя его текущие рабочие экраны и закрывая подтверждённые пробелы. Старый `CircuitWeave.Studio.WinUI` исключён из дальнейшей модернизации; исторические заметки о нём не задают scope. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Источник полномочий approved host, external tools isolation roadmap и security integration owner.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/ToolCenterWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/ToolCenterWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Integrations/ToolRouteCatalog.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ToolRouteCatalog.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Integrations/ExternalViewerContract.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Tooling/ToolReadiness.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Tooling/ToolReadiness.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [~] **UXV2-TOOLS-T01.** UIv2 reads the existing passive profile/runtime inventory; native accessibility and missing/stale/invalid-profile matrix remain open.
- [~] **UXV2-TOOLS-T02.** Download/report/profile/pin readiness and refusal reasons are projected; truthful native coverage and some installation states remain open.
- [~] **UXV2-TOOLS-T03.** Bounded executable/runtime hashes and PE inspection exist; nextpnr's 50 static pins and aggregate CPython identity are now visible in passive Tool Center details. Runtime closure, exact version probes, missing-DLL native cases and approval remain unqualified; native profile-detail acceptance is `NotRun`.
- [~] **UXV2-TOOLS-T04 · Partial.** ToolProviders has the pinned, one-use `GtkWaveApprovedHandoff`; UIv2 Simulation now exposes prepare-only preview plus a separate explicit open action bound to the current session/revision, unique artifact SHA and inspected profile/runtime identity. The internal VCD path remains available. Host and pure policy smoke pass; native keyboard/UIA/DPI acceptance and installed GTKWave process cleanup remain `NotRun` in [technical debt](../../../../../docs/technical-debt/TODO.md#uiv2-td-05--gtkwave-handoff-in-uiv2-simulation).
- [x] **UXV2-TOOLS-T05 · invariant.** UIv2 has no second ApprovedToolRegistry/ToolBridge/executor/sandbox, downloader or arbitrary shell commands; retain this boundary.
- [~] **UXV2-TOOLS-T06 · Partial, current status (2026-11-24).** Explicit pinned Verible lint/format and Icarus compile-only, Graphviz visualization, and GTKWave VCD handoff are wired through the existing host on exact admitted bytes; previews/findings remain unqualified and no simulation evidence is created by Icarus. Yosys source execution remains blocked pending its isolation gate; formal reports remain read-only/unqualified; CSR/IP is passive capture without producer-owned pass-through. Host fake-runner and consumer tests pass, while native acceptance is tracked separately in TODO.
- [~] **UXV2-TOOLS-T07.** Pure negative checks and passive no-launch observations exist; refusal/cancel/timeout/symlink, native no-launch monitoring and release gates remain incomplete.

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

## Historical 18.11.2026 · proposed-source status (not current CI/native acceptance)

- **T01 Implemented in proposed source:** `PassiveToolProfile` projects the existing public `ExternalToolStartupSettingsLoader.LoadForInspectionAsync`; UI shows profile, installation/download report and typed pin inventory. No new parser, registry or host.
- **T02 Partial:** `NotFound/Configured/Inspected/Blocked/Stale` and explicit reason codes; `HostAvailable` is displayed as unavailable, not forged. Download metadata stays visibly untrusted. Source checkout guidance comes only from `ExternalToolSetupGuidance`.
- **T03 Partial:** executable ID/version/declared SHA, typed runtime directory/aggregate SHA and bounded file hashes; explicit binary SHA/PE check. This does not independently approve runtime DLL loader closure or tool version probes.
- **T04 Blocked/security-owned:** old `ToolCenterHostSession` is `internal`; approval/Run/GTKWave handoff remain absent pending separate vetted adapter.
- **T05 Invariant retained:** no UIv2 `ApprovedToolRegistry`, ToolBridge, sandbox, scripts or per-tool command overrides.
- **T06 NotImplemented:** actual provider workflows remain phase-/security-owned.
- **T07 Partial:** three pure TEST-ONLY assertions (no profile, wrong SHA, stale/no approval); Windows no-process/UIA/keyboard/DPI acceptance deferred.

[Class-level wiring and acceptance notes](../../implementation/UXV2_TOOLS_PASSIVE_PROFILE.md). The 18.11 statement above that local Windows tests were NotRun belongs to that historical proposal snapshot; later dated entries record the checks actually run. Hosted CI and the remaining native acceptance matrix must still be verified independently.

## TOOLS-01 · Runtime declaration pages

Tool Center details now page through projected typed runtime pins in groups of
16. Details are scoped to the selected settings capture and hidden when that
profile is stale or replaced. The controls expose declared pins only. Runtime
closure, host approval and execution still require their owning integrations.
Two checks are wired into ToolProfileSmoke. Windows build, smoke and native
keyboard/UIA acceptance require executed CI and native evidence.

## TOOLS-02 · Profile path persistence parity (2026-11-23)

The Tool Center picker now saves only the selected `external-tools.local.json`
path as a bounded untrusted local preference hint; it persists no tool pins or
approval. Setup still stages its selection and commits on Finish. Picker cancel
does not alter the preference. A denied preference write is surfaced, while
passive inspection may continue for the current session and the previous disk
value stays intact. Smoke covers valid/cancel/invalid path, reload round-trip
and write failure. This does not qualify tool/runtime bytes, approve a host or
permit execution. Native Windows x64 UIv2 selected the same already-saved
profile path through the Tool Center picker; the picker closed and reported the
path saved. Preferences JSON retained Russian/Light/Compact, reduced motion off,
and the selected profile path. After closing and relaunching UIv2, Tool Center
loaded that profile as `Configured / TOOL_PROFILE_CONFIGURED_NOT_APPROVED`,
10 configured pins, approval `NotRun`, `HostAvailable: 0`. No SHA inspection or
process launch occurred. Native picker cancel, alternate-path behavior,
permission-denied UI, DPI/accessibility acceptance, and hosted CI remain
NotRun.

## TOOLS-03 · Current persisted profile read-back (23.11.2026)

The current user-local preferences file still contains a profile path hint, and
the referenced profile file exists. Release x64 publish starts Tool Center in
`Configured` state with 10 pins, `approval NotRun`, `HostAvailable: 0`, and no
fixed-argv Run path. This confirms passive read-back from the currently saved
profile; it does not qualify binaries or runtime closure. No executable hash
inspection or process monitoring was performed in this spot check. Actual
execution and viewer handoff remain blocked pending the security-owned approved
host; native picker cancel/alternate path/denied write and hosted CI remain
open.

**Responsive layout follow-up 23.11.2026:** below 760 DIP, Tool Center stacks
its command buttons and presents pinned tools and catalog entries as cards;
the existing columns remain at 760 DIP and wider. Pure smoke covers compact,
wide, threshold and non-finite widths. This changes presentation only; profile
inspection remains passive, and no launch or approval path was added. Native
compact-layout and accessibility acceptance remain NotRun.

## TOOLS-04 · Current local profile byte recheck (23.11.2026)

Passive inventory recheck of the still-selected profile found 10/10 executable
SHA pins matching and 656/656 files matching across seven typed runtime pin
sets. The installation report contains 19 declarations; eight directly
corresponding profile pins match its declared version/path, while GTKWave/vvp
are derived from the OSS CAD Suite. Windows file-version metadata is absent or
non-informative for most binaries, and no command-line version probe was run.
No executable launched. This confirms local declared-byte alignment only;
dynamic closure, signatures, version execution, host approval, launch and
production isolation stay Blocked/NotRun under their owners.

## TOOLS-05 · Native current-profile inspection and sample flow (23.11.2026)

The current Release x64 UIv2 opened Settings → passive diagnostics and read the
selected local profile: 12 downloaded entries, 19 installation declarations,
10 configured profile pins, `approval NO`, launch not permitted. Tool Center
read the same profile as `Configured / TOOL_PROFILE_CONFIGURED_NOT_APPROVED`,
`HostAvailable: 0 (adapter unavailable)`, no fixed-argv Run, and no startup
problem. The explicit `Inspect SHA` action for `slang-server` returned
`Inspected · TOOL_SHA_PE_INSPECTED_NO_APPROVAL`; it did not start the tool.
No known EDA/producer process names were present in one post-action snapshot.

The same UI then opened the explicit HybridCPU repository sample via Overview.
The title showed `NOT VERIFIED`; Overview showed `Snapshot 1`,
`Structural only`, and artifact coherence unavailable because pins are absent.
Preferences Recent recorded the app-local sample path (preferences SHA changed
to `F32FAC91216A14F1E6713FBC1F2B1562F552AAF324B7D7E730B9F7FA1C382BE5`). The pre-test preferences
file was backed up at SHA-256
`030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`; after
closing UIv2, the exact bytes were restored and the hash matched. No producer,
EDA tool, viewer, or compiler was launched. This is a one-host native flow, not
runtime closure/version qualification or full no-launch monitoring.

## GTKWave UIv2 wiring audit · 2026-11-23

This 2026-11-23 wiring audit is superseded by the implemented Simulation preview/open action above and in [technical debt](../../../../../docs/technical-debt/TODO.md#uiv2-td-05--gtkwave-handoff-in-uiv2-simulation). Keep native interaction and installed-process acceptance `NotRun` until separately observed. Do not add a second registry/runner or launch on project open.

## Compiler provenance consumer boundary · 2026-11-23

HardwareBridge V4 currently transports unqualified Csc PE/PDB/refout observations, and Core imports them as candidate-only profile data. It does not provide the bounded source/symbol/span/MethodDef/diagnostic export required by Studio and does not publish Source ↔ HWIR ↔ RTL bindings. The Compiler Provenance Inspector remains deferred under [UIV2-TD-08](../../../../../docs/technical-debt/TODO.md#uiv2-td-08--compiler-provenance-inspector). Do not parse raw capture formats in UIv2.

**Current candidate recheck · 2026-11-24:** Core's `csc-captured-compiler-output-profile/v4` sidecar SHA-256 `C73060859821C2C87B41823A9B98B63FD8ED05299860A49BC123A13E18C4CBBD` is still `candidate-only`, `Execution/Provenance=NotEstablished`, `Admission=NotAdmitted`, `IndependentReplay=NotRun`, and is not referenced from any `studio.project.json`. Studio ConsumerE2E `--reject-publication` passed **3/3** against that exact file with no projected session or state. It lists PE/PDB/refout output pins but not the bounded selected source/symbol/span, MethodDef and diagnostic mapping needed for the Inspector. Keep this sidecar outside the Studio loader boundary.

## Icarus compile-only route · 2026-11-24

UIv2's RTL page now offers a one-use compile-only check on the exact admitted `.sv` bytes using pinned Icarus `-g2012 -tnull input.sv`. The action is bound to the publication revision, artifact SHA, inspected executable/runtime pins and staged input-tree digest, and runs through the existing AppContainer host. It does not run `vvp` or create simulation evidence. Contract/fake-runner tests and a Release x64 solution build passed; real Icarus invocation and native accessibility acceptance remain `NotRun` in [UIV2-TD-11](../../../../../docs/technical-debt/TODO.md#uiv2-td-11--icarus-compile-only-action-acceptance).

Active SystemVerilog `` `include`` directives are now detected from the exact admitted source during readiness evaluation: the UI disables compile and displays the include-closure reason before approval. The host repeats this check before staging, covering stale/direct callbacks. UIv2 smoke passed **1,102 checks**; EXT10 fake-runner smoke passed **92 assertions**. This closes only the known single-file include path; native Icarus execution and native accessibility remain `NotRun`.

## Icarus action readiness fix · 2026-11-24

The native profile had a valid Icarus package pin (`2026-11-10`) and a separate expected CLI banner (`Icarus Verilog version 14.0 …`). UI policy incorrectly required these distinct versions to be equal, disabling compile-only even after executable SHA inspection. The gate now checks that `iverilog.exe` belongs to the exact pinned OSS CAD Suite package/runtime root and that its executable digest matches the runtime map; the approved host revalidates the complete runtime tree before invocation. UIv2 smoke passed 1,059 checks including differing package/CLI versions and wrong-package/root refusal. ToolProviders smoke passed 261 assertions; passive local profile validation matched 10 executable pins and 43 Icarus support files without launch. Native button readiness after rebuilding the app, actual Icarus compile, keyboard/UIA/Narrator and cancellation remain `NotRun`.

## Current host/consumer recheck · 2026-11-24

Dirty Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12`: ToolProviders smoke passed **287 assertions**; EXT10 fake-runner smoke passed **91 assertions** for Graphviz/CIRCT/Verible/Icarus bounded action contracts; UIv2 pure smoke passed **1,059 checks**; the same Core AddWord publication (manifest SHA-256 `5F79AC7E09355CCC3FA921B2CC384551F9C1C22207D1F240FE7AA3B97C22278C`) passed ConsumerE2E **17/17**. UIv2 Release x64 build passed **0 errors / 87 warnings** (one transient MSBuild file-list `Access denied` retried). These are host-contract/consumer checks; actual tool execution, native accessibility, and Stage 8 remain unqualified. See the [current integration queue record](../../../../../docs/roadmap/External_Tools_Integration_Queue.md#current-functional-action--consumer-recheck--2026-11-24).

### Surfer optional viewer remains unavailable · 2026-11-24

The local Windows OSS CAD Suite package has GTKWave binaries but no `surfer.exe`; the Studio profile has no Surfer executable/runtime pin. The downloader catalog's optional Surfer source is not an installed capability. No installer or viewer was launched. Keep Surfer marked pending until an exact Windows package/runtime/license is selected and pinned; any future handoff must bind the admitted VCD artifact and keep the embedded reader/GTKWave fallback. This is separate from and does not unblock the Core-owned Stage 8 physical contract.

## HWIR external-action hook lifetime · 2026-11-24

Fixed fresh-array hook dependencies in `HwirWorkspacePage`, including the cleanup effect guarding the explicit Graphviz action. The Reactor analyzer had identified an unstable dependency list; toggling the running state could invoke cleanup and cancel the worker. The component now uses typed hook dependencies and equality-based value keys for the HWIR projection/viewport. Release x64 UIv2 build passed with **0 errors / 78 warnings**, with no `REACTOR_HOOKS_004` in this page; pure smoke passed **1,059 checks**. Native Graphviz render/cancel and accessibility/system-mode acceptance remain `NotRun`; no executable was launched. See [EXT10 implementation note](../../../../../docs/implementation/EXT10_ToolPanels.md#hwir-worker--graphviz-effect-lifetime-fix--2026-11-24).

## Source/HWIR projection memoization · 2026-11-24

Fixed unstable `UseMemo` arrays in Object Inspector and Traceability. The node inspector now memoizes selected `(session, node)` identity and reuses graph facts for the same revision/stale state; the trace panel keys snapshot and filter by typed session/revision/stale and snapshot/query/status dependencies. Release x64 build passed with **0 errors / 75 warnings**; no `REACTOR_HOOKS_004` remains in either component, or in HWIR/RTL/Simulation action pages. Pure smoke passed **1,059 checks**. Native GUI timing and accessibility remain `NotRun`. See [EXT11 performance note](../../../../../docs/implementation/EXT11_Performance.md#hwir-inspector-and-traceability-memoization--2026-11-24).

## Current functional integration recheck · 2026-11-24

Current dirty source Release x64 UIv2 build passed in a unique temporary OutDir: **0 errors / 65 warnings**. This exposed `REACTOR_HOOKS_011` at `RtlWorkspacePage.ReadOnlyText`; its TextBox is explicitly `IsReadOnly`, so the empty change callback is intentional and is recorded for a read-only-preserving analyzer pattern in [UIV2-TD-13](../../../../../docs/technical-debt/TODO.md#uiv2-td-13--read-only-rtl-viewer-analyzer-signal). Traceability now labels exact Source→HWIR status separately from RTL relation: missing or ambiguous RTL endpoints are `Unmapped`, while an optional signal-name hint is `CandidateOnly`. UIv2 pure smoke passed **1,067 checks**. Current EXT10 fake-runner smoke passed **91 assertions**; WorkspaceSecurity passed except for the host-privilege symbolic-link case; ConsumerE2E passed **17/17** for the source-rich publication and **14/14** for stage-aware candidate RTL. Core CW-INT16 passed **57 data-only + 24 synthetic** checks, with native ToolBridge explicitly not invoked. These checks verify wired contracts and accepted-publication projections; they do not constitute a native EDA run, proof, or Stage 8 readiness.

## Icarus runtime mutation identity · 2026-11-24

Compile results and worker guards now include the exact package runtime identity (suite root, aggregate runtime-map SHA, expected CLI label) alongside the executable path/version/SHA. Changing DLL/support pins while retaining the same executable invalidates prior diagnostics and cancels pending work. Regression: UIv2 pure smoke **1,060 checks**; Release x64 build **0 errors / 75 warnings**. Native Icarus run and runtime-replacement acceptance remain `NotRun`; see [UIV2-TD-11](../../../../../docs/technical-debt/TODO.md#uiv2-td-11--icarus-compile-only-action-acceptance).

## Icarus stale runtime-map refusal · 2026-11-24

`IverilogActionPolicy` now recomputes the aggregate identity of the current typed runtime map before allowing compile-only readiness or capturing an action. A changed map with a stale digest is refused; a changed map with its new valid digest creates a different tool identity and invalidates old displayed results/work. The existing host separately re-captures and hashes the package, verifies its private copy and grants the AppContainer a read-only runtime lease. UIv2 smoke: **1,061 checks**; Release x64 build: **0 errors / 75 warnings**. Native Icarus run remains `NotRun`.

## Accepted source projection reuse · 2026-11-24

Stabilized the `SourceWorkspacePage` hook inputs for accepted-session indexing, symbol/tree projections, exact document identity/search and dependency filtering. Session, revision, selected key and query/filter changes remain recomputation boundaries. Release x64 UIv2 build: **0 errors / 65 warnings**; no `REACTOR_HOOKS_004` in this page; pure smoke: **1,061 checks**. This improves the source-stage UI projection only; it does not compile or scan C# sources. Native interaction/accessibility remains `NotRun`.

## Native nextpnr Tool Center row · 2026-11-24

**Capture performance follow-up · 2026-11-24:** Direct invocations of the already-built passive nextpnr inventory smoke took 3,942 ms / 3,649 ms end-to-end (3,712 ms / 3,441 ms reported by capture), with identical bounded inventory identity. The earlier 100.9-second `dotnet run` measurement included build/harness overhead; do not treat it as GUI latency. Full tree rehash remains on a worker thread and uncached; native UI responsiveness and cancellation under a real profile remain acceptance items.

With a temporary generated profile containing 11 configured pins, Tools → Tool Center displayed the selected `nextpnr-ice40` executable SHA, composite runtime identity, CPython 3.11 tree (10,535 files / 250,381,978 bytes), and 50 typed direct-runtime pins after the Details panel was moved above the pin list. Release x64 build passed with **65 warnings / 0 errors**; ToolProviders smoke passed **292 assertions**, UIv2 pure smoke **1,062 checks**, and EXT13 Physical **45 assertions**. No nextpnr or other EDA process was launched; temporary profile removed. Keyboard-only interaction, Narrator, High Contrast and DPI remain `NotRun`. Native screenshot/command and cleanup details: [External Tools queue](../../../../../docs/roadmap/External_Tools_Integration_Queue.md#native-nextpnr-tool-center-display-attempt--2026-11-24). This is profile inventory presentation only and does not qualify runtime loading, target readiness, or Stage 8 execution.

**Follow-up:** A conditional **Run --version once** action now uses the shared one-use approval bridge for exactly `nextpnr-ice40 --version`. The current local profile still lacks its pin, so the native UI action is unavailable and not run. No source/design argv is registered; Stage 8 remains unqualified.

ToolProviders regression now passes **299 assertions**, adding stale runtime pin, cancellation-before-launch and embedded Python mutation checks. UIv2 pure smoke passes **1,072**; incremental Release build passes **0 warnings / 0 errors**. The profile-conditional button and native AppContainer behavior remain `NotRun` on this host.

**External action regression follow-up · 2026-11-24:** current dirty Studio tree passed ToolProviders/S17 **299 assertions** and EXT10 **91 fake-runner assertions**. Explicit one-use fixed actions, stale/mutated runtime refusal, cancellation/cleanup and overflow bounds are covered; no EDA process launched. Icarus symlink negative was skipped because link creation was unavailable. Native host/UI acceptance and Stage 8 physical execution remain `NotRun`.

**Traceability fail-closed follow-up · 2026-11-24:** source-map `rtlSignal` hints no longer receive a relation-like `CandidateOnly` status. The RTL axis stays `Unmapped` until exact artifact IDs/SHA, revision, endpoints and lineage exist; eligible string hints are shown separately and ambiguous rows suppress them. UIv2 pure smoke passed **1,072 checks**. Release build/native label acceptance are pending.

**Build verification · 2026-11-24:** Traceability now reports the RTL axis `Unmapped` for name-hint-only rows and exposes the signal separately as candidate metadata. UIv2 pure smoke passed 1,072 checks; isolated Release x64 build passed 0 errors / 64 warnings. Native label/accessibility acceptance remains `NotRun`.

**Source endpoint status follow-up · 2026-11-24:** Traceability renders the published SourceMap→HWIR graph row separately from captured-source identity. The source artifact relation remains `Unmapped` without an exact captured-source artifact ID/SHA and digest-domain binding, and the opaque `SourceIdentityDigest` is not called a file SHA. UIv2 smoke passed 1,072; native inspector rendering remains `NotRun`.

**Native readiness replay · 2026-11-24:** With the exact source-rich assist-reservation publication open, Tool Center passively inspected Icarus and the fixed compile-only action became enabled for the 63,811-byte candidate RTL at revision 1. RTL remains `Candidate · Unqualified · proof NotRun`, mapping `Unmapped`; Verible lint/format remain disabled until their own pins are inspected. No approval or external process was activated. Native execution/output capture and cancellation are still `NotRun`; Stage 8 producer/host gates are unchanged.

**Verible native readiness · 2026-11-24:** After passive per-tool SHA inspection in Tool Center, native RTL Inspector exposed the fixed Verible lint and format-preview actions for exact admitted assist-reservation RTL (manifest SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC`; artifact `assist-reservation-rtl`, revision 1, RTL SHA-256 `d0320d2f56102dc11b2a1ffd94e0a1c7f9cf85a060c6c9c25a1d5b789ce7b9ec`). Neither action was activated and no approval or tool process occurred. This supersedes the earlier note that the buttons awaited pin inspection; execution and native accessibility/system-mode scenarios remain `NotRun`. Stage 8 gates are unchanged.

**Nested profile-path smoke · 2026-11-24:** UIv2 settings smoke now covers a separate nested `profiles/nextpnr/external-tools.local.json` path through selection reconciliation and save/reopen; **1,080 checks passed**. Native visibility of the profile-conditional version button is `NotRun`: the active UIv2 AX tree was readable, but CUA input/screenshot did not target the Studio window. No tool was launched.

**Source-rich publication / tool-host replay · 2026-11-24:** Assist-reservation manifest SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC` passed ConsumerE2E **20/20** through `StudioWorkspaceLoader`; EXT10 fake-host smoke passed **91 assertions** for Icarus compile-only and Verible lint/format, exact captured inputs, one-use approval, cancellation, and output bounds. No executable ran in this replay. Native RTL diagnostics and cancellation remain `NotRun`; the publication has no physical inputs/outputs, so Stage 8 remains unavailable.

**Icarus input-closure guard · 2026-11-24:** Compile-only now refuses an active SystemVerilog `` `include`` before staging or host invocation because the current AppContainer boundary does not prove external file reads impossible. Closed single-file admitted RTL can still use the fixed approved compile action. The guard ignores comment and string contents. EXT10 passed **92 fake-runner assertions**; actual Icarus compilation and native UI remain `NotRun`. Full include support waits on a manifest-bound include closure and reviewed isolation proof.

**Exact publication Icarus source-gate replay · 2026-11-24:** UIv2's live-publication mode now confirms that selected RTL resolves to exactly one manifest-pinned SystemVerilog artifact before it calls the product `IverilogSourcePolicy`. Assist-reservation-v2 SHA `1EE5A059D1476F9DB23798044F31E88726A1A5CADB33AD321ADB3A5E464AE44C`, artifact `assist-reservation-rtl`, 63,811 bytes / SHA-256 `ad7d948062f73ba6fd7b904176b1a1661f10cafbe15130a2131e2068ebe429ee` returned `ClosedSingleFile`. Live traceability/source smoke passed **1,111 checks**, regular UIv2 pure smoke **1,102**. This clears only source include policy for that artifact; it does not run Icarus or prove syntax. Explicit one-use approval and native pin/UI readiness remain separate.

**RTL viewer analyzer correction · 2026-11-24:** The published RTL/diff TextBox still uses its native selectable read-only surface; the intentionally ignored change callback is now narrowly annotated to suppress only `REACTOR_HOOKS_011`. `IsReadOnly`, focusability (except line gutter) and AutomationName are preserved. Release x64 build passed **0 errors / 65 warnings**, and the targeted warning is absent; pure UIv2 smoke remained **1,106 checks**. Native text selection/Ctrl+C and Narrator/focus acceptance remain `NotRun`.
**Deferred nextpnr passive inventory · 2026-11-24:** Tool Center now skips only the large embedded Python recapture during passive profile display, while still checking executable pins, HX8K files, and other configured runtime maps. Its UI labels nextpnr's runtime as deferred/unverified. The explicit `--version` path and full startup/diagnostic validators retain complete runtime revalidation; synthetic Python mutation coverage confirms Tool Center warning vs full-inspection stale refusal. On the real sidecar, Tool Center load was **1,559.6 ms** and full validation **6,204.5 ms** (single loader samples, not GUI latency). ToolProviders smoke: **300 assertions**; UIv2 smoke: **1,081 checks**; isolated Release x64 build: **0 errors / 64 warnings**. No EDA ran.
**Native Tool Center picker follow-up · 2026-11-24:** UIv2 displayed the active default profile (10 configured pins, approval NotRun). Attempting to select the separate nextpnr profile through the existing file picker surfaced the OS “Choose an app to open .json” prompt instead of selecting it; the attempt was cancelled and the active profile stayed unchanged. Native picker completion and visible nextpnr row remain `NotRun`; no version probe or EDA process ran. Pure settings smoke still covers nested profile-hint persistence. Next functional priority is to reproduce/fix the picker selection path, then passively verify the 11-pin profile display; do not invoke `--version` until separately authorized by the existing one-use workflow.

**Physical route capability alignment · 2026-11-24:** Catalog and UIv2 Physical smoke now match the existing conditional nextpnr `--version` action: pinned one-use identity probe only; placement/routing remain unavailable until exact publication inputs and the reviewed isolated host exist. No tool was run; probe output remains unqualified and is not evidence.

**Native nextpnr profile display · 2026-11-24:** Selected `<LOCALAPPDATA>\CircuitWeaveStudio\profiles\nextpnr\external-tools.local.json` in the existing UIv2 Tool Center. Navigating the file picker to its parent folder and selecting the JSON row worked; the earlier apparent failure came from entering the full path as a filename, which invoked Windows' JSON association. UIA exposed `Configured pins: 11`, the nextpnr pin and its fixed `--version` button; approval remained `NotRun`, and the button was not activated. ToolProviders full profile validation passed all executable, HX8K and runtime pins with no launch. The same Core dispatch-v7 manifest passed ConsumerE2E 21/21, still with no RTL/netlist/physical artifacts. See the current [roadmap record](../../../../../docs/roadmap/External_Tools_Integration_Queue.md#native-nextpnr-profile-selection-resolved--2026-11-24).

**nextpnr sidecar action readiness · 2026-11-25:** Current optional profile fully validated **11/11** executable pins, HX8K data, 50-file runtime and Python-tree cancellation, without launching tools. Fresh UIv2 with exact dispatch-v7 and sidecar displayed the explicit fixed `--version` action; it was not activated. Publication has no selected target, netlist or constraints, so no P&R capability is present. Tool Center profile load 1,287.9 ms and full validation 3,619.6 ms are loader timings only. See [EXT13 replay](../../../../../docs/implementation/EXT13_Physical.md#nextpnr-sidecar-identity--physical-action-readiness--2026-11-25).

**Physical nextpnr UIA identity · 2026-11-25:** The current Release apphost shows exact separate executable/runtime/HX8K hashes from the selected local profile, and UIA now exposes those same values rather than a generic description. Native open/display and identity value exposure passed on dispatch-v7; no version or design action ran. No physical run capability or evidence is created. Narrator speech, keyboard/focus, High Contrast and DPI remain `NotRun`. UIv2 pure smoke: **1,113**; Release build: **0 warnings / 0 errors**. Full evidence: [EXT13 native record](../../../../../docs/implementation/EXT13_Physical.md#native-accessible-nextpnr-pins--2026-11-25).
