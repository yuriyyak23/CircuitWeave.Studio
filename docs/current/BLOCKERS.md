# Open owner tasks

See [current status](STATUS.md) for verified results and [the import roadmap](../roadmap/general-csharp-hls-import/README.md) for planned acceptance.

| Priority and owner | Remaining gate |
|---|---|
| P0 · HardwareBridge maintainer / Core | Fresh 8080 capture is `NotRun`; universal HardwareBridge still refuses with `CWHLS3001`. HardwareBridge must approve the versioned full SDK/import-closure and evaluated `ProjectReference`/`PackageReference` update contract, ordering, metadata precedence, child globals and package assets. Core must bind approved pins and provide the evaluator's SDK/import closure. **Recheck when:** contract approval and exact pins are available; repeat evaluation and preserve capture or refusal receipt plus per-node analyzer evidence. |
| P0 · Studio host/tooling maintainer | The candidate route from Core snapshot `533b296d…` / producer image `1e844e10…` passed host-profile validation after provenance OpenSSL and candidate firtool/Yosys locks were reconciled; retained-capture replay reached the ordinary loader (`Accepted / SmokeObserved`), and Core returned `VerifiedBoundedReplay / CandidateOnly`. Signed Ubuntu package metadata is bound to five route/source artifacts. The latest crosswalk has 294/304 exact package path/member matches, three byte matches at alternate package paths, and seven files without a package-member content match. Separate component source/build provenance now joins `cw-cgroup-dir`; `cw-run-nobody`, two Yosys `.pyc` files and SKY130 Liberty still lack origin/build evidence. OpenSSL mirror bytes are covered by separate `.8` evidence; the signed `.7` members differ. Full component provenance and clean-host deployment remain `NotEstablished`; retain the short-lived attestation and establish signing-key custody. WSL/cgroup provisioning is machine-local. **Recheck when:** remaining source/build/member evidence, deployment evidence and attestation custody are available, then rerun the non-WinUI host-profile gate and pinned loader replay. See [current status](STATUS.md) and [delivery evidence](../../TempEnv/M6-import-crosswalk-current-20261205/delivery-evidence.json). |
| P0 · Studio / Core | The UIv2 project-button handoff retains/shows success only after loader commit; refusal/cancellation preserve the prior workspace. Release build, focused handoff smoke, WorkspaceReload cancellation smoke, 21-check consumer E2E and full UIv2 smoke (1,168 checks) passed. Local synthetic sample fixture was restored to its manifest workspace and current source-inventory contract. Exact fresh 8080 capture/profile button execution remains `NotRun` pending M0; native UI execution is also `NotRun`. **Owner:** HardwareBridge maintainer and Core for M0 contract/pins/evaluation; Studio for native acceptance after an eligible capture/profile exists. |
| P1 · Core / independent verifier | Supply signed v3 source→HWIR→RTL evidence for the exact publication/request/capture/producer pins and declaration-to-RTL endpoint; Core can then validate and attach it atomically. Until accepted proof and verifier trust pins arrive, preserve `Unmapped`. Studio loader acceptance and independent RTL simulation do not establish this lineage. |
| P1 · Core | Resolve state, memory, effects and timing through the applicable ADRs before expanding 8080 lowering. |
| P1 · Core / Studio | Qualify Stage 8 ingestion with a pinned design set, target, constraints, tools and independent verification. Exercise cancellation, isolation and cleanup on the intended host. Retained sample runs remain `CompletedUnqualified`. |
| P1 · Studio | Recheck exact-revision managed CI, consumer/security tests and native acceptance as separate gates with recorded inputs and results. |
| P0 · Studio / sample owner | V2-CI-01 exact manifest-bound CRLF payload recovery implemented; raw reconstructed hashes match, but clean Windows/Linux checkout, ordinary loader negative/positive tests and full consumer CI are NotRun. Recheck on the proposed commit; retain the manifest and synthetic/unqualified scope. See [receipt](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/09_TRACEABILITY.md). |
| P0 · Studio / release owner | V2-CI-02 EXT15 packaging contract reimplemented; exact-head selftest and real candidate publish/pack/verify NotRun at commit. Legacy WinUI project missing; explicit UIv2 candidate only, no default migration. Original archive compatibility, license/provenance/signing and native clean-host release acceptance remain unestablished. Review restored contract and run CI. V2-CI-03 remains open until all mandatory gates run and pass. |

Historical owner notes are in the pre-cleanup Git snapshot (`git show fa9c8aa:docs/current/BLOCKERS.md`).

## Current route candidate gate · 2026-12-05 (updated)

