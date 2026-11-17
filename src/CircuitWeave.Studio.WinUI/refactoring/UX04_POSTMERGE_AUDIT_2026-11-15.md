# UX04 — post-merge audit and follow-up evidence (15 November 2026)

**Status: scoped correctness fixes implemented in source; runtime verification NotRun. UX04 phase remains PARTIAL, not certified complete.**

## Exact baseline / source of truth

- Original [PR #22](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/22) **merged** at 2026-11-15T00:16:39Z, merge commit `9c7287202745232108c36ff71bc1820fad5d9cea`.
- Current `master` at start of corrective branch: `ddbcb93bd3777a05c479cff96f1c7abbf34de625`. New branch: `fix/ux04-postmerge-graph-correctness`.
- Scope: **only** `src/CircuitWeave.Studio.WinUI/**`. No modifications in Contracts, EDA, sample artifacts, `tests/`, CI/workflows, or any other project.
- Normative source: `refactoring/UX04-hwir-graph.md`, plus README, ARCHITECTURE_GUARDS, DEPENDENCY_GATES, BASELINE_PROBLEMS and AUDIT_2026-11-15. Original UX04 Markdown remains unchecked: implementation + Windows QA must not be conflated.
- Existing public graph contract has `StudioGraphNode.Width` string, but `StudioGraphEdge` has **no edge width**, and nodes have no parent `InstanceId`. No exact RTL/waveform/physical relation or independent proof is produced by this UI.

## Confirmed post-merge code deficiencies

| Risk | Source-level finding | Corrective action |
|---|---|---|
| H1 — published edge lost | Old Canvas loop skipped `edge.From.Node.Id == edge.To.Node.Id` while reporting all `view.Edges.Count` as drawn | Three keyed line segments depict only that one published self-loop ID; no invented electrical junction |
| H2 — unreachable modules | `Index` discarded outline groups beyond 256 and Canvas only rendered first 24, without group pagination | Cache all published groups off-thread, expose `GroupCount`, bounded 24-row page controls, last-page selection |
| H3 — false inspector truncation | `incomingCount + outgoingCount > localEdges.Count` double counted a self-loop | Compare exact unique incident edge count against preview length |
| H4 — search under collapse | `SearchNode`/Fit selected left the target's group collapsed, producing empty canvas despite exact hit | Reveal matching published target group before focused fit |
| H5 — crash-prone fallback | Failed index automatically rendered the legacy list using the same possibly corrupt data | Fail closed with error text; legacy lists remain available for index-admitted snapshots |
| H6 — missing interaction | No explicit directed fan selection, only undirected neighbourhood; no wheel zoom | `Both / Incoming / Outgoing` using actual oriented edges; bounded native Reactor mouse wheel |
| H7 — clipboard exception | Summary used native clipboard without exception handling | Catch failure, show error, never report copy success on exception |

These findings are based on the merged source code; the fixes have **not** been compiled or executed on a Windows host.

## All 20 UX-ID — implementation / evidence

| ID | Status | Source change or retained code | QA / blocker |
|---|---|---|---|
| UX-067 | Partial | Previously bounded Canvas; postmerge fixes real self-loop drawn instead of silently omitted | Pure index asserts one published BB; native GUI NotRun |
| UX-068 | Partial | Pan, zoom buttons, bounded mouse-wheel zoom from Reactor OnPointerWheelChanged | Native pointer/keyboard/DPI NotRun |
| UX-069 | Partial | Fit graph/selected; reveals collapsed selected group | GUI NotRun |
| UX-070 | Partial | Minimap over bounded visible nodes; no interactable viewport rectangle | GUI NotRun |
| UX-071 | Partial | Exact-ID/substring find; expands collapsed group and depth-zero centers | Pure projection smoke + GUI NotRun |
| UX-072 | Partial | Directed edge highlighting from real FromId/ToId, self-loop visibly represented | Native GUI NotRun |
| UX-073 | Partial | Explicit Both/Incoming/Outgoing directed neighbourhood, fan counts | New direction/self-loop smoke NotRun |
| UX-074 | Partial / upstream blocked | Published enum kinds + Unknown text, no asserted arithmetic/control subtype for generic Operation | Contracts cannot provide finer kind |
| UX-075 | Partial | Group collapse/reveal stays UI-only; no composite hardware edges | Existing collapse smoke NotRun |
| UX-076 | Partial / upstream blocked | Module/kind/instance grouping; groups >256 now paged; no parent instance identity | New 320-group smoke NotRun; parent InstanceId absent |
| UX-077 | Partial | Selected-node filter matches only published resolved endpoints | Existing edge projection smoke NotRun |
| UX-078 | Partial | Local depth 0–3 and direction with 4096 visit cap | BFS smoke NotRun |
| UX-079 | Partial | Unresolved/ambiguous/duplicate IDs shown separately; no artificial edge; capped issue preview | Negative smoke NotRun |
| UX-080 | Partial | Outline-first for >=1000 nodes; 24-row pages now reach ALL indexed groups | 320-group and 100k smoke NotRun |
| UX-081 | Partial | Graph/Hierarchy/Table/Legacy share local state in one Reactor component; no persistent mode preference | Native GUI NotRun |
| UX-082 | Partial / upstream blocked | Published node width; edge width expressly Unknown | StudioGraphEdge has no width property |
| UX-083 | Partial | Ordinal deterministic positions independent of array order, explicitly non-physical | Order-invariance smoke NotRun |
| UX-084 | Partial | Existing expectedSnapshotRevision sink preserved; background index tied to graph reference | Stale-selection/cancellation smoke NotRun |
| UX-085 | Partial | Explicit RenderTargetBitmap PNG to clipboard with watermark; no implicit artifact writes | Windows bitmap/clipboard NotRun |
| UX-086 | Partial | Explicit clipboard structural report with exception handling; print/file report still missing | Windows clipboard NotRun |

### Added/regressed local smoke source

`src/CircuitWeave.Studio.WinUI/UX04.Smoke/Program.test` now covers:
- 320 distinct module IDs including the final group after offset 312 (past the old hard cap 256); groups remain isolated and UI projections bounded.
- Directed A→B→C→A, with a real B→B self-loop. Incoming from B gives A+B; outgoing from B gives B+C; loop counts once as a unique incident edge and once each in fan-in/fan-out.
- Retains original empty/partial/duplicate fixtures, deterministic positions, missing edges, cancelled index, revision guard and 10/100/884/10k/100k graph index stresses. Adds negative fixtures for blank snapshot identity, null node and null edge. These cases are rejected before any canvas projection; no digest matching or cross-run identity is inferred.

These are **test cases authored**, not **tests passed**.

## Commands and verification results

| Gate | Exact instruction / procedure | Actual |
|---|---|---|
| Windows Release | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** — no .NET 11 SDK / Windows host in this session |
| Pure-model tests | `dotnet run --project src/CircuitWeave.Studio.WinUI/UX04.Smoke/UX04.Smoke.csproj -c Release` | **NotRun** — `dotnet` absent |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| GraphNavigation and GraphLayout smoke | `dotnet run --project tests/CircuitWeave.Studio.GraphNavigation.Smoke/CircuitWeave.Studio.GraphNavigation.Smoke.csproj -c Release` and GraphLayout equivalent | **NotRun** |
| Actual GUI | Open HWIR, choose 320th group, search under collapse, wheel/pan/fit, pointer click, B→B loop, empty/rejected graph, Graph/Table/Legacy, copy PNG and report | **NotRun** |
| Accessibility/DPI | Keyboard, Narrator, High Contrast, Light/Dark, DPI 100/150/200% | **NotRun** |
| Performance | 10/100/884/10k/100k real published graph; visual-count/p95/UI RSS/cancellation/teardown | **NotRun**; source has bounded controls |
| Security | Confirm no tool launch, writing to immutable HDL/HWIR/RTL/evidence, fabricated cross-probes or status promotion | **Static source review only**, native runtime **NotRun** |
| CI | `.github/workflows` was not present in the inspected repository response; GitHub Actions runs/status entries absent | No CI PASS claim |

Environment: Linux x86_64, `dotnet` not installed; no Windows GUI, native WinUI host, real user snapshot/perf capture, screenshots, or Build PASS evidence.

## Remaining blockers and regression risks

- Native `OnPointerWheelChanged`, `OnPan`, theme/High Contrast, WinUI `RenderTargetBitmap` and clipboard need Windows compilation + manual QA.
- `StudioGraphNodeKind.Operation` does not declare arithmetic/control subtype; `StudioGraphEdge` carries no published bit-width; node contract has no parent instance identity. These remain **upstream data blockers**, not fabricated layout relationships.
- Local neighbourhood only traverses **unique-ID admitted** edges; truncated/sparse projections may omit real offscreen edges with explicit bounded notice. Issue list preserves first 80 issues, never claims complete listing.
- No native printed report/new file-based export; explicit clipboard-only output is clearly labelled. Minimap represents bounded subset but has no interactive viewport rectangle.
- Existing `HwirGraphPanel` is **unchanged** and still selectable as Legacy after a successful index admission. A failed index now does **not** route corrupt data into that legacy panel.
- No cross-highlight by name/digest guess and no upgraded evidence status. All unqualified/blocked/stale reports remain non-verified.

## Safe rollback

Revert this corrective PR commit(s) to return to merged PR #22 behavior. Or roll back the HWIR routing in `Components/WorkbenchContent.cs` to the unchanged `HwirGraphPanel` for a broader feature disable. Neither approach requires producer changes, schema migrations or editing immutable publications.

**Do not mark UX04 complete until Windows Release compilation and the GUI/accessibility/large-snapshot gates have independent evidence.**
