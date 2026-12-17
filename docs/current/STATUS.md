# Studio current status · Strategy 4.0

Updated 2026-12-17 from permitted Studio production sources at local revision `244a832ef90dc56524cea6db3eb94d3a808c9148` (local `master`). Full prior receipts and dated audit details remain in [status history](STATUS-HISTORY-2026-12-16.md). Historical evidence applies only to its recorded revisions and inputs.

## Confirmed production mechanisms

- Packed request parsing accepts v1/v2/v3 and validates reset/control fields, nested paths, receiver domain, and return port.
- Transition result reader checks packed/clocked candidate descriptors and artifact pins. The diagnostic reader currently sets `CanAdmitPublication = false`.
- CompiledDesignCatalog creates an immutable projection from the published manifest, design index, and pinned inventory.
- Core produces `circuitweave.csharp-hls-compilation-result/v1`. The scheduled Host-to-Integration path parses this result in `CSharpHlsScheduledPublication.Bind`: it checks request/snapshot/manifest/image/source/schedule identities, the approved toolchain, the complete artifact inventory against the loaded publication and captured bytes, root/HWIR bindings, retained schedule and timing architecture. The managed scheduled candidate explicitly requires `policy=NotEstablished`, `verification=NotRun`, `independentlyVerified=false`, and null producer/publication/atomic receipts; acceptance is candidate publication admission, not an assertion of independent verification.
- Scalar `--result-format compilation-v1` support is separate from the scheduled binding above. Its full live consumer run and accepted Catalog admission have not been demonstrated by this status.
- Workspace handoff retains the last accepted publication when candidate opening fails or is cancelled.
- UIv2 capture and project routes use HardwareSourceExportDialog → CSharpHlsBuildCoordinator → CSharpHlsProducerHost. The dialog can stop after BIR, Architecture, Schedule, HWIR, or RTL. The Host approves pinned inputs and calls Core --stop-after. Successful stage observations expose the returned stage DAG and physical IDs. Forwarding comparison is available for supported scheduled stages.
- Schedule checkpoints use Core --schedule-store and --resume-schedule. UIv2 saves a .cw-schedule checkpoint after Schedule and can reopen it with the exact request and null-certificate constraints to continue Schedule, HWIR, or RTL. Stage checkpoints remain a separate --stage-store / --resume-stage path. Approval pins schedule entry bytes and stage key, which Core verifies on resume. Saved scheduled variants can now be discovered in ProjectOverviewPage from user-local recovery records plus Recent path hints and opened through ordinary workspace loading after revalidation. Project pin replacement lifecycle remains unconnected.

## Open Strategy 4 work

- AD-01/DEV-04/05. Complete scalar opt-in `compilation-v1` integration, including strict receipt schema, identity, policy and evidence-pin checks, and verify atomic receipt/publication-evidence compatibility end to end.
- AD-02/DEV-24. Route all hardware profiles through reusable Core services and one orchestration path, keeping legacy formats at the boundary.
- ARCH-01/02 and DEV-10/11/23. Carry per-root input/output bindings and certificate-backed effective latency, II, and resource assignments through UIv2.
- AD-04/05. Consume typed Architecture Model data for storage, memory, resources, interfaces, and hierarchy.
- DEV-12/21. Complete Host-constraint integration into cyclic scheduling and verify fail-closed behavior across profiles. The scheduled publication reader currently validates retained schedule identity, timing, ordered root interfaces and HWIR ports; broader profile coverage and runtime evidence remain open.
- AD-06/07. Reuse content-addressed workspace artifacts with stage dependency invalidation. UIv2 exposes saved scheduled variants from per-user recovery records and Recent hints, reopens and revalidates them, then applies a pre-commit design/schedule/HWIR guard. This remains a bounded path-addressed recovery index, not a unified immutable variant DAG; project retention pin replacement remains unconnected.
- DEV-14–18/22. Expose hierarchy and semantic-to-hardware navigation from accepted metadata.
- Complete the unchanged Actual8080 ADC route through signed generator observation, common compilation, RTL, and accepted UIv2 publication.
- Complete RAM admission, explicit Prototype isolation receipt handling, and remaining operation cancellation/cleanup. Scheduled CompilationResult/v1 source admission is implemented as described above; a live run and runtime acceptance remain unverified.

