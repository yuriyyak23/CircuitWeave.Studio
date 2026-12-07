# 02 — F1: единый mode-aware pipeline

[Foundation](01_FOUNDATION.md) · [Prototype](03_PROTOTYPE.md) · V2-MODE-02 / COMPAT-02 / STATE-02 / LIFE-01–03 / PROJECT-01 / PUBLISH-01.

**Entry:** baseline; UI/pure contract work can proceed with external gate Blocked. **Exit:** actual negotiated mode-specific admission available only for approved capability, existing strict route preserved, managed lifecycle and native prerequisites met for claimed route. No new transport contract becomes normative here; names below describe proposed responsibilities.

## F1.1 — Capability and run context (Integration, Core/HB, providers)

Reuse [CSharpHlsRunPolicyCompatibility](../../../CircuitWeave.Studio.Integration/CSharpHlsRunPolicyCompatibility.cs) and its reader. Replace unconditional block only after owner-approved negotiation, not a local Boolean. Define bounded capability projection of actual pinned producer/capture/host protocol, mode, semantic profile, execution model, target, tool/isolation support, contract version, allowed stages and expiry/revalidation. Verify identity before launch and at read-at-use; missing/stale/unknown capability refuses before preview/approval/process. A passive viewer never launches discovery tools implicitly.

Keep four distinct values: local persisted preference (user intent), immutable requested mode per run, effective mode echoed by accepted producer result, and independent qualification disposition. LegacyStrict maps to absent policy options, never Q. Invalid v1/v2/numeric/case/unknown enum cannot become legacy fallback. Do not duplicate preference storage; adapt existing UiPreferenceStore, RunPolicyPresentation, SettingsSetupPage. Selection during a run affects only next draft, not active ticket or accepted workspace.

Freeze a run context once inputs are selected and approved: run/operation ticket, exact requested mode, project/node/TFM/config, semantic root/signature, intent/target/profile, actual snapshot/request raw SHA, producer/host/tool pins, expected policy session and contract versions. If capture is necessary before freezing actual bytes, keep draft and capture approval separate, then freeze before producer execution; changes require new request, new approval and run. Caller-owned expectations cannot be derived from returned result. Reuse typed types already present; add reviewed additive contracts only where necessary.

## F1.2 — One execution path (UIv2 + ToolProviders)

Settings → project/import draft → CSharpHlsBuildCoordinator → approved capture/generator/producer hosts → CSharpHlsPublicationHandoff → ReadOnlyProjectGateway → StudioWorkspaceLoader → WorkspaceLoadCoordinator / AcceptedWorkspaceState → existing stage projections.

All three coordinator entry points (from capture, project capture + produce, prepared request) share the same route validation. Check mode/capability before any host/approval; pass explicit mode/session/result arguments only per accepted producer protocol; preserve legacy argv exactly. Approved preview binds exact command, inputs, outputs, isolation and expiry. No implicit retry as another mode. Do not bypass CWHLS2010, CWHLS1017, CWHLS2105 or HWC0709. No Studio semantic lowering or second runner. Core owns result and actual stage truth.

Refactor StudioRoot only at seams needed: immutable draft/run contexts, projection and lifecycle through existing components. Keep WinUI 3/Reactor/.NET 11, DesignSystem and D-001–D-010. No broad shell rewrite.

## F1.3 — Atomic publication binding (Core owner + Integration)

Agree acyclic digest domains before implementing: raw frozen inputs and request/session pins → actual outputs + policy result → final manifest binding all required roles/pins → external bounded commit receipt referencing final manifest. If result must reference output inventory, use defined payload-only domain; never make result and manifest hash each other. Preserve raw canonical HWIR SHA, validator digest, preview SHA, RTL SHA and manifest SHA as distinct fields. No sidecar-only admission, no self-asserted manifest qualification. Verify actual byte lengths/hashes, role, root/top/Design Set, schema, session/request/snapshot/producer/profile and exact requested=effective echo, check/stage results, CandidateOnly and independent evidence where applicable. Unknown mandatory schema is refusal, not legacy reparse.

Reuse existing publication handoff/gateway/loader; stage and verify immutable snapshot before atomically replacing pointer; commit only after current ticket, preparation and binding validation. Prior accepted workspace remains available on refusal/cancel; new observation of changed current bytes marks stale according to existing rules. Late cancel after commit must not remove committed publication. No path/symlink/reparse traversal, changed bytes or unbound outputs. Read-at-use guard each consumer.

## F1.4 — Ownership, state and UX

