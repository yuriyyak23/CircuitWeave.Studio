# Source-derived hardware in Studio

The current public processor demonstration is the [Whole Intel 8080 CPU](../../samples/Actual8080/README.md), compiled from a clocked C# transition into HWIR and SystemVerilog by Core, with a separate [SKY130 HD routed artifact](../../whole8080-sky130-rtl.zip). Instructions for SDK export, opening the selected pinned workspace and interpreting verification/physical results are in that guide.

For other supported C# projects, use [C# project to Core publication](FILE_PUBLICATION_AND_LAUNCH.md#c-project-to-core-publication). Supply the selected project, intended semantic roots, exact source closure, required runtime identities and scoped approvals. Core supplies the published design; Studio validates and inspects it. HybridCPU-v2 remains a separate Golden ISE reference for supported scenarios. The Whole 8080 artifact does not establish hardware compilation of the entire HybridCPU-v2 architecture.

Earlier bounded launchers and their dated engineering records remain in version history and retained evidence. They are no longer the public getting-started demonstration. See [formats and evidence](FORMATS_AND_EVIDENCE.md) and [current status](../current/STATUS.md).
