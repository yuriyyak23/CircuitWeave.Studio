# HybridCPU preview assets

> Образец содержит отдельные demonstration artifacts. Для открытия используйте [UIv2 launcher](../../README.md#build-and-launch), файл [HybridCPU.cwsolution](HybridCPU.cwsolution) или [studio.project.json](studio.project.json). Локальный sample profile и Stage 8 эксперименты описаны в [матрице инструментов](../../docs/architecture/PROVIDERS.md).

**No source was compiled to RTL to produce these files.** These assets are intentionally synthetic and illustrate only file contracts, graph structure, a synthetic VCD waveform, and panel data. They are not a Golden oracle trace, output of CIRCT, a CPU placement or a verification report.

The importer recognizes `hwir/v0.1` camelCase JSON; it returns `StructuralOnly`, never `VerifiedEvidence`. The WinUI app no longer opens synthetic data by default: use Browse/Open to load this intentionally conceptual sample, or run `Run-HybridCpu-AddWord.cmd` to publish and open a **real source-derived** Golden AddWord HWIR candidate. The sample files remain synthetic and are never treated as compiled hardware.

Source-of-truth architecture: [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave). Golden model: [HybridCPU-v2](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL).

## Open the sample in UIv2

Choose **File → Open Studio solution…** and select [HybridCPU.cwsolution](HybridCPU.cwsolution). This JSON file restores the publication, the sample C# project in Solution Explorer and the Sources tab. You can also open `studio.project.json` directly to inspect the publication.

The publication contains a synthetic C# excerpt with verified capture bytes. `<local directory>\AddWordSample.cs` is its embedded Windows capture identity. The source viewer reads the captured bytes and the local project browser lists [the adjacent sample project](CSharpSample/HybridCpu.Sample.csproj). Neither implies a mapping to the sample HWIR.

Use **File → Save Studio solution as…** to save your solution. Keep the referenced publication and C# inputs alongside the solution or at the saved locations. Moving a folder together preserves paths saved relative to the solution file.

The sample solution opens all eight engineering tabs. Its blocked binding, handwritten MLIR and SystemVerilog, and synthetic VCD exercise the read-only views. Verification and Physical Design include explicit NotRun reports. The sample supplies no pass journal, independent verification or timing metrics.

## UIv2 with the project-local external-tool profile

Run [Open-HybridCPU-UIv2.cmd](Open-HybridCPU-UIv2.cmd) from this folder to open this sample publication with [external-tools.local.json](external-tools.local.json). The launcher passes absolute quoted paths, so the repository and tool-install paths may contain spaces. GTKWave is included as a pinned executable and runtime; the VCD viewer is only opened after a separate explicit user action in Studio. Startup, loading the project, and loading the profile launch no EDA tools.

The local profile has 11 exact Windows executable pins: Slang Server, Verible lint/format, Yosys, nextpnr-ice40, Icarus, vvp, Verilator, GTKWave, CIRCT `circt-opt`, and `firtool`. The active sample profile also pins WSL/bubblewrap/cgroup runtime closures for explicit Yosys and nextpnr experiments, plus a separate OpenROAD/SKY130 HD runtime and collateral closure. Physical → Overview exposes explicit Yosys structure, HX-family mapping, SKY130 Liberty area, boardless nextpnr and Yosys→OpenROAD placement actions after their prerequisites are satisfied. The fixed **Check nextpnr --version once** action remains a separate identity probe. The WSL P&R experiment does not use the Windows OSS CAD Suite nextpnr executable pin. WSL runtime-only trees remain in the sample directory and are excluded from app-output copying; the local profile references the original sample paths. It references the adjacent copied [installation report](external-tools-installation-report.json) and [toolchain lock](external-tools-toolchain-lock.json). Its executable paths are machine-local; validate or regenerate the pins after moving/updating that installation. [external-tools.example.json](external-tools.example.json) is a placeholder template, not the active profile.

The other entries in the Studio tool catalog are not all active capabilities on this machine: Graphviz, Surfer, standalone OpenSTA, Magic, Netgen and KLayout are not present as supported pinned execution providers in this profile. OpenROAD is available only through the separately pinned WSL experiment described below; it is not a Windows executable pin. SBY/EQY/MCY are present in the installed tool bundle but are not registered as Studio execution providers. The copied installation report records source-only viewers separately from usable binaries. Source/C# compilation and canonical IR remain producer-owned; external design-input actions require explicit user invocation and preserve their experimental qualification status.

A separate Icarus Verilog 12.0 WSL runtime completed 263 explicitly requested testbench checks against the handwritten sample RTL in the bounded guest. It is **not** in the active tool profile and the result is simulation sanity only, not equivalence proof, synthesis evidence, producer verification or signoff. Reproduction, exact runtime identities and limits are recorded in [the physical experiment notes](physical-experiment/icarus-wsl/README.md).

### Runtime pin audit · 2026-12-13

The non-WinUI audit command `pwsh -NoProfile -File samples/HybridCPU/Verify-And-RepairRuntimeTools.ps1 -ReportPath artifacts/runtime-tools-audit/20261213/runtime-tools-audit.json` exited 1. Its [machine-readable report](../../artifacts/runtime-tools-audit/20261213/runtime-tools-audit.json) is 145,666 bytes with SHA-256 `3D62C431C5DE88CC981C0DA6ED2DCF143464D67B3259A44DA1B636CCCE855227`. It made no repairs and changed no pins.

Windows runtime maps and executable pins were exact except `nextpnrIce40Runtime.pythonTree`: the 10,535-file, 250,381,978-byte tree had an identity SHA mismatch. WSL Yosys config-map audit was Blocked (300 pins: 26 exact, 15 missing, 259 SHA mismatches); its lock audit was Blocked (304 pins: 27 exact, 18 missing, 259 length-and-SHA mismatches), and the sandbox `bwrap` file was missing. OpenROAD and OpenSTA WSL runtimes were `EvidenceUnavailable`; nextpnr WSL runtime was `LockPinMismatch`. Package search found one exact archive, one present with a hash mismatch, and nine absent. These results do not authorize replacing system binaries, substituting packages, downloading unverified archives, or changing pins. Recheck when exact pinned package sources and complete per-file locks are available.


## Physical Design

Run the sample CMD, open Physical Design and select `scalar_addw_preview`. Each experiment starts from its own explicit action and supports cancellation. The profile is machine specific. Revalidate paths and pins after changing tools.

| Action | Sample measurement |
|---|---|
| Yosys generic / iCE40 HX | Logic counts / HX mapped resources. The HX result has 32 LUTs and 31 carry cells. |
| nextpnr HX8K/CT256 | 34 logic cells and 128 I/O for the handwritten sample in the provider replay. The empty PCF leaves I/O unconstrained. |
| SKY130 HD TT mapping | 982.192 µm² mapped standard-cell area before placement. |
| OpenROAD | Experimental placement, route and virtual-clock timing. |
| Standalone OpenSTA | Virtual-clock timing on the exact mapped netlist and pinned Liberty/SDC. |

The RTL is handwritten. The tool outputs remain `CompletedUnqualified` / `Unmapped`. The publication's `sample-physical.txt` remains a `NotRun` fixture. See the [current UI replay](physical-experiment/results/native-e2e-sample-cmd-20261127-current.md), [isolation replay](physical-experiment/results/yosys-wsl-boundary-recheck-20261127.md) and [ASIC evidence](physical-experiment/asic/README.md).

### Save the experimental OpenROAD result

After an explicit OpenROAD run completes, use **Save routed DEF and receipt bundle** to choose a new ZIP destination outside this accepted project. The ZIP contains the exact SHA-checked routed DEF, the run receipt, and bounded reports. The receipt binds the manual sample RTL candidate, mapped netlist, pinned Yosys/OpenROAD runtimes, SKY130HD Liberty/LEF, SDC, script, metrics and DEF hashes. It labels the run `CompletedUnqualified` / `Unmapped`, leaves producer publication null, and says independent DRC was not run by the save action. It is an experiment record; it does not turn the hand-written RTL into Core output or establish signoff. The native Save dialog has not yet been covered by UI automation; pure writer behavior is covered by UIv2 smoke.

Native picker automation was attempted 2026-11-27 after a successful sample CMD OpenROAD repeat, but UIA root discovery selected an unrelated browser window and could not operate the Save control. The experiment hook was removed; no native ZIP save/cancel result is claimed. The writer-level checks remain passed. Follow-up: identify the actual picker host/window and verify save plus cancel end to end.

Native Save/Cancel was verified 2026-11-27 through the standard CMD path. UIA captured the Save picker foreground window, saved a new ZIP with a receipt bound to routed DEF SHA `47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE`, checked `CompletedUnqualified`, then canceled a second picker without changing the first file. Temporary test ZIP `C:\Users\Yuriy\Desktop\openroad-route-experiment-20261126-221829-454.zip` was removed by the harness after verification. UIv2 smoke passed 1,137; NativeE2E exited 0. A zero-byte optional routing report is now SHA-checked and included as a zero-byte ZIP entry. Native picker is no longer NotRun; signoff/lineage/target requirements remain open.

Repeat NativeE2E save/cancel check used `C:\Users\Yuriy\Desktop\openroad-route-experiment-20261126-222009-000.zip`; it checked the exact archived DEF SHA and receipt, then confirmed Cancel preserved the ZIP byte-for-byte. The test removed its output afterward; the path is now absent. Smoke remains 1,137 passed.

### Replay the saved UI bundle through independent checkers

After the native Save/Cancel E2E, a retained UI-created ZIP was consumed by `physical-experiment/asic/bundle-replay/run-ui-route-bundle-independent-checks.sh`. The verifier checked the product receipt, report hashes, exact DEF bytes and manually authored source before dispatching the pinned sandboxed Magic, KLayout and Magic-extract/Netgen flows. Bundle SHA `4DE18E54DBDB7FD905E6963CC30D99A755B92AE6D9084DE9B6C2B5797578A054`; routed DEF SHA `47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE`. Magic Manhattan 111/99/99, Euclidean 0/0/0; KLayout 2/2/2 with canonical controls matching and route-only zero; Netgen positive `UniqueMatch`, negative mutation `Mismatch`. Findings remain diagnostic/unqualified. Details, command and receipts: [bundle replay record](physical-experiment/asic/bundle-replay/README.md).

### Current sample-CMD rerun · 2026-11-27

On the current tree, the native `Open-HybridCPU-UIv2.cmd` replay again passed passive startup and explicit/repeated Yosys HX, pinned boardless nextpnr-HX8K/CT256 (with Cancel), SKY130 HD TT Liberty area, and Yosys→OpenROAD placement/route/virtual-clock STA. The exact output remained `CompletedUnqualified` / `Unmapped`; this is hand-written sample RTL, not a Core-compiled artifact. DEF SHA `47D8CADD…B67201ACE`, OpenROAD script SHA `86F09A8B…F7636F4A`. See the [full current replay evidence](physical-experiment/results/native-e2e-sample-cmd-20261127-current.md) for commands, versions/digests and measurements.

**Independent STA check · 2026-11-27:** The exact sample Yosys mapped netlist, SKY130 HD TT Liberty and virtual-clock SDC were analyzed twice by standalone OpenSTA 3.1.0 under bubblewrap. The worst path was `b[1] → result[31]`, slack `−0.078980 ns`; this run has no placement parasitics/SPEF and is not comparable to OpenROAD placement-based slack or a timing pass. Tool/runtime/input hashes and outside-file refusal are in [the independent OpenSTA experiment](physical-experiment/asic/opensta-independent/README.md).

**Standalone OpenSTA UI action · 2026-11-27:** Physical Design now exposes a separate explicit action for the exact published `scalar_addw.sample.sv` artifact ID/top/source SHA and its pinned mapped netlist, Liberty and experiment SDC. Through the standard CMD, UIA confirmed passive startup, cancellation without a report identity, and two repeat-stable analyses. Result remains `CompletedUnqualified` / `Unmapped`: virtual-clock STA on a mapped netlist, no placement parasitics/SPEF. Provider and UI commands, runtime lock, resource limits, negative checks and outstanding stress probes: [native OpenSTA UI record](physical-experiment/results/opensta-ui-native-e2e-20261127.md).

**Host stage ACL hardening · 2026-11-27:** This machine's shared `%TEMP%` grants write access to additional principals, so Yosys WSL, nextpnr, OpenROAD, standalone OpenSTA and Icarus now use a checked per-user stage under `%LOCALAPPDATA%\CircuitWeaveStudio\private-stages`. The smoke test verified the stage ACL and live Yosys working path. Current Yosys HX positive run, broad-ACL Windows include denial, and sample CMD OpenSTA cancel/repeat passed. Results remain sample-only and Unmapped; same-user/admin mutation and elevated/kernel-level alias checks remain outside evidence. Exact commands and digests: [recheck log](physical-experiment/results/yosys-wsl-boundary-recheck-20261127.md).

**nextpnr fixed-route hook boundary · 2026-11-27:** The current sample action has no caller-supplied nextpnr arguments, hook path, or Python environment override; its captured sandbox launch exposes the pinned staged Yosys JSON and empty experiment PCF as read-only inputs. The live Yosys→nextpnr cgroup run passed with stable hashes. This qualifies only the current fixed route, not embedded Python generally or malicious netlist behavior. [Evidence](physical-experiment/results/nextpnr-hook-route-qualification-20261127.md).

**Current UI confirmation · 2026-11-27:** After the nextpnr launch audit, the standard sample CMD NativeE2E passed again with exit 0: passive startup, Yosys/nextpnr cancel and repeat, SKY130 HD area, OpenROAD route/repeat and UI DEF SHA validation. The separate OpenSTA UI route also passed Cancel and repeat with stable report SHA. All outputs remain experiment-only `CompletedUnqualified` / `Unmapped`. See [current NativeE2E evidence](physical-experiment/results/native-e2e-sample-cmd-20261127-current.md#current-tree-ui-confirmation-after-hook-route-check--2026-11-27).

**Fresh OpenROAD result-bundle replay · 2026-11-27:** The current UI Save picker exported a bounded ZIP, cancellation left it byte-identical, and the exact ZIP was consumed by the independent sandboxed Magic/KLayout/Netgen replay. The ZIP and receipts are preserved under [the current replay folder](physical-experiment/asic/results/ui-route-bundle-independent-replay-20261127-current-tree/); source mismatch was refused before output creation. Findings remain unqualified diagnostics, not signoff. Details and hashes: [bundle replay record](physical-experiment/asic/bundle-replay/README.md#fresh-current-tree-ui-bundle-replay--2026-11-27).
## General Core C# HLS producer in the wizard

The wizard exposes **Build from Core request…** as an explicit action separate from passive draft export. It needs the machine-local `csharp-hls-producer.local.json` next to `external-tools.local.json` and a frozen Core request JSON; it does not yet create that request from a `.csproj`. Runtime pins, the exact verified route, and the current capture boundary are documented in [the integration record](../../docs/implementation/GENERAL_CSHARP_HLS_IMPORT_2026-11-28.md).

# Intel 8080 ADD wizard run (candidate only)

The local, ignored `intel8080-bridge-profile.local.json` opts this checkout into the explicit UI action **Export and run Intel 8080 ADD candidate** in the C# source import wizard. It points to a self-contained, SHA-locked Bridge runtime in the local Core artifacts checkout, the local WSL distribution and a pinned ADD behavior projection. `external-tools.local.json` supplies the separately pinned WSL bubblewrap/cgroup helper. These machine-local paths are intentionally not portable; a clean checkout needs an independently reviewed runtime/profile setup before the action becomes available.

The wizard first writes a normal read-only draft publication. Only the separate explicit Bridge action runs the fixed `Ops.ADD` sum9 candidate. The host requires a fresh one-use action, pins and leases Bridge/runtime/native inputs in a private read-only stage, applies WSL namespace and cgroup limits, supports cancellation, validates the producer receipt, and opens the resulting publication through Studio's normal loader. Existing output folders are never overwritten.

This candidate is not a complete 8080 CPU: it models the widened ADD sum only, has no flags or RTL, and carries no equivalence proof. Studio displays it as StructuralOnly / NOT VERIFIED. The real `emu8080.Core.csproj` wizard path and opening both the candidate HWIR publication and draft C# Sources publication passed UIv2 on 2026-11-27. See [the implementation and current evidence](../../docs/implementation/INTEL8080_BRIDGE_ADD_2026-11-27.md).
