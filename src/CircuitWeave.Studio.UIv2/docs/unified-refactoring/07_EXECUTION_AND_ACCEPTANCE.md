# 07 — Пакеты реализации, тесты и выпуск

[Общий план](README.md) · [Core execution packages](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md) · [старые правила](../strategy/migration/EXECUTION_RULES.md) · [acceptance](../strategy/ACCEPTANCE.md). Все новые ID — planned work packages (не созданные issues, не PASS). Владелец — роль, не назначенный человек.

## Порядок PR и зависимости

| ID | Приоритет / владелец | Вход / результат |
|---|---|---|
| UI-AUD | U0 / Studio architecture+QA | Inventory and baseline, exact revisions, build/test gaps, [00](00_ARCHITECTURE.md); не ждать устранения всех Q failures |
| UI-STATE | U1 / UIv2 | UI-AUD, safe extraction from StudioRoot, exact draft/run/accepted state and tests |
| UI-MODE | U1 / UIv2+Core | Core U0-B/U1-CW1, mode UI policy, old strict regression, no fake capability |
| UI-COMPAT | U1 / Integration+ToolProviders | Core versioned contract, consumer-first, paired old/new tests, feature off |
| UI-PROJECT | U2 / UIv2+HB/Core | UI-MODE/COMPAT, HB U2-HB1/HB2 + Core U2-CW1 for real project, wizard/diagnostics/rebuild |
| UI-TOOL, UI-LIFE | U1–U3 / providers+UIv2 | Existing safe host and action gate, cancellation lifecycle; mandatory before native action |
| UI-PUBLISH | U3 / Integration+UIv2 | Core U3-CW1/CW2 actual outputs, UI-COMPAT/PROJECT, ordinary loader (U3-ST1) |
| UI-NATIVE-P | U3 / QA+UIv2 | UI-PUBLISH + safe host; real fresh 8080 project-button (U3-ST2), exact selected top |
| UI-S01, UI-S02 | U3/U4 / Source+Bindings | Existing data now; Core S1/S2 and typed intent for expanded semantics |
| UI-S03, UI-S04 | U4–U6 / Graph+Optimization | Existing HWIR/MLIR now; Core S1–S5 projected CFG/time/memory/schedule, S6 hierarchy |
| UI-S05 | U3/U6 / RTL+Integration | Existing RTL now, exact Design Set for expanded flow |
| UI-S06 | U3/U5–U7 / Simulation+providers | Existing VCD/retire; scenario capability and independent observation relation |
| UI-S07 | U3/U7/U8 / Evidence+Verification | Existing receipts now, V0–V7 scoped evidence when verified |
| UI-S08 | U6–U8 / Physical+providers | Exact current Design Set/top, isolated target tools and scoped reports; Q separately |
| UI-UX1, UI-UX2 | U1–U7 / UIv2 design+QA | Incremental shell and data performance, existing strategy and native tests |
| UI-DSE | U7 / UIv2+Core | Core S5/S8 actual alternatives and comparable metrics; immutable comparisons |
| UI-ENG | U7 / Integration+QA | E lock/replay for specific scope, old/new producer/consumer matrix, measurements and lifecycle |
| UI-QUAL | U8 / independent owners+Studio | Core M0-Q/M6-Q/M8-Q applicable scope and accepted host; real receipt/UI/target checks |

U4–U6 viewers can be developed on existing validated data independently of U2. No native run without UI-TOOL/UI-LIFE prerequisites. Q scoped scalar need not wait for all U4–U7. Optional cache/DSE or new memory profile must not delay first supported 8080 P. If blocked by Core/HB, publish dependency with exact schema/owner/refusal and continue safe independent UI work. No fake producer, mock only explicit test fixture.

### Текущий срез U1

