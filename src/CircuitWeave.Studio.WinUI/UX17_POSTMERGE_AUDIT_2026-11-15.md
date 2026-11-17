# UX17 post-merge audit and bounded completion — 2026-11-15

> **Status: partial; native Windows acceptance NotRun.** This is a scoped correction of merged UX17 PR #14. Do not mark UX17 complete before native build, screen-reader/DPI/performance acceptance and upstream physical/typed findings prerequisites.
>
> Reviewed `master` merge SHA `ddbcb93bd3777a05c479cff96f1c7abbf34de625`; source requirements `refactoring/UX17-engineering-analytics.md`, `README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`, `TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md`. Read-only external contracts: `StudioWorkspaceSession`, `StudioGraphSnapshot`, `PhysicalReportProjection`; related WinUI UX15 `ComparisonPair` and `ComparisonProjection`.

## Confirmed regressions after PR #14 merge

1. **WinUI WinExe build obstruction:** SDK-style default recursive Compile included `Analytics.Smoke/Program.cs` (top-level statements) alongside `Program.Main`. The main csproj had exclusions for UX05/UX06/UX08/UX09/UX10/UX15 but not UX17. **Fix:** `<Compile Remove="Analytics.Smoke/**/*.cs" />` in WinUI csproj; smoke remains separately runnable.
2. **Broken UX17 empty fallback:** concurrent merge changed helper name to `MissingArtifact(title,detail)`; UX17 retained `Empty(title,detail)`, which has no matching helper. **Fix:** use `MissingArtifact`. Do not replace no-args Reactor `Empty()`.
3. **Malformed panel expression:** provenance `Card(VStack(...))` had a missing closing parenthesis; corrected nested Reactor expression. The remediation was checked with a local balanced-token lexical inspection, **not** a C# compiler.
4. **Misleading multiple-artifact attribution:** `Find` took the first inspected RTL/report irrespective of whether multiple existed. **Fix:** require unique matching inspected artifact; ambiguous categories display `Ambiguous / NoData` with no chosen digest.
5. **Incomplete origin gating:** width coverage loop still touched graph data when the default graph did not have an exact SHA-backed origin; numeric bars were suppressed but missing-width counter was not. **Fix:** gate width coverage on identified default HWIR.
6. **Stale drill-down key:** a retained row key could silently select a different artifact after reload. **Fix:** chart selections carry exact `StudioWorkspaceSession` reference; stale keys do not resolve.
7. **OpenSTA physical-unit hazard:** previous unwired `CanComparePhysical` accepted any nonblank unit and no tool/run identities. The external physical API's time unit is literally `tool-configured time unit` unless the actual unit is independently resolved. **Fix:** conservative typed metric/unit gate, finite/range checks, exact PDK/Liberty/corner/clock/constraint/target/tool hash/version and distinct run/report identities. Gate is **not** wired to session physical charts: no report is promoted to qualified evidence.
8. **Existing UX15 now provides two admitted sessions:** comparison support had been blocked in the original UX17 PR. **Fix:** reuse the existing UX15 `ComparisonPair` via WinUI only; show bounded UI-derived raw node/edge/manifest-artifact count deltas and exact graph source identities when either side is the current accepted workspace and neither side is stale; otherwise `NoData/NotComparable`.
9. **UX14 integration:** analytics navigation action ignored the RU/EN label and 40px keyboard target convention. **Fix:** localized navigation action and minimum height; deeper panel localization remains a separate acceptance gap.

No compiler, Integration, Contracts, ToolProviders, source publisher, .github or external tests modification. Existing legacy panels, security policy, snapshot admission and user-approved file rules are unchanged.

## All 18 normative IDs — post-fix status

`Implemented (code)` never means a passed Windows test.

