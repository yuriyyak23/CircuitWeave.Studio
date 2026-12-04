# Stage 8 publication contract

**Current gate · 2026-12-04:** Studio accepts a publication; it does not infer a physical design from source, HWIR or a tool profile. The exact publication must pin the complete candidate design input set and the ordered lineage from source/HWIR through emitted RTL and any downstream netlist/reports.

## Required publication bindings

- Exact artifact IDs, relative paths, lengths and SHA-256 values for RTL, top-level definition, constraints, target/device/package, libraries/corners and all stage inputs/outputs.
- Producer and tool identities, versions and complete runtime/profile pins.
- Explicit source→HWIR→RTL endpoint evidence. Missing or ambiguous links remain `Unmapped`; similarly named signals or co-produced files do not establish lineage.
- Stage receipts that bind each exact input set to exact outputs, command/tool identity, status and diagnostics. Results stay `CandidateOnly` / `CompletedUnqualified` until an independent verifier accepts the relevant pins.
- Separate target qualification evidence for the selected target, constraints, tools and physical outputs. Generation and Stage 8 launch alone are not signoff.

The host must require an explicit run action, stage only pinned read-only inputs/runtime, bound output and scratch, enforce resource/time/process limits, and support cancellation with process-tree cleanup. Missing/stale inputs, outside access, substituted tools, output overflow, cancellation and cleanup need negative evidence. A failed or cancelled run must preserve the previously accepted session.

## Current evidence and owner gates

The local HybridCPU experiment remains `CompletedUnqualified / Unmapped`; see [sample evidence](../../samples/HybridCPU/README.md) and [boundary recheck](STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md). Current C# HLS retained replay remains `CandidateOnly`, `Unmapped`, producer verification `NotRun`, target qualification `NotEstablished`. Fresh 8080 capture is blocked on the universal HardwareBridge import/effects contract. See [Studio STATUS](../current/STATUS.md), [Core STATUS](../../../CircuitWeave-main/docs/current/STATUS.md), and [open owner tasks](../current/BLOCKERS.md).
