# UX08 — Implementation evidence and limitations (draft)

## Baseline and scope
- Base `master`: `ec37538e9de4d4ad7b784d544adbebc14ca42471` (2026-11-15).
- Phase specification: `UX08-cpu-retire.md`, including additional Traceability/Evidence/Intelligence checks.
- Guards reviewed: `README.md`, `ARCHITECTURE_GUARDS.md`,
  `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`,
  `AUDIT_2026-11-15.md`, `TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md`.
- Only `src/CircuitWeave.Studio.WinUI/**` is changed. No producer, Contracts,
  Traces, Integration, ToolProviders, security policy, test/CI or external repository writes.

## Contract reality and architecture diff

`StudioWorkspaceSession` exposes `Graph`, `RetireTraces`, `SourceMap` and
`Timeline`, but **does not expose `CpuInspectionSnapshot`** or a validated
retire-to-source/RTL relationship or retire-cycle-to-waveform-time mapping.
`cwstudio.retire-trace/v1` supplies `sequence`, optional `cycle`,
`contextId`, `pc`, `instruction`, optional strings and candidate
disposition. It supplies no explicit lane ID, decoded opcode, run identity,
qualified checker/assumptions or actual wall time. Existing
`StudioCandidateTraceAligner` produces **local NotRun candidate diagnostics**,
not an independently published mismatch assertion.

The new `Ux08Projection` builds bounded, immutable UI rows **off-dispatcher**
during an already admitted `WorkbenchLoadGate` load. Every key includes project,
graph snapshot ID, expected navigation revision, trace document ordinal, original
row ordinal and sequence. This prevents cross-project PC-only merges and stale
event identity. Invalid schema, noncanonical instruction/PC, reordered events and
out-of-range contexts are rejected without adding synthetic data. Maximum accepted
presentation is eight source documents / 200,000 records; a truncated UI is
explicitly labelled. Search operates on an explicit button click in `Task.Run`
with cancellation and returns at most 5,000 rows; the initial view contains
at most 500. Data order is unchanged; optional view sorting retains original ordinal.

`WorkbenchContent` hosts separate `Ux08ProcessorOverview` and
`Ux08RetireExplorer` Reactor components, using **finite-height keyed WinUI
ListViews, not an outer unbounded ScrollView**. Mismatched workspace identity,
graph snapshot or revision falls back to the legacy panels until the correct
projection is available. The old CPU module list and old retire rendering remain
in the source as rollback fallback. No tool launching, file reading, CPU stepping,
register filling, inferred names or verification status promotion is introduced.

## UX-ID coverage (implementation status, NOT acceptance sign-off)

| ID | Status | Bounded behavior / evidence |
|---|---|---|
| UX-143 | Partial | Processor Overview from accepted graph project/snapshot, counts actual published nodes, not validated CPU microarchitecture |
| UX-144 | Partial | Exact `Instantiates` edges supply only unambiguous parent IDs; no inferred hierarchy |
| UX-145 | Partial | Published `Memory`, `InputPort`, `OutputPort`, `Operation`, `IpBlock` node kinds; ALU/Control functional classification not in typed contracts |
| UX-146 | Blocked (upstream) | No workspace-bound typed CPU probes: explicit NoData/NotRun, never fabricated 4×8 lane grid |
| UX-147 | Partial | Keyed, finite-height virtualized retire ListView, sequence/context/PC/instruction/cycle/source; **decoded opcode and absolute timestamp absent** |
| UX-148 | Partial | Observed context counts and context filter; no implied four-context occupancy or lane attribution |
| UX-149 | Partial | Off-dispatcher PC/instruction-bits/sequence search and UI-only sort with preserved evidence index; true decoded opcode absent |
| UX-150 | Partial | Existing local candidate Golden/RTL diagnostic shown with NotRun/Unqualified text; no independently published comparator verdict |
| UX-151 | Blocked (upstream) | No qualified checker/assumptions/scope/first-mismatch publication in workspace API; no promoted local mismatch |
| UX-152 | Blocked (upstream) | No exact retire-event → source/RTL mapping; shows Unmapped, never jumps by matching PC |
| UX-153 | Partial | Finite-height trace-local cycle timeline from only present `Cycle` fields; no clock period or wall timestamp inferred |
| UX-154 | Implemented (code, QA NotRun) | Separate incomplete/unknown list mode and filter; missing cycle/slot preserved and counted |
| UX-155 | Partial | Counts observed retire contexts and records with qualification; no assertion of CPU SMT/lanes availability |
| UX-156 | Blocked (upstream) | No explicit matching clock/time domains between retire and VCD; waveform sync stays Blocked |

