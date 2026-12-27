# Whole Intel 8080 CPU — C# to SystemVerilog and SKY130

This is the principal CircuitWeave Studio CPU demonstration. It uses a C# model of the Intel 8080 architecture, including registers and flags, instruction decode and sequencing, memory and I/O transactions, halt and interrupt state. Core compiles the selected clocked transition into HWIR and synthesizable SystemVerilog. The separate managed emulator and clocked software runner support bounded comparison. Studio consumes the resulting publication; it is not the hardware compiler.

[**Download the generated RTL and routed physical artifact**](../../whole8080-sky130-rtl.zip)

## Hardware entry and data flow

| Item | Scope |
|---|---|
| C# input | [emu8080.Core](source/emu8080.Core/emu8080.Core.csproj), 12 captured C# source files |
| Hardware root | [ClockedCpuExecute.Tick](source/emu8080.Core/ClockedCpuExecute.cs) |
| Managed reference | [Cpu.Step](source/emu8080.Core/Cpu.cs) |
| Clocked reference | [ClockedCpuExecution](source/emu8080.Core/ClockedCpuExecution.cs) and [bus adapter](source/emu8080.Core/ClockedCpuBusAdapter.cs) |
| RTL top | `actual8080_clocked_execute` |
| State/interface | Retained whole-CPU canonical graph records 16 registers / 175 declared state bits, including a 16-bit PC; the packed CPU uses 30 logical ports (historical Host10 inventory). |
| Scope | Whole CPU transition, with external memory/I/O and a defined clock/reset/enable handshake; not a complete machine or electrical clone. |

```mermaid
flowchart LR
    A["C# CPU sources"] --> B["Core SDK: packed Tick root"]
    B --> C["Candidate HWIR"]
    C --> D["SystemVerilog"]
    C --> E["Studio UIv2 reader"]
    D --> E
    D --> F["Yosys SKY130 HD mapping"]
    F --> G["External OpenROAD experiment"]
    G --> H["Routed DEF / layout PNG"]
```

See the [CPU bus contract](cpu-bus-contract.md) for transfer acceptance, waits, reset and interrupt behavior. Capturing all source files does not establish hardware lowering of every managed method; the selected transition root is the actual synthesized entry.

## Latest recorded SDK export (2026-12-25)

The run `ui-current-export-20261225-03` used `ExplicitFilesOnly` and `CandidateOnly`. It recorded one canonical selected root, 12 captured sources, 11 workspace artifacts, producer/structural Yosys and workspace reader exit 0. Release UIv2 displayed the CPU as **STRUCTURAL ONLY — NOT VERIFIED**. Exact recorded pins:

| Identity | SHA-256 |
|---|---|
| Request | `4a08f3fd2471a20957725e434ca1e49981b59bf5937be5b05bc03c65133a2085` |
| Studio manifest | `af308191c1caa660631a6d53b3cefbeb8f58810307da8dc14c94174e005bd222` |
| Canonical HWIR | `12f09c3b6a4abfb0e01280d3af07d2defe857a9d046d43bc7c51a5d51bffddbb` |
| SystemVerilog | `cf706eef82cb7c150c68c455f5890290eccfbdc64f3f301a3211077745fe5336` |

The RTL pin matches the downloadable archive. The SDK's locally measured producer hashes and reader acceptance are not trusted deployed-producer provenance, Host/Local store admission, applied-run publication or independent verification. Source-to-HWIR/RTL navigation requires admitted producer mappings; missing mappings remain `Unmapped`.

## Sky130 HD physical artifact

The root [whole8080-sky130-rtl.zip](../../whole8080-sky130-rtl.zip) is a 2026-12-26 **external** physical-design experiment for the generated CPU RTL, not a Studio workspace or a qualified ASIC package. Extract to a new directory and inspect its `manifest.json`, `physical/inventory.json` and log before any replay. It contains nine files:

| Archive path | Bytes | Contents |
|---|---:|---|
| `rtl/transition.sv` | 329,275 | Generated CPU SystemVerilog |
| `synthesis/mapped.v` | 610,003 | SKY130 HD gate-level Verilog |
| `physical/inventory.json` | 4,322 | Physical experiment metadata and observations |
| `physical/flow.tcl` | 3,818 | Floorplan, placement, routing and timing commands |
| `physical/run-openroad.sh` | 457 | External launch script |
| `physical/openroad.log` | 34,844 | OpenROAD run log |
| `physical/routed.def` | 5,120,232 | Routed design exchange format |
| `physical/routed-layout.png` | 843,262 | Rendered routed layout |
| `manifest.json` | 1,436 | Archive manifest |

Key SHA-256 pins: RTL as above; mapped netlist `4430041c9b693942faad6a0691fb9a9dfdd0593ac60901d3028c7f0a1b0aff1f`; routed DEF `02b41407641bc071aeec6446f692d5aead26f5d13b3f98d93038f6e64c1f293c`.

| Metric | Recorded result |
|---|---|
| Physical tool | OpenROAD `26Q2-1164-g08f67ee5ec`, Ubuntu 24.04; exit 0 |
| Target / die | SKY130 HD; 330 × 330 µm die, nominal 320 × 320 µm core; density target 0.35 |
| Initial mapped instances / area | 3,374 / 21,705.818 µm² |
| Physical components | 16,455 including 1,368 taps and 11,713 fillers |
| Detailed routing | `DetailedRouteComplete`; 0 final reported routing violations |
| Target clock | 20 ns (50 MHz) |
| Timing | Worst slack +5.13 ns; critical path 14.75 ns; global-routing estimated parasitics, ideal clock (pre-CTS) |

