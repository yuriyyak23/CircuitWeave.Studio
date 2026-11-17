# UX10 — physical read-only workbench: implementation evidence (draft)

> Scope: `src/CircuitWeave.Studio.WinUI/**` only. Baseline HEAD at branch creation:
> `81619ce1a7bd0d8293a8340d598f897502ab32c4` (master had advanced from
> initial inventory `ec37538e9de4d4ad7b784d544adbebc14ca42471`).
> **Phase NOT complete. No UI/EDA signoff is claimed.**

## Baseline inventory

- Normative: `refactoring/UX10-physical-views.md`, `README.md`,
  `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`,
  `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`.
- WinUI: `StudioWorkbench.cs`, `Components/WorkbenchNavigation.cs`,
  `Components/WorkbenchContent.cs` (no Physical navigation or panel on baseline).
- Public upstream API: `PhysicalReportProjection.Read(bytes, identity, current)` produces
  `PhysicalReportView` with OpenSTA WNS/TNS (tool-configured time units), optional
  OpenROAD area/utilization, and nextpnr text; no timing paths, power, corners,
  placement geometry, PDN/IR/thermal/RC or exact physical relations.
- `StudioWorkspaceSession.Artifacts` exposes read-only manifest entries, observed
  SHA-256 and length, but no `PhysicalReportView`, independent physical
  selected-target pins, report UTC, PDK/corner model or spatial input. The manifest's
  `VerificationReport` kind is **generic**, not proof of an OpenSTA physical result.
- `PhysicalGuiHandoff` currently **always Blocked**; even nominal consent cannot
  launch native GUI without authenticated OS-handle-bound input broker.
- Existing smoke: `tests/CircuitWeave.Studio.Workbench.Smoke` and
  `tests/CircuitWeave.Studio.EXT13.Physical` (read only, not altered).
- At baseline, checked GitHub Actions run listing for master: total 0; combined
  SHA status contexts: none. This is **absence of CI evidence**, not PASS.
- Current execution environment: Linux x86-64; `dotnet` not installed;
  no Windows UIA/Narrator/100–200% DPI or EDA binaries tested.

## Architecture diff and working bounded subset

1. `Components/WorkbenchNavigation.cs`: new **Physical** panel, preserving all
   previous names and tabs.
2. `StudioWorkbench.cs`: routes only that panel to a local
   `PhysicalDashboard`; no change to `OpenAsync`, `WorkbenchLoadGate`, accepted
   `StudioWorkspaceSession`, watcher cancellation or process providers.
3. `Components/PhysicalDashboardModel.cs`: pure metadata projection, exact
   report-to-manifest digest/length/media-type binding, project identity and
   revision gates, suppresses numeric metrics when stale; all metric records
   retain report, constraints, technology, tool/target/version/UTC and unit.
   No parsing, no PPA arithmetic, no physical identity synthesis.
4. `Components/PhysicalDashboard.cs`: accessible case-sensitive artifact filter;
   bounded 32-row paged manifest/digest table; honest empty states for timing
   paths, power, spatial overlays, exact cross-probe and GUI handoff. Optional
   strongly typed `PhysicalReportBinding` input can display already-admitted
   `PhysicalReportProjection` results from a **trusted host** when that
   integration actually exists. This input is intentionally **not** synthesized
   by `StudioWorkspaceLoader` or the UI.
5. `Ux10Smoke/`: headless, in-scope test project links only the pure model source
   and uses `PhysicalReportProjection.Read` with synthetic pinned OpenSTA bytes;
   checks WNS/TNS units, absent host binding, stale revision/warning, mismatched
   digest, unrelated project/kind, empty session, exact search and 5000-entry cap.
   Test fixtures are **not** native EDA/Windows measurements.
6. `CircuitWeave.Studio.WinUI.csproj`: prevents headless smoke `Program.cs`
   from being implicitly compiled into WinUI app.

With an accepted Studio session, open **Physical** to browse only accepted
manifest entries with their observed hashes, declared hashes and integrity
language. With no accepted project, the new tab shows NotRun/NotAvailable.
There is no user input that launches or parses native reports from untrusted
metadata; the existing project-load route is preserved.

## UX-ID coverage (normative phase checklist)

