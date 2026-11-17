# Artifact formats and evidence boundary

## Input / output classes

| Format | Owner | Studio support | Proof meaning |
|---|---|---|---|
| `cwstudio.project/v1` | Studio | bounded JSON parsing | None |
| `cwstudio.graph/v1` | Studio | read, validate and deterministic DOT | None |
| `hwir/v0.1` | CircuitWeave | read-only structural projection | StructuralOnly |
| `hwbindings/v0.2` | CircuitWeave | planned binding explorer | Status is NOT proof |
| `.sv`, `.v` | CIRCT / providers | future source viewer | Candidate RTL |
| Yosys JSON / SVG | Synthesis pipeline | future schematic provider | Candidate netlist visualization |
| VCD | Verilator or RTL simulator | declaration-only now | Simulation data, not proof |
| FST | RTL tool | future waveform provider | Simulation data |
| verification evidence | CircuitWeave.Verification | planned read-only verification panel | Requires independent chain-of-hash validation |
| source map | CircuitWeave | planned C#↔HWIR↔RTL mapping | Provenance only |

## Trust monotonicity

`Untrusted → StructuralOnly → ProvenanceValidated → VerifiedEvidence`. Studio must never infer progress between levels from file extensions, display labels, manifest status, project folder names or missing fields. Actual proof requires a separate verifier and explicit toolchain/source/HWIR/RTL/target evidence. Current graph reader imports `hwir/v0.1` as StructuralOnly unconditionally.

## Schema evolution

All consumers must fail on unrecognized schema versions. C# DTO and JSON Schema must be regression-tested together. Nodes and edges have stable IDs in each snapshot; IDs cannot be constructed from only user-visible names when overloaded or specialized.
