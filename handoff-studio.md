# Studio handoff

- Date: 2026-12-24T01:02:37Z
- Repository: CircuitWeave-Studio-main
- HEAD: f5020e930d874162e438ca421ce15ed768fd198a
- Scope: Integration, ToolProviders, UIv2. CircuitWeave.Studio.WinUI was excluded.
- Local changes before this handoff: Actual8080 sample files were already modified by the parallel Actual8080 workstream. No Studio production source was changed in this step.

## Applied-run/v2 reader evidence

- Entry points: src/CircuitWeave.Studio.Integration/StudioTrustedPublicationAdapter.cs and CSharpHlsAppliedRunV2Reader.cs.
- Adapter performs typed bounded refusal for delivery unavailable, expiry, duplicate claim, pin mismatch, reader rejection, consumer rejection and lease revocation.
- Reader admits exactly six raw documents, verifies each owned-byte SHA-256, outer workspace manifest pin, authority Local, positive generation, ledger SHA, deadline, invocation/attempt/claim and commit confirmation. Workspace acceptance holds the loader lease through consumer commit.
- Source SHA-256: adapter 941be1eb2da3e904786041c65e878a88a7126c8fc86159ce262e495c83c71e1e; reader 497cf063e95607ed63b35874341c5806a2646854875320d48052ed159a45b1c7.

## Build

- Command: dotnet build CircuitWeave.Studio.Core.slnx --no-restore -v:minimal
- Result: success, 0 errors, 2 existing Microsoft.CodeAnalysis version conflict warnings from CircuitWeave.Studio.SourceExport.Tests project references.
- Production assemblies observed: Contracts, Traces, Model, WaveformViewers, SourceExport, Export, RtlSource, Integration, Presentation.

## Runtime and status

- No live Host/HB delivery was run in this Studio-only step, so no new CrossProjectIntegrated evidence is claimed.
- Reader result remains gated by production Integration/ToolProviders entry point. Until a compatible live attempt supplies all six documents and ExpectedContext, status remains AppliedRunAuthorityUnavailable / NotRun and prior reader/refusal is retained.
- Refusal boundaries retained for stale ledger, expiry, duplicate claim, lost ACK, lease revocation and any request, snapshot, policy, producer or staged-byte pin mismatch.

## Rollback

If a live delivery fails reader admission or consumer commit, preserve the previous accepted reader and return a typed bounded refusal. No capability promotion follows build or ReaderReady alone.

### 2026-12-24 · live Local Standard CrossProjectIntegrated

- Route: Host `LiveLocalPublicationCaller` → `CSharpHlsProducerHost.RunLocalPublicationAsync` → HB/Core `LocalProjectHost.RunForPublicationAsync` → Local admission → one atomic CAS → Studio `StudioTrustedPublicationAdapter` / `applied-run/v2` draft 1.
- Invocation: `ca1b30c5-3751-4c78-b945-3e3be62955f1`; attempt: `31a69a32-167f-478d-8b97-ce36dfdcd6fe`; claim: `0456ef37-2573-4bd6-b148-3824317d74d6`; authority `Local`; generation `1`.
- Revisions: Core `3ff20519e7036806b1fbbfc78c3faadb27859bb2`, HB `6cd174d007fb93543ecf713f5f1c8ab3d99fc430`, Studio `f5020e930d874162e438ca421ce15ed768fd198a`.
- Configuration: Standard, Engineering, SDK `11.0.101`, `net11.0 Release`, Core CLI SHA `728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921`, producer provenance SHA `45b56382a50a843a68896ea11c5ae16fc8bc7dc02cc7f00c480e7c05954eb142`, ToolProviders SHA `946a866bc4c6ef5e00131e78ad819853f1f54c9849f85b4ab3c6317653e59f29`.
- Raw applied-run documents and SHA-256: policy `790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4`, session `e7de757646053a0d99f0042388ca90e48fdbfb1d9d56b5ecef1fa290f99098cd`, execution `0ae9497892a5acafadb8792831d58bed5636d0c5ebbf93a95907c45d2fa697b8`, result `5f4694ceb3ea4c9c8ca26a6de94a78982770d9c847b99b8d58ba0565d54633ea`, manifest `9637fd4f75c6645dc453b4c43ec60074ae72dc07fc98f5941630e68a0d2524bb`, commit `362d7dbceec3be9c681cd8d76769c5c2c0e4005a536a8dbce4b2f52ff07ba117`, outer workspace `cbf2f2788dae4fee66c7def7792f2202580d2d8f64cfce3948584e61342c3116`.
- Runtime: compiler project compiled successfully with one existing NU1510 warning. Studio workspace inspection succeeded. Result was `CrossProjectIntegrated`, `writerReady=true`, `integrated=true`, `publication=Committed`, `reader=applied-run/v2 draft 1`, capability SHA `3c37a6753aa31512bec4b961c3a965d6110d223d121c5bfd4d2526b16a240d99`.
- Commands: `dotnet build src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj -c Release --no-restore -p:BridgeLocalPublicationV2=true ...`; `dotnet build tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj -c Release --no-restore -p:DefineConstants=STUDIO_BRIDGE_LOCAL_PUBLICATION_V2 ...`; `dotnet run --project tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj -c Release --no-build` with pinned revisions, Core image and Host-owned provenance.
- Refusal and rollback boundary: two earlier attempts refused before admission because producer provenance did not match the selected Core image. No CAS or Studio commit was recorded for those attempts. The successful attempt has one commit and retains the prior reader on any later bounded refusal.

The earlier Studio-only status above is superseded by the live Standard entry that follows. Current recorded status for this pinned attempt is CrossProjectIntegrated.

### 2026-12-24 · QualificationTrustPlan PQ-19 / UI-RP-19 production verification

- Scope: Studio UIv2 evidence inventory and qualification status projection in `EvidenceMatrixProjector`, `EvidenceTableProjection`, `RunPolicyPresentation` and `StudioRoot` readiness flow. WinUI excluded.
- Existing production code exposes evidence inventory, missing evidence, requested/applied policy, qualification readiness and CandidateOnly boundaries. No new capability or qualification verdict was inferred.
- Command: `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore`.
- Result: 0 errors, 163 existing analyzer and PRI warnings. Production UIv2 assembly emitted under `src/CircuitWeave.Studio.UIv2/bin/Release/net11.0`.
- Runtime outcome: UI smoke and interactive replay remain NotRun per plan. PQ-19 status is ReaderReady/production-build verified for the existing evidence projection, with independent qualification still unavailable. No source change was needed in this pass.

### 2026-12-24 · applied-run/v2 reader audit

The production reader and adapter were re-audited after the live pass. They retain six raw document SHA checks, strict UTF-8/JSON bounds, Local authority, positive generation, ledger, deadline, claim, outer manifest and typed bounded refusal. No additional source change was justified without changing the public contract. Existing rollback boundaries remain active.

### 2026-12-24 · UI-RP-01/11 readiness audit

StudioRoot, UiPreferenceStore, SettingsSetupPage and qualification readiness flow were audited against UI-RP-01 and UI-RP-11. The current production slice persists requested profile intent, keeps readiness checks cancellable and time bounded, reports per-resource states and clears stale results after settings changes. Explicit unsupported modes retain typed refusal and no automatic downgrade. `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore` succeeded with 0 errors and 0 warnings. No source change was justified in this audit. UI smoke remains NotRun and qualification remains independent of settings readiness.

### 2026-12-24 · pre-CAS cancellation refusal

Studio workspace inspection completed for attempt `0974c46b-00fe-43f6-b73e-67a4b544d89a`, then Host cancellation before CAS returned `CancelledBeforeCas`. No six-document delivery reached the reader, no Studio consumer acceptance occurred, and rollback preserved the previous reader state.

### 2026-12-24 · live lost-ACK and restart recovery

- Production caller ran with `CW_LIVE_LOST_ACK=1` and `CW_LIVE_LOST_ACK_EXIT=1`. Invocation `c7363ba4-933f-4f02-b69b-0b71cd6760b8`, attempt `3a7a1135-dd4d-4763-99a9-9c3fa245c69d`, claim `fdcdf709-a3db-4eac-8e6c-31a1e23ac36a`, generation `1`.
- Studio accepted the reader delivery before the simulated ACK loss. Caller persisted recovery metadata and returned `LostAckPersisted` without publishing a duplicate capability.
- Restart recovery used the persisted authority key, recovery metadata and workspace manifest. It returned `RestartRecovered`, `casRepeats=0`, applied-run manifest SHA `95cd910ed4724561bfa7fc8877e110e9386e5ccde52ce74ce3783c3862ffd21d`, workspace SHA `97ac404bb08334ff04b8ea0a996cf9cd12960efa9fad9242bb1cb35bfd7ceb7a`, ledger SHA `1fa060cb056f4a6a56850af70c4110473d9287036df3818e9cadae159cb87f46`.
- This confirms one outcome per attempt and restart reconciliation without a second CAS. The reader and prior accepted state remain preserved under the bounded lost-ACK recovery path.

### 2026-12-24 · live post-CAS cancellation recovery

- Production caller ran with `CW_LIVE_CANCEL_AFTER_CAS=1`. Invocation `36eb05e4-791a-4962-8a4b-b0c48568af05`, attempt `6c0b456b-fc18-4e3d-b751-3cc2fb701077`, claim `aec45215-d445-492d-9e99-08f3a3c89a64`, publication generation `1`.
- The attempt returned `CancelledAfterCasRecovered`. Recovery preserved the original CAS receipt and reported `casRepeats=0`, with applied-run manifest SHA `f65de82168f7b228966872ca9cf2de7976699b9c7bae34c8249f8282918e59fa`, workspace SHA `3132c88c80d744d1479c810e1e96d3666496cfd911c98e589a5adf3ab9c859a6`, ledger SHA `5e7f491f5481794163a5b9a134384c09c30bcaf22440d5204eb6b9c4362b57cf`.
- Studio workspace inspection had succeeded before cancellation. No duplicate CAS or capability promotion occurred. Rollback retained the previous reader state.

### 2026-12-24 · live uncertain ledger advance recovery

