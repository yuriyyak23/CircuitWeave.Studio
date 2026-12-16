# Studio integration roadmap · AD-01–07

Updated 2026-12-16 against Strategy 4.0 and permitted Studio.Integration/UIv2 production sources. Shared ownership and contracts are tracked in the CircuitWeave 4.0 roadmap.

## Active P0

- **AD-01 / DEV-04/05**. Complete the in-progress scalar opt-in `--result-format compilation-v1` route in `CSharpHlsProducerHost`. The host parses `producerReceipt` and `atomicReceipt`, validates toolchain receipt and atomic pointer/artifact bytes; Core scalar output uses atomic receipt v5 and publication evidence v3. Still open: full schema and request/snapshot/policy identity checks, strict result reader, Catalog admission and a live end-to-end verification.
- **AD-02 / DEV-24**. Route producer response through the common result contract. Keep existing readers as boundary adapters until all supported profiles use the unified path.
- **ARCH-01 / DEV-10/11**. Accept scheduled roots with different input signatures and retain per-root input bindings.
- **ARCH-02 / DEV-10/11/23**. Check scheduled effective latency using operation ready cycles and the common commit edge. Keep II and resource assignment bound to the schedule certificate.
- **DEV-12/21**. Connect Host timing/resource constraints to admission and automatic scheduling. Missing or inconsistent proof remains CandidateOnly or Refused.
- **AD-04/05**. Carry typed architecture data for storage, memory, resources, hierarchy, input/output binding and schedule into Catalog.
- **AD-07**. Invalidate retained stage outputs when source, request, toolchain, policy or constraints change.

## Active P1

- **AD-06 / DEV-06/07/20**. Connect persistent content-addressed workspace to UI lifecycle. Reuse artifacts only after verifying content identity and policy/toolchain keys.
- **DEV-14–18/22**. Expose hierarchy and source-to-BIR/HWIR/RTL navigation from accepted metadata.
- Exercise cancellation and cleanup across remaining routes while retaining last-good publication.

## Verified implementation boundaries

Packed v1/v2/v3 request parsing and packed candidate provenance checks exist. The immutable Catalog projection is derived from published manifest/index and pinned inventory. These mechanisms do not yet make the current transition reader admissible. That reader reports `CanAdmitPublication = false`, and the ordinary producer Host remains on specialized response readers. An opt-in scalar `compilation-v1` branch is now present in `CSharpHlsProducerHost`, but remains unverified and is not an accepted production admission path.

RAM and scheduled admission are not complete. A schedule-aware reader must preserve root-specific input binding, output binding, effective latency, II, resource allocation, certificate and retained artifact pins. Do not copy timing policy into a second standalone implementation.

## Evidence

Use [current status](../current/STATUS.md), [test queue](../TEST_TODO.md) and [blockers](../current/BLOCKERS.md) for current-ref receipts. Preserve completed P0–P10 and external-tools plans under `docs/archive` as historical evidence, rather than as the active work queue.
