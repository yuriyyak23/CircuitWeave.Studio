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