- Production caller ran with `CW_LIVE_INTERRUPT_LEDGER_INSTALL=1`. Invocation `594b819b-8c1f-49cf-9ee4-67366bf8fd4c`, attempt `42fe8e1c-4487-41b5-b721-c393c0d2c6de`, claim `add3eb14-d664-4d87-a583-911a8fdbda96`.
- The interrupted ledger install was reconciled as `UncertainAdvanceRecovered` with generation `1` and `casRepeats=0`. Ledger SHA `03db1368ff8b492a9e6859719d2214f3b50c4973764a2025bca8ae4172c9fce6`, workspace SHA `7b3f0df04738c88ef40c01d6949e50531e81b4427e94ed168ba3ea0c72557ff8`, applied-run manifest SHA `616cfd6bced8e8e8863d4ace4eaa37a1e38717c05959ae141bea0c2291507602`.
- Recovery reused the original attempt and claim and produced no duplicate CAS. Studio workspace inspection had succeeded before the interruption, while publication remained bounded by the recovered receipt.

### 2026-12-24 · live ExtendedLocal CrossProjectIntegrated

- Route: production Host → HB/Core CompilePipeline → Local admission → one CAS → Studio applied-run/v2 draft 1 with `ExtendedLocal` policy.
- Invocation `33dcce84-5956-4dac-aa96-2fa9687f024e`, attempt `f012508c-7b58-4604-81d4-da724547421d`, claim `c8ec1223-0c2d-4909-828d-f87757487630`, authority `Local`, generation `1`.
- Result: `CrossProjectIntegrated`, `writerReady=true`, `integrated=true`, `publication=Committed`, capability SHA `4463358883ba3b63ced4570f6adff8e72388d8dfd5a6cef4425f79acda6f5ae3`.
- Receipt pins: commit `834d08fb026e0247c3039b7804506f6ac78a8d911dac96a395d9862962469db8`, ledger `9a604d24b04f7f069d94a44fccade142f7b349b7e328dbf26fdb3070bbd90cc8`, workspace `744041cac34564fa048c63594106d0e52f87a3df124519c38165c3afb098c9b2`, applied manifest `b4e57da5e2630d9dfc9849c27961477efd404f074492b17ebd0e675f0e162753`.
- Studio workspace inspection and consumer acceptance succeeded. This evidence is scoped to the pinned ExtendedLocal policy, attempt, claim, ticket and binaries.

### 2026-12-24 · live Local store lease renewal

- Production caller ran with `CW_LIVE_RENEW_STORE_LEASE=1`. Invocation `039e0112-c249-4b36-9bd0-66db11e03ae6`, attempt `aab42ac5-e8be-4a84-8d35-806f7566ece6`, claim `19c17c78-8904-4419-a563-5635e9820966`, lease `5ebbcbd3-a1a3-4afd-843b-56adf67761f0`.
- Lease renewal preserved capture SHA `fda887449295e612258fcc52d76a33db78221ae1dd2ecc665a532f1081e63165` and completed before the pinned deadline. The same attempt then completed `CrossProjectIntegrated` with generation `1` and capability SHA `43536018015205acae39a2889b04055b15bee4045db3031d7a96c44602123ff5`.
- Receipt pins: commit `467204aaecc41d87f795b7be7c7ae03ba02b8f1a56ac5de09a05cc9193493ac8`, ledger `aff06cdab314a983aeba4d2f529f2994db1f30aa610914edd1a6d87b2da31eaf`, workspace `665d948f115d52ab0136060a2b19f3c8a7e561f29435dc034e2b20fd24843ee6`, applied manifest `df0a0816bb081d9a6843c7c64aca1bbacc4c855e22ed78dc5e19d627855c86be`.
- Studio workspace inspection and reader acceptance succeeded after renewal. Capture, lease, request and snapshot pins remained bound to the same attempt.

### 2026-12-24 · live GC active-reader preservation

- Production caller ran with `CW_LIVE_GC_ACTIVE_READER=1`. Attempt `05b08ca4-7684-45b7-93f4-f1798d8f6100`, invocation `62223528-eda8-4ded-890f-165f4728d32e`, claim `71c69f92-9bb1-43c2-aaec-f82ff9f043f2`.
- While the capture was leased and read, Local GC ran. The capture SHA `e351515bec5c32e5ab7015f494a6f93564fb3330aa3014883a7bd2c365a047e1` matched the post-GC readback. The same attempt then completed `CrossProjectIntegrated`.
- Receipt pins: capability `71a5840a51163eaa0e8474a93215b46c44b7d373a56e986c28082d1ebc27c4d1`, commit `229d435e31054673dc261406d337672ecf196c0191e04683ae94860e50f91077`, ledger `d07a5bacf9c044e04ec53a5f442541ae0aefe0e35e31cf940c28ab0ec2f998fb`, workspace `88920cc1fb710b9febc44159a0cbc3a3eb93d97a239de966761921e26fb8ab34`, applied manifest `4f155e89b2f520c2af2d4bede1d05b1521f362b7f69bf4f40ba722e415e47585`.

### 2026-12-24 · live released-capture reclamation

- Production caller ran with `CW_LIVE_GC_RELEASED_CAPTURE=1`. Invocation `ffea0bb3-3ca1-4841-a3c9-0d6fb60dc93d`, attempt `58563039-ccc9-42ab-921b-e688e434c2bf`, claim `600664e5-661c-4319-9878-dce873c4cb71`.
- After Host scope release, the retained stage became unreadable with `ObjectDisposedException`, the unleased capture was collected, and the caller returned `GcReleasedCaptureReclaimed`. Capture SHA `70b737a0540c2c56841217a3fe43f38b5c93df73ae5da1a4dcbf700673e1002a`, retained-stage SHA `82a4d10c1c2f701a97d13fc9812fdc248a1b6e51a1cfeec0ed8481e3b904be05`.
- No publication, CAS commit or capability was created after lease release. This confirms reclaimability and bounded post-scope refusal.

### 2026-12-24 · live authority revision observation

- Standard production pass used `CW_LIVE_OBSERVE_AUTHORITY=1`. Invocation `69091c07-b35e-489c-9b02-14c25f19f861`, attempt `614d8e73-9684-4a7a-9a66-551c54325a93`, claim `c1314515-32ac-4b12-aed1-10c345dd39f5`, generation `1`.
- The fresh authority root was created for this attempt and the final `authority.v1` SHA was `027f4ca68d791a732903f4f17b099d5d38ce1679c15a7960ba35181f4c3cdb12`, matching the ledger SHA. The resulting publication was `CrossProjectIntegrated` with capability `f09509f22f678a31a6644159feee5d5646562a1d9233c78af69a07ce244cb035`.
- Receipt pins: commit `66104e0b48163e5af68c496941c48a98d36ad1ec95f3ce2cec5253477998223f`, workspace `1a010ef6c2ad487d6b224318f45f8276d9ab3e492f1fb1faa2ebc0ff707e2765`, applied manifest `1db81a35e86704f9b55a960dca1733d687f170fefff5a5cb594ddb36d645016f`.

### 2026-12-24 · authority revision output fix and verified live tuple

- Production caller `tools/LiveLocalPublicationCaller/Program.cs` now emits `openedAuthoritySha` and `finalAuthoritySha` in successful `CrossProjectIntegrated` results when authority observation is enabled.
- Release caller build succeeded with 0 errors and two existing CA1416 warnings. A fresh Standard pass verified the new output: invocation `7921ede6-bf9c-4e87-83b7-6a10a4fe4d8e`, attempt `483257d6-f296-4fbc-a012-6d73a899d60e`, claim `192614bf-0d02-4a46-9e09-fefc2a0a5d73`, opened authority SHA `fa5ce8e3680aa3a84674614536b86daa2f99ea24a971d6cbdda84bc03c3eab10`, final authority SHA `8e39eb7fd2d8c64e844b2e3bb9f713195d6a9a91f95b778e819c45c4628e172f`.
- Result was `CrossProjectIntegrated`, generation `1`, capability SHA `0b0763275fb6e349cf31b8755cc549de87cbe5aaf9bcdf223c5383e18fd0e816`, commit `23781359f31adde45f818b4704cb20055c73184986c7ed02e1978d55023f60d7`, ledger `8e39eb7fd2d8c64e844b2e3bb9f713195d6a9a91f95b778e819c45c4628e172f`, workspace `536fb7e3391dc8a9ba8473f0172c18255a9862d265a8f7e591ceedd4578e92b1`, applied manifest `61dd25811b54840b3d435a9f52c7d54eb8a839309fd0cc8f20d11d1c35fa0541`.

### 2026-12-24 · caller source inventory

- Updated caller source `tools/LiveLocalPublicationCaller/Program.cs` SHA `2077ef0900cf8378afa843529d71889191157d18b0f1591a27eaf1d3cf429ab9`.
- Release caller DLL SHA `772189ef8575f81fc0afe7536a52e3d5d69ba681618abe3759ef60564f69de4d`.
- Build command used `dotnet build tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj -c Release --no-restore -p:DefineConstants=STUDIO_BRIDGE_LOCAL_PUBLICATION_V2` with the pinned ToolProviders reference. The build had 0 errors and two existing CA1416 warnings.

### 2026-12-24 · post-pin Standard smoke

- After rebuilding ToolProviders with the current bridge pin, the production caller completed a fresh Standard live pass. Invocation `453e86b6-eb1d-4ae8-823d-21febefd1803`, attempt `225ae6fe-bfd5-4815-8497-fd637eeccead`, claim `6f126e91-2da9-4c35-a350-15cca9d99f72`.
- Result was `CrossProjectIntegrated`, writerReady/integrated true, publication committed. Capability `80667b0fff2c75ee3ec832280b5a878cda1cecaab12dac9a4a72695ae24233f6`, commit `64ce1af97be6ce53efa255a0bdabd894ea232a2683ff95ddab54673248326909`, ledger `ca16b6d1b72869d6bb584d532a92600143937597f7873eb0e7a6f705058dae89`, workspace `9c6ba74be88cf11c7eb0a580f4976485fad45da1e52575ffb7815e6b6ab75ae4`, applied manifest `4c1611dca7e6fe3380bc31e5c4f1c3da46c93738951ac8c84e8457aeaa86abe3`.

