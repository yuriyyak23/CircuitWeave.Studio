# UX06 implementation evidence — scoped draft (2026-11-15)

This document is **implementation evidence**, not a declaration that the entire UX06 phase is complete.

## Baseline and scope

- Repository: `yuriyyak23/CircuitWeave.Studio`, base `master` SHA `81619ce1a7bd0d8293a8340d598f897502ab32c4` (updated after the UX00 merge during baseline inventory). The earlier inspected SHA was `ec37538e9de4d4ad7b784d544adbebc14ca42471`; no UX06 files changed in the intervening UX00 merge.
- Read: `refactoring/UX06-traceability.md`, `README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`, `TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md`.
- Entry points: `Components/WorkbenchContent.cs` (old Source Map cards), `WorkbenchSidePanels.cs` (Inspector/CapturedNodeSource), `WorkbenchNavigation.cs` (revision ownership), `StudioWorkbench.cs` (load gate).
- Public APIs read-only: `StudioWorkspaceSession`, `StudioImportedSourceMap`, `StudioGraphSnapshot`, `ExactExternalSelectionMapper`, `CrossProbeKinds`, `CapturedNodeSource.Excerpt`.
- Constraints observed: only files under `src/CircuitWeave.Studio.WinUI/**` changed. No compiler, provider, parser, security-policy or other Studio project changes. No external processes or live path opening.

## Architecture diff / user flow

1. New `TraceabilityProjection.Build`: bounded, cancellable, fail-closed UI-only precomputation from the accepted `StudioWorkspaceSession`, run with `Task.Run` in the existing load event **before** committing new UI state. Integrity requires one inspected SourceMap artifact with matching declared lowercase SHA-256, source identity digest, exact project identity, unique graph node ID and no contradictory graph/source origin. Structural relationship **does not mean hardware verification**.
2. New independent Reactor components: `TraceabilityExplorer` (filters/grouping/revision selection/diff), `TraceabilityCoveragePanel` (counts and unknown denominator), `TraceabilityRelationTable` (32-row pages), `TraceabilityDetailPanel` (provenance, Show Origin, Related Nodes, copy, breadcrumb status).
3. New navigation panel `Traceability` is available from the existing WorkbenchNavigationBar and View menu. The original **Source Map** view is unchanged and remains the rollback/fallback.
4. The accepted current snapshot revision and inspected source-map SHA participate in UI selection identity. Source-map SHA is also part of `ReconcileSnapshot` identity so a changed mapping prevents retention of the previous selected node by identity. Old event callbacks remain rejected by `SelectNode`.
5. An exact published source-map row permits selection of that *graph node ID*, never name-based matching. Multiple graph IDs may share the same verified source identity (1:N). Duplicated/contradictory location identity becomes Ambiguous; absence is Unmapped. RTL signal text is a **candidate hint**, not an exact RTL/net relation. Physical cells and external relation provenance are **NotAvailable**.
6. Show Origin uses `CapturedNodeSource.Excerpt` only from already captured snapshot bytes; a verified source checkout/live file opener is not available on this UI route. Related Nodes are same-source-mapping rows, at most 32 displayed. Diff retains a UI capture of a prior mapping set in component state, compares full published identities and provenance pins; no formal or semantic equivalence claim.
7. No registered producer relation manifest is present in `StudioWorkspaceSession`. Although `ExactExternalSelectionMapper` supports single-hop `source-to-net`, `net-to-signal` and `witness-to-signal`, this PR **does not fabricate its admission inputs**, and does not infer HWIR→physical routes.

## Coverage matrix against current UX06 checklist

