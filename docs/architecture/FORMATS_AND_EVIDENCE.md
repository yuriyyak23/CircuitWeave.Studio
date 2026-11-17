# Artifact formats and evidence

| Format | Studio support | Qualification |
|---|---|---|
| `cwstudio.project/v1` | Bounded manifest parsing and artifact admission | Declared identity and digest checks |
| `cwstudio.graph/v1` | Graph validation and deterministic DOT export | Structural inspection |
| `hwir/v0.1` | Read-only structural projection | `StructuralOnly` |
| `hwbindings/v0.2` | Bounded read-only bindings inspection | Producer declarations |
| SystemVerilog / Verilog | Bounded source inspection | Candidate RTL |
| Yosys JSON | Bounded netlist inspection and connectivity view | Candidate connectivity |
| SVG | Sanitized display for supported paths | Visualization |
| VCD | Bounded declaration and value readers, indexed time range reads | Recorded waveform data, with X/Z values preserved |
| `cwstudio.retire-trace/v1` | Bounded candidate trace reading and comparison | Candidate trace observations |
| `cwstudio.sourcemap/v1` | Read-only source location and graph associations | Producer mapping |
| Supported formal and simulation receipts | Bounded inspection and comparison with manifest-bound artifact identities | Producer claims |

FST and other waveform adapter candidates are tracked in the [adoption roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md). Separate [provider gates](external-tools/SECURITY_GATES.md) govern tool execution.

## Evidence and schema changes

Format validation establishes that a reader can admit an artifact. A matching digest binds bytes to a declaration. Independent verification requires a separate verifier and evidence joining the source, HWIR, RTL, target and toolchain. Studio imports HWIR as `StructuralOnly`.

Consumers refuse unsupported schema versions. Validate DTO and schema changes together. Node and edge identities must stay stable within each snapshot and account for overloads and specializations.
