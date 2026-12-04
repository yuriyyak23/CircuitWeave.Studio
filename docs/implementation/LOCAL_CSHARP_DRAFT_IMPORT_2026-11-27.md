# Local C# source draft import

The Studio draft import is a source-only publication. It captures selected file bytes and a bounded inventory of syntactic type locations, then opens that publication through the ordinary loader. It does not run MSBuild/restore/compiler evaluation, prove the complete project closure, resolve generated sources, or publish HWIR. Treat it as `CandidateOnly` source inventory, not producer capture or hardware provenance.

For current HLS capture and admission status, see [Studio STATUS](../current/STATUS.md), [Core STATUS](../../../CircuitWeave-main/docs/current/STATUS.md), and the [C# HLS import roadmap](../roadmap/general-csharp-hls-import/README.md). The old seven-file 8080 draft observation is historical; it does not establish a fresh universal HardwareBridge capture.
