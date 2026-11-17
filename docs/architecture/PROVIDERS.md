# External tool providers

The shared registry and approval bridge own fixed capabilities. Tool Center constructs a host from a validated local profile and accepted workspace; an installation report is inventory and a download report is metadata, neither a pin nor permission to execute. Missing or stale identities fail closed. Opening a project does not inspect or launch tools.

Profile-backed fixed version actions cover Graphviz, CIRCT/firtool, Yosys, Slang, Verible lint/format, Icarus, vvp and Verilator. Actual availability depends on the local executable and runtime pins. Graphviz candidate layout additionally requires a trusted runtime map and produces sanitized SVG. GTKWave uses an explicit, separate preview and handoff bound to the selected VCD and runtime. Execution is user initiated, uses fixed arguments, bounded time and output, and supports cancellation; tool output remains unqualified.

Yosys JSON and VCD readers are bounded data-only fallbacks. Formal SBY/EQY/MCY reports, IP/CSR declarations and source/library catalog entries are read-only or descriptive; they do not grant execution. ROHD and WaveCrux are separate projects; wellen is a Rust library. Source trees and archives are not installed programs.

Slang/Yosys source execution and Icarus compilation/simulation remain blocked pending their respective gates. A version probe, hash, viewer opening or report PASS is not source-to-RTL equivalence or formal proof. WebView2 policy must not be globally relaxed or networking enabled for an adapter. See [security gates](external-tools/SECURITY_GATES.md), [format boundaries](external-tools/VIEWER_AND_FORMATS.md), and [adoption status](../roadmap/External_Tools_Adoption_2026-11-10.md).