### 2026-12-24 · PQ-15 physical runtime-lock assessment

Studio production already validates runtime lock SHA pins, dependency closure, SDK/RID and installed paths through `CSharpHlsCaptureRuntimeSnapshot` and `GeneratorRouteHost`. PQ-15 remains `Blocked / NotRun` because the current collateral lacks an independent supplier release manifest, issuer-backed package identity and signed installed-byte inventory linking package → installed bytes → selected OpenROAD runtime. No physical qualification or supplier approval is inferred.

### 2026-12-24 · PQ-13 independent sequential intent assessment

Studio integration contains snapshot/BIR/HWIR and implementation pin readers, plus mapping mismatch refusals in `CompiledDesignCatalog` and capture binding readers. PQ-13 still requires an IP-owner and Architecture signed sequential intent that independently binds raw intent SHA, domain HWIR SHA, implementation ID, ports/protocol/latency/reset, provenance and mapping for the exact instance. No such independently signed intent package is provisioned. Status remains `Blocked / NotRun`; existing artifacts remain CandidateOnly and do not transfer qualification across instances.

### 2026-12-24 · PQ-14 supplier release assessment

Studio and Actual8080 collateral include local license files and runtime provenance fragments, but PQ-14 requires an independent supplier release digest, provenance chain, license/SBOM inventory and signed composition tying every physical component to the delivered collateral. No issuer-backed supplier manifest or signed component inventory is provisioned. Status remains `Blocked / NotRun`; existing collateral stays CandidateOnly and does not imply supplier approval.

### 2026-12-24 · PQ-16 independent observer assessment

Studio has bounded readers and physical pin correlation, but PQ-16 requires an independent observer linking the original attempt, actual policy, inputs, limits, outputs and physical reports. Current evidence is producer-reported and lacks an independent observer receipt plus complete attempt-linked report set. PQ-16 remains `Blocked / NotRun`; existing physical artifacts stay `CandidateOnly`.

### 2026-12-24 · PQ-17/PQ-20 verdict assessment

PQ-17 remains `Blocked / NotRun`. Studio has bounded publication and candidate readers, but no independent qualifier verdict with trusted signer, subject digest, verifier identity, evidence list, validity/expiry and scope. No G5 decision exists, so CandidateOnly cannot become IndependentlyQualified.

PQ-20 remains `Blocked / NotRun`. Ordinary Local `CrossProjectIntegrated` evidence covers G4 runtime behavior only. The required complete profile package lacks G1/G2/G3 protected evidence, independent G5, signed deployment/controller records, and COST correlation. No profile acceptance, downgrade promotion or qualification status is inferred from the ordinary Local capability. Native/Race remain NotRun.

### 2026-12-24 · PQ-07/PQ-08/PQ-12/PQ-19 protected-host assessment

The protected-host phase remains `Blocked / EvidenceUnavailable` for all four gates. PQ-07 lacks deployment-issued credentials, independently pinned server/client DER certificates, TLS 1.3 mTLS runtime, revocation and shutdown/replay evidence. PQ-08 lacks an approved GuestSupervisor with observable final guest pidfd/lifetime, pinned image, UID/GID/cgroup and exclusive IPC endpoint backed by signed deployment and containment policy. PQ-12 has Local receipt and recovery pins, but lacks an independent authority signature binding invocation/challenge, attempt, manifest, input/snapshot identity, applied pins, outcome and publication. PQ-19 lacks an authority-issued distributed host context, audience/session lease, protocol replay/idempotency receipt and signed deployment owner evidence. Existing ordinary Local capability is not promoted to protected qualification.

### 2026-12-24 · UI-RP-21 cancel and stale attempt binding audit

Studio UIv2 already binds asynchronous operations to owned cancellation tokens, producer tickets, workspace revisions and accepted session identity. `StudioRoot` rejects stale graph callbacks by session/revision, clears stale accepted captures, and preserves cancellation outcomes without admitting a matrix or publication. The existing runtime applied-run attempt and claim pins provide the reader-side binding. UI-RP-21 source review found no production gap requiring a contract change. Release UIv2 build with `--no-restore` completed with 0 errors and 161 existing analyzer/Reactor/CsWinRT warnings. UI-RP-21 remains implemented at the production code level, while UI smoke remains `NotRun`.

### 2026-12-24 · UI-RP-22 append-only attempt history audit

Studio UIv2 production already implements append-only policy attempt history in `Evidence/PolicyAttemptHistory.cs`. Each accepted refusal/publication/backend-failure record is serialized under a per-workspace mutex to a bounded local file (`16 KiB`) through write-through staging plus no-overwrite `File.Move`; an existing attempt identity is either idempotently recognized (including the documented v8→v9 checkpoint enrichment) or rejected as a conflicting history entry. Reader-side validation rechecks filename identity, workspace/attempt binding, schema/version invariants, digest/evidence links, local-path/no-link policy, duplicate attempt files and bounded corruption/unavailable counts. `VerificationWorkspacePage` renders the bounded page and preserves an explicit persistent-history-unavailable outcome when append cannot be completed. No production gap was found; no source change was required. UI-RP-22 remains implemented in UIv2, with UI smoke still `NotRun`.

Release build command: `dotnet build src\\CircuitWeave.Studio.UIv2\\CircuitWeave.Studio.UIv2.csproj -c Release --no-restore` (2026-12-24 04:33 +03:00) — succeeded, 0 warnings, 0 errors.

Bound/schema note: the explicit revoke API adds no untrusted payload. It reuses the established five precommit applied-run document limits (65,536 bytes each), outer workspace manifest (4 MiB) and runtime inventory (4 MiB). Refusal evidence schema `circuitweave.local-host-lease-revocation/v1`, length 2,575 bytes, SHA `b2f5fee2f15b58b7f6a452495ccb71336170ee12a96307425a04170fbf24f542`.

### 2026-12-24 · Local Host lease revocation after CAS · live refusal

- Editor: Studio caller and handoff; paired Core/HB evidence appended to `docs/roadmap/RepairPlan/handoff-core-hb.md`. ID `local-host-lease-revocation-cas-first-20261224-06`. This is a separate fresh Host authority and attempt after the revoke-first live run.
- Base HEADs pinned into the runtime capability: Core `0e5faee3c680859902c0b5274827d376998e92b7`; HB `6cd174d007fb93543ecf713f5f1c8ab3d99fc430`; Studio `37f50b406358818af811d5ab09a7e3c7758cf289`. Studio working tree had concurrent ToolProviders/Actual8080 changes; only `tools/LiveLocalPublicationCaller/Program.cs` was changed in this entry, and no concurrent work was reverted. WinUI was not inspected or touched.
- Source and binaries: caller source SHA-256 `089eacddae56f450708ff37a17572db3c53c91d3d2916128d9508061049f0e43`; caller Release DLL `c7f6e8092f402f57aa385f4c13d6bd57b8dd7a358671bb83b6e0f29477923b8e`; HB CSharpCapture DLL `1cb21785a70144375e36f0d0710474fd61a5f5294ae302e0a432eca9c203774d`; ToolProviders DLL `7aca6342ebd9641bbb228547604dc5ea6c0147781cf2d692142b19c31dd10f31`; pinned Core CLI image `b71bd269c8c5932d0468bc1b7d9505eafda098aaefb2c551778562dc62ec6f7a`; Host-owned producer provenance file SHA `79be32814c252b3c181f687d81521bb2058c1810993be7c4098627051e121ec3`, producer source snapshot pin `bd6214b3ee870dbe174a67fdeea2de0d85dcfab8e829ea3f145af662b29069a9`.
- Build: `dotnet build tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj -c Release --no-restore -p:BuildProjectReferences=false`; 0 errors, 2 existing CA1416 warnings. SDK `11.0.101`, `net11.0 Release`. Runtime command: `dotnet tools/LiveLocalPublicationCaller/bin/Release/net11.0/LiveLocalPublicationCaller.dll` with `CW_LIVE_REVOKE_LOCAL_LEASE_AFTER_CAS=1`, `CW_LIVE_OUTPUT_PARENT=C:\Users\Yuriy\Desktop\CW-S2\local-host-lease-revocation-cas-first-20261224-06`, `CW_LIVE_PRODUCER_PROVENANCE=C:\Users\Yuriy\Desktop\CW-S2\expiry-pins-20261224\producer.json` and the three full revisions above. No tests were run.
- Route/result: production Host → HB/Core CompilePipeline → Local admission → one CAS → Studio `StudioTrustedPublicationAdapter` → `applied-run/v2` draft 1 accepted. Invocation `25b1272c-ad1c-441e-b2f9-9728fdcb282c`; attempt `9a06df34-e759-4ec4-ab1b-9b08fcb64ff4`; claim `24418bbb-14b8-4609-af96-7cab0f7ef449`; lease `b801c169-bd24-4d9f-9d89-f4457028ca10`; deadline `2026-12-24T11:12:20.6204523+00:00`. Standard / Engineering, authority Local, generation 1. Request `97d6a944d31511b6bbe67ed1bfe19ca632a67c944bfac8386509cc59e5753df6`; capture `9f8325174ad0644df372f06c07bb414328b9d46482a41bad4f9241793238fb5f`; snapshot `0d7cc38b55007cdef0f3a4138aac92fe7df78c2e34109f48d836b0ac2322630f`; policy `790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4`; producer pins as above. Predecessor ledger `2e35a5477b121b0e5aebb1b62590942f53579331eba55023cb2004df3eba4c68`; admitted authority revision `cd4f1f702da5de362d7f98f556b14e8dbd9562685e948325c0cb0fbe5bfdb0a5`.
- Six raw precommit document pins and byte lengths: policy `790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4` (368), session `f659f38bad750c33def6e9ea4985a07e169c8f69cf8a8ad27090986c0b014bea` (895), execution `6e88ce6d7bc328a24fe9fb4abecf9315f4baa89d5db5766c3fe0d3e125d4b6d2` (1222), result `1b4d03a13df0198d65a43529307f98176b494e3652ab5e1b3dc238dfd1ec0ba6` (397), applied-run manifest `0490ce0dd74d9e8425640908c0289ba9298bc65b9d9e15e7a11731f46102c99e` (569), outer workspace manifest `c952222471beabeac2cff5ca0a8232c78ca2aaf697d95f00df35efca904655b3` (3643). Commit raw SHA `d31d6e88dd721640fdfd234fc3c2ded31b7b08be7229812b8a8407a23cac305f` (364 bytes). Existing bounds apply: five precommit docs max 65,536 bytes each; outer manifest and runtime inventory max 4 MiB; six-document reader schema remained unchanged.
- CAS-first boundary: after the single CAS and successful reader acceptance, the same original Host authorization was passed to `RevokeAuthorizedLocalLease`. It returned bounded `System.IO.InvalidDataException`, `Lease revocation does not match the original Host authorization and admission.` Authority raw `authority.v1` SHA at CAS and after refusal both equal committed ledger `2f066caffb299e2cf6f132eeff4c98341f39d363ff8c837be17ea363356ae73f`; generation 1. Capability raw SHA at CAS and after refusal both equal `c7a76031a385570f7786a2afd031f7a468da1d881da62da9087bd6e671a1a705`. The caller then finished `CrossProjectIntegrated`, `writerReady=true`, `integrated=true`, with one capability and one accepted commit. Refusal evidence file `local-host-lease-revocation-after-cas.json`: 2,977 bytes, SHA `f94b026224a280480a5b07336bdd6cb83b39ea587bb1525c0b2261255f1b0068`. Output and authority are retained under the run directory above.
- Diagnostic attempts are retained and explicitly not counted as integrated outcomes: attempts `69bbf8b4-bf5d-4962-9f9f-df75c807c8d9` (invocation `6213dab0-fad5-4c05-8099-d452c0df8afc`, claim `492ed754-89da-41ad-a425-c873b0e6078a`), `39b630b3-4dbb-4f64-81ef-08d682e3ec72` (`f35daf9d-4967-4146-9945-0946b290a70a`, `8d0676b3-0980-4e02-9cd4-4afed93aed9a`), `de3329a4-14f6-40d9-b150-8cc3009d8165` (`2b13786d-56be-4e26-bb8e-bb5031bbae4d`, `7b5094cf-a5f9-4ce9-972a-84d4da35d8e4`), `e5723ba8-6d61-48c6-89df-dfb4bbcdc5bd` (`f5e74e3a-96ed-4f58-957b-98729199c450`, `2658b96c-e30f-4959-b7ac-e26fce9ef3aa`), and `a909a86c-09e6-4686-9eb2-47c6e3433493` (`e8a5a738-9207-4a1b-a016-601e8f414d72`, `45182548-8206-4d71-b549-1969cde06c96`). Each reached the real CAS and Studio delivery; caller instrumentation then aborted on a mismatched expected refusal predicate. Their capability files were not promoted. Final raw authority SHA values respectively: `aee5358fc6e98cbfccc91e1dd8423fb1299f6dcef404229c75cf3497d750c45d`, `3974d38d78a898fc09093aca948aae0b3113e748b0a53e6ac5eefb5119f4e337`, `937219f6d139c33fecd2dcb9e916fe4672bfa2cbd15275ce5cdd000156e73ceb`, `1a712a9c19c3489247b3c51a6dc9d56277421b225d422aef785d028d147ab6ba`, and `2976636c5c9f3b7ab84fc9d71cd2557b080b85a7d1365dd2ac8a266d70f7f540`. These real commits are not hidden or relabelled; only the final corrected attempt is the qualifying bounded-refusal evidence.
- Rollback/acceptance: revoke is opt-in. The normal Standard route completed after the refusal; `CrossProjectIntegrated` applies only to this exact invocation, attempt, claim, ticket, policy, producer provenance and pinned binaries. No X2, Protected, LegacyStrict success, physical qualification or whole-CPU RTL claim follows.

