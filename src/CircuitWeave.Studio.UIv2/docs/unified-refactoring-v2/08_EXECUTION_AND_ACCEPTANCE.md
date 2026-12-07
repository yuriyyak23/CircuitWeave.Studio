# 08 — Реестр исполнения v2 и критерии закрытия

[README](README.md) · [traceability](09_TRACEABILITY.md). All IDs below proposed work slices, not new ADRs or created issues. Owners are roles, not assignments. Status starts Planned (available Studio work) or Blocked (missing dependency); code merged != Tested != Accepted. Existing v1 slices already merged are not repeated. Update rows on actual evidence.

| ID | Phase / priority | Owner | Dependencies / output | Start |
|---|---|---|---|---|
| V2-CI-01 | U0 / P0 | Studio + sample owner | trusted sample bytes, clean checkout integrity, full downstream regression | Implemented / Tested (historical #130); exact 5ce74ac9 Windows/Linux manifest-bound sample checkout and sample consumer Passed, not fresh producer acceptance. |
| V2-CI-02 | U0 / P0 | release owner | real candidate packaging; exact managed entry PE/CLR classifier regression | Implemented / Tested (historical selector/managed-entry tests); exact 5ce74ac9 candidate package Failed on app/createdump.exe, release owner review pending. |
| V2-CI-03 | U0 / P0 | Studio QA | fixture contract, reload generation, independent suites and CI-01/02 gates | Partial / Tested scoped #145 checkout fix: exact head Windows/Linux all 78 byte observations and focused readers Passed; #145 merge Windows managed Passed. Combined 5ce74ac9 smoke compilation Failed in P #150; 24 repository/checkout/provider rows each exact, UIv2 copies missing after failed build. P #153 repair then BASE #154 registration and exact CI; A0 Failed. |
| V2-AUD-01 | U0 / P1 | Studio architecture | complete inventory, action trace | Planned |
| V2-STATE-01 | U1 / P1 | UIv2 | retained workspace refusal/cancel semantics | Implemented / Reviewed (PR #131); merge SHA Windows managed suites Tested / Passed; explicit cancel and receipt observation follow-up implemented, changed-head CI NotRun at commit; native NotRun / Blocked V2-NATIVE-01; not Accepted |
| V2-STATE-02 | U1 / P1 | UIv2+Core | draft independent now; final run context MODE-02/PUBLISH-01 | Partial / Implemented (#137 preference grammar, #139 diagnostic request pins, #148 managed drain barrier); new isolated tests remain unregistered at 5ce74ac9. Immutable run context and consistent early UI route gate open. |
| V2-LIFE-01 | U1 / P1 | Studio+providers | throwing cancellation/reentrancy | Partial / Implemented (#148 callback/lease drain barrier and uncertainty scope); combined smoke compile Failed before runtime checks. Actual host/process drain and native NotRun; not Accepted. |
| V2-LIFE-02 | U1 / P1 | UIv2+providers | LIFE-01; dispatch/close/ownership | Partial: existing managed dispatcher/reentry tests and #148 barrier; current combined smoke compile Failed. Native shutdown, picker/approval drain and provider ownership remain NotRun. |
| V2-LIFE-03 | U1–U3 / P1 | provider+host owner | LIFE-01/02; actual scoped isolation/drain | Planned |
| V2-NATIVE-01 | U1–U3 / P1 | Windows QA | STATE/LIFE, valid fixture; native foundation | Partial / Implemented (#143/#146 isolated UIA restart, invalid preference and strict/blocked scenarios); native harness build Passed at 5ce74ac9, scenario unregistered, actual UIA NotRun. |
| V2-MODE-02 | U1 / P1 (P0 P critical path) | Core+HB+Studio | ADR approval, atomic policy binding and digest domains | Blocked; #137 strict canonical preference, #139 diagnostic request-bound pair, #147 strict reader merged; explicit P/E/Q refused, accepted effective mode NotEstablished. F1.6 proposed handoff review, wizard/ADD early gate and owner-approved binding pending. |
| V2-COMPAT-02 | U1 / P1 (P0 P critical path) | Integration+Core+HB | MODE-02, negotiated paired contract and limit corpus, authorized paired CI | Blocked; #139 request-bound diagnostic reader, #147 bounded parser/Unicode, #145 exact checkout fix merged. Scoped #145 reader CI Passed; combined smoke compile Failed; new CONTRACT runner unregistered, normative paired transport/capability/atomic binding and cross-repo parity pending. |
| V2-X-CAPTURE | U2 / P1 (P0 P critical path) | HB+Core+host | approved actual inputs, evaluated effects, confined restore/capture; assess companion dependency | Blocked; fresh Windows 2026-12-07 restore/build, SDK capture v7 and Roslyn selection are CandidateOnly evidence. Separate Linux ResearchOnly Csc read witness proves reads only for different staged inputs, not Windows consumption or parity. Generator attestation, Windows Csc source-read proof, complete SDK/import/source identity closure and accepted contract remain open (see [09](09_TRACEABILITY.md#current-8080-handoff-and-artifact-status--2026-12-07)) |
| V2-PROJECT-01 | U2 / P1 | UIv2+HB/Core | independent wizard now; actual capture X-CAPTURE+COMPAT | Partial / Planned wizard integration; #140/#150 retained source/root/artifact facts, no actual capture. Early wizard/ADD gate still open; #153 test repair, #154 registration. |
| V2-PUBLISH-01 | U3 / P1 | Integration+Core | MODE/COMPAT+X-CAPTURE+PROJECT+applicable LIFE; real P publication | Blocked; ordinary manifest loader and receipt-bound gateway path exist, but no complete GetLow publication has been accepted; raw candidate handoff is not a publication |
| V2-NATIVE-P | U3 / P1 | Windows QA+Studio | PUBLISH+applicable NATIVE-01; fresh 8080 UI | Blocked; separate native GUI gate remains `NotRun` |
| V2-S01 | U3/U4 | Source+Core | existing data now; S1/S2 for full projection | Partial / Implemented (#140 retained capture/root facts, #150 role audit); test registration pending, current smoke compile Failed; real same-run and native NotRun. |
| V2-S02 | U3–U6 | Bindings+Core | existing data now; approved intent/semantics for full | Planned |
| V2-S03 | U4–U6 | Graph+Core | existing data now; typed behavioral/time/structure projections | Partial / Implemented (#150 selected-root HWIR scope); test compile Failed at 5ce74ac9, #153 repair; CONTRACT same-verified-bytes importer review required; no fresh HWIR acceptance. |
| V2-S04 | U4–U6 | Optimization+Core | existing MLIR now; S02 and Core actual journal/schedule | Partial / Implemented (#138 read-only optimization eligibility/missing metrics); new smoke unregistered; actual journal/schedule/DSE and A4/A7 remain open. |
| V2-S05 | U3/U6 | RTL+Integration | existing RTL now; PUBLISH/exact Design Set | Partial / Implemented (#150 selected-root RTL scope/no substitution); test compile Failed, #153 repair then #154 registration; actual same-run RTL/native NotRun. |
| V2-S06 | U3–U7 | Simulation+providers | existing waveforms now; supported scenario contracts/LIFE | Planned |
| V2-S07 | U3/U7/U8 | Evidence+independent owners | existing reports now; actual V0–V7 scope | Partial / Implemented (#142 read-only obligation scope and authority gaps); new smoke unregistered; independent evidence/A8 and native NotRun/Blocked. |
| V2-S08 | U6–U8 | Physical+providers | S05 exact target and LIFE; existing experiments now | Partial / Implemented (#149 FPGA boardless/report-only scope distinction); new runner unregistered, ASIC separate D work; actual target/constraints/STA/board authority absent. |
| V2-UX1 | U1–U7 | UIv2+QA | existing shell, actual native acceptance | Planned |
| V2-UX2 | U1–U7 | UIv2+QA | existing bounds, actual benchmarks | Planned |
| V2-ENG-01 | U7 | Core+Integration+QA | MODE/COMPAT and actual E lock/replay | Blocked; #138 read-only eligibility merged, actual pre-execution lock/replay absent, new test unregistered; A7/Native NotRun. |
| V2-DSE-01 | U7 | Core+UIv2 | actual S02/S04/S5/S8 variants and metrics | Blocked; #138 missing metrics/cache/variant presentation only; no actual variants, comparable measurements or replay evidence. |
| V2-QUAL-01 | U8 | independent+target owners | applicable Q contract, actual M0/M6/M8 and target | Blocked; #142 obligation/authority gap and #149 read-only FPGA scope merged, no independent decision or target receipt. Q runners unregistered, A8/native NotRun/Blocked. |
| V2-ACCEPT-01 | U0–U8 | architecture+QA | continuous traceability; final closure only all applicable gates | Planned |

Details: CI/AUD [01](01_STABILIZATION.md); STATE/LIFE/NATIVE [02](02_STATE_AND_LIFECYCLE.md); MODE/COMPAT/CAPTURE/PROJECT/PUBLISH/NATIVE-P [03](03_POLICY_AND_PROTOTYPE.md); S01–04 [04](04_HLS_STAGES_01_04.md); S05–08 [05](05_HLS_STAGES_05_08.md); UX [06](06_UX_PERFORMANCE.md); ENG/DSE/QUAL [07](07_ENGINEERING_DSE_QUALIFICATION.md).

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