UI-AUD / UI-STATE / UI-LIFE: consult the current v2 execution register; this paragraph is the earlier implementation snapshot. UI-MODE/UI-COMPAT also have a 2026-12-07 preference-intent slice: preference v2 persists requested mode and coordinator forwarding/refusal passed 1,446 focused checks, exit 0 (current log/hash in v2 traceability). A valid v1 omission remains LegacyStrict; malformed v1 refuses as Invalid. This does not activate a runtime policy; P/E/Q remain Blocked/NotRun pending approved Core/HB contract and atomic publication binding. See [01](01_MODES_AND_CONTRACTS.md) and [v2 traceability](../unified-refactoring-v2/09_TRACEABILITY.md).

UI-STATE-02 implemented as a reviewable slice: typed tickets, accepted reference/revision identity, guarded physical dispatcher delivery and shared invalidation; new smoke checks queued completion/finally and replacement. UI-STATE and UI-LIFE overall remain InProgress; build/tests/native on changed HEAD NotRun until observed. See [00](00_ARCHITECTURE.md) and [06](06_TOOLS_AND_LIFECYCLE.md).

UI-STATE-03: Implemented (review/CI pending) — single accepted state commit, stale/cancel guards and independent state smoke `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release -- --accepted-workspace-state`. No claim of full U1 or native acceptance.

UI-STATE-04: Implemented (review/CI pending) — typed preparation result, coordinator orchestration and UI-thread delivery guard. Isolated smoke: `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --workspace-load-coordinator`. Dedicated UI-STATE-03/04 steps before the unchanged full Windows smoke; synthetic delegates prove orchestration, not producer admission. Actual Windows/native/producer gates remain separate.

UI-STATE-05: Implemented (review/CI pending) — physical lane transitions, idempotent cancel, no overlapping start before task return/finalization, exact ticket and cleanup-unconfirmed quarantine. Isolated `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --physical-operation-state`; dedicated Windows CI step before full smoke. Existing fake cgroup refusal probe now requires the typed exception; real WSL and native cleanup, other tool lifecycles and app-close drain remain separate NotRun gates.

UI-STATE-06: Implemented (review/CI pending) — shared physical/instrument lane machine; 27 isolated coordinator checks, physical smoke now 34 checks, provider fake cleanup/late handoff and viewer adapter committed handoff regression. `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --tool-operation-state`; dedicated Windows instrument and viewer smoke steps before unchanged full smoke. Native AppWindow close/dispatcher drain, actual Windows jobs/WSL/custody and handed-off viewer exit evidence remain NotRun. Existing HybridCPU byte mismatch and EXT15 missing ReleasePackage.cs are not bypassed.

UI-STATE-07: Implemented (CI/native pending) — owned root and dialog operations, exact approval cancellation, provider viewer lifetime, owner Graphviz fix preserved. Dedicated `--owned-operation-state` smoke (17 checks) before full suite; eight fake viewer lifetime checks in ToolProviders smoke. Native close during pending picker, approval, capture, generator, producer, publication commit and viewer job cleanup still required; no global UI-LIFE acceptance claim.

UI-MODE-01 / UI-COMPAT-01: earlier consumer-first reader/refusal evidence is revision-scoped. Current preference v2 is persisted and forwarded; 1,446 focused checks passed, exit 0 (7,790-byte log; SHA-256 `eea3660c3e080cd2d24cb17d510b970fd43fd4f509a5255bfa83495d82e6b4aa`; linked in [v2 traceability](../unified-refactoring-v2/09_TRACEABILITY.md)). A fully valid v1 omission remains LegacyStrict; structurally malformed v1 refuses as Invalid. Coordinator still refuses explicit P/E/Q before host/profile/approval with `PolicyPublicationUnavailable`; effective mode is NotEstablished. Core ADR-0023 remains Proposed, and the producer route, paired capability contract and atomic policy-result binding remain Blocked/NotRun. Legacy omission remains strict, not Qualification; no downgrade or promotion.

## Test strategy — distinct gates