### 2026-12-25 · PQ-15 local OpenROAD profile audit

- Editor: Studio. Queue ID `PQ-15` returned to QualificationTrustPlan; full static inventory and scope are recorded in `CircuitWeave-main/docs/roadmap/RepairPlan/handoff-studio.md` under the same ID. Studio HEAD `484ad95ba029b3d3aba1477f749bea1a1a0d85cd`; Core HEAD `fe1f14282a436d3f1684681b7b50f3c2b48c59ce`. Profile SHA `8e5cb9e83250fcf0037a869e3443bc82f2fb857c2fd1a1741a5f7cdb7cd64824`, lock SHA `fe1f321f1b93f922200968146c8725835bebceb0d1bbb7a6546e9873eb4ef78b`, identity `db3d3dc20fa3eddd2c97a02102da6bb2ba6906f01dff658db9732f76d8739aa4`. All 458 listed files matched locked lengths/SHA; selected Liberty and two LEFs matched their profile pins.
- The full `OpenRoadWslRuntimeSnapshot.ValidateProfile` accepts this exact lock/identity pair. An earlier interim claim that the validator necessarily rejects it was incorrect and is withdrawn. Static comparison is not execution of `CaptureAsync`: production capture remains `NotRun`, as do supplier approval, independent DRC and G5. No physical qualification or Local capability status is changed. No tests created, changed or run; WinUI untouched.

### 2026-12-25 · PQ-15 · production OpenROAD runtime snapshot capture

- Editor: Studio; queue ID `PQ-15`, Release owner remains responsible for qualification. Studio HEAD recorded after capture/handoff `66a0422fa88d46b38a6d93de306d489b7b7d8001`; Core HEAD `313fc8792792ee536c399a5a0ff2cea644d63d05`. The exact HEAD at the final build instant was not captured; do not infer binary-to-HEAD identity. Final executable/source/provider are pinned below by raw SHA. Worktrees were clean when checked after the capture; no WinUI path was inspected or touched.
- Direct operational entry: `tools/LiveLocalPublicationCaller/OpenRoadRuntimeCaptureProgram.cs`, conditional `OpenRoadRuntimeCapture=true` item set in `tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj`. SHA-256: source `8ED5C0493203360E8F2BCEB6B9255E0F199CC53CD8C711DE31ACB015052BAFBF`; project `77C9B6C49E972ECC1138C655EACF36FBF1DF999E8E6584C2E829C1E94C5AB8B6`. It directly invokes `ExternalToolProfileReader.ReadAsync` and `OpenRoadWslRuntimeSnapshot.CaptureAsync`. Production API sources: `OpenRoadWslRuntimeSnapshot.cs` SHA `A4A7BF5D1770D75A63FEE02869A375B03421FEF4FF4AE821CFA5ADBE7635276F`; `ExternalToolProfileReader.cs` SHA `256FE81E2B7D60E2DCA28C68B4954C5441046463DEAE3B62332C605C3E7C1ECD`. The normal caller source was restored to its ordinary entry path; this capture file is compiled only in the explicit operational mode.
- Build: SDK `11.0.101`, `net11.0`, Release. Exact command: `dotnet build tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:PinnedStudioLocalProvider=C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\src\CircuitWeave.Studio.ToolProviders\bin\Release\net11.0\CircuitWeave.Studio.ToolProviders.dll -p:PinnedStudioLocalProviderSha256=4DCA155A9CF340B9087155386AF65BC7717E9C10776CDC32F1BC89B442D4A1E2 -p:OpenRoadRuntimeCapture=true`; result 0 warnings, 0 errors. Built capture DLL SHA `DE7D83684B7553031FB4C2B4AD8A567623FE0F7D26E2EFDF1771D88F776501F1` (21,504 bytes); deps SHA `15D3B36790C6995EB1D40361D90F8232018839931D458F697C97E2428C3F01FD`; runtimeconfig SHA `7BAAA10DC21F2A7CF009E76DE09F1A2F706CDFB2139AF15629791D7D2CB7FD4F`. Provider DLL SHA `4DCA155A9CF340B9087155386AF65BC7717E9C10776CDC32F1BC89B442D4A1E2`; host `C:\Program Files\dotnet\dotnet.exe` SHA `918CD72751776DB91AE11360944A7A559235320D243751321ED04BCAA390A962`. No tests were created, changed or run.
- Runtime command: `dotnet tools/LiveLocalPublicationCaller/bin/Release/net11.0/LiveLocalPublicationCaller.dll`; environment `CW_OPENROAD_PROFILE_PATH=C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\external-tools.local.json`, `CW_OPENROAD_CAPTURE_OUTPUT=C:\Users\Yuriy\Desktop\CW-S2\pq15-openroad-runtime-capture-direct-final-20261225\capture.json`. The call returned `CaptureAccepted`; this is one in-process snapshot API call, with no external process handle and no OpenROAD physical execution. Host timestamp persisted as `2026-12-24T14:36:49.9659452+03:00` (verbatim host clock value).
- Selected profile raw SHA `8E5CB9E83250FCF0037A869E3443BC82F2FB857C2FD1A1741A5F7CDB7CD64824` (121,783 bytes); lock raw SHA `FE1F321F1B93F922200968146C8725835BEBCEB0D1BBB7A6546E9873EB4EF78B` (80,872 bytes); runtime identity `DB3D3DC20FA3EDDD2C97A02102DA6BB2BA6906F01DFF658DB9732F76D8739AA4`; expected version `26Q2-1164-g08f67ee5ec`; distribution `Ubuntu-24.04`. Collateral pins: Liberty `EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9`, technology LEF `8E99B4E8B016DB0713029EBCAE6B2CC2AEDD9C2C49682E2F23521DD0B1A2085E`, cell LEF `44180AAA0068B1FCB0789F128B090304C01AD48F511D3F7AFA66C90B3E176EC5`. The output schema is `circuitweave.openroad-wsl-runtime-capture/v1`; observed 458 files, 233,367,374 total bytes. Production bounds: profile 131,072 bytes, lock manifest 1,048,576 bytes, at most 512 files, 134,217,728 bytes/file, 536,870,912 bytes total; serialized output at most 1,048,576 bytes. The profile read handle was held read-only and its bytes rehashed after production profile parsing and after capture; the profile reader checks path components for links; output used a fresh dedicated PQ-15 directory, rejected reparse ancestors, and `FileMode.CreateNew`.
- Final raw result path `C:\Users\Yuriy\Desktop\CW-S2\pq15-openroad-runtime-capture-direct-final-20261225\capture.json`, length 84,921, SHA-256 `5DDBDD5E555790B96FB71DE886FE1C3C2AA3505D3EE84968AF9016B6C2AE3FFF`.
- The captured locked OpenROAD payload executable is `usr/bin/openroad`, length 89,508,784, SHA-256 `FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3`; it was inventoried and hashed, not launched.
- Earlier two raw runs are preserved separately and explicitly not promoted: first pre-review output `C:\Users\Yuriy\Desktop\CW-S2\pq15-openroad-runtime-capture-20261225\capture.json`, SHA `402E028523DF9B99D326D5A0E7497F2B119DF931C919D6C03F1898E7A4D3BD2E`; second pre-review output `C:\Users\Yuriy\Desktop\CW-S2\pq15-openroad-runtime-capture-20261225-final\capture.json`, SHA `7E291A10337A6CD621AB78A3F7A2ED22689CE7BA5786D4ED2F35AEA2F514E7E6`. They also reported 458 files/233,367,374 bytes but had not passed the final source review and are not the PQ-15 promoted capture.
- Outcome boundary: runtime snapshot consistency only. Supplier signed release/approval, physical run, independent DRC, G5, and PQ-15 qualification remain `NotRun`/`Blocked`; Standard Local integrated status is unchanged. No qualification/capability is promoted. PQ-15 returns to the queue for Release-owner evidence; rollback/refusal is to keep physical qualification unavailable until those independent gates are supplied.

