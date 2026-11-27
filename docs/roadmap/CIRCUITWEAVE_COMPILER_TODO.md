# CircuitWeave compiler-side TODO for Studio integration

> Этот документ сохраняет план и историю прогонов. Актуальная реализация, ограничения и критерии межпроектной приёмки ведутся в [STATUS](../current/STATUS.md), [матрицах](../architecture/FORMATS_AND_EVIDENCE.md) и [задачах владельцев](../current/BLOCKERS.md). Упоминания старого WinUI, локальных pins и результатов отдельных прогонов относятся к их исходному контексту.

**Scope:** documented dependencies only. This repository MUST NOT implement compiler semantics, CIRCT transformations or independent equivalence verdicts. Implement these items in [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave) as separate PRs. Related producer bridge: [Studio Interchange](https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/architecture/Studio_Interchange.md).

Рабочая последовательность для общего импорта C# HLS и первой Candidate-публикации описана в [пофазном плане](general-csharp-hls-import/README.md).

## Producer status, 2026-11-23

Canonical HWIR, bounded Roslyn admission, scalar CIRCT lowering and candidate publication have implementations. The remaining items describe production scope and acceptance. The clean MultiplyWord publication already passed Studio file-only admission and projection checks. Core capture-v2 also records response bytes and a pinned local re-run matching 44 instrumented PE/PDB hashes. Core independent admission, isolated generated-source composition, owner-approved Processor selectors and trusted handoff remain open. See the [current Studio plan](Studio_Refactoring_Plan.md).

## Production acceptance (blocking)

Current cross-repo milestones and ownership are tracked in the [Studio refactoring plan](Studio_Refactoring_Plan.md). The checklist below describes remaining production acceptance, including work that already has bounded candidate implementations.

- [ ] **CW-STUDIO-11: Bounded compiler provenance projection.** Version the producer-owned view of compiler input closure, selected source entries, MethodDef identity, generated outputs, PE/PDB and admission diagnostics. Define publishable argv fields, size limits and artifact identity. Keep raw captures with their producer. Verify the projection with the actual Studio consumer and explicit missing, stale and ambiguous fallbacks.

- [ ] **CW-STUDIO-01: Production C# → admitted HWIR.** Extend bounded Golden admission to the approved exact symbol/source closure, `HwComponent` elaboration and fail-closed HWIR validator. Return canonical HWIR artifact + source owner identity; do not label synthetic AddWord as extracted.
- [ ] **CW-STUDIO-02: Canonical HWIR serialization and immutable build artifacts.** Enforce strict `hwir/v0.1` (or explicitly versioned successor), exact subtype semantics, deterministic hashes, target, source commit, generator versions and lock digest. Separate candidate and accepted.
- [ ] **CW-STUDIO-03: CIRCT backend and published RTL.** Qualify and extend `hw/comb/seq` lowering, pinned `circt-opt`/Verilog exporter, toolchain provenance, actual `*.sv` artifacts, target clock/reset and explicit failures when no RTL is generated.

- [ ] **CW-STUDIO-04: Source↔HWIR↔MLIR↔RTL identity.** Version a typed `cwstudio.sourcemap` successor including **module-instance path**, bit slice/signal, transformation history, source symbol overload identity, source/IR/RTL hashes and target. Never guess RTL nets by name or assign `rtlSignal` on unproven matches.
- [ ] **CW-STUDIO-05: Independently verified mapping evidence.** Add signed/immutable evidence report or trustworthy attestation chain proving mapping ownership and trace scopes; define exact evidence schema and verifier authority. Studio must not elevate trust based only on user-provided JSON, digests or `Verified` strings.
- [ ] **CW-STUDIO-06: Publish transaction.** Verify and enforce publishing `studio.project.json` **last** and content-addressed artifacts first, with complete files, SHA256/length, schema pin, build ID, timestamps and stable paths. No overwrites of previously accepted snapshots; publishing partial bundles must fail.
- [ ] **CW-STUDIO-07: Verification trace exports.** Publish independent Golden oracle, RTL VCD/FST and retire/memory events with clocks, SMT context, lane, architectural tags, first mismatch/coverage/bounds. Distinguish simulation output from accepted equivalence evidence.
- [ ] **CW-STUDIO-08: Provider/toolbridge work queue.** Emit build-state diagnostics via versioned file snapshots or local IPC with scoped execution permissions, cancellation and no arbitrary commands from project metadata.
- [ ] **CW-STUDIO-09: Shared schema compatibility matrix.** Add cross-repo tests that producer's `studio.project.json`, `hwir-preview.json`, `cwstudio.graph/v1` and source maps are accepted by Studio readers. Validate JSON casing, source IDs, hashes and unknown version refusal.
- [ ] **CW-STUDIO-10: HybridCPU-v2 milestone.** Start with real Golden `ScalarAluOps.AddWord`, then clocked state, MicroOpScheduler and StreamRegisterFile. Export actual 4 SMT / 8 typed lanes / lane6 DMA/MatrixTile attributes only from established hardware model.

## Studio consumer contract

The checklist describes producer acceptance requirements. See the [publication contract](../architecture/FILE_PUBLICATION_AND_LAUNCH.md) for Studio's import path and [receipt support](../implementation/EXT08_ProducerBundleProbe.md) for supported producer observations.

**Acceptance rule:** no `VerifiedEvidence` or UI PASS unless independently qualified evidence, associated files and source provenance are authentic. A matching SHA256 proves only that local bytes match the manifest.
