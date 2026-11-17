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
- Initial S04-A: at most 96 inspected artifact rows, 48,000 decoded characters, 1,000 lines,
  384 characters/line, 42 lines/page, 80 lexical markers and 40 local search hits.
  See Functional Stage II below for newer caps and actual workbench features.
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

---

# S04 functional stage II — independent MLIR workbench and journal gate

**Branch base:** `master` at `ee0f999c6f9a449fb2e30d9985c6a9fd9a938757`,
rechecked 2026-11-17 (supersedes the older S04-A inspected SHA).
**Scope:** UIv2 `Optimization` pure projections, native workspace, smoke, docs;
old WinUI, Core, Studio Integration loader and other S01–S08 routes unchanged.
No autonomous subagents were available; contract/legacy/UX/security/integration
checks were completed sequentially. **No SDK or native Windows test result is
represented as a PASS.**

## Verified accepted-session fields and blockers

- `StudioWorkspaceSession.Project.ProjectId`, `StudioWorkspaceSession.Artifacts`
  (`StudioArtifactInspection.Artifact.Id/Kind/Sha256/ByteLength`,
  `AbsolutePath/ActualSha256/HasDeclaredDigest/ActualSize`);
  `MlirPreviews` (`ArtifactId/AbsolutePath/Sha256/Size/HasDeclaredDigest/Text/UnavailableReason`).
  `StudioWorkspaceLoader.OpenAsync` accepts only validated
  `studio.project.json`, pins inspected copies and permits at most eight UTF-8
  MLIR text previews with a 1 MB **byte** guard; absent/invalid previews remain
  unsupported. Accepted `DocumentWorkspace.Revision` is routed to S04.
- `BuildState`, source-map, RTL previews, candidate receipts and MLIR order
  **do not** provide deterministic per-pass output pairs.
  `HardwarePassPlan.Waves` is a scheduling plan, not an executed journal;
  P09 `HardwareModulePassExecutionRecord` is not a published immutable
  per-pass IR transition. EXT16 candidate `InputSha256/OutputSha256` and
  P09 cache digests are different producer-local contracts; neither authenticates
  an S04 pass transform. See
  [proposed exact journal contract](Contracts/S04_PASS_EXECUTION_JOURNAL_PROPOSED.md).
- No `StudioWorkspaceSession.PassExecutionJournal` field exists in this base;
  no arbitrary JSON/sidecar reader or dynamic feature gate was added.
  `Execution: NotRun (no admitted journal observed)` is UI availability,
  **not** proof that no producer process ever executed.

## Functional changes and operator tasks

- `OptimizationPreviewProjector.cs`: retains strict project/revision/ID/SHA,
  declared/observed SHA/size, exact preview path and duplicate refusal.
  Provides decoded UTF-16 line offsets and explicit partial-line flags, scans
  at most **1,000,000 UTF-16 units, 20,000 lines, 384 displayed characters per
  line, 160 lexical markers**, 42 lines/page; up to 96 artifact inspection
  rows, each preview limited by loader. Processing is cancellable and performed
  in a worker upon a session/revision change.
  **Important:** displayed text is a bounded decoded projection, not original
  bytes. The inspected SHA remains the original loader-inspected byte digest.
- `OptimizationWorkbenchProjector.cs`: global search across accepted captures,
  24 hits/artifact and 96 total, each hit tagged with exact artifact key and
  *lexical only* nearest marker. LCS text comparison uses **42×42** page-window
  DP and at most 84 displayed rows; lines are left-only/right-only/unchanged
  *text*, not stable IR nodes. Copy at most 128 displayed rows with inspected
  SHA/project/revision/status and decoded offsets; refuse multiline ranges
  containing shortened/partial lines. Tabs are keyed by
  `(projectId, acceptedRevision, artifactId, digest, viewKind)`, with an
  independent right pinned artifact; identical filenames/module labels cannot
  authorize mapping.
- `OptimizationWorkspacePage.cs`: keeps the existing MenuBar/TabView shell,
  uses central native WinUI Grid star sizing instead of fixed-width text
  column and 360-DIP code pane. Explorer opens exact MLIR document tabs or
  pins a **distinct** right capture. Workbench supplies find, find-all,
  go-to decoded line, lexical marker jump, page-window diff and bounded
  copy with provenance; Inspector contains actual identity, SHA, size,
  decoded offset, availability axes and missing journal reason.
  Initial artifact appears without opening a second shell.
  Search/index results are cancelled on new query/revision and UI-stamped by
  session/revision/query; no file I/O, MLIR parser or EDA executable occurs in
  UI Render.
- Operator tasks: select accepted MLIR → read and page; search current or all
  decoded previews → open exact hit; pin second inspected capture → independent
  side-by-side diff windows; select line → inspect offset/SHA → copy bounded
  visible range. On NoProject/NoMLIR/Stale/Unsupported, use File > Open
  validated publication or republish a missing producer artifact.

## Reuse matrix (legacy inspection, no wholesale code copying)