Use AcceptedWorkspaceState, ProjectLoadGate/WorkspaceLoadCoordinator, OwnedOperationGroup, PhysicalOperationLane and existing tool coordinator/lifecycle. State separates draft, pending capture/approval/produce/load and accepted revision. Cancellation scopes: Cancel Load not unrelated operations; newest ticket wins; stale callbacks never mutate newer session; watcher opt-in marks stale (no auto-execution); shutdown drains owned work and records uncertain cleanup/quarantine, no new launches after close. Test dispatcher rejection, reentrant/throwing callbacks, provider disposal and actual host hostile/timeout/cancel/child/quotas. Native lifecycle prerequisites from V2-LIFE/NATIVE-01 are mandatory for applicable launch.

Settings shows preference plus available/blocked reason, owner/retry, supported profile and contract version; wizard explicitly confirms mode/inputs/target before approval. Toolbar shows active requested and admitted effective separately; status NotEstablished until binding validated. Persistent warning/qualification scope follows accepted snapshot not local setting. Stage availability depends on actual artifact and evidence, not trust mode. EN/RU strings, keyboard/accessibility, high DPI and no color-only meaning. Use existing StageAvailability and Evidence projections; no duplicate navigation.

## F1.5 — Shared tests and acceptance

Extend actual existing UIv2.Smoke/ToolProviders.Smoke and integration tests; not just mock capability acceptance. Positive approved mode/session/manifest with exact paired real execution for claimed mode; negative unknown mode/version/identity, missing or expired capability, wrong target/profile, modified bytes, forged result, wrong digest role, stage contradiction, no fallback, no process on refused route, approval refused, cancellation before/after commit, rapid A/B/C loads, stale callbacks, watcher and close. Existing raw candidate test remains negative. Persisted v1/v2 valid/invalid tests retained; verify actual source and output fixtures.

**Gate:** contracts reviewed with Core/HB and producer/consumer pins, applicable lifecycle tested; before that, feature remains disabled with typed reason. Even after common work, only individually accepted modes can be offered as runnable. Rollback withdraw affected capability and stop new launches; keep read-only accepted artifacts and strict route.

## F1.6 — разделение CONTRACT и SHELL, точка handoff

CONTRACT единолично меняет Integration policy/reader/loader seams, ToolProviders capability/approval/isolation/producer binding и тесты этих boundaries. SHELL единолично меняет UIv2 StudioRoot, Import/CSharpHlsBuildCoordinator, PublicationHandoff, Services/ReadOnlyProjectGateway + WorkspaceLoadCoordinator, Settings/UiPreferenceStore, Safety/RunPolicyPresentation, State и общую Navigation. P/E/Q предоставляют mode-specific view models, read-only adapters и typed action requests; не правят shared entrypoints из своих PR. CONTRACT/SHELL совместно фиксируют minimal proposed typed interface, lifecycle events, immutable identity, refusal mapping и capability flags per mode/profile/execution-model/target/tool/version, затем готовят disabled wiring. Шов не новый wire schema; production reader/writer только после owner decision. Fixture implementations строго в test projects, недоступны production discovery.

Развести capability stages: (1) passive installed/declared info (untrusted), (2) approved exact-pair capability eligible for controlled integration test, (3) run-bound approved execution grant, (4) accepted publication, (5) user-facing rollout. Не требовать (5) для теста (3)–(4); harness invokes existing production boundary in approved test scope, not bypass. Unknown/revoked/expired capability cannot grant launch. Revalidate at approval, launch, output admission, and on replay; explicit session pin and approved cancellation contract. Negative no process and no new accepted snapshot on each refusal.

Preference boundary: use explicit canonical string mapping (or equivalent exact comparison) instead of accepting arbitrary Enum.TryParse inputs; tests v1 valid omitted, malformed v1, v2 missing/unknown/null/numeric string/case/whitespace, invalid explicit retry, migration/roundtrip/atomic write with filesystem boundaries. Legacy omission only for valid legacy intent. Wire enum/parser remains CONTRACT responsibility. Preserve stored invalid marker as diagnostic and never launch it.

## F1.7 — fault injection and lifecycle coverage

Define approved execution state transitions and ownership table for draft → prepared/approved capture → captured → frozen request → producer approval → running → staged verified → commit; terminals Refused/Failed/Cancelled/Timeout. No effective mode from unaccepted result. Exercise each transition with exceptions, double-submit, stale approval, changed pins after preview, missing/extra/duplicate artifact role, incorrect signature/domain, disk-full/write failure, rename failure, crash between staging and commit, restart/reopen and path replacement after validation. If crash recovery not supported by existing publisher, record specific external Core requirement rather than implement a second journal in Studio. Retain immutable last-good and bounded quarantine. Treat actual provider process-tree drain and app shutdown as separate gates from managed callback tests.

Before integration freeze shared interface revision, test corpus revision and common state transitions; consumers start from merged interface or use explicitly approved dependent PR (no parallel incompatible versions). F5 tests shared flow; SHELL implements only one change per shared callsite after request from mode owners.
