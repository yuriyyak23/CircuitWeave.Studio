# UX09 — implementation evidence ledger (15 November 2026)

**Initial audited master:** ec37538e9de4d4ad7b784d544adbebc14ca42471. **Updated master after concurrent UX changes:** 6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c. UX09 patch replayed preserving upstream UX00/UX01 changes.
**Scope:** src/CircuitWeave.Studio.WinUI/** only.
**State:** bounded code implementation, not accepted as a complete phase; no native Windows verification.

## Baseline and architecture

Read UX09-evidence-diagnostics.md, README.md, ARCHITECTURE_GUARDS.md, DEPENDENCY_GATES.md, BASELINE_PROBLEMS.md and AUDIT_2026-11-15.md from the baseline master. Reviewed WorkbenchContent, FormalReportPanel, VeribleLintPanel, StudioWorkbench, StudioWorkspaceSession, StudioBuildStateReader, StudioContracts, CapturedNodeSource and NativeFormalReportReader without editing upstream contracts.

Before change: the Verification tab rendered up to 30 unqualified build stages; Diagnostics used repeated cards for raw importer strings. FormalReportPanel already had explicit-selection SHA-monitored raw paging. The current Integration API exposes no independently scoped proof records, timestamps on stages or typed locations for importer diagnostics.

- VerificationProjection: pure immutable read-only UI-derived rows from the accepted workspace, build-state sidecar and inspected report references. Distinguishes Observed, Refused/Blocked, NotRun, Stale, Unknown. Does NOT parse native reports or promote return code 0 / PASS.
- VerificationDashboard: finite viewport WinUI/Reactor keyed ListView for Problems, status categories, explicit search, message and published-code clipboard copy, four trust-summary dimensions, two evidence tree groups, distinct Simulation/Formal/Equivalence/Coverage subsections, UI-only clipboard export with UNQUALIFIED/NOT AN ATTESTATION and exact evidence identity+SHA.
- Raw formal reader remains the existing monitored, paged reader, launched as a view only after explicit navigation. It is NOT an EDA tool launcher.
- Revision-bound key isolates UI filter and search state between snapshot switches. WorkbenchLoadGate, watcher cancellation and manual-vs-auto refresh remain unchanged.
- Existing Verification/Diagnostics branches remain as fallback; set WorkbenchContent.Ux09Enabled to false for immediate WinUI-only rollback.

## All phase task IDs

| Task | Code status | Evidence and blockers |
|---|---|---|
| UX-157 | Partial | Four separately labelled execution/evidence/coverage/trust states, GUI NotRun |
| UX-158 | Partial | Published stage and VerificationReport identity tree; no qualified proof scope |
| UX-159 | Partial | Explicit Simulation, Formal, Equivalence, Coverage subsections; missing upstream scoped evidence |
| UX-160 | Partial | Native keyed ListView with finite star viewport, category/search/problems-only; large Windows perf NotRun |
| UX-161 | Implemented in code | Six separate fields: severity/source/artifact/tool/code-message/actions; GUI NotRun |
| UX-162 | Blocked upstream | Generic diagnostics have no typed position+captured SHA; fail-closed helper; no inferred source jump |
| UX-163 | Partial | Stage refusals and producer assertions separated from importer text, proof status Unknown; no typed common parser/tool-failure taxonomy |
| UX-164 | Blocked upstream | Stage/artifact inspection APIs have no published timestamp |
| UX-165 | Existing behavior retained | Explicit raw formal reader, byte-monitor, exact paged text, no tool auto-launch |
| UX-166 | Implemented in code | User gesture copies exact original message or published stage status/code; clipboard Windows QA NotRun |
| UX-167 | Partial | Project, snapshot, path, inspected SHA, declared digest distinction; property/issuer/assumptions unavailable |
| UX-168 | Partial | Explicit first-40 evidence preview incomplete marker; raw reader reports offsets; huge snapshot QA NotRun |
| UX-169 | Partial | Problems-only filter and raw reader link; no typed cross-view formal-to-global problem correlation |
| UX-170 | Implemented in code | Distinct Unknown/NotRun/Unverifiable/UNQUALIFIED, completed PASS never Verified |
| UX-171 | Partial | Explicit clipboard export, UNQUALIFIED / NOT AN ATTESTATION and artifact references; not signed/file export |

Unnumbered UX09 addendum is respected only as a conservative fallback: tool receipt, producer assertion, raw observation and independent evidence remain distinct; unprovided goals, assumptions, bounds, tool identity and coverage scope are shown as Unknown. No cross-layer proof is constructed from mismatched digests, names or corners. Without typed upstream data, independent scope and exact cross-probing remain blocked outside WinUI.

## Validation ledger — no fabricated PASS

| Gate | Command / method | Result |
|---|---|---|
| Pure projection test | dotnet run --project src/CircuitWeave.Studio.WinUI/UX09.Tests/UX09.Tests.csproj -c Release | NotRun: Linux environment has no dotnet |
| WinUI release compile | dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 | NotRun: Linux, no dotnet/WinUI Windows SDK |
| Existing smoke | dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release | NotRun: no dotnet |
| Windows GUI | launch, clicks, Tab/Shift+Tab, keyboard focus, Narrator, High Contrast, 100/150/200% DPI | NotRun: no Windows host |
| Negative snapshots | no-project, partial, corrupt, stale SHA, watcher race, blocked/security refused, 100k findings | NotRun end-to-end; in-memory assertions provided |
| Screenshots, heap/p95 frame time | actual native Windows capture | NotRun: no Windows host |

**Security:** no Process.Start, file writes, execution authority, external provider configuration, snapshot mutation, inferred relations or changes outside WinUI. The clipboard contains paths and digest data ONLY after the user's explicit copy click. Existing formal file monitoring and AppContainer gates are not changed.

**Open risks:** Reactor preview.18 virtualized LazyVStack/Expander and small-window layout need actual WinUI compile/UI tests. No automatic wiring from an independently admitted formal report into the current StudioWorkspaceSession; stage sidecar is not proof. Imported diagnostics are opaque, not reliable parsing error codes. CI wiring outside WinUI is prohibited.

**Rollback:** switch the single WinUI feature flag to false (or revert this branch). Legacy Verification/Diagnostics and FormalReportPanel remain. Published manifests, HWIR, RTL, VCD, evidence and tool pins are unchanged.
