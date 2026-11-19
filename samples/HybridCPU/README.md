# HybridCPU preview assets

**No source was compiled to RTL to produce these files.** These assets are intentionally synthetic and illustrate only file contracts, graph structure, a synthetic VCD waveform, and panel data. They are not a Golden oracle trace, output of CIRCT, a CPU placement or a verification report.

The importer recognizes `hwir/v0.1` camelCase JSON; it returns `StructuralOnly`, never `VerifiedEvidence`. The WinUI app no longer opens synthetic data by default: use Browse/Open to load this intentionally conceptual sample, or run `Run-HybridCpu-AddWord.cmd` to publish and open a **real source-derived** Golden AddWord HWIR candidate. The sample files remain synthetic and are never treated as compiled hardware.

Source-of-truth architecture: [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave). Golden model: [HybridCPU-v2](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL).

## Open the sample in UIv2

Choose **File → Open Studio solution…** and select [HybridCPU.cwsolution](HybridCPU.cwsolution). This JSON file restores the publication, the sample C# project in Solution Explorer and the Sources tab. You can also open `studio.project.json` directly to inspect the publication.

The publication contains a synthetic C# excerpt with verified capture bytes. `C:\StudioSample\HybridCpu.Sample\AddWordSample.cs` is its embedded Windows capture identity. The source viewer reads the captured bytes and the local project browser lists [the adjacent sample project](CSharpSample/HybridCpu.Sample.csproj). Neither implies a mapping to the sample HWIR.

Use **File → Save Studio solution as…** to save your solution. Keep the referenced publication and C# inputs alongside the solution or at the saved locations. Moving a folder together preserves paths saved relative to the solution file.

The sample solution opens all eight engineering tabs. Its blocked binding, handwritten MLIR and SystemVerilog, and synthetic VCD exercise the read-only views. Verification and Physical Design include explicit NotRun reports. The sample supplies no pass journal, independent verification or timing metrics.
