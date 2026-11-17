# UX13 implementation evidence — scoped draft, 15 November 2026

> **Review status: PARTIAL / unverified on Windows.** Do not mark UX13 closed.
> Initial inventory: `master` at `ec37538e9de4d4ad7b784d544adbebc14ca42471`; final PR baseline (after merged UX00/UX01): `master` at `6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c`.
> Scope: **only** `src/CircuitWeave.Studio.WinUI/**`.
> Normative source: [UX13-performance.md](UX13-performance.md), plus README, architecture guards,
> dependency gates, baseline problems and 2026-11-15 audit from the base commit.

## Baseline inventory and constraints

- WinUI entry points: `StudioWorkbench.cs`, `Components/WorkbenchContent.cs`,
  `WorkbenchSidePanels.cs`, `HwirGraphPanel.cs`, `ExternalTools/*.cs`.
- Prior main content was wrapped in a top-level `ScrollView(VStack(...))` and large data
  used `ForEach`, page-local `Card` trees and repeated `Where/ToArray/GroupBy` during Render.
  Existing fallback is preserved without rewriting `StudioWorkbench.cs`.
- Current public inputs used: `StudioWorkspaceSession`, `StudioGraphSnapshot`,
  `SourceMap.Mappings`, `Signals.Signals`, `Timeline.Transitions`,
  `RetireTraces`, `Diagnostics`, and `WorkbenchNavigation.SnapshotRevision`.
  Neither Contracts nor load/parser limits changed.
- Existing smoke fixture: `samples/HybridCPU/studio.project.json` plus structural HWIR,
  conceptual graph and small VCD. Existing independent smoke:
  `tests/CircuitWeave.Studio.Workbench.Smoke` and `tests/CircuitWeave.Studio.WorkspaceReload.Smoke`.
  Those folders were **read only**; there is no 10k real snapshot fixture in this PR.
- GitHub Actions baseline: 0 workflow runs listed for `master`; combined commit status
  had no status entries. That is **not** a CI PASS.
- Local execution environment during this work: Linux, `dotnet` not installed,
  GitHub clone via container DNS unavailable, no native WinUI host. Build, smoke,
  screenshots, Narrator, High Contrast, DPI and real performance capture are **NotRun**.

## Architecture diff and user-visible subset

1. An opt-in `Ux13VirtualizedPanel` replaces the *main content* of six active panels:
   **Architecture, CPU Inspector, Source Map, Waveforms, Retire Traces, Diagnostics**.
   Only the selected tab mounts. Old `WorkbenchContent` is still available from
   Settings → **Use legacy large-data panels**; UX00 pilot is independent.
2. Reactor `VirtualList` uses a real finite **460 DIP** viewport, `itemHeight: 48`,
   stable `getItemKey`, and no unlimited parent `ScrollView`. It materializes
   only the rows requested by its viewport, subject to **native Windows verification**.
   This is intentional: Reactor preview.18 documentation differentiates native
   `ListView<T>` from truly virtualized `VirtualList`/`LazyVStack<T>`.
   We do **not** assume `ListView<T>` alone proves recycling.
3. `Ux13Projection.Build` runs off the UI thread, on already accepted immutable
   objects. Row titles/details are bounded to 240 characters, and the local
   display index is capped at **10,000 rows**; this is **not** an importer/reader
   or evidence byte-budget increase. When data exceeds the cap or the producer
   already truncated transitions, UI explicitly says `TRUNCATED / PARTIAL COVERAGE`.
4. Search runs against a locally pre-normalized `SearchText` per row,
   with **180 ms cancellable debounce** and revision-scoped latest-wins tickets.
   It does not query source files or build unqualified source↔RTL/physical
   relationships. Sort reverses the admitted snapshot order, without mutation.
5. `Ux13ViewStateStore` keeps query, partition, ordering, first-visible index
   and selected row key per tab for the accepted revision. Changing revision
   clears preferences; stale result callbacks and stale node clicks are
   discarded. The native focus manager still needs Windows verification.
6. The existing `WorkbenchLoadGate`, manual-load-over-watcher precedence,
   provider consent, tool pins, sandbox, parser budgets, source integrity and
   verification authority were **not changed**.
7. Explicit **Measure native viewport** captures current `ItemsRepeater`
   visual descendants, GC managed bytes, process working set and private bytes.
   Explicit **Sample dispatcher p50/p95 proxy** collects 50 queue dispatches;
   it is not mislabeled as end-to-end input latency. Both controls require a
   real mounted Windows UI. No measurements are fabricated or hardcoded.

## UX-ID traceability

