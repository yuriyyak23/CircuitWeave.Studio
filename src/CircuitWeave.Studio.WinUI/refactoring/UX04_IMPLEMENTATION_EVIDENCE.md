# UX04 implementation evidence — bounded structural HWIR view

**Status: implementation submitted for Windows verification; NOT a completed/verified UX04 phase.**
Baseline at start: `master` `ec37538e9de4d4ad7b784d544adbebc14ca42471` (2026-11-15). Rebased against `master` `9ec2918b74f3f77c076a57c00a475443eaae1122` after concurrent UX00/UX01/UX03 merges.
Scope: **only** `src/CircuitWeave.Studio.WinUI/**`. The normative
[`UX04-hwir-graph.md`](UX04-hwir-graph.md), `README.md`,
`ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`,
`BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md` were inspected.
These plans were not marked complete.

## Baseline, data contracts and retained fallback

- `Components/HwirGraphPanel.cs`: original ComboBox node selector, edge pager and inspector link; **untouched**, reachable via "Legacy lists".
- `Components/WorkbenchContent.cs`: one-line HWIR Graph routing change only.
- `Components/ExternalTools/YosysConnectivityView.cs`: unchanged. Its bit-rail model is a separate Yosys *candidate* and is **not** mixed with HWIR edges.
- `StudioGraphSnapshot` public contract: exact `Id` / `SnapshotId`, `Nodes` with `Id`, `Kind`, `ModuleId`, optional **string** `Width`, and `Edges` with `Id`, `FromId`, `ToId`, `Kind`, optional `Label`. **No published edge width or parent InstanceId.** Provenance has optional `HwirDigest`.
- `WorkbenchNavigation.SelectNode(id, visibleIds, expectedSnapshotRevision)` and `ReconcileSnapshot` already reject old revision callbacks. `StudioWorkbench.Select` is preserved and remains the only selection sink. `WorkbenchLoadGate`, manual-versus-watcher priority, immutable workspace handling, and existing path/tool gates are untouched.
- CI inventory: the baseline commit has **zero** GitHub Checks results via checks API and zero commit status entries (`pending`), not a PASS. The existing `tests/CircuitWeave.Studio.Workbench.Smoke` and `tests/CircuitWeave.Studio.GraphNavigation.Smoke` are outside write scope. No workflow changed.
- Host available in implementation session: **Linux x86_64, no `dotnet`, no Windows GUI**, no SDK. Git transport to github.com was unavailable from that host; writes performed via authenticated GitHub connector. No Windows build or screenshot has been run or captured.

## Architecture delta

1. `Components/HwirGraphProjection.cs`: pure, deterministic read-only graph index with unique-ID gate. Cancellation is checked throughout index construction; node ordering and grouping outlines are built once on the background thread. Missing or multiply-defined source/target/edge IDs become problems, never lines. Bounds: max **56** visible node controls, **96** visible real edges, **80** issue preview entries, **4096** nodes in BFS focus; groups sorted ordinally for repeatable UI-only coordinates.
2. `Components/HwirGraphCanvasPanel.cs`: Reactor-owned, cancellation-aware background snapshot indexing (UI displays neutral preparation/legacy fallback; a result for another immutable graph reference is ignored), memoized bounded rendering, graph/outline/table/legacy modes, module/kind/instance group projection, collapse, local depth 0–3, selected-edge switch, search/selection, pan/zoom/fit controls, minimap of bounded subset, source-provenance-aware inspector, and explicit clipboard structural report / native rendered PNG capture. Big graph (>=1000 nodes) defaults to bounded outline. PNG caption visibly says **STRUCTURAL UI PROJECTION — NOT PHYSICAL — NOT VERIFIED**.
3. `UX04.Smoke`: .NET 11 platform-neutral smoke project linking only pure WinUI-local `HwirGraphProjection.cs` and `WorkbenchNavigation.cs`, with synthetic **test-only** missing/duplicate edges, deterministic-order checks, cancellation/stale revision guards, group/fan/depth/width assertions, 10/100/884/10k/100k stress fixtures. No synthetic runtime hardware data.

The full producer graph is not mutated. Neither layout nor a candidate bit-rail becomes source↔RTL↔physical mapping or proof.

## UX-ID coverage (implementation vs verified result)

