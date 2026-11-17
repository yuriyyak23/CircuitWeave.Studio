# S04 Optimization — inspected baseline and staged delivery

> Scope: **CircuitWeave.Studio / UIv2 only**. Source examined on `master` at
> `e5ac195dfe072e3af20bf03bbb8eeae76eb53e36` (2026-11-17).
> Strategy documents are **targets**, not shipped functionality.
> The S04 page must never execute a compiler, EDA tool, or external viewer.

## Baseline inventory (actual accepted data)

| Field / capability | Producer P09 / EXT16 | Accepted StudioWorkspaceSession | S04 UI behavior |
|---|---|---|---|
| MLIR artifact ID, kind, actual SHA-256, byte count | Published artifact transport | `Artifacts` contains inspected MLIR refs with actual SHA/size | Enforces exact ID/digest/size |
| Decoded MLIR text, read failure | Not a pass receipt | `MlirPreviews`: at most 8, UTF-8 only, 1 MB loader guard, `UnavailableReason` | Bounded read-only text, search, lexical outline |
| Artifact origin/path | Published artifact path | `StudioArtifactInspection.AbsolutePath` / `StudioMlirPreview.AbsolutePath` | Details, never auto-read |
| Pass ID / module ID / wave | `HardwareModulePassExecutionRecord` has `PassId`, `ModuleId`, `Wave`, `CacheHit` | **Not published/admitted as a journal** | **Pass history unavailable** |
| Scheduling mode/dependencies | `HardwarePassDefinition` + planner `HardwarePassPlan` has FullyParallel / BottomUp / Serial | No pass graph/plan/journal | No invented order or waves |
| Actual canonical per-pass input/output digest pair | P09 cache may carry module input/output SHA via qualified codec; EXT16 candidate has input/output text SHA | **Not linked to an immutable executed pass** | No before/after pass diff |
| Options / target / tool / policy SHA | P09 pass/configuration and EXT16 tool pin contain *different* source-of-truth values | No typed per-pass publication linking them | No attribution |
| Status / failure / start/end / duration / worker count | P09 returns run records on success or throws typed errors; concurrent options exist; EXT16 candidates are candidate-only | No admitted per-pass results/timing | Execution **NotRun** as *observed in this UI*, not a claim that no executor ever ran |
| Proof / semantic equivalence / PPA | Independent verifier and Stage 8 reports required | No S04 authority | Evidence **Unqualified**; no area/frequency/power claims |

Key sources: `src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs`,
`StudioWorkspaceSession.cs`, `src/CircuitWeave.Orchestration/HardwarePassPlanning.cs`,
`PassExecution/DeterministicHardwarePassExecutor.cs`,
`PassExecution/PassContentCache.cs`,
`PassExecution/External/ExternalOptimizationCandidateExecutor.cs`,
and `docs/implementation/P09_Deterministic_Pass_Execution.md` in CircuitWeave.

**Important:** The existence of EXT16 `ExternalOptimizationCandidate.InputSha256`/
`OutputSha256` or P09 cache digests does *not* license the UI to pair MLIR
artifacts or claim an executed pass. These are distinct producer-local contracts.
`StudioPublishedBuildState` is also only a non-attested diagnostic sidecar,
not a typed pass journal.

## Implemented UIv2 vertical slice (S04-A)

- Existing `OptimizationWorkspacePage` now displays a content-first read-only
  MLIR file viewer. Local, case-insensitive search, bounded pages, and lexical
  `module` / `hw.module` / `func.func` headings aid navigation. Headings are
  **text markers**, not semantic MLIR parsing or published module specialization.
- Dedicated immutable UI key is `(projectId, acceptedRevision, artifactId,
  inspectedSHA256, viewKind)`. A stale key cannot select a new publication, and
  search/page positions are scoped to that key. The accepted snapshot revision
  comes from `DocumentWorkspace.Revision` via `WorkspaceRouter`.
- Only `StudioWorkspaceLoader`-accepted MLIR inspections/previews participate.
  Duplicate artifact/previews, invalid SHA, disagreeing declared/observed
  SHA/size, mismatched preview path/SHA/size and missing preview **fail closed**
  with an explicit Unsupported state. There are no direct disk reads.
- At most 96 inspected artifact rows, 48,000 decoded characters, 1,000 lines,
  384 characters/line, 42 lines/page, 80 lexical markers and 40 search hits.
  Projection is cached for the current session and revision rather than
  rebuilding on each Reactor search interaction.
- No project, no MLIR artifact, unsupported preview, and refused refresh/stale
  each present a distinct fallback. Pass history is always explicitly
  unavailable; no fake timing, status, metrics or planner wave timeline.
- This adds no new `cwstudio` schema and does not touch CircuitWeave/Core,
  the old WinUI application, ToolBridge or any executable integration.

## S04-B — upstream-only producer requirement

See [S04_PRODUCER_JOURNAL_REQUEST.md](S04_PRODUCER_JOURNAL_REQUEST.md).
This is a **request/contract proposal**, not an admitted or implemented schema.
Do not implement or import ad-hoc pass JSON in this UI branch.

## S04-C / S04-D follow-up UI slices, blocked on real journal

1. After a separate CircuitWeave publication and Studio Integration admission
   change, validate the versioned journal against the exact immutable artifacts,
   tool/target/policy pin, module specializations, canonical digests, and
   deterministic pass/wave/dependency/barrier ordering. Any inconsistency blocks
   comparison (never guesses by file name or module title).
2. Only then offer filtered pass timeline + inspector and paired read-only
   before/after diff. Linked selection requires stable published node IDs and
   exact input/output version identity; otherwise split viewers remain independent.
3. Require actual Windows 11 x64 visual/screenshot/UIA/Narrator checks at
   1366×768 and 1440×900, Light/Dark/System/High Contrast, DPI 100/125/150/200;
   benchmark p95 on a named Windows host and test cancellation/large snapshot
   load. No benchmark values are fabricated in this PR.
4. Add malformed journal fixtures: missing child specialization, dependency
   cycle, noncanonical order, absent bottom-up barrier, changed tool/target SHA,
   interrupted worker, partial result, inconsistent output digest, stale
   generated view. **Blocked** until versioned producer journal is admitted.
   A consumer must not display a partial run as Completed.

## Reproduction and QA status

Environment available to author: Linux container with **no dotnet SDK** and no
Windows/WinUI runtime. GitHub source inspection and code authoring occurred.
Synthetic pure-model smoke cases were **authored, not executed**.

From repository root on a compatible Windows 11 x64 / VS 2026 / .NET 11 host:

```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2 -c Release -- --project C:\\accepted\\studio.project.json
```

| Gate | Status | Evidence / blocker |
|---|---|---|
| Code/source inventory | Complete for cited S04 surfaces | GitHub master contents read |
| Unit/contract negative smoke | **NotRun** | Source committed; local .NET SDK absent |
| Native WinUI build | **NotRun** | Windows/.NET 11 toolchain absent |
| Screenshots / DPI / themes / UIA / Narrator | **NotRun** | Windows desktop runner absent |
| Windows p95 performance metrics | **NotRun** | Named physical Windows benchmark host absent |
| External tools | **Blocked (by design)** | No S04 execution permission; zero tools requested |
| Independent HW verification | **NotRun** | No verifier or admitted evidence invoked |
| S04-C pass execution diff | **Blocked** | No accepted versioned pass execution journal |

Synthetic smoke inputs under `tests/CircuitWeave.Studio.UIv2.Smoke` are
**test-only** and do not constitute a real hardware build, trace or proof.
A passing smoke/build, if later observed in CI, would not by itself
qualify hardware correctness.