### 2026-12-25 · Actual8080 CandidateOnly workspace reader

- Editor: Studio. ID `actual8080-studio-workspace-reader-20261225-01`. Studio HEAD `5318ae6b3a66f0d670b4b184a4f23386cf1c3d24` at start; sample files have local edits. A sample-owned operational CLI invoked production `StudioWorkspaceLoader.OpenPinnedAsync` with the previously recorded project SHA `be0d681f29c537bc9d28c17861196ebad62bf085c49b26657e0e6c6a487354c0`. It accepted the project and 11 pinned artifact rows; log SHA `6ddc13d6fb35a3a35a11a89ad17dd5cbf713505e7cd6c7d8db312d99cce087b3` at `C:\Users\Yuriy\Desktop\CW-S2\actual8080-reader-admission-sample-final-20261225.log`. Exact source, DLL SHA and command are in `samples/Actual8080/handoff-actual8080.md` under the same ID.
- The final sample-owned CLI build used `--no-restore`, but a subagent had already run restore for the new CLI outside the requested configuration. This violates the requested no-restore constraint and the final build reuses those assets; a clean no-restore bootstrap is not established. No tests created, changed or run; WinUI untouched.
- This is workspace reader acceptance only, not Host-owned ticket/lease, CAS, applied-run/v2 reader, publication, independent semantic verification or Integrated. Those gates remain `NotRun` for this candidate. Normal project pointers remain unchanged.

### 2026-12-24 · Packed Host CandidateOnly Studio reader

- ID: `local-packed-host-admission-material-20261225-01-reader`. Scope: proposed authority-free packed candidate material only. Studio HEAD at handoff `bf859832eab79eb83aa7b21715a76b24bdaed70b`; Core HEAD `bb876c0f2e68e79b1fae9b65fc46dcad05ff8b3b`; HB HEAD `82d9776aaddf82b476ba33acd8284636d283aefd`. Local trees contain concurrent changes; this entry owns only Studio Integration reader, ToolProviders wrapper, and `tools/LiveLocalPublicationCaller` reader mode/project exclusion fix.
- Studio sources and SHA-256: `src/CircuitWeave.Studio.Integration/StudioPackedTransitionCandidateV1Reader.cs` `4D485D4F0951C15D4E72A0767C57F1CC91F042826E3D0D7A1C2D0837240A814C`; `src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.PackedCandidate.cs` `D16E652FEF61A2FF577A375A5DBF743B6ED6379A099B42ACA9629AF7F6B6A4F8`; `tools/LiveLocalPublicationCaller/PackedCandidateReaderProgram.cs` `6F3A2A398BF66FD195C039B8BB2683AF6C4D86CC3DE32068313E349769B22E5C`; caller dispatch `tools/LiveLocalPublicationCaller/Program.cs` `98FB6B20AE6805AE879F8CB4788F67138FFC7DD7D7BA07D05A2365DB3AD0AE37`; project compile exclusion `tools/LiveLocalPublicationCaller/LiveLocalPublicationCaller.csproj` `4BBE29678B7615731A682A4DB5BE781EAB3321D88369A032A7203DD89C49E253`.
- Public entry is Integration `StudioPackedTransitionCandidateV1Reader.TryRead(StudioPackedTransitionCandidateV1Documents, StudioPackedTransitionCandidateV1ExpectedContext, CancellationToken, out ...)`, called by ToolProviders `CSharpHlsProducerHost.DeliverPackedCandidateForHost(...)`. Caller uses HB `LocalProjectHost.CompilePackedTransitionForReaderAsync(...)` under an explicit `CW_PACKED_CANDIDATE_READER=1` mode and pinned ToolProviders reference.
- Raw material inventory: Host intent, capture envelope, snapshot request, semantic context, optional policy, optional producer provenance, prepared receipt, prepared binding, stage receipt, transition companion, HWIR and RTL. Independently checked request/intent SHA; invocation/attempt; project/Core pins; capture, snapshot request, local snapshot, context, companion, method/profile, source SHA/bytes/path, policy and producer pins; receipt/artifact lengths and SHA; Host deadline. Capture `physicalPath` must equal canonical Host `attemptRoot/src/<sourcePath>` using OS path comparison. Host callback reopens and rehashes each raw file. Producer raw document and provenance/source pins are all-or-none. Packed width bound is 4096 (aligned to Core), ports/fields <=16, source <=128 MiB, snapshot request <=384 MiB, context <=12 MiB, intent/capture <=4 MiB, prepared receipt/stage <=65,536, binding <=256 KiB, companion <=65,536, HWIR <=8 MiB, RTL <=16 MiB.
- Both the reader result and caller report `CandidateOnly`, `Admission=NotRun`, `Publication=NotRun`; no claim, lease, ledger, CAS or authority is constructed. Existing `applied-run/v2` six-document reader and publication route are not changed. This reader cannot set `ReaderReady`, `WriterReady`, or `Integrated`.
- HB SDK pin supplied for integration: `C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\bin\HardwareBridge.CSharpCapture\HardwareBridge.CSharpCapture.dll`, SHA-256 `7EAA61B53DA13AF7FCF02CFDC1C0D17291E550946FC46592FFDF91FE433E0C28`. Built Integration: `dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -clp:ErrorsOnly`, 0 warnings/errors. Built ToolProviders with `dotnet build src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj -c Release --no-restore -p:BridgeLocalPublicationV2=true -p:BridgeCaptureAssembly=<pinned HB SDK path> -p:BridgeCaptureAssemblySha256=7EAA61B53DA13AF7FCF02CFDC1C0D17291E550946FC46592FFDF91FE433E0C28 -clp:ErrorsOnly`, 0 warnings/errors; DLL SHA-256 `9C0FD3233ACC0B816675B558E9E987E07F27301B49FE4F981B5525202CFA910B`. Caller build with `--no-restore -p:BuildProjectReferences=false -p:PinnedStudioLocalProvider=<ToolProviders DLL> -p:PinnedStudioLocalProviderSha256=9C0FD3233ACC0B816675B558E9E987E07F27301B49FE4F981B5525202CFA910B` completed with 0 errors and 3 platform analyzer warnings; caller DLL SHA-256 `4EE0934CCB666846F9EBE931F6E3A9C760F0D9F32B950B4682EC9EAD34D4BAF7`.
- Runtime outcome: `NotRun`. The operational caller mode compiles but has not been invoked with a fresh Host context, companion, project/tool pins and retained capture. No live reader acceptance is claimed. On any failure, return bounded refusal/exit failure and retain the prior reader/refusal; do not promote candidate state or modify applied-run capability. No tests created, changed or run. WinUI not inspected or touched.

## 2026-12-26 · studio-pass-journal-publication-20261225-01 v1 · Studio response to A1/Host

Editor: Studio Integration. Observed owner HEADs: Core `f84f47e9a04becaa9ba5209daef03706b0db835b`, Studio `6327f4a07e8da16723dea60a3523bf2a98a9b579`, HB `ec0215926494728ac4f7ed998849c5e8335571df`. Scoped Studio Integration/ToolProviders paths were clean at recheck. This entry replies to the matching A1/Core journal proposal; it does not activate a reader or writer.

Studio accepts the following Host `ExpectedContext` field names as a **Proposed field shape only**: `candidateArtifact={artifactId: "cw-int09-hwir", byteLength, sha256}`, plus separate `selectedRootId`, `inputSnapshotSha256`, `outputSnapshotSha256`, `manifestSha256`, and `publicationRevision`. Host must independently issue and pin that context for one invocation/attempt and the same verified commit. It must include the exact outer manifest/revision binding and independent original input snapshot identity. The output snapshot/manifest hashes currently reported by the producer do not prove that commit binding. No seventh applied-run/v2 wire document is approved: the five ordered role documents keep `cw-int07-hwir-after`; the full `cw-int09-hwir` candidate remains a separately pinned sixth artifact in the reader context. Strict decode, Evidence removal, byte-exact candidate-to-after comparison, then journal post-domain digest comparison are the proposed validation order.

Studio accepts the proposed shared wire identity `hwir/v0.1`, canonical domain `CircuitWeave/HWIR/canonical/v1` plus LF, and Core `CanonicalHwirSerializer` as a **codec proposal**, subject to deployment approval of exact HWIR and Contracts assembly identities, lengths, SHA-256 values, versions, and complete dependency closure. That approval is absent. Existing independent-context envelope caps may be reused only after applicability is confirmed against the new candidate pin and full raw material; no new wire field or limit is activated here.

