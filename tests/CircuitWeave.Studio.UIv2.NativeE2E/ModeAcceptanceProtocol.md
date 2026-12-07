# QA F5 — reader-only native scenario and acceptance protocol

D-only, not an acceptance receipt. [F5](../../src/CircuitWeave.Studio.UIv2/docs/mode-activation/06_NATIVE_ROLLOUT.md), [A0–A8](../../src/CircuitWeave.Studio.UIv2/docs/mode-activation/07_EXECUTION_AND_TRACEABILITY.md), [strategy acceptance](../../src/CircuitWeave.Studio.UIv2/docs/strategy/ACCEPTANCE.md). V2-NATIVE-01/NATIVE-P, LIFE-01–03, UX1/2, ACCEPT-01.

## Native baseline and registration handoff

BASE: register an explicit opt-in invocation of `BlockedModePreferenceScenario.RunDraftCancellation(window, openSettings, CaptureKnownEdaProcessInstances)` in existing Program.cs, after actual repository sample admission. Use existing shell settings action (File > Settings & Setup / Файл > Настройки и мастер) and existing app lifecycle and cleanup. Test account starts with English LegacyStrict and no Settings tab; isolated Windows interactive account, no unrelated process runs, exact apphost, sample and local profile. No editing user's preference file, no automatic approval. Abort if prerequisite absent. Existing entrypoint does not invoke this class; building it is not execution. UIA InvokePattern + accessible names/focusability are not keyboard traversal. Status bar revision/title/trust is not artifact-byte identity. Polling timeout (15 s) is not a performance threshold.

SHELL + CONTRACT: add separate opt-in actual import-window flow with existing source picker; call AssertLegacyImportWindow and AssertBlockedImportWindow for each explicit mode after saving the requested preference on the disposable account. Establish ready local profiles and enabled LegacyStrict controls as an independent control; missing profiles alone cannot prove mode-specific blocking. Call AssertBlockedSpecializedAdd only with the same eligible disposable ADD plan as strict control. Never click an enabled blocked launch control merely to see if it fails. Current HardwareSourceExportDialog.UpdateExportState checks profile/plan availability, not requested mode; ExportAsync(runBridge) is separate specialized route. Static defect/risk request for SHELL/CONTRACT, not a demonstrated launch or fallback. Reconcile with approved capability seam; preserve strict and explicit approval. Current import header is English even if shell is Russian; import localization NotRun. Do not weaken assertions to match enabled controls.

Existing reproduction commands (approved host, resolve placeholders from pinned evidence; no new CLI flags registered):
```text
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet build tests/CircuitWeave.Studio.UIv2.NativeE2E -c Release
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --run-policy-compatibility
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --accepted-workspace-state
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --workspace-load-coordinator
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --owned-operation-state
dotnet run --project tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.UIv2.NativeE2E -c Release -- <UIv2.exe> <HybridCPU sample studio.project.json> <external-tools.local.json> --workspace-retention
dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj -c Release -- --test
```
Retention is existing native code, not substitute for new scenario. BASE supplies exact new invocation after registration; QA executes on approved host. No ad hoc workflow, no GUI/EDA from connector. Windows workflow explicitly builds but does not execute harness.

## Separate native cases (all NotRun on this change)

