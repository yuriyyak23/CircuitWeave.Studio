# 07 — Исполнение, зависимости и критерии закрытия

[README](README.md) · authoritative registry [v2/08](../unified-refactoring-v2/08_EXECUTION_AND_ACCEPTANCE.md) · [v2/09](../unified-refactoring-v2/09_TRACEABILITY.md).

## Proposed PR slices (not new issues or owner assignments)

| Slice | Priority / existing ID | Role responsible | Depends / deliverable | Initial state |
|---|---|---|---|---|
| F0.1 | P0 CI-03/COMPAT-02 | Studio QA/Integration, paired owners | byte fixtures + actual Windows/Linux tests | Planned |
| F0.2 | P0 PUBLISH-01/COMPAT-02 | Core owner + Integration | upstream atomic demo/schema and correct pair | Blocked external |
| F0.3 | P0 applicable CI/STATE/LIFE; P1 CI-02 release | Studio QA/host/release | baseline + actual package separately | Planned |
| F0.4 | P0 MODE-02/ACCEPT-01 | architecture/contract owners | ADR review, receipts and evidence availability | Blocked external / Planned Studio |
| F1.1 | P0 MODE-02/COMPAT-02/STATE-02 | Integration + Core/HB | approved negotiated capability and immutable context | Blocked activation; draft Planned |
| F1.2 | P0 PROJECT-01 | UIv2/providers | F1.1 + approved host; one coordinator | Planned behind gate |
| F1.3 | P0 PUBLISH-01 | Core + Integration | F1.1 + actual writer; atomic binding/loader | Blocked external |
| F1.4–5 | P0 applicable STATE/LIFE/NATIVE | UIv2/QA/providers | lifecycle and negative regressions | Planned |
| F2.1 | P0 X-CAPTURE/PROJECT-01 | HB/Core/host + UIv2 | P-01–06; fresh capture | Blocked external; wizard Planned |
| F2.2 | P0 PUBLISH-01 | Core/ToolBridge/QA | F2.1 + F1 receipt; canonical HWIR/RTL/oracle | Blocked external |
| F2.3 | P0 PUBLISH-01/S01/S03/S05 | Integration/UIv2 | F1.3/F2.2; ordinary loader | Blocked actual route |
| F2.4/F5-P | P0 NATIVE-P | native QA | real fresh P + lifecycle | Blocked |
| F3.1–2 | P1 ENG-01 | Core/HB/Integration/UIv2 | E capability, lock/replay | Blocked external |
| F3.3 | P2 DSE-01 | Core/UIv2 | actual S5/S8/metrics | Blocked; viewer work Planned |
| F3.4/F5-E | P1 ENG-01/UX1 | QA | actual E replay native | Blocked |
| F4.1–2 | P1 QUAL-01/S07/S08 | independent/deployment/target owners + Integration | approved Q scope and authority | Blocked external |
| F4.3/F5-Q | P1 QUAL-01/UX1 | independent/QA | real Q scope and native | Blocked |
| F5.4 | per mode ACCEPT-01 | release/architecture/QA | rollback and approved capability | Planned / Blocked activation |

F0.1/F0.3 and F1.4 can proceed in parallel with external F0.4/F2.1. F1.1→F1.2 and F1.3 feed F2.2→F2.3→F5-P; applicable lifecycle/security gates mandatory before launch. E and Q need shared contract + their own prerequisites; Q not dependent on DSE or global E completion. F5 is per-mode. Never wait for unrelated external owner work to improve diagnostics/read-only projections, but never activate blocked route.

## Required acceptance (existing A0–A8)

