# UX03 implementation evidence — scoped WIP (2026-11-15)

> **Not accepted / not complete.** This is an implementation and review ledger, not a claim that UX03 is closed. All Windows, compile and performance results below are **NotRun**. The normative checklist in `UX03-explorer-inspector.md` remains unchanged.

## Baseline and scope

- Repository: `yuriyyak23/CircuitWeave.Studio`, base branch: `master`; initial audited HEAD `ec37538e9de4d4ad7b784d544adbebc14ca42471`. While the branch was being developed, UX00/UX01 were merged and master advanced; UX03 was reapplied on current PR parent `6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c` without copying out-of-scope changes. The PR's actual base/head SHAs should be read from live GitHub PR metadata.
- Authoritative inputs checked: `refactoring/UX03-explorer-inspector.md`, `README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`; current `Components/WorkbenchSidePanels.cs`, `WorkbenchNavigation.cs`, `WorkbenchContent.cs`, `StudioWorkbench.cs` and imported public `StudioGraphSnapshot`, `StudioWorkspaceSession`, `StudioImportedSourceMap` contracts.
- Runtime baseline: `Microsoft.UI.Reactor 0.1.0-preview.18`, `Microsoft.WindowsAppSDK 2.6.6-experimental`, .NET 11 / C# 15, `net11.0-windows10.0.22621.0`. Existing `Workbench.Workbench.Smoke`-style tests reside outside the allowed write scope; no external test or project was modified.
- GitHub baseline CI: no combined status checks and no PR-triggered workflow runs returned for base commit at inspection time. This is **not PASS**.
- Baseline gap: `WorkbenchSidePanels.cs` hosts giant paginated ComboBox/button Explorer and ScrollView Inspector. Source/graph/artifact navigation is mixed and pin/compare and large virtualized tree are absent. Design/physical traceability still depends on upstream validated identities.

## Architecture delta and actual interaction

- **New `Components/Ux03Projection.cs`:** read-only UI index constructed once after validated `StudioWorkspaceLoader.OpenAsync` and retire-summary tasks, off UI thread and before a ticket can commit. Unique ID addressability, explicit `ModuleId` ancestry, child counts, bounded 4,096-row descriptors, cycle handling and unique source-map identity checks; no name-derived links, no process or filesystem access.
- **New `Components/Ux03Panels.cs`:** four independent Explorer modes (Design, Sources, Captured/Generated, Artifacts), count-based Reactor `VirtualList` with fixed scroll height and stable keys, lazy flattened outline with expansion, filters, kind labels, scoped recents/favorites, exact reveal via ID-filter, go to existing parent/top. Context Inspector includes Properties, Connections, Source, Evidence, read-only bounded JSON property subset, immutable digest/path/ID copies, already-imported RTL/MLIR text preview, snapshot-aware Pin and two explicit same-revision property comparisons (diff-only).
- **New `Components/Ux03Clipboard.cs`:** clipboard changes only on user button activation; no artifact mutation.
- **Scoped `StudioWorkbench.cs` change:** accepted snapshot creates the projection and clears local selection; a `View → Use legacy Explorer / Inspector` toggle retains the original panels unmodified; `WorkbenchNavigation.SelectNode(expectedSnapshotRevision)` remains the node-selection authority and WorkbenchLoadGate remains unchanged.
- **`Ux03Smoke` project:** tests projection, negative identity/status guards, 10k-node bounded descriptor behavior, without WinUI. `CircuitWeave.Studio.WinUI.csproj` excludes these test sources from app compilation. Cross-project references are read-only.
- **Design compromise:** current implementation is a virtualized **flat outline**, NOT a native `TreeView`; true TreeView UIA semantics, native context menu and scroll-to-selected remain open. `VirtualList` is present in Reactor documentation; compatibility with the pinned preview build is **unverified without Windows build**.

## UX-ID status by normative specification