The route from Core snapshot `533b296dd1a62d5ef297f8ce7e715f8ac219bc6141fec38e17c36c7bc02f4dd4` is installed side-by-side. Route-runtime, capture-runtime, route-profile and host-profile validation passed after provenance OpenSSL and candidate firtool/Yosys locks were reconciled. The retained capture reached the ordinary Studio loader (`Accepted / SmokeObserved`); Core retained-handoff validation returned `VerifiedBoundedReplay / CandidateOnly`. This remains a machine-local `CandidateOnly` route. Signed Ubuntu metadata is bound to the exact candidate route/source identities. The latest package crosswalk has 294/304 exact path/member joins, three matching contents at alternate package paths, and seven files with no package-member match. A separate verified source/build join covers `cw-cgroup-dir`; full component provenance, deployment on a clean host, short-lived attestation retention and signing-key custody remain `NotEstablished`. `cw-run-nobody`, two Yosys `.pyc` files and SKY130 Liberty still lack origin/build evidence, and WSL/cgroup provisioning is machine-local. **Owner:** Studio host/tooling maintainer. **Recheck when:** source/build evidence covers remaining components, clean-host deployment evidence and attestation custody are available; rerun the host-profile gate and pinned retained-capture loader replay. Evidence bundle: [current route delivery evidence](../../TempEnv/M6-import-crosswalk-current-20261205/delivery-evidence.json); package crosswalk details are in [current status](STATUS.md). Fresh M0 capture remains `NotRun`; HardwareBridge owns contract approval and Core owns binding the approved pins and evaluator SDK closure.

## External audit recheck (2026-12-06)

See [A-01–16 crosswalk](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/10_EXTERNAL_AUDIT_REVIEW.md).

| Owner | Current gate and retry |
|---|---|
| P0 Studio release | V2-CI-02 merged, PR-head and current master selftests Passed, actual current candidate pack Failed on app/CircuitWeave.Studio.UIv2.dll; inspect PE/CLR identity, exact permitted managed entry only, no extra executable bypass; repeat real package and selftest. |
| P0 Studio QA | V2-CI-03 current integration `capture report stays unqualified` Failed; earlier merged #126 reload failure, current reload Passed. Diagnose scope and actual errors; all mandatory suites exact revision, preserve refusal gates. |
| P0 HB/Core | A-03 companion CS0246, issue #38; A-09 CURRENT_SOURCE_SIZE_DRIFT, UnprotectedMasterRef and absent authorized read token. Restore genuine contracts, inventory and authorized paired execution; establish whether generic SDK capture actually depends on companion. No change to credentials or branch protections in this PR. |
| P1 Core | A-06 atomic state assertion Failed (actual state not retrieved), A-07 P14 tracked RTL guard failure, A-08 stale P15/masked negatives. Owner resolves with exact scoped evidence; not local Studio tasks. |
| P0 Core/HB/Integration | A-01/02/10/12 explicit mode refused, import shape mismatch, reader bounds differ, conditional local paths. Approved bounded policy, exact evaluated graph/host and shared paired corpus; fresh P remains Blocked/NotRun. |

## V2-CI-02 managed entry follow-up

| Owner | Gate |
|---|---|
| P0 Studio release | Exact UIv2 managed entry correction implemented; prior real candidate failed, changed-head expanded selftest and actual publish/pack/verify NotRun at commit. Confirm actual PE/CLR facts and archive pins; no extension-only exemption or automatic fallback. Historical wire compatibility, signing, licenses, native clean host remain unestablished. |

## V2-CI-03 correction after #129

| Owner | Current gate and retry |
|---|---|
| P0 Studio QA/release | #129 EXT15 build failed CS0136; test variable corrected, actual package and expanded selftest pending exact-head execution. |
| P0 Studio QA | Integration fixture corrected for mandatory rootProject/capture digest; negative and structural-only checks preserved. Reload recovery now waits for actual generation publication; historical race cause not independently reproduced. Both workflows retain failure while executing independent steps. Full gate remains open until exact-head success. |

## V2-CI-03 first-head gate evidence

| Owner | Current gate |
|---|---|
| P0 Studio QA | First #130 Windows workflow Passed all 13 smoke suites. Follow-up cross-OS byte/role and repinned mixed-source cases pending. |
| P0 Studio release | First #130 actual managed entry classification Passed; RestartAgent.exe refused, real archive not published. Candidate-only exact restored asset omission implemented; selector tests and actual pack pending new-head execution. Restart feature unsupported, native/complete runtime closure remains open. |

## V2-STATE-01 and refreshed baseline

| Owner | Gate |
|---|---|
| P0 Studio release | Merged #130 actual candidate job 145909124586 Failed on createdump.exe; repeated at #131 merge SHA in [EXT15 job 145914380709](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47596431035/job/145914380709), after verified optional RestartAgent omission. Keep executable policy and assess runtime contract; CI-02/03 full acceptance open. |
| P1 UIv2 QA | STATE-01 #131 merge SHA `1a32cab5ccaa37a8b3aae5745519026074adf12f`: [Windows run 47596431069 / job 145914380457](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47596431069/job/145914380457) Passed all 13 mandatory managed suites and compiled NativeE2E only. Follow-up fixes explicit Cancel Load ownership and receipt refusal observation; new-head Windows and external CI NotRun at commit. Native actual preparation/cancel/close, in-flight tool results/selection and cleanup remain NotRun / Blocked V2-NATIVE-01; no native or cleanup PASS inferred. See [native protocol](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/09_TRACEABILITY.md#native-acceptance-protocol). |
| P1 UIv2 lifecycle | LIFE-01/02 cancellation callback reentrancy, lane cleanup and dispatcher shutdown remain separate work; state transition catches retirement failure and records uncertainty. |
