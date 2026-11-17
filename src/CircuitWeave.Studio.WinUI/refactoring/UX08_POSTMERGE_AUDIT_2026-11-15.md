# UX08 post-merge audit — 2026-11-15

## Change boundary and verified baseline

- Parent PR: #11; GitHub reports **merged** (merge commit `e1a59f1057a27971257c4cbfae0dfde8d9617023`).
- Master HEAD inspected before edits: `abbea2646ebabce1d4becd3e7bbf04d44eae3319`.
- Follow-up branch: `fix/ux08-postmerge-semantic-gates-20261115`.
- Current normative specification: `refactoring/UX08-cpu-retire.md` including additional 2026-11-15 provenance/evidence checks.
- Read-only references: `refactoring/README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`,
  `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`, and
  `TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md`.
- Code modifications strictly inside `src/CircuitWeave.Studio.WinUI/**`.
  No Contracts, Integration, Traces, HybridCpuInspector, producer, providers, CI, external binary or other repo writes.

## What was already implemented in merged PR #11

`Ux08Projection` bound keys to accepted project/snapshot/revision/document/ordinal.
`Ux08ProcessorOverview` rendered typed nodes/declared structural parent edges.
`Ux08RetireExplorer` rendered finite-height keyed Reactor `ListView`, source/context filters,
candidate diagnostics, incomplete counts, and trace-local observations.
`Ux08Smoke` included headless negative cases. Legacy CPU/Retire panels remained as fallback.
The original PR correctly declared Windows compilation and GUI performance as **NotRun**.

## Issues found and corrections in this follow-up

| Severity | Found in master | Correction |
|---|---|---|
| High | `Ux08Projection.Build` and `DescribeRetire` exceptions ran inside workspace admission, potentially refusing an otherwise valid accepted snapshot | Isolate UX08-only failures; preserve published session, set NotRun or use legacy panel, never run a hardware evaluator |
| High | Cycle timeline sorted events from all source documents together with no confirmed Golden/RTL clock correspondence | Require one explicit source plus Apply; `Timeline` fail-closed helper rejects unfiltered/mismatched sources; no cross-run cycle sorting |
| Medium | Incomplete mode was derived from an initial 500-row list; later missing-time events could be invisible until a manual search | Build a pre-indexed bounded incomplete preview over the entire accepted row set off-dispatcher |
| Medium | `Nodes.ToDictionary(n => n.Id)` threw on duplicated/untrusted graph IDs; malformed graph metadata could bypass UI fallback | Skip missing/ambiguous IDs and their inferred hierarchy; graph selection never resolves a duplicate by name |
| Medium | Retire row was a single long button label, not an identifiable table of fields | Add explicit headers/finite-width columns: source, sequence, SMT, PC, instruction bits, cycle; selected details retain full identity |
| Medium | Projection didn't enforce the existing 4096-character text bound of retire reader if handed a constructed session object | Validate candidate row string lengths fail-closed |
| Evidence gap | Original headless smoke omitted >500 late-incomplete, mixed clock-domain and duplicate ID tests | Add these semantic negative cases (source written, execution still NotRun) |

No claim is made that `Instruction` is a decoded opcode, `Cycle` is physical time,
or `SlotClass` is a lane ID. All observed retire values remain candidate
`Unqualified/NotRun`; a local difference is **not** qualified first mismatch proof.

## All 14 UX IDs — actual status after correction

| ID | Status | Evidence / test |
|---|---|---|
| UX-143 | Partial | Graph-derived processor overview, typed node counts; Windows click-through NotRun |
| UX-144 | Partial | Explicit `Instantiates` edge-based parent mapping, duplicate/multi-parent fail-closed; smoke source |
| UX-145 | Partial | Typed published memory/ports/operations shown; ALU/Control functional taxonomy not in existing exact contract |
| UX-146 | Blocked (upstream) | Current `StudioWorkspaceSession` has no admitted typed CPU probes; NoData/NotRun, no synthetic 4x8 grid |
| UX-147 | Partial | Keyed finite-height `ListView` with separate identity/sequence/SMT/PC/instruction/cycle columns; no decoded opcode or timestamp fields |
| UX-148 | Partial | Context observation counts and exact context filter, no invented occupancy |
| UX-149 | Partial | User-triggered off-thread PC/raw-instruction/sequence filter and view-only sort; original evidence ordinal/key retained |
| UX-150 | Partial | Local candidate comparison rendered as NotRun/Unqualified; independent published comparison absent |
| UX-151 | Blocked (upstream) | No qualified first mismatch checker/assumptions/scope/digest in session; never promote local alignment |
| UX-152 | Blocked (upstream) | No retire-event→source/RTL exact relation; Unmapped, disabled navigation |
| UX-153 | Partial | Document-local cycle timeline from published cycle, explicitly one source; no time conversion |
| UX-154 | Implemented in code / QA NotRun | Distinct incomplete/unknown view; >500 late unknown regression in headless smoke source |
| UX-155 | Partial | Counts by observed context, unknown CPU/lane availability clearly labelled |
| UX-156 | Blocked (upstream) | No admitted retire↔VCD time/clock mapping; waveform sync remains disabled |

