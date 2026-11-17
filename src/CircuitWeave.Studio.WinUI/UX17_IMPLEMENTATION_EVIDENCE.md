# UX17 — implementation evidence, bounded subset (2026-11-15)

Scope: **only** src/CircuitWeave.Studio.WinUI/** on master ec37538e9de4d4ad7b784d544adbebc14ca42471.
Normative source: [UX17-engineering-analytics.md](refactoring/UX17-engineering-analytics.md),
[architecture guards](refactoring/ARCHITECTURE_GUARDS.md),
[dependency gates](refactoring/DEPENDENCY_GATES.md),
[baseline problems](refactoring/BASELINE_PROBLEMS.md) and
[audit](refactoring/AUDIT_2026-11-15.md).

**Status: partial implementation / not certified.** No native Windows .NET SDK is available in the executing environment.
No build, GUI, Narrator, DPI, high contrast, performance benchmark or smoke has been run.
No screenshots have been taken. Report the tests below as **NotRun**, not PASS.

## What changed

- `Components/EngineeringAnalyticsProjection.cs`: session-reference-bound, bounded, read-only graph / numeric width / source inventory / VCD tick aggregates, strict artifact SHA origin lookup; no I/O.
- `Components/EngineeringAnalyticsPanel.cs`: source-aware data availability and KPI tiles; visual bars with raw-value button rows, keyboard-accessible artifact-detail actions, aggregate methods / limits / trust labels, NoData for missing input and independent physical analysis; stale fail-closed.
- `Components/WorkbenchNavigation.cs` and `Components/WorkbenchTabs.cs`: opt-in *Engineering Analytics* action; the **11 legacy `AvailablePanels`** remain unchanged to preserve `Workbench.Smoke` expectations.
- `Components/WorkbenchContent.cs`: one additional panel case; old Architecture, HWIR, Source Map, Waveforms, Verification, Diagnostics etc. preserved as fallbacks.
- `StudioWorkbench.cs`: build projection via cancellable `Task.Run` after successful `StudioWorkspaceLoader` capture; commit only with `WorkbenchLoadGate.IsCurrent`; report bound to exact session object. Failed analytics does not invalidate a previously accepted publication.
- `Analytics.Smoke/*`: portable net11 pure-projection negative checks, linked source (no modification of tests/ or external projects).

Data authority: `StudioWorkspaceLoader` validates read-only source bytes; `EngineeringAnalyticsProjection` only summarizes an admitted `StudioWorkspaceSession`. Graph observations are **StructuralOnly/Unqualified**; inspected file SHA is byte identity, not proof. Do not create cross-level links from graph names, source symbols or physical-looking fields. No `Process.Start`, report reads, EDA execution, Python, waveform simulation, RTL parsing or write to published content.

## UX-ID coverage

| ID | Status | Implemented UI / evidence | Test or blocker |
|---|---|---|---|
| UX-297 | implemented (code; Windows untested) | Snapshot data availability Source/HWIR/RTL/Wave/Evidence/Physical, source-map declared completeness | `Projection.Build`, missing-artifact tests; physical NotIntegrated |
| UX-298 | partial | Snapshot KPI nodes/edges/symbols/VCD transitions, inspected artifact action + hover ToolTip | No hover GUI test; target/corner not available |
| UX-299 | implemented (code) | Graph node-kind bar chart from `StudioGraphSnapshot.Nodes` | Smoke checks raw counts, SHA prerequisite |
| UX-300 | implemented (code) | Width histogram only for positive published numeric widths of signal-bearing node kinds | 0, negative, missing, NaN, Infinity rejected by smoke |
| UX-301 | blocked upstream | Explicit NoData severity chart, raw diagnostic line count labelled unstructured | `StudioWorkspaceSession.Diagnostics` is `IReadOnlyList<string>`, no typed severity |
| UX-302 | partial | Source assemblies table grouped symbols/declarations/dependency references, pages of 16 | Smoke checks 80-group limit; per-declaration provenance not available in aggregate table |
| UX-303 | implemented (code) | Six-field availability matrix, physical unintegrated state | No synthetic physical or evidence status |
| UX-304 | partial | Published VCD tick-transition histogram (not wall clock); first 20k events only | Smoke checks observed ticks/truncation; other time-bearing series absent |
| UX-305 | blocked upstream/UX15 | No fabricated trend of two snapshots | One active `StudioWorkspaceSession`; no independently admitted paired history |
| UX-306 | blocked upstream/UX15 | No made-up quantitative metric deltas | Missing comparable target / PDK / corner / constraints / units cohorts |
| UX-307 | blocked upstream | Explicit NoData timing-path distribution | `PhysicalReportProjection` has scalar metrics, no typed per-path slack array in session |
| UX-308 | blocked upstream | Explicit NoData PPA scatter | No comparable loaded run series, normalized units, physical context in session |
| UX-309 | partial | Select raw row → inspected artifact ID, relative path, SHA, manifest digest status, method | Aggregate → line-level exact source/physical object mappings missing |
| UX-310 | implemented (code) | All missing measurements say NoData/NotIntegrated rather than drawing zero | Smoke: absent physical/evidence and bad hash |
| UX-311 | implemented (code) | Linear vs log10(1+x) count-axis toggle, only for positive plotted counts; raw table unchanged | Negative axis eligibility policy; Windows interaction NotRun |
| UX-312 | implemented (code) | 8 fixed width bins, 12 VCD tick bins, 20k event cap, 80 source groups / 16-row viewport, explicit omitted counts | Bounded fixtures; tick-bucket methodology visible |
| UX-313 | partial | Every rendered chart repeats raw rows as focusable named buttons with provenance drill-down | Native semantic DataGrid/real Narrator/keyboard/high-contrast still NotRun |
| UX-314 | partial | WinUI-local smoke source contains negative SHA, stale instance, missing width, units, NaN/Infinity, corner/PDK/Liberty/clock-domain/target/constraints mismatch, duplicate report | Tests authored but execution NotRun (no .NET SDK); physical gate not integrated with a report cohort |

Every `implemented (code)` item remains **unverified on Windows**. This PR **does not close UX17**: full acceptance requires the blocked producer/read API prerequisites, compilation, and native GUI/accessibility evidence.

## Analytics semantics

- Graph distributions: counts of admitted `Kind` values, independent of evidence. Numeric widths are restricted to `InputPort`, `OutputPort`, `Register` and `Channel`. Width strings must be unsigned decimal integers in range 1…1,048,576; other node kinds are not interpreted as signals.
- Width bins are in **bits** and show numbers of nodes per bin. Missing/unsupported declared widths are counted separately; they are **not** plotted as zeros.
- VCD histogram uses published `StudioVcdTransition.Timestamp` ticks in the **single uniquely inspected VCD**. Limit: first 20,000 events. Bars count transitions, not elapsed seconds. Upstream `Truncated` and local omissions are visible.
- Source table uses imported `StudioSourceInventory.Symbols`, `Declarations.Count` and `TypeDependencies.Count` grouped by assembly; these counts are UI-derived and are not complete or independently verified source semantics.
- Diagnostic strings are never reclassified into severity levels by regex/keyword matching.
- `CanComparePhysical` is a conservative *unwired* input gate: requires finite numeric values, nonempty units, exact SHA-256 and identical metric/target/PDK/Liberty/clock-domain/corner/constraints/unit across **two different report digests**. Passing this gate never means Verified. It does **not** mint report observations or bypass `PhysicalReportProjection`.
- The local chart axis may be displayed as **log10(1+count)**; raw values in the adjacent accessible rows are not modified. Zero/missing values are never introduced for an absent series.
- A stale prior capture displays **Stale** and suppresses analytic plots. If an async projection from an older accepted session arrives during a newer load, reference identity prevents it from being presented for the new session.

## QA commands and actual status

| Check | Command / method | Actual |
|---|---|---|
| Portable analytics negative smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/Analytics.Smoke/CircuitWeave.Studio.WinUI.Analytics.Smoke.csproj -c Release` | NotRun: `dotnet` missing |
| WinUI Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | NotRun: Linux / no .NET 11 SDK or Windows desktop |
| Existing workbench regression | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | NotRun: no SDK; existing tests unchanged |
| Windows GUI click-through | Start a validated publication, open Engineering Analytics, select each row, reload project, cancel, toggle axes, navigate back to legacy panels | NotRun |
| Accessibility / keyboard | Tab/Shift+Tab/Enter, Narrator announcement of raw buttons and provenance, High Contrast, 100/150/200% DPI, narrow layout | NotRun |
| Performance | 10/100/884/10k nodes, source groups 80+, VCD 20k+, load/cancel/watch, p95 visual latency, memory and realized elements | NotRun |
| Missing/blocked/stale/invalid project | Load actual fixture with absent physical, bad hash, old snapshot and ambiguous VCD | NotRun; policy covered in code |

**Baseline CI:** no status checks or pull-request-triggered workflow runs found for `ec37538e9de4d4ad7b784d544adbebc14ca42471`; this is **not a CI PASS**.

## Regression / rollback and independent prerequisites

Risks: Reactors' preview native component fluents and layout require a real compiler and WinUI GUI validation; focus/virtualization and tablet/narrow-width behavior are not proven. The source table is deliberately limited to 16 displayed rows per page rather than placing unbounded rows into a nested ScrollView.

Rollback: revert this UX17 branch/PR, or remove the new analytics action, panel case, state and UI-only files. The previous 11 panels and workspace loader retain their original contracts. Published HWIR/RTL/VCD/evidence, tool pins, source-execution blocks and physical GUI handoff are not touched.

Outside WinUI scope: typed diagnostics severity, producer-approved history and paired published snapshots, individual timing-path measurements including units/corner, comparable PPA cohorts with exact target/PDK/SDC/Liberty context, and exact physical object relations. Do not modify other projects to satisfy this PR.