Studio does **not** accept an authoritative root mapping yet. Current Core `ResearchAndPublishCandidateAsync` supplies indexed `CandidateRunProvenance`, but does not include structural graph or set `StructuralGraphRootArtifactId`; there is no proven resolver from frozen `selectedRootId` to `moduleId/specializationSha256` and candidate artifact. `SelectedCSharpHlsRootId` belongs to `CSharpHlsDesignIndex` and has no demonstrated join to that candidate. Do not infer this mapping from a module name, journal row, output snapshot, or producer provenance. Core/A1 must provide the frozen selected-root source and a unique, independently pinned mapping; Host must bind it to input snapshot, candidate, same-attempt output snapshot, committed outer manifest and revision. Studio will reject absent, duplicate or ambiguous mappings.

**ST05/ST06 transport:** Host owns the independent same-attempt context and delivery. ST05 simulation producer and ST06 independent verifier must each provide their real versioned receipt schema and immutable raw pins. Both must bind exact candidate/RTL SHA, ROM, stimulus and trace bytes/SHA, producer/tool identities and outcome; ST06 additionally supplies independent verifier inputs and verdict. Equal RTL SHA alone is insufficient. Neither current applied-run/v2 nor the Core identity journal has these receipt slots or attempt identity. Owner names, approved limits, transport/lifetime and actual receipt bytes remain outstanding; do not infer them from prior runs.

**ST07 transport:** the Core handoff records run07 DEF length 5,120,232 bytes (SHA `02b41407641bc071aeec6446f692d5aead26f5d13b3f98d93038f6e64c1f293c`), against current 1,048,576-byte captured-output and 524,288-byte routing-DEF limits. Studio agrees those constants must remain unchanged absent owner approval. Host and physical owner must choose either a new run whose DEF fits or a separate private attempt-scoped artifact channel with no-follow pinned read, streaming hash, exact length, explicit per-artifact and aggregate budget, cancellation/timeout cleanup and same-attempt receipt binding. No numeric replacement budget is approved. The current run also lacks an approved CPU target/constraints/lineage, supplier approval, independent DRC and G5 evidence.

Studio `ReaderRejected` remains distinct from Core policy refusal outcomes. The profile reader alignment to the exact 14 ordered Local checks, Standard empty observations and explicit ExtendedLocal observations is available in the isolated Integration patch, but no shared refusal-code mapping has been agreed. Keep `applied-run/v2` unchanged until Core, Host and Studio agree versioned reason codes and profile-to-receipt requirements.

Status: this response is `Proposed`, not `ReaderReady`, `WriterReady` or `Integrated`. No external receipts, approvals, runtime outcome or physical qualification were supplied. No production source changed; no build, test, smoke, restore or runtime was run in this pass. CircuitWeave.Studio.WinUI was not read or touched.

**Unblock owners and inputs:** Core/A1: frozen selected root, unique root-to-candidate binding and six exact artifact role/length/SHA pins; Host: production caller, invocation/attempt/claim/deadline/lease, independently issued input/output snapshot plus verified same-commit manifest/revision, transport DTO/lifetime; deployment: approved codec binaries and closure; ST05 simulation owner and ST06 verifier owner: actual same-attempt receipts and immutable inputs; physical owner/Release: target, constraints, lineage, bounded DEF channel or fitting run, supplier approval, independent DRC and G5. Studio Integration can implement reader validation after these inputs and schema/bounds agreement arrive.

## 2026-12-26 · P1/P2 normal-entry recheck · correction

Editor Studio P/ST. Core HEAD `f84f47e9a04becaa9ba5209daef03706b0db835b`, Studio HEAD `6327f4a07e8da16723dea60a3523bf2a98a9b579`, HB HEAD `ec0215926494728ac4f7ed998849c5e8335571df`. Scoped Integration/ToolProviders and HB CSharpCapture paths clean; Core CURRENT and both Core handoffs have concurrent local edits, preserved. The Studio-root handoff has our earlier local entry. Current production `CSharpHlsAppliedRunV2Reader.cs` already contains `LocalRequiredChecks` and `required.SequenceEqual(LocalRequiredChecks)` at lines 54–57 and 105. This corrects any implication in the previous Studio response that the 14-check alignment exists only as an isolated patch: the code is already present in the current owner HEAD. The isolated patch build inventory remains evidence only for its own pinned earlier source and binary, not a new build at this HEAD. No patch was re-applied.

Fresh H1 normal-entry handoff reports no newly identified SourceLink/embedded/generated ordering, cardinality or collision defect. The typed refusal transport, independent ST03 root binding and codec deployment identity still lack the agreed caller/context and deployment inputs recorded above. The ST07 side channel and its aggregate budget remain unapproved. No production code, runtime, build, tests, smoke or restore in this pass; WinUI excluded.

## P1/P2 · Host deadline during applied-run read · BuildConfirmed

Studio Integration owns the change in StudioTrustedPublicationAdapter.cs at baseline 6327f4a07e8da16723dea60a3523bf2a98a9b579. AcceptWorkspaceAsync reaches AcceptCoreAsync. After TryReadAppliedRunV2, cancellation and Host deadline are checked before classifying a reader rejection. The 14 checks and applied-run/v2 wire stay intact. SDK 11.0.101, net11.0 Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo, graph Integration/Contracts/Model/Traces, exit 0 with zero warnings and errors. Integration DLL SHA-256 A8653284B76FC09152C6C6F0D4E77DE5BB4233294FC71AFAE12B29049966EAF1. Runtime, tests, smoke and restore NotRun.

Latest Core/A1 and ST07 handoffs still leave the authoritative root resolver, Host commit context, codec deployment approval and DEF transport budget open. Existing Proposed bounds and six pins stand. This local refusal fix does not require Core policy reason mapping.

## P1/P2 and ST07 · refusal mapping proposal · 2026-12-26

Editor Studio P/ST. Core `CSharpHlsPolicyRefusal` has `InvalidPolicyRequest`, `UnsupportedPolicyRequirements`, `PolicyProviderUnavailable`, and `AppliedRunAuthorityUnavailable`. Proposed internal mapping for the existing Core preflight `CWHLS2010` reason strings is one-to-one to those four values, preserving unknown values as an unrecognized bounded refusal and retaining the original bounded diagnostic. Studio `ReaderRejected`, `Expired`, `PinMismatch`, `LeaseRevoked`, `DeliveryUnavailable`, `DuplicateClaim`, and `ConsumerRejected` remain Studio outcomes and must not be converted into a Core policy reason. Existing callers continue to receive their current exception/boolean result until Core and Host agree a versioned transport and an independently bound request selection. This is Proposed only, with no wire fields or production code added. Core policy owner supplies canonical reason strings/version; Host owner supplies preflight caller and original request/attempt binding; Studio Integration owns the consumer mapping.

ST07 source review confirms DEF is embedded in stdout, limited to 1 MiB capture and 512 KiB DEF. Existing 256 KiB output artifacts and pinned input staging do not establish an independently pinned same-attempt DEF stream or aggregate budget. Studio physical/ST07 and Host owners must agree on per-artifact/aggregate budgets, lifecycle, integrity and attempt binding; physical and Release owners provide target/constraints and qualification evidence. No transport or limit changed.

Studio HEAD 6327f4a07e8da16723dea60a3523bf2a98a9b579. Existing local changes in StudioTrustedPublicationAdapter.cs and StudioPackedTransitionCandidateV1Reader.cs belong to parallel work and were preserved. Independent read-only refusal review identified no additional confirmed defect. No new build, runtime, tests, smoke or restore.

## 2026-12-27 · FG-S01…S08 · Core BIR/STA reader readiness · Proposed/BuildConfirmed

Editor: Studio Integration. ID `fg-s01-s08-core-bir-sta-reader-20261227-01`. Studio HEAD at start `76ffca4459ac417b072cc06288601538a0dad062`; existing local edits in `StudioPackedTransitionCandidateV1Reader.cs`, `Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs` and `docs/TEST_TODO.md` were preserved. WinUI was excluded.

Added only `src/CircuitWeave.Studio.Integration/StudioCoreBirStaArtifactV1Reader.cs` (raw length 13,247 bytes, SHA-256 `CA87D7E61E2781AABBBB27DEE3B771ADFA884C651C997557DDF1D328D78A9440`). The draft reader schema is `circuitweave.core-bir-sta/v1-draft`, kind `core-bir-sta`, and remains authority-free. It checks bounded strict-UTF8 JSON, exact artifact/source/semantic pins, invocation and attempt identity, selected method documentation ID, CandidateOnly status, the ordered two immediate reads, one accumulator store, next PC and 13-cycle tuple, and up to 128 bounded source diagnostics. Error-level source diagnostics and all malformed, stale, unsupported or semantically mismatched artifacts return typed refusal codes. The returned object is always `CandidateOnly`, `Admission=NotRun`, `Publication=NotRun`, with `CapabilityAvailable=false`; no producer, applied-run, publication or UI capability was activated.

Build confirmation: `dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo -clp:ErrorsOnly` with SDK 11.0.101 and net11.0 exited 0 with 0 warnings and 0 errors. Result DLL `src/CircuitWeave.Studio.Integration/bin/Release/net11.0/CircuitWeave.Studio.Integration.dll`, 2,769,408 bytes, SHA-256 `6FA2F0106A373D34ECB9088C8414BFD929316A4410AA88D5F04D4D1CA75E75A9`.

No tests, runtime, smoke or restore were run. This is reader readiness only, not ReaderReady/WriterReady/Integrated. Core owns the future versioned producer and canonical artifact bytes. Host must supply one same-attempt expected context and exact artifact/source/semantic pins. Core must first publish the agreed non-draft schema and raw BIR/STA artifact. Studio can then re-review the reader against that schema before any producer activation.

## 2026-12-27 · FG-S01…S08 · diagnostic projection follow-up · Proposed/BuildConfirmed

Editor: Studio Integration. ID `fg-s01-s08-core-bir-sta-diagnostic-projection-20261227-02`. Added `src/CircuitWeave.Studio.Integration/StudioCoreBirStaDiagnosticProjection.cs` only. The projection converts `StudioCoreBirStaReadResult` into a bounded UI-neutral status and rows while preserving the typed `StudioCoreBirStaRefusalCode`, source path/span and source diagnostic severity. Refusals receive a stable `CW-STA-<code>` row, accepted candidates receive `CW-STA-CANDIDATE`, and `CapabilityAvailable` remains false. No UIv2 wiring, producer activation, applied-run change or capability publication was made.