| UX-ID | Status | Code evidence / remaining gap | Verification |
|---|---|---|---|
| UX-037 | Partial | `Ux03Projection.ModuleId` hierarchy + `Ux03Explorer` bounded outline; **no native TreeView**. | Projection smoke written; native UI NotRun. |
| UX-038 | Partial | `Ux03BrowserState.Expanded` keyed by revision, expand/collapse buttons; no native TreeView expansion keyboard evidence. | Projection smoke written; GUI NotRun. |
| UX-039 | Partial | Exact ID/name filter and text `MATCH` prefix; no character-level highlighted substring. | Search smoke written; GUI NotRun. |
| UX-040 | Implemented (code) | `Kinds` filter Module, Operation, Register, Port, Memory, State, Unknown, plus Instance/All. | Kind smoke written; NotRun. |
| UX-041 | Implemented (code) | `ChildCount()` counts unique declared ModuleId children, displayed in rows. | Parent/child smoke written; NotRun. |
| UX-042 | Implemented (code) | Distinct type glyphs plus visible `Kind` label in Name/Kind mode. | WinUI visual NotRun. |
| UX-043 | Partial | Open via selection; copy/relations/source gates in Inspector, but **no native context menu**. | Identity guards smoke written; GUI NotRun. |
| UX-044 | Partial | Reveal expands explicit ancestors and filters exact selected ID to first result; no verified `ScrollToIndex` behavior. | Exact search smoke written; GUI NotRun. |
| UX-045 | Implemented (code) | Parent and Top buttons use `Projection.Parent`/`Top`, disabled on missing identity. | Hierarchy smoke written; NotRun. |
| UX-046 | Implemented (code) | 12-entry recent objects keyed to browser-state revision; recall guarded by existing identity. | Code review; UI NotRun. |
| UX-047 | Implemented (code) | Snapshot-local favorites toggle/recall, not stored in publications. | Code review; UI NotRun. |
| UX-048 | Implemented (code) | Name / Name+Kind / Name+Kind+ID switch, tooltip retains full ID. | UI NotRun. |
| UX-049 | Partial | Lazy stack walk of expanded paths + 4,096 cap + fixed-height VirtualList; native TreeView lazy children not delivered. | 10k smoke written; performance NotRun. |
| UX-050 | Implemented (code) | Separate Design and Source Inventory modes with no implied equivalence. | UI NotRun. |
| UX-051 | Implemented (code) | Separate captured and generated file lists and producer-provenance labels. | UI NotRun. |
| UX-052 | Partial | Artifacts mode: ID/path filter, kind, imported sizes/SHA, bounded already-captured RTL/MLIR preview; no category/status filter grid or generic preview API. | UI NotRun; upstream preview availability dependent. |
| UX-053 | Partial | Node, source, artifact, captured, generated details conditional on exact kind; shared cards rather than fully type-specific layouts. | UI NotRun. |
| UX-054 | Implemented (code) | Inspector sections Properties / Connections / Source / Evidence. | UI NotRun. |
| UX-055 | Partial | Identity, Type, Metadata and Provenance labels; no comprehensive Ports property section for unknown schema. | UI NotRun; external data gap. |
| UX-056 | Implemented (code) | Clipboard buttons copy exact supplied node ID, source symbol, SHA, source/artifact paths. | Clipboard GUI NotRun. |
| UX-057 | Partial | Truncated display + tooltip and copy-full path; no dedicated expand-to-full-path UI. | UI NotRun. |
| UX-058 | Implemented (code) | `JsonProperties` read-only UI-derived subset, first 64 keys/value text bounded + explicit truncation/projection label. | JSON budget smoke written; NotRun. |
| UX-059 | Implemented (code) | Unknown / UNMAPPED / missing fields explicitly rendered; no synthetic engineering values. | Negative contract smoke written; NotRun. |
| UX-060 | Implemented (code) | Revision-bound pinned ID; stale revision hides object, marks STALE, no repinning implicit old data. | Navigation stale smoke written; GUI NotRun. |
| UX-061 | Partial | Explicit A and B from two graph nodes in same snapshot, compares supplied properties only; no type-cross comparison. | GUI NotRun. |
| UX-062 | Partial | Structural edge navigation requires both exact extant graph IDs; cross-probe remains disabled without verified exact relation API. | Dangling edge smoke written; NotRun. |
| UX-063 | Implemented (code) | Accepted revision, project ID, graph snapshot, graph source digest, bridge digest, artifact SHA/status. | UI NotRun. |
| UX-064 | Partial | Property values visibly imported, JSON projection visibly UI-derived, Unknown explicit; no per-field provenance authority API. | UI NotRun; upstream gap. |
| UX-065 | Implemented (code) | Diff-only switch compares A/B imported graph properties by key; UI-only, never changes snapshot. | UI NotRun. |
| UX-066 | Implemented (code) | `MappingStatus` distinguishes missing, incomplete digest/origin, ambiguous and stale project/snapshot; no names-as-mappings. | Foreign digest / ambiguous / stale smoke written; NotRun. |