| Gate | Positive | Refusal/mutation | Applies |
|---|---|---|---|
| A0 | exact SDK build and mandatory managed tests; checkout pins | missing deps/failed suites not hidden | all |
| A1 | real negotiated mode and bound result, legacy preserved | mode/identity/version/tamper/no downgrade/promotion | all |
| A2 | actual capture/profile and exact required inputs | missing generator/ref/root/approval | all |
| A3 | actual canonical output + ordinary loader commit | raw candidate, mixed output, wrong top, partial vs complete | all |
| A4 | genuine typed stage projections and artifact scope | missing/stale/unmapped/unsupported | all |
| A5 | approved real tool/isolation/cleanup | implicit launch, hostile path/process, timeout/quota/cancel | applicable |
| A6 | native UIA actual mode flow | reentry/cancel/shutdown/stale/focus | each activated scope |
| A7 | frozen lock/replay, genuine DSE/cache only if advertised | wrong/stale lock, incompatible metrics/cache | E; other scopes if advertised |
| A8 | independent exact subject and applicable target | wrong authority/signature/scope, timeout/vacuity, report-only | Q |

P release gate for first exact GetLow: actual full-domain C# vs HWIR vs RTL comparisons and mutation detection, same-run manifest/receipt/loader/native. Partial HWIR admission separately labelled, not full acceptance. E gate: actual pre-execution lock and scoped replay; optional DSE not required for initial E. Q gate: independent scope acceptance; target qualification only for exact accepted target. All preserve CandidateOnly producer policy disposition and no fallback.

## Per-PR checklist and receipt template

Copy into implementation PR and existing traceability; fill actual facts, not planned PASS.

- [ ] Fresh Studio/Core/HB base/head/tree IDs, relevant open PR/issues, chosen scope and owner; local dirty state if applicable, otherwise NotInspected.
- [ ] Existing V2/UI/Core IDs, exact file paths, dependency decisions and compatibility versions.
- [ ] Actual requested/effective mode, run/ticket, semantic profile/execution model/target, expected pins and actual output identity.
- [ ] Positive/negative cases, commands, test host/SDK/tool identities, exit and log/receipt artifact URL + raw SHA-256/size; access/retention. Redact private source/secrets via approved export, never claim sanitized data is raw proof.
- [ ] CI exact PR/merge SHA and job/step result; build, managed test, actual producer, consumer, actual isolation, native and independent evidence separate. No PASS transfer.
- [ ] Native UIA/screenshots, actual oracle/target evidence if run; NotRun reason and owner/retry condition otherwise.
- [ ] Remaining blockers, risk and rollback verification; no unrelated policy/security relaxation.
- [ ] Review by responsible roles; record accepted scope only after all applicable gates, update v2/09 and repo STATUS/BLOCKERS without rewriting history.

Suggested receipt fields (documentation template, not a new wire schema): slice / existing ID; base+head pins; owner decision link; mode+scope; required inputs+capability; command+host+exit; evidence URL+SHA+length; positive/negative result; implementation state; gate state; accepted by/date/scope; blocker+retry; rollback result.

## Status rules

Implementation: Planned / InProgress / Implemented / Reviewed / Tested; gate: NotRun / Blocked / Passed / Failed. Refused, Unsupported, Unmapped, NotEstablished and Stale are separate actual dispositions, not synonyms. Accepted only for exact reviewed scope with all applicable evidence. Documentation PR itself establishes no implementation/test PASS and changes no mode activation. Prioritize a small reviewed PR per slice; update plan only when evidence changes. No direct master commit, no force push, no merge or external repo write without authorization.

## Parallel workstreams and file ownership

F0–F5 are work areas, not sequential authorization to edit the same files. Three gates: D (development: bounded read-only/test/disabled code may start), I (integration: merged common seam + reviewed exact-pair contracts and applicable approved host), R (release: mode-specific actual native/independent evidence). D is not I/R. Begin D in all lanes; no real launch until I and explicit run grant, no user-facing production activation until R. Existing strict path remains runnable independently.

