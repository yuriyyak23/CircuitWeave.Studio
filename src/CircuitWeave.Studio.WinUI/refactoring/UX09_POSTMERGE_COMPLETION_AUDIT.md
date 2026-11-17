# UX09 — post-merge completion audit (2026-11-15)

Original UX09 PR #8 was merged as 54d88a851a8c7cf8152e21392c897cc4fc7aa066.
Concurrent UX09 follow-up PR #36 was merged as 824e28f385fe7ac7138ca5e60016124feaa2d37d.
This follow-up targets audited master 2838b171e4f3892089c6bbaa75fc355ee504b094. Changes remain strictly within src/CircuitWeave.Studio.WinUI/**.

## Normative references and baseline

Reviewed UX09-evidence-diagnostics.md, README.md, ARCHITECTURE_GUARDS.md,
DEPENDENCY_GATES.md, BASELINE_PROBLEMS.md (P-05/P-16), AUDIT_2026-11-15.md.
Read-only upstream contracts inspected: StudioWorkspaceSession, StudioBuildStateReader,
StudioContracts, CapturedNodeSource, LanguageDiagnosticContracts, NativeFormalReportReader,
VeribleLint. No changes to compiler, ToolProviders, Integration, Contracts, waveforms or CI.

Original PR #8 incorrectly implied NotRun from missing build-state. Merged #36
corrected this to Unknown / NoArtifact, added exact bound to the active HWIR SHA,
bounded Problems preview (2048), paged evidence tree, raw message retention
and negative in-memory tests. This follow-up enforces valid captured-source SHA
rather than null-vs-null equality, limits Verible local search to 4096 findings
(marking omitted records INCOMPLETE), prevents copying empty diagnostic codes,
bounds UIA message length, and catches invalid/blocked clipboard text.
Existing source recheck, native report reader and tool consent are untouched.

## All UX09 IDs: status and evidence

| UX-ID | Status | Evidence / blocker |
|---|---|---|
| UX-157 | Code implemented; Windows QA NotRun | Separate execution, evidence, coverage and trust |
| UX-158 | Partial | Paged source-stage / inspected-report identity tree; no independently qualified proof graph |
| UX-159 | Partial | Distinct Simulation/Formal/Equivalence/Coverage, qualified scope unavailable upstream |
| UX-160 | Code implemented; performance NotRun | Finite viewport LazyVStack, filtered preview capped at 2048 |
| UX-161 | Code implemented; Windows QA NotRun | Severity, source, artifact, tool and message fields |
| UX-162 | Partial / upstream blocked | Exact SHA/bridge/coordinate guard; generic importer diagnostics have no typed source positions; Verible uses captured SHA recheck |
| UX-163 | Partial | Producer refusal/notRun/opaque imports, stale and identity mismatch distinct; no universal typed failure taxonomy |
| UX-164 | Blocked upstream | Stage/artifact models have no published timestamp; chronology Unknown |
| UX-165 | Existing feature preserved | Unchanged captured native text, paging offsets and current-file monitor |
| UX-166 | Code implemented; clipboard QA NotRun | Exact Verible code/message, formal reason, Problems code/message |
| UX-167 | Partial | Project/snapshot, inspected SHA, manifest digest match; issuer/goal/bounds absent |
| UX-168 | Code implemented; Windows QA NotRun | INCOMPLETE labels, bounded previews, raw paging, truncated summary references |
| UX-169 | Partial | Problems-only and explicit full raw formal reader; formal-local findings not linked to workspace |
| UX-170 | Code implemented; Windows QA NotRun | Unknown/NoArtifact/NotRun/Unverifiable/UNQUALIFIED no invented PASS |
| UX-171 | Partial | Explicit clipboard UNQUALIFIED summary with real path/digests; not a signed/file attestation |

No tool receipt, producer assertion or raw PASS is interpreted as independent
RTL verification. Published source/RTL/physical relationships require exact
identity, digest and qualified scope. Cross-layer proof and timestamp chronology
are blocked outside WinUI when producers do not supply them.

## Actual validation

PASS (static repository inspection): 6 changed files only under WinUI,
pinned Microsoft.UI.Reactor 0.1.0-preview.18 and WinAppSDK 2.6.6-experimental
unchanged, old WorkbenchContent.Ux09Enabled fallback retained, no new Process.Start,
file writes, importer/executor/authority or consent bypass.

NotRun (container lacks dotnet and Windows host):
- dotnet run --project src/CircuitWeave.Studio.WinUI/UX09.Tests/UX09.Tests.csproj -c Release
- dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
- dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
- Windows click-through, blank/corrupt/stale/large snapshots, native raw report,
  clipboard, keyboard/UIA/Narrator, High Contrast, 100-200% DPI, p95/RSS.
No screenshots or EDA execution claimed. These are merge acceptance blockers.

## Rollback and external prerequisites

Revert this follow-up to restore the already merged #36 behavior. For older
Verification/Diagnostics fallback switch WorkbenchContent.Ux09Enabled=false.
Neither path mutates published evidence or HDL/HWIR/RTL. Upstream production
of typed proof scope, timestamps and source coordinates is outside UX09 scope.