| ID | State | Actual evidence and test/limitation |
|---|---|---|
| UX-172 | partial | Overview and candidate count are real session data; numeric PPA requires trusted host-bound report; `Build`/no-report smoke. |
| UX-173 | blocked | Existing OpenSTA v1 publishes WNS/TNS only; no typed path rows. Explicit NoData explanation. |
| UX-174 | partial | WNS/TNS only via upstream `PhysicalReportView.Metrics`, never zero-filled or invented units; positive and stale-negative smoke. Host delivery absent. |
| UX-175 | blocked | No published paths. Critical Paths Explorer is explicitly NotAvailable, no invented path data. |
| UX-176 | blocked | No slack/delay per path or units; cannot sort nonexistent records. |
| UX-177 | blocked | No endpoint identifiers; no name-guess cross-probe. Artifact-ID search is *not* endpoint search. |
| UX-178 | partial | Per-report records never aggregated or normalized; corner unspecified without qualified upstream corner identity. |
| UX-179 | partial | Existing OpenROAD design-area/utilization recognized by physical projector; model displays admitted metrics with units, but no annotated breakdown or runtime host binding. |
| UX-180 | blocked | No typed power report/API; Power Summary not represented as invented zeros. |
| UX-181 | implemented (UI subset) | Accepted manifest + observed hashes/byte sizes, declared SHA integrity, exact ID/media filter and 32-row pages. No artifact file opens. Tested by model smoke. |
| UX-182 | implemented (blocked UX) | Dedicated KLayout/OpenROAD GUI handoff entry visibly Blocked; no callback, executor or Process.Start. |
| UX-183 | blocked | Secure native GUI/handle broker absent, existing PhysicalGuiHandoff intentionally Blocked. |
| UX-184 | blocked | No placed objects or exact physical identity mapping; highlights suppressed. |
| UX-185 | blocked | No spatial PDN grid/coordinates; no IR-drop heatmap from scalar values. |
| UX-186 | blocked | No geometry, temperature field or corner; thermal overlay unavailable. |
| UX-187 | blocked | No exact net/segment RC mapping or geometry; parasitic overlay unavailable. |
| UX-188 | blocked | No validated HWIR/RTL→physical relation; Inspector explicitly Unmapped. |

**Additional traceability acceptance:** No two reports are compared as a PDK,
corner, run or constraints group. Project/revision/digest matching is necessary
for displaying a host-supplied report, not independent verification authority.
Foreign net IDs, textual name similarity, PATH, OS tools, reported `PASS` and
unrelated evidence are never used to create physical cross-probe.

## Checks and exact commands

| Gate | Status | Exact command / evidence |
|---|---|---|
| Scope and API read | inspected | GitHub master tree, direct file reads, future PR file list/compare |
| WinUI Release build | **NotRun** | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` |
| UX10 headless smoke | **NotRun** | `dotnet run --project src/CircuitWeave.Studio.WinUI/Ux10Smoke/CircuitWeave.Studio.Ux10Smoke.csproj -c Release` |
| Current Workbench smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` |
| Existing EXT13 smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj -c Release` |
| Windows GUI click-through/focus, UIA/Narrator, DPI 100–200%, High Contrast, light/dark | **NotRun** | Windows host unavailable |
| Real captured PDK/corner/timing/PDN snapshots and p95 visual/memory telemetry | **NotRun** | Upstream observations and Windows host unavailable |
| Native KLayout/OpenROAD GUI launch | **NotRun / prohibited** | Existing broker remains Blocked, launch intentionally not attempted |

### Windows reviewer acceptance and rollback

On a Windows 11 x64 .NET 11 SDK host, execute the four commands above and open
an accepted `studio.project.json`; confirm **Physical** navigation, artifact
search, page boundaries, keyboard tab sequence, Narrator labels, resizing,
light/dark/High Contrast and 100%, 150%, 200% DPI. Then repeat with no project,
a refused/corrupt publication, a stale watcher snapshot and a 5000-artifact
synthetic accepted session. Ensure opening/closing Physical produces no
external process or mutation. Record screenshots **only if actually captured**.

Safe rollback: revert this PR. Existing navigation entries, `WorkbenchContent`
and loader remain unchanged; only the new Physical entry, local component,
smoke project and `Compile Remove` line are removed. Immutable artifacts,
source/HWIR/RTL/evidence, existing tool profiles, consent policies and
`PhysicalGuiHandoff` are never modified.

## External prerequisites, *not* authorized changes

- Trusted producer/host path to supply immutable independently selected
  `PhysicalCurrentTarget`, `PhysicalReportIdentity`, bytes and report UTC;
  reconcile accepted workspace revision and manifest before constructing
  `PhysicalReportBinding`.
- Versioned, pinned corner/PDK/constraints and timing path/endpoint, power,
  geometry, placed-cell identity, PDN, thermal and SPEF/RC observations if
  those features are required. This is **outside UX10 WinUI scope**.
- Audited Windows native input-handle binding and broker + qualified GUI
  lifecycle for physical CAD handoff; not enabled by this UI.
- Actual Windows SDK/CI and GUI QA execution. CI workflows and external
  `tests/` remain untouched by scope policy.

**Review decision:** PR is a bounded, useful UI increment; not a claim that
all 17 UX10 items or signoff features are complete.
