# UX15 post-merge audit and completion fixes — 2026-11-15

> Follow-up to **merged PR #23** (`d5056c3f8b1679523d932edd6b7de938279dde62`). Audit base `master`: `ddbcb93bd3777a05c479cff96f1c7abbf34de625`. The original phase has **not** passed Windows acceptance and is **not complete**. This is an isolated WinUI-only follow-up PR; no other source project, workflow or upstream contract is changed.

## Normative and runtime inventory

Reviewed `refactoring/UX15-comparative-investigation.md` (all 19 UX-IDs and the extended traceability/evidence criteria), `README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`, and `UX15_IMPLEMENTATION_EVIDENCE.md`. Read current `StudioWorkbench`, `ComparisonPanel`, `ComparisonProjection`, `ComparisonTests`, and external **read-only** `StudioWorkspaceLoader`, `StudioWorkspaceSession`, `StudioGraphSnapshot`, `StudioProjectWatcher` and physical dashboard/public analytics contracts.

The main loader accepts a project only after bounded immutable capture and artifact SHA inspection, and rejects declared SHA mismatches. The UX15 headless harness now has a real loader wrong-SHA negative fixture in addition to synthetic projection tests. No actual Windows host/SDK/.NET CLI is available in this session.

The existing UX10 `PhysicalDashboardModel` requires independently bound `PhysicalReportView`; `StudioWorkspaceSession` does not carry a qualified physical run/corner/technology/units pair. `EngineeringAnalyticsProjection.CanComparePhysical` has a rigorous model for future separately admitted observations, but **no current admitted UX15 runtime path supplies that pair**. Therefore raw PPA metrics and cross-run delta remain `NoComparableData`, not synthetic findings.

## Confirmed defects in merged PR #23 and fixes

| Severity | Defect in merged UX15 | Fix / negative evidence |
|---|---|---|
| Critical | Matching source-map key could pair nodes even when graph source digests differ; `SameSourceScope` flag was not applied to pairing itself. | `CompatibleSourceIdentity` now gates **every** cross-snapshot node pairing (both digest values valid and equal, trusted graph schema, source-map schema and snapshotId bound to corresponding project). Otherwise two unrelated inventories, all `Unmapped`; new adversarial test uses **same key + different source SHA**. |
| High | Stale watcher notification did not invalidate revision, so old paired-navigation callbacks still selected nodes; async compare could attach after stale warning. | `ComparisonPair.WarnFor` increments revision once, `Select` forbids paired navigation while stale, `Attach` refuses stale primary; tests cover stale selection, late attach and repeat events. |
| High | Explicit clipboard summary omitted stale state and could be shared as if current. | Both side warnings included verbatim as `STALE / WARNING` in the explicit summary; no automatic writes. |
| High | Every Workbench main load marked the comparison primary stale, even when switching to a different unrelated manifest; a main load matching the comparison side did not explicitly mark that side. | Mark stale only for a captured side with the **same manifest path**; retain both sessions and don't silently replace. |
| High | Published artifact metadata changes (relative path/media type/size) were reported as `Unchanged` whenever byte digests matched; manually inconsistent declared/observed digest records could pair. | Require declared SHA-256 == inspected SHA-256 and length matches before pairing, and classify byte-identical metadata changes as `Changed`. Tests cover path change and unqualified digest. |
| Medium | Structural node `Changed` ignored published source coordinates, while change row omitted source/properties. | Include source-location equality and bounded property/source displays; test captures change in source line with same stable mapping. |
| Medium | Only a top-level Node/Edge/Artifact filter existed, not artifact **subtype**. | An explicit `StudioArtifactKind` ComboBox filters artifact rows by exact typed ID; other rows excluded when subtype is selected. |
| Medium | Only nodes/edges/artifacts appeared in the two-sided overview. | Dedicated module counts and module deltas, including correct swap behavior. |
| Medium | RTL/MLIR preview picked the first captured string silently; with multiple artifacts there was no independent per-side code selection. | Up to eight loader-captured code candidates per side, user-controlled ComboBox, selected identity stored in `ComparisonPair` and swapped with its session; unpaired previews are explicitly labeled. |
| Medium | Comparison watcher handled changes but ignored explicit `Faulted` diagnostic. | Fault/overflow becomes `STALE` warning for the matching captured side; no process or reload. |
| Medium | Wide controls did not adapt to narrow viewports. | Side-by-side cards/previews stack when the comparison content width breakpoint is below 1100; project selection controls split into finite rows. Actual DPI/layout unverified on Windows. |

## UX-ID coverage following these changes

