# UX16 — bounded implementation evidence

**Review status: DRAFT / PARTIAL; not phase-complete.** Snapshot master base SHA: ec37538e9de4d4ad7b784d544adbebc14ca42471 (2026-11-15). Only src/CircuitWeave.Studio.WinUI/** is changed.

## Baseline inventory

Read from current master: UX16-onboarding-task-flows.md, README.md, ARCHITECTURE_GUARDS.md, DEPENDENCY_GATES.md, BASELINE_PROBLEMS.md, AUDIT_2026-11-15.md; StudioWorkbench.cs, Program.cs, WorkbenchNavigation.cs, WorkbenchContent.cs, InstallationReportPanel.cs, ImportWizardWindow.cs, plus read-only upstream Integration/StudioWorkspaceSession.cs, Model/StudioStartupProject.cs and ToolProviders/External/ExternalToolStartupSettings.cs.

Differences between plan and actual APIs: startup already remembers one previously validated project but not a recent-publications history. WorkbenchLoadGate already owns cancellation/manual-vs-watcher priority. The Import Wizard already has its own progress/cancel. The accepted StudioWorkspaceSession publishes graph/source/RTL/waveform/build observations but has no general admitted physical report + exact corner/PDK correspondence route. The GitHub Actions master-runs query returned zero results; this is not evidence of a passing CI baseline.

## Architecture change and file scope

- Components/Onboarding/OnboardingGuide.cs: pure bounded accepted-session availability projection; five fail-closed guided tasks; prerequisites and status map; sanitized diagnostic builder; max-six user-local recent publications, rechecked on entry; persisted hints opt-out.
- Components/Onboarding/OnboardingPanel.cs: four existing workflow entry points, recent list, guided steps, glossary, copy-to-clipboard; blocked physical path with reasons. All actions use existing Workbench event handlers; no process or external access is introduced.
- StudioWorkbench.cs: small Welcome route and state integration; original NoProject/Workbench/Tools/Import views are retained as fallback. A recent path calls the original loader again; no preference entry can be treated as an accepted snapshot. Original WorkbenchLoadGate and watcher semantics are unchanged.
- Components/Onboarding/Ux16Smoke.cs and Program.cs: optional --ux16-self-test model/preferences checks before Reactor startup.
- refactoring/UX16_IMPLEMENTATION_EVIDENCE.md: coverage, build/test truth table and rollback.

No contracts, publisher, ToolProviders, compiled artifacts, external repositories, tests outside WinUI or workflows modified. No download, automatic EDA launch, new execution consent, verification authority or Render-time file parsing.

## UX-ID matrix (code candidate, not Windows-accepted)

| ID | Status | Actual bounded evidence | Verification / gap |
|---|---|---|---|
| UX-282 | Implemented (Windows QA NotRun) | Welcome: Open Publication, Explore Artifact (existing template preview), Inspect Tools, Import C# Template | Manual click-through pending; Explore Artifact scope is currently a template picker |
| UX-283 | Implemented (Windows QA NotRun) | Up to six local recent validated publications; availability checked on Welcome, loader required on reopen | UX16 smoke covers available/missing/corrupt prefs |
| UX-284 | Implemented (bounded) | HWIR graph guide gated by accepted published graph nodes | Model smoke NoProject/source-only disables; Windows graph NotRun |
| UX-285 | Partial | Source & RTL guide chooses existing Source Map/RTL route only when admitted; source-only gets bounded 20-symbol read-only inventory directly in Welcome | Source-only smoke asserts missing map route stays disabled; full cross-probe depends on producer relationships |
| UX-286 | Partial | Existing internal Waveforms route gated on actual VCD signal catalog; standalone FST explains separate external approval | Model smoke; external viewer not launched by this flow |
| UX-287 | Partial | Build observations and Verification tab gated; success never labeled independent proof | Model smoke; no independent evidence validator added |
| UX-288 | Blocked (outside current API) | Physical Report guide disabled; demands source identity, PDK/corner/units and qualified published report | Smoke asserts disabled even on otherwise rich session |
| UX-289 | Partial | Project/artifact/source/RTL/pin/runtime/approval/freshness checklist | Wrong SHA is existing loader refusal; no new per-DLL or corner authority |
| UX-290 | Partial | Passive inspect / explicit run / blocked textual map; configured != inspected != approved | Existing Tool Center owns real per-provider approval |
| UX-291 | Implemented (code) | Welcome keyboard hints, local opt-out persists | Smoke tests hints; Narrator/keyboard Windows NotRun |
| UX-292 | Implemented (code) | HWIR/RTL/PDK/SPEF/NotRun/Unqualified/Blocked glossary | UI manual NotRun |
| UX-293 | Partial | Contextual causes/actions and disabled paths in Welcome | Universal other-view empty-state refactor not attempted |
| UX-294 | Implemented (code) | Explicit copy of sanitized booleans/counts, no file paths/hash/logs or network | Privacy smoke; Windows clipboard NotRun |
| UX-295 | Partial | Loading/cancel in Welcome via existing WorkbenchLoadGate; Import Wizard already shows progress/cancel | Slow loader/GUI/long projection NotRun; previous snapshot retained by original gate |
| UX-296 | Blocked / NotRun | Manual scenarios prescribed below, model fixtures added | Actual Windows blank-profile/source-only/real publication not executed |

The traceability supplement is addressed conservatively: UI explains object -> admitted source relation -> raw artifact/evidence -> limitations, but does not fabricate an absent exact producer relation. Wrong digest must be refused by existing loader; last accepted snapshot is retained with warning. Physical mapping, qualified proof, missing units, incompatible corner and native sandbox policy are not silently bypassed.

## Checks and precise environment

| Check | Status | Command / evidence |
|---|---|---|
| Master SHA and normative docs | PASS | Read directly from GitHub master at ec37538e9de4d4ad7b784d544adbebc14ca42471 |
| All modified files WinUI-local | PASS | GitHub compare against base: exactly six paths under src/CircuitWeave.Studio.WinUI/; no out-of-scope changes |
| Release build | NotRun | dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 |
| UX16 non-GUI model smoke | NotRun | dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux16-self-test |
| Workbench smoke | NotRun | dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release |
| Existing UX00 smoke | NotRun | dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux00-self-test |
| Windows click-through/Narrator/keyboard/DPI/High Contrast | NotRun | Windows host and UIA unavailable |
| Large real snapshots, latency/memory/scroll benchmarks | NotRun | Windows GUI and large fixture unavailable |
| External sandbox/approval regression | NotRun | No new launch paths added; actual end-to-end GUI check pending |

The active container is Linux and has neither dotnet nor a Windows WinUI host. Static review does not justify PASS for compilation or UX acceptance. No screenshots were taken.

### Windows manual acceptance checklist

1. Fresh profile: NoProject Welcome, disabled artifact paths, correct explanatory actions.
2. No-tool and installed-tool profiles: configured pins and runtime declarations must not imply version checks or launch consent.
3. Source-only publication: allow source inspection where inventory exists; never show a synthetic hardware graph.
4. Real validated publication: structure/RTL/waveform/build routes only for actual admitted data; exact cross-probe uses published relations.
5. Wrong digest, missing artifact, stale snapshot, cancelled load, manual-vs-watcher race: retain accepted snapshot and show refused/stale state.
6. Copy sanitized diagnostics; verify local paste contains no paths, hashes, secrets, logs or network calls.
7. Tab, Shift+Tab, Enter, focus, 100/125/150/200% DPI, Narrator, High Contrast, Light/Dark, large viewport and 100k graph navigation.
8. Physical path stays blocked; native AppContainer and ToolProvider single-use consent are not changed.

## Risks, prerequisites and rollback

Full UX-288 needs existing public producer/report/physical identity, compatible corner/PDK/constraints/units and qualified evidence; the current WinUI phase cannot create them. UX-285/287 depend on published exact provenance and independent evidence. UX-289/290 need per-provider inspected runtime and approval from existing ToolProvider UI. Lack of Windows build and GUI checks prevents declaring UX16 finished.

PR stays draft and is not merged. To rollback before merge, close PR and remove its feature branch. After merge, revert only UX16 commits, keeping prior Workbench UI intact. Optionally delete user-local preferences ux16-recent-publications.v1.json and ux16-hints.v1.txt from LOCALAPPDATA/CircuitWeaveStudio; they are not evidence. Immutable HDL/HWIR/RTL/evidence and existing security/consent gates are unaffected.

## Concurrent master integration
Master advanced while UX16 was in progress from ec37538e9de4d4ad7b784d544adbebc14ca42471 to 6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c (UX00/UX01 shell). Changes were replayed onto the updated master tree in a two-parent merge commit, preserving its shell, design-system, Program UX01 smoke, load gate, and legacy views. Windows build/regression is still NotRun.