| Scope | Native observation / negative control | Dependency / owner |
|---|---|---|
| LegacyStrict | Existing fixture read-only; explicit approval preview; no Q badge; no implicit process. Deny approval and retain prior snapshot. | SHELL/CONTRACT approved strict host |
| Blocked P/E/Q | Each requested mode; effective NotEstablished; reason + retry; no automatic downgrade; inspect accepted snapshot; lifetime instrumentation. Persist/restart on disposable account, invalid persisted value requires explicit choice. | BASE registration, SHELL capability/UX, CONTRACT refusal |
| Draft and lifecycle | A→B refusal/picker cancel retains A (existing retention); B commits then late cancel retains B; superseded B cannot replace C; old watcher cannot stale C; rapid mode changes only next draft, denied approval, picker/dispatcher fault, restart, close/drain, crash/timeout/quota/cleanup quarantine. Assert exact committed revision, manifest/artifact SHA and process ownership; picker cancel is not timed load cancellation. | SHELL managed tests plus controlled native fault injection; CONTRACT actual host isolation separately |
| P | Fresh project-button GetLow(ushort), approved capture, same-run canonical HWIR + RTL + ordinary loader; S01/S03/S05 exact artifact IDs/digests, CandidateOnly, full-domain oracle; optional stages NotRun/unavailable. No historical ADD or synthetic substitute. | I-P, P-01–06 scoped decisions, P/CONTRACT/host |
| E | Actual pre-execution lock, replay and compare exact scope/inputs/tool pins; incompatible lock refusal; DSE/cache only when genuinely supported. | I-E, E/CONTRACT |
| Q | Independent approved exact subject/authority/target, obligations, residual gaps; wrong signature/authority/scope refuses; FPGA and ASIC decisions separate. Producer PASS is not qualification. | I-Q, Q/independent target owners |

S01 sources/origin, S02 bindings, S03 canonical graph, S04 actual optimization journal, S05 exact RTL/top, S06 real waveform/report, S07 independent evidence (or CandidateOnly/NotRun), S08 scoped actual experiment/target. For each admitted stage capture same run/ticket, project/revision, artifact ID, SHA/length and target/scope; check missing, mismatched and stale data cannot display as verified or leak old selection. Never synthesize stage identity. UIA text is not artifact integrity.

Keyboard-only Tab/Shift+Tab, activation, escape/cancel, picker focus restoration, Narrator and high contrast; verify labels and selection without color. EN/RU; resize 1366×768 and 1440×900, central content visible at 1440×900 without initial vertical scroll; DPI 100/125/150/200% per strategy. Record real UIA focus events/screenshots only when captured. Use controlled host process start/exit instrumentation to catch transient children; point-in-time known-name snapshots miss short-lived/unlisted processes and cannot prove OS isolation.

## Performance and per-scope release

[EXT11](../../docs/implementation/EXT11_Performance.md) and [ViewportBudget](../../src/CircuitWeave.Studio.UIv2/Performance/ViewportBudget.cs): 120 HWIR nodes, 40 explorer nodes, 8 visible signals, 128 samples/signal, 100 diagnostic rows, 16 open document tabs (presentation caps, not ingress limits). Native cold/warm open and source/graph/RTL/waveform/evidence views, reload/cancel, large pinned corpus: record cache conditions, repeated elapsed times/P95, working set and allocations (measurement method), artifact sizes and visible counts, responsiveness, cancellation and fixture identity. 100k-event VCD preview no-freeze target from strategy; no new numerical latency thresholds. EXT11 synthetic 20k/40k regression is not actual GUI measurement. Actual corpus uses existing `--bench --project <absolute manifest> --project-sha256 <pin> --vcd <absolute VCD> --vcd-sha256 <pin>` options with independent pins; no Graphviz without separate approval. Keep optional missing stages NotRun. BASE/QA retry exact checkout and approved corpus on native host.

For each R-P, R-E, R-Q separately: exact Studio/Core/HB SHA, SDK, apphost SHA, OS/build/DPI/locale, tool/profile pins, grant/authority link, run/ticket/target, artifact SHA/length, command/exit, actual log URL/hash/length, UIA events/screenshots and stage/adversarial checks, disposition and release owner decision. Rollback withdraws only affected capability (SHELL/CONTRACT), refuse new starts, cancel/drain, preserve last committed snapshot and evidence; no fallback. Verify on exact rollback binary, explicit re-selection and revalidation before reopen. QA does not own feature switches or release approvals.

Implementation status: scenario source added; registration pending BASE. All new build/runtime/native/benchmark/hardware/rollback gates NotRun pending exact-head execution. I/R remain Blocked, no Accepted. Existing managed CI and native harness build results apply only to their exact SHA.
