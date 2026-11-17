# S08-II — Physical Design / STA / PPA report workbench

**Scope:** CircuitWeave.Studio only, based on observed `master` `ee0f999c6f9a449fb2e30d9985c6a9fd9a938757` on 2026-11-17. **No Core modifications.**
**Evidence status at authoring:** source changes and TEST-ONLY synthetic fixtures; Windows build, executable smoke, GUI/UIA, p95, native process monitoring and genuine HybridCPU physical publication are **NotRun**. This is an integration slice, **not** accepted physical signoff or completed S08.

## Source-of-truth audit (A — contracts/provenance, performed sequentially)

No independent subagent/delegation service was available in this execution. The five requested independent reviews were performed sequentially; no assertion of five executed agents is made.

| Exact source | Inspected contract / hard limitation |
|---|---|
| `src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs` | Only admitted opening path for `studio.project.json`; bounded, pinned publication copy; rejects changed manifest, SHA/size mismatch, path collision and unsuitable HWIR |
| `src/CircuitWeave.Studio.Integration/StudioWorkspaceSession.cs` | `ProjectPath`, `Project` (`ProjectId`, artifact references), `Graph`, `Artifacts` (`StudioArtifactInspection.Artifact/AbsolutePath/ActualSha256/HasDeclaredDigest/ActualSize`), source maps, RTL preview, diagnostics, build/evidence sidecars; **no admitted physical report, run ID, mode, PVT corner, SDC/Liberty/LEF input set, STA unit config or signoff scope** |
| `src/CircuitWeave.Studio.UIv2/Physical/PhysicalWorkspaceProjection.cs` | Existing 4096-item bounded candidate inventory, 32-item first-page preview, Yosys netlist inventory and five prerequisites; extended with searchable 32-item pages, manifest metadata and reference+revision-bound candidate selection |
| `src/CircuitWeave.Studio.UIv2/Physical/PhysicalReportState.cs` | Legacy flags `HasValidatedUnits/Corner` explicitly never permit `CanDisplayPpa`; not an admission path |
| `src/CircuitWeave.Studio.Presentation/External/Physical/PhysicalReportProjection.cs` | Existing EXT13 pure `Read(bytes, PhysicalReportIdentity, PhysicalCurrentTarget)`; 256 KiB/4096-line ASCII budget, checked SHA, size, report UTC, tool version/hash, target, snapshot, constraints and Liberty/technology/device; only OpenSTA WNS/TNS, OpenROAD one area/utilization line and nextpnr bounded text |
| `src/CircuitWeave.Studio.WinUI/Components/PhysicalDashboardModel.cs` | UX10 bounded, immutable lookup of separately supplied `PhysicalReportView` by unique manifest report digest/size and revision. No independent corner or time unit and no report host is wired |
| `src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsProjection.cs` | Structural count and histogram projections are **not** physical area/power/STA observations |
| `src/CircuitWeave.Studio.WinUI/Components/PhysicalDashboard.cs` | Legacy read-only candidate/metrics UX; external physical GUI denied without secure broker |
| `src/CircuitWeave.Studio.UIv2/Pages/WorkspaceRouter.cs` | Passes existing session/epoch to the same native WinUI3 + Reactor workbench; physical page now keyed to accepted revision |
| `src/CircuitWeave.Studio.UIv2/docs/strategy/08-PHYSICAL-CONTRACT-PROPOSAL.md` | Proposed `cwstudio.physical-report/v1` **is not published/accepted** |
| `yuriyyak23/CircuitWeave` `src/CircuitWeave.Orchestration/External/README.md`, `External/TargetFlows`, `docs/implementation/EXT12_Targets.md` | Physical target planning and bounded candidate infrastructure, not a producer-owned approved UIv2 STA/PPA publication. Core unchanged |

Do not confuse `StudioArtifactKind.VerificationReport` (generic manifest kind), `StudioArtifactKind.YosysNetlist` (structural), EXT13 byte-integrity-checked tool *observations*, and separately qualified signoff. **No input has signoff authority here.**

## Reuse disposition (B — legacy)

| Source | Decision | Reason |
|---|---|---|
| EXT13 `PhysicalReportProjection` / `PhysicalReportView` | **Reuse unchanged** via Presentation project reference | Real narrow, bounded validating parser and immutable view; no file IO/process |
| UX10 `PhysicalDashboardModel` | **Adapt checks into pure UIv2 projection** | Exact manifest digest/length, duplicate report rejection and session revision useful; legacy component tightly coupled to old WinUI |
| UX10 `PhysicalDashboard` | **Adapt layout only** | Read-only rows/inspector; avoid historical card wall, no physical GUI |
| `EngineeringAnalyticsProjection` | **Reject as physical facts** | Graph counts and source/wave aggregates have no physical methodology/units |
| Old WinUI shell, executor, tool registry and physical GUI handoff | **Reject** | No new shell, process launch or EDA acceptance authority |

## Actual changes (C — native UX + pure reports)