All additional phase checks: source/run/lane/time provenance is only exposed
where actually published; no independent first mismatch proof is asserted;
source/RTL/waveform cross-links remain unmapped. Foreign digests, name matches,
stale revisions, absent relationships and candidate PASS cannot create proof.

## Test evidence

**Execution on authoring host:** Linux x86_64, `dotnet`, `csc`, `mono`
not installed. Windows host, WindowsAppSDK, WinUI GUI, Narrator and physical
EDA datasets not available. **Nothing below is claimed PASS.**

| Check | Exact command or scenario | Result |
|---|---|---|
| Headless semantic smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/Ux08Smoke/Ux08Smoke.csproj -c Release` | **NotRun** (no SDK) |
| WinUI Release | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** (Linux, no SDK/WinUI host) |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| Windows UI click-through | Load real published CPU/retire bundle; switch views, filter, sort, select, reload, cancel | **NotRun** |
| Negative snapshots | Empty, corrupted, mismatched, stale, watcher race, ambiguous exact relation | **NotRun** (in-memory smoke cases written, not executed) |
| A11y | Tab/Shift+Tab, Narrator/AutomationNames, High Contrast, Light/Dark, DPI 100/150/200% | **NotRun** |
| Performance | Real 10k/100k events, virtualization/recycling, p95 latency, allocation, scroll | **NotRun** |
| Screenshot | Accepted real event + incomplete/unknown + stale states | **NotRun** — no screenshots fabricated |
| GitHub CI | Baseline master combined status and workflow listing | No status contexts / workflow runs reported |

**Headless smoke source tests written** (not executed): empty data, missing
cycle preservation, only published SMT contexts, explicit module-instance edge,
project/snapshot/revision-scoped event keys, PC filter, context filter,
incomplete filter, evidence-order preservation under UI sorting,
noncanonical PC, reordered sequence, context out of range, forged
`verified` disposition. These tests do not verify XAML/WinUI behavior.

## Open prerequisites and risks

1. An independently inspected/pinned `cwstudio.cpu-probes/v1` artifact,
   `CpuInspectionSnapshot` exposed through an accepted session (currently
   absent); producer attestation remains external, and fixture schema alone is
   not evidence.
2. Versioned exact retire-event identities mapped to source/RTL with digests;
   a trace-local PC is not a cross-run source identity.
3. A published qualified checker result with issuer, goal, assumptions, scope,
   source/evidence digests and first mismatch; candidate aligner is insufficient.
4. An explicit trace↔waveform clock/time-domain relation before synchronization.
5. Windows-host native ListView compile/runtime/UIA, keyboard, DPI, High Contrast,
   and real-data performance acceptance. Without these the UX phase **remains open**.
6. No CI workflow file may be modified under this UX08 scope.

## Safe rollback

Revert this UX08 PR (all files are WinUI-local). Alternatively disable the new
`WorkbenchContent` UX08 routing and retain the legacy `CPU Inspector` /
`Retire Traces` switch cases. No on-disk project artifacts, HDL/HWIR/RTL,
trace bytes, ToolProviders, external tool pins or security state have been
modified. Do not merge pending a Windows Release build and real UI acceptance.
