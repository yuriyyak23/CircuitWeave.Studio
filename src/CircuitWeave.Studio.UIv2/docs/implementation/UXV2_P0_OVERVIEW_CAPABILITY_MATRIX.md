# UXV2 P0 · Project Overview capability matrix (implementation ledger)

Base: `master` `e0833c4a69992cad8b5f925e6ab4df22dbbfaace`. Scope: UIv2 only; one small read-only visual iteration.

## User-visible behavior

- Project Overview now uses one compact eight-stage workbench table rather than fixed-width four-column buttons, with Artifact / Execution / Evidence / Tool presented **independently**, and an explicit read-only Open route for each stage.
- On first launch, the native publication picker is the main action. The screen states clearly that recent-history persistence and a bundled demo are **not** implemented; it never auto-discovers arbitrary JSON or fabricates results.
- When a load/refresh fails, the retained accepted capture is labeled **Stale**; overview does not silently show current/qualified evidence. A user may re-open through the existing admission path.
- For each absent stage, a short prerequisite explains what producer artifact is needed. Physical Design shows **Not assessed**, rather than assuming that its separately scoped reports are absent just because StageAvailability returns zero.
- Artifact counts are labeled accurately (source items, graph nodes or manifest artifacts), not represented as completion progress.
- Execution is **Unknown**, never inferred from optional candidate-only build-state telemetry. Evidence is **Unqualified** only for an inspected VerificationReport in this bounded overview, otherwise **Unknown**; no independent Qualified authority is introduced. Tools are **Not inspected**, regardless of advertised tool names.

## Source and trust boundaries

Uses existing `StudioWorkspaceSession`, `StageCatalog`, `StageAvailabilityProjector`, `StudioWorkspaceLoader` via existing `ReadOnlyProjectGateway`. The pure `StageOverviewProjector` only computes navigation/display state. No new parser, executor, registry, verification gate, network access, tool command, or physical adapter. `Source/RTL/HWIR` still use their existing read-only workspaces. The legacy WinUI remains unchanged.

## Test and review ledger

**Added headless TEST-ONLY smoke assertions**: exactly eight routes; NoProject; producer-declared formal `PASS` remains Unqualified and execution Unknown; adjacent stages do not inherit evidence; tool names do not grant approval; Physical NotAssessed; missing reports do not manufacture NotRun; stale state drops evidence claims. Tests are not execution/verification evidence.

**Build / smoke:** NotRun in this authoring environment (no `dotnet` SDK). GitHub CI results must be checked on the new branch before merging.

**Native Windows QA:** NotRun. Still required: genuine accepted HybridCPU publication, wrong SHA/refusal, stale refresh/cancellation, 1366×768 and 1440×900, DPI 100/125/150/200, Light/Dark/High Contrast, keyboard/UIA/Narrator, screenshots and zero unintended EDA processes.

**Deferred P0 features:** trusted revalidated Recent list (requires local storage/privacy review), bundled separately labeled demo only with actual included bytes, keyboard command palette/MRU/split panels, real independently admitted run/evidence/tool status axes, drag-resizable panes. None are presented as implemented.