Tracked projects (actual commands/parameters to confirm from current repo before execution):
- [UIv2.Smoke](../../../../tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj) — portable logic/projection and identity tests.
- [UIv2.ConsumerE2E.Smoke](../../../../tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke.csproj), [WorkspaceReload.Smoke](../../../../tests/CircuitWeave.Studio.WorkspaceReload.Smoke/CircuitWeave.Studio.WorkspaceReload.Smoke.csproj) — actual consumer/handoff/cancellation.
- [ToolProviders.Smoke](../../../../tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj) — provider/host gates, security.
- [UIv2.NativeE2E](../../../../tests/CircuitWeave.Studio.UIv2.NativeE2E/CircuitWeave.Studio.UIv2.NativeE2E.csproj) — actual Windows UI automation; separate native visual, keyboard/UIA/Narrator, high contrast/DPI and process instrumentation.
- Existing EXT and source/binding/graph/waveform/evidence/physical test projects per [strategy acceptance](../strategy/ACCEPTANCE.md); preserve stable Studio regressions.

| Gate | Mandatory positive | Mandatory negative |
|---|---|---|
| A0 build | Actual restore/build Windows .NET 11 with known versions; baseline existing CI | Missing SDK/dependency NotRun/Blocked; no green from static docs |
| A1 policy | Old strict fixture and new P/E/Q paired versioned contracts | Unknown/mismatch mode, silent downgrade, tampered hash, P→Qualified |
| A2 project | Fresh project/TFM/config/root and actual capture/request | Missing assets/generated input, wrong root, refusal/approval cancel |
| A3 handoff | Actual HWIR/RTL publication one run; ordinary loader commits | Mixed artifacts, stale/incorrect top, cancel before/after commit, HWIR-only partial |
| A4 stages | Genuine artifact view and supported typed projection | NoData, incompatible mandatory version, wrong scope, stale selection, ambiguous mapping |
| A5 tools | Explicit approved real action, actual output/exit, cleanup | Zero implicit process, hostile path/script, timeout, output quota, process tree, failed cleanup |
| A6 native UI | Real Windows project-button, UIA/keyboard, screenshots and usable layout | Rapid load/rebuild, resize/DPI, focus, cancel, stale result, unsupported tool |
| A7 Engineering | Frozen replay, comparable variants, cold/warm parity, exact versions and measurements | Stale/corrupt cache/lock, noncomparable units/target/scope, missing capability |
| A8 Qualification | Current independent evidence with exact scope and authority; distinct FPGA/ASIC receipts | Wrong scope/digest/domain, missing signed chain, vacuity/timeout, report-only/no signoff |

Run old negative cases + new regressions before enabling each slice. Synthetic fixture explicitly test-only. Native build, managed smoke, non-WinUI consumer, actual Windows UI, actual producer, native external tools and independent qualification are distinct; never transfer PASS across revision/host/scope. First U3 full acceptance requires real 8080 native UI, not historical retained replay or synthetic HLS Add. Core producer exit0 can be HWIR-only. Record exact IDs, actual output and limitations.

## Release, rollback and reporting

Stable CircuitWeave.Studio.WinUI remains default until UIv2 independent native acceptance (D-008). Deliver small feature-gated PRs, no direct merge without approval. Use [existing documentation index](../README.md), update STATUS and relevant old migration plan after each actual result, crosswalk in [08](08_TRACEABILITY.md). Consumer-first migration and rollback from [01](01_MODES_AND_CONTRACTS.md). Preserve previous immutable publications, schema versions and user changes. No tests removed or weakened for green CI.

For each PR record: role/owner, U phase + UI ID + original UXV2/Sxx/CW-INT/S slice where relevant, exact base/head/dirty and dependencies, actual changed files and contract version, rationale, test commands/exit/log/artifact hashes, native screenshot/benchmark if performed, positive/negative result, proven scope, unresolved Blocked/NotRun and next action, rollback. Do not mark planned as done or assert code qualification from UI. Use actual metrics from [05](05_UX_PERFORMANCE_DSE.md) for before/after, no estimated dates or speedup absent measurement.