The new source is 2,173 bytes with SHA-256 `C4EAAE36492166A090C39C0F9FA3ADCC56361E69DCA593FE4D50C5E43557DDCE`. Integration Release build repeated with `dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo -clp:ErrorsOnly`, SDK 11.0.101, net11.0, exit 0, 0 warnings and 0 errors. Result DLL is 2,775,552 bytes, SHA-256 `F69FCCDF45722724D8F1F29C3BE5F813D09BDA9968EFC3C213C7FA2CD00C033C`.

Tests, runtime, smoke and restore remain NotRun. Status remains Proposed and draft-only. Core owns the future non-draft artifact schema and producer. Host owns same-attempt context and pins. Studio Integration can review the projection against the agreed schema before UIv2 consumption or producer activation.

## 2026-12-27 · FG-S01…S08 · reader recheck · BuildConfirmed

Rechecked the existing Studio Integration reader and diagnostic projection at Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` with all pre-existing local changes preserved. `dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo -clp:ErrorsOnly` exited 0 with 0 warnings and 0 errors. Reader SHA remains `CA87D7E61E2781AABBBB27DEE3B771ADFA884C651C997557DDF1D328D78A9440`, projection SHA remains `C4EAAE36492166A090C39C0F9FA3ADCC56361E69DCA593FE4D50C5E43557DDCE`. The handoff was updated with this recheck entry. The artifact remains `v1-draft` and `CandidateOnly`, with `CapabilityAvailable=false`. No tests, runtime, smoke or restore were run. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · canonical artifact readiness checkpoint · Proposed/BuildConfirmed

The Studio Integration reader and diagnostic projection were rechecked after Core build success. Integration Release compilation with `--no-restore` exited 0 with 0 warnings and 0 errors. Readiness is limited to the existing draft contract. The reader keeps rejecting unknown schema identifiers, so a future canonical artifact cannot be consumed until Core publishes the agreed schema identifier, field set, raw-byte digest domain, source diagnostic bounds and same-attempt context. No wire identifier was invented in this checkpoint.

The current reader continues to return `CandidateOnly` and the projection continues to report `CapabilityAvailable=false`. Core owns canonical artifact production and schema approval. Host owns invocation, attempt, source, semantic and artifact pins. Studio Integration owns the next reader review after those inputs arrive. No tests, runtime, smoke or restore were run. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · canonical reader recheck · BuildConfirmed

The existing Core BIR/STA reader and diagnostic projection were recompiled after the latest Core build. Integration Release with `--no-restore` exited 0 with 0 warnings and 0 errors. The reader remains draft-only and rejects unknown schema identifiers until Core supplies the canonical schema, digest domain, diagnostic bounds and same-attempt pins. `CandidateOnly` and `CapabilityAvailable=false` remain unchanged. No producer, UIv2 route, publication or capability was activated. Tests, runtime and smoke remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · ProcessOp/Step readiness cross-check · Proposed/BuildConfirmed

Core handoff now records source-bound `Cpu.Step` and `ProcessOp` admission for the normal `0x32 -> STA` branch, with Core Roslyn Release build confirmed at 0 errors. The Core slice still lacks an admitted same-attempt ProcessOp/Step BIR artifact carrying opcode fetch, the two immediate reads, the shared `Memory._bytes` write and retirement. Core also keeps runtime, equivalence and qualification NotRun, with memory latency, ready/valid and port limits still required before schedule activation.

Studio Integration reader build remains 0 warnings and 0 errors. The draft reader and diagnostic projection continue to return CandidateOnly and CapabilityAvailable=false. No canonical schema or producer activation is inferred from the Core source readiness. Core Semantic/ProcessOp-Step owns the next artifact input, Host owns same-attempt pins, and Studio will review the canonical reader contract after those inputs arrive. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · ProcessOp/Step canonical artifact readiness · Proposed/BuildConfirmed

Rechecked the Studio Integration reader and diagnostic projection after the Core ProcessOp/Step status reconciliation. Integration Release with `--no-restore` exited 0 with 0 warnings and 0 errors. Core source binding and schedule contract are BuildConfirmed, while the exact admitted same-attempt ProcessOp/Step BIR, operation identities, effect edges, shared-memory binding and target timing rows remain pending. The Studio draft reader therefore remains the readiness boundary for the future canonical artifact.

The current artifact remains `v1-draft` and `CandidateOnly`, with `CapabilityAvailable=false`. No canonical wire identifier was introduced, and no producer, UIv2 route, publication or capability was activated. Core Semantic/ProcessOp-Step owns the artifact and scheduler inputs, Host owns same-attempt pins, and Studio Integration owns the next schema review. Runtime, equivalence, qualification and tests remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · ProcessOp/Step status recheck · BuildConfirmed

Studio Integration reader and diagnostic projection compile again with Release `--no-restore`, 0 warnings and 0 errors. Core remains `ReadyForReader / IntegrationPending` for Step+STA. The missing canonical input is still the admitted same-attempt ProcessOp/Step BIR with operation IDs, signatures, effect order, shared-memory identity, retirement selector and target timing rows.

The reader remains draft-only with `CandidateOnly` and `CapabilityAvailable=false`. No canonical schema, producer, UIv2 route or publication capability was activated. Core Semantic/ProcessOp-Step and Host own the next artifact and pins. Runtime, certificate qualification, equivalence and tests remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · latest Core semantic cross-check · BuildConfirmed

Studio Integration compiled again with Release `--no-restore`, 0 warnings and 0 errors. The latest Core handoff keeps ProcessOp/Step compilation BuildConfirmed and integration Pending. The canonical artifact input remains an admitted same-attempt BIR with fetch, ordered STA reads, shared `Memory._bytes` region, write, operation IDs, effect edges, retirement selector and pinned latency, ready/valid and port constraints.

The Studio reader and diagnostic projection remain draft-only. `CandidateOnly` and `CapabilityAvailable=false` are preserved. No canonical wire identifier, producer, UIv2 route or publication capability was activated. Core ProcessOp/Step semantic and scheduler owners provide the next artifact, Host provides same-attempt pins, and Studio performs the next schema review. Runtime, equivalence, qualification and tests remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · ProcessOp/Step crosswalk recheck · BuildConfirmed

The Studio Integration reader and diagnostic projection compile with Release `--no-restore`, 0 warnings and 0 errors. Core’s latest crosswalk keeps ProcessOp/Step compilation BuildConfirmed and integration Pending. The required artifact remains the same-attempt BIR that binds opcode fetch, two ordered STA reads, one `Memory._bytes` write, `PC+3`, cycle-13 retirement, operation IDs, effect order and target timing constraints.

The reader remains `v1-draft` and `CandidateOnly`, with `CapabilityAvailable=false`. No canonical wire identifier or producer activation was introduced. Core Semantic and scheduler owners provide the artifact, Host provides attempt pins, and Studio owns the next reader review. Runtime, equivalence, qualification and tests remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · next-pool handoff · Proposed/BuildConfirmed

Reader readiness remains BuildConfirmed after another Integration Release `--no-restore` build with 0 warnings and 0 errors. The next open pool is the Core Semantic/ProcessOp-Step plus scheduler artifact handoff. Core owns the admitted same-attempt BIR, operation IDs, effect order, shared `Memory._bytes` identity, retirement selector and target timing rows. Host owns the matching invocation, attempt, source, semantic and artifact pins. Studio Integration owns the reader review when those inputs arrive.

The current reader remains `v1-draft`, `CandidateOnly`, and `CapabilityAvailable=false`. No producer, canonical wire identifier, UIv2 route or publication capability was activated. Runtime, equivalence, qualification and tests remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · next-pool confirmation · Proposed/BuildConfirmed

The Studio Integration build remains successful with Release `--no-restore`, 0 warnings and 0 errors. Core still reports ProcessOp/Step compilation BuildConfirmed and integration Pending. The next pool remains Core Semantic/ProcessOp-Step plus scheduler, with Host as the pin provider. Required input is the admitted same-attempt BIR carrying operation IDs, signatures, effect order, shared `Memory._bytes` region, retirement selector and pinned memory latency, ready-valid and port limits.

The Studio reader remains `v1-draft`, `CandidateOnly`, and `CapabilityAvailable=false`. No producer, canonical wire identifier or UIv2 route was activated. Runtime, equivalence, qualification and tests remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · reader readiness hold · Proposed/BuildConfirmed

The Studio Integration reader build remains successful with Release `--no-restore`, 0 warnings and 0 errors. Core ProcessOp/Step compilation remains BuildConfirmed while integration remains Pending. The open pool is Core Semantic/ProcessOp-Step plus scheduler, owned by Core, with Host supplying same-attempt invocation, attempt, source, semantic and artifact pins. The required artifact remains the admitted BIR with operation IDs, effect order, shared `Memory._bytes`, retirement selector and pinned timing constraints.

Studio keeps the reader at `v1-draft` and `CandidateOnly`, with `CapabilityAvailable=false`. No producer, canonical wire identifier, UIv2 route or publication capability was activated. Runtime, equivalence, qualification and tests remain NotRun. WinUI remains excluded.

## 2026-12-27 · FG-S01…S08 · readiness checkpoint · Proposed/BuildConfirmed

Studio Integration Release compilation with `--no-restore` remains successful with 0 warnings and 0 errors. Core handoff still marks ProcessOp/Step compilation `BuildConfirmed` and integration `Pending`. The next pool is Core Semantic/ProcessOp-Step plus scheduler, owned by Core. Host owns the same-attempt pins. The required input is the admitted ProcessOp/Step BIR with operation IDs, signatures, effect order, shared `Memory._bytes`, retirement selector and pinned memory latency, ready-valid and port inputs.

The Studio reader remains `v1-draft`, `CandidateOnly`, and `CapabilityAvailable=false`. No producer, canonical wire identifier, UIv2 route or publication capability was activated. Runtime, equivalence, qualification and tests remain NotRun. WinUI remains excluded.

## FG-S01…S08 · draft STA observation and typed refusal · Proposed / BuildConfirmed

Editor Codex Studio Integration, ID `fg-s01-s08-sta-observation-20261227-02`. Studio `c9c5777534fb3bba6b8239f8d1759901ca399175`, Core `13e0c5bba6f329e556a93c82b736fa959342cd53`, HB `cc07c45de2233c8e9921f8175bf9ec234577f288`. Studio had concurrent handoff additions. Scope covers StudioCoreBirStaArtifactV1Reader.cs and StudioCoreBirStaDiagnosticProjection.cs in Integration.

Direct entry StudioCoreBirStaArtifactV1Reader.Read(raw, expected, token) then StudioCoreBirStaDiagnosticProjection.From(result). The existing circuitweave.core-bir-sta/v1-draft profile fg02-sta-v1 checks SHA and decodes one frozen copy, refuses duplicate keys and wrong scalar kinds as MalformedArtifact, bounds UTF-8 text to 4096 bytes and checks diagnostic span arithmetic. Limits are 256 KiB and 128 diagnostics. STA now checks wrapped PC+1/+2 reads, low/high byte composition against the store address, PC+3 and 13 T-states in addition to Host pins. SemanticMismatch preserves source rows. Projection uses Accepted for CandidateOnly and reports Unavailable on refusal. CapabilityAvailable=false. Admission and publication are NotRun.

SDK 11.0.101, net11.0, RID unset, Integration/Contracts/Model/Traces assets checked. Release build with --no-restore exited 0 with 0 warnings and 0 errors. Runtime, tests, equivalence and qualification are NotRun.

Next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION belongs to Core Semantic/CPU. Core owes admitted ProcessOp/Step BIR and versioned receipt with source/image and BIR digests, symbols, ordered fetch 0x32, operand reads, store, memory version 0 → 1, PC and cycle result, producer revision and refusal semantics. Independent verifier supplies the retirement oracle. Host supplies immutable same-attempt pins, live lease and receipt. Studio reviews the Core-approved format and UI assignment ticket before connecting the projection.

## FG-S01…S08 · source diagnostics on malformed BIR · Proposed / BuildConfirmed

Editor Codex Studio Integration, ID fg-s01-s08-sta-diagnostics-20261227-03. Studio c9c5777534fb3bba6b8239f8d1759901ca399175, Core 13e0c5bba6f329e556a93c82b736fa959342cd53, HB cc07c45de2233c8e9921f8175bf9ec234577f288. Scoped edit to StudioCoreBirStaArtifactV1Reader.cs. Existing reader and projection worktree edits were preserved.

Read now retains the fully validated source diagnostics when subsequent BIR validation returns MalformedArtifact. Diagnostics are assigned only after the complete diagnostic array passes validation and the invocation, attempt, source and semantic pins match. The existing diagnostic projection consumes these rows alongside the refusal. Scope is circuitweave.core-bir-sta/v1-draft, CandidateOnly for accepted observations, CapabilityAvailable=false.

Integration Release --no-restore passed with 0 warnings and 0 errors after preflight of SDK 11.0.101, net11.0 assets, RID and transitive project references. Tests and runtime are NotRun.

Next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION belongs to Core Semantic/CPU. Core FG-06 v14 describes a candidate memory calendar. Studio integration needs the agreed versioned output and admitted same-attempt ProcessOp/Step BIR with operation IDs, ordered effects and retirement result. CPU/sample supplies the independent oracle. Host supplies the immutable attempt pins and receipt.

## FG-S01…S08 · Step memory projection review · Proposed / IntegrationPending

Editor Codex Studio Integration, ID fg-s01-s08-step-memory-review-20261227-04. Studio c9c5777534fb3bba6b8239f8d1759901ca399175, Core 13e0c5bba6f329e556a93c82b736fa959342cd53, HB cc07c45de2233c8e9921f8175bf9ec234577f288. Reviewed local Core StepMemoryBirProjection.cs and Core/HB handoff line 3216. Studio reader and projection local edits preserved.

InspectStepMemoryBir returns an in-process memory projection. Review criteria for future delivery include a 65536-byte image bound by SHA and PC, opcode 0x32, matching region and backing, and four unique IDs in increasing effect order. The order is step.fetch-opcode, sta.read-low, sta.read-high, sta.write-accumulator. Compute events can leave gaps. Each consumes mem_v0 and only the store defines mem_v1. Check block, index/data IDs and each source path, span and SHA against the pinned source inventory. The current STA draft expects two operand values and a store value plus PC and cycles. The Core projection supplies SSA IDs and spans. Core owns the export schema, bounds, raw digest domain and refusal semantics. Host owns original invocation, attempt, source inventory and image pins. Accepted draft observations remain CandidateOnly with CapabilityAvailable=false.

Next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION, Core Semantic/CPU. Required inputs are the same-attempt admitted BIR, retirement selector and receipt, independent CPU/sample oracle and Host pins. Static review only. Build, tests and runtime NotRun for this review.

## FG-S01…S08 · Unicode refusal and Core transition ownership · Proposed / BuildConfirmed

Editor Codex Studio Integration, ID fg-s01-s08-unicode-refusal-20261227-05. Studio HEAD f9aac636720271c0ec3529c71672b3b457b7c49d, Core b5540bb8a7e385649eb82e5491d869160429c533, HB 062ca5af99a0e4066327c6e66370528f0c92365f. Scoped change StudioCoreBirStaArtifactV1Reader.cs. Strict UTF-8 byte counting can raise EncoderFallbackException for invalid Unicode text. Read now returns MalformedArtifact and preserves previously validated diagnostics. Existing draft schema, CandidateOnly and CapabilityAvailable=false remain.

Core F20 records that ProcessOp and StepMemoryBirProjection use different effect-order shifts. The ProcessOp internal result change compiles; order reconciliation remains open. Core Semantic and FG-04 own the shared graph/order, image and memory version join. Core owns the export schema, Host owns same-attempt pins, and Studio owns reader review after agreement. P0-SEM1/SEM2-RETIREMENT-INTEGRATION remains open. CPU/sample supplies an independent oracle and Target/Memory supplies timing and ports.

Preflight SDK 11.0.101, net11.0, RID unset, Integration/Contracts/Model/Traces references and assets. dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore exited 0 with 0 warnings and 0 errors. Tests and runtime NotRun.

## FG-S01…S08 · Core effect-order and test handoff · Proposed / IntegrationPending

Editor Codex Studio Integration, ID fg-s01-s08-effect-order-review-20261227-06. Studio HEAD f9aac636720271c0ec3529c71672b3b457b7c49d, Core b5540bb8a7e385649eb82e5491d869160429c533, HB 062ca5af99a0e4066327c6e66370528f0c92365f. Reviewed the existing STA draft reader and Core FG-06 v17 and identity-edge handoffs. Core ProcessOp and FG-04 have not acknowledged a common source-pinned effect order. Current shifts differ by one. Scheduler operation names require a verified mapping to same-attempt BIR. No agreed exported schema or Host attempt tuple has been supplied. CandidateOnly and CapabilityAvailable=false remain. No production edit, build, tests or runtime in this review.

Test request prepared for the separate test owner, not yet delivered. Exercise the existing draft STA reader using independently pinned exact JSON bytes and Host context. Cover the positive 0100/10/20/5A/2010/0103/13 observation; 16-bit PC wrap; changed low or high operand with unchanged store; duplicate JSON fields and malformed scalar; valid source warning retained on later malformed BIR; error diagnostic refusal; invalid Unicode; mismatched attempt or pins; projection status and CapabilityAvailable=false. Pin revisions and run only under the test owner's authorization and queue workflow. Canonical ProcessOp/Step acceptance is a separate future request after Core publishes the agreed schema and same-attempt oracle.

Next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION, Core Semantic/CPU and FG-04, with Core Scheduler consuming the shared graph. Core owns the effect-order reconciliation and versioned export, Host the original attempt and pins, CPU/sample the independent oracle, Target/Memory timing and ports.

## FG-S01-STA-READER-20261227-01 · test request · NotRun

Editor Codex Studio Integration. The previously prepared draft STA reader scenarios are now queued under FG-S01-STA-READER-20261227-01 in CircuitWeave-main/docs/TEST_TODO.md for the separate test owner. Studio HEAD f9aac636720271c0ec3529c71672b3b457b7c49d; reader working-tree SHA-256 5E6C3EA021BB9643507C25A5F5CE148DE32688F929F8A465607F098D7D954BC5; projection SHA-256 6C5F6BBFA88FCD35810CA064CB32216F2BD454C13393F495CF2BD5634EBA0B9D. No tests, builds, restore or runtime were run in this pass. CandidateOnly and CapabilityAvailable=false remain.

Next pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION is owned by Core Semantic/CPU and FG-04. Core owes the agreed export and reconciled same-attempt BIR/effect ordering, Host supplies attempt pins and receipt, CPU/sample supplies the independent retirement oracle, and Target/Memory supplies port and timing inputs.

## FG-S01…S08 · shared composer reconciliation · Proposed / IntegrationPending

Editor Codex Studio Integration, ID fg-s01-s08-shared-composer-20261227-07. Core HEAD f47ed43f64ec43381e4cf6beac0461b063e7b7e2, Studio f9aac636720271c0ec3529c71672b3b457b7c49d, HB 062ca5af99a0e4066327c6e66370528f0c92365f. Core FG-04 now uses ComposeProcessOp for its diagnostic Step memory projection, including the guard and event ordering. This supersedes the earlier open difference between the two composer order shifts. Execution and projection still construct separate boundaries, with no established same-attempt identity join. The projection lists fetch, two operand reads and store with source effect IDs, source pins and memory versions. Its in-process DTO has no agreed Studio wire schema or Host delivery context.

The existing Studio draft reads an STA observation, not the four-effect Step projection. CandidateOnly and CapabilityAvailable=false remain. Core ProcessOp/Step and FG-04 own joining the exact frozen boundary and defining versioned export; Host supplies original invocation/attempt and independently held raw artifact, source and image pins; CPU/sample supplies the independent oracle; Target/Memory supplies ports and timing. Studio reviews that contract reader-first. Open pool P0-SEM1/SEM2-RETIREMENT-INTEGRATION. FG-S01-STA-READER-20261227-01 remains queued for the separate test owner. Source and handoff review only; tests, builds, restore and runtime NotRun.
