# Studio current status · Strategy 4.0

Updated 2026-12-16 from permitted Studio production sources at local revision `d8e5619f8763ed7e4de60d788bfc266f93591688`. Full prior receipts and dated audit details remain in [status history](STATUS-HISTORY-2026-12-16.md). Historical evidence applies only to its recorded revisions and inputs.

## Confirmed production mechanisms

- Packed request parsing accepts v1/v2/v3 and validates reset/control fields, nested paths, receiver domain, and return port.
- Transition result reader checks packed/clocked candidate descriptors and artifact pins. The diagnostic reader currently sets `CanAdmitPublication = false`.
- CompiledDesignCatalog creates an immutable projection from the published manifest, design index, and pinned inventory.
- Core produces `circuitweave.csharp-hls-compilation-result/v1`; scalar response now includes `producerReceipt` and `atomicReceipt` (atomic receipt v5; publication evidence v3). UIv2 `CSharpHlsProducerHost` has an opt-in `--result-format compilation-v1` branch that parses the wrapper, validates toolchain receipt and atomic receipt pointer, and checks artifact bytes against the pointer. This branch is integration work in progress: no live run or accepted Catalog admission is verified.
- Workspace handoff retains the last accepted publication when candidate opening fails or is cancelled.

## Open Strategy 4 work

- AD-01/DEV-04/05. Complete scalar opt-in `compilation-v1` integration: validate receipt schema/identity/policy and all evidence pins, then connect a strict reader to Host and Catalog admission. Verify atomic receipt v5/publication evidence v3 compatibility end to end.
- AD-02/DEV-24. Route all hardware profiles through reusable Core services and one orchestration path, keeping legacy formats at the boundary.
- ARCH-01/02 and DEV-10/11/23. Carry per-root input/output bindings and certificate-backed effective latency, II, and resource assignments through UIv2.
- AD-04/05. Consume typed Architecture Model data for storage, memory, resources, interfaces, and hierarchy.
- DEV-12/21. Connect Host constraints to cyclic scheduling and fail-closed admission.
- AD-06/07. Reuse content-addressed workspace artifacts with stage dependency invalidation.
- DEV-14–18/22. Expose hierarchy and semantic-to-hardware navigation from accepted metadata.
- Complete the unchanged Actual8080 ADC route through signed generator observation, common compilation, RTL, and accepted UIv2 publication.
- Complete RAM/scheduled admission, explicit Prototype isolation receipt handling, and remaining operation cancellation/cleanup.

## Verification state

Packed reader and immutable Catalog projection are implemented. Their historical smoke receipts are linked in [status history](STATUS-HISTORY-2026-12-16.md). No live verification of the new scalar `compilation-v1` branch is recorded. Current-revision full stateful compilation, unified-result consumption/admission, RAM/scheduled admission, ADC-to-RTL publication, and independent RTL equivalence are not established by this status. Check the [test queue](../TEST_TODO.md) and [blockers](BLOCKERS.md) for active evidence requirements.

[Strategy 4.0 roadmap](../roadmap/README.md) · [Shared CircuitWeave roadmap](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/README.md)
