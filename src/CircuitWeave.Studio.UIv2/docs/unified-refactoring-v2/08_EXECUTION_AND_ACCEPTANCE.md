# 08 — Реестр исполнения v2 и критерии закрытия

[README](README.md) · [traceability](09_TRACEABILITY.md). All IDs below proposed work slices, not new ADRs or created issues. Owners are roles, not assignments. Status starts Planned (available Studio work) or Blocked (missing dependency); code merged != Tested != Accepted. Existing v1 slices already merged are not repeated. Update rows on actual evidence.

| ID | Phase / priority | Owner | Dependencies / output | Start |
|---|---|---|---|---|
| V2-CI-01 | U0 / P0 | Studio + sample owner | trusted sample bytes, clean checkout integrity, full downstream regression | Implemented / current scoped sample checkout Windows/Linux and consumer Passed; no fresh producer acceptance. |
| V2-CI-02 | U0 / P0 | release owner | real candidate packaging; exact managed entry PE/CLR classifier regression | Implemented / current EXT15 actual unsigned packaging and selftest Passed (#197); clean-host installation/native/rollback NotRun/EvidenceUnavailable; release not accepted. |
| V2-CI-03 | U0 / P0 | Studio QA | fixture contract, reload generation, independent suites and CI-01/02 gates | Implemented / current Failed: CS0136 in ShellModePreferenceGrammarSmoke.cs lines 48/229, constants 150/151; exact-byte UIv2 output copies missing on both OS. Historical 5f62fca6 D2 PASS retained only there. P0 SHELL repair + BASE combined regression. |
| V2-AUD-01 | U0 / P1 | Studio architecture | complete inventory, action trace | Planned |
| V2-STATE-01 | U1 / P1 | UIv2 | retained workspace refusal/cancel semantics | Implemented / static recheck confirms retained state; current managed suite compile-blocked; native NotRun. |
| V2-STATE-02 | U1 / P1 | UIv2+Core | draft independent now; final run context MODE-02/PUBLISH-01 | Partial / typed passive diagnostics #193 implemented; current UI smoke compile-blocked. Frozen grant and no-loss nested requested mode remain open. |
| V2-LIFE-01 | U1 / P1 | Studio+providers | throwing cancellation/reentrancy | Partial / static cancellation/reentrancy protection present; current UI smoke compile-blocked; actual drain NotRun. |
| V2-LIFE-02 | U1 / P1 | UIv2+providers | LIFE-01; dispatch/close/ownership | Partial / owner drain and shutdown present; inspect dispatcher rejection; actual cleanup/native NotRun. |
| V2-LIFE-03 | U1–U3 / P1 | provider+host owner | LIFE-01/02; actual scoped isolation/drain | Planned |
| V2-NATIVE-01 | U1–U3 / P1 | Windows QA | STATE/LIFE, valid fixture; native foundation | Partial / #194 pending-picker scenario merged, current harness build Passed; actual native execution NotRun. |
| V2-MODE-02 | U1 / P1 (P0 P critical path) | Core+HB+Studio | ADR approval, atomic policy binding and digest domains | Blocked / explicit P/E/Q refused; typed passive capability implemented; 390 reader cases Passed, not grant; approved writer and no-loss context open. |
| V2-COMPAT-02 | U1 / P1 (P0 P critical path) | Integration+Core+HB | MODE-02, negotiated paired contract and limit corpus, authorized paired CI | Blocked actual pair; #199 secure read-at-use and ContractRequestBoundPolicySmoke Passed on current SHA; current complete exact-byte gate Failed; legacy matrix and paired transport open. |
| V2-X-CAPTURE | U2 / P1 (P0 P critical path) | HB+Core+host | approved actual inputs, evaluated effects, confined restore/capture; assess companion dependency | Blocked / latest 20261208T022426156Z-973800d8d93a490ab177a340ba100dd8 owner-reported CandidateOnly; raw evidence unavailable, CWHLS1017/SDK closure/provenance open. See 11. |
| V2-PROJECT-01 | U2 / P1 | UIv2+HB/Core | independent wizard now; actual capture X-CAPTURE+COMPAT | Partial / selected-root #195 present, current UI smoke blocked; actual fresh admitted capture Blocked. |
| V2-PUBLISH-01 | U3 / P1 | Integration+Core | MODE/COMPAT+X-CAPTURE+PROJECT+applicable LIFE; real P publication | Blocked / #199 synthetic receipt tests Passed; Core atomic publication assertion Failed; fresh HWIR/RTL/ordinary loader NotRun. |
| V2-NATIVE-P | U3 / P1 | Windows QA+Studio | PUBLISH+applicable NATIVE-01; fresh 8080 UI | Blocked; separate native GUI gate remains `NotRun` |
| V2-S01 | U3/U4 | Source+Core | existing data now; S1/S2 for full projection | Partial / Tested scoped P source and E source-pin suites Passed; #173 distinguishes overlay/origin; actual accepted capture open. |
| V2-S02 | U3–U6 | Bindings+Core | existing data now; approved intent/semantics for full | Partial / Tested authoring lock comparison scope/pin validation; full managed Passed, actual execution lock/semantics pending. |
| V2-S03 | U4–U6 | Graph+Core | existing data now; typed behavioral/time/structure projections | Partial / Tested #170 same verified HWIR root import and #162/#185 selected-root scope regressions; no fresh canonical HWIR. |
| V2-S04 | U4–U6 | Optimization+Core | existing MLIR now; S02 and Core actual journal/schedule | Partial / Tested #189 bounded manifest-bound MLIR preview, #176 stage artifact observations; full managed Passed. Actual journal/schedule/DSE absent. |
| V2-S05 | U3/U6 | RTL+Integration | existing RTL now; PUBLISH/exact Design Set | Partial / Tested #185 current accepted RTL preview scope, P artifact suite Passed; actual same-run RTL/native NotRun. |
| V2-S06 | U3–U7 | Simulation+providers | existing waveforms now; supported scenario contracts/LIFE | Partial / static waveform/retire workbench present; shared actual scenario contract and integration remain open. |
| V2-S07 | U3/U7/U8 | Evidence+independent owners | existing reports now; actual V0–V7 scope | Partial / Tested #166/#175 root-bound evidence and inspection scope, Q suite 18 checks Passed. Independent receipt and native remain Blocked/NotRun. |
| V2-S08 | U6–U8 | Physical+providers | S05 exact target and LIFE; existing experiments now | Partial / Tested FPGA 16 and ASIC 26 managed checks Passed. Independent target constraints/STA/board/PDK authority absent. |
| V2-UX1 | U1–U7 | UIv2+QA | existing shell, actual native acceptance | Partial / shell and viewer code present; native UX/accessibility NotRun. |
| V2-UX2 | U1–U7 | UIv2+QA | existing bounds, actual benchmarks | Partial / EXT11 bounded regression Passed; native measurements and budgets EvidenceUnavailable. |
| V2-ENG-01 | U7 | Core+Integration+QA | MODE/COMPAT and actual E lock/replay | Blocked; #176/#181 scoped comparison, #189 MLIR scope and E tests Passed on exact combined SHA. No approved pre-execution lock/replay or A7/native evidence. |
| V2-DSE-01 | U7 | Core+UIv2 | actual S02/S04/S5/S8 variants and metrics | Blocked; read-only stage and MLIR observations Tested in managed scope, no actual variants/cache/replay/comparable metrics. |
| V2-QUAL-01 | U8 | independent+target owners | applicable Q contract, actual M0/M6/M8 and target | Blocked; Q/FPGA/ASIC read-only suites Passed, independent subject/authority/target receipt absent; A8/native NotRun. |
| V2-ACCEPT-01 | U0–U8 | architecture+QA | continuous traceability; final closure only all applicable gates | Planned |

Details: CI/AUD [01](01_STABILIZATION.md); STATE/LIFE/NATIVE [02](02_STATE_AND_LIFECYCLE.md); MODE/COMPAT/CAPTURE/PROJECT/PUBLISH/NATIVE-P [03](03_POLICY_AND_PROTOTYPE.md); S01–04 [04](04_HLS_STAGES_01_04.md); S05–08 [05](05_HLS_STAGES_05_08.md); UX [06](06_UX_PERFORMANCE.md); ENG/DSE/QUAL [07](07_ENGINEERING_DSE_QUALIFICATION.md).

## Актуальный checkpoint · 2026-12-08 UTC

| Repo | master HEAD | Tree SHA |
|---|---|---|
| Studio | [82ce2f1d](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/82ce2f1da1e172cd48139954e4dbbd816c75835b) | 91f0f3acf1044eef22b5b66aea3cfd1d7e7dcaf6 |
| Core | [662e10ba](https://github.com/yuriyyak23/CircuitWeave/commit/662e10bab1e906875e990c97a6878e4a8f951711) | 18cce6251545d35b8a0ce6be222a6711ce8391c5 |
| HB | [30a23058](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/30a230584249baeb53481a320b131bedbc1901c3) | e2587a9e33ec38ce4dfe565e809dcfc0a22d220b |

D2 historical PASS on 5f62fca6 is not current acceptance. Current D2 regression recovery / I1 preparation. [Windows job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47973645490/job/147165604736): production and native harness build Passed, seven UIv2 smoke steps fail at compile (CS0136). [Linux](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47973645579/job/147165622095) / [Windows](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47973645579/job/147165622113) exact-byte gates fail at compile and missing UIv2 output copies, not evidence of changed repository fixture bytes. [CONTRACT/BASE](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47973645579/job/147165622248): ContractRequestBoundPolicySmoke and 390 Studio boundary cases Passed, not paired execution. [EXT15](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47973645579/job/147165622273) unsigned actual packaging Passed; clean-host install/native/rollback NotRun or EvidenceUnavailable. #193–199 merged as applicable; #195 selected-root projection present, #194 native pending-picker probe builds only, #199 secure receipt read-at-use tested in CONTRACT scope. No open PRs at checkpoint; reconcile open reservations before any write.

Core [atomic publication](https://github.com/yuriyyak23/CircuitWeave/actions/runs/47974435818/job/147168234351) fails assertion expecting candidateOnly build-state; actual value/root cause unverified. [P15](https://github.com/yuriyyak23/CircuitWeave/actions/runs/47974435770/job/147168234032) refuses stale HardwareManifestCodec pin. HB [inventory](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/47954759140/job/147101759250) CURRENT_SOURCE_SIZE_DRIFT; [paired preflight](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/47954759206/job/147101759616) UnprotectedMasterRef; [companion build](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/47954759206/job/147101760271) CS0234/CS0246 missing real contracts. These are upstream owner work, not permission to change upstream. Determine whether generic capture depends on companion before making it a P prerequisite.

[Core STATUS](https://github.com/yuriyyak23/CircuitWeave/blob/662e10bab1e906875e990c97a6878e4a8f951711/docs/current/STATUS.md#L1-L20) reports newer run 20261208T022426156Z-973800d8d93a490ab177a340ba100dd8 on 1616c4a6: isolated build, 9 sources/176 references/10 analyzers/19 defines, diagnostic Csc load join, GetHigh/GetValue scalar oracle 65,536 each on focused runner. Raw run manifest/load join unavailable via connector (404); owner-reported, not independently accepted. CWHLS1017, unsigned zero output, incomplete SDK closure and source/project provenance remain; canonical HWIR/RTL/publication/ordinary loader/native NotRun. ADR-0022/0023 Proposed; no P/E/Q grant. Local dirty state NotInspected.

**Current execution refinement:** [11_PARALLEL_EXECUTION](11_PARALLEL_EXECUTION.md) controls current sequencing/file reservations; prior dated sections below are historical. Other rows with historical Tested evidence remain limited to stated SHA; current UIv2 smoke compile failure blocks renewed acceptance for all affected suites. A0–A8 definitions and original criteria unchanged.

## External audit reconciliation

[10_EXTERNAL_AUDIT_REVIEW](10_EXTERNAL_AUDIT_REVIEW.md) records A-01–16 against exact current SHAs and maps all recommendations to the existing packages. A-04/05 historical defects changed after #126/#127; new actual failures in CI-02/03 require remediation. A-03/06/07/08/09/11/12 are external owner dependencies, not authorization to modify Core/HB. A-13/14 remain static risks with existing STATE/LIFE tasks. No new duplicate IDs, no change to A0–A8. P0 critical path means the first actual P route; does not downgrade mandatory safety or require independent release/qualification before unrelated P work.

## D1 handoff after merged mode slices · 2026-12-07

All seven D-only PRs #137–#143 are merged at Studio `f70d6c35737cf2e216324ed14a0d489a02f93f31`; [exact evidence and paths](09_TRACEABILITY.md#mode-activation-d1-merge-reconciliation--2026-12-07). They do not close F0/F1 or establish I/R. Continue against merged master, not the old plan branch. The existing registry remains authoritative; no additional task IDs.

- BASE: [#144](https://github.com/yuriyyak23/CircuitWeave.Studio/issues/144) owns the narrow wire-byte checkout fix; preserve raw fixtures and pins, no normalization in the reader. Register all five isolated managed tests and QA scenario in serialized BASE slices; report exact merged SHA, counts, skips and existing workflow results. EXT15 packaging remains independent.
- SHELL/CONTRACT: review #139's diagnostic-only request-bound interface; before picker/profile/export/approval/host, consistently refuse invalid or blocked explicit modes in all import actions, including specialized ADD. Preserve passive draft export and explicit LegacyStrict, no fallback. Keep coordinator guards; no proposed sidecar pair used as execution grant. Agree immutable context, capability/refusal mapping and lifecycle seam without inventing wire fields. Native negative controls require QA, not mock launch success.
- P: next independent S03/S05 read-only artifact/root/Design Set mismatch diagnostics; E: lock/diff domain gaps only on admitted facts; Q: S08 FPGA/ASIC separate read-only target scope; QA: registered strict/blocked-mode scenarios and later live scope. Each lane reserves exact paths against fresh master; no shared wiring or localization outside SHELL, registration outside BASE, or independent authority outside approved owners.

D remains permitted, I requires reviewed exact pair and actual applicable run grant, R per-mode after native/independent evidence. No owner decision inferred. 

## D1 next review / A0 recovery · 2026-12-07 UTC

Second cycle #145–#151 merged at Studio `5ce74ac934a71244258d738f93ac04767122c024`; [exact receipts](09_TRACEABILITY.md#second-cycle-d1-reconciliation--2026-12-07). #145 checkout byte fix is verified in its own scope; combined A0 now fails at P #150 test syntax, not the earlier CRLF assertion. Do not bypass tests or repeat byte normalization.

Priority: P [#153](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/153) repairs isolated test; BASE [#154](https://github.com/yuriyyak23/CircuitWeave.Studio/issues/154) registers six isolated UI runners and the CONTRACT runner in existing smoke entrypoints after applicable repair/merge, with explicit per-suite execution evidence. Native registration separate and requires disposable-account/lifecycle review. Shared CI must pass on actual combined SHA; #145 scoped PASS not transferred. EXT15 remains a release-specific blocker.

CONTRACT/SHELL review the [F1.6 action boundary checklist](../mode-activation/02_SHARED_MODE_PIPELINE.md#f16-review-checklist--d1-action-boundary-proposal-2026-12-07-utc): early wizard/ADD gate, existing coordinator guards, same verified HWIR bytes through ordinary importer, frozen intent/identity and actual approval versus diagnostic pair. This is a D-only proposal, no authority or transport change. E [#152](https://github.com/yuriyyak23/CircuitWeave.Studio/issues/152) source/binding comparison pin scope and Q ASIC separate read-only work can proceed; QA prepares registered scenarios. I/R remain Blocked, Core/HB unchanged.

## Third-cycle D1 / I1 preparation · 2026-12-07 UTC

Seven of eight #153/#155–161 PRs merged at `941236d3baff4beb627efdef00b590423f61f20e`; #153 closed **unmerged**. [Exact evidence](09_TRACEABILITY.md#third-cycle-d1-reconciliation--2026-12-07). P [#162](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/162) re-applies the isolated repair; verify actual merge and registered UI runners on exact combined SHA, not #153 historical green. BASE #159 has registered six UI runners plus CONTRACT; exact focused ToolProviders PASS is real, but UI compile prevents the remaining suites. Register `EngineeringSourcePinSmoke.Run()` and `AsicQualificationScopeSmoke.Run(Check)` in a separate serialized slice; native opt-in registration remains separate. No duplicate runner for #158.

CONTRACT #158 passive assessment merged, [actual API consumer review](../mode-activation/02_SHARED_MODE_PIPELINE.md#f16-merged-passive-api-review--i1-preparation-2026-12-07-utc) proposed for SHELL. Explicit P/E/Q remain closed, including PassiveMatchUnapproved; preserve InvalidRequestedMode if legacy omission carries policy data. SHELL early UI gate, CONTRACT same-byte importer, actual approved immutable run context/host/publisher contract remain distinct. D continues; I1 implementation preparation is not I authorization. EXT15 still separate release blocker.

## D2 managed acceptance / I1 preparation · 2026-12-08 UTC

At Studio `5f62fca6c535026a204223d5aee225a1f517373c`, [combined managed evidence](09_TRACEABILITY.md#d2-managed-pass-and-i1-handoff--2026-12-08) is Passed for the observed scope, not release or production qualification. #187 D2 now merged; #181 corrects A20 (our #180 closed unmerged). #179/#190 CONTRACT and #184 SHELL boundaries reviewed against actual source; [F1.6 handoff](../mode-activation/02_SHARED_MODE_PIPELINE.md#f16-integration-handoff-after-d2--2026-12-08-utc) records the remaining owner tasks including latent mode omission and atomic reader path/handle review. Keep all explicit routes closed. The registry rows above reflect this exact snapshot; historical D1 sections below/above retain their dates and evidence. Next priorities: SHELL + CONTRACT disjoint D-only seam consumption and read-at-use tests, owner-approved P-05 and applicable P-01–04/P-06, BASE actual EXT15 packaging repair separately, QA actual authorized native execution. Re-evaluate current HEAD after each merge. No duplicate PR or new registry.

## Execution order and parallelism

First PR V2-CI-01 (sample provenance/integrity), independent CI-02 (packaging) and STATE-01/LIFE-01 while owners resolve X-CAPTURE and MODE-02. If sample origin inaccessible, log exact Blocked and proceed CI-02/STATE/LIFE/AUD; do not block P on release packaging or unrelated Q evidence. CI-03 verifies full baseline after repairs; AUD-01/ACCEPT-01 continuous. R2 critical functional path: approved MODE-02 → COMPAT-02; X-CAPTURE in parallel → PROJECT-01 → PUBLISH-01 → NATIVE-P; actual applicable isolation/lifecycle mandatory before launch. R3/R4 independent viewer improvements on existing admitted data. E/DSE separate; Q scoped independent, no global wait for all semantics. Full scope closure retains all 22 original IDs and their acceptance criteria.

## Required acceptance matrix (original A0–A8)

| Gate | Positive evidence | Negative / refusal evidence |
|---|---|---|
| A0 build | Exact SDK restore/build, full mandatory suites and release selftest | Missing SDK/deps NotRun/Blocked; failed suite remains fail |
| A1 policy | Old strict + actual paired P/E/Q by claimed mode, atomic publication binding | Unknown/mismatch/version/tamper, no downgrade, attempted promotion |
| A2 project | Fresh actual capture, exact root/config/TFM and inputs | Missing assets/generator, wrong root, refusal/approval cancel |
| A3 handoff | Real same-run HWIR/RTL ordinary loader commit; prior retained data | Mixed/wrong top, cancel before/after, stale, HWIR-only partial |
| A4 stages | Genuine artifact and typed projection per supported stage | Missing/unknown, wrong scope, stale identity, ambiguous mapping |
| A5 tools | Real approved action + isolation/cleanup/exit/log | Zero implicit process, hostile path, timeout, quota, child, failed cleanup |
| A6 native | Actual Windows UIA, keyboard, resize, DPI, screenshots and native project-button | Rapid reload, focus, cancellation/shutdown/stale result, unsupported tool |
| A7 Engineering | Frozen replay/actual comparable variants, cache parity and measurements | Corrupt/stale lock/cache, noncomparable units/target/scope |
| A8 Qualification | Exact independently accepted authority/scope, FPGA/ASIC distinct receipts | Wrong scope/domain/signature, vacuity/timeout, report-only/no signoff |

Use exact existing test commands [01](01_STABILIZATION.md); inspect current NativeE2E usage and owner host commands before execution. No environment = NotRun with precise reason and reproducible owner instruction. Static review, build, pure/fake, real loader consumer, native UI, actual producer, actual OS isolation and independent target evidence separate. Negative cases cannot be deleted to obtain green.

## V2-ACCEPT-01 / Definition of Done

Per PR recheck all three master SHAs and open PR/issues; record actual base/head/dirty if accessible, packages and original IDs, scope and dependency owner, architecture rationale, changed files, positive+negative tests, exact commands/logs/artifact hashes, observed CI status, native screenshots/benchmarks when run, unresolved Blocked/NotRun and retry condition, rollback. Update [09](09_TRACEABILITY.md), relevant v1/strategy and current STATUS/BLOCKERS without erasing history. Separate status dimensions: Planned/InProgress/Implemented/Reviewed/Tested; gate NotRun/Blocked/Passed/Failed; Accepted only for exact reviewed scope with all applicable evidence. Refused/Unsupported/Unmapped/NotEstablished/Stale distinct. Mark dependencies accepted only on actual owner contract and paired evidence, not plan approval. Re-evaluate changed revision and affected evidence, never transfer PASS automatically.

Final closure: all v1 requirements mapped; AUD-01–07 resolved by tests/receipts or owner-approved scoped dispositions (remaining Blocked remains open, not full closure); all 22 UI-ID acceptance gates fulfilled for agreed scope, no undocumented unsupported promises. Preserve applicable legacy regressions; stable WinUI default until D-008 native decision. Review/merge only by authorized owner. Rollback disable unbound route, revert specific PR, keep immutable accepted artifacts and existing schema. No branch protection changes, no force push, no direct master edits. This docs PR itself establishes no implementation/test PASS.
