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
| V2-CI-01 / AUD-01 | `.gitattributes`, two CSharpSample JSON payloads, UIv2.Smoke `Program.cs` (this commit) | full UIv2 smoke: original/copy admission, same-size mutation, wrong length, LF normalization, missing payload, restore | base manifest and blob comparison below | Implemented | Passed Git byte reconstruction only; checkout/loader/consumer CI NotRun; wrong-role/mixed publication coverage and native acceptance remain open |
| next slice | to record | to record | to record | Planned | NotRun |

Never record unexecuted native/producer/qualification PASS. Scope and revision explicit. Update STATUS/BLOCKERS and relevant legacy plan after actual result, link here; preserve original history and accepted receipts.

## V2-CI-01 byte recovery receipt (2026-12-06)

Base `716b64b391ed36136ae4bd6fefbf9bc706bdc61f`; manifest blob `80677626b11c8048fee49eef542bfe98d15d151a` unchanged. The manifest and the two normalized payloads were introduced together in [466db3f](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/466db3f93b343e46fbcf2cb7cb849d5863fe3bd0). Git blob `df0464521398b1f30ba27ee8fdee3fe00d462b03`: 1496 bytes, SHA-256 `c70db10455b67a9a002133aa29b65d610a975d2dad79b25bd8e103a7349cce7e`; restoring 41 CRLFs yields 1537 bytes / `6c4be691d565cde16d4f07c4d1c19cf7da239fad4870a3e9a27e3bc90a0a6300`. Blob `ae90a66ff04627ae8b3fcb52ea97a3a0e9195985`: 513 bytes / `e055e59c437a32ba57cd3986d7f2b9caa208bbc48e18a0cb70a0ba0678ec72fb`; restoring 9 CRLFs yields 522 bytes / `e5fbb6a24d41af7515577c6a9eb53711c964d14e7a2e15ae07d45297717f3f86`. Both reconstructed SHA-256 values and lengths match the original manifest exactly; all other eight artifact blobs match without changes. SHA-256 was computed from GitHub base64 bytes with a checked implementation (standard abc test vector). No TempEnv copy, new publication or manifest/hash change. Exact paths disable normalization; concept graph and manifest are explicitly LF. This is a synthetic, unqualified sample, not fresh capture or provenance of a real producer.

Run the existing `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release` on Windows with the pinned SDK from a clean checkout, then WorkspaceReload, WorkspaceSecurity, Studio.Smoke and ConsumerE2E. On Linux and Windows compare `git check-attr text eol -- samples/HybridCPU/CSharpSample/sample-source-inventory.json samples/HybridCPU/CSharpSample/sample-captured-sources.json` and SHA-256/byteLength of all manifest roles on disk (e.g. `sha256sum` / `Get-FileHash -Algorithm SHA256`, `wc -c` / `(Get-Item ...).Length`). No clean-checkout or runtime gate was executed by the GitHub-only author. Rollback: revert this commit; the prior broken sample is not accepted. CI-02/03 remain independent and open.

## V2-CI-02 implementation receipt (2026-12-06)

V2-CI-02 base Studio `ad02499b3b7f5be0a807506e60c644ae04af299e`; Core `2e8ad11dd5da64380ad74dac7f3bc09433c13fcf`; HB `93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e`. PR #126 merged. Exact-path history for both packaging files empty; initial tree `084921d45f981c852642ade881aa78ecd4c3a237` and test-update tree `3e016a22cd7514b302a3f304030a4c9568fd9785` lack sources. `.gitignore` excluded `/eng/*`. Legacy WinUI csproj removed in `a05a091196af21a69510dfdf1f1b87f15a571f12`; no implicit target fallback. Reimplemented documented EXT15 packaging, verification, installation and removal; explicit UIv2 candidate selection, no D-008 default change. All prior security cases retained and hostile archive/output/version cases added. Unsigned pins are integrity, not authenticity. No original ZIP compatibility evidence; actual changed-head tests, publish and native clean host remain NotRun at commit. CI-03 remains independent.

| Requirement | Implementation | Test and evidence | Status |
|---|---|---|---|
| AUD-02 / V2-CI-02 | `eng/packaging/ReleasePackage.cs`, `Build-EXT15.ps1`, EXT15 `Program.cs`, explicit candidate CI | `dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release -- selftest`; existing and added positive/negative cases; actual UIv2 publish/pack/verify job | Implemented; CI NotRun at commit, release owner review pending |