- `PhysicalObservationProjection.cs` defines `PhysicalPinnedRun`, `PhysicalBoundReport`, `PhysicalObservedRun`, `PhysicalObservedMetric`, `PhysicalObservationData`, and `PhysicalRunComparison`. It accepts only an **already EXT13-projected** `PhysicalReportView`, with an independently selected host context. The context must reference the exact accepted in-memory session and revision; a uniquely inspected manifest report and uniquely inspected Yosys netlist must match report/netlist digest+size. Target, snapshot, SDC, Liberty/LEF or FPGA device, ASIC/FPGA mode, corner, tool, run and optional tool-configured time unit are checked. Unknown units and non-finite/unrecognized metrics are refused.
- The model never reads a file, executes an EDA binary, runs a parser in Render, adds physical metrics from Yosys cell count, infers a clock, or claims Verified. EXT13 `OpenSTA` exposes only aggregate WNS and TNS, not critical path IDs. EXT13 `OpenROAD` exposes only design area in `um^2` and utilization in `%`, **not placed coordinates**. `nextpnr` retains text with **zero generic metrics**.
- The context carries a host-pinned OpenSTA time-unit configuration SHA, but the **current UIv2 loader does not publish this trusted context**. `PhysicalPageProps.BoundReports` is an opt-in seam for a separately reviewed accepted producer/host, *not* auto-discovered from manifest; current runtime supplies null. Consequently the genuine current publication continues to show zero admitted physical metric rows.
- `PhysicalWorkspacePage.cs` renders a single compact native subview selector (Overview, Timing, Area, Power, Placement, Routing, DRC/LVS, Reports), a dense prerequisite table, filterable candidate inventory and read-only provenance inspector. Numeric Timing/Area rows display only when a separately pinned, verified-at-the-byte-boundary EXT13 view is supplied. Reports support explicit left/right selection for a strict observed run comparison; other subviews state the missing exact producer dependency without fake gauges, heatmaps or `0 W`.
- `PhysicalWorkspaceProjection.SearchCandidates` searches the first 4096 **already inspected** entries, pages by 32 and reports incomplete scan. Duplicate report IDs/digests stay blocked even after filtering. `PhysicalCandidateSelection` binds exact session instance/revision/key; the physical page key resets on revision. There is no untrusted file path opener or report parser in the UI.
- The existing project explorer, inspector shell, output, menu and TabView stay intact; only `WorkspaceRouter` passes the already available revision into S08 and keys the stage component.

### Before → after (conceptual native layout, NOT a screenshot)

Before: two equal-priority toolbar rows, physical prerequisites in separate long cards, first 32 candidate cards, identical broad no-data screens and no selectable report inspector.

After: compact view picker + four-axis state → central scrollable prerequisite/metric/inventory table (~70% of work area) beside narrow provenance inspector (~30%); searchable 32-row pages; candidate selection never amounts to metric admission; exact report selection exposes pinned inputs and bounded source text. Native 1366×768 and DPI acceptance **NotRun**.

### Comparison semantics

Only two different, independently pinned report **and** run IDs may be compared. Same format/tool/version, target, ASIC/FPGA mode, corner, mode, snapshot/netlist, constraints, library/technology/device, time unit and unit-configuration digest are required. Each metric must exist on both sides with the same name and unit. No normalization or cross-corner chart; `delta = right - left` and finite-number guard only. The delta is **unqualified descriptive arithmetic**, not timing-closure proof.

## Negative QA (D — TEST-ONLY fixtures; execution pending)

`tests/CircuitWeave.Studio.UIv2.Smoke/PhysicalWorkspaceSmoke.cs` and `CircuitWeave.Studio.UIv2.Smoke.csproj` add coverage for:

- Missing project, missing netlist/SDC/library, generic verification report and Yosys-only manifest, wrong SHA and length, wrong artifact kind, duplicate IDs/digests, stale capture and oversized/incomplete inventory.
- Candidate search/filter/pagination, rejected overlong query, candidate selection reference/revision/stale boundaries.
- Real EXT13 parser invoked with **synthetic pinned bytes**: WNS = **-0.125**, TNS = **-2.500** with explicit test-only time-unit context; refuses `NaN`, wrong SDC, missing Liberty, wrong technology, target, implementation, netlist, snapshot, missing/unknown time unit and unit pin.
- OpenROAD area/utilization test-only numbers under exact format and technology pin; nextpnr bounded text without invented resources; duplicate/ambiguous OpenROAD area line refused.
- Different report/run IDs compare only on same scope; cross-corner, cross-unit and cross-netlist comparisons rejected; duplicate host bindings, stale epoch, reload, wrong size, over-budget and cancellation fail closed.

These cases are **test code**, not a passing test run, silicon observation or source of genuine F08 accepted physical publication. No native EDA process is invoked by source code. A Windows process monitor is required before claiming the zero-process acceptance test passed.

## Upstream producer-owned dependency (not implemented here)

A separate approved Core publisher + Studio Contracts/Integration review must establish a versioned and strictly validated `cwstudio.physical-report/v1` (name provisional). Minimum DTO/validator obligations:

```text
PhysicalReportEnvelope {
  schemaVersion, reportId, reportKind, stepKind, producerId/version
  projectId, acceptedSnapshotId/digest, revision, top/module
  rtlArtifactId/sha256/bytes, netlistArtifactId/sha256/bytes
  implementation(ASIC|FPGA), targetId, PDK/deviceSha256, mode, PVT{process,voltage,temperature,units,cornerId}
  constraints{SDC/clock/IO artifact IDs + sha256 + coverage}
  libraries{Liberty/LEF/technology/IP artifact IDs + sha256 + corner}
  unitContext{timeUnit, physicalUnit, voltageUnit, toolConfigSha256, conversionPolicy}
  run{runId, toolId/version/executableSha256, fixedArgv, start/endUTC, status, reason}
  report{artifactId/sha256/bytes, format, complete, step, observedMetrics[{id,definition,dimension,value|null,unit,method,coverage,scope}]}
  timingPaths[{stableId,clockDomain,startpointId,endpointId,delay,arrival,required,slack,units,coverage}]
  physical{optional geometry/coordinate reference, parasitic/SPEF scope, DRC/LVS violations, waivers and their own evidence}
  independentEvidence{optional authority, exact claim/scope, verifier identity and coverage}
}
```

Required negatives: duplicate IDs; malformed schema/unknown units; inconsistent size/digest; wrong clock/SDC/Liberty/PDK/SPEF; incompatible target/PVT/mode; stale RTL/netlist/snapshot; partial power activity/coverage; incomplete timing path/DRC/LVS; tool exit 0 or receipt `PASS` without independent evidence; cancellation, path traversal and cross-snapshot links. **No new parser/schema has been added to Studio.Contracts in this PR.** Only the approved host can produce `PhysicalPinnedRun` with independently checked pins; do not construct it from the report's own claims.

## Per-task completion ledger

| User task | Status | Actual deliverable / block |
|---|---|---|
| 1. Contract owner audit | **Completed (source audit)** | EXT13, session/loader, legacy, producer plans compared; proposal not promoted |
| 2. Admitted report selection | **Partial / Blocked runtime** | Pure strict host-pinned EXT13 consumer implemented; no approved host/current-session corner+unit source exists |
| 3. Dashboard layout | **Partial** | Native dense prerequisites, inventory, inspector, conditional rows; Windows usability unverified |
| 4. Timing inspector | **Partial** | Exact WNS/TNS and sign from bound EXT13 only; typed path IDs/anchors not published |
| 5. Area / power | **Partial / Blocked power** | EXT13 area/utilization conditional; power methodology/activity absent |
| 6. Physical subviews | **Partial** | Unavailable reasons for placement/routing/DRC-LVS; no geometry/signoff |
| 7. Compare runs | **Partial** | Strict pure same-scope delta and user A/B selection conditional on bound reports; production bindings missing |
| 8. Native UX/legacy reuse | **Partial** | Same shell, no executor, useful pure reuse; Windows native QA NotRun |
| 9. Producer dependency | **Completed (proposal)** | DTO/negative review backlog above; Core unchanged |
| 10. QA | **Partial / NotRun execution** | Test fixtures source added; actual executable/Windows/negative GUI acceptance NotRun |

## Build / Smoke / Windows GUI / Security / Evidence

**Build — NotRun in authoring environment:** `dotnet` and Windows WinUI SDK are unavailable. No claim of 0 errors or PASS.

**Smoke — NotRun in authoring environment:** sources added for UIv2 smoke and EXT13 reader. Rerun on pinned Windows 11 x64 / .NET 11:

```powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT13.Physical -c Release
dotnet run --project src/CircuitWeave.Studio.WinUI/Ux10Smoke -c Release
```

**Windows GUI — NotRun:** screenshot before/after at 1366×768, 1440×900, DPI 100/125/150/200; keyboard tab navigation, focus restoration, High Contrast, mouse, UIA/Narrator, theme switching and pane overflow. Record actual accepted HybridCPU sample identifier, tool/host revision, p95 action latency, UI thread responsiveness and RSS. Do not mark UI completed without these measured checks.

**Security/Tool — source-gated, native monitor NotRun:** passive open, filter, page, select, compare and tab changes do not call external tools, shell, a second loader or a process registry. Native process count verification, actual bound host and broker remain **Blocked/NotRun**. OpenROAD GUI/Tcl/Slang/Yosys source execution remains blocked.

**Evidence:** Only code and synthetic contracts recorded here. No independent RTL verification, timing closure, DRC/LVS or ASIC/FPGA signoff is asserted. A CI workflow with missing logs is not a compiler diagnosis; investigate concrete job steps before classification.

**Open gaps:** source-of-truth accepted physical publication, corner/mode/unit/clock identity, real host selection, real PVT/SPEF/activity/geometry/path/DRC/LVS rows, trustworthy metric-to-RTL mapping, Windows UX/performance and external host secure input broker. These require separately reviewed work, not a UI-only inference.
