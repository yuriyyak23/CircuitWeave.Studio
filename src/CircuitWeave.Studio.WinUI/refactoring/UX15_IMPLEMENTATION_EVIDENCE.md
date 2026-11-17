# UX15 implementation evidence — 2026-11-15

**Phase:** UX15 independently validated publication comparison. This is an implementation PR with **incomplete Windows acceptance**, not a completed verification of the phase.

## Baseline / scope

- Base `master`: `ec37538e9de4d4ad7b784d544adbebc14ca42471`.
- Normative spec: `refactoring/UX15-comparative-investigation.md`, including the Traceability/Evidence/Intelligence addendum.
- Read-only guard sources: `refactoring/{README,ARCHITECTURE_GUARDS,DEPENDENCY_GATES,BASELINE_PROBLEMS,AUDIT_2026-11-15}.md`.
- Existing Workbench: one `StudioWorkspaceSession`, `WorkbenchLoadGate`, `WorkbenchNavigation.ReconcileSnapshot`, existing tab routing.
- Externally consumed APIs, **not modified**: `StudioWorkspaceLoader.OpenAsync`, `StudioWorkspaceSession`, `StudioGraphSnapshot`, `StudioImportedSourceMap`, `StudioArtifactInspection`, `StudioProjectWatcher`.
- Available fixtures: `samples/HybridCPU/studio.project.json`, `scalar_addw.structural.hwir.json` and example VCD; they are **not** two qualified comparison publications. No GitHub Actions workflow runs were found for the base SHA, and the local environment is Linux without `dotnet`.
- Only `src/CircuitWeave.Studio.WinUI/**` is writable.

## Architectural change

- A new **Compare** screen is reachable from the legacy toolbar/File/View menus. It does not replace the eleven existing views.
- Explicitly pin the already loader-admitted primary. Select a second `studio.project.json`, then explicitly validate it with a separate `WorkbenchLoadGate`. Never replace either captured side because a normal Workbench session reloads.
- `ComparisonPair` retains a maximum of **two** comparison sessions. Its revision rejects old selection callbacks and async attach after swap/reset/re-pin. Watchers mark captured sides stale; they never reload the pair. Reset drops both references.
- `ComparisonProjection.Build` runs **after** loader admission, on a cancellable worker. It has a 12,000-item-per-side detail budget and never parses/evaluates/executes HDL.
- Node pairings use exact source-map identity including SHA-256, repository/commit, relative path, symbol, role, assembly and optional HWIR ID. 1:N and invalid/missing IDs are `Ambiguous` or `Unmapped`. Name-only pairing is forbidden.
- Unmapped edges remain separate inventories: the existing Graph contract does not establish an inter-snapshot stable edge mapping. Artifact byte changes only match same typed manifest ID and independently inspected declared SHA under shared source/project scope.
- Codes are bounded decoded-text previews. No claimed byte-exact or semantic code diff. Unified change list shows at most 48 rows per page (bounded paging, **not yet native recycling virtualization**).
- PPA displays `NoComparableData`: current session contracts do not expose the independently validated target/PDK/corner/constraints/units/run tuple. Counts and structural changes are explicitly `UI-derived`, not hardware proof.
- Export is a **user-initiated clipboard copy** of a read-only summary. No automatic export, writes to a publication, tool execution or additional grants.

## UX-ID matrix