| Lane | Exclusive production write scope (relative to src/CircuitWeave.Studio.UIv2 unless stated) | Independent D work now | Integration / handoff |
|---|---|---|---|
| BASE F0 | .github/workflows, eng/packaging, shared fixture bytes/csproj/test entrypoint registration | byte regressions, package investigation, inventory | contract owners approve shared corpus; CI and exact-head receipts |
| CONTRACT F1 | src/CircuitWeave.Studio.Integration/**, src/CircuitWeave.Studio.ToolProviders/** (repo-root paths); corresponding boundary test cases | bounded readers, common seam design, fail-closed checks | Core/HB approved transport and actual publisher/host; handoff to SHELL and mode lanes |
| SHELL F1 | Application/StudioRoot.cs, Import/, Services/, Settings/, Safety/, State/, Navigation/, Pages/ and common localization/DesignSystem | mode preference grammar, lifecycle, single UI wiring | consume CONTRACT seam; integrate typed P/E/Q actions and release decision |
| P F2 | Views/SourceWorkspacePage.cs, Views/HwirWorkspacePage.cs, Views/RtlWorkspacePage.cs, source/graph/RTL-specific projections (except E comparison files) | capture gaps, root/top, read-only diagnostics and negative cases | consumes CONTRACT/SHELL; owner-run fresh P |
| E F3 | Views/ComparisonWorkspacePage.cs, Comparison/, Source/SourceSnapshotComparison.cs, Bindings/BindingLockComparisonProjection.cs, Views/OptimizationWorkspacePage.cs and E-specific projections | lock/diff, scope and noncomparability, bounded read-only variants | actual approved E lock/replay; DSE separate |
| Q F4 | Evidence/, Views/VerificationWorkspacePage.cs, Views/PhysicalWorkspacePage.cs and Q-specific projections | typed obligation/authority/target gaps, read-only evidence | approved independent scope/receipts; target owner |
| QA F5 | tests/CircuitWeave.Studio.UIv2.NativeE2E/**; isolated native test files | scenario and UIA prep, strict/blocked-mode regression | actual per-mode native acceptance; no product fixes |

Paths are proposed ownership reservations, not blanket permission. Resolve exact file list on current tree; unassigned files (e.g. Bindings/Simulation pages, stage metrics, localization subfiles) are reserved by coordinator in advance, not free-for-all. Common localization, shell resources, shared test Main/csproj/solution/workflow and STATUS/BLOCKERS/traceability are serialized. Test cases use unique lane-specific filenames, BASE owns shared registration; CONTRACT and QA own their isolated test code except common registration. SHELL owns common UI wiring; request owner to implement cross-lane changes, no simultaneous edits. All plan files and aggregate docs are coordinator-owned; PR description/unique per-slice receipt instead of concurrent edits. No new competing registry. Owner reassignment only with explicit coordination recorded in PR/issue.

## Synchronization and DAG

- D0: inspect current master, current approved plan (including merged #200 and later reviewed refinements), other open PRs/issues, file ownership. Reserve disjoint files; BASE/CONTRACT/SHELL/P/E/Q/QA start in parallel.
- D1: CONTRACT+SHELL agree minimal typed interface with exact commit/schema/fixtures and refusal mapping, keep gate closed. P/E/Q independent projections can merge first if no pending contract dependency; QA scenario code independent.
- D2: combined managed acceptance on the exact integrated Studio revision, with registered execution of every applicable lane test and full baseline smoke. See [D2 combined acceptance](#d2-combined-acceptance). A failing D2 blocks affected I/R, not safe disjoint D-only work or repairs.
- I1: merge reviewed common seam(s) one at a time; BASE aggregates test registration, consumer PRs built against actual merged interface. Preparation can proceed in D; actual I1 execution requires D2 Passed for its applicable scope, reviewed paired contracts and an explicit run grant. Shared UI wiring one SHELL PR per request. UI capability tests do not require completed rollout.
- I-P: applicable F0/F1 + P-01–06 scoped decisions, fresh capture, real canonical HWIR/RTL, atomic loader. I-E: F0/F1 + approved E pre-execution lock and replay. I-Q: F0/F1 + approved Q required provenance/authority/target; independent of complete P/E or DSE unless a particular scope explicitly requires it.
- R-P/R-E/R-Q: QA + release owner decide independently on exact scope. Read-only work is not blocked by unrelated I/R. F5-P can finish before F3/F4. Disabled/unbound scope stays Blocked. Each merge recheck affected contract/test pins.

## D2 combined acceptance

Current sequencing and exact path ownership follow [v2/11](../unified-refactoring-v2/11_PARALLEL_EXECUTION.md) and reviewed per-slice reservations. [v2/08](../unified-refactoring-v2/08_EXECUTION_AND_ACCEPTANCE.md) remains the sole backlog; [v2/09](../unified-refactoring-v2/09_TRACEABILITY.md) records evidence and historical receipts. Restored D2 criteria do not override those refinements or authorize new routes.

D2 is a mandatory reconciliation checkpoint within Development (D), not a new execution mode, approval authority, issue registry or a replacement for existing A0–A8. Owners: BASE registers and observes tests, lane owners repair their tests/product scope, coordinator reconciles exact revisions. Native and actual producer acceptance remain separate I/R gates.

| Step | Required evidence | Owner / refusal |
|---|---|---|
| D2.0 reserve | current master/tree, open PRs/issues, lane and exact path list; identify already implemented/merged slices | coordinator + lane; duplicate path or semantic collision → handoff/defer |
| D2.1 register | explicit call from existing harness, unique named return/PASS marker for new lane runner; no double invocation within one route | BASE, with QA for opt-in native registration; absent call = Implemented / NotRun |
| D2.2 compile | exact SDK restore and build of affected production AND test projects | BASE; failed build ≠ failed assertions; no tests declared passed on compile alone |
| D2.3 execute | existing focused suites, full pure managed smoke, lifecycle, reload/security, Integration/consumer and applicable provider checks; retain named suite outcomes and final command exit | BASE + lane; partial suite PASS retained but nonzero full run = Failed |
| D2.4 wire bytes | Windows + Linux raw repository/checkout/copied fixture matrix (currently 24 + 24 + 24 + 6 = 78 measurements per OS) and both focused policy readers; compare corresponding Core/HB pins | BASE + CONTRACT; no normalization or relaxed expectation |
| D2.5 reconcile | PR-head evidence for review and post-merge exact combined master SHA/tree, relevant job/step/log URLs, explicit gate disposition, remaining blockers/retry | coordinator; PASS never transferred between SHAs; re-evaluate after each affecting merge |

Use existing repository commands and authorized Actions only; no local clone/SDK/external tools or ad hoc privileged dispatch. Native opt-in scenario registration and harness compilation are not native execution. An unrelated EXT15 distribution failure is tracked separately: it blocks the claimed packaged release, not all D-only/controlled I work on an approved host. Core/HB capture, writer, isolation and independent verification still require their own gates. D2 does not approve any P/E/Q production capability.

**Merge discipline:** no unrelated code that increases a known failing applicable baseline or disables/weakens a check. Permit scoped repair and disjoint D-only changes with explicit risk, review and affected checks; do not mark D2 Passed until the repaired combined revision passes. If two PRs independently fix the same path, stop both overlapping edits, identify one owner/PR, hand off useful additional cases with exact commit reference, and withdraw one's own redundant PR when appropriate. Do not edit or close another lane's PR unilaterally. Recheck open PR file sets immediately before publishing and after creation; a mergeable flag against master does not establish mutual compatibility between open PRs.

### D2 evidence snapshot — 2026-12-08 UTC

Studio `bcdaf3fc9712b516e9cfedb4d8ab1974c901430b`, Core `f9eb6881a101932774226d592aa07aaf305a2a83`, HB `30a230584249baeb53481a320b131bedbc1901c3`. Historical snapshot only; refresh exact current SHA for each new slice.

- [Windows full managed job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47954664518/job/147101430455): Release x64 and native harness compile, lifecycle, focused policy and consumer checks pass. Eight registered lane suites returned PASS (95+14+10+17+16+18+16+26=212 checks); full pure contract smoke fails at `ComparisonSmoke` selected-root missing RTL assertion. A0/D2 Failed, not a compilation failure. Subsequent assertions after the failure are not counted as passed.
- [Windows exact-byte job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47954664641/job/147101432213) and [Linux exact-byte job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47954664641/job/147101432275): all 78 measurements match on each OS, focused CONTRACT runner and UIv2 reader (60 checks) pass. This closes the fixture byte defect for this revision, not the combined gate.
- [EXT15 package](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47954664641/job/147101432324) separately fails on `app/createdump.exe`.
- E follow-up [#181](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/181) corrects the test fixture's RtlStatus/RtlCode mix-up. Parallel [#180](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/180) was withdrawn unmerged after overlap detection; supplemental cases handed off to #181. No production projection relaxation or PASS inferred from source. Recheck actual PR state and exact-head test results before accepting.

**Retry / exit:** use existing CI commands including `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release`, focused `--run-policy-compatibility`, ToolProviders focused/full and current Windows/Linux wire-byte jobs. Require final full managed PASS and reconcile the exact combined master with actual registered execution; if another assertion fails, retain previous evidence, assign it to its lane and repeat D2. Native UIA, fresh GetLow canonical HWIR/RTL, approved paired capability, E session-lock replay and independent Q scope remain NotRun/Blocked. No I/R grant from this documentation change.

**Post-merge integrity check (COORD):** compare approved PR changed-path blobs with actual merged master and explicitly review subsequent differences, including deleted negative tests and changes made outside merge commits. For a confirmed regression, the owning lane restores the smallest reviewed delta from fresh master, retains later valid changes, and supplies exact combined CI. A merged PR or previously passing run is not proof its change survived. Never revert a mixed-lane commit wholesale; serialize shared paths.

## GitHub-only concurrency protocol

1. Use only GitHub connector for repository read/write. No local clone, terminal, shell, Python runtime, filesystem, SDK/WinUI/EDA execution, network/external tools, secrets or privileged workflow dispatch. Read available existing authorized Actions logs, run/job/artifact metadata and exact-head checks. Build/host/native/EDA/independent gates without actual evidence: NotRun/Blocked, with reproducible commands from repo and owner handoff. Do not infer pass from source, fake test or planned workflow.
2. Before writing, fetch current master SHA/tree, all open PRs (paginate), changed filenames, relevant issues/comments and ownership claims. Check same lane/slice PR; resume only own explicitly authorized branch if applicable, otherwise create unique branch from current master. Publish planned file reservations via draft PR or coordination issue/comment when available. Reservation is advisory, not a mutex: compare again before commit and publication.
3. One small independently reviewable PR per slice, unique branch e.g. refactor/uiv2-mode-<lane>-<slice>-<unique>; only declared files. Never create a PR containing another lane's unmerged work or base on plan branch; read the approved plan at current master; never branch implementation from an unmerged docs PR. Dependent change waits for merged seam or explicit stacked PR reviewed by coordinator; no hidden dependencies. If same file (including rename source), shared contract or semantic dependency overlaps an open PR, omit/defer that file or request owner integration. No unilateral overwrite, conflict resolution, force-push, merge, or branch protection change.
4. Before updating ref, compare intended diff and open PR file sets again, check latest master and branch head. Use non-force expected-SHA ref update; if lease fails or base changes on affected paths, re-read; do not overwrite. If overlap appears after PR creation, mark conflict/blocker and notify owner, don't claim future mergeability guaranteed. Disjoint paths reduce textual conflict but not semantic conflict: rerun reviewed integration/consumer CI after shared seam merge.
5. PR body: scope/lane/slice, reserved paths, current base/head/plan SHA, dependencies and owner requests, positive/negative checks, exact CI evidence or NotRun, production gates still closed, rollback and outstanding work. Re-read PR and changed-file list after write; verify intended scope, no unintended cross-lane changes and status. Never merge automatically. Return actual PR URL and exact SHA; if nothing safe remains, report blocked with precise file/owner/dependency instead of fabricating a PR.

## Completeness review and limitations

Nine-document plan reviewed against current pinned UIv2/Integration/ToolProviders boundaries and ADR-0023. Added explicit D/I/R separation, ownership, GitHub collision checks, shared test aggregation, preference grammar, capability state and fault/restart matrix, independent E/Q preparation, per-mode native/performance/rollback work. This covers mode-activation work at task/acceptance level, not proof of implementation correctness or every future Core semantic slice. No runtime, native, actual hardware or owner approvals available merely from a documentation review. Re-review current HEADs and actual contracts before each slice.
