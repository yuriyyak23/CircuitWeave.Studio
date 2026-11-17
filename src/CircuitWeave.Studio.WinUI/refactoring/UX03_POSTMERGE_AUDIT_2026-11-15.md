# UX03 post-merge completeness and correctness audit — 2026-11-15

> **Implementation follow-up, not phase closure.** PR #18 merged; after merge, the authoritative UX03 checklist still contains 30 open tasks. This document audits the code and the corrections on a new, separate branch. **No Windows build or UI test was run.** A written smoke assertion is not a PASS.

## Baseline
- Repository: `yuriyyak23/CircuitWeave.Studio`. Verified merged PR: [#18](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/18). New correction branch: `fix/ux03-postmerge-audit-20261115`, based on `master` `ddbcb93bd3777a05c479cff96f1c7abbf34de625` at audit start.
- Read authoritative `refactoring/UX03-explorer-inspector.md` from the current branch alongside README, ARCHITECTURE_GUARDS, DEPENDENCY_GATES, BASELINE_PROBLEMS and AUDIT_2026-11-15. Checked actual StudioWorkbench, Ux03Projection/Panels, WorkbenchNavigation, importer and loader contracts; other projects were **read-only**.
- Scope: only `src/CircuitWeave.Studio.WinUI/**`; no changes to importer, producer, tools, external smoke tests, CI workflows or immutable artifacts. Existing WorkbenchLoadGate and user-over-watcher prioritization remain.
- CI baseline: GitHub Actions query returned no workflow runs for master; this is **NotRun**, not PASS. Local executor is Linux with no `dotnet`, WinUI Windows SDK or GUI.

## Confirmed post-merge defects and corrections
1. **P0 — watcher refresh orphaned the new UX03 index.** `StudioWorkbench.OpenAsync` set the projection/selection inside `if (!automatic)`; automatic refresh committed a new session but left old projection. Moved both setters outside branch; navigation still increments revision and accepted snapshots still win exclusively via WorkbenchLoadGate.
2. **P0 — HWIR module hierarchy could be flat.** `HwirGraphImport` names module graph nodes `module:<rawModuleId>` but stores child `ModuleId=<rawModuleId>`. Previous index performed only direct dictionary lookup. Now accepts an explicit importer canonicalization `module:` for module identity, with uniqueness and kind checks; no `DisplayName` inference.
3. **P0 — valid source association was blocked by wrong identity assumptions.** `Graph.SnapshotId` is e.g. `hwir:<top>`, not `ProjectId`. `Graph.Provenance.SourceDigest` is not the same per-origin identityDigest. Removed those false equalities. Source association is admitted **only** when the exact in-memory `StudioWorkspaceSession` was loader-accepted and `StudioSchedulerCallProvenance.CanonicalHwirDigestMatched` was true; the loader validates every map origin against the canonical digest-matched HWIR document. Without this witness the mapping is **Blocked**, not Verified. No RTL/physical cross-probe is synthesized.
4. **P1 — graph selection from another view not reflected in Explorer.** WorkbenchNavigation's selected graph ID is now passed to Explorer; selection/favorites/reveal use that authoritative ID and existing revision gate. When accepted session changes, `BelongsTo` prevents reusing the previous UI index even if a graph object is shared.
5. **P1 — Reveal and actions incomplete.** Exact-ID filter shows selected item first; `VirtualListRef.ScrollToIndex(0)` issues a viewport jump. Added Reactor `MenuFlyout` action menu for visible graph rows; canonical-source action is omitted entirely without validated association. No external launcher.
6. **P1 — Artifact and source/property context too shallow.** Added artifact-kind and SHA declaration filters and actual byte-size labels, show/copy full paths, source identity digest + scope, optional captured excerpt through existing `CapturedNodeSource.Excerpt` on explicit click. Data continues to be imported read-only; SHA match means byte integrity only.
7. **P1 — JSON property preview could merge two clipped source keys and emit invalid truncated JSON.** Changed to a capped, valid JSON document with separate Key/Value entries, bounded field count and an explicit `Truncated` flag. Does not claim to preserve original published JSON bytes.
8. **P1 — source map status repeatedly scanned large lists during Render.** Exact mapping lookup, mapping counts and structural edge adjacency are built once in the accepted projection, outside Render.

## Coverage matrix — every normative task (no omissions)
| ID | Disposition | Code or limitation | Test / evidence |
|---|---|---|---|
| UX-037 | Partial | Canonical ModuleId hierarchy fixed; still virtualized flat outline, not native TreeView | 10k hierarchy smoke written; Windows NotRun |
| UX-038 | Partial | Expanded state scoped to revision; button expand/collapse; no verified native arrow-key tree behavior | smoke written; keyboard/UIA NotRun |
| UX-039 | Partial | ID/name query and explicit MATCH marker; no substring highlighting | search smoke written; visual NotRun |
| UX-040 | Implemented (code) | Kind filter includes Module, Instance, Operation, Register, Port, Memory, State, Unknown | kind smoke written; NotRun |
| UX-041 | Implemented (code) | Counts from unambiguous ModuleId parent assignments | HWIR importer-format smoke written; NotRun |
| UX-042 | Implemented (code) | Distinct node-type glyph and always available kind via display mode | WinUI NotRun |
| UX-043 | Partial | Reactor MenuFlyout: Open, Copy ID, Relations, conditional canonical source action; full Source view navigation missing | native MenuFlyout docs verified; GUI NotRun |
| UX-044 | Implemented (code) | Reveal expands declared parents, exact ID first, VirtualListRef.ScrollToIndex(0) | Windows scrolling NotRun |
| UX-045 | Implemented (code) | Parent/Top buttons enabled only for existing module/node | hierarchy smoke written; NotRun |
| UX-046 | Implemented (code) | 12 recent selections, revision-bound, only existing ID can be reopened | UI code review; GUI NotRun |
| UX-047 | Implemented (code) | Snapshot-local Favorite toggle and validated recall, no artifact writes | UI code review; GUI NotRun |
| UX-048 | Implemented (code) | Name / Kind / ID modes and full ID tooltip and copy | GUI NotRun |
| UX-049 | Partial | Only opened paths flattened, 4096 descriptors, VirtualList viewport; no native lazy TreeView child API | 10k smoke written; realized UI perf NotRun |
| UX-050 | Implemented (code) | Independent Design and Sources modes | GUI NotRun |
| UX-051 | Implemented (code) | Separate Captured and Generated file inventory modes | GUI NotRun |
| UX-052 | Partial | Artifact Kind+declared SHA filters, actual imported size and digest status, RTL/MLIR-only preview; no universal preview/status model | GUI NotRun; producer limitation |
| UX-053 | Partial | Typed known node/source/captured/generated/artifact details; shared layouts still used | GUI NotRun |
| UX-054 | Implemented (code) | Inspector Properties, Connections, Source, Evidence | GUI NotRun |
| UX-055 | Partial | Identity/Type/Ports/Metadata/Provenance headings; full port and per-field schema unavailable | upstream API limitation |
| UX-056 | Implemented (code) | Copy exact ID/SHA/source symbol and path via button actions | Windows clipboard NotRun |
| UX-057 | Implemented (code) | Short path + explicit Expand full path + Copy full path | Windows GUI NotRun |
| UX-058 | Implemented (code) | Parseable read-only UI-derived JSON with 16-row cap and explicit truncation, no key collisions | JSON smoke written; NotRun |
| UX-059 | Implemented (code) | Unknown/Unavailable/Blocked distinguish missing observations from imported data | negative smoke written; NotRun |
| UX-060 | Implemented (code) | Pin keyed to revision; stale pin never reused for current selection | revision smoke written; GUI NotRun |
| UX-061 | Partial | A/B same-revision graph property compare, non-graph type diff not available | GUI NotRun |
| UX-062 | Partial / upstream blocked | Structural adjacency only between extant IDs; canonical source association read-only; no qualified cross-probe to external outputs | dangling/foreign/stale smoke written; NotRun |
| UX-063 | Implemented (code) | Project/revision, canonical origin digest, graph ID, artifact SHA, authority indicators | GUI NotRun |
| UX-064 | Partial | Explicit Imported, UI-derived JSON, Unknown/Unavailable and structural-only; no per-field provenance authority | upstream limitation |
| UX-065 | Implemented (code) | A/B imported-graph-property diff-only toggle | GUI NotRun |
| UX-066 | Implemented (code) | Ambiguous, missing, blocked-without-canonical, stale-session scopes; no guessed association | negative tests written; NotRun |

**Counts:** {"Partial":11,"Implemented-code":19}. `Implemented (code)` means source has corresponding bounded behavior; without build/GUI acceptance it is **not** an independently verified completion. The phase remains open.

## Negative test matrix
- Two distinct nodes with same display name never establish a mapping. Duplicate node IDs are excluded from addressable hierarchy; duplicate source-map entries are ambiguous and cannot cross-probe.
- Dangling structural edges do not navigate, and even a structurally connected edge is **not** independently verified behavior.
- Graph snapshot identity `hwir:core`, source-map project identity `project-1`, and null graph SourceDigest are legal; a loader-validated canonical origin may still associate exact IDs. Without canonical witness, the same producer map is only `Blocked`.
- In-memory workspace replacement (even when the graph pointer happens to match) invalidates the old projection's source authority. Old pinned revision and old navigation click cannot be promoted to new accepted revision.
- NoProject, partial inventories, no declared SHA, unavailable/corrupt preview, unknown fields, incomplete paths: explicit unavailable/blocked text, no invented hardware data.
- `Ux03Smoke/Program.cs` contains assertions for hierarchy, filters, duplicate IDs, source digests/snapshots, stale selection, 10,000 children and JSON truncation; **not executed here**.

## Reproducible validation checklist
| Check | Exact command / procedure | Status |
|---|---|---|
| Windows Release WinUI | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** — no Windows/.NET 11 SDK host |
| Headless UX03 smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/Ux03Smoke/Ux03Smoke.csproj -c Release` | **NotRun** — no `dotnet` |
| Existing Workbench navigation/load-gate smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke -c Release` | **NotRun** — no `dotnet`, external tests untouched |
| Native UX03 WinUI | Expand/collapse, menu, find, reveal/scroll, source, copy/pin, compare, watcher reload | **NotRun** |
| Keyboard accessibility | WinUI Tab/Arrow/Enter, Narrator/UIA, 100/150/200% DPI, High Contrast | **NotRun** |
| Real inventory scale | 10/100/884/10k; count realized elements, p95 scroll/frame, RSS, stale events | **NotRun** |
| Current diff scope | Compare against master; only `src/CircuitWeave.Studio.WinUI/**` | Review required before merge |

**Reactor evidence:** the pinned official [Collections](https://microsoft.github.io/microsoft-ui-reactor/0.1.0-preview.18/collections/) documents `VirtualListRef.ScrollToIndex`; [Dialogs and Flyouts](https://microsoft.github.io/microsoft-ui-reactor/0.1.0-preview.18/dialogs-and-flyouts/) documents `MenuFlyout(target, MenuItem(...))`. Documentation is not compilation evidence.

## Explicitly open / outside-scope blockers
- UX-037/038/049: native hierarchical TreeView is still a virtualized **flattened outline**. All native focus/expanded ARIA and tree arrow-key behaviors require a compatible WinUI native adapter and real host QA. The current UI does not instantiate 10k tree controls.
- UX-039: text MATCH marker is not substring highlighting.
- UX-043/062: native per-row action flyout exists, but full navigation to independently qualified source/HWIR/RTL/physical related entities is not supported without exact producer relations. Only structurally extant edges are selectable. Captured excerpt uses published source identity checks; no other files are opened.
- UX-052/053/055/061/064: generic binary preview, per-field provenance/schema, non-graph comparison, full port metadata need upstream contracts beyond existing import data. Render Unavailable, never generate fake identities/proof.
- No Windows GUI screenshot/perf or smoke PASS may be claimed until executed. The phase cannot be closed by this PR.

## Security, regression risk, rollback
- Regressions to check: concurrent watcher/manual loads, back/forward navigation, duplicated keys, focus retention after row recycle, source digest mismatch, context flyout behavior in the pinned Reactor package, high-contrast/DPI and text clipping.
- All changes read-only, no `Process.Start`, no filesystem read in `Render()`, no override of tool registry/sandbox/AppContainer/Yosys or Slang source-execution blocks, no physical GUI auto-handoff.
- Immediate rollback: `View → Use legacy Explorer / Inspector`. Permanent rollback: revert the new UX03 correction PR only; original WorkbenchSidePanels and upstream importer/verification contracts are unchanged.
