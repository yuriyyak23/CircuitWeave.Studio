# 8080-style six-output ALU experiment

This standalone sample exposes the current synthetic U4 ALU artifact through the ordinary `cwstudio.project/v1` reader. It is an 8-bit ALU experiment with `result`, carry (`cy`), auxiliary carry (`ac`), zero (`z`), sign (`s`) and parity (`p`) outputs, plus a selectable carry-in.

## Import in Studio UIv2

Open `studio.project.json` with the ordinary UIv2 project import. The default graph is the pinned canonical HWIR; the project also includes the pinned SystemVerilog candidate. Both are byte-pinned in the project manifest. `experiment-manifest.json` pins the wider experiment bundle.

## Evidence and limits

The inherited run record reports 131,072 vectors across all byte pairs and carry-in values, a positive RTL simulation, and detection of inverted-carry and swapped-carry/aux-carry mutations. The exact vector file and testbench are included for repeatable examination. This is a `SyntheticOnly`, `CandidateOnly`, `NotAdmitted` Prototype experiment. It is not a capture of `emu8080.Core`, does not prove actual `Ops.ADC` ordered effects, has no accepted Source→RTL lineage (`Unmapped`), and is not qualification evidence. The ToolBridge profile is Proposed; this sample does not promote its status.

The immutable source package is Core `artifacts/csharp-hls/contract-verifications/20261213-u4-alu-rtl-cbba2663/evidence.zip`; `experiment-manifest.json` records byte lengths and SHA-256 values for the included artifacts. No Studio.WinUI project is involved.