Recheck actual candidate job, selftest and downstream mandatory gates on exact head; legacy project/source and original archive compatibility are Blocked until owner supplies them. Rollback: revert this commit; old EXT15 compile failure is not acceptance. No native launch, signing, or qualification claim.

## External audit verification receipt (2026-12-06)

[10_EXTERNAL_AUDIT_REVIEW](10_EXTERNAL_AUDIT_REVIEW.md) is the A-01–16 evidence crosswalk for this revision, including source links and changed CI outcomes after #126/#127. A-04 maps AUD-01, A-05 AUD-02, A-13 AUD-05, A-14 AUD-06; external A-01/02/03/06–12/15/16 map existing package or external dependency (not new local findings ID). No historical receipt overwritten. Current CI-01/02 test scope and failures in §2 supersede only the old observations, not all acceptance criteria. This documentation change introduces no runtime PASS.

## V2-CI-02 managed entry correction receipt (2026-12-06)

V2-CI-02 / AUD-02 / external A-05 follow-up. Base Studio `7c64a5e456c060b67fbeb69b5c3deb4f79a7e4c9` (#128 merged), Core `2e8ad11dd5da64380ad74dac7f3bc09433c13fcf`, HB `93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e`. Prior actual candidate [job 145899312595](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47591690061/job/145899312595) failed on app/CircuitWeave.Studio.UIv2.dll; earlier security selftest passed but used only native apphost + data/library fixture. Replace header-only classification with PEReader and a narrowly scoped mandatory UIv2 entry contract: exact root path and assembly name, x64 GUI IL-only PE32+, no native entry/ReadyToRun, static Program.Main method and bounded image/metadata. Other executable images (including CLR entry with DLL bit) refused, native apphost remains required. Same policy pack/verify/installed, no code load/launch, no hash or SPDX/schema change. Bounded single-entry disk spool for nonseekable ZIP PE; adequate temp disk required. Compiled WinExe fixture and hostile repinned archives/install tests added; actual publish emits PE/CLR and SHA/size evidence. Static review only at publication; changed-head build/selftest and real candidate NotRun until observed. Legacy target, provenance/signing and native clean host remain separate gates. CI-03 unrelated integration/reload failures remain open.

| Requirement | Code / checks | Status |
|---|---|---|
| A-05 / A0 exact managed entry | `eng/packaging/ReleasePackage.cs`, `Build-EXT15.ps1`, EXT15 `Program.cs` and `ManagedEntryFixture` | Implemented / Reviewed; actual execution NotRun at commit |

Repeat `dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release -- selftest` and existing candidate job with pinned SDK/Windows x64. Inspect `EXT15_MANAGED_ENTRY`, `EXT15_ENTRY_PIN`, `EXT15_ARCHIVE_BYTES`, `EXT15_ARCHIVE_PIN` and success of publish/pack/verify; record exact head/job and output scope. Rollback single correction commit; previous failed candidate remains failed. No launch or release qualification inferred.

## V2-CI-03 regression correction receipt (2026-12-06)

V2-CI-03 / A0 / AUD-01/02 follow-up. Base Studio `32cd726625dc7496dcf0e2347a655b33e3069bc7` (#129 merged), Core `5959c000f1c11fdbba013cf0b08820c23b3feff3`, HB `93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e`; no open Studio/Core PR/issues, HB #38/#40 remain open. Prior [EXT15 build](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47593399824/job/145904773287) failed CS0136 (`entryPath` shadowing); rename only the conflicting test variable, preserve classifier and all tests. [Integration failure](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47592727902/job/145902582341) `capture report stays unqualified` at Studio.Smoke line 1478: fixture omitted required `rootProject`, reader rejects disagreement/missing status at StudioWorkspaceLoader.cs:1755–1766. Align synthetic fixture with `matched` + capture SHA, assert structural trust and both fields, test missing/unsupported/inconsistent status and malformed digest, positive `not-captured` without digest and explicit null. No loader relaxation. Historical [reload failure](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47590923167/job/145896850225) at recovery; manual reload may be superseded by watcher generation, and publish-then-delete allowed a valid capture before deletion. This is a plausible race from code, not proven exact historical timing. Ensure invalid pointer is invalid before publish, wait boundedly for terminal rejection in new generation, check previous reference, validate recovery directly and await actual later publish, retain all adversarial generation/cancellation tests. Both workflows keep mandatory steps and failure status; after successful UIv2 build, explicit !cancelled + build outcome condition allows later independent suites after prior test failure, no continue-on-error. Windows also verifies actual SDK pin and triggers on sample/attributes/packaging changes. Changed-head tests and real package NotRun at commit. CI-01 Linux clean checkout/mixed-role evidence remains open; CI-02 real package must pass; no native, EDA, signing, or qualification claim.

| Requirement | Changed tests / CI | Gate |
|---|---|---|
| A0 EXT15 | EXT15.Release Program.cs local rename | Build/selftest and actual publish NotRun at commit |
| A0/A3 integration | Studio.Smoke capture report fixture + root/digest mutations | NotRun at commit |
| A0/A3 reload | WorkspaceReload.Smoke terminal events and retained identity, direct loader recovery | NotRun at commit |
| A0 complete diagnostic coverage | both existing workflows, independent steps remain mandatory | NotRun at commit; any failed step must keep job failed |

Acceptance requires both workflows successful on exact head, every mandatory step actually executed, real EXT15 archive pins, applicable CI-01/02 evidence, and no skipped required checks. Rollback single correction commit. Preserve immutable publications and all semantic/security gates.

## V2-CI-03 first-head evidence and dependent CI-01/02 follow-up

First PR #130 head `d9c70b88ce8dd0338a3d7e7dc2c464be3359b995`: [Windows job 145906437159](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47593934269/job/145906437159) success, all 13 mandatory smoke suites executed including reload/security/integration/consumer. [Candidate job 145906437294](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47593934252/job/145906437294) EXT15 build success, real publish observed UIv2 entry AMD64/PE32Plus, ExecutableImage+LargeAddressAware, ILOnly, entry token 0x060000D8, 2239488 bytes SHA256 `058E405DC05BB0A0EF4CF05D6FF390B33E4F66399C8C2BA098E3324A21AA00F2`; then refused `app/RestartAgent.exe`. Separate push [job 145906424034](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47593929258/job/145906424034) same classification and failure, entry SHA differs between builds (no cross-build reproducibility claim). Upstream [WindowsAppSDK source, AppInstance::Restart](https://github.com/microsoft/WindowsAppSDK/blob/e65504d2e1f85b23cbd157a2090a7013de2f1631/dev/AppLifecycle/AppInstance.cpp#L372-L419) and [package copy](https://github.com/microsoft/WindowsAppSDK/blob/e65504d2e1f85b23cbd157a2090a7013de2f1631/BuildAll.ps1#L570-L584) identify restart feature and Foundation runtime packaging; upstream source snapshot is not the exact installed 2.7.0 binary. Direct Studio calls not found by source search; no native dependency/launch claim. For the explicit unsigned candidate, remove only root optional RestartAgent from disposable staging when exact SHA/length matches a listed x64 asset in restored pinned WindowsAppSDK target (meta-package/Foundation), log package version/path/SHA/size, refuse absent/ambiguous/mismatched provenance. No change to ReleasePackage executable rejection or legacy default. AppInstance.Restart not supported by this candidate; full runtime closure and native acceptance remain open. Selector synthetic tests and direct Pack refusal of extra RestartAgent.exe added. CI-01 add exact-role/hash checkout matrix Windows/Linux and two repinned wrong-role/mixed source payload ordinary-loader negatives; sample/manifest bytes unchanged. No Linux source-path/native support claim. New-head evidence NotRun until observed; first-head PASS is scoped to prior head.

Acceptance: exact new HEAD both workflows, independent required steps, both clean-checkout matrix jobs, real candidate archive and selftest including selector negatives. Raw sample manifest untouched. Rollback follow-up commit only; older workflow failure remains recorded.

## V2-STATE-01 correction receipt (2026-12-06)

Base Studio `9033b500a0d7cc9334b71c3893dcd5ff1d403522` (#130 merged), Core `2bdba98f967321a640c190cd5feb212cab5750fa`, HB `2f4b88a351141214ab9d96dfd975865668602648`. Studio/Core no open PR/issues; HB #38/#40 remain open. On base, [Windows job 145909124300](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47594790150/job/145909124300) Passed all 13 mandatory smoke suites including CI-01 wrong-role/mixed publication cases; [Windows](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47594790128/job/145909124451) and [Linux](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47594790128/job/145909124667) clean checkout pins Passed. [Real candidate job 145909124586](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47594790128/job/145909124586) Passed selector and packager build; exact RestartAgent.exe omission observed (Foundation/2.7.0, 77624 bytes, SHA D4E16A778469887088E54D3DF538F64CB644AAACBFDF15762DAD4A0BC91EB5D0); then Failed on app/createdump.exe. CI-02/03 remain open, do not allow extra executable by name or suppress gate; investigate exact runtime closure separately. Base external contracts was still in progress at query.

V2-STATE-01 / AUD-05 / external A-13. `StudioRoot.OpenAsync` previously retired watcher/tool state and cancelled template/binding work before admission, marked unrelated refusal stale and restored captured freshness on cancellation. Existing AcceptedWorkspaceState/WorkspaceLoadCoordinator/ProjectLoadGate remain sole accepted state, preparation and ticket. Pending flag blocks new incompatible selection/launch using live identity/freshness; existing A operations may complete and retain their result. Unrelated refusal, cancellation or solution/receipt/projection failure without observed current-byte change returns exact latest A (including document/binding changes during prepare), preserves watcher and presentation, no MRU update. Ordinary loader refusal of current canonical path marks freshness unavailable conservatively, not proof of mutation. Loader-observed different current manifest SHA or actual artifact identity also makes A stale on current-ticket refusal/cancel, including changed bytes observed before binding preparation failure. Stale is monotonic until successful admission; watcher applies on UI thread against exact current identity, marks stale before cancelling and conservatively supersedes pending load (solution may target same A); no auto-reload. Old callbacks after replacement ignored, including same revision root switch. Only accepted commit retires old watcher/tools/template/binding context, resets selections and records MRU; old operation result delivery still scoped to old session/revision/epoch. Explicit Cancel Load cancels admission only, not independent tool/binding work; respective controls remain. Commit precedes presentation/persistence; retirement in finally and independently attempted cancellations, cleanup uncertainty retained; no rollback on late cancel or ancillary failure. Successful reload restores captured reload-intent tabs/inputs, new publication resets docs by existing policy, watcher opt-in reset on accepted replacement (including reload/root switch); comparisons/pins retain existing historical semantics, no new proof. Normal UI navigation of retained accepted data remains possible during pending; no fresh launch from stale/old callbacks. No polling of all artifacts or claim of instant detection of unobserved disk changes; manifest watch remains opt-in/debounced, ordinary and read-at-use guards unchanged. Superseded observations are discarded, not applied to replacement. LIFE-01/02 own remaining throwing/reentrant cancellation internals, dispatcher shutdown and quarantine. No new loader, execution path, production publication or semantic claim.

| Requirement | Code / checks | Status |
|---|---|---|
| AUD-05 A1/A3 retained state | StudioRoot, AcceptedWorkspaceState, WorkspaceLoadCoordinator; isolated accepted-state and real loader/gateway/bindings smoke | Implemented / Reviewed; changed-head CI NotRun at commit |
| Native passive retained workspace | NativeE2E `--workspace-retention` with disposable sample A/B/C; Windows job compiles harness | Implemented; native execution NotRun |

Commands (CI .NET 11.0.100): `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --accepted-workspace-state`; `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release -- --workspace-load-coordinator`; existing full smoke, reload, security and consumer. Native on dedicated interactive Windows QA host: `dotnet run --project tests/CircuitWeave.Studio.UIv2.NativeE2E -c Release -- <UIv2.exe> <repository sample studio.project.json> <external-tools.local.json> --workspace-retention`. Record EXE/fixture SHA, host, UIA log and actual outcomes. Controlled pending cancellation/close, in-flight tool results, picker timing and native failure remain NotRun until observed. No EDA launch in this scenario, process observations are sampled not an isolation proof. Rollback single correction commit; retain accepted publication bytes and all prior gates.

## V2-STATE-01 cancellation and receipt follow-up (2026-12-06)

Studio merge SHA `1a32cab5ccaa37a8b3aae5745519026074adf12f` (tree `73b26b7ecf537913d94b2b771ce45b68bef36f1e`), Core master `d83da6e84d9b8f93b635b4850553dab0874da24c` (tree `aeb989c708261395739bc1f9c4a7130c43f80bf7`), HB master `2f4b88a351141214ab9d96dfd975865668602648` (tree `6129e480842338e8fe934a3fec6b3674bc1ad884`). Studio #131 merged, no open Studio PR/issues returned at baseline. [Windows run 47596431069 / job 145914380457](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47596431069/job/145914380457) Passed exact merge SHA: SDK, Release x64 build, native harness compilation only, all 13 mandatory smoke suites (accepted-state, coordinator, physical/instrument/owned/viewer lifecycle, run policy, export, pure, reload, security, integration, consumer); [PR #131 Windows job 145913712383](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47596226057/job/145913712383) independently Passed PR head `a90671ab0746b080488c3ee38270fdf66bd278be`. No PASS transferred to this change or to new Core HEAD. External run [47596431035](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47596431035): sample pin jobs Windows 145914380490 and Linux 145914380697 Passed; [EXT15 job 145914380709](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47596431035/job/145914380709) Failed actual packaging on `app/createdump.exe` after exact RestartAgent omission, exit 1. Windows contracts job 145914380691 was InProgress at baseline query. CI-02/03 acceptance remains open.

Follow-up: explicit Cancel Load formerly called gate.Cancel(), retiring the ticket before the coordinator could deliver a completed observation of changed current bytes. The old regression only used an external token. Split latest-ticket ownership (Owns) from commit eligibility (IsCurrent); RequestCancellation is used only by the explicit UI admission Cancel command. Pending remains until terminal preparation returns or is superseded; no new incompatible launch in that interval, no automatic cancellation of independent A operations, no cancelled commit. A cancelled latest ticket may deliver only classified cancellation/observed current bytes; watcher, shutdown, newer requests still supersede. Root selection releases pending on cancelled delivery; late cancellation does not roll back accepted state. Preserve observations through post-prepare pre-commit exceptions. Receipt-bound gateway now returns the original ordinary-loader observation separately from receipt admission; refusal remains refusal, does not reclassify as ordinary revalidation failure, and never opens bindings or publishes a receipt-refused candidate. Changed observed current bytes can mark A stale even when receipt refuses. No alternate loader, policy or read-at-use relaxation. Existing state/loader/reader preserved.

Added deterministic gate ownership/cancel/supersession checks and real A/B/C loader + actual binding-reader checks (test-only controlled delivery barrier, no mock publication success); unchanged/changed A with genuinely refused malformed receipt, unrelated valid C cancellation, changed-current A cancellation during binding preparation, and prior external-token cancellation. Native retention runner now records host/apphost/manifest/profile identity and exercises the actual Refresh menu for failed and successful reload. Exact changed-head build, tests and native execution NotRun at commit. Native requires interactive Windows QA (V2-NATIVE-01); do not equate harness compilation or picker cancellation with loader cancellation.

| Requirement | Evidence / retry | Gate |
|---|---|---|
| AUD-05 / A-13 latest cancellation and observed current bytes | ProjectLoadGate, AcceptedWorkspaceState, StudioRoot, WorkspaceLoadCoordinator, ReadOnlyProjectGateway; accepted-state and real coordinator suites | Implemented; changed-head CI NotRun at commit |
| Full managed regression | Exact baseline Windows job above; new PR mandatory Windows suite and external jobs | Baseline Passed; follow-up NotRun at commit |
| Native passive retention | Existing --workspace-retention actual UIA scenario, now actual Refresh command and refusal/recovery | Compiled on baseline only; changed-head compilation and execution NotRun |
| Actual pending Cancel Load, active close, result/selection retention, cleanup | Controlled interactive Windows host with pinned executable and fixtures; see native protocol below | NotRun / Blocked V2-NATIVE-01 |

### Native acceptance protocol

On dedicated interactive Windows QA host, use .NET SDK 11.0.100, exact reviewed Studio revision and Release x64 apphost with its matching runtime, a readable explicit tool profile and manifest-pinned repository sample. Record OS/session, commit/tree SHA, EXE and fixture SHA-256, command, UIA transcript/screenshots, process IDs and actual exit/cleanup observations. Run the existing passive harness:

`dotnet run --project tests/CircuitWeave.Studio.UIv2.NativeE2E -c Release -- <UIv2.exe> <repository sample studio.project.json> <external-tools.local.json> --workspace-retention`

For actual pending cancellation/close, use disposable real publications A/B/C and controlled I/O or debugger synchronization on the QA host (no production bypass or fabricated successful admission). With A accepted and watcher enabled, retain tabs/selection, invoke B, observe real preparation pending, invoke Cancel Load before commit, observe return and same A revision/session presentation/watcher. If timing is not observed, record NotRun, not PASS. Repeat with watcher disabled and A revalidation that observes changed manifest bytes before cancellation: A retained stale, no revision increment; re-enable monitoring only after explicit valid reload. Repeat with newer C before old B completes, and close during actual preparation: no late commit, drain/uncertainty explicitly observed. For in-flight tool-result retention, explicitly authorize an applicable bounded real tool operation on A before starting unrelated B, then observe completion/identity while B is pending and after refusal/cancel; no implicit launch, no fake receipt. Record separate result for each case; never infer active cancellation or cleanup from idle close or picker dismissal. Existing lifecycle/provider and D-008 release gates unchanged.

Rollback: revert this single follow-up commit; leave accepted publication bytes and all security/semantic gates intact.