## Verification state

Packed reader and immutable Catalog projection are implemented. Their historical smoke receipts are linked in [status history](STATUS-HISTORY-2026-12-16.md). Scheduled CompilationResult/v1 consumption and admission are present in source, but no live run or runtime acceptance is recorded. Scalar consumer verification, RAM admission, current-revision full stateful compilation, ADC-to-RTL publication, and independent RTL equivalence are not established by this status. Check the [test queue](../../../CircuitWeave-main/docs/TEST_TODO.md) and [blockers](BLOCKERS.md) for active evidence requirements.

[Strategy 4.0 execution packages](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md) · [Shared CircuitWeave plan](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/README.md)

## Current packed-reset fixture recheck · 2026-12-16

Current local Studio ref from `.git/HEAD`: `c942e290ffbb4cf3874916c5e5f86a2cc5cdd490`; SDK `11.0.101` is pinned with roll-forward disabled. Non-WinUI fixture source `tests/CircuitWeave.Studio.ToolProviders.Smoke/ContractRequestEnvelopeSmoke.cs` (SHA-256 `683F5B1EFEA303559955B43DDC111C846AF2380735E33DCD8EE5E7EF4A3A53F9`) contains the packed v1 shared reset at 16 bits for each 16-bit field; v1 allows omitted or explicit-null `registerControls`, and refuses missing/null/short `resetBits`. v2/v3 fixtures require explicit `resetBits: null` plus complete per-register controls, and refuse missing/null controls and invalid reset widths. The v3 positive fixture carries `receiverDomain=NonNullSelectedPaths` and the object-state selector.

The local test/build process could not start because Windows reported insufficient system resources, so these current fixtures have not been executed at this ref (`NotRun`). This entry records source inspection only. `CircuitWeave.Studio.WinUI` was not inspected or run.

## Current UIv2 publication-retention source review · 2026-12-16

At Studio ref `c942e290ffbb4cf3874916c5e5f86a2cc5cdd490`, UIv2 `StudioRoot.OpenAsync` prepares and validates a candidate before `AcceptedWorkspaceState.TryAccept`; refusal/cancel before commit retains the accepted session, and ancillary UI failure after commit keeps it. Non-WinUI smoke sources `AcceptedWorkspaceStateSmoke.cs` (SHA-256 `FEF1E1E6D7C7FDCD8D3B977E88AB9932E7747B730566EE78DAA5D265559FA75E`) and `WorkspaceLoadCoordinatorSmoke.cs` (SHA-256 `AABE140E816692571E59FCA4E24C7A79724D6E4758846BF772498CB34E040EF2`) cover retaining A on B refusal/cancel and keeping accepted candidate after late cancel. Current smoke build and штатный UIv2 host/loader execution remain `NotRun` because .NET cannot start. `CircuitWeave.Studio.WinUI` was not inspected or run.

## T09 UIv2 host and external-tool lifecycle recheck · 2026-12-16

At Studio ref `c942e290ffbb4cf3874916c5e5f86a2cc5cdd490`, the штатный UIv2 entry point is `src/CircuitWeave.Studio.UIv2/Program.cs` -> `ReactorApp.Run<StudioRoot>`. Existing `StudioRoot.OpenAsync` source review establishes candidate preparation/validation before commit and accepted-publication retention on refusal/cancel before commit. This is source evidence only.

