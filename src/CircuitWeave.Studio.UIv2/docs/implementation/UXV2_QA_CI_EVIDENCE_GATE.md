# UXV2-QA P1 · CI evidence gate (Draft PR increment)

**Baseline:** master `9eb44128f424d20407b4cd28d3354aa823e598ab`, 18 November 2026.
**Scope:** `UIv2/Qa/CiEvidenceGate.cs` + existing portable UIv2 Smoke + phase documentation. **Status:** source change; smoke **NotRun** pending actual executed Windows/.NET 11 CI. This is not native QA acceptance.

## Exact old → new wiring (no duplicate UI)

| Legacy functional reference | UIv2 target / disposition |
|---|---|
| WinUI `Components/Ux18QaLab` + UX18 test-only fixtures | **Not copied**. UIv2 `Qa/ScenarioCatalog` is the scenario inventory; `CiEvidenceGate` is an isolated, developer-only CI observation classifier, **not** a QA Lab page |
| `Ux13Projection`, `Ux13ViewportProbe`, `Ux13VirtualizedPanel` | `Performance/ViewportBudget` remains the presentation cap; native realized rows/latency cannot be inferred from a source-only smoke |
| `Qa/Invoke-Ux18WindowsQa.ps1` | Reference for separate, operator-driven Windows instrumentation; no legacy WinUI PID/automation selectors are valid for UIv2 by default |
| `Qa/Get-Ux18CaptureMatrix.ps1`, `Compare-Ux18Screenshots.ps1` | Deferred operator-only captures + explicit reviewed baseline; never auto-promote PNG presence to PASS |
| `UX18_REGRESSION_CHECKLIST.md` | Deferred release acceptance checklist below; not a build prerequisite for Draft PR |

**Wiring:** no new menu, route, page, picker, props, DI, profile or runtime state; `Application/StudioRoot` and existing read-only `ReadOnlyProjectGateway → StudioWorkspaceLoader → StudioWorkspaceSession` untouched. UIv2 SDK-style project includes the new `Qa/` file automatically; the existing `tests/CircuitWeave.Studio.UIv2.Smoke.csproj` links it by source. One targeted synthetic assertion in Smoke exercises the classifier. No external runner, process launch, registry, parser or new project reference.

## CI truth table / how to report

Use **actual** GitHub run/job conclusion, `build` job steps and accessible job logs. `CiEvidenceGate.Assess(jobConclusion, observedSteps, jobLogsReadable)` is a deterministic **report helper**, not a GitHub client. Input has to come from observed records, never fabricated defaults.

| Observation | Build | Smoke | Overall |
|---|---|---|---|
| No completed run/conclusion | NotRun | NotRun | NotRun |
| Job says `failure` but no steps, or logs unavailable | InfrastructureUnknown | InfrastructureUnknown | InfrastructureUnknown |
| Actual `Build UIv2 Release x64` failed, `Pure contract smoke` skipped | Fail | NotRun | Fail |
| Both named steps actually succeeded, readable job logs, job `success` | Pass | Pass | Pass |
| Job `success`, build succeeded but smoke missing/skipped | Pass | NotRun | InfrastructureUnknown |

Report the GitHub workflow conclusion separately from interpreted test results. The classifier does not read/verify logs and cannot establish native UIA acceptance. Inspect actual step records and logs before populating the report. Ambiguous/duplicate named steps cannot count as PASS.

**Observed historical runs at audit time:**
- [UIv2 #44199854545](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44199854545), `failure`; job `134450845426`: **zero steps**, job logs unavailable (404) → **Infrastructure/Unknown**, not compiler FAIL.
- [UIv2 #44196216267](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44196216267), `failure`; job `134438241976`: **zero steps**, logs unavailable (404) → **Infrastructure/Unknown**.
- New PR build + smoke: **NotRun** until a new GitHub Actions run actually executes steps. No local Windows/.NET 11 environment asserted.

## Minimal manual scenarios (deferred, 1 happy + 1 negative)

1. **Happy, NotRun:** on suitable Windows host, user explicitly selects a *real* accepted `studio.project.json` via existing File/Open or `Ctrl+O`. Verify Overview + active stage tab and exact admitted project/revision/artifactId/SHA/byteLength; stage data stays StructuralOnly/Unqualified unless independent evidence exists. Check zero unsolicited EDA processes.
2. **Negative, NotRun:** cancel picker or select publication with wrong SHA/byteLength after an accepted project. Ensure no new snapshot or stale selection is admitted, explain refused/blocked state, previous valid snapshot retained, and zero EDA launches.

Smoke only checks a **TEST-ONLY** report truth table: a step-less GitHub failure or skipped smoke cannot be relabeled PASS. This is not a real CI run or a verified test execution.

## One shared deferred native Windows acceptance gate

Record Windows version/build, UIv2 binary SHA, actual runner/SDK, capture time, accepted project/revision, GPU/theme/text scale, and per-case status **PASS / FAIL / NotRun / InfrastructureUnknown** with links to logs/captures. Only claim PASS after observation:

- Window 1366×768 and 1440×900; DPI 100%, 125%, 150%, 200%; Light/Dark and real OS High Contrast.
- Keyboard tab/focus and MenuBar/TabView navigation (including Ctrl+Tab, Ctrl+W, Ctrl+P, Esc); UIA names/relationships, Narrator, real native file-picker cancellation.
- Negative wrong digest/stale accepted revision; no silent cross-project or source/RTL/evidence link, no unapproved EDA child process.
- Perf view: **TEST-ONLY** planned bounded synthetic tiers 0 / 100 / 10,000 rows. `ViewportBudget` is not proof of recycling; measure actual realized controls, p50/p95 input-to-paint and memory on Windows separately. No synthetic hardware or producer-proof labels.
- Screenshot comparison only on compatible real environment fingerprint with explicit privacy-reviewed baseline, user-authorized capture; missing screenshot means NotRun, captured-unreviewed is not PASS.

**Blocked/deferred:** native GUI/UIA/Narrator/DPI screenshots, real producer fixtures, frame-to-paint measurements and EDA process observation. No Windows-native proof was obtained in this PR. The release owner can execute the common gate later; it is **not** a condition for creating this Draft PR.

**Other phase boundaries:** no production page rewrite, no untrusted JSON reader, no new parser/resolver/ToolBridge/verifier. A producer-reported PASS/Unqualified never becomes Verified through this QA helper.