| ID | Status | Specific evidence / test |
|---|---|---|
| UX-263 | implemented (code; GUI NotRun) | Explicit Pin primary, Browse/Validate comparison via two loader admissions; `ComparisonPanel` and `LoadComparisonAsync`. |
| UX-264 | partial | `ComparisonPair` holds at most two captured comparison sessions; reset/repin releases references and stale load gate cancelled. Ordinary Workbench can separately retain an active session, so memory budget requires Windows measurement. |
| UX-265 | partial | Dual cards with graph/project/source digests and trust. **Manifest SHA**, typed target/corner and full provenance are absent from session API; explicitly unavailable. |
| UX-266 | partial | Typed artifact kind + digest gate; incompatible types are `Unmapped`. No universal typed report comparison; fallback is raw inventory. |
| UX-267 | implemented (code; GUI NotRun) | Dual provenance and independent nodes/edges/artifact totals and statuses. |
| UX-268 | implemented (code; GUI NotRun) | Separate raw totals, labeled `UI-derived` count differences, with no semantic claim. |
| UX-269 | partial | Exact source-map identity node `Changed/Unchanged`, guarded manifest artifact byte changes; `Added/Removed` only with declared complete shared scope. No cross-snapshot stable edge IDs available. Tests `same-name`, `exact mapping`. |
| UX-270 | implemented (code; tests NotRun) | Dedicated `Ambiguous` and `Unmapped` outcomes, no function-removal conclusion. Test 1:N / missing / malformed digest. |
| UX-271 | partial | Independent side-by-side bounded RTL/MLIR previews and `Unavailable`; no paired hunk-level differ or semantics. |
| UX-272 | implemented (code; GUI NotRun) | Unified entry list; kind/status filters and bounded 48-row pages. Native virtualized scrolling remains a UX13/Windows QA concern. |
| UX-273 | blocked (upstream data) | `NoComparableData` in UI. No fully scoped PPA target/PDK/corner/units/run tuple is exposed by `StudioWorkspaceSession`. |
| UX-274 | partial | UI-derived structural deltas explicitly distinguished from reported counts; inferred behavioral/physical deltas suppressed. |
| UX-275 | implemented (code; tests NotRun) | `Select exact pair` only when source-map identity is unique, no display-name guess. |
| UX-276 | partial | Separate revision-bound selections per captured side; native keyboard focus retention not verified on Windows. |
| UX-277 | implemented (code; race tests NotRun) | Two observer lifetimes; stale warning per matching session reference; no silent captured-side replacement. |
| UX-278 | implemented (code; tests NotRun) | Swap moves sessions, warning and selections; Reset clears pair without file writes. |
| UX-279 | implemented (code; GUI NotRun) | `NoProject`, no code/artifacts, no evidence, Unsupported/Unavailable, over-budget fallbacks. |
| UX-280 | partial | Explicit clipboard summary with both provenance cards/scope; printing/new file save not implemented in UX15. |
| UX-281 | partial | Headless negative tests authored (884 nodes, 1:N, stale revision, invalid identity digest, NoProject, over-budget); **not executed** here. Loader wrong artifact SHA and actual watcher race/Windows GUI require host fixtures. |

## Verification matrix

| Gate | Result | Command / environment |
|---|---|---|
| Base SHA / docs / public API inspection | PASS (read-only inventory) | GitHub branch/contents and API reads; base commit above |
| `dotnet build` Release WinUI | **NotRun** | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64`; available Linux container has no dotnet or Windows SDK |
| WinUI-local projection tests | **NotRun** | `dotnet run --project src/CircuitWeave.Studio.WinUI/ComparisonTests/ComparisonTests.csproj -c Release`; no dotnet |
| Existing Workbench smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release`; no dotnet; project outside edit scope |
| Actual GUI, picker, click-through, focus, Narrator, High Contrast, DPI 100–200% | **NotRun** | Requires supported Windows .NET 11 host and test operators |
| Wrong manifest SHA / loader artifact SHA | **NotRun** | Confirm loader has fail-closed SHA rejection; no runtime corrupted fixture exercised |
| Watcher race / cancellation / real 884-node publication | **NotRun** | Logic and synthetic 884-node test authored; no Windows runtime |
| p95 latency, recycling, RSS | **NotRun** | Requires Windows GUI/perf runner; no measured claims |
| Tool launch/approval negative regression | **NotRun** | UX15 adds no ToolProvider or Process.Start; no GUI execution measured |

## Known risks / outstanding acceptance

1. Reactor `0.1.0-preview.18` and WindowsAppSDK `2.6.6-experimental` compilation and actual layout have not been verified in a Windows runner.
2. Main Workbench continues to hold its ordinary active session; two pinned comparison references could temporarily coexist with it. Native memory/teardown evidence is missing.
3. Native ListView recycling, keyboard focus, responsive comparison cards, Narrator and DPI are unverified. Bounded pagination ensures no >48 change-row controls are created per page.
4. There is no independent stable edge ID contract, and no complete PDK/corner/units/constraint provenance in the loaded session. Neither is approximated.
5. Source-map completeness is producer-reported; this implementation only uses exact source-map keys and does not qualify source maps as independent hardware verification.
6. The loader already rejects a mismatch against a declared artifact SHA-256. UX15 trusts its successful result rather than reopening files. No claims of atomic on-disk pinning beyond loader contracts.
7. Structural count differences cannot explain netlist optimization or behavioral equivalence; no root-cause finding without independent evidence.

## Rollback

Revert this PR (all changes constrained to `src/CircuitWeave.Studio.WinUI/**`). The old Workbench content/tab/navigation paths remain untouched, except for a new Compare affordance, and the immutable publications/Contracts/Integration/ToolProviders/EDA sandbox are unchanged. Cancelling or resetting UX15 discards only UI-side references and never mutates published HDL, HWIR, RTL, source-map or evidence. **Do not merge until Windows Release build, smoke, GUI, keyboard/accessibility, and negative loader tests pass.**
