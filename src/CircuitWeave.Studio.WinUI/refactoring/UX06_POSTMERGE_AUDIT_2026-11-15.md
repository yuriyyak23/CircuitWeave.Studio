# UX06 post-merge correctness audit and bounded completion (15 November 2026)

**Status: reviewable WinUI-only draft, NOT a fully compiled or Windows-verified phase.**
Original UX06 PR [#13](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/13) was merged at
`4b9566ce49e25539e2b5f5d047eb734cb632e652`. Initial audit saw master
`ddbcb93bd3777a05c479cff96f1c7abbf34de625`; this follow-up is based on
newer `2838b171e4f3892089c6bbaa75fc355ee504b094`.
All edits belong to `src/CircuitWeave.Studio.WinUI/**`. No other project/producer,
Contracts, Integration, ToolProviders, scripts, workflows or native runtime was changed.

## Normative sources and actual public API

Reviewed current `refactoring/UX06-traceability.md`, `README.md`,
`ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`,
`BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`,
`TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md`;
and the actual `StudioWorkspaceSession`, `StudioWorkspaceLoader`,
`ExactExternalSelectionMapper`, `CrossProbeKinds`, `CapturedNodeSource`,
`CodeViewerCatalog`, `CodeDocumentView`, `WorkbenchLoadGate`, `WorkbenchNavigation`.

Upstream `ExactExternalSelectionMapper` supports only `source-to-net`,
`net-to-signal`, `witness-to-signal` with admitted pins. The current accepted
`StudioWorkspaceSession` does **not** expose a producer-admitted typed external
relation manifest/anchors. Full external or physical/pin/timing/RC/IR
cross-probing is therefore outside WinUI scope: blocked/NotAvailable, never
faked from `RtlSignal`, node names, RTL text or coincident graph edges.

## Findings after merging #13, and disposition

| Finding | Severity | Baseline defect | Post-merge disposition |
|---|---|---|---|
| F01 | build blocker | `stamp`, `restored`, `nextRevision` were declared inside manual-only block but used later; watcher did not update `TraceabilityProjection` | A **parallel merged change in newer master** has already moved these snapshot-owned values out of the manual-only block. Preserved it; do not reintroduce old code. |
| F02 | build blocker | Extra `) ` at end of `TraceabilityExplorer.Render` | A **parallel merged UX14 update** repaired this in newer master. New scoped UI code preserves balanced expression and UX14 `Ux14ExactDefinition.Resolve` logic. |
| F03 | high / false exact | `ExactPublished` needed only pinned Source Map, not the exact HWIR artifact behind current graph | Fixed: pins the **selected** `Project.DefaultGraphArtifactId`, tolerates other HWIR artifacts, validates declared vs actual SHA (case-insensitive hex encoding) and requires both before ExactPublished |
| F04 | medium / wrong status | No source-map contract produced `Unmapped` for all graph nodes, falsely implying assessed absence | Fixed: missing/unpinned map or unpinned default HWIR is `NotAvailable`, while absent edges in a pinned map are `Unmapped` |
| F05 | medium / UX095 | `Show Origin` showed only 11-line excerpt; no bounded file/line navigation | Added `TraceabilitySourceDocument`, guarded by `CapturedNodeSource.Excerpt`; its accepted in-memory captured text opens the existing `CodeDocumentView` at the admitted line; no live file access |
| F06 | medium / UX100 | Breadcrumb line was inert text | Added revision-guarded Source and HWIR Graph actions; RTL/external actions stay disabled. Uses existing Workbench navigation/history |
| F07 | medium / UX101 | Map SHA in every diff row fingerprint made a benign container SHA update look like mass relation changes | Typed correspondence-row diff now separate from source-map/HWIR container SHA changes and project ID comparison; never claims semantic equivalence |
| F08 | medium / UX087 | Four headers existed but rows had two separate two-column `HStack`s | Actual four-column read-only `Grid` row and header; bounded 32-row page, with full provenance in Inspector |
| F09 | low / projection state | Source viewer/selection state could persist across view changes if host reused component | UX06 view keyed by accepted `SnapshotRevision`; snapshot-bound `SelectNode` and current-epoch navigation retained |

**Concurrent code changes:** Newer master also added UX14 F12 source-definition logic,
UX17 comparison props, and UX05 font-size/family props; all were preserved in
this rebased follow-up. The original pre-rebase working branch is **not**
the review branch and must not be merged instead.

## Exact UX-087…UX-101 matrix

| UX-ID | Code status | Actual scope / test |
|---|---|---|
| UX-087 | UI implemented | Four actual visible Source/HWIR/RTL/Physical columns; unavailable stages labeled; GUI NotRun |
| UX-088 | partial | Source-map→graph `ExactPublished` only with both inspected artifact SHA pins; admitted external graph hops absent; smoke defined |
| UX-089 | UI implemented | Typed `ExactPublished` / `Ambiguous` / `Unmapped` / `NotAvailable` text; negative smoke defined |
| UX-090 | UI implemented | Missing relations are not drawn or made clickable; no physical cells invented |
| UX-091 | UI implemented within captured-byte subset | Show Origin uses exact permitted in-memory captured source; missing/ambiguous captures disable full code navigation |
| UX-092 | UI implemented | Related Nodes only same typed source identity, at most 32 visible; 1:N, no name join |
| UX-093 | partial | Assembly/module/file and display-only symbol prefix; no explicit published namespace field |
| UX-094 | partial | Actual exact-node and observed assembly partition counts; producer denominator/excluded partitions unavailable → Coverage Unknown |
| UX-095 | UI implemented within bounded capture | Accepted source path/line/column, 11-line excerpt and existing 65K-character/4096-line read-only C# code viewer, anchored at accepted line; no disk path opens |
| UX-096 | partial | Source/graph/default-HWIR SHA and repo/commit/role/line/candidate hints view/copy; external relation provenance and semantic scope SHA absent |
| UX-097 | UI implemented | Unmapped-only UI filter; Windows GUI NotRun |
| UX-098 | UI implemented | Ambiguous-only UI filter; foreign-digest/graph-origin smoke defined |
| UX-099 | blocked upstream | `ExactExternalSelectionMapper` available but accepted workspace has no authenticated admitted external selection/relation dataset |
| UX-100 | partial | Exact Source and HWIR Graph breadcrumb actions revision-guarded; RTL/external buttons disabled without producer relations |
| UX-101 | UI implemented (bounded) | Previous/current mapping sets: separate correspondence identity deltas, artifact SHA deltas, cross-project NotComparable; not hardware proof |

`N:1` and general physical relations require producer-backed relation manifests;
the current `StudioImportedSourceMap` disallows duplicate `GraphNodeId`, so this UI
does **not** invent N:1 external mappings. No `NotRun`, `Blocked`, `Unqualified`,
`StructuralOnly`, `Stale` or `Truncated` data is promoted to Verified.

## Verification facts, not test plans

Execution environment: **Linux x86_64**, no `dotnet`, no `pwsh`,
no Windows GUI/SDK, no native EDA execution.

| Gate | Actual result |
|---|---|
| GitHub merged PR #13 identity/status | Confirmed merged |
| GitHub comparison latest base→follow-up | PASS static: all changed files under WinUI |
| Static source scan of changed C# parentheses/braces/brackets | PASS static syntactic balance; **not C# compiler proof** |
| `dotnet --info` | FAIL to invoke: command not found |
| `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | NotRun (no .NET 11/Windows host) |
| `dotnet run --project src/CircuitWeave.Studio.WinUI/UX06.Smoke/UX06.Smoke.csproj -c Release` | NotRun |
| `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | NotRun |
| Windows click-through, UIA/Narrator, keyboard, High Contrast, DPI 100/150/200% | NotRun |
| Native viewport recycling / p95 / RSS, real 10/100/884/10k node snapshots | NotRun |
| CI statuses on inspected master | No successful run/status was available; NOT a PASS |
| Screenshot evidence | None; none fabricated |

UX06-local smoke source expands prior negative tests to include a default HWIR among
multiple HWIR artifacts, absent HWIR pin, SHA casing, missing map distinction,
exact captured file/line, ambiguous captured aliases, foreign source path,
source-map-only digest change, manual-over-watcher load gate and stale selection.
These are **unexecuted test sources** until a suitable .NET host runs them.

## Risks, explicit blockers and rollback

- WinUI-local projection is built with `Task.Run` **after accepted loader data**
  and before publishing new UI state. No I/O or process execution was added in
  Reactors `Render()` or click navigation.
- Data model permits only bounded source map graph rows. `HwirNodeId` and
  `RtlSignal` remain non-joined hints. Physical/timing/RC/IR and independent
  formal/semantic equivalence are NotAvailable.
- Relation table uses a finite 32-row page in a scrollable Reactor view,
  **not proven native virtualized ItemsRepeater**; large-data performance and
  High Contrast/DPI need actual Windows evidence.
- Source origin code preview uses existing `CodeDocumentModel` caps:
  65,536 decoded UTF-16 units, 4,096 lines, 2,048 characters/line. Out-of-range
  source position refuses opening; the unique captured source excerpt may
  still be available as a bounded fallback. No decoded preview equals file byte proof.
- This follow-up adds a defaulted `InitialLine` parameter to the existing
  `CodeDocumentViewProps`; existing UX05/UX14 callers and font props remain unchanged.
- Rollback just this PR (not #13): revert these WinUI-only paths; old `Source Map`
  remains the fallback. No published content, compiler/EDA/tool policy or
  independent evidence authority was modified.
- **Do not declare UX06 fully accepted until Release build, smoke, GUI
  click-through and Windows accessibility/performance QA pass.** Missing producer
  relation kinds cannot be closed inside the authorized WinUI scope.
