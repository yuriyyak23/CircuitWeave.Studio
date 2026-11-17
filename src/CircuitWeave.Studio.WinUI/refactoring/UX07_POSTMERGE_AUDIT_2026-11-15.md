# UX07: post-merge correctness/completeness audit — 2026-11-15

> **Do not mark UX07 complete merely because PR #19 was merged.** This is the WinUI-local correction PR for UX07 only. Initial audited `master`: `ddbcb93bd3777a05c479cff96f1c7abbf34de625`. Corrective branch was rebuilt from current `master` with only UX07-scoped changes; base SHA is recorded in PR metadata. All changes must stay under `src/CircuitWeave.Studio.WinUI/**`.

## Source/baseline inventory

- PR [#19](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/19) is **merged** at `3772f793a3d987aecc35c9ea386fca698a8168de`. Original UX07 view and old paged tables both exist in `master`.
- Compared against the actual [UX07-waveform.md](UX07-waveform.md), [ARCHITECTURE_GUARDS.md](ARCHITECTURE_GUARDS.md), [DEPENDENCY_GATES.md](DEPENDENCY_GATES.md), [BASELINE_PROBLEMS.md](BASELINE_PROBLEMS.md), [README.md](README.md), [AUDIT_2026-11-15.md](AUDIT_2026-11-15.md) and [TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
- **Public read-only APIs**: `StudioWorkspaceSession.Signals/Timeline`, `StudioWaveformArtifactSelection.CaptureVcdIndexAsync`, `PinnedVcdSummary.ReadSignalPageAsync` (100 transitions, digest validated around query), `VcdTimelineIndex.LastTimestamp/Timescale`, `VcdTimescale.FemtosecondsPerTick`. No new reader/parser/EDA engine.
- **Existing fallback**: `WorkbenchContent.cs` 80-item paged signals/transitions and `WaveformViewerPreviewPanel.cs` existing SHA check and one-use GTKWave approved action. No modifications to external ToolProviders/Traces/Contracts/Integration, no new native launch.
- Existing fixtures outside WinUI: `samples/HybridCPU/scalar_addw.sample.vcd`, `tests/CircuitWeave.Studio.VcdIndex.Smoke`, `tests/CircuitWeave.Studio.Workbench.Smoke` (read-only, unchanged). Windows WinUI host and .NET 11 SDK are **not available** in this execution environment.

## Confirmed merged regressions and corrections

| Finding | Importance | Fix / negative acceptance |
|---|---|---|
| Positive `BigInteger.ToString("X")` may contain sign-preserving zero nibble (`0A` instead of `A`) | P1 | Strip unsigned sign-padding only for hexadecimal display; preserve known width/0-1 gating; synthetic `1010 -> 0xA` |
| 100k transitions at identical timestamp caused linear scans in `AtOrBefore`/`Adjacent`/`Slice` | P0 | Binary lower/upper bounds, no unbounded per-render repeat-timestamp walk; 100k identical timestamp negative fixture |
| Mixed `X/Z` vector reduced to `X` label | P1 | Explicit `X/Z`, raw vector retained; unknown stays unknown, no zeroing |
| Full `LastTimestamp` was exposed when 100k preview was truncated | P0 | Limit preview to last actually published preview event; use full bounds only in explicitly SHA-checked indexed mode |
| Go to timestamp only understood integer ticks; physical units were ignored | P1 | Exact SI `s/ms/us/ns/ps/fs` input via `BigInteger` × femtoseconds, reject fractional tick/unknown scale/overflow/out of bound |
| Up to 100k catalog names were grouped, scoped and aliases searched in UI Render | P1 | Build per-revision hierarchy and alias index off dispatcher; bounded eight-children-per-page scope browser; 65536-scope-prefix hard ceiling with explicit TRUNCATED notice; preserve scope ambiguity warning |
| Incomplete waveform beyond preview was not integrated with the existing page API | P1 | Explicit SHA-checked indexed viewport mode; complete ≤100-event selected-signal interval rendered, >100 pages *not* rendered as if complete; prior value is Unknown. Full-file next transition uses existing bounded reader |
| Viewer handoff was only instructions, with no contextual action | P1 | Callback navigates to existing `waveviewer` approved panel; opening a panel does not call a process or bypass pin/sandbox/one-use consent |
| UI state was bound to workspace reference but not separate accepted snapshot revision | P0 | Prepared data, selection, index, async work and SVG export gated on both workspace and `SnapshotRevision`; reset busy/self-check on revision change |
| Synthetic 100k tests ran on UI dispatcher | P1 | Execute local checks through `Task.Run` on explicit action; never claim it is producer/independent verification |
| Export lacked cursor/marker guides and could target publication directory | P1 | SVG includes exact cursor/A/B, source/timescale notice, XML-escaped/sanitized text; `FileMode.CreateNew`, prevent path inside admitted published project |
| UX13 virtualized pilot can hide the UX07 timeline | P0 | Host routing must expose timeline by default while keeping UX13 virtualized tables as an explicitly selectable fallback; check primary and split views |

## 22-point task matrix — implementation versus verification

*Implemented = change authored, **not** compiled/Windows accepted. Partial = native/producer boundary or unfinished feature. Tests named below are authored checks unless labeled NotRun.*

| ID | Status after corrective code | Evidence and remaining verification |
|---|---|---|
| UX-121 | Implemented (NotRun) | `WaveformTimelineProjection.Slice`, `DrawRow`; ≤8 signal rows ×96 edges; indexed ≤100 page |
| UX-122 | Partial | Shared interval and single horizontal scrolling host for ruler/rows; native scroll/DPI acceptance NotRun |
| UX-123 | Implemented (NotRun) | Zoom/fit/pan and exact source window; GUI click-through NotRun |
| UX-124 | Implemented (NotRun) | Tick cursor and integer physical time from checked timescale, unknown when absent |
| UX-125 | Implemented (NotRun) | Two markers + guides, also included in SVG |
| UX-126 | Implemented (NotRun) | `BigInteger` Δt × magnitude with no rounding, huge boundary fixture |
| UX-127 | Partial | Bounded hierarchical drilldown based on flattened dotted names; exact native TreeView/scope identity not supported by current catalog contract |
| UX-128 | Implemented (NotRun) | Full name/code query with max 20 visible results |
| UX-129 | Implemented (NotRun) | Max eight read-only pinned signals per session/revision |
| UX-130 | Partial | Module/subscope hierarchy and parent navigation are display projections; exact escaped scope grammar unavailable |
| UX-131 | Implemented (NotRun) | Unsigned raw bin; hex/decimal only 0/1 with exact width ≤256; `0xA` fixed |
| UX-132 | Implemented (NotRun) | 0/1/X/Z/X-Z-mixed/? labels + raw values; never normalize unknown to 0 |
| UX-133 | Implemented (NotRun) | Actual transition timestamps only; >96 row or >100 indexed page = dense/no partial graph |
| UX-134 | Partial | Indexed *next* via digest-checked page; previous in full file requires backwards seek API, so only within complete loaded viewport |
| UX-135 | Implemented (NotRun) | Exact integer ticks and decimal physical units with conversion/magnitude alignment and preview/full indexed bounds |
| UX-136 | Implemented (NotRun) | Exact timescale only after hash-checked metadata capture, otherwise visibly unavailable |
| UX-137 | Implemented (NotRun) | Same VCD code aliases, capped display and no name-based net proof |
| UX-138 | Implemented (NotRun) | Signal inspector: scope/width/type/code/values/time/origin; in indexed mode prior-to-viewport = Unknown |
| UX-139 | Implemented (NotRun) | Pin/filter/selection/markers keyed to session+revision in UI, not publication |
| UX-140 | Implemented (NotRun) | Explicit new-file SVG viewport with physical units/cursors/source notice, publication-root target blocked; native picker NotRun |
| UX-141 | Implemented (NotRun) | Explicit button navigates to existing approved viewer panel, does **not** authorize/launch it |
| UX-142 | Implemented (NotRun) | Original 80-row paged fallback intact; UX13 virtualized list remains selectable |

## Traceability, trust, negative boundaries

- **No net-to-signal proof fabricated**: current UI catalog names and VCD codes do not supply admitted bit-range digest, exact source→RTL→VCD relationship or independent witness alignment. Display `Unmapped/Blocked (outside WinUI scope)`. Same code is a valid VCD alias, but not cross-layer proof.
- Cursor Δt, zoom, scope drilldown and SVG = **UI-derived**. Indexed transitions = **observed**. Qualified formal witness = separate authority not present. Do not promote `NotRun`, `Unqualified`, `StructuralOnly`, `Stale`, `Blocked` to `Verified`.
- SHA changes/mismatched catalogs, multiple published candidates with same filename, stale snapshot revisions and unknown timescale must fail closed. Source readers/consent/pins/sandbox unchanged. Opening waveform tab never calls `Process.Start`.
- Indexed query reads **one exact signal and [start,end]** with a bounded page. If a continuation exists, graph is withheld to avoid claiming completeness. Do not infer value just before start.
- Multiple timestamp-equal transitions are observations; final event at that tick is only the last recorded value in parser order, not an invented edge.
- FST/GHW and complete backward indexed navigation remain external viewer / upstream API dependencies, not added parsers in WinUI.

## Verification gates — actual status

| Gate | Command/host | Actual |
|---|---|---|
| Windows Release compile | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun**: Linux container has no `dotnet` or Windows host |
| Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun**: SDK unavailable; tests/ unchanged |
| VCD index smoke | `dotnet run --project tests/CircuitWeave.Studio.VcdIndex.Smoke/CircuitWeave.Studio.VcdIndex.Smoke.csproj -c Release` | **NotRun** |
| WinUI-local synthetic checks | UI **Run UX07 local projection checks**, 30 assertions incl 100k sequential and 100k same-timestamp | **NotRun**; code only, no real VCD authority |
| Window mouse/key/Narrator | Tab/Shift+Tab, pin, zoom, indexed range, previous/next, splitter, cancel, SVG | **NotRun** |
| Light/Dark/High Contrast, 100–200% DPI | Real Windows UIA/manual screen recording | **NotRun** |
| Large published real VCD | 100k transitions, 100k names, p95 UI/render, realized XAML, RSS | **NotRun** |
| Approved GTKWave negative regression | Open Waveforms and explicit viewer panel, never auto-launch; pin and one-use consent required | **NotRun** |
| PR changed-file scope | GitHub compare `master…fix/ux07-postmerge-semantic-audit-20261115` | Pending final pre-PR review |

No screenshots were fabricated. A static source review is **not** a Release build or real GUI verification. Any actual compile or runtime failure should keep this corrective PR draft and unmerged.

## Safe rollback

One UX07-local revert returns to merged PR #19. A narrower rollback removes the `WaveformTimelinePanel` mounting and restores the preserved paged Workbench/UX13 view. Neither rollback changes published VCD/RTL/HWIR, producer/Contracts/Traces, ToolProviders, CI, hashes or approval policy.
