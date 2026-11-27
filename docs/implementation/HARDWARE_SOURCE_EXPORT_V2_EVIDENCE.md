# Source Export V2 — integration QA evidence, 2026-11-27

This is a work-in-progress evidence record, not acceptance. The accompanying changes introduce an explicitly confirmed read scope, scope recovery in the existing dialog, and UTF-8 BOM preservation for rewritten sources. These changes are unverified until the checks below run; they do not implement the complete V2 wizard. Baseline source inspection used GitHub connector at the repository default branch; the Studio master merge commit observed in the workflow is `68c4ad621de249ea22ead3f20adf94d95941c7d5`. The operating environment is Linux, and `dotnet` was not found in PATH. No Windows application was run.

## Real HybridCPU inputs: static inspection only

The default-branch `HybridCPU v2.slnx` XML has 28 `<Project>` entries (including nested solution folders). This is an XML count, not a successful product discovery, evaluation, or compilation. `HybridCPU_ISE.csproj` names two sibling project references using `..`, includes unconditional and conditional `Compile Remove` items, conditional properties and targets, and has an `Exec` invoking PowerShell. `Directory.Build.props` adds conditional properties and `Compile Remove`. `HybridCPU_ExternalRuntime.csproj` has three project references, conditional properties, and targets that can change references. These demonstrate why static recursive traversal is not equivalent to evaluated Csc inputs and why project opening must not execute targets.

Product discovery of the real solution/project, file/type/unresolved counts, unsupported construct counts, duration and peak memory: **NotRun**. There are no synthetic substitutes for these measurements.

## Existing CI evidence

The baseline master UIv2 Windows workflow run [45935100167](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/45935100167) for Studio merge commit `68c4ad621de249ea22ead3f20adf94d95941c7d5` reports `failure`; job `140296377290` reports failure but connector job data supplies neither step information nor a logs URL. The cause and whether tests started are unknown. This is baseline evidence, not a V2 run. The workflow specifies .NET `11.0.100`, Windows Release x64 build, SourceExport tests, UIv2 pure smoke, reload/security/Studio/consumer smoke. Historical STATUS results concern other code trees/scenarios and do not establish V2 acceptance.

## Acceptance matrix

Statuses below describe evidence before V2 code and tests can be independently verified; they must be updated with exact branch revision and command results. A requirement is not complete merely because an adjacent draft capability exists.

| Requirement | Evidence / status |
|---|---|
| Z01–Z18 | **Open / unassessed individually**: authoritative original task descriptions were not supplied in this work context; do not invent their mapping. Existing draft ADR explicitly says remaining Z01–Z18 stay open. |
| SE-01 | **Partial / unverified**: explicit approved roots and dialog recovery were added; comprehensive security regression and native UI evidence are outstanding. Limited discovery and multiple selection are not implemented. |
| SE-02 | **Open**: bounded passive discovery is not complete evaluated discovery. |
| SE-03 | **Open**: qualified captured inputs and isolated evaluation require explicit compatibility and security evidence. |
| SE-04 | **Open**: scalable context-aware catalog and async state need implementation and measurements. |
| SE-05 | **Open**: semantic closure and Core-owned admission require further evidence. |
| SE-06 | **Open**: native central seven-step wizard and accessibility acceptance need Windows evidence. |
| SE-07 | **Partial / unverified**: rewritten UTF-8 BOM preservation is implemented; semantic export replay and compiler-ready validation are not established. |
| SE-08 | **Open**: safe multi-project bundle and platform threat model require implementation and adversarial tests. |
| SE-09 | **Open**: versioned selection persistence and stale detection require evidence. |
| SE-10 | **Blocked**: no accepted end-to-end producer handoff established by this audit; no HWIR or RTL generated. |
| SE-11 | **NotRun**: no measured product discovery or real export for HybridCPU; comprehensive fixture acceptance remains open. |
| SE-12 | **NotRun**: Linux environment lacks SDK and Windows; no V2 managed/native/UIA run or screenshots. |

## Required run record before acceptance

Record exact Studio/Core/HardwareBridge/fixture revisions and dirty status; `git diff --check`; headless build and SourceExport tests; Windows Release x64 build; UIv2, reload, security, consumer, no-EDA and NativeE2E checks. Capture native UIA evidence for no-publication start, scope confirmation and correction in the running app, project/type/method selection, dependency inspection, real export and original-source integrity. Record screenshots, test commands, exit codes and skips. Negative cases must include approved root boundary, traversal, symlink/junction/hardlink, aliases, cross-volume/device paths, hostile target non-execution, malformed XML/DTD, partial and linked sources, source/inventory mutation, cancellation and stale async result. Distinguish inability to execute a test (**NotRun/Blocked**) from a successful test.
