# S04-D — bounded MLIR navigation and independent text-diff UX

**Scope:** `yuriyyak23/CircuitWeave.Studio`, new UIv2-only increment
from `master` `e0833c4a69992cad8b5f925e6ab4df22dbbfaace` after merge of PR #17.
The current `StudioWorkspaceSession` still has inspected `Artifacts` and
`MlirPreviews`, **not** an admitted producer pass-execution journal.

## Operator-visible increment

Previous stage-II viewer:
- Enumerated as many as 96 MLIR artifacts and up to 96 global search
  hits in the left panel, with the first 32 local hits and first 24 lexical
  markers reachable. Current-capture search could scan up to 20,000 decoded
  lines on the UI Render thread.
- Compared separately accepted page windows via bounded lexical LCS, but
  did not offer changed-only navigation or clipboard export of the paired
  *display* with both SHA identities.

S04-D changes:
- Left Explorer shows 12 inspected artifact entries per page, preserving the
  original exact `(projectId, accepted revision, artifactId, SHA, viewKind)`
  keys. Find returns 10 hits/page (up to 40 local or 96 global), including
  every previously capped hit instead of hiding everything beyond row 32.
- Inspector pages all 160 possible captured lexical markers (12/page), rather
  than only the first 24. These are non-semantic text headings, **not** module
  specializations or published source mappings.
- Both single-capture and all-capture text queries are evaluated in cancellable
  background work; search results are rejected if the captured session,
  revision, selected artifact, query or search mode no longer agrees. Query
  changes reset the result page. Local search itself is cancellable even when
  the hit cap is reached immediately.
- Independent text compare adds next/previous *unpaired text row* navigation,
  changed-only display, selected-row preview, and **Copy diff** (one 42×42
  displayed window) with both independently inspected SHAs/line numbers/decoded
  offsets. A button does not execute optimization or export original bytes.
- An out-of-capture line request explains why selection did not occur, and
  closing tabs resets old line/marker/compare state. Missing journal remains
  `Execution: NotRun` in S04; evidence is not upgraded.
- Fixes an edge at exactly 20,000 captured lines: a final decoded EOL whose
  trailing empty line was omitted now correctly marks the projection
  `Truncated`, never silently presenting a complete document.

## Pure source changes

- `Optimization/OptimizationWorkbenchProjector.cs`: new
  `OptimizationNavigationProjection` pure page/selection/diff-row helper plus
  bounded, origin-labeled clipboard text; no I/O, parser or external process
- `Optimization/OptimizationPreviewProjector.cs`: cancellable search and
  precise truncated-terminal-EOL reporting
- `Views/OptimizationWorkspacePage.cs`: native Reactor pagination, async
  search, diff controls and inspector, preserving the shared shell
- `tests/CircuitWeave.Studio.UIv2.Smoke/OptimizationS04Smoke.cs`: includes
  the new `OptimizationS04DSmoke.Run()` TEST-ONLY checks for independent text
  pair, pagination, SHA/revision mismatch, navigation, provenance, oversized
  and hostile exports, terminal-EOL and cancellation
- The smoke runner `Program.cs`, shared smoke `.csproj` and other S01–S08
  paths are **unchanged** to reduce parallel PR conflicts; S04's existing
  smoke project already links `OptimizationWorkbenchProjector.cs`

## Still blocked — producer-owned journal

The staged S04-B/C target requires a reviewed
`pass-execution-journal/v1` with exact run/stage/module specialization,
immutable canonical IR transitions, tool/target/policy digest, ordered waves,
dependencies, barriers, failures and worker timings admitted by Studio
Integration. None is present in the inspected session in this increment.
Do **not** infer a timeline, per-pass before/after, semantic node mapping,
equivalence, throughput or PPA from the independent display diff.