All 30 IDs are accounted for. **Implemented (code)** does not imply Windows verification. UX-037, 038, 039, 043, 044, 049, 052, 053, 055, 057, 061, 062, 064 are not fully delivered. The remaining checkboxes in the normative phase Markdown stay open.

## Safety and negative scenarios

- `NoProject`: unchanged empty state; no conceptual CPU/RTL inferred.
- `Partial` or `Unknown`: missing property, path, relation, digest or source inventory is shown as unavailable, never auto-filled.
- `Duplicate node ID`: excluded from the addressable projection. `Duplicate source-map ID`, unexpected digest, stale project/source-map snapshot, or unknown source location: no `ExactSource` navigation. A same display name cannot create relation.
- `Invalid/dangling edge`: not exposed by structural relation action. Structural adjacency is never cross-probe, never `Verified`.
- `Pinned selection`: previous snapshot revision cannot be reused as current. UI-only favorites/recents also reset logically at revision change. Pending watcher/manual refresh still uses the existing latest-request-wins load gate.
- `Artifact`: preview only already-imported bounded strings; no browsing native process and no filesystem open in Render. Clipboard never overwrites published files.
- `Evidence`: status texts make `STRUCTURAL ONLY`, `NOT RUN`, `UNQUALIFIED`, `STALE`, `UNKNOWN` explicit. A matching SHA is byte integrity only, not proof of RTL functional equivalence.
- `Large inventory`: only at most 4,096 graph row descriptors and one virtual viewport (or 4,096 matches per auxiliary list) exposed to UI. **Not a measured frame/RSS guarantee**; 10/100/884/10k Windows real snapshots still required.

## Exact reproducibility commands and outcomes

| Check | Command / method | Outcome |
|---|---|---|
| Windows .NET 11 Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** — this session has Linux and no `dotnet` installed. |
| WinUI-local projection smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/Ux03Smoke/Ux03Smoke.csproj -c Release` | **NotRun** — no `dotnet`. Assertions committed, not executed. |
| Existing load/nav smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke -c Release` | **NotRun** — no `dotnet`; external test project unchanged. |
| Windows WinUI mouse/keyboard | GUI expand, select, filter, reveal, copy, pin, diff, long path, legacy fallback | **NotRun** — no Windows host. |
| Narrator/UI Automation/High Contrast/DPI | Windows Narrator, Keyboard, Accessibility Insights, DPI 100%/150%/200% | **NotRun** — no Windows host. |
| 10 / 100 / 884 / 10,000 inventory, p95 / RSS | Actual large read-only snapshots with UIA realized elements, trace memory/scroll/focus | **NotRun** — no Windows host or measured fixtures. |
| GitHub CI on master | Combined status and PR workflow queries for baseline | **No checks/runs returned**, not PASS. |

## Out-of-scope prerequisites, review and rollback

- **Native TreeView/keyboard focus/scroll-to:** compile and run a pinned Reactor preview.18 WinUI spike and perform actual keyboard / Narrator click-through before closing UX-037/038/044/049. A different framework or new external UI dependency is not authorized here.
- **Exact source↔HWIR↔RTL/physical:** current imported fields alone do not supply independently qualified per-relation evidence. Disabled/fail-closed affordances are intentional; upstream source-identity and provenance contract requests must be separate PRs, NOT part of UX03.
- **Raw quantitative explanation, universal file preview, artifact status semantics, full Port metadata:** some publishers do not supply these values; display `Unknown` or disabled Explain, not fabricated facts.
- **Rollback now:** toggle `View → Use legacy Explorer / Inspector` without changing snapshot or artifacts. **Permanent rollback:** revert this UX03-only commit set / remove `Ux03Panels`, `Ux03Projection`, `Ux03Clipboard`, `Ux03Smoke`, the small `StudioWorkbench` branch, and `.csproj` exclusion; the original `WorkbenchSidePanels` and underlying contracts were not edited. Do not change WorkbenchLoadGate or bypass existing process consent/native execution controls.
- **Screenshots:** none supplied because no Windows application was executed; not a verification artifact.

## Phase-close gate

Do not mark UX03 complete until Windows Release build and tests are PASS, a real native hierarchy/accessibility path is exercised, 30 UX-ID gaps are addressed or formally blocked with approved upstream ownership, and actual large captured snapshots pass measured viewport/identity/stale checks. Keep this PR in draft.