Shared external-tool implementation resides in `src/CircuitWeave.Studio.ToolProviders`. `ApprovedToolExecutor` applies one linked time budget across executable and output hashing/process execution; `BoundedProcessRunner` uses fixed argv without a shell, bounded concurrent pipe draining, cancellation/timeout mapping, and process-tree cleanup. Non-WinUI `ToolProviders.Smoke/PipeLifecycleSmoke.cs` source covers output-before-input, direct cancellation, timeout, and child cleanup. These fixtures were not executed at the current ref: host and smoke runs are `NotRun` because Windows could not start additional .NET processes due to system resource exhaustion. Opt-in Yosys/Icarus probes also remain `NotRun`.

OpenROAD executable/process integration and UIv2 simulation-action integration were not found in the reviewed non-WinUI source; receipt-verification/replay helpers do not establish an actual tool run. Mark these integration claims `NotEstablished`, owner Studio lifecycle. `CircuitWeave.Studio.WinUI` was not inspected or run.

## Packed reset reader source recheck · 2026-12-16

At current raw `master` ref pointer `244a832ef90dc56524cea6db3eb94d3a808c9148`, the allowed `CircuitWeave.Studio.Integration/CSharpHlsRequestEnvelopeReader.cs` uses `RespectRequiredConstructorParameters = true`, distinguishes absent `resetBits` from explicit `null`, requires a nonempty exact-width shared reset for v1, and explicit-null shared reset plus complete per-register controls for v2/v3. Existing bounded fixtures document positive v1/v2/v3 and refusals for wrong width and contradictory reset data. This is source/fixture evidence only; Studio reader runtime remains `NotRun`. `CircuitWeave.Studio.WinUI` was not inspected or used.

## UIv2 compilation stage and schedule workflow · 2026-12-16

At Studio 244a832ef90dc56524cea6db3eb94d3a808c9148 and Core 87ad2d6c4c2735407ab3a0fdfd9a48ab4dc4851b, the ordinary UIv2 HardwareSourceExportDialog selects a stage and calls CSharpHlsBuildCoordinator.BuildStageAsync or BuildProjectStageAsync; the shared coordinator prepares capture/project input, obtains one-use approval, and reaches Host RunStageAsync / Core --stop-after. The success report binds the stage keys, dependency edges, digests and schedule certificate assignments. For Schedule, UI saves .cw-schedule through --schedule-store and can reopen it through --resume-schedule for Schedule, HWIR or RTL with exact request identity and null-certificate constraints; --stage-store / --resume-stage remain a separate checkpoint path. Approval binds schedule bytes and stage key, which Core rechecks. Optional forwarding comparison is available. This is source-level integration. The .NET build attempt did not start twice because Windows could not allocate process resources. Tests, host execution, durable recovery and project retention have not been verified. Project pin replacement and Catalog saved-variant discovery remain unconnected. WinUI was not inspected.

## UIv2 variants and scheduled timing projection · 2026-12-16

At Studio source revision 82d666d1cec1111f5d2ca80802757e2ec0a86d25 and Core revision 79c4a73840b14918a999e71de2a347b7646a4b0f, ProjectOverviewPage reads accepted scheduled designs from DesignCatalog. CSharpHlsScheduledPublication projects the producer's fixed scheduled timing, initiation interval, certified resource assignments and start cycles, explicit unassigned operations, retained capacity, and issue interval. The import dialog reports the last completed stage separately from current run status, and derives null-certificate constraints from the selected retained schedule when resuming.

This records source integration only. Production UIv2 build, normal Host execution, resume behavior, Catalog navigation, and runtime outcomes have not been confirmed. Conditional logical-to-physical operation/FU lineage remains limited by the producer contract. Project pin replacement lifecycle is still unconnected.

## S03 scheduled value lineage navigation · 2026-12-16

Studio UIv2 connects accepted scheduled lineage records to HWIR selection from ProjectOverviewPage through WorkspaceRouter and StudioRoot. The handler resolves the accepted Catalog design and logical value, matches the HWIR pin against the root index, and delegates the read to CSharpHlsRootSelection. The workspace commits the selection after the securely reread graph contains the exact module-qualified node and the accepted session still permits the transition. The producer contract still needs the original LogicalOperationId → PhysicalOperationId → FunctionalUnitId provenance.