| UX-ID | Status (code) | Evidence, remaining gap |
|---|---|---|
| UX-263 | Implemented; GUI NotRun | Explicit primary pin and independently validated comparison from separate loader/load gate; stale primary refused |
| UX-264 | Partial | Only two pinned comparison sessions; Reset drops references and cancels load; main Workbench can retain its own ordinary session, Windows RSS/teardown NotRun |
| UX-265 | Partial | Two independent provenance cards, project ID, graph/source digests, trust and artifacts; manifest SHA and physical target/corner are not exposed by session |
| UX-266 | Partial | Artifact pairing requires same typed manifest ID plus admitted digest/size and trusted scope; unsupported types remain separate |
| UX-267 | Implemented; GUI NotRun | Separate module/node/edge/artifact totals, status and provenance |
| UX-268 | Implemented; smoke NotRun | Count deltas labeled UI-derived, no behavioral conclusion |
| UX-269 | Partial | Added/Removed only under complete unique source map and matching source SHA; exact node changes and guarded artifact changes; no accepted inter-snapshot stable edge ID upstream |
| UX-270 | Implemented; smoke NotRun | Ambiguous (1:N), Unmapped, wrong-source-digest unrelated lists and no name matching |
| UX-271 | Partial | Two independently selectable bounded captured RTL/MLIR previews with typed SHA and explicit Unpaired; not hunk-level semantic equivalence |
| UX-272 | Implemented; GUI NotRun | Unified list, Node/Edge/Artifact, exact artifact kind and status filters, bounded 48-row pages; native recycling not proven |
| UX-273 | Blocked upstream | No independently admitted run + matching target/PDK/corner/constraints/units tuple from loaded sessions; `NoComparableData` |
| UX-274 | Partial | Reported raw counts vs UI-derived structural change; physical/behavioral inferred unavailable, no fabricated PPA metrics |
| UX-275 | Implemented; smoke NotRun | Paired selection only from unique accepted source-map identity with equal source SHA; stale blocks pair |
| UX-276 | Partial | Per-side node and code preview selection bound to revision/session and swapped; native focus/Narrator not measured |
| UX-277 | Implemented; watcher race NotRun | Manifest watcher and fault/overflow warn correct captured side; revision invalidation, no silent overwrite |
| UX-278 | Implemented; smoke NotRun | Swap, Reset; selectors/warnings/report follow their captured side; publications never overwritten |
| UX-279 | Implemented; GUI NotRun | NoProject, missing decoded RTL/MLIR, missing PPA/evidence, mismatched source, over-budget raw totals |
| UX-280 | Partial | User-initiated clipboard summary, scope/two-sided provenance/stale warnings; print/file export not implemented |
| UX-281 | Partial | Headless harness expanded with same-key/wrong-source SHA, wrong source-map binding, incomplete mapping, stale revision, 1:N, metadata change, actual loader wrong SHA and 884 synthetic nodes. NotRun on supported .NET host; real Windows watcher/DPI/884 loaded publication remain NotRun |

**Meaning of status:** `Implemented` indicates authored code only. No compile/runtime test is implicitly `PASS`.

## Verification performed versus pending

| Gate | Status | Environment / command |
|---|---|---|
| Merged PR #23 presence and current master SHA | PASS, GitHub API metadata | Confirmed PR closed+merged; base recorded above |
| Comparison source, normative docs and existing public APIs review | PASS, static audit | GitHub source read-only inspection |
| Scope of follow-up diff | To confirm on PR creation | Must be exclusively `src/CircuitWeave.Studio.WinUI/**` |
| Windows .NET 11 WinUI Release build | **NotRun** | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` |
| UX15 headless harness | **NotRun** | `dotnet run --project src/CircuitWeave.Studio.WinUI/ComparisonTests/ComparisonTests.csproj -c Release` |
| Existing Workbench smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` |
| Windows GUI click-through, picker, Narrator, keyboard focus, High Contrast, 100–200% DPI | **NotRun** | No Windows native host |
| Real watcher race, wrong-SHA fixture, 884-node publication, p95 CPU/memory/recycling | **NotRun** | Tests authored for wrong SHA / synthetic 884; execution and real fixtures pending |
| GitHub Actions CI | No execution evidence | No workflows/runs on inspected master, no out-of-scope workflow change |
| Screenshots | **NotRun** | No screenshots claimed |

## Remaining blockers and trust invariants

- UX15 still cannot invent cross-snapshot HWIR edge identity or source→RTL→physical relation, independently qualified evidence, PDK/corner/units, timing/area/power deltas or physical root causes. That requires producer/Contracts/physical binding work **outside UX15 WinUI scope**.
- Detailed change rows are **bounded paginated**, not a proven native virtualized `ListView`; Windows recycling and UX13 performance gate remain unmeasured.
- Exactly one ordinary Workbench session can coexist with the two pinned comparison references; native teardown/RSS needs measurement.
- Separate code artifact selector previews only already captured decoded strings, no new file I/O, parsers or external tools. Text preview is not byte-perfect, equivalence or independent verification.
- Watchers only observe manifest commit pointer; they mark the affected captured side stale and never auto-import it into comparison.
- Missing, Blocked, Unqualified, NotRun and Stale are shown explicitly and never promoted to Verified.

## Safe rollback / review gate

This follow-up changes only `src/CircuitWeave.Studio.WinUI/**`. Revert the follow-up PR to restore the merged UX15 behavior; if required, restore the existing legacy architecture / code views. The existing `WorkbenchLoadGate`, native tool approvals, pins, sandbox, preview budgets and immutable publication bytes are unchanged. No writes to captured HWIR/RTL/evidence, no `Process.Start`, no new security authority.

**Do not mark UX15 complete or merge automatically** before Windows Release build, headless and existing smoke, GUI accessibility/click-through and actual 884-node/negative watcher/integrity validation are recorded with results.