| ID | Code status | Implementation/evidence | Validation status |
|---|---|---|---|
| UX-067 | Partial | Bounded Reactor `Canvas` with node buttons and only uniquely resolved source edges; no WinUI click-through yet | GUI **NotRun** |
| UX-068 | Partial | Bounded zoom/pan buttons, touch/pointer `OnPan`, keyboard-operable buttons; wheel zoom and gesture compatibility not proven | GUI **NotRun** |
| UX-069 | Partial | Fit visible graph and exact selected focus without reimport | GUI **NotRun** |
| UX-070 | Partial | Miniature of rendered nodes; no draggable viewport rectangle | GUI **NotRun** |
| UX-071 | Partial | Local exact-ID / substring search, selects and centers in depth-zero focus | GUI **NotRun** |
| UX-072 | Partial | Real selected incoming/outgoing edge highlighting and explicit direction legend | GUI **NotRun** |
| UX-073 | Partial | Directed fan-in/fan-out counts + depth-bounded undirected neighbourhood; no semantic inference | smoke source; **NotRun** |
| UX-074 | Partial | Native `StudioGraphNodeKind` labels, explicit Unknown; no fabricated arithmetic-vs-control classification for generic Operation | GUI **NotRun**; upstream granularity absent |
| UX-075 | Partial | Collapse/expand UI-only groups; does not create a composite hardware node or inferred edge | smoke source; **NotRun** |
| UX-076 | Partial / upstream blocked | Module/kind grouping; instance group shows real Instance IDs, remaining members visibly unknown because no parent InstanceId | smoke source; **NotRun** |
| UX-077 | Partial | Selected-node edge filter restricts displayed resolved connections | GUI **NotRun** |
| UX-078 | Partial | Depth 0,1,2,3 local bounded neighbourhood, cap/notice | smoke source; **NotRun** |
| UX-079 | Partial | Missing, ambiguous, invalid and duplicated endpoints are **not wired**; issue preview capped at 80 | smoke source; **NotRun** |
| UX-080 | Partial | Outline-first for >=1000 nodes, 64-group cap and bounded local projection | stress smoke source; **NotRun** |
| UX-081 | Partial | Graph/Hierarchy/Table/Legacy switch uses shared local selection/filters in same component; restart persistence not claimed | GUI **NotRun** |
| UX-082 | Partial / upstream blocked | Published optional node `Width` displayed; edge widths explicitly Unknown: `StudioGraphEdge` has no width field | smoke source; **NotRun** |
| UX-083 | Partial | Ordinal sort of groups/IDs with four-column deterministic coordinates, explicitly non-physical layout | order-invariance smoke source; **NotRun** |
| UX-084 | Partial | Preserves already present `StudioWorkbench.Select` revision guard; no direct navigation mutation from canvas | stale-revision smoke source; **NotRun** |
| UX-085 | Partial | Explicit `RenderTargetBitmap` → PNG clipboard; visual watermark, no filesystem write. Native capture success is **NotRun** | Windows GUI **NotRun** |
| UX-086 | Partial | Explicit clipboard-only structural summary, snapshot trust/identity and limits; native print/file export not implemented | GUI **NotRun** |

**No ID is certified complete.** For this PR, "code present" does not mean build PASS, Windows QA PASS, or evidence-qualified hardware behavior.

## Test plan and actual results

| Gate | Command/procedure | Actual status |
|---|---|---|
| Windows Release compilation | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** (Linux, `dotnet` missing, no Windows host) |
| WinUI-local pure model smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/UX04.Smoke/UX04.Smoke.csproj -c Release` | **NotRun** (SDK missing) |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| Existing graph navigation/layout smoke | `dotnet run --project tests/CircuitWeave.Studio.GraphNavigation.Smoke/CircuitWeave.Studio.GraphNavigation.Smoke.csproj -c Release`; `dotnet run --project tests/CircuitWeave.Studio.GraphLayout.Smoke/CircuitWeave.Studio.GraphLayout.Smoke.csproj -c Release` | **NotRun** |
| Real GUI: click/search/drag/fit/paste PNG/clipboard | Windows WinUI app, actual imported workspace, empty/partial/corrupt graph | **NotRun** |
| Accessibility | Narrator, keyboard focus, High Contrast, 100/150/200% DPI, Light/Dark | **NotRun** |
| Performance | Real 10/100/884/10k/100k graph snapshots, p95 interaction, allocation/teardown, visual tree count | **NotRun**; smoke asserts only projected control caps |
| Stale/watcher/manual load and tool security | Existing load-gate tests and manual watcher race; open graph does not start EDA | **NotRun** end-to-end; no tool/IO code added to graph Render |
| Native screenshot/video | Real Windows captured evidence | **NotRun**, none supplied |

## Gaps, risks and security

- Current graph contract cannot supply an edge width, an instance-parent relationship, an admitted exact RTL/waveform/physical link, or independent verification proof. No surrogate is inferred. Such feature claims are **Blocked outside WinUI**.
- Index construction and deterministic group/node sorting now run in a cancellable `Task.Run` started by a Reactor `UseEffect`, not in `Render`. Only results still associated with the exact accepted graph reference enter UI state through the dispatcher. A graph-local bounded slice is memoized across pan/zoom. Actual 100k snapshot p95/RSS and cancellation race behavior **have not been measured on Windows**.
- Text/group lists are explicitly capped and table has 16-row pages; these are bounded fallbacks, **not** a virtualized whole-graph `ListView`. The 64-group and 80-issue caps may omit later entries; exact search remains available across indexed unique nodes.
- The native `OnPan`, `RenderTargetBitmap`, theme-aware contrast and DPI paths are compile/runtime **unverified**. A successful API documentation review is not a build. Native clipboard may fail or be unavailable; exceptions are shown, never treated as export success.
- No `Process.Start`, external tool calls, source execution, file reads, mutating writes, parser additions, or producer modifications were introduced. Cross-probe is explicitly unavailable without separately admitted exact relations; no promotion of `NotRun`, `Unqualified`, `StructuralOnly`, `Blocked`, `Stale` to `Verified`.

## Rollback

One-line change in `Components/WorkbenchContent.cs` returns to `Component<HwirGraphPanel, HwirGraphPanelProps>(new(graph, selected, Props.Select))`. The original panel is still compiled and selectable through `Legacy lists`. The new projection/panel/local smoke/doc files may then be removed. No migration, schema change, external tool enablement or artifact rewrite is involved; accepted snapshots and watcher/load gate keep their former behavior.
