# S07-B / Verification workbench II — implementation and evidence ledger

Baseline: `yuriyyak23/CircuitWeave.Studio` `master` commit
`ee0f999c6f9a449fb2e30d9985c6a9fd9a938757` (2026-11-17).
Scope: **Studio only**, no CircuitWeave/Core changes. Original WinUI remains intact.

## Source and trust inventory (verified master)

| Component | Actual data / responsibility | Reuse decision |
|---|---|---|
| `StudioWorkspaceLoader`, `StudioWorkspaceSession` | Accepted `ProjectPath`, `Project`, `Artifacts`, `BuildState`, `FormalRunCandidates`, traces; byte-pinned private snapshot | Reuse unchanged; sole publication admission |
| `StudioArtifactInspection` | `Artifact`, `AbsolutePath`, `ActualSha256`, `HasDeclaredDigest`, `ActualSize` | Reuse unchanged; exact byte identity, **not** proof |
| `FormalRunCandidateReader` | `cwstudio.formal-run-candidate/v1`: validates receipt/report/RTL and witness pins; emits tool/version, scope ID, claimed status, report ID/SHA and witness **count** | Reuse trusted summary; do not reinterpret receipt PASS |
| `StudioFormalReportArtifactSelection` | Old WinUI revision-bound candidate report handoff | Reuse validation pattern; UIv2 needs its own session-bound explicit selector |
| `NativeFormalFileCapture` | No-link canonical path capture, at most 256 KiB per file, rechecks SHA and current bytes; paged UTF-8 text | Reuse **unchanged** via project reference; no new ad-hoc filesystem reader |
| `NativeFormalReportReader` | Read-only SBY/EQY/MCY observation with `FormalReportState` at most Unqualified/Blocked/Failed | Reuse via `InspectWithoutScope`; scope intentionally absent |
| `VerificationProjection`, `VerificationDashboard` | Bounded unqualified Problems/stage/report read-only summaries | Adapt semantics, not execution/navigation shell |
| `FormalReportPanel`, `FormalReportFileSelection` | Explicit picker + read-only report capture, optional monitor | Reuse bounded capture only; reject UI-specific picker, executor/tool handoff |
| `TraceabilityProjection` | Exact published map pattern, no name-based relation | Adapt identity invariant, not implicit VCD cross-probe |
| `EvidenceMatrixProjector` | ≤128 preview rows, independent qualified gate absent | Preserve; do not infer claim or PASS from text |

**Present**: exact project/revision/manifest artifact ID, SHA-256, byte size,
candidate `proofScopeId`, `toolId`, `toolVersion`, `claimedStatus`, `witnessCount`,
unindexed producer build-state digests. **Missing from accepted session**:
independent verifier attestation, per-property claim identities, admitted assumptions,
proof bound/clock/mode, Golden/RTL exact relation, complete coverage, parsed witness
steps/values and sample/timebase mapping. A candidate receipt's internal
`propertyIds`/`assumptionIds` are **not** exported by `StudioFormalRunCandidate`;
UIv2 must not parse arbitrary receipt JSON to invent authority.

## Changes and operator tasks

- `Evidence/EvidenceTableProjection.cs`: bounded 14-row search, sorting, method/status
  filters, exact digest-based comparison; no same-name property equality.
- `Evidence/EvidenceReportReader.cs`: explicit loader-session/revision/manifest-pinned
  report read with path, kind, digest, size, current-byte and cancellation checks,
  using the original `NativeFormalFileCapture`/`NativeFormalReportReader`.
- `Views/VerificationWorkspacePage.cs`: native full-height matrix, inspector,
  report text pages, diagnostics summary, baseline comparison, readable blocked/stale
  notices, keyboard-focusable real controls with automation names. No second shell.
- Both UIv2 and headless smoke project reference the existing EvidenceExplorer.
- `tests/.../EvidenceS07Smoke.cs`: test-only report file, mutated bytes,
  wrong SHA/size/revision/path, duplicate identity, invalid page, cancellation,
  producer PASS, search and comparison.

Operator tasks: open validated publication; search/filter/sort claimed reports;
select by exact SHA; explicitly read one bounded report; inspect actual text
and observed diagnostics; page; pin identity baseline and compare later publication.
All report display is **UNQUALIFIED**, never certification. Witness selection and
VCD jump are visibly Unmapped rather than guesses.

