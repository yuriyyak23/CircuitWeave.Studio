# CircuitWeave compiler-side TODO for Studio integration

**Scope:** documented dependencies only. This repository MUST NOT implement compiler semantics, CIRCT transformations or independent equivalence verdicts. Implement these items in [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave) as separate PRs. Related producer bridge: [Studio Interchange](https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/architecture/Studio_Interchange.md).

## Required for an end-to-end real pipeline (blocking)

- [ ] **CW-STUDIO-01: Production C# → admitted HWIR.** Implement Golden exact-symbol/source-closure admission, `HwComponent` elaboration and fail-closed HWIR validator. Return canonical HWIR artifact + source owner identity; do not label synthetic AddWord as extracted.
- [ ] **CW-STUDIO-02: Canonical HWIR serialization and immutable build artifacts.** Enforce strict `hwir/v0.1` (or explicitly versioned successor), exact subtype semantics, deterministic hashes, target, source commit, generator versions and lock digest. Separate candidate and accepted.
- [ ] **CW-STUDIO-03: CIRCT backend and published RTL.** Implement real `hw/comb/seq` lowering, pinned `circt-opt`/Verilog exporter, toolchain provenance, actual `*.sv` artifacts, target clock/reset and explicit failures when no RTL is generated.

  Local producer-source observation, 2026-11-12: the current unversioned local
  `CircuitWeave-main` tree has `ScalarCirctMlirLowerer` and an explicit
  candidate-only CIRCT emitter for a single two-state combinational module.
  The emitter requires Linux and the separately pinned `firtool-1.160.0` binary;
  the acceptance-facing backend still returns failure without independent
  evidence. The locally installed Windows `firtool-1.163.0` is not that pin.
  Wider `seq`/clock/reset support, qualified producer output and independently
  verified evidence remain open. This observation is not a verified upstream
  commit, an execution result or authorization to change the pin.
- [ ] **CW-STUDIO-04: Source↔HWIR↔MLIR↔RTL identity.** Version a typed `cwstudio.sourcemap` successor including **module-instance path**, bit slice/signal, transformation history, source symbol overload identity, source/IR/RTL hashes and target. Never guess RTL nets by name or assign `rtlSignal` on unproven matches.
- [ ] **CW-STUDIO-05: Independently verified mapping evidence.** Add signed/immutable evidence report or trustworthy attestation chain proving mapping ownership and trace scopes; define exact evidence schema and verifier authority. Studio must not elevate trust based only on user-provided JSON, digests or `Verified` strings.
- [ ] **CW-STUDIO-06: Publish transaction.** Implement atomic `studio.project.json` **last** and content-addressed artifacts first, with complete files, SHA256/length, schema pin, build ID, timestamps and stable paths. No overwrites of previously accepted snapshots; publishing partial bundles must fail.
- [ ] **CW-STUDIO-07: Verification trace exports.** Publish independent Golden oracle, RTL VCD/FST and retire/memory events with clocks, SMT context, lane, architectural tags, first mismatch/coverage/bounds. Distinguish simulation output from accepted equivalence evidence.
- [ ] **CW-STUDIO-08: Provider/toolbridge work queue.** Emit build-state diagnostics via versioned file snapshots or local IPC with scoped execution permissions, cancellation and no arbitrary commands from project metadata.
- [ ] **CW-STUDIO-09: Shared schema compatibility matrix.** Add cross-repo tests that producer's `studio.project.json`, `hwir-preview.json`, `cwstudio.graph/v1` and source maps are accepted by Studio readers. Validate JSON casing, source IDs, hashes and unknown version refusal.
- [ ] **CW-STUDIO-10: HybridCPU-v2 milestone.** Start with real Golden `ScalarAluOps.AddWord`, then clocked state, MicroOpScheduler and StreamRegisterFile. Export actual 4 SMT / 8 typed lanes / lane6 DMA/MatrixTile attributes only from established hardware model.

## Studio-side work already implemented by this PR

- [x] Native WinUI executable/startup profile and full visual workstation mock.
- [x] File picker + explicit project path + read-only `studio.project.json` import.
- [x] SHA-256/size verification, HWIR structural graph, partial source-map and small RTL text viewer.
- [x] VCD signal catalog preview, diagnostics and clear no-proof labels.
- [x] Watch project artifact directory and automatically reload published files.
- [ ] Verified source↔RTL visual cross-highlighting: **blocked by CW-STUDIO-04/05**.
- [ ] Actual graph canvas, WebView2 netlistsvg, waveform event playback, retire traces: future Studio PRs.

**Acceptance rule:** no `VerifiedEvidence` or UI PASS unless independently qualified evidence, associated files and source provenance are authentic. A matching SHA256 proves only that local bytes match the manifest.
