# 09 — Живая матрица остатка и доказательств

[original traceability](../unified-refactoring/08_TRACEABILITY.md) · [original 07](../unified-refactoring/07_EXECUTION_AND_ACCEPTANCE.md) · [v2 register](08_EXECUTION_AND_ACCEPTANCE.md) · [baseline](00_BASELINE_AND_FINDINGS.md). Exactly 22 original UI IDs (UI-UX1/UX2 separate). Status at baseline: Advanced/Partial/Blocked describe progress only, not acceptance. Baseline tests [Windows](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47587712982) and [external](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47587713099) are scoped to aabf3a15aee6fe1f6211cf2b94606d1410917ff8.

| Original | Baseline implementation/evidence | Remaining v2 work / mandatory gate | Full acceptance |
|---|---|---|---|
| UI-AUD | PR #117 targeted inventory; v1 00 | CI-01/02/03, AUD-01, ACCEPT-01; A0/all inventory | Partial |
| UI-STATE | #117–123; 126 isolated STATE checks PASS | STATE-01/02, LIFE-01/02, NATIVE-01; A3/A6 | Advanced |
| UI-MODE | #124, 48 compatibility checks shared with UI-COMPAT | MODE-02, STATE-02, PUBLISH-01, ENG-01, QUAL-01; A1 | Blocked |
| UI-COMPAT | typed reader/refusal #124 | COMPAT-02, MODE-02, actual paired P/E/Q; A1 | Blocked |
| UI-PROJECT | legacy import/draft export | PROJECT-01, X-CAPTURE, NATIVE-P; A2 | Partial |
| UI-TOOL | existing providers; fake/negative PASS | LIFE-03, NATIVE-01; A5 | Advanced |
| UI-LIFE | #121–123; isolated lane/owner/viewer tests PASS | LIFE-01/02/03, NATIVE-01; A5/A6 | Advanced |
| UI-PUBLISH | existing loader/handoff #119/120; full consumer skipped | STATE-01, PUBLISH-01, CI-03; A3 | Partial |
| UI-NATIVE-P | fresh 8080 NotRun | NATIVE-P, X-CAPTURE/PUBLISH/LIFE; A2/A3/A6 | Blocked |
| UI-S01 | existing source explorer and exact identities | S01, PROJECT-01; A4/A6 | Partial |
| UI-S02 | binding matrix/lock; six vocabulary names only | S02, STATE-02; A4 | Partial |
| UI-S03 | graph/viewport/Graphviz | S03; A4/A5 | Partial |
| UI-S04 | MLIR text workbench; journal absent | S04, DSE-01; A4/A7 | Partial |
| UI-S05 | RTL workbench/lint/compile-only | S05, PUBLISH-01; A4/A5 | Partial |
| UI-S06 | waveform/retire/viewer | S06, LIFE-03; A4/A5 | Partial |
| UI-S07 | evidence matrix/reports | S07, QUAL-01; A4/A8 | Partial |
| UI-S08 | physical experiments/lane | S08, LIFE-03, QUAL-01; A5/A8 | Partial |
| UI-UX1 | shell/tabs/navigation | UX1, NATIVE-01; A6 | Partial |
| UI-UX2 | bounded viewers, EXT11 PASS | UX2; A4/A6/A7 | Partial |
| UI-DSE | independent comparison, no actual full schedule explorer | DSE-01, S02/S04; A7 | Blocked |
| UI-ENG | policy reader only, no E route | ENG-01, COMPAT-02; A7 | Blocked |
| UI-QUAL | existing evidence/experiments not new qualification | QUAL-01, S07/S08; A8 | Blocked |

All short names above refer to V2- prefix in register. 3 Advanced, 13 Partial, 6 Blocked; no full v1 acceptance inferred. Existing old feature historical evidence retained on original scope.

## Audit findings closure matrix

| Finding | Required closure evidence | Initial gate |
|---|---|---|
| AUD-01 | CI-01 trusted bytes/manifest SHA + Windows/Linux loader regressions, CI-03 | Failed |
| AUD-02 | CI-02 actual source/release/selftest, CI-03 | Failed |
| AUD-03 | AUD-01 complete inventory, ACCEPT-01 live evidence | Partial |
| AUD-04 | STATE-02 approved draft/run identity and MODE/PUBLISH actual integration | Partial/Blocked |
| AUD-05 | STATE-01 retained A on unrelated refused B incl watcher/freshness and native regression | NotRun |
| AUD-06 | LIFE-01 throwing/reentrant callback tests and owner drain | NotRun |
| AUD-07 | LIFE-02/03 + NATIVE-01 actual close/cleanup, dispatch refusal, no orphans in tested scope | NotRun |

## Cross-project dependency crosswalk

| Dependency | Owner / exact source | Completion trigger |
|---|---|---|
| Core U0-B/U1-CW1 policy | [ADR-0023](https://github.com/yuriyyak23/CircuitWeave/blob/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf/docs/adr/ADR-0023-validation-modes.md) / MODE-02 | approved binding, supported limits, actual writer/reader and paired refusal tests |
| U2-HB1/HB2/CW1 M0 | [HB status](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), [Core status](https://github.com/yuriyyak23/CircuitWeave/blob/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf/docs/current/STATUS.md) / X-CAPTURE | approved exact input graph, restore host fix, fresh capture/receipt |
| U3-CW1/CW2/ST1/ST2 | PUBLISH-01/NATIVE-P | fresh supported 8080 HWIR+RTL, exact loader and native UI |
| U4–U6 Core S1–S7 | S01–S08 | approved actual semantic projections and typed intent/Design Set/scenarios |
| Source↔RTL signed v3 | independent verifier/Core; [Studio blockers](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/docs/current/BLOCKERS.md) | exact attached independent evidence, else Unmapped |
| U7-E1/E3/E4, M9–M14 | ENG/DSE/UX2/LIFE | real lock/replay/variants/telemetry, cache/composition only approved scope |
| U8-ST-Q M0/M6/M8, CW-INT-15/16 | independent/target owners; QUAL-01 | scoped independent chain, clean host/custody and distinct target receipts |

## Evidence record template (append/update per PR, not duplicated roadmap)

| Requirement / v2 ID | Exact implementation commit+file/line / PR | Test command+case (+/-) | Actual evidence URL, SHA, host, scope | Implementation status | Gate status / remaining owner & retry condition |
|---|---|---|---|---|---|
| baseline STATE-03 | #119; current exact Studio SHA above | --accepted-workspace-state | Windows job 145886566185: 21 checks | Reviewed/Implemented | Passed pure only; native NotRun |
| baseline MODE/COMPAT-01 | #124; same SHA | --run-policy-compatibility | same job: 48 checks | Reviewed/Implemented | Passed reader/refusal only; production Blocked |
| next slice | to record | to record | to record | Planned | NotRun |

Never record unexecuted native/producer/qualification PASS. Scope and revision explicit. Update STATUS/BLOCKERS and relevant legacy plan after actual result, link here; preserve original history and accepted receipts.
