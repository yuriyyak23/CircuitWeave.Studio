# UX16 post-merge code audit and corrective PR — 2026-11-15

**Status:** proposed corrections on a fresh branch; UX16 remains **PARTIAL** pending an actual .NET 11/WinUI build, UIA/Narrator/DPI and real-fixture click-through. Never call this phase complete on a Linux code-only review.

## Baseline, scope, inputs

- Confirmed UX16 PR #16 **merged** on 2026-11-15; its implementation is present in master.
- Base master commit at start of this audit: ddbcb93bd3777a05c479cff96f1c7abbf34de625.
- Source of truth: refactoring/UX16-onboarding-task-flows.md (15 IDs plus Traceability/Evidence/Intelligence supplements), README.md, ARCHITECTURE_GUARDS.md, DEPENDENCY_GATES.md, BASELINE_PROBLEMS.md, AUDIT_2026-11-15.md.
- Read-only code inputs: WinUI StudioWorkbench.cs, Components/Onboarding/{OnboardingGuide,OnboardingPanel,Ux16Smoke}.cs, Components/PhysicalDashboard{,Model}.cs, Components/ExternalTools/{ToolCenterPanel,ToolCenterProjection}.cs, Components/WorkbenchNavigation.cs, Accessibility/Ux14Interaction.cs. Existing upstream Integration/StudioWorkspaceSession.cs and physical public projector contracts were assessed without edits.
- Scope is strictly src/CircuitWeave.Studio.WinUI/**; no changes to ToolProviders, Integration, publisher, Core, physical authoritativeness, CI, other tests, or immutable publications.

## Confirmed defect in merged master

At start of audit, the accepted-snapshot handling in StudioWorkbench.OpenAsync placed the following declarations *inside* if (!automatic) but referenced them *after the closing brace*:

- string stamp = WorkbenchLayoutStore.SnapshotStamp(next);
- long nextRevision = checked(_acceptedRevision + 1);
- WorkbenchDocuments? restored = ...

This makes the code non-compilable by C# scoping rules, independent of an unavailable Windows build. It additionally incorrectly placed setUx03Projection and setTraceability within the manual-only branch; an accepted watcher reload would not update those projections even if scope were corrected.

**Correction:** compute stamp/revision/restored before writing any visible acceptance state, then commit all read-only projections for both manual and watcher acceptance. Only last-project and UX16 recent-path preferences remain manual-only. Existing WorkbenchLoadGate, version selection, selection reconciliation, and old snapshot retention are unchanged. Cancelled older tickets cannot overwrite the progress stage of a newer manual load.

## Additional UX16 corrections

1. Onboarding now surfaces a textual *staged* loader and off-dispatcher projection status, explicit Cancel, refused/cancelled load information, and STALE warning. This is a stage indicator, not a fabricated percentage; existing Import Wizard progress/cancel is reused.
2. Integrates UX10 PhysicalDashboard as the only existing passive route. This route is enabled **only** for an accepted publication carrying a known physical-format VerificationReport artifact with matching declared vs observed SHA-256 and size, within the same 4,096-row bounded viewport used by UX10. Opening it displays an artifact candidate inventory, **not** parsed metrics or qualified signoff. If no candidate or if stale, task is Blocked; external physical GUI handoff is still blocked. Even a digest-matched candidate is UNQUALIFIED.
3. UX11 ToolCenterProjection supplies a ten-row **memory-only** view of known tool stages. No executable inspection, runtime DLL checks, approvals or launches happen in Welcome. Setup problems and missing pins are explicit; Tool Center remains the owner of per-tool inspection.
4. Verified UX14 shortcut names (Ctrl+P, Ctrl+Shift+P, Ctrl+F, Ctrl+Tab, Alt+Left/Right, F12, Escape); Welcome labels them as UI actions, not external tool commands.
5. Adds smoke assertions for physical candidate vs absent project, tool setup blocked, stale gates, corrupt/over-limit/non-manifest local history, and sanitised diagnostics. These are source tests, **NotRun** in the current environment.

## All 15 task IDs

| ID | State after correction | Concrete code path and evidence | Remaining acceptance/limitation |
|---|---|---|---|
| UX-282 | Implemented (code) | Welcome routes to existing publication picker, read-only template explorer, tool configuration and Import Wizard | Explorer remains template-only; Windows click-through NotRun |
| UX-283 | Implemented (code) | Bounded six-entry versioned user-local recent paths, recheck on opening, full loader revalidation on reopen | No Windows profile test; preferences never evidence |
| UX-284 | Implemented (bounded) | Task availability depends on accepted published HWIR graph | Real HWIR Windows click-through NotRun |
| UX-285 | Partial | Source Map/RTL existing routes when present, 20-item source-only inventory fallback | Exact source/RTL identity and producer provenance may be absent; no inferred edges |
| UX-286 | Partial | VCD catalog gate for in-process Waveforms; FST native handoff remains separate approval | Real VCD/FST fixture GUI NotRun |
| UX-287 | Partial | Build diagnostic state and Verification view, never promotes tool success | Independent producer qualified evidence may be absent |
| UX-288 | Partial / Blocked for metrics | Existing UX10 Physical passive artifact browser opens only on SHA-matched physical-format report candidates; text states UNQUALIFIED | No host-bound PhysicalReportProjection to turn candidate into numeric observations; PDK/corner/constraints/units/exact mapping absent, GUI handoff blocked |
| UX-289 | Partial | Project, artifact, digest/freshness, source relation, pins/runtime/permission, physical/sandbox checklist | No per-DLL proof or actual consent obtained inside Welcome |
| UX-290 | Partial | In-memory UX11 ToolCenterProjection gives known per-tool DownloadMetadata/SourceCheckout/ReportedInstallation/Configured/Blocked/etc with text | Per-binary inspected status exists only in owning Tool Center session; explicit run remains separate |
| UX-291 | Implemented (code) | Persisted opt-out hints and actual UX14 shortcut descriptions | Keyboard/Narrator/High Contrast/DPI NotRun |
| UX-292 | Implemented (code) | HWIR, RTL, PDK, SPEF, NotRun, Unqualified and Blocked definitions in Welcome; Help route | Translation/localisation acceptance NotRun |
| UX-293 | Partial | Contextual refusal/cancel/stale and NoProject/blocked reasons with safe actions in Welcome | Other-phase universal empty-state redesign is not performed |
| UX-294 | Implemented (code) | User-click local clipboard of flags/counts only, no hash/path/log/secret/network | Windows clipboard paste/monitor NotRun |
| UX-295 | Partial | Staged project load/projection progress + cancellation wired to existing WorkbenchLoadGate; Import Wizard retains its own progress | Real slow importer/projection cancellation and perf budgets NotRun |
| UX-296 | Blocked: Windows acceptance NotRun | Expanded source smoke and detailed manual acceptance matrix below | Requires Windows host, full .NET 11 SDK, actual publications, native EDA conditions |

### Negative semantics

- NoProject or source-only: never infer RTL, HWIR, waveform, evidence or physical measurements.
- Missing mapping, wrong digest, stale revision, omitted units or incompatible PDK/corner: no trust upgrade; reopen through loader; refused/cancelled candidates do not overwrite last accepted session.
- Published physical *candidate* is only matched bytes and a passive inventory. An OpenSTA/OpenROAD metric must still come from the existing upstream PhysicalReportProjection with exact independently selected identity, constraints/corner and units; the current onboarding does not construct these bindings.
- ToolCenter label "Configured" is not inspected/version-pinned runtime authorization. All native sandbox/approval policies remain unchanged.
- Diagnostics copies only sanitized booleans and integer counts after the user explicitly clicks; raw machine paths and reported error messages remain out of clipboard.

## Actual checks, commands, and blockers

| Gate | Result | Evidence / command |
|---|---|---|
| UX16 PR merged and master baseline determined | PASS | GitHub PR #16 metadata and master branch at ddbcb93bd3777a05c479cff96f1c7abbf34de625 |
| Merged scoping defect | FAIL in baseline; code corrected | stamp/nextRevision/restored defined in manual branch but referenced outside; after patch declarations moved before commit |
| Change scope | Verify with current GitHub compare before finishing PR | Only src/CircuitWeave.Studio.WinUI/** allowed |
| Static delimiter/anchor check | PASS (lexical only) | Current-turn bracket scan over modified C# files; not a C# compiler |
| Windows .NET 11 Release compile | NotRun | dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 |
| UX16 source smoke | NotRun | dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux16-self-test |
| Existing Workbench smoke | NotRun | dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release |
| Windows actual GUI, UIA, Narrator, 100–200% DPI, High Contrast, visual regression | NotRun | Linux container, no Windows desktop |
| Large 100k+ snapshot, p95 frames and memory, watcher/manual race live tests | NotRun | No WinUI GUI or benchmark runner |
| EDA native sandbox and single-use consent regression | NotRun | Existing controls retained; not launched |

Current tool environment: Linux, git installed, no dotnet/mono/msbuild, no Windows graphical runtime. Repo cannot be cloned directly from container network; audit used authenticated GitHub connector. No screenshots or runtime benchmark evidence claimed. Existing master Actions query returned zero workflow runs.

## Manual Windows acceptance sequence

1. Clean profile / NoProject: welcome is shown, all artifact tasks disabled, no fake topology, keyboard and Tool Center accessible.
2. No tools, only download metadata, only source checkout, configured pin, inspected executable and Blocked runtime: compare Welcome status labels with existing Tool Center. No implicit run permission.
3. Source-only and real HWIR/RTL/VCD/verification publication: ensure only actual data opens; exact mappings never inferred. Source-only inline inventory is bounded.
4. Physical candidate with correct declared digest: passive Physical view opens, metric table still NoData unless a separately bound trusted report exists. Wrong digest, wrong format and stale state block guide route. Native GUI never starts.
5. Load wrong SHA/missing/corrupt publication, Cancel during byte validation or projection, and watcher-vs-manual race: previous accepted snapshot/revision/UI projection retained; stale ticket cannot publish progress or data.
6. Check Ctrl+P, Ctrl+Shift+P, Ctrl+F, Ctrl+Tab, Alt+Left/Right, F12, Escape and Tab/Shift+Tab, Narrator spoken statuses, 100%, 125%, 150% and 200% DPI, High Contrast.
7. Copy diagnostics and paste into local text editor; no source, private paths, SHA, installed executable details or external connections.
8. Record GUI screenshots and large-data p95 latency, memory, scrolling and repro notes. Do not promote release readiness if these gates remain NotRun.

## Rollback

Corrective PR remains draft, not merged. Closing it leaves current master unchanged. After an eventual merge, revert this PR only; it does not modify producers, published bytes, security policy, native tool pinning, contracts or other projects. To roll back UX16 entirely, revert original UX16 merge separately; this follow-up alone assumes UX16 files exist. User-local history/hint files are non-evidence and may be left or manually removed.