| ID | Status | Implementation or missing portion | Test/evidence |
|---|---|---|---|
| UX-223 | **partial** | Six large-data tabs use bounded `VirtualList` instead of unvirtualized `ListView<T>`; other content panels still legacy | Windows realized-controls test **NotRun** |
| UX-224 | **partial** | Source-map and signal partitions, legacy lazy source groups retained; no virtualized native `TreeView` yet | Hierarchy expand/recycle GUI **NotRun** |
| UX-225 | **implemented in subset** | Immutable `Ux13Row`/`Ux13Projection` separate from Reactor item builder | Headless assertions included, execution **NotRun** |
| UX-226 | **implemented in subset** | Flat text/button rows, no per-row Card in new large-data panel | Realized-tree probe added, execution **NotRun** |
| UX-227 | **partial** | Waveform signals/transitions are separate partitions; legacy source detail remains | Progressive expansion GUI **NotRun** |
| UX-228 | **implemented in subset** | Only active selected tab constructs its `Ux13Projection` after mount | Click-through **NotRun** |
| UX-229 | **partial** | New rows are lightweight; source/inspector expensive detail path remains legacy | Selection latency **NotRun** |
| UX-230 | **partial** | Pre-normalized local text per accepted row; O(n) cancelable scan, no inverted token index | 10/100/884/10k synthetic filter checks included, **NotRun** |
| UX-231 | **implemented in subset** | 180 ms `Task.Delay` debounce canceled on query replacement | Race checks require Windows **NotRun** |
| UX-232 | **implemented in subset** | `Ux13RevisionGate` cancels stale build/search tasks, no changes to load gate | Gate headless assertions included, **NotRun** |
| UX-233 | **partial** | Stores and tries to restore first visible row per tab/revision via `VirtualListRef`; pixel offset not guaranteed | Scroll restore GUI **NotRun** |
| UX-234 | **implemented in subset** | Per-tab query/order/partition reset when `SnapshotRevision` changes | Headless store assertions included, **NotRun** |
| UX-235 | **partial** | 10k indexed rows + 240-character cells; existing graph 40/12 pages and 32k RTL previews remain; external panels not refactored | 884-node graph and large RTL GUI **NotRun** |
| UX-236 | **implemented in subset** | UI-only, bounded read-only preview; no new file writes or external process calls | Corrupt/stale publication GUI **NotRun** |
| UX-237 | **implemented in subset** | Shows total/admitted/filtered/visible, viewport range and partial coverage | Native range callback **NotRun** |
| UX-238 | **implemented in subset** | Search and reverse-order projection operate only on immutable in-memory rows | Filter/reverse smoke included, execution **NotRun** |
| UX-239 | **partial** | Selected/focused key retained as UI preference; actual keyboard focus restoration not implemented | Narrator/Tab/DPI **NotRun** |
| UX-240 | **partial** | Stable per-snapshot keys; old tab views unmounted; visibility-state updates may still trigger renders | UI profiler and rerender count **NotRun** |
| UX-241 | **implemented in subset** | `SnapshotRevision` enforced for index publish, query publish, selection; existing `SelectNode` still rejects stale ID | Revision gate assertion included, execution **NotRun** |
| UX-242 | **partial** | On-demand native visual-tree/GC/working-set/private-bytes probe and dispatcher queue proxy; no actual p50/p95 input latency or layout-pass benchmark | Entire Windows profiling matrix **NotRun** |

**Summary:** No claim that all 20 items are complete. In particular, UX-224, UX-229,
UX-239, UX-240, and full UX-242 need follow-up within WinUI; not upstream permission to
edit other projects. Native validation gates remain open.

## Test plan and evidence ledger

| Check | Exact command / scenario | Status |
|---|---|---|
| Scope | GitHub compare `master...feat/ux13-virtualized-render-budgets-20261115` | **PASS (GitHub diff)**: five files, all within permitted WinUI project |
| Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** (no dotnet/Windows) |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| Workspace reload smoke | `dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke/CircuitWeave.Studio.WorkspaceReload.Smoke.csproj -c Release` | **NotRun** |
| Local headless probe | Settings → Run UX13 headless projection checks; 10/100/884/10k, exact search, revision cancellation, preferences | **NotRun** |
| Native recycling | Load accepted 10/100/884/10k real snapshots; scroll top/middle/bottom; use **Measure native viewport** before/after | **NotRun** |
| Responsiveness | Use **Sample dispatcher p50/p95 proxy** and separate WPA/ETW full input-to-render traces, layout passes | **NotRun** |
| Memory | Record managed heap, process private bytes and working set before/after scroll, switching tabs, unloading | **NotRun** |
| Negative semantics | NoProject, missing source map, missing waveform/trace, truncated transition, unmapped node, corrupt digest, watcher cancellation, stale selection | **NotRun** |
| Accessibility | Keyboard Tab/Shift+Tab, reading order/UIA, Narrator, 100/150/200% DPI, High Contrast | **NotRun** |
| Tool safety | Opening each tab / switching legacy/new cannot launch providers; source-execution and physical GUI guards preserved | Code-only review, runtime **NotRun** |

Each Windows measurement must record actual Windows build, .NET SDK, monitor DPI,
Reactor package version, snapshot path/digest, viewport size, samples, scroll direction,
measured **realized children** and post-unmount retention. A 10k array alone does **not**
establish a 10k row virtualization PASS.

## Regression and rollback

- **Known risks:** preview.18 `VirtualListRef` / `ItemsRepeater` native behavior is
  unverified without Windows build; fixed 460 DIP viewport may not be ideal in
  narrow windows; Source Map legacy group detail is absent from the pilot;
  true keyboard focus restoration and complete high-volume external result previews
  are not implemented; source-map index is capped and cannot imply total coverage.
- **Safe rollback now:** Settings → **Use legacy large-data panels**; the
  `WorkbenchContent` code and original scroll/pagination remain untouched.
- **Code rollback:** revert UX13 changes or close this draft PR. No format, schema,
  evidence, compiler, ToolProviders, external tools, CI, published artifact or
  `WorkbenchLoadGate` migration is involved. Existing UI-only options aren't
  embedded in the publication and do not create any new verification authority.

Native framework guidance consulted:
- https://microsoft.github.io/microsoft-ui-reactor/0.1.0-preview.18/collections/
- https://learn.microsoft.com/en-us/windows/apps/develop/performance/optimize-gridview-and-listview
- https://learn.microsoft.com/en-us/windows/apps/develop/performance/optimize-xaml-layout
