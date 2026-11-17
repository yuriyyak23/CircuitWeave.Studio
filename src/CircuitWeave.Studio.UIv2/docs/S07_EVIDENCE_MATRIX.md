# S07 — Verification & Evidence: read-only matrix slice

> **Stage II update (2026-11-17):** An additive bounded report-inspection
> workbench, searchable/sortable matrix and exact SHA identity-only comparison
> are implemented on the S07-B feature branch. See
> [S07 Workbench II ledger](S07_EVIDENCE_WORKBENCH_II.md) for actual code,
> limitations and NotRun gates. This document preserves the historical S07-A
> baseline; its "follow-up S07-B" entries describe the original PR, not a
> remaining open task after the Stage II implementation. Independent evidence
> admission, parsed witnesses and exact mismatch routing remain blocked.

**Branch scope:** `CircuitWeave.Studio` only; UIv2 and its headless smoke.
**Evidence authority:** CircuitWeave.Verification / CircuitWeave.Orchestration, never this viewer.
**Baseline:** `master` at `e5ac195dfe072e3af20bf03bbb8eeae76eb53e36` (2026-11-17).
This document records *implemented code paths*, not native QA certification.

## Source inventory and actual contracts

- `StudioWorkspaceLoader` provides an accepted, captured `StudioWorkspaceSession`.
- `StudioArtifactInspection` exposes manifest artifact identity, declared SHA-256,
  inspected SHA-256, size and `HasDeclaredDigest`.
- `FormalRunCandidateReader` supports bounded `cwstudio.formal-run-candidate/v1`
  receipts (`sby`, `eqy`, `mcy`): checks manifest-bound receipt/report/RTL/witness
  references, report tool/scope, and some unindexed build-state fields.
- `StudioFormalRunCandidate` exposes tool/version/proofScopeId/claimedStatus,
  receipt SHA, report ID/SHA and witness count. **It does not expose property IDs,
  assumptions, target digest, clock/mode, independent verifier attestation or
  witnessed timestamp/sample relation to UIv2.**
- `StudioPublishedBuildState` is an **unindexed, producer-declared sidecar**;
  its source/HWIR/lock/toolchain fields are provenance hints, not independently
  verified evidence.
- Legacy `VerificationProjection` and `VerificationDashboard` retain their
  existing bounded report/diagnostic and formal handoff features; this slice
  does **not** replace or remove them.
- UIv2's prior `VerificationWorkspacePage` listed up to 50 raw report IDs,
  with `UNQUALIFIED` and no matrix.

## Implemented S07-A vertical slice

`EvidenceMatrixProjector.Build(session, revision, stale)` only projects the
accepted session. It never opens files, parses JSON, derives PASS, launches a
tool, publishes a report or creates a verification authority.

- Rows distinguish formal **producer-declared** scope from opaque standalone
  reports (whose claim, method and scope are unknown). Physical OpenSTA/OpenROAD
  media-types are not reclassified as formal proof.
- Matrix columns: claim/property, scope, method, producer report, independent
  evidence, status, reason, artifact IDs. Filters for
  All/Golden-vs-RTL/Formal/Coverage/Equivalence and
  All/NotRun/Blocked/Failed/Unqualified/Qualified.
- A formal receipt's `PASS` or exit code is shown as a **producer claim**;
  it cannot generate `Qualified`. An independent gate is **absent from this
  accepted session contract**. Empty Qualified filters are intentional.
- Integrity mismatch, missing/ambiguous report/receipt or wrong SHA/size is
  `Blocked` and cannot be selected. Valid bytes without independent scope are
  `Unqualified`; no report is `NotRun`. Stale selection is explicitly invalid.
- `EvidenceRowIdentity` captures project ID, accepted UI revision, artifact ID,
  exact SHA and view kind; selection is revalidated against the current session.
- Inspector shows the available SHA IDs, producer tool/target metadata,
  unknown Golden/RTL/assumption/coverage/verifier fields and precise reason.
  Unknown is never silently replaced by success.
- Counterexample/witness count is only a producer summary. Without an
  independently admitted timestamp/sample relation it remains `Unmapped`;
  no VCD/Source/RTL/Retire navigation is offered.
- UI renders a bounded preview of at most 128 rows, explicitly reporting
  incomplete previews. No report parser runs in the Reactor render path.
- Existing shell, MenuBar, TabView, Explorer, global Inspector, Output, status
  bar and older Studio application are retained. S07 uses its own contextual
  evidence inspector; global Inspector integration remains a follow-up.

## Verification and reproduction

The headless smoke project links `EvidenceMatrixProjector.cs` and references
the existing Studio Contracts + Integration projects. Synthetic **TEST ONLY**
fixtures exercise producer PASS without independent verifier, absent Golden/RTL,
missing assumptions/coverage, a bounded formal scope, stale revision, wrong
SHA, wrong size, missing receipt, target/clock/mode uncertainty, opaque or
truncated report, missing project/report, absent exact trace mapping and
bounded report projection.

Run on an approved Windows x64 machine with SDK `11.0.100` (pinned in
`global.json`) and Windows App SDK dependency:

```powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
```

**Execution status for this contribution:** commands **NotRun** in the authoring
environment (no .NET SDK/Windows WinUI runner). All runtime PASS claims must
come from subsequent CI/Windows executions, not source review. Windows screenshots,
1440×900 and 1366×768 layout, theme/High Contrast, DPI 100/125/150/200%,
keyboard focus, UI Automation, Narrator, large-dataset p95 and external-tool
zero-process instrumentation are **NotRun**. No hardware equivalence, formal
proof or EDA execution took place.

**GitHub CI observation 2026-11-17:** the [UIv2 Windows run](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44101462701)
and [External-tools no-EDA run](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44101462969)
reported workflow **FAIL**, but both jobs had no assigned runner, zero
steps and no retrievable logs (BlobNotFound). The observed infrastructure
failure is a **Blocked/NotRun compile and smoke**, *not* a compiler or test
assertion failure. The underlying Actions scheduling/billing/permissions
cause is unknown and requires investigation before merging.

## Follow-up slices (separate from this PR)

1. **S07-B UI:** reuse existing strict bounded formal report/witness reader
   through a revision-bound, explicit **read-only** report pane; preserve
   existing Studio report fallback. Test native truncation and malformed logs.
2. **Core producer contract — separate, not authorized here:** versioned,
   independently accepted evidence DTO with claim/property IDs, exact
   Golden/source/HWIR/RTL/target/clock/mode/lock/toolchain digests, assumption
   set, coverage/bounds, verifier identity and signature/attestation, proof
   type (bounded vs unbounded) and witnessed relation. CircuitWeave owner must
   validate and publish it; UIv2 cannot self-qualify.
3. **S07-C UI after producer admission:** project independently qualified
   records strictly as read-only pass-through and expose full scope/inputs.
4. **S07-D UI after exact mapping:** add Source/RTL/Retire/VCD drill-down only
   with published artifact/digest + timebase + sample relationships; otherwise
   keep `Unmapped`.
5. **S07-E Windows QA:** native screenshot comparisons, focus, UIA/Narrator,
   High Contrast, DPI, cancel/stale races, large-data profiling, p95 on named
   Windows host and zero unsolicited EDA processes. Fix any observed regressions
   before release.
6. **Security:** SBY/EQY/MCY remain passive readers. Actual runs require a
   separate approved ToolBridge/host isolation/security review. Slang/Yosys
   source execution stays blocked pending isolation evidence.

**No completion claims:** matrix viewing is not hardware verification. The
original WinUI app and its existing formal handoff remain available.
