# 08 — Реестр исполнения v2 и критерии закрытия

[README](README.md) · [traceability](09_TRACEABILITY.md). All IDs below proposed work slices, not new ADRs or created issues. Owners are roles, not assignments. Status starts Planned (available Studio work) or Blocked (missing dependency); code merged != Tested != Accepted. Existing v1 slices already merged are not repeated. Update rows on actual evidence.

| ID | Phase / priority | Owner | Dependencies / output | Start |
|---|---|---|---|---|
| V2-CI-01 | U0 / P0 | Studio + sample owner | trusted sample bytes, clean checkout integrity, full downstream regression | Implemented / Tested (base #130 merged Windows and cross-OS checkout Passed) |
| V2-CI-02 | U0 / P0 | release owner | real candidate packaging; exact managed entry PE/CLR classifier regression | Implemented / Tested (base selector/managed entry/restart omission Passed; actual package Failed on createdump.exe) |
| V2-CI-03 | U0 / P0 | Studio QA | fixture contract, reload generation, independent suites and CI-01/02 gates | Implemented / Tested (base Windows all 13 suites Passed; full acceptance blocked by actual EXT15 package) |
| V2-AUD-01 | U0 / P1 | Studio architecture | complete inventory, action trace | Planned |
| V2-STATE-01 | U1 / P1 | UIv2 | retained workspace refusal/cancel semantics | Implemented / Reviewed (PR #131); merge SHA Windows managed suites Tested / Passed; explicit cancel and receipt observation follow-up implemented, changed-head CI NotRun at commit; native NotRun / Blocked V2-NATIVE-01; not Accepted |
| V2-STATE-02 | U1 / P1 | UIv2+Core | draft independent now; final run context MODE-02/PUBLISH-01 | Planned |
| V2-LIFE-01 | U1 / P1 | Studio+providers | throwing cancellation/reentrancy | Partial: managed state/service callback-failure and reentrancy smoke passed; actual provider/host drain and native acceptance remain NotRun; not Accepted |
| V2-LIFE-02 | U1 / P1 | UIv2+providers | LIFE-01; dispatch/close/ownership | Partial: managed dispatcher enqueue rejection and in-flight cancellation race covered; native dispatcher/window shutdown, picker/approval drain and provider ownership remain NotRun; not Accepted |
| V2-LIFE-03 | U1–U3 / P1 | provider+host owner | LIFE-01/02; actual scoped isolation/drain | Planned |
| V2-NATIVE-01 | U1–U3 / P1 | Windows QA | STATE/LIFE, valid fixture; native foundation | Planned |
| V2-MODE-02 | U1 / P1 (P0 P critical path) | Core+HB+Studio | ADR approval, atomic policy binding and digest domains | Blocked; UIv2 requested-mode preference v2 and coordinator forwarding implemented; focused smoke passed 1,446 checks, exit 0 (log/size/hash and v1 validation behavior in [03](03_POLICY_AND_PROTOTYPE.md)); no producer activation, effective mode remains NotEstablished |
| V2-COMPAT-02 | U1 / P1 (P0 P critical path) | Integration+Core+HB | MODE-02, negotiated paired contract and limit corpus, authorized paired CI | Blocked; seven shared result refusals, five shared session refusals, and six byte-identical session/result boundary vectors pass in Core/HB/Studio readers; normative contract, full version/capability matrix and authorized paired CI remain open |
| V2-X-CAPTURE | U2 / P1 (P0 P critical path) | HB+Core+host | approved actual inputs, evaluated effects, confined restore/capture; assess companion dependency | Blocked; fresh Windows 2026-12-07 restore/build, SDK capture v7 and Roslyn selection are CandidateOnly evidence. Separate Linux ResearchOnly Csc read witness proves reads only for different staged inputs, not Windows consumption or parity. Generator attestation, Windows Csc source-read proof, complete SDK/import/source identity closure and accepted contract remain open (see [09](09_TRACEABILITY.md#current-8080-handoff-and-artifact-status--2026-12-07)) |
| V2-PROJECT-01 | U2 / P1 | UIv2+HB/Core | independent wizard now; actual capture X-CAPTURE+COMPAT | Planned |
| V2-PUBLISH-01 | U3 / P1 | Integration+Core | MODE/COMPAT+X-CAPTURE+PROJECT+applicable LIFE; real P publication | Blocked; ordinary manifest loader and receipt-bound gateway path exist, but no complete GetLow publication has been accepted; raw candidate handoff is not a publication |
| V2-NATIVE-P | U3 / P1 | Windows QA+Studio | PUBLISH+applicable NATIVE-01; fresh 8080 UI | Blocked; separate native GUI gate remains `NotRun` |
| V2-S01 | U3/U4 | Source+Core | existing data now; S1/S2 for full projection | Planned |
| V2-S02 | U3–U6 | Bindings+Core | existing data now; approved intent/semantics for full | Planned |
| V2-S03 | U4–U6 | Graph+Core | existing data now; typed behavioral/time/structure projections | Planned |
| V2-S04 | U4–U6 | Optimization+Core | existing MLIR now; S02 and Core actual journal/schedule | Planned |
| V2-S05 | U3/U6 | RTL+Integration | existing RTL now; PUBLISH/exact Design Set | Planned |
| V2-S06 | U3–U7 | Simulation+providers | existing waveforms now; supported scenario contracts/LIFE | Planned |
| V2-S07 | U3/U7/U8 | Evidence+independent owners | existing reports now; actual V0–V7 scope | Planned |
| V2-S08 | U6–U8 | Physical+providers | S05 exact target and LIFE; existing experiments now | Planned |
| V2-UX1 | U1–U7 | UIv2+QA | existing shell, actual native acceptance | Planned |
| V2-UX2 | U1–U7 | UIv2+QA | existing bounds, actual benchmarks | Planned |
| V2-ENG-01 | U7 | Core+Integration+QA | MODE/COMPAT and actual E lock/replay | Blocked |
| V2-DSE-01 | U7 | Core+UIv2 | actual S02/S04/S5/S8 variants and metrics | Blocked |
| V2-QUAL-01 | U8 | independent+target owners | applicable Q contract, actual M0/M6/M8 and target | Blocked |
| V2-ACCEPT-01 | U0–U8 | architecture+QA | continuous traceability; final closure only all applicable gates | Planned |

Details: CI/AUD [01](01_STABILIZATION.md); STATE/LIFE/NATIVE [02](02_STATE_AND_LIFECYCLE.md); MODE/COMPAT/CAPTURE/PROJECT/PUBLISH/NATIVE-P [03](03_POLICY_AND_PROTOTYPE.md); S01–04 [04](04_HLS_STAGES_01_04.md); S05–08 [05](05_HLS_STAGES_05_08.md); UX [06](06_UX_PERFORMANCE.md); ENG/DSE/QUAL [07](07_ENGINEERING_DSE_QUALIFICATION.md).

## External audit reconciliation

[10_EXTERNAL_AUDIT_REVIEW](10_EXTERNAL_AUDIT_REVIEW.md) records A-01–16 against exact current SHAs and maps all recommendations to the existing packages. A-04/05 historical defects changed after #126/#127; new actual failures in CI-02/03 require remediation. A-03/06/07/08/09/11/12 are external owner dependencies, not authorization to modify Core/HB. A-13/14 remain static risks with existing STATE/LIFE tasks. No new duplicate IDs, no change to A0–A8. P0 critical path means the first actual P route; does not downgrade mandatory safety or require independent release/qualification before unrelated P work.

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