See [proposed typed journal contract](../Contracts/S04_PASS_EXECUTION_JOURNAL_PROPOSED.md)
and [strategy](../strategy/04-OPTIMIZATION.md).
CircuitWeave/Core, legacy WinUI and approved ToolBridge ownership are unchanged.

## QA / status ledger (distinguish authored from executed)

| Requirement | Current status | Evidence |
|---|---|---|
| Exact artifact and search pagination | Implemented in code; runtime QA NotRun | Pure bounded navigation helper and native UI |
| Local/global search off Render and cancellation | Implemented in code; runtime QA NotRun | Task cancellation + session/revision/query/selection stamp |
| Bounded diff navigation and dual-SHA copy | Implemented in code; runtime QA NotRun | 42×42 page LCS, UI-derived clipboard only |
| Terminal EOL / truncation semantics | Implemented in code; smoke NotRun | TEST-ONLY 20k-line fixture |
| Malformed journal/step/cycle/tool SHA admission | Blocked | No accepted journal reader or producer |
| Build and pure smoke | NotRun locally | No .NET 11 SDK in authoring Linux container |
| Windows GUI (real accepted HybridCPU MLIR) | NotRun | Windows desktop/runtime and accepted sample not available in authoring environment |
| DPI 100/125/150/200%, themes, Narrator/UIA | NotRun | Needs Windows native screenshot/focus evidence |
| p95 and RSS on large accepted publication | NotRun | No measured Windows benchmark |
| External process instrumentation | NotRun (static: no launch added) | Instrument process creation on Windows to assert zero unsolicited EDA |
| Equivalence, run timing, PPA | Blocked/NotRun | Separate qualified authorities required |

Windows native commands from repository root:

```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2 -c Release -- --project C:\accepted\studio.project.json
```

Required operator acceptance: load accepted HybridCPU MLIR; page artifacts
1→last; find same-name modules in two SHA-distinct artifacts; page all hits
and markers; select a hit and verify exact identity and decoded offset;
compare two independent captures, toggle differences-only and copy the
displayed diff; test invalid line, canceled/reloaded project and stale
selection; collect screenshots at 1366×768 and 1440×900 and accessibility
and p95/RSS evidence. Check no EDA child processes are launched merely by
opening, searching, comparing, copying or switching.

**No synthetic text or fixture success is asserted as actual hardware evidence.**
The PR must remain Draft until native build/smoke/GUI are verified.


## Additional fail-closed details

- The panel reports `displayed / total` inspected MLIR artifact counts when
  more than the 96-row projection budget is present. Hidden entries are
  explicitly labeled as omitted, not falsely described as the complete catalog.
- The user-triggered clipboard report bounds origin IDs to 256 characters and
  replaces control characters so malicious artifact names cannot inject
  additional provenance or "Verified" report header lines. It also refuses
  malformed diff row numbering, foreign classification labels or a decoded line
  exceeding the 384-character preview bound.
- Difference-navigation coordinates are *window-local*, reset when page,
  selected artifact or mode changes, and never provide an exact cross-artifact
  node mapping.
- The test-only smoke includes a fixture with forged header newlines and
  unexpected "Verified" classification, which must remain rejected or inert
  even when a valid pair of text captures exists.


## GitHub Actions evidence on initial Draft PR head

2026-11-17, initial PR #25 head
`d37e5b483a34c9c403c70d65c2d092918fe5a6c7`:
- [UIv2 Windows build and smoke #44154189874](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44154189874) — **Failed; cause unknown**. Job `build` was reported failed with `steps=null` and `logs_url=null`; fetching its log returned HTTP 404 BlobNotFound.
- [External tools no-EDA validation #44154189840](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44154189840) — **Failed; cause unknown**. Job also reported `steps=null` and `logs_url=null`; log fetch returned 404 BlobNotFound.

No compiler diagnostic or EDA launch may be inferred from either status. Subsequent commits need checks on the new head. Native Windows GUI screenshots, UIA, p95 and RSS still **NotRun**. Keep the PR **Draft**.
