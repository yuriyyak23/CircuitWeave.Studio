# Stage 8 HDL boundary and HybridCPU sample

**Current scope · 2026-12-04:** Stage 8 consumes a manifest-pinned candidate publication. It is not the C# source compiler or a substitute for Core/HardwareBridge capture. Studio owns explicit tool actions, host profiles, cancellation and loader admission; the producer owns the exact RTL/design inputs and ordered lineage.

## Admission and evidence contract

Before a run, bind the accepted publication revision and exact RTL artifact ID, path, byte length and SHA-256; top/module and endpoint identities; target and device/package; constraints and libraries/corners; tool executable/runtime versions and complete profile pins; and the ordered input/output lineage for each stage. Revalidate these pins when staging and before accepting results. Keep outputs in a bounded new run record with exact input/output pins, tool identity, exit state and diagnostics.

Execution requires an explicit user action and a reviewed host boundary. The guest must see only the selected read-only input and pinned runtime, with bounded output/scratch, memory, CPU, process count and wall time. Cancellation and refusal must terminate the process tree, clean private staging and preserve the prior accepted session. Positive, altered-input/outside-read, missing-pin, limit, cancellation and cleanup cases are distinct acceptance gates.

Keep result levels separate: structural analysis is `StructuralOnly`; tool output remains `CandidateOnly` / `CompletedUnqualified` until an independent verifier accepts the exact artifact pins. Target qualification requires its own device, constraints, tool versions and physical evidence. A successful launch, loader admission or sample experiment is not equivalence, qualification or signoff.

## Current Studio status

The HybridCPU sample is a manual candidate experiment and remains `CompletedUnqualified / Unmapped`; its RTL is not producer output. The current C# HLS retained replay is `CandidateOnly`, source→RTL `Unmapped`, producer-time verification `NotRun`, and target qualification `NotEstablished`. M0 fresh 8080 capture is blocked on the approved HardwareBridge import/effects contract. See [Studio STATUS](../current/STATUS.md), [owner blockers](../current/BLOCKERS.md), [Core STATUS](../../../CircuitWeave-main/docs/current/STATUS.md), and the [C# HLS roadmap](../roadmap/general-csharp-hls-import/README.md).

## Retained sample evidence

These records document bounded candidate experiments on the local sample, not qualified hardware:

- [Sample overview and status](../../samples/HybridCPU/README.md)
- [WSL/Yosys host-boundary replay](../../samples/HybridCPU/physical-experiment/results/yosys-wsl-boundary-recheck-20261127.md)
- [nextpnr route replay](../../samples/HybridCPU/physical-experiment/results/nextpnr-hook-route-qualification-20261127.md)
- [ASIC experiment evidence](../../samples/HybridCPU/physical-experiment/asic/README.md)
- [Latest sample CMD UI replay](../../samples/HybridCPU/physical-experiment/results/native-e2e-sample-cmd-20261127-current.md)