| Legacy code | Decision | Why |
|---|---|---|
| `CodeViewerModel.CodeLine/CodeDocumentModel` | **Adapt pure projection** | UTF-16 offsets, partial decoded-line semantics, bounded paging and copy; S04's own exact MLIR capture admission remains the source of truth |
| `CodeDocumentView` | **Adapt UX idea** | Native code rows/line navigation, clipboard via explicit user action; do not port old WinUI props or unrelated code/lexer |
| `ComparisonProjection` | **Extract invariants only** | Both sides must be independently admitted; common labels are not identity; no area/PPA/equivalence claims. Old graph source-map comparison is **rejected** for MLIR pass diff |
| Old source/optimization workbench/executor | **Reject** | Would import new authority, broad runtime or external launch into UIv2 |

## Acceptance status by requested task

| Item | Status | Evidence / blocker |
|---|---|---|
| 1. Source-of-truth P09/EXT16/session audit | **Completed (source audit)** | Matrix above and typed proposal; Core unchanged |
| 2. Exact MLIR tabs + independent side-by-side capture compare | **Completed (code), Windows QA NotRun** | `OptimizationDocumentTabs`, `ComparePage`, native page |
| 3. Line offsets/lexical outline/find all/copy with status | **Completed (code), QA NotRun** | bounded model and UI |
| 4. Proposed versioned journal DTO/admission policy | **Completed (proposal only)** | `docs/Contracts/S04_PASS_EXECUTION_JOURNAL_PROPOSED.md`; **not** accepted API |
| 5. Producer-proven pass Timeline | **Blocked** | no accepted journal/session field; visible "Pass history unavailable" |
| 6. Per-pass input/output diff + stable canonical node mapping | **Blocked** | no digest-bound pass pair or published node mapping; independent lexical text diff implemented |
| 7. Legacy code/compare reuse | **Completed (review), Partial (adaptation)** | no executor/reader copied; view/model ideas adapted |
| 8. Four axes/status/failure/epoch | **Partial** | NotRun/Unqualified/NotInspected, exact SHA and stale guards; malformed journal validation remains producer/Integration blocked |
| 9. Native QA/scale/GUI/measurements | **Partial (test source authored), NotRun** | 1MB, large lines, duplicate IDs, wrong SHA, cancellation smoke; no Windows runner or measured p95 |

## QA ledger: statuses not inferred from source edits

| Gate | Current status | Reproduction or requirement |
|---|---|---|
| Pure smoke (old + new negatives) | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release` |
| Native .NET 11 x64 restore/build | **NotRun** | `dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx`; `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64` |
| Real HybridCPU accepted MLIR screenshot | **NotRun** | no real publication mount or Windows desktop runner available to author |
| UIA/Narrator, Light/Dark/High Contrast, DPI 100–200%, keyboard | **NotRun** | Windows 11 desktop manual/automation required |
| 1366×768 / 1440×900 and native p95/RSS | **NotRun** | named benchmark host missing; no invented numbers |
| No EDA invocation on passive navigation | **Static source: no launches added; runtime assertion NotRun** | instrument approved tool host/process monitor on Windows |
| Actual pass execution, equivalence and Stage 8 PPA | **Blocked / NotRun** | no accepted journal, independent oracle or physical result |
| No automatic merge | **Required** | Draft PR remains review-only |

**Negative fixture coverage authored (TEST-ONLY):** two identically named MLIR
artifacts with different SHAs, wrong declared SHA, wrong preview SHA, duplicated
IDs, altered project/revision, cancellation, search starvation, 1MB large
line/partial copy, bounded 20k-line inventory and independent page-window diff.
A synthetic smoke fixture is not a hardware compilation or independent
verification result.

**Open upstream dependency:** versioned, transactionally published deterministic
pass execution journal with canonical IR input/output references, exact run
context, specialization/child barriers, ordered observed steps, tool/target/
policy identity, failures/timing and producer-owned admission in Studio
Integration. Only after that separate review is a verified pass-pair timeline
eligible for a new UI consumer PR. This Studio change does not implement
or silently activate unsupported journal JSON ingestion.


## Draft PR #17 — observable GitHub Actions result (2026-11-17)

The initial pull-request head triggered two workflows:
- [UIv2 Windows build and smoke #44145259822](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44145259822): **Failed (cause unknown)**. The GitHub job result exposes no steps and the job-log retrieval returned 404 BlobNotFound. Neither a successful restore/build/smoke nor a compiler diagnostic can be claimed from that result.
- [External tools no-EDA validation #44145259780](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44145259780): **Failed (cause unknown)** with likewise no steps or downloadable job log. This is NOT evidence of an actual EDA process launch.

This initial result applies to the then-current PR head `926f4c6fd3a669e02df35d42c6b40d6049d60f25`. Later commits require their own workflow review. The local Windows GUI, p95, screenshot and UIA gates remain **NotRun**. The PR remains **Draft**, not accepted for merge on these inconclusive CI failures.
