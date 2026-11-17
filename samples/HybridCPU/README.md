# HybridCPU preview assets

**No source was compiled to RTL to produce these files.** These assets are intentionally synthetic and illustrate only file contracts, graph structure, a VCD declaration header, and panel data. They are not a Golden oracle trace, output of CIRCT, a CPU placement or a verification report.

The importer recognizes `hwir/v0.1` camelCase JSON; it returns `StructuralOnly`, never `VerifiedEvidence`. The WinUI app no longer opens synthetic data by default: use Browse/Open to load this intentionally conceptual sample, or run `Run-HybridCpu-AddWord.cmd` to publish and open a **real source-derived** Golden AddWord HWIR candidate. The sample files remain synthetic and are never treated as compiled hardware.

Source-of-truth architecture: [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave). Golden model: [HybridCPU-v2](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL).
