# UX13 post-merge correctness and completion audit — 2026-11-15

> **Status:** scoped corrective implementation, **not fully accepted**. All changes restricted to `src/CircuitWeave.Studio.WinUI/**`.
> PR #20 merged at `a71686f03f50fdf44ac13cb878d4e5071a06e057`.
> Audit baseline `master` `ddbcb93bd3777a05c479cff96f1c7abbf34de625` (refresh before PR).
> Normative source: [UX13-performance.md](UX13-performance.md); also README, ARCHITECTURE_GUARDS, DEPENDENCY_GATES, BASELINE_PROBLEMS, AUDIT_2026-11-15.
> This is **not** a substitute for a Windows/.NET 11 Release build, real native profiling, or EDA fixture data.

## What PR #20 did, and what post-merge audit found

PR #20 introduced `Ux13Projection`, `Ux13VirtualizedPanel`, `Ux13ViewportProbe` and a settings toggle. The current WinUI tree additionally has a virtualized UX03 Explorer and UX04/UX05/UX07/UX09/UX18 panel-specific budgets; this follow-up does **not** undo them.

**Confirmed defects corrected here:**

1. **Unsafe source-map selection:** accepting matching `GraphNodeId` alone enabled a selection despite a foreign/unpinned SHA, duplicate ID, conflicting source origin or stale project scope. UX13 now consumes `TraceabilityProjection.Build` (the existing UX06-local exact-correlation gate), displays its exact/ambiguous/unmapped reason, and enables cross-probe **only for `ExactPublished`**. That status explicitly means structurally admitted source association, **not Verified**. Provenance SHA participates in search-result admission.
2. **Ambiguous graph node keys:** two nodes with the same ID used the same VirtualList key and could both navigate as if exact. Each row now has a distinct snapshot-local presentation key while ambiguous node IDs cannot be selected.
3. **Per-tab state leak:** when a Reactor component instance is reused for a different tab at the *same* SnapshotRevision, old query/sort/partition/viewport hook values remained active. Each state tuple is now revision-**and-tab** scoped; visible indices additionally bind to partition/query/order.
4. **False zero matches during pending search:** UI now says **PENDING** instead of misleading `filtered=0` and differentiates visible-range indices from actually realized native controls.
5. **Scroll restore race / lifecycle:** first visible-range notifications cannot overwrite restored position before restoration is attempted; first-index and finite pixel offset are stored per tab and revision. On unmount, UI-only cancellation sources are disposed; existing `WorkbenchLoadGate` remains unchanged.
6. **Split-view gap:** a second visible UX13-eligible tab in UX02 split mode no longer falls back silently to an unbounded legacy content list. Secondary preferences are separately owned.
7. **Diagnostics / keyboard:** optional native probe distinguishes direct realized ItemsRepeater children from total visual descendants, with bounded inspection. The focus-restoration action uses `TryGetElement` only for an already realized row; it never invokes `GetOrCreateElement` or forces offscreen controls into memory. Dispatcher queue sampling has a two-second per-sample timeout and cannot claim end-to-end input latency.
8. **Test gap:** added independent `Ux13Smoke` project under the WinUI scope with synthetic 10/100/884/10k/10050 graph cases; checks pinned vs unpinned/foreign source-map digests, duplicate IDs, foreign project, unsafe source paths, contradictory source identity, missing map, revision cancellation, per-tab filters, pixel offset.

## UX-ID coverage against the normative checklist

`Implemented code` means a reviewable implementation exists; **it does not mean Windows PASS**.

| ID | Post-merge status | Code evidence | Verification |
|---|---|---|---|
| UX-223 | partial | Finite 460 DIP `VirtualList` for 6 active tabs and eligible split pane; native recycling not observed | WinUI realization **NotRun** |
| UX-224 | partial | Existing UX03 `Ux03Projection.Visible` lazy tree + 320 DIP `VirtualList`; no new TreeView for all hierarchies | Native tree expansion **NotRun** |
| UX-225 | implemented code | Immutable `Ux13Projection`, `Ux13Row` separate from templates | `Ux13Smoke` source added, execution **NotRun** |
| UX-226 | implemented code | Flat row buttons/text, no per-row Card in UX13 pilot | Native realized-controls **NotRun** |
| UX-227 | partial | UX03 lazy `ModuleId` hierarchy + Architecture/Waveforms partitions | Selection disclosure GUI **NotRun** |
| UX-228 | implemented code | One active main projection, only one secondary if user intentionally opens split | Split tab load GUI **NotRun** |
| UX-229 | partial | No row detail until select; UX03 inspector exists, but legacy Inspector remains fallback | Cost per selection **NotRun** |
| UX-230 | partial | Pre-normalized admitted text index; filters only bounded rows, NOT full unadmitted source | Synthetic search **NotRun** |
| UX-231 | implemented code | Debounce 180 ms; canceled latest-result search | Race UI **NotRun** |
| UX-232 | implemented code | Revision gates, explicit on-unmount disposal, unchanged load gate | Pure gate assertions **NotRun** |
| UX-233 | implemented code | First visible index + finite pixel scroll offset per tab/revision | WinUI restoration **NotRun** |
| UX-234 | implemented code | Tab+SnapshotRevision search/sort/partition isolation and state reset | Pure store assertions **NotRun** |
| UX-235 | partial | 10k UI row, 240-char cell caps; other panel-specific graph/text guards remain; some external previews still legacy | 884-node/large text/native **NotRun** |
| UX-236 | implemented code | Display-only bounded preview, no publish mutation | Corrupt/stale GUI **NotRun** |
| UX-237 | implemented code | Total/admitted/filtered/viewport-range; native realized children measured separately, only on user request | WinUI probe **NotRun** |
| UX-238 | implemented code | Immutable local reverse/search, no evidence modifications | Pure filter assertions **NotRun** |
| UX-239 | partial | Focus key per tab, explicit safe restore using realized row; native keyboard continuity not proven | Narrator/keyboard **NotRun** |
| UX-240 | partial | Distinct stable keys, one active projection, visible callback updated only on changed indices | Reactor rerender profiler **NotRun** |
| UX-241 | implemented code | SnapshotRevision, tab, partition, relation digest, current gate; stale selections rejected | Negative identity smoke **NotRun** |
| UX-242 | blocked (Windows) | Manual native direct/descendant counts, managed heap, working set/private bytes, dispatcher queue p50/p95 proxy available | End-to-end input latency/layout passes/retention **NotRun** |