Source integration only. The production UI build could not start because Windows exhausted process resources, including via the alternate installed MSBuild. No runtime or UI navigation was executed.

## Accepted scheduled publication reopen context · 2026-12-16

After a live scheduled v1 publication is accepted through OpenAndKeep, UIv2 saves a bounded recovery record atomically in the per-user local state store, keyed by the absolute publication path. The record contains the request bytes and digest, capture and producer identities, schedule bytes and digest, producer response and stdout digest, manifest digest, RTL intent, and exit code. The versioned binary codec validates metadata, lengths, and digests. Open, Recent and Reload use WorkspaceLoadCoordinator to reconstruct the scheduled binding, validate the current manifest, roots and artifact pins, and rebuild the Catalog before workspace acceptance. Scheduled publications without a local recovery record require a fresh approved Core run. The old publication sidecar supplies diagnostic context only.

Source integration only. Atomic replacement, recovery validation and accepted-state retention still require a restart run. One production UIv2 build attempt exited with code 1 without captured diagnostics. Windows refused subsequent .NET and MSBuild launches due to process resource exhaustion.

## Saved scheduled variants in UIv2 · 2026-12-17

ProjectOverviewPage exposes current and saved scheduled designs. Discovery combines user-local locator files for persisted recovery records with existing Recent publication hints. Each candidate is reopened through the ordinary workspace gateway, then its recovery context is rebound to the admitted manifest, design and artifact inventory. The comparison group shares Core snapshot, root, execution profile, semantic ID and BIR ID. A Core publication project ID is request-specific, so each variant retains its own project and manifest identity. The UI reports latency and II relative to the active variant, forwarding mode, schedule digest, assigned resource instances, capacity, assignment counts and resource issue interval. Opening a saved variant uses the ordinary workspace open path with the requested design key, architecture, schedule digest and HWIR pin as a pre-commit guard. Changed candidates require a refresh.

This is source integration only. Windows refused to start the production build because process resources were exhausted. Discovery, switching and comparison have not been exercised at runtime. Discovery validates up to 24 candidate paths. A Recent hint still requires the local recovery record for scheduled admission. Full operation/FU provenance depends on the Core lineage contract.


## Auditor update ChatGPT_arh4.0_upd5 · 2026-12-17

Studio source adds saved scheduled variant discovery and switching in ProjectOverviewPage. Discovery reopens candidate paths through the ordinary gateway, reads trusted per-user recovery context, rebinds the scheduled result to its publication and Catalog, and groups same Core snapshot/root/profile/SemanticId/BirId while keeping ArchitectureId, schedule and HWIR digest distinct. ProjectId is request-derived and differs across requests, so it is not the compatibility key. The UI shows schedule, latency, II, resource assignments and capacity/issue interval, and opens a selected variant through ordinary workspace admission with pre-commit architecture/schedule/HWIR pin checks. Legacy Recent hints provide paths only; without trusted request recovery context the scheduled publication is refused for reopen.

The current grouping requires the same profile. Fixed, temporal and FSM variants therefore do not yet share one comparison group. The list reports latency and II deltas against the current variant. Pareto analysis and related-assembly grouping remain open.

Host RunAsync rejects a stage-only preview and RunStageAsync rejects a publication preview, including when a resume checkpoint is present. Both import routes offer .cw-stage under the Publication target with one-use approval. The dialog enables checkpoint export for Schedule/HWIR/RTL actions and checkpoint input for explicit resume. .cw-schedule remains a stage-resume input. Windows refused to start the production build due to exhausted process resources. Runtime and tests were not run.

Integration checks the pinned input constraints separately from the emitted retained schedule on checkpoint publication. The scheduled binding rereads both artifacts, validates the retained certificate and constraint fields, and uses the retained schedule identity for lineage and Catalog. Local recovery stores the original constraints and producer response and follows the same admission path on reopen.

