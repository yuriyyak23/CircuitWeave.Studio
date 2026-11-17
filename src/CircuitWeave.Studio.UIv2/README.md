# CircuitWeave Studio UIv2 — classic engineering workbench

This is an **additive, parallel WinUI 3 / Microsoft.UI.Reactor .NET 11 project**.
It does not modify or replace the existing CircuitWeave.Studio.WinUI executable.

## First runnable slice

- Classic native Reactor MenuBar: File / Edit / View / Project / Stages / Tools / Window / Help.
- WinUI TabView; permanent Project Overview plus up to 15 other closeable documents. UXV2-DOCS PR adds session-scoped MRU and bounded Ctrl+P/Ctrl+Shift+P shell navigation (Windows QA pending).
- Project Overview 2.0: eight compact C# → Physical Design stage rows with separate artifact, execution, evidence and tool states, explicit prerequisites, and read-only routes. The states are not a pipeline completion or proof score.
- Project Explorer, selection Inspector and collapsible Output/Diagnostics.
- Open/refresh through the existing, fail-closed StudioWorkspaceLoader and native Windows picker.
- Snapshot-aware session reset and latest-request-wins cancellable loading; no implicit file guessing.
- Read-only, bounded representations of admitted source, bindings, HWIR, MLIR, RTL, VCD, reports and diagnostics.
- Central Tool Center **catalog** is descriptive only; no host, executable registration, approval or tool run.
- StructuralOnly / Unqualified / NotRun / Blocked distinctions remain visible, never promoted to proof.

## Run

Use a compatible Windows 11 SDK / Visual Studio 2026 .NET 11 environment.
The repository pins .NET 11 in global.json. No Linux runtime support for WinUI.

    dotnet restore CircuitWeave.Studio.UIv2.slnx
    dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
    dotnet run --project src/CircuitWeave.Studio.UIv2 -- --project C:\work\publication\studio.project.json

Without --project UIv2 starts on an empty Project Overview. The user must select
a genuine studio.project.json; unsupported arbitrary JSON is refused.
Existing Studio launchers and the existing WinUI project remain unchanged.

Pure .NET smoke tests (no GUI assertions):

    dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release

## Current limitations (do not misrepresent as implemented)

- S04 Optimization exposes loader-inspected, read-only MLIR previews with exact
  artifact identity, bounded editor/outline, catalog filters, fair capped search,
  independent *text-only* comparison and decoded UTF-16 offset navigation
  (S04-E is in a separate PR). **No accepted executed pass journal exists**:
  genuine pass chronology, canonical linked before/after and performance claims
  remain blocked on producer-owned publication and strict Integration admission.
  See [S04 strategy](docs/strategy/04-OPTIMIZATION.md) and
  [S04 implementation ledger](docs/S04_IMPLEMENTATION.md).

- Physical S08-II now adds a searchable, paged accepted-manifest candidate table,
  exact provenance Inspector and a conditional read-only EXT13 host-pinned WNS/TNS
  and area/utilization projection with strict comparable-run guard. The **current
  loader does not supply independently pinned physical target/corner/units**, so
  real runtime metric admission, timing paths, power, geometry and signoff remain
  blocked. See [implementation ledger](docs/implementation/S08_PHYSICAL_WORKBENCH_II.md)
  and [upstream producer contract proposal](docs/strategy/08-PHYSICAL-CONTRACT-PROPOSAL.md).


- S06 now has a native **bounded VCD tick waveform canvas** with eight visible/pinned rows, shared ruler, cursor A/B, zoom/pan, and an optional explicit SHA-checked indexed signal page. This is **not** a fully virtualized indexed multi-row viewer, a simulator, or hardware proof. See [S06 implementation status](docs/implementation/S06_WAVEFORM_VERTICAL_SLICE.md).
- HWIR S03 now has a proposed native, bounded Graph / Hierarchy / Table slice
  over the existing shared pure graph projection. Windows build, 10k-node UI
  responsiveness, screenshots, DPI/UIA/Narrator and High Contrast are **NotRun**
  until the dedicated native QA; this does **not** render the full 10k scene.
  Pinned Graphviz approval/launch and qualified cross-stage mapping remain blocked
  follow-ups. See [S03 workspace and QA ledger](docs/S03_WORKSPACE.md).
- UXV2 P0 first-run overview does not yet persist recent publications or bundle a verified sample. Candidate build telemetry never grants an execution verdict; producer PASS never grants independent evidence. The HWIR matrix row requires an exact admitted manifest artifact via the S03 capture guard; a graph-only DTO is insufficient. See [overview implementation ledger](docs/implementation/UXV2_P0_OVERVIEW_CAPABILITY_MATRIX.md) and [integrated PR20 negative tests](docs/implementation/UXV2_BASE_OVERVIEW_FACETS.md).
- No docking splitter persistence, advanced editor, FST indexing, cross-probe,
  formal execution, physical signoff, installer, or native UIA/Narrator qualification.
- No native Windows build or UIA tests were executed while creating this scaffold; the PR contains a dedicated Windows build/smoke workflow for follow-up verification.
- Never infer hardware correctness from accepted bytes, tool versions, UI navigation,
  sample traces, producer receipts or an external viewer opening.

Read docs/ARCHITECTURE.md, docs/FILE_INVENTORY.md, docs/UX_REQUIREMENTS.md,
docs/SECURITY.md, docs/IMPLEMENTATION_ROADMAP.md and docs/ACCEPTANCE.md.

## Eight-stage engineering UX strategy

[Общая стратегия C# → Physical Design: восемь stage workspaces](docs/strategy/README.md)
с отдельными контрактами и UX-планами для каждого этапа,
[матрицей текущего состояния](docs/strategy/CURRENT-TO-TARGET.md),
[актуальным состоянием и незакрытыми задачами фазы](docs/strategy/PHASE_PROGRESS.md),
[wireframes](docs/strategy/WIREFRAMES.md) и
[тестами приёмки](docs/strategy/ACCEPTANCE.md).
Это проектная документация, а не реализация этих 8 экранов.