## Strict non-UI correctness checks and test commands

All project or schema changes outside `src/CircuitWeave.Studio.WinUI/**` are prohibited.
A GitHub compare can confirm **scope**, but cannot confirm compile or visual runtime.

- **New pure smoke** (cross-platform, no app launched, synthetic fixtures only):
  `dotnet run --project src/CircuitWeave.Studio.WinUI/Ux13Smoke/Ux13Smoke.csproj -c Release`
- **Existing smoke, read-only**:
  `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release`
- **Existing project/revision smoke, read-only**:
  `dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke/CircuitWeave.Studio.WorkspaceReload.Smoke.csproj -c Release`
- **Release build on supported Windows with .NET 11 and pinned WinUI packages**:
  `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64`

Actual execution during this audit: **NotRun**, because the available host is Linux x86-64 without `dotnet`, WindowsAppSDK runtime or native WinUI. GitHub Actions returned **zero workflow runs and zero check runs** for the reviewed master commit; not evidence of PASS.

## Required Windows UX13 acceptance protocol (manual until native QA is connected)

Record Windows build, monitor scaling 100/150/200%, WinUI/Reactor versions, exact loaded project path and snapshot/artifact SHA, available RAM, viewport size and all probe readings.

1. Load **real accepted snapshots** with 10, 100, 884 and 10k admitted rows. Also run a 10k+ case to confirm truncated/partial coverage and search disclosure. Do not raise reader/trust/byte budgets to fabricate larger data.
2. Use the mounted UX13 active view and split view, scroll top → middle → end → top, capture **Measure native viewport** every time. Compare *realized direct children* and full descendant visual counts; take memory samples before scroll, after scroll and after tab teardown. Verify 10k records do **not** yield 10k simultaneous controls.
3. Measure p50/p95 actual input-to-render latency and WinUI layout passes with a Windows profiler (WPA/ETW, Visual Studio diagnostics/UIA), not by labeling the on-demand dispatcher queue proxy as input response time.
4. Type two queries in quick succession while loading a new snapshot or switching projects; cancel a manual load and trigger watcher reload. Check old `Revision` and source-map SHA cannot reappear; no `NotRun`/`Blocked`/`Unqualified`/missing evidence becomes `Verified`.
5. Change and restore tabs and split panes; verify independent filter/order/partition, first visible row, pixel offset and selected row; use the focus restoration action, Tab/Shift+Tab, arrows, Narrator and UI Automation. Test High Contrast and 100/150/200% DPI.
6. Negative fixtures: NoProject, absent source map, unpinned/foreign artifact SHA, duplicate graph IDs, contradictory source digests, corrupt publication, stale project, incomplete source scope, missing physical units. Expected: **NoCrossProbe/Unmapped/Partial/NotRun** as appropriate; no invented physical/RTL hardware facts or external execution.
7. Check opening/closing tabs never invokes an external provider, code compilers or `Process.Start`. Published artifacts remain byte-identical.

**Acceptance is not satisfied** until release build, smoke, and native tests actually pass with logs and evidence. Screenshot filenames and numerical profile values must never be invented.

## Rollback and trust invariants

Settings → **Use legacy large-data panels** is retained; alternatively revert only the corrective PR after review (PR #20 pilot remains). Neither option changes publication files, loaded data, external providers, native security restrictions, tool pinning, `WorkbenchLoadGate` or independent verification authority.

Referenced native guidance:
- https://microsoft.github.io/microsoft-ui-reactor/0.1.0-preview.18/collections/
- https://learn.microsoft.com/en-us/windows/apps/develop/performance/optimize-gridview-and-listview
- https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.itemsrepeater.trygetelement