| ID | Status | Implementation or precise blocker | Test/evidence |
|---|---|---|---|
| UX-087 | implemented (UI) | Source, HWIR, RTL, Physical cells with explicit NotAvailable for unavailable stages | `TraceabilityRelationTable`; Windows QA NotRun |
| UX-088 | partial | Exact **published structural** source→graph edges only; no admitted external source→net evidence in session | Smoke exact-ID/digest fixture (defined, NotRun) |
| UX-089 | implemented (UI) | ExactPublished / Ambiguous / Unmapped / NotAvailable, text visible | Smoke conflicting location digests (defined, NotRun) |
| UX-090 | implemented (UI) | Missing correspondence is Unmapped; RTL/physical never drawn as linked | Smoke missing graph node/source map (defined, NotRun) |
| UX-091 | partial | Show Origin displays captured in-memory excerpt only if unique and supported; no live file open | `CapturedNodeSource.Excerpt`; Windows click-through NotRun |
| UX-092 | implemented (UI) | Bounded same-source published graph-node set (1:N), no transitive or name join | Smoke one-to-many (defined, NotRun) |
| UX-093 | partial | Assembly, HWIR module, source file, and *display-only* symbol-prefix group; upstream explicit namespace field absent | Selector code; Windows QA NotRun |
| UX-094 | partial | Exact published row counts and observed assemblies; exact denominator/excluded partitions unavailable → Coverage Unknown | `TraceabilityCoveragePanel` |
| UX-095 | partial | Published path/line/column shown; verified captured excerpt can be inspected; no new trusted source-code tab | In-memory captured excerpt API; manual NotRun |
| UX-096 | partial | Project/graph identity, source commit, source identity SHA, inspected source-map SHA, role/module scope copyable; external relation provenance SHA not published | Detail copy action; manual NotRun |
| UX-097 | implemented (UI) | Unmapped only filter | `TraceabilityExplorer`; manual NotRun |
| UX-098 | implemented (UI) | Ambiguous only filter | `TraceabilityExplorer`; smoke fixture defined |
| UX-099 | blocked (upstream data) | ExactExternalSelectionMapper API read; no admitted external anchors/relation manifest in accepted session; no unsafe initialization from labels | External API and audit source inspection |
| UX-100 | partial | Breadcrumb text; Show Origin and related/graph selection actions; disabled RTL/external stages | UI code; Windows keyboard QA NotRun |
| UX-101 | partial | UI-only diff of saved vs current immutable mapping projections, added/removed exact identity sets; no cross-run proof | `TraceabilityProjection.Compare` synthetic smoke defined |

Additional UX06 acceptance: physical/RC/IR/placement relationships explicitly NotAvailable, no invented cells; source-map completeness string shown but denominator Unknown; candidate RTL hints never qualify verification; all snapshots maintain structural-only/NotRun semantics. Native UI virtualization and responsive DPI behavior **not demonstrated**; page size 32 is a bounded fallback, not a claimed virtualized native ListView.

## Regression testing, actual environment/results

Current execution environment: Linux x86_64, **dotnet unavailable** (`dotnet --info` reports `command not found`), **no Windows GUI/UI Automation/Narrator/WinUI runtime**, **no EDA tool invocation**. Repository CI run list for the inspected master returned no usable executed checks. None of the below commands was successfully executed; code/fixtures have been added but **not compiled in this session**.

| Check | Command / expected scope | Observed |
|---|---|---|
| .NET SDK | `dotnet --info` | FAIL / SDK absent; no build possible |
| Release WinUI | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | NotRun |
| UX06 synthetic smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/UX06.Smoke/UX06.Smoke.csproj -c Release` | NotRun |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | NotRun; no changes to tests/ |
| Windows GUI/click-through | Load pinned map; filter, inspect origin, related, diff; reload while selection active | NotRun |
| Accessibility/DPI | Keyboard focus/UIA/Narrator, light/dark/High Contrast, 100%, 150%, 200% | NotRun |
| Large snapshots | 10 / 100 / 884 / 10000 graph nodes; measured scroll, RSS, p95 render | NotRun |
| Security/EDA | No external process launches, source execution, source path opening, or tool policy changes in code diff | Static code audit only; native acceptance NotRun |

`UX06.Smoke` uses **synthetic contract fixtures**, not verification evidence. Assertions cover exact published graph ID, same display name with absent mapping, 1:N, same source location/foreign digest ambiguity, foreign project, mismatched map SHA, absent SHA, missing map/graph node, contradictory graph origin, traversal source path, UI diff and old-revision selection refusal. Any reported test result must come from an actual host execution.

## Risks / blockers / rollback

- Upstream producer needs a separately admitted typed external relation manifest (snapshot/artifact SHA, scope, provenance and exact endpoints), not currently delivered by `StudioWorkspaceSession`. Physical/timing/RC/IR require independently published relation kinds; this PR does not add them.
- Native ListView recycling, source-code tab navigation, comparable provenance-rich cross-run mapping sets, and screen-reader/DPI/performance QA remain incomplete. No Windows screenshot exists from this session.
- Rollback: leave old Source Map tab in place, remove `Traceability` from `WorkbenchNavigation.AvailablePanels` and its new `WorkbenchContent` case, then revert the small `StudioWorkbench` projection wiring. Remove the WinUI-local UX06 files only if desired. Published artifacts/Contracts/ToolProviders untouched.
- Do not merge on a claim of complete UX06 acceptance until a Windows host proves Release build, smoke, click-through, accessibility and large real snapshots. No formal/equivalence claims arise from source identity or diff.