## Upstream producer-owned contract proposal (NOT implemented in Studio)

Propose versioned `cwstudio.independent-evidence/v1` admitted by Core:
`projectId`, `publicationRevision`, `verifierId`, `verifierBinarySha256`,
`verifierVersion`, `verificationRunId`, `reportArtifactId`, `reportSha256`,
`toolchainSha256`, `lockSha256`, `targetIdentityDigest`, `clockId`,
`mode`, `propertySetDigest`, `proofKind` (bounded/unbounded),
`proofBound` when bounded, `assumptionSetDigest`,
`oracleArtifactId`/`goldenSha256`, `rtlArtifactId`/`rtlSha256`,
per-property `claimId`/`propertyId`/`status`/`coverage` and explicit
independent verdict/admission statement with provenance of acceptance.
For a failed sample add typed `witnessArtifactId`/`witnessSha256`,
`propertyId`, `cycle`/`timestamp`/`timebase`, `sampleId`, RTL signal ID
and witnessed expected/actual retire values. Publication must validate both
endpoints, source identity, uniqueness, digests, membership, witness values,
partial/truncated/contradictory outcomes, stale lock and verifier independence.
Only **Core** may derive Qualified; UI pass-through separately reviewed afterward.
Do not create a `Qualified` button, local JSON parser or fictional sample route.

## Per-task disposition (no overall Done claim)

| Task | Status | Evidence / blocker |
|---|---|---|
| 1 Trust inventory | **Completed** | Current contract and reader inventory above |
| 2 Evidence table 2.0 | **Partial** | Search/sort/pages, bounded 128-row preview; true per-property rows unavailable |
| 3 Formal report reader | **Partial** | SHA/size-pinned explicit text pages, strict native summary; witness not typed |
| 4 Assumptions and scope | **Blocked** | Only candidate scope/tool metadata; independent assumptions/bounds unavailable |
| 5 Counterexample viewer | **Blocked** | No accepted parsed steps/values or witness selection ID |
| 6 Independent admission | **Blocked** | No versioned independently admitted Core contract |
| 7 First mismatch | **Blocked** | No exact Golden/retire/RTL/timebase sample relation |
| 8 Legacy reuse | **Partial** | Native bounded reader reused unchanged; no legacy executor |
| 9 Snapshot compare | **Partial** | Exact digest identity summary; no per-property semantic diff |
| 10 QA & accessibility | **Partial / NotRun** | Headless negative fixtures added; native GUI/UIA/bench not executed |

## Reproduction and quality ledger

Run on Windows 11 x64, pinned SDK from `global.json`:

```powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
```

- **Build: NotRun** — authoring environment has no dotnet CLI.
- **Smoke: NotRun** — test cases are code additions, not reported PASS.
- **Windows GUI: NotRun** — genuine accepted HybridCPU sample, screenshots before/after,
  keyboard, UIA/Narrator, Light/Dark/High Contrast, DPI 100/125/150/200 and both
  1366×768 and 1440×900 require Windows runner.
- **Performance: NotRun** — no measured p95, memory or UI-thread latency.
- **Security/Tool: Partial code inspection / runtime NotRun** — no process/ToolBridge
  code introduced; external EDA zero-process instrumentation not executed.
- **Evidence: Blocked** — no independently qualified producer result published.
- **Regressions: NotRun** — WinUI/consumer regression suites not executed.
- Earlier GitHub Actions runs [44101462701](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44101462701)
  and [44101462969](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44101462969)
  reported failure before job steps with unavailable logs; not compiler diagnostics.

### Native acceptance operator checklist (NotRun)

1. Open accepted HybridCPU publication, S07 visible without fabricated PASS;
   refused reopen retains prior snapshot and explicitly disables stale report.
2. Search/sort/filter and traverse report pages with keyboard/UIA/Narrator;
   check long claims at both viewport resolutions and DPI settings.
3. Mutate bytes after selection; demand Blocked, no text/identity leakage.
4. Pin baseline, refresh to different revision: changed digest unmatched.
5. In parallel instrumentation record process launches: zero unsolicited SBY/EQY/MCY;
   record p95 action response, UI thread frame latency, peak process memory.
6. Screenshot Matrix/Report/Compare before and after on native light/dark/high contrast.

**Do not merge until compilation, smoke, native QA, security instrumentation and
independent producer dependencies are explicitly dispositioned.**