## UIv2 bounded completed-stage result selector · 2026-12-17

At Studio `87082d1d960865547a8efa58416a90f5dd80b06f`, the ordinary `HardwareSourceExportDialog` now retains a bounded, dialog-local history of completed stage observations (up to 4 entries / 128 MiB). A user can select an observation from a separate successful invocation or root, inspect its `ArchitectureId` and Host `StageKeys` dependency DAG, and export that selected observation's exact checkpoint or stored Schedule. A later failed or cancelled run leaves the prior selection available. This is transient dialog state, not durable workspace recovery.

At that revision a nonzero Host process exit threw before parsing a result, so this selector does not recover successful earlier stages from that same failed invocation. Typed partial-run transport needs a qualified Core CLI envelope agreed by compiler-domain and Host owners, then explicit Host/UI binding. Stage DAG display is source-level only: it reports the keys and dependency edges returned by Host, not execution evidence beyond completed observations. Production UIv2 build did not start because Windows could not allocate process resources (`NotRun / blocked`); tests, Studio launch and ADC were not run. `CircuitWeave.Studio.WinUI` was not inspected.

## Bounded RAM architecture entry and result retention · 2026-12-17

At Core source `4bf7e012075f1b9eac39890a9ccf41bb08224d92` and Studio base `dc8b21d`, the ordinary UIv2 import dialog adds a RAM request entry for the supported bounded RAM profile. It lets the user choose Candidate publication with RTL or BIR checkpoint, select the existing physical policy (Dedicated, Shared ADD, Shared MUL, Shared ADD and MUL, or Multi-cycle MUL), and optionally resume a pinned BIR checkpoint. The Host preview binds the approved opcode/policy together with request, checkpoint and pinned producer/runtime/isolation identities before its one-use approval. Host readers check the pinned RAM allocation/lineage and loop-bound supplements and bind them to the transaction-FSM HWIR and completion contract. The UI presents RAM diagnostics as CandidateOnly / Verification NotRun and retains them only for the open import session; it does not admit them to persistent Catalog or claim independent verification.

The earlier statement that nonzero Host exit throws before parsing any result is too broad for this RAM route. Core ClockedFailure can report HWIR and checkpoint digests from the failed invocation. The Host checks the request, available snapshot pin and stdout digest. A descriptor without a snapshot pin leaves the reported semantic snapshot unconfirmed. These digests do not identify a last-good publication. The import dialog keeps up to eight RAM diagnostic reports and compares physical counts and enabled-edge ceilings only for the same request, snapshot, BIR, producer and runtimes. It does not provide partial BIR/Architecture/Schedule/HWIR payloads to this dialog, and the digest does not prove artifact validity or Catalog admission. The new RAM request and Host readers are source integration only. The requested UIv2 production build did not start: Windows reported insufficient resources when launching dotnet (`NotRun / blocked`). Tests, UI host, Studio launch, ADC, runtime behavior and independent verification were not run. `CircuitWeave.Studio.WinUI` was not inspected.

UIv2 ordinary Open accepts saved cyclic RAM .cw-ram packages. Workspace preparation rechecks package evidence and binds it to the loaded manifest and single catalog root before commit. Recent and Reload rediscover the record from the package manifest. Overview links to RAM evidence on S02 Bindings, S03 HWIR and S04 Optimization. S04 compares the compatible RAM variants opened in the current Studio session. The catalog keeps CandidateOnly and Verification NotRun. Source integration only. Windows blocked production build startup, and tests and runtime are NotRun.

S04 can search the current saved RAM package folder or a selected folder after restart. It revalidates the active package and checks each candidate through the publication loader and the same saved RAM binding used by ordinary Open. Comparison uses matching root, request, snapshot, BIR, profile and runtime pins. Discovery is bounded and does not switch the active design. Source integration only. Windows blocked the production build process from starting.
