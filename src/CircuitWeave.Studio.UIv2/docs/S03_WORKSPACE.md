# S03 — HWIR graph-first workspace (implementation and QA ledger)

Date: 2026-11-17. Scope: **Studio only**, additive UIv2; the existing WinUI
workbench and Core/CircuitWeave remain independent. This is a proposed viewer
change, **not proof of compiled hardware, tool qualification or native QA**.

## Actual master baseline inspected

- `Views/HwirWorkspacePage.cs` previously rendered the first 100 graph nodes as
  buttons in a ScrollView, with no native HWIR canvas.
- `Graph/HwirViewportModel.cs` was a data-only 120/500-node bounded list, with
  no coordinates. Kept for compatibility rather than silently deleting fallback.
- Existing `src/CircuitWeave.Studio.WinUI/Components/HwirGraphProjection.cs` is
  a platform-neutral index / deterministic bounded layout already used by
  legacy graph smoke. UIv2 compiles that **same source file** via a project
  link; it is not a second compiler, parser or EDA process.
- `HwirGraphImport` accepts `hwir/v0.1` into `cwstudio.graph/v1`, constructs
  published typed nodes/edges, rejects unresolved operands and uses structural
  inspection only. `StudioWorkspaceLoader` pins published bytes and checks
  manifest SHA/length before parsing. All UI source data comes from its
  accepted `StudioWorkspaceSession`.

## S03-A — exact captured graph identity

`Graph/HwirGraphCapture.cs` creates a view bound to
`(projectId, revision, artifactId, inspected SHA-256, actual size, graph reference,
viewKind=HWIR/graph)`. Its optional scheduler canonical-HWIR override uses
`scheduler-canonical-hwir` actual inspected **file** SHA, not the domain-separated
semantic canonical digest and not the default preview SHA. Missing / ambiguous
default artifact, wrong SHA/size, unsupported graph schema, absent/ambiguous
TopModule and over-budget graph are refused.

`StudioRoot` now verifies the accepted session reference and revision before
accepting graph selections; stale old-node event callbacks do not carry over
into another accepted project/revision. A failed re-open retains the prior
snapshot and its stale warning. No live source or arbitrary JSON is read.

## S03-B — native, bounded UI

`HwirWorkspacePage` implements **Graph / Hierarchy / Table** in the central
TabView content. A single contextual toolbar provides search (Ctrl+F focus),
Fit, zoom in/out, a module filter, bounded neighbourhood depth, a published
port filter and clock/reset **edge-kind** filters. Canvas supports pointer wheel
zoom, direct pan and keyboard directional node selection; native buttons expose
an automation name. The 1440×900 initial content is a canvas, not a preamble
of IDs or diagnostic blocks.

Index and slice preparation run on cancelled worker tasks; dispatcher
callbacks check the live accepted capture and request identity. The shared
projection builds a deterministic 4-column grid only for the chosen slice.
**Maximum native nodes = 56, directed edges = 96** (plus small marker shapes).
No crossing is an electrical connection: edges are rendered **only when both
unique published endpoints are present**. A direction arrow reuses that exact
edge ID. The canvas is a structural diagram, not a physical floorplan.
Hierarchy groups are paged 24 at a time. Table mode pages 20 of the bounded
slice. Empty, loading, unsupported and stale states never call Graphviz.

The shared pure `HwirGraphProjection` gained optional node-kind/edge-kind
filter and cooperative cancellation arguments. Existing legacy call signatures
remain valid. Unexpected numeric enum kinds are rejected before rendering.

## S03-C — inspection and trust

The existing global Inspector now shows exact selected NodeId, kind, width,
ModuleId, published edge ID / direction / kind / label, published provenance,
node source and a unique matching source-map candidate record. Duplicate
source-map matches are suppressed. **No source/RTL cross-probe action is
enabled** pending an admitted exact target artifact + mapping scope; displaying
metadata does not grant navigation. Published `StudioGraphEdge` has no edge
width/provenance or typed pin payload, so these details cannot be fabricated.

Local deterministic layout works without Graphviz. UIv2 intentionally has
**no Graphviz launch button**: pinned runtime approval, one-use launch, bounded
process execution, stale/cancel verification and Windows native QA must be
wired to the existing approved host in a separate PR. The Tool Center remains
descriptive only. No shell execution, SVG/HTML injection, download or process
launch path is added.