Additional provenance checks: event identity includes accepted project, snapshot,
revision, candidate document and original event ordinal, never PC alone.
No source/run/lane assertion is inferred beyond what the accepted trace explicitly
publishes. Cross-layer transitions, foreign digest correlations, and purported
`PASS` evidence remain unavailable rather than rendered as exact/verified.
No new oracle, RTL simulation, Roslyn stepping, external execution or native
security approval is added.

## Actual tests performed vs NotRun

| Gate | Command / scenario | Result |
|---|---|---|
| GitHub merge audit | Read #11 merge metadata and latest master HEAD | **PASS** (connector metadata) |
| Scope | Compare master to follow-up branch | Pending final PR diff review |
| Static source review | Exact published `StudioWorkspaceSession`, `StudioRetireEvent` and `CpuProbeReader` contracts | **PASS** (contract inspection only) |
| Reactor `ListView<T>` API | Read published Microsoft.UI.Reactor preview.18 collection/controls docs | **PASS** (documentation only, not binary API compile) |
| Headless semantics | `dotnet run --project src/CircuitWeave.Studio.WinUI/Ux08Smoke/Ux08Smoke.csproj -c Release` | **NotRun** (SDK absent on authoring host) |
| WinUI Release x64 | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** (no .NET SDK or Windows host) |
| Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| GUI + accessibility | Real app, keyboard, focus, Narrator, High Contrast, Light/Dark, DPI 100/150/200% | **NotRun** |
| Actual performance | 10k/100k genuine records: scroll/recycling/p95/heap, stale/cancel reload | **NotRun** |
| Windows screenshots | Real UI screenshots for positive, empty, stale and incomplete cases | **NotRun** (no screenshots fabricated) |
| GitHub Actions | Master Actions workflow runs and combined commit checks | No checks/runs returned |

Host used for this review: Linux x86_64, `git` available,
`dotnet`, `csc`, `mono` and native Windows GUI unavailable.
No operation was executed on actual user machine. **Do not merge on the basis
of source review alone.**

### Windows manual acceptance checklist

1. Build above two projects in Release on a pinned Windows/.NET 11 host.
2. Open an actual admitted project with Golden and RTL candidate documents.
   Inspect original order, document-local cycle and selected event provenance;
   verify waveform and source/RTL jumps remain **Unmapped**, never auto-launch.
3. Switch modes before and after Apply. With two sources, All source documents
   must **not** show a combined cycle timeline. Selecting one source then
   applying allows only that source's cycles.
4. Use an artifact with >500 events and first absent `cycle` after row 500;
   incomplete mode must show it without zero fill.
5. Test corrupt/unavailable/stale/empty probes and app watcher/manual-load races:
   valid previous capture retained; no fake SMT/lane/register state.
6. Verify keyboard, Narrator, High Contrast, Light/Dark and 100/150/200% DPI;
   watch row focus after filter/sort, long IDs, narrow viewport and real 100k dataset.
7. Capture measured scrolling latency, memory, realized elements and actual screenshots;
   explicitly report Fail/Pass/NotRun rather than inferring from source.

## Upstream blockers and rollback

The existing `StudioWorkspaceSession` does not expose an inspected
`CpuInspectionSnapshot`. The standalone `CpuProbeReader` depends on an
independently admitted artifact identity and explicitly labels its topology
example as **conceptual, not evidence**. No request to change it is made here.

Exact retire→source/RTL, qualified mismatch evidence and retire↔waveform
clock/time-domain relation require upstream contracts and independent
admission/authority. They are **Blocked outside WinUI scope**.

Rollback this follow-up PR to restore the merged UX08 view; or disable the
UX08 routing in `WorkbenchContent` to fall back to the legacy read-only
CPU/retire panels. Published HDL/HWIR/RTL/evidence data and external security
policy remain untouched.
