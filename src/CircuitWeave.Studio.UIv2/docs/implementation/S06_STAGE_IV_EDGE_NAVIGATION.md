# S06 — functional iteration IV: exact indexed previous/next VCD edge

**Date:** 2026-11-17. **Repository:** `yuriyyak23/CircuitWeave.Studio` only.
**Base:** `master` at `7bcc4c2c6a28d7d10971577e55ea5398980f77c9`.
**Status:** implementation committed to [**Draft PR #27**](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/27); do not infer merged, built or Windows GUI accepted.
**Strategy:** [S06](../strategy/06-SIMULATION.md), [trust semantics](../strategy/DATA-AND-TRUST.md),
[acceptance](../strategy/ACCEPTANCE.md). Previous implementation:
[S06 phase II](S06_PHASE_II_INDEXED_VIEWPORT.md),
[S06 phase III](S06_CURSOR_SEARCH_STAGEIII.md).

## Retained published data and trust boundary

The UI takes its only waveform from a `StudioWorkspaceSession` accepted via
`StudioWorkspaceLoader` and a unique `StudioWaveformArtifactSelection`: contained
path, expected/actual SHA-256 and byte size. `PinnedVcdIndex` and
`VcdTimelineIndex` represent a validated bounded ASCII VCD subset; `Signals`
and `Timeline` are its bounded published preview. The index records
`ulong` timestamps, exact hierarchical signal IDs, alias VCD codes and sparse
checkpoints, plus a timescale **only if supplied in the accepted VCD bytes**.

Hash and size prove identity of bytes, **not** real RTL run provenance, a
qualified clock, reference-equivalence, hardware correctness or independent
verification. A preview has no independent physical timebase; missing timescale
means raw `ticks` only. Neither viewing nor navigating starts any simulator,
EDA process or external GTKWave.

## Before / after user journey

**Before:** `Prev edge`/`Next edge` navigated `WaveformPreviewIndex.Adjacent`
or the currently displayed `WaveformIndexedRow.ObservedPage`. Once the
SHA-checked page ended at 100 events, the navigation reported a pending
edge, even if a valid neighboring event existed later in the same VCD.

**After:** when a current `PinnedVcdIndex` exists, the buttons perform an
explicit cancellable `PinnedVcdSummary.ReadAdjacentAsync` query. The
`VcdIndexedReader` seeks from the **same exact code's** sparse checkpoints,
scans at most 32 MiB, and selects the nearest **strictly earlier/later raw
VCD tick**. Same-tick transitions are skipped as neighbors, while their actual
values remain accessible from `Probe exact tick`. Aliases observe the same
code, but the returned row retains the exact selected signal ID. No
interpolation, generated clock, inferred missing edge, or page extrapolation.

Three outcomes are deliberately distinct:

| Result | UI decision |
|---|---|
| `Complete=true`, exact `Transition` | Seek its observed timestamp, keep the same logical waveform window/zoom |
| `Complete=true`, `Transition=null` | Show **start/end of observed VCD signal**; leave cursor unchanged |
| `Complete=false` | Show **Unresolved: 32 MiB bound**, leave cursor unchanged; never claim end of signal |
| Wrong SHA / invalid ID / changed revision / cancellation | **Blocked** or cancelled with no timestamp commit, no evidence promotion |

The UI owns a dedicated edge cancellation token and monotonically increasing
request ticket. Active project, snapshot revision, accepted index, exact signal
name and cursor tick are dependencies. Any change cancels pending navigation;
old completions cannot change cursor or diagnostic. All file IO and SHA hashing
run in `Task.Run`, not in Reactor `Render()`. Edge/probe/index operations
are not silently concurrent; pending state is visible via the cursor inspector.

## Exact changes

1. `src/CircuitWeave.Studio.Traces/VcdIndex/VcdIndexedReader.cs` —
   `VcdIndexedAdjacent` and `ReadAdjacentAsync` using code-specific markers,
   including first-code-event fast start, last marker <= tick for next,
   strictly preceding marker for previous, conservative 32 MiB scan bound,
   cancellation, stale index metadata and exact name checks. Uses the existing
   `VcdEventScanner`; **no new HDL/VCD parser**.
2. `src/CircuitWeave.Studio.Traces/VcdIndex/PinnedVcdSummary.cs` —
   `ReadAdjacentAsync` fully SHA-checks bytes before and after the bounded query
   and validates the exact tick range.
3. `src/CircuitWeave.Studio.UIv2/Views/SimulationWorkspacePage.cs` —
   native Prev/Next wiring, pending indicator, disabled actions during pending
   probe/index, exact status and epoch/cancellation guards; preview behavior
   retained when no trusted indexed VCD is loaded.
4. `tests/CircuitWeave.Studio.UIv2.Smoke/WaveformSmoke.cs` —
   test-only on-disk VCD cases covering cross-100-event navigation,
   same-tick alias strictness, 1050 events across 512-event per-code checkpoint
   boundaries, independent quiet bus vs busy scalar, upper `ulong` boundary,
   before-first/end-of-trace, invalid case-sensitive ID, cancellation and
   stale full SHA. The fixtures are **synthetic observations, not simulation
   evidence**.

**Not done:** full arbitrary-window dense multirow pagination/decimation
(no false complete plot), drag-and-drop row reorder, pointer scrub,
automated cursor probing, per-edge keyboard focus conventions, approved external
viewer one-use host, or retire/Golden/RTL mapping. These remain separate
workstreams; an exact VCD neighbor does not establish a `clock edge` or
a `retire cycle` without producer-provided mapping.

## Validation matrix and explicit status

| Gate | Status / rationale |
|---|---|
| Scope: no Core/StudioRoot/WorkspaceRouter/legacy WinUI changes | Source diff review required; restricted to Studio Traces, UIv2, smoke, docs |
| Index 512 marker and quiet code | Test-only on-disk smoke *added*; **NotRun locally** |
| Same-tick aliases; strict < and > | Test-only on-disk smoke *added*; **NotRun locally** |
| Changed VCD SHA; wrong signal ID; cancelled query | Negative smoke *added*; **NotRun locally** |
| `ulong.MaxValue`, no overflow | Negative smoke *added*; **NotRun locally** |
| Windows x64 .NET 11 build | **NotRun locally**; no dotnet SDK in connected runtime |
| GitHub Actions Windows smoke | **Failed** on Draft head ([UIv2 #44158963869](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44158963869), [External Tools #44158963942](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44158963942)); job steps empty, logs HTTP 404 BlobNotFound, cause **unknown**; this is not a compiler diagnostic |
| Native 1366×768 / 1440×900, 100/125/150/200% DPI | **NotRun**; screenshots and keyboard/UIA/Narrator inspection required |
| Mouse/keyboard focus, 100k events, p95/RSS | **NotRun**; actual measurements required |
| No external EDA launches | **No new call sites in code**; native process instrumentation **NotRun** |
| Qualified simulator/evidence | **NotRun/Unqualified**; no producer receipt or independent verifier |

Windows operator commands:

```pwsh
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.VcdIndex.Smoke -c Release
```

Manual native QA: load a hash-checked accepted project, pin a busy scalar and
a quiet bus; index VCD, position cursor at 100th/101st event, request next,
previous and exact-tick probe; cancel mid-query by switching project/signal;
mutate source on disk after capture and confirm blocked, with **no untrusted
result displayed and no external process launched**. Test a missing timescale
to confirm labels show ticks, not invented ns.

## Phase implementation status

- **S06-A**: source implementation merged (bounded preview / signal tree / native canvas).
- **S06-B**: source implementation merged from #18 and #24; this Draft extends
  indexed navigation beyond current 100-event page. Windows UI acceptance
  independently **NotRun** in this environment.
- **S06-C**: **Blocked** — exact versioned RTL/VCD/Golden run, cycle/retire,
  clock/reset, and oracle digests/IDs are not admitted for a trustworthy comparison.
- **S06-D**: **Blocked** — no UIv2 one-use approved pinned external-viewer host.
- **S06-E**: **Partial** — worker search, bounded row paging/cancellation, native
  UIA labels and exact edge navigation in source; DPI/accessibility/performance
  screenshots and no-process execution QA still **NotRun**.

DoD for the entire phase **has not been reached**. A running Studio UI is not
a proven real RTL simulation, formally verified result, or native acceptance
test of this new change.