## Tests and observed status (do not conflate with source-level assertions)

| Area | Status on this authoring environment | Evidence / remaining action |
| --- | --- | --- |
| Source review and contract inventory | Inspected | Master files listed above and the UIv2 strategy; legacy projection reused |
| .NET restore/build | **NotRun** | No `dotnet` SDK in execution environment; GitHub Windows workflow pending |
| Platform-neutral smoke/10k synthetic fixture | **NotRun** | Assertions added in `tests/CircuitWeave.Studio.UIv2.Smoke/Program.cs`; no fabricated pass |
| Windows app launch, screenshot 1440×900/1366×768 | **NotRun** | Requires Windows x64 / SDK / installed WinUI dependencies |
| Keyboard, UI Automation, Narrator, themes, DPI | **NotRun** | Must be exercised at 100/125/150/200% and High Contrast |
| Negative SHA/size, duplicate/dangling, stale revision, schema, cancellation | **NotRun** | Target tests authored; need actual build and run to verify |
| External Graphviz or another EDA tool | **Blocked / NotRun** | No approved verified pinned profile presented; no launch attempted |
| Independent HWIR→RTL verification | **NotRun / Unqualified** | UI adds no verifier; source/RTL candidate link is not qualified |

### Reproduce on Windows

From the **repository root**, matching `.github/workflows/ui-v2-windows.yml`:

```powershell
dotnet --info
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2 -- --project C:\publication\studio.project.json
```

Pure smoke prints an **actual** synthetic 10k-node index + bounded projection
p95 (8 measurements) and retained memory delta **only when executed**.
Record real Windows host CPU/RAM, OS, SDK, DPI, p95 node selection/fit,
working set, screenshot and UIA tree. The synthetic fixture is **TEST-ONLY**.
The p95 of native interaction is NOT established by the pure smoke benchmark.
Passive open/switch must be monitored for zero EDA processes.

### Negative / manual acceptance checklist

- Open with NoProject, missing artifact, unsupported schema or absent top:
  no guessed graph, no process launch and actionable refused detail.
- Wrong SHA/length is refused at the loader; selection identity rejects new
  revision even with reused node IDs. A refused load retains prior accepted
  data with Stale marker; no stale result callback overwrites the new result.
- Duplicate node / duplicate edge / dangling endpoint: quarantine exact edges
  and show issue count, never a phantom wire. Unknown enum kind: reject.
- Test-only graph >10k nodes: Graph controls do not scale with graph size;
  changing search/group/depth cancels earlier query. Check 56/96 caps.
- Missing source map, ambiguous mapping or absent RTL relation:
  show Unmapped/Unqualified, no guess by signal/display name.
- Missing/stale Graphviz: local deterministic canvas + Table works, navigation
  launches nothing. No SVG is accepted from uncontrolled HTML/WebView.
- Verify 1366×768/1440×900, DPI, keyboard focus, screen reader, HC and
  reconnecting to a previously accepted publication on Windows; compare
  previous table-only UI and new central viewport.

## Follow-up slices (separate PRs and owners)

1. **S03-D native QA**: run Windows build/smoke, fix results, capture actual
   screenshots, keyboard/UIA/Narrator, DPI/theme/high-contrast and p95 on a
   named host. Preserve old WinUI fallback until these pass.
2. **S03-scale**: viewport-aware spatial/R-tree indexing and lazy child paging
   beyond the deliberately small 56/96 local slice, budgeted memory and zoom
   interaction benchmarks. The current bounded grid is **not** a 10k-node
   spatially virtualized full-scene renderer.
3. **S03-layout-provider**: one-use approved, pinned Graphviz layout via the
   existing ToolCenterHostSession, exact current artifact identity and
   sandbox/timeout/cancel review, optional user-initiated visualization export.
4. **S03-cross-probe**: accepted unique source/RTL target identity and
   bit/port mapping, independently qualified when required; currently missing
   backend mapping evidence. Do not add guessed links.
5. **Core producer dependencies (not in this Studio PR)**: canonical typed
   HWIR provenance, instance/port widths, exact per-edge provenance,
   hierarchy parent IDs and producer mapping/verification contracts where
   absent. Keep Studio StructuralOnly / Unqualified until independent gates
   are actually satisfied.