| ID | Status | Fix/observation | Coverage / verification |
|---|---|---|---|
| UX-297 | Partial | Six-type availability, source-map declared completeness; no physical metrics or all declared completeness dimensions | Projection + rendered cards; GUI NotRun |
| UX-298 | Partial | Nodes/edges/source/VCD KPI, SHA-backed hover/click source. Physical target/corner absent | Tooltip + origin lookup; GUI NotRun |
| UX-299 | Implemented (code) | Graph node-kind bars from inspected default-HWIR only | Smoke raw counts, negative bad digest; NotRun |
| UX-300 | Implemented (code) | Positive numeric width bins for published input/output/register/channel nodes only | 0/negative/NaN/Infinity/missing/bad digest; NotRun |
| UX-301 | Blocked outside WinUI | `StudioWorkspaceSession.Diagnostics` strings are not typed severity findings; correct NoData | No severity guessing, GUI NotRun |
| UX-302 | Partial | Symbols, declarations, typed dependency references grouped by assembly with source digest; bounded 80 groups × 16/page | 84-group fixture; file→assembly semantic pivot absent |
| UX-303 | Implemented (code) | Source/HWIR/RTL/Wave/Evidence/Physical, `Ambiguous/NoData` instead of arbitrary first artifact | Duplicate RTL negative fixture; NotRun |
| UX-304 | Partial | Published VCD transition ticks only (12 bins, 20k cap); no wall-clock inference or physical event series | VCD tick/truncation fixture; NotRun |
| UX-305 | Partial (new) | Actual UX15 pair from two independently admitted sessions; node/edge/artifact-count Δ without inferred exact edge correspondence | `CompareStructural` fixtures and pair identity guard; NotRun |
| UX-306 | Partial (new) | Quantitative count deltas with primary/comparison source, raw totals and explicit target/corner NotPublished. **Not** PPA deltas | Paired structural tests; PDK/corner producer data unavailable |
| UX-307 | Blocked outside WinUI | No typed path-level timing slack and units array available from workspace; scalar WNS/TNS is not distribution | NoData only, no synthetic report rows |
| UX-308 | Blocked outside WinUI | No validated comparable PPA cohort (runs/units/corners/pins) available from workspace | NoData only; future gate strictly negative-tested |
| UX-309 | Partial | Selected chart datum → artifact ID/path/SHA and manifest digest status; UX15 delta → primary + comparison graph digests | Direct selection scoped to session; per-line physical linkage unavailable |
| UX-310 | Implemented (code) | `NoData` is not a zero bar; stale, ambiguous and missing refuse plotting | Empty, mismatched digest and ambiguous fixtures; NotRun |
| UX-311 | Implemented (code) | Linear or explicit `log10(1+count)` visual axis; positive recorded count values only; raw table unchanged | Code review; native interaction NotRun |
| UX-312 | Implemented (code) | Fixed 8 width bins / 12 VCD bins, 20k sampled transitions, 80 source groups, 16 source rows/page, omissions & method visible | Bounded test fixtures; perf benchmark NotRun |
| UX-313 | Partial | Focusable raw-value buttons alongside each plotted distribution and pair delta; tooltip and exact origin | Native Narrator/UIA/HighContrast/DPI NotRun; no native DataGrid semantics asserted |
| UX-314 | Partial | Added negative smoke source: bad/ambiguous SHA, stale snapshots, NaN/Infinity, missing or unresolved/invalid units, mismatch PDK/Liberty/corner/clock/constraints/target/native pin, run duplication, invalid range | Source reviewed; execution NotRun without .NET 11 SDK |

## Trust and data-provenance rules

- `Analytics.Source` is reference-identical to accepted `StudioWorkspaceSession`; `WorkbenchLoadGate` retains manual-over-watcher ownership and rejects stale loads. A source switch or warning suppresses stale chart/provenance.
- Graph and source aggregates are `UI-DERIVED / STRUCTURAL ONLY`, not `Verified`, `Accepted`, hardware equivalence or signoff. Manifest SHA is unavailable through current session API: the artifact-count Δ has explicit **no exact manifest SHA**.
- Pair is reused from UX15's independent `StudioWorkspaceLoader`; either side must reference the current workspace. `ComparisonPair` warning, reset, swap or main workspace reload fails closed to `NotComparable`.
- PhysicalReportProjection is an independent *read-only* API with scalar metrics and tool-configured time unit. This PR **does not** parse reports, claim resolved time units, mint physical origins, qualify evidence, launch EDA or bypass any native-tool policy.
- Bounded previews do not imply complete coverage; truncated VCD and hidden source groups have explicit counts. No conversion between PDKs, units, corners, clock domains, targets or constraints.

## Actual verification

Environment for this audit: **Linux x86_64, no `dotnet`, `csc`, `msbuild` or Windows desktop**. No Windows GUI, native tool or authentic large snapshots used. GitHub checks for PR #14 merge SHA were empty (not PASS).

| Validation | Result | Reproduction on suitable Windows/.NET 11 host |
|---|---|---|
| Source inspection: exact PR #14 merge, current public signatures | PASS (read-only GitHub) | Compare merge SHA to base; inspect changed paths |
| All changed files under `src/CircuitWeave.Studio.WinUI/**` | PASS (GitHub compare) | `git diff --name-only <base>...<head>` |
| C# bracket lexical sanity in core edited files | PASS static only | Not a compiler |
| WinUI Release build | **NotRun** | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` |
| UX17 new negative regression smoke | **NotRun** | `dotnet run --project src/CircuitWeave.Studio.WinUI/Analytics.Smoke/CircuitWeave.Studio.WinUI.Analytics.Smoke.csproj -c Release` |
| Existing Workbench smoke + UX15 comparison smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release`; `dotnet run --project src/CircuitWeave.Studio.WinUI/ComparisonTests/ComparisonTests.csproj -c Release` (confirm actual csproj name before running) |
| Native click through / keyboard / Narrator / High Contrast / DPI 100/150/200% | **NotRun** | Open real publisher capture, select chart datum, open UX15 pair, swap/reset, refresh, cancel, test every tab |
| 10/100/884/10k nodes; 20k+ VCD; 80+ source groups; p95/RSS/recycling | **NotRun** | Measure on Windows host, do not mistake source caps for measured performance |
| Snapshots with wrong SHA, incomplete/missing reports, blocked/stale, watcher/manual overlap | **NotRun** native | Exercise actual loader fail-closed paths |

No screenshots available, so none attached. No claim that this PR is fully compiled or complete.

## Rollback and prerequisites

Rollback: revert only the UX17 post-merge audit PR. The 13 current `WorkbenchNavigation.AvailablePanels` entries, previous UX15 comparison, UX14 localization, and UX00 design changes remain; code changes add opt-in integration and fix UX17 file glob/projection/labels. The PR changes no immutable publication or stored consent. No automatic write, native GUI handoff or executable launch is introduced.

Remaining outside-scope upstream: typed severity findings, report path slacks with units, and comparable PPA run tuple including PDK/corner/SDC/Liberty/tool profile; also exact object/physical provenance. After upstream arrives, add a separate approved input adapter—never infer from text alone.