These are archive-reported observations, not a certified maximum clock frequency or foundry DRC pass. Clock-tree synthesis, extracted RC/post-CTS timing, GDSII, foundry DRC/LVS, power and IR/EM signoff, trusted EDA provenance and independent qualification are not established by this archive. Replay requires the flow's actual matching Liberty/LEF, tool runtime and approved collateral; the archive alone is not a self-contained PDK or tool distribution.

**Studio S08 boundary:** the external result does not supply an admitted physical report for the current workspace. The built-in OpenROAD experiment rejects a non-null packed producer root and uses a 100 × 100 µm die / 90 × 90 µm core, smaller than the CPU's mapped cell area. A compatible production route, CPU-specific constraints/floorplan, exact artifact bindings and independent evidence remain required. Do not equate external routing with Studio provider acceptance.

## Open in Studio

1. Follow the [installation and Windows UIv2 build guide](../../docs/manuals/INSTALLATION.md).
2. The normal launcher `Open-Actual8080.cmd` forwards to [Open-Actual8080-WholeCpuSdk.ps1](Open-Actual8080-WholeCpuSdk.ps1), which expects `candidate-projects/Actual8080WholeCpuSdk20261225Current/studio.project.json`. This reviewed 2026-12-25 bundle was recorded locally but is **not present in the checked-in tree at the documentation baseline**. Obtain the exact reviewed bundle or produce and review a new export; do not bypass the pins or substitute a different snapshot.
3. With the reviewed bundle and matching source bytes in place, run from the repository root:

```cmd
samples\Actual8080\Open-Actual8080.cmd -VerifyOnly
samples\Actual8080\Open-Actual8080.cmd
```

The check binds the manifest, 11 artifacts, 12 source files and selected packed root; successful byte verification does not prove UI execution or qualification. The opener requires Release UIv2.

To inspect a **historical** checked-in CPU workspace, open [Actual8080WholeCpuSdkCurrent/studio.project.json](candidate-projects/Actual8080WholeCpuSdkCurrent/studio.project.json) through Studio's ordinary publication picker. Select the canonical root in Overview if needed. Its [README](candidate-projects/Actual8080WholeCpuSdkCurrent/README.md) records its own older RTL/HWIR pins. It does not represent the latest archive or current-source replay. The external ZIP is not a `studio.project.json`; opening the PNG/DEF or Verilog is independent of publication admission.

## Produce a new candidate

[Export-Actual8080-Sdk.ps1](Export-Actual8080-Sdk.ps1) is the standalone SDK path, separate from the [Host capture script](Build-Actual8080-WholeCpu.ps1). Use Windows PowerShell 7.4+, the pinned .NET SDK, Git, a compatible built Core CLI, the exact reader binaries and Yosys runtime/profile expected by the script, and available pinned SDK metadata references. The sample-specific companion selects the exact Tick source and top. Machine-local paths and hashes must be reviewed on the intended machine; the checked-in template and profile do not install the runtimes.

```powershell
pwsh -NoProfile -File samples/Actual8080/Export-Actual8080-Sdk.ps1 `
  -CoreCheckout 'C:\work\CircuitWeave' `
  -OutputParent 'C:\work\actual8080-new-export'
```

Use a new absolute output directory. The script constructs the captured-source request, invokes Core `csharp-hls produce` with `--clocked-rtl CandidateOnly --result-format compilation-v1`, checks Yosys and reader acceptance, and records commands and output. Any new source, companion, runtime or producer requires new artifact review and pins. The original workspace and archive remain immutable. The separate evaluated-project Host route last recorded a fresh-capture refusal on the file-bearing `/sourcelink` option before Core compilation; SDK success does not resolve that refusal or establish Local publication.

## CPU execution and verification

[Run-Actual8080-Clocked.ps1](Run-Actual8080-Clocked.ps1) supports pinned ROM input, bounded edges/steps, optional pinned port-read replay, and separate `Clocked` / `Managed` execution modes. This runs the software model, not the generated RTL. See [opcode coverage](cpu-opcode-coverage.md), [bus contract](cpu-bus-contract.md) and [whole CPU backlog](whole-cpu-studio-backlog.md).

| Check | Evidence boundary |
|---|---|
| Static decode inventory | 256 opcode bytes in managed and clocked source (244 documented encodings + 12 aliases); not proof of behavior. |
| Historical four-way comparison | MAME 0.285, managed C#, clocked C# and exact older RTL: 81/256 distinct bytes, 3,110 retirement observations. |
| Historical bus schedules | 15 retained comparisons, 16 fields matched; not an independent electrical timing oracle. |
| Current source | Separate bounded managed/clocked MAME comparisons are recorded; earlier RTL evidence stays bound to its own bytes. |
| Archived RTL | Structural and external physical results available; fresh same-source four-way semantic replay, complete flag/opcode/interrupt/wait coverage and independent equivalence remain open. |

The historical observations do not automatically apply to the latest RTL SHA. A successful synthesis or route is not a functional verification verdict. The [external simulation receipt proposal](../../docs/contracts/actual8080-external-simulation-request.md) describes the separate missing receipt boundary.

## Further engineering records

- [Development handoff](handoff-actual8080.md) — dated runs, exact source/artifact identities, refusals and local evidence paths.
- [Whole-CPU Studio audit](../../docs/whole-cpu-studio-audit-20261224.md) — dated baseline, not a replacement for the later archive.
- [Current project status](../../docs/current/STATUS.md) and [open owner tasks](../../docs/current/BLOCKERS.md).
- [Source model and hardware root](source/emu8080.Core/README.md).

Earlier method-level experiments and historical manifests remain in repository history and retained evidence. They are not the current CPU demonstration.
