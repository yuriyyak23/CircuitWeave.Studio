# Stage → producer → view → external tool mapping

| # | Stage | Producer/source | UIv2 view | External tools / authority |
|---|---|---|---|---|
| 1 | C# Sources | Roslyn/HardwareBridge source facts | SourceWorkspacePage | No arbitrary C# execution |
| 2 | Bindings & IP | CircuitWeave binding contracts | BindingsWorkspacePage | Evidence gate owned by compiler |
| 3 | HWIR | Canonical graph publication | HwirWorkspacePage | Graphviz only pinned/approved |
| 4 | Optimization | Deterministic pass/MLIR publications | OptimizationWorkspacePage | CIRCT adapter belongs to producer |
| 5 | SystemVerilog | Candidate RTL publication | RtlWorkspacePage | Verible/Slang/Yosys controlled by existing host |
| 6 | Simulation | Published VCD/retire observations | SimulationWorkspacePage | Viewer handoff requires one-use consent |
| 7 | Verification | Independent evidence contracts | VerificationWorkspacePage | SBY/EQY/MCY reports unqualified unless independently accepted |
| 8 | Physical | Published physical/timing reports | PhysicalWorkspacePage | OpenROAD/OpenSTA do not become signoff on install |

A catalog entry never means installation or a permitted launch.
An artifact's digest is integrity, never semantic equivalence.

