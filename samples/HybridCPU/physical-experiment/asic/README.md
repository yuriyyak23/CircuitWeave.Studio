# SKY130 HD Yosys area experiment

This is sample-only technology collateral and an experiment record. It is not a Core publication, producer semantic claim, verified physical result, or signoff artifact. The RTL is the handwritten synthetic candidate `scalar_addw.sample.sv` (SHA-256 `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`), with explicitly selected top `scalar_addw_preview`.

## Sample extracted-layout connectivity experiment

The separate Magic/Netgen experiment now produces a repeatable unique transistor-level signal-connectivity match for the routed sample and detects a negative input-net mutation. It compares 150 mapped instances across 276 nets. The 17 used cell geometries match the pinned ORFS GDS; the merged-LEF audit confirms macro sizes, signal access geometry, and VPWR/VGND met1 access. Bulk-pin geometry is excluded. Physical power/body endpoints are taken from the extracted layout, so PDN and power integrity are outside the comparison. This remains an unqualified experiment, not producer lineage, a Studio action, or signoff. Reproduction steps, pins, receipts, and limits are in [the Netgen experiment record](netgen-lvs-probe/README.md) and [source-correlation report](../results/netgen-lvs-source-correlation-20261126.md).

## Pinned library

The active sample profile includes `usr/share/yosys/sky130_fd_sc_hd__tt_025C_1v80.lib` as an optional Yosys runtime data pin. Only the SKY130 area-estimation action stages and leases this additional file; generic and iCE40 runs keep their original runtime closure.

- Library: SkyWater SKY130 high-density standard cells, typical `tt_025C_1v80` corner (25 °C, 1.80 V).
- Source: `The-OpenROAD-Project/OpenROAD-flow-scripts`, commit `7aee0ab06c2d77b794ed8ae8f21883af676ce8d0`, `flow/platforms/sky130hd/lib/sky130_fd_sc_hd__tt_025C_1v80.lib`.
- Upstream Git blob SHA-1: `5773657fe730d984ac06726d0addfdad80395b9b`.
- Bytes: 12,800,135; SHA-256: `EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9`.
- Matching technology LEF and merged standard-cell LEF are also pinned for follow-up physical work. Their exact upstream blob IDs, sizes and SHA-256 values are in [the collateral lock](sky130hd/lock.json).
- License: Apache-2.0; copy of the upstream SkyWater PDK license is [LICENSE.txt](sky130hd/LICENSE.txt), SHA-256 `CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30`.

The reported area is the sum of mapped standard-cell `area` values from this Liberty file. For every one of the 17 mapped cell types in the saved report, Liberty area matches merged-LEF `SIZE width × height` in square microns. Example: `sky130_fd_sc_hd__a2111o_1` has Liberty area 11.2608 and LEF size 4.14 µm × 2.72 µm, whose product is 11.2608 µm². This supports reporting the Liberty sum in µm² for this exact library and mapped-cell set.

## OpenROAD floorplan and placement probe

OpenROAD is available as both the earlier **separate CLI probe** and the newer **explicit product-host/UI experiment**. The older notes below describe the manual runs; the product action is documented in the current section at the end of this file.

- Runtime and package provenance: [OpenROAD runtime lock](openroad-runtime.lock.json) and [observed Ubuntu package inventory](openroad-ubuntu-24.04-packages.json).
- The package copyright/license notice is retained as [OPENROAD-LICENSE.txt](OPENROAD-LICENSE.txt).
- OpenROAD `26Q2-1164-g08f67ee5ec` is pinned by package SHA-256 `F3F1EEAA18F327503F72CC45DCEF5B1514EC2E89726EC53B4553BF4F951168A3` and executable SHA-256 `FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3`.
- The complete OpenROAD ELF/Tcl runtime closure is separately captured in [the WSL runtime lock](openroad-wsl-runtime.lock.json): 369 regular files, 232,526,881 bytes, aggregate identity `3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3`. The lock SHA-256 is `7D2FACE7158F70C352D9C69B4828A072D806EDBA6AE92E6C0938809D794D938B`. The current Yosys runtime lock SHA-256 is `6D333394091CC163B48767AB161CDE04E9E12581C581C626F6EC4015303F47DE` (298 pinned files).
- To recreate the WSL install, register Ubuntu 24.04 with `wsl.exe --install --distribution Ubuntu-24.04 --no-launch`, initialize it, then run in its shell:

  ```bash
  python3 -c 'import urllib.request; urllib.request.urlretrieve("https://vaultlink.precisioninno.com/api/releases/26Q2-1164-g08f67ee5ec/openroad_26Q2-1164-g08f67ee5ec_amd64-ubuntu-24.04.deb/download", "/tmp/openroad_26Q2-1164-g08f67ee5ec_amd64-ubuntu-24.04.deb")'
  echo 'F3F1EEAA18F327503F72CC45DCEF5B1514EC2E89726EC53B4553BF4F951168A3  /tmp/openroad_26Q2-1164-g08f67ee5ec_amd64-ubuntu-24.04.deb' | sha256sum -c -
  sudo apt-get update
  sudo apt-get install /tmp/openroad_26Q2-1164-g08f67ee5ec_amd64-ubuntu-24.04.deb
  openroad -version
  ```

- The script verifies the Ubuntu 24.04 package inventory (569 packages), tool versions and hashes, all 297 Yosys runtime files and all 365 OpenROAD runtime files, plus staged RTL/Liberty/LEF hashes. It snapshots inputs and both tool runtimes into a read-only temporary WSL directory, then runs both tools inside bubblewrap with user namespaces, no network, dropped capabilities, uid/gid 65534, only explicit input/runtime mounts, and a writable output mount. `timeout`/`prlimit` cap runtime, CPU, address space, process count and output-file size. Each result directory is new; the script refuses to overwrite an existing one.
- Exact sample command (run from PowerShell, replacing the output directory with a new path):

  ```powershell
  wsl.exe -d Ubuntu-24.04 --exec /bin/bash -lc 'CW_RESULT_DIR=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/HybridCPU/physical-experiment/asic/results/run-15 bash /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/HybridCPU/physical-experiment/asic/run-sky130hd-place-probe.sh'
  ```

Four hardened runs (13, 14, 17 and 18) verified all 569 installed Ubuntu packages, all 297 Yosys runtime files, all 365 OpenROAD runtime files, and staged input pins; mapped netlist, OpenROAD metrics, DEF and ODB hashes match exactly. Raw Yosys JSON has a different invocation field because each isolated staging directory is unique; after removing `creator` and `invocation`, parsed stats have the same canonical SHA-256. OpenROAD floorplanned a **test-only 100 × 100 µm die** and 5 µm nominal core margin, automatically placed pins, globally placed and legally placed all 150 mapped instances with zero placement failures. The snapped core area was 7,807.488 µm²; the report design area was 982.192 µm² and legalized utilization was 12.5801%. The only OpenROAD warning was core-edge snapping to site/row boundaries. Runs 17 and 18 exercise the fully packaged runtime closure from the lock above.

This is a pre-route floorplan and placement probe, not P&R completion or physical signoff. No SDC, clock, timing acceptance, routing, power grid, power, GDS, DRC, LVS, package model, board-derived dimensions, or independent verification was used. Results and exact repeat hashes: [probe report](openroad-place-probe-report.json), [run 13](results/run-13/sha256sums.txt), [run 14](results/run-14/sha256sums.txt), [run 17](results/run-17/sha256sums.txt), [run 18](results/run-18/sha256sums.txt). At the time of these initial CLI runs the flow was not yet available in UI; the later product integration and its current evidence are documented below. The result remains `CompletedUnqualified` and lineage remains `Unmapped`.

## Previous product action: Yosys area only

In the sample launched by `Open-HybridCPU-UIv2.cmd`, open **Physical Design**, confirm the accepted RTL candidate, enter top `scalar_addw_preview`, then explicitly click **Estimate SKY130 HD standard-cell area**. The action maps logic using Yosys `synth -noabc`, `dfflibmap`, `abc -liberty`, and `stat -liberty -json`. It runs through the pinned WSL/bubblewrap/cgroup host, stages the exact selected Liberty pin, and is cancellable from the UI.

Observed product-host result:

- Mapped area: **982.192 µm²**.
- Mapped library cell types: 17; total instances: 150.
- Source SHA-256: `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`.
- Yosys ELF SHA-256: `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`.
- Liberty SHA-256: `EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9`.
- WSL runtime closure SHA-256 (including this Liberty): `BEA40DBD6918942D0FFD669F0FEF1F5E0DF6439D9232B93FF2B7086DA76A7966`.
- Yosys statistics JSON SHA-256: `13DE98C9BCA2135D1C1D459F45170067B1A5EAF64A3C8D422FAA8D22695856C0`.
- Repeated product-host runs produced identical statistics JSON SHA-256 and area.

The captured Yosys `stat -json` report is [sky130hd-area-stat.json](sky130hd-area-stat.json). It is a reproducibility artifact only and is not listed in `studio.project.json`.

This is pre-placement standard-cell mapped area, not core/die area or a placed/routed estimate. No SDC, clock, input/output delay, drive/load assumptions or placement were supplied. Timing, power, P&R, DRC/LVS, independent verification and producer lineage remain `NotRun` / `Unmapped`. The upstream PDK describes SKY130 as an experimental preview, so this is not a production signoff result.

## Reproduce from the checkout root

The product-host acceptance command (which runs the real isolated Yosys action twice and stores the report under this sample experiment directory) is:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtlPath = (Resolve-Path 'samples\HybridCPU\scalar_addw.sample.sv').Path
$reportPath = (Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic').Path 'sky130hd-area-stat.json')
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-sky130-area-experiment $profilePath $rtlPath scalar_addw_preview $reportPath
```

The active local pins are stored in `samples/HybridCPU/external-tools.local.json`; the complete runtime catalog is `samples/HybridCPU/yosys-wsl-runtime.lock.json`. To refresh those pins after an intentional collateral change, use the documented `--refresh-yosys-wsl-runtime-pins` harness command, then inspect the exact identity and profile diff before use.

## Current UIv2 Yosys → OpenROAD experiment · 2026-11-26

The supported sample CMD loads the local OpenROAD profile. In **Physical Design**, explicitly select top `scalar_addw_preview` and click **Run SKY130 HD OpenROAD placement experiment**. The action snapshots the current accepted RTL by SHA, regenerates a SKY130-mapped netlist from that exact byte snapshot using pinned Yosys, then runs the fixed OpenROAD floorplan/placement script. It can be cancelled from the UI; opening the sample/profile does not start WSL or EDA. The profile is a project-local experimental configuration, not a Core publication or qualified ASIC flow.

- Result is `CompletedUnqualified`, source SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`; mapped netlist SHA `2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34`.
- Yosys 0.52 executable SHA `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`; current WSL product runtime identity (including static cgroup helpers) is `26451E6460A071287B63B9B99FBC52C6321DD968D87AAA11834F45ECBCF397AB`.
- OpenROAD `26Q2-1164-g08f67ee5ec`, executable SHA `FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3`, runtime identity `3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3`.
- SKY130 Liberty SHA `EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9`; technology LEF SHA `8E99B4E8B016DB0713029EBCAE6B2CC2AEDD9C2C49682E2F23521DD0B1A2085E`; merged cell LEF SHA `44180AAA0068B1FCB0789F128B090304C01AD48F511D3F7AFA66C90B3E176EC5`.
- Observed from the current host receipt and NativeE2E: 150 mapped/placed instances, 0 placement failures; Liberty mapped-cell area 982.192 µm²; arbitrary test core 7,807.49 µm²; test placement utilization 12.5801%; metrics SHA `A192767CFCDA6758D6AB9747CC0F10883DDF513CCEDA8C9FB874F3B9D9338C3A`.
- Sample-only STA assumptions are stored in [experimental-virtual-clock.sdc](experimental-virtual-clock.sdc), SHA-256 `2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8`. It declares a 10 ns virtual clock, 1 ns max input and output delay, 0.10 ns input transition, and 0.005 pF output load. The pinned SKY130 Liberty declares `time_unit : "1ns"` and `capacitive_load_unit(1.0, "pf")`.
- Under those assumptions and placement-based estimated parasitics, OpenROAD's embedded OpenSTA reports worst path `b[1]` → `result[31]`, slack **−0.07898 ns**. Timing report SHA-256 `BBF1BCC4BF1955CEB4208D4AF9DB8A267825EA20DDEDCBA8F74146E93F1BF014`. This is a constrained STA smoke only; it is not a real design clock or timing acceptance. No target constraints, extracted/routed RC parasitics, route, power/activity, signoff or independent verification is available.
- Boundary: 4 GiB RAM, zero swap, 64 PIDs, 2 CPU cores, 180-second wall limit, bounded output/artifacts, bubblewrap user/mount/PID/network namespaces, read-only staged inputs/runtime, writable bounded tmpfs output, uid/gid 65534, no capabilities, `no_new_privs`; cgroup cleanup is required before accepting a result.

The measured cell area is the sum of SKY130 HD Liberty cell areas for the mapped netlist. Core area and utilization use an arbitrary 100 × 100 µm test die, 5 µm margin and 25% target density. The current product action runs global and detailed routing and reports sample-only virtual-clock STA using global-route estimated parasitics. Project-derived SDC, target timing acceptance, detailed extracted parasitics, independent DRC/LVS and signoff remain `NotRun`; source-to-producer lineage remains `Unmapped`. It is not ASIC signoff and does not represent C# compilation. Current deterministic host receipt: [openroad-product-host-report-13.json](results/openroad-product-host-report-13.json), SHA-256 `F69B2A1FBEAB751C550CEB188FC2313F08A19C752F1DA6A77F48954946BF1811`. Runtime identities/profile live in `samples/HybridCPU/external-tools.local.json`, `yosys-wsl-runtime.lock.json` and [OpenROAD WSL runtime lock](openroad-wsl-runtime.lock.json).

The static `cw-cgroup-dir` helper is restricted to the named cgroup path and `mkdir/rmdir`. `cw-run-nobody` accepts only pinned OpenROAD, Yosys and private sandbox ELF loader suffixes, sets `no_new_privs`, clears ambient/effective/inheritable/permitted capabilities, drops the bounding set except the UID/GID switch capabilities needed for transition, clears supplementary groups, sets real/effective/saved UID/GID to 65534, then `exec`s the pinned loader. Both are static PIE binaries built with Ubuntu 24.04 GCC 13.3.0 and included in the Yosys product runtime lock; source files are `samples/HybridCPU/wsl-cgroup-dir.c` and `wsl-run-nobody.c`.

### Virtual-clock STA smoke follow-up · 2026-11-26

Studio checkout HEAD was `d4e4684ad6bf6e153600c4cf00f9ed7a316b5388` (`master` ahead of origin by one commit); the tree was already dirty and this iteration added the timing smoke changes. Core `8022bce4a6cfe89dda807630070c73094d893958` and HardwareBridge `8749de2c1c5cefbae82c22ab7d418f57d640bd71` were clean and unchanged. No applicable `AGENTS.md` was found in the Studio checkout. Active runtime pins used Yosys 0.52 / identity `26451E6460A071287B63B9B99FBC52C6321DD968D87AAA11834F45ECBCF397AB` and OpenROAD `26Q2-1164-g08f67ee5ec` / identity `3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3`.

Exact checks from the checkout root:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtlPath = (Resolve-Path 'samples\HybridCPU\scalar_addw.sample.sv').Path
$reportPath = Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic\results').Path 'openroad-product-host-report-13.json'
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --openroad-wsl-experiment $profilePath $rtlPath scalar_addw_preview $reportPath
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build --no-restore
dotnet run --project tests\CircuitWeave.Studio.UIv2.Smoke --no-restore
$cmdPath = (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$projectPath = (Resolve-Path 'samples\HybridCPU\studio.project.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E -- --sample-cmd $cmdPath $projectPath $profilePath
```

The pinned host experiment repeated twice with matching source/netlist/metrics/SDC/timing-report identities; saved SDC SHA matched the actual staged constraint bytes. It reported 150/150 placed cells, 0 placement failures, 982.192 µm² mapped-cell area and experimental max-path slack −0.07898 ns from `b[1]` to `result[31]`. The full combined sample-CMD NativeE2E passed passive startup, Yosys HX repeat, nextpnr cancellation/repeat, Liberty area repeat and OpenROAD timing smoke repeat. OpenROAD-only UI cancellation/repeat also passed. UIv2 pure smoke passed 1,127 checks; ToolProviders passed 312 assertions (the existing host-privilege Icarus symlink negative skipped). Current host receipt is [report 13](results/openroad-product-host-report-13.json), SHA-256 `F69B2A1FBEAB751C550CEB188FC2313F08A19C752F1DA6A77F48954946BF1811`.

### 2026-11-26 boundary and UI replay update

The active Yosys runtime pins were regenerated after adding the exact `/sandbox-runtime/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2` suffix required by nextpnr's staged loader. Current runtime identity is `26451E6460A071287B63B9B99FBC52C6321DD968D87AAA11834F45ECBCF397AB`; helper SHA-256 is `9E2D4CD50A7A5C4FD104748964E52D4C0720F7C60BFB4C1541D5DAFB4A9F2179`. Reproduce the compiled static PIE with Ubuntu-24.04 GCC 13.3.0 using the source at `samples/HybridCPU/wsl-run-nobody.c` and documented flags in the runtime lock/provenance.

The combined native UI run through `Open-HybridCPU-UIv2.cmd` passed passive startup, explicit and repeated Yosys HX mapping, nextpnr cancellation without output, repeated boardless nextpnr placement, SKY130 Liberty area and repeat, and explicit/repeated Yosys→OpenROAD placement. An OpenROAD-only replay then invoked its localized Cancel control during execution, rendered `Cancelled` with every OpenROAD result identity unavailable, and completed two subsequent runs with identical result identities. No program launches on sample open.

The broad-ACL negative used Windows `System32\drivers\etc\hosts`, a location readable through the AppContainer package ACL, embedded its `/mnt/c/.../hosts` path as an HDL include, and ran through the actual product Yosys WSL/bubblewrap host. Yosys could not open it and returned no JSON/content. Positive in-stage source is covered by successful Yosys mapping; the separate legacy probe also reproduced the old AppContainer escape, so Windows AppContainer source execution remains blocked. The shipped UI action uses the WSL/bubblewrap boundary. Additional probes passed: missing pinned Yosys isolation blocks before any process launch; generated elaboration exceeded the 2 GiB RLIMIT_AS and produced no result; output overflow returned `OutputLimitExceeded` and withheld JSON. The OpenROAD host refused a missing runtime and a mismatched aggregate identity before any process launch. Raw physical-volume reads and privileged/kernel alias changes remain `NotRun`.

The available Windows/WSL alias probes also refused all four outside-include spellings (`/mnt/c/...`, `/mnt/C/...`, `//mnt/c/...`, `C:/...`) with no JSON. Runtime-root aliases using the actual C: Volume GUID path and `\\.\PhysicalDrive0` were rejected before any WSL launch. These tests only exercise fail-closed path checks; no raw-volume/device data was opened. Reproduce from PowerShell:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build --no-restore -- --yosys-wsl-path-alias-probe $profilePath scalar_addw_preview
$volumeAlias = (Get-Volume -DriveLetter C).Path + 'cw-device-alias-probe'
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build --no-restore -- --yosys-wsl-device-alias-probe $profilePath $volumeAlias '\\.\PhysicalDrive0'
```

Checks on this checkout: UIv2 pure contract smoke **1127 checks**; EXT13 **45 assertions**; ToolProviders smoke **312 assertions** (host skipped an Icarus symlink negative because symlink privilege was unavailable); profile validation matched **11** configured executables and HX8K data without launching tools. The full combined NativeE2E passed again, and OpenROAD-only UI cancellation/repeat passed. OpenROAD missing-runtime and mismatched-identity host probes returned `Blocked` before any process launch. The cgroup cleanup-failure fake-runner probe returned `Blocked` after a success-shaped guest result. The exact OpenROAD host repeat receipt is `results/openroad-product-host-report-9.json` (SHA-256 `26D179B25A7B7C6008681FE0A9AB73F86FB2D776CD644CED9E57FF545EEB3F0E`).

Reproduce the combined OpenROAD host run (choose a new report filename under `results` on each run):

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtlPath = (Resolve-Path 'samples\HybridCPU\scalar_addw.sample.sv').Path
$reportPath = Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic\results').Path ('openroad-product-host-report-' + [guid]::NewGuid().ToString('N') + '.json')
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --openroad-wsl-experiment $profilePath $rtlPath scalar_addw_preview $reportPath
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build --no-restore -- --wsl-cgroup-cleanup-failure-probe
dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E --no-restore -v:q
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --sample-cmd (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path (Resolve-Path 'samples\HybridCPU\studio.project.json').Path $profilePath --openroad-only
```

### Producer-owner contract recheck · 2026-11-26

Read-only current-state check: Core `8022bce4a6cfe89dda807630070c73094d893958` (clean), HardwareBridge `8749de2c1c5cefbae82c22ab7d418f57d640bd71` (clean). No producer files were changed. Core's CW-INT-15 returns only `NotRun / CW-INT15-ISOLATION-NOT-APPROVED` preflight input identities; it still requires CW-INT-12 accepted RTL promotion, CW-INT-14's approved audited ToolBridge driver, Yosys/netlist equivalence and vendor-qualified HX8K CT256 pinout. CW-INT-16's 12-stage chain is a caller-supplied integrity inspector returning `ReportOnly / CW-INT16-REPORT-UNATTESTED`, not an execution attestation or independent signoff. Its production sequence requires frozen native receipts for synth, floorplan/place/CTS/route/extract, setup/hold STA, DRC/LVS/area/power, exact collateral and independent signoff. The shared `ExecuteApprovedAsync` still refuses `CW-EXT01-ISOLATION`, so Studio SHA binding cannot satisfy the producer execution gate. The sample publication has no authoritative accepted RTL/netlist/target/constraints/collateral/output lineage. Closing this requires Core-owned frozen IDs/digests/endpoints and publication via its existing publisher, approved audited isolation and independent verification; Studio's local sample experiment cannot fill these roles.

### Live cgroup boundary replay · 2026-11-26

Rebuilt ToolProviders Smoke (0 warnings/errors) and ran the default suite: **312 assertions passed** (Icarus symlink negative skipped because the host lacks symlink privilege). The live WSL boundary probe now copies the captured pinned runtime into a fresh `<stage>/runtime`, verifies each copied file SHA, then invokes the real `WslCgroupProcessRunner`. It observed uid/gid 65534, no supplementary groups/capabilities, RAM 4 GiB, swap 0, PIDs 64, CPU quota 2 cores, `memory.oom.group=1`; root cgroup cleanup completed before return. All six drive/volume/raw-device/include aliases were refused before process launch. Cleanup-failure-after-success and unavailable-controller negatives both passed their fake-runner assertions and remain simulated, not live injected failures.

The probe initially failed because its test harness invoked `cw-run-nobody` from the active profile directory, which does not end with the staged `/runtime/...` loader suffix required by the product helper. The harness now faithfully stages/re-hashes the runtime as the product does. A separate stale assertion looked for `setpriv` although the current pinned path uses `cw-run-nobody`; that test now asserts the current launcher boundary. Product runner behavior was not changed by these test fixes.

Reproduce:

```powershell
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$smoke = (Resolve-Path 'tests\CircuitWeave.Studio.ToolProviders.Smoke\bin\x64\Debug\net11.0\CircuitWeave.Studio.ToolProviders.Smoke.dll').Path
dotnet $smoke --wsl-cgroup-boundary-probe $profile
dotnet $smoke --wsl-cgroup-cleanup-failure-probe
dotnet $smoke --wsl-cgroup-unavailable-probe
```

### Product-host repeat after live cgroup verification · 2026-11-26

The current active profile pins 298 Yosys runtime files (identity `26451E6460A071287B63B9B99FBC52C6321DD968D87AAA11834F45ECBCF397AB`) and the 369-file OpenROAD closure (232,526,881 bytes, identity `3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3`; lock SHA-256 `7D2FACE7158F70C352D9C69B4828A072D806EDBA6AE92E6C0938809D794D938B`). The product-host replay captured and SHA-verified both snapshots, refused missing runtime and mismatched pin without launches, then ran twice on `scalar_addw.sample.sv`, top `scalar_addw_preview`. Both results repeat the same source SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, mapped-netlist SHA `2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34`, and metrics SHA `EB2E0A30DFAAF977C6AC7832353FCDD2F6B5F79F1EDF7121D71F4C7ACE4A4979`; 150/150 cells placed, 0 placement failures, mapped-cell area 982.192 µm². The retained result is [report 10](results/openroad-product-host-report-10.json), SHA-256 `26D179B25A7B7C6008681FE0A9AB73F86FB2D776CD644CED9E57FF545EEB3F0E`. Timing/routing/power/signoff remain NotRun and producer lineage remains Unmapped.

### Live cgroup cleanup-failure injection · 2026-11-26

A new opt-in ToolProviders smoke mode now injects a failure into the real WSL cgroup cleanup sequence. It invokes only the pinned staged `dash` command in a production-shaped cgroup, then uses a second root WSL helper process to create an empty child cgroup before returning the success-shaped guest result to `WslCgroupProcessRunner`. The real cleanup reaches `cw-cgroup-dir rmdir`, receives `Device or resource busy`, and the host runner throws `cleanup could not be confirmed` instead of returning the guest result. The test then removes the injected child, invokes the pinned parent remover, verifies the group is absent, and a separate WSL check confirmed there were no leftover `cw-studio-*` groups. No EDA executable is run by this failure-injection probe. The regular explicit Yosys/OpenROAD product experiments remain separately covered.

Reproduce after building ToolProviders Smoke:

```powershell
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$smoke = (Resolve-Path 'tests\CircuitWeave.Studio.ToolProviders.Smoke\bin\x64\Debug\net11.0\CircuitWeave.Studio.ToolProviders.Smoke.dll').Path
dotnet $smoke --wsl-cgroup-live-cleanup-failure-probe $profile
```

This supersedes the earlier `live cleanup-failure injection remains NotRun` note. Direct raw-device reads, elevated alias mutation and kernel-level/high-rate reparse race stress remain `NotRun`; deterministic file/directory/stage-ancestor junction substitution races are covered by `PinnedRuntimeLeaseSmoke`.

### Reparse substitution replay · 2026-11-26

Re-ran the complete ToolProviders Smoke suite: **312 assertions passed**, including `PinnedRuntimeLeaseSmoke`. Its live Windows filesystem fixtures refused writes/renames through held runtime handles, a file rename, and directory replacement; it forcibly swapped an NTFS junction at the runtime root, at the stage ancestor, and above the stage base while the lease opened, and all three substitutions were rejected. It also created and removed a `SUBST` drive alias and confirmed the runtime lease rejected it. The separate WSL runtime snapshot junction probe passed and refused the junction before WSL launch. The suite's Icarus symbolic-link negative was skipped because symlink privilege is unavailable; that does not skip the directory-junction race cases. Thus deterministic reparse/junction TOCTOU cases are verified; randomized/kernel-level race stress and direct raw-device access remain `NotRun`.

Reproduce from the checkout root:

```powershell
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$smoke = (Resolve-Path 'tests\CircuitWeave.Studio.ToolProviders.Smoke\bin\x64\Debug\net11.0\CircuitWeave.Studio.ToolProviders.Smoke.dll').Path
dotnet $smoke
dotnet $smoke --wsl-runtime-junction-probe $profile
```

### Core producer RTL host experiment · 2026-11-26

Ran the pinned Yosys→OpenROAD product host against the separately published Core candidate, not the manually written `scalar_addw.sample.sv`: Core publication `artifacts/processor-20261114/integration-20261121/addword-studio/studio.project.json` SHA-256 `5F79AC7E09355CCC3FA921B2CC384551F9C1C22207D1F240FE7AA3B97C22278C`, artifact `rtl-000`, source `snapshots/15f49a2e8eaff6f33061294819b4f72bc8d13003950a79d13d71ed4517e7f8c4/rtl-000.sv`, SHA-256 `7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C`, explicit top `scalar_addw`. This stored publication predates the current Core checkout HEAD `8022bce4a6cfe89dda807630070c73094d893958`; its native receipt records captured Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`. Producer provenance labels it `candidateOnly` / `candidateUnqualified`, source map is partial, and transformation map is unknown. Its finite-vector receipt reports 8,292 matches but is not formal verification or a complete trust chain.

The opt-in host experiment refused missing/mismatched OpenROAD runtime pins and refused execution without explicit consent (no subprocess in each negative case). Two accepted runs produced equal netlist SHA `AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE` and metrics SHA `F53165CAF57F1415DF3B915BE9283788FD1F1DB62EEA97B64428EB988B648D5E`; Yosys runtime identity `26451E6460A071287B63B9B99FBC52C6321DD968D87AAA11834F45ECBCF397AB`; OpenROAD runtime identity `3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3`, version `26Q2-1164-g08f67ee5ec`; SKY130 HD Liberty SHA `EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9`. Result: 150/150 cells placed, zero placement failures, mapped cell area 982.192 µm² on arbitrary test geometry; sample-only 10 ns virtual-clock timing reports `op2[1]` → `result[31]`, slack −0.07898 ns. This is a measured mapped-cell area and pre-route timing smoke only; no target acceptance, routing/extracted parasitics, power or signoff. Receipt: [openroad-producer-candidate-report-02.json](results/openroad-producer-candidate-report-02.json), SHA-256 `9253EAC7D2B53131614A29C481EFEA191D4F3656622041C85363159A00189552`.

The first harness attempt completed tool runs but rejected the synthetic sample's hard-coded `b[1]`/`result[31]` expectation. The harness now validates the returned timing path against the selected RTL's interface instead. No producer publication or Core source was changed; this result remains `CompletedUnqualified` / `Unmapped` and is not added to producer publication.

Reproduce the exact-artifact run (from the Studio checkout):

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtlPath = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\snapshots\15f49a2e8eaff6f33061294819b4f72bc8d13003950a79d13d71ed4517e7f8c4\rtl-000.sv'
$reportPath = Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic\results').Path 'openroad-producer-candidate-report-02.json'
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --openroad-wsl-experiment $profilePath $rtlPath rtl-000 scalar_addw $reportPath
```

### Native UI run on Core publication · 2026-11-26

Built UIv2 from the current Studio working tree (HEAD `d4e4684ad6bf6e153600c4cf00f9ed7a316b5388`; build succeeded with 64 existing warnings and 0 errors), then launched the app with Core's stored `studio.project.json` and `samples/HybridCPU/external-tools.local.json`. Opening was passive: no WSL process was started. In Physical Design, UIv2 inspected the unique manifest member `rtl-000` at SHA `7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C`; explicitly set top `scalar_addw`; then the user-visible OpenROAD action was clicked. UI displayed `CompletedUnqualified`, artifact `rtl-000`, top `scalar_addw`, source SHA above, mapped netlist SHA `AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE`, metrics SHA `F53165CAF57F1415DF3B915BE9283788FD1F1DB62EEA97B64428EB988B648D5E`, 150/150 mapped/placed cells, zero placement failures, mapped-cell area 982.192 µm², experimental virtual-clock slack −0.07898 ns on `op2[1] → result[31]`, SDC SHA `2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8`, timing report SHA `CC5F6DA67EE3D99429D4479616D58B0A3CFAA608FBE7B986660BD326063878C3`. These values match the separate repeatable product-host receipt [openroad-producer-candidate-report-02.json](results/openroad-producer-candidate-report-02.json), SHA-256 `9253EAC7D2B53131614A29C481EFEA191D4F3656622041C85363159A00189552`.

Native UI steps used: start `CircuitWeave.Studio.UIv2.exe --project <Core studio.project.json> --external-tools-profile <sample external-tools.local.json>`; click stage `08 Physical Design`; enter `scalar_addw` in Top module; explicitly click the OpenROAD placement experiment. Opening the publication and profile itself did not start tools. This was a real UI execution; the saved host receipt remains a separate CLI run, not an artifact claimed to have been emitted by the UI. UI result remains `CompletedUnqualified` / `Unmapped`; no producer publication was modified. The automated NativeE2E harness did not complete this custom-publication route because its UIA navigation did not open the stage; manual native interaction confirmed the app route. NativeE2E custom-route automation remains NotRun pending a reliable stage-navigation driver.

### Sample CMD passive startup replay · 2026-11-26

Ran `samples/HybridCPU/Open-HybridCPU-UIv2.cmd` using the штатный project/profile launcher. UI title identified `HybridCPU Studio examples — NOT VERIFIED`; opening accepted the sample publication/profile and displayed the manifest-bound RTL candidate `scalar_addw.sample.sv`, observed SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`. Before and after CMD startup, the WSL process-ID delta was empty. In Physical Design, top `scalar_addw_preview` was selected and the explicit Yosys/OpenROAD buttons became enabled; no EDA button was clicked in this passive-startup check. UI displayed the sample's WSL Yosys identity `26451E6460A071287B63B9B99FBC52C6321DD968D87AAA11834F45ECBCF397AB` and the clarified OpenROAD experiment-runtime identity status. This confirms the standard CMD loads the configured sample, profile and experiment affordances without implicit tool execution. The direct Core-publication UI analysis is separately documented above.

### Sample CMD NativeE2E replay · 2026-11-26

After making the NativeE2E harness foreground its newly launched UIv2 window before UIA interaction, the supported sample CMD / OpenROAD-only flow passed end to end:

```powershell
$cmd = (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$project = (Resolve-Path 'samples\HybridCPU\studio.project.json').Path
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --sample-cmd $cmd $project $profile --openroad-only
```

Observed: passive publication/profile open; Physical Design and top `scalar_addw_preview` selected; OpenROAD UI cancellation rendered `Cancelled` with result identities unavailable; the explicit run then completed and a second run repeated the same source/netlist/metrics, SDC, path and slack. Output: `PASS sample CMD opened its configured publication/profile; opening is passive.`, `PASS Physical Design opened and explicit sample top was selected.`, `PASS explicit OpenROAD UI Cancel rendered Cancelled without result identities.`, and `PASS sample CMD OpenROAD-only UI timing smoke and repeat rendered identical pinned constraints, path, slack and metrics.` This is the synthetic sample path. The separate Core publication was analyzed manually in native UI; its automated UIA stage-navigation case remains NotRun after direct apphost and Core-launcher attempts failed to expose the top field. No Core artifact was added to the sample manifest.

### Full NativeE2E after window activation fix · 2026-11-26

Full supported sample-CMD UI path passed:

```powershell
$cmd = (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$project = (Resolve-Path 'samples\HybridCPU\studio.project.json').Path
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --sample-cmd $cmd $project $profile
```

Observed passes: passive startup/no implicit WSL; Physical Design/top selection; Yosys iCE40 HX run and repeat; cancellable nextpnr action followed by completed run and repeat; SKY130 HD Liberty area run and repeat; OpenROAD placement/STA run and repeat with identical netlist, SDC, path, slack and placement metrics. The E2E launcher now brings its own process window to foreground before UIA interaction. The earlier OpenROAD-only entry is a narrower replay; this full run supersedes it for the sample flow. Custom-project Core artifact NativeE2E remains NotRun; its separate native UI action is manually confirmed and documented above.

### Core candidate NativeE2E through UIv2 · 2026-11-26

The custom-project UIA route now passes. The Overview's Stage 08 row can be outside the viewport, so the harness opens the visible `Stages` menu and selects `08 · Physical Design`; it waits for the exact manifest-bound candidate before setting top and running tools.

```powershell
$app = (Resolve-Path 'src\CircuitWeave.Studio.UIv2\bin\Debug\net11.0-windows10.0.22621.0\win-x64\CircuitWeave.Studio.UIv2.exe').Path
$project = (Resolve-Path 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\studio.project.json').Path
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-restore
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --candidate-project $app $project $profile rtl-000 7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C scalar_addw
```

Observed: passive Core publication/profile open; exact `rtl-000` source SHA selected; two explicit UI actions passed with netlist SHA `AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE`, metrics SHA `F53165CAF57F1415DF3B915BE9283788FD1F1DB62EEA97B64428EB988B648D5E`, SDC SHA `2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8`, 150/150 cells placed and zero placement failures. Both results remain `CompletedUnqualified` / `Unmapped`. This updates the prior custom-project NativeE2E `NotRun`; producer lineage, accepted target constraints and independent verification remain absent. The sample RTL/profile and experiment collateral were not added to or presented as Core publication evidence.

### 64 MiB scratch limit full UI replay · 2026-11-26

The pinned OpenROAD guest now gives `/tmp` and `/output` separate 64 MiB tmpfs bounds. Rebuilt app and NativeE2E, then reran the complete supported sample CMD path:

```powershell
$cmd = (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$project = (Resolve-Path 'samples\HybridCPU\studio.project.json').Path
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet build src\CircuitWeave.Studio.UIv2\CircuitWeave.Studio.UIv2.csproj -c Debug --no-restore
dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-restore
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --sample-cmd $cmd $project $profile
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build --
```

Both builds passed with 0 warnings/errors. NativeE2E passed passive startup, explicit Yosys HX and repeat, nextpnr cancellation then utilization run and repeat, SKY130 HD Liberty mapping-area run and repeat, and OpenROAD placement/STA run and repeat. The report records 982.192 µm² of mapped SKY130 HD Liberty cell area (not die area), 150/150 cells placed, zero placement failures, 12.5801% utilization on arbitrary experimental geometry, and sample virtual-clock slack −0.07898 ns. This STA assumes the sample-only 10 ns clock, 1 ns IO delays, 0.10 ns input transition and 0.005 pF output load. These runs are `CompletedUnqualified` / `Unmapped`; no route, extracted parasitics, power, signoff or producer lineage is established. The latest deterministic product-host receipt is [report 14](results/openroad-product-host-report-14.json); it is separate from the NativeE2E UI result. ToolProviders smoke passed 312 assertions; its Icarus symlink scenario was skipped due unavailable host privilege. Direct raw-device/elevated mutation and randomized/kernel-level alias stress remain NotRun.

### Current nextpnr profile and HX8K experiment replay · 2026-11-26

Revalidated the active local profile without launching a tool, then ran the complete sample-CMD NativeE2E on the current checkout:

```powershell
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --validate-profile $profile
$cmd = (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$project = (Resolve-Path 'samples\HybridCPU\studio.project.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --sample-cmd $cmd $project $profile
```

Profile SHA-256 `BCA0990504451427EFDBE91E8C48B08BDCBA562AD5D5995303384693A2D261BA`; the no-launch check matched all 11 declared Windows x64 executable pins, the HX8K candidate chip/timing identity `AF734FC993D20C777BE4AF15858DB1176D86707CCD0896B926FE30D780BB0867`, and the 50-file Windows nextpnr support inventory `4B98291E8C80C97C42CC4936C2EA5F199BA64E73958C11012914EF5CEF2A75C7`. The active experiment then completed the explicit sample Yosys HX synthesis and nextpnr placement run twice; its separate in-flight cancellation returned `Cancelled` without output identities. Exact candidate source SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`; Yosys HX JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`; pinned Linux nextpnr executable SHA `996ED85E63096226880937E18FE967C6B6E3B6C0813A111279D4CB053A0DCAC9`; Linux runtime identity `665162EF831BEB63FEC57CC1FABF026D4F584BEF9914E9F35F6D481AB29813CB`; empty unconstrained PCF SHA `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855`; ASC SHA `60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F`; report SHA `C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291`.

The pinned command uses HX8K candidate / CT256, seed 1 and one thread. With the empty PCF and `--pcf-allow-unconstrained`, all 128 IOs are automatically placed: report usage is 34/7680 `ICESTORM_LC`, 128/256 `SB_IO`, 0 RAM and 0 PLL. This is boardless candidate utilization only; it does not show board fit, I/O timing, clock timing, physical area, power or signoff. The product flow deliberately supplies no Python hook paths; Python-hook runtime behavior remains unqualified. Results remain `CompletedUnqualified` / `Unmapped`, and the RTL remains a handwritten sample candidate rather than C# compilation output.

### Saved nextpnr product-host run · 2026-11-26

The ToolProviders harness now has an explicit sample-only product-host replay that saves the exact Yosys HX JSON, nextpnr ASC and raw utilization JSON beside a receipt; Ctrl+C is forwarded as cancellation. It accepts the local profile, RTL, and explicit top, then uses the normal isolated/cgroup-enforced Yosys and nextpnr hosts:

```powershell
dotnet build tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Debug --no-restore
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtl = (Resolve-Path 'samples\HybridCPU\scalar_addw.sample.sv').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --nextpnr-wsl-experiment $profile $rtl scalar_addw_preview
```

The latest saved replay is [receipt.json](../results/nextpnr-product-host-20261126-072058-afde87bb/receipt.json), with [netlist.json](../results/nextpnr-product-host-20261126-072058-afde87bb/netlist.json), [result.asc](../results/nextpnr-product-host-20261126-072058-afde87bb/result.asc) and [raw report.json](../results/nextpnr-product-host-20261126-072058-afde87bb/report.json). The current-pin verifier confirmed the receipt file lengths/SHA-256, current sample RTL/profile and Yosys/nextpnr/HX8K runtime identities. Exact run: profile SHA `7172BE1B992DD84566D4508969123796E47EA8313987D1E0CC082DECDB391CEF`, source `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, top `scalar_addw_preview`, netlist `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`, nextpnr Linux executable `996ED85E63096226880937E18FE967C6B6E3B6C0813A111279D4CB053A0DCAC9`, runtime `665162EF831BEB63FEC57CC1FABF026D4F584BEF9914E9F35F6D481AB29813CB`, HX8K `chipdb-8k.bin` `9D6B5B39DE8CFADE7C7826FDFADB58BC223A85B97C2AB699B5D2CF6DDA013F10`, `ICESTORM_LC=34/7680`, `SB_IO=128/256`, zero RAM/PLL. The empty PCF leaves every top-level port unconstrained. Output files are individually capped at 1 MiB. This explicit harness command itself is a user action; ordinary sample CMD startup remains passive. Result remains `CompletedUnqualified` / `Unmapped`, with board fit, timing, power and signoff `NotRun`.

#### Reproduce the missing-runtime refusal

This negative changes only a temporary copy of the profile and leaves the sample profile untouched:

```powershell
$source = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtl = (Resolve-Path 'samples\HybridCPU\scalar_addw.sample.sv').Path
$badProfile = Join-Path $env:TEMP ('cw-nextpnr-missing-' + [guid]::NewGuid().ToString('N') + '.json')
$profile = Get-Content -LiteralPath $source -Raw | ConvertFrom-Json
$profile.nextpnrWslRuntime.runtimeDirectory = Join-Path $env:TEMP ('cw-nextpnr-runtime-absent-' + [guid]::NewGuid().ToString('N'))
[System.IO.File]::WriteAllText($badProfile, (ConvertTo-Json -InputObject $profile -Depth 100), [System.Text.UTF8Encoding]::new($false))
try {
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --nextpnr-wsl-experiment $badProfile $rtl scalar_addw_preview
} finally {
    Remove-Item -LiteralPath $badProfile -ErrorAction SilentlyContinue
}
```

Expected CLI result: exit code `2`, with `BLOCKED · pinned nextpnr runtime preflight failed before invoking Yosys or nextpnr.` No result directory is created.

#### Reverify a saved run or the tamper fixture

The verifier reads the receipt and its three bounded artifacts; it does not launch EDA. It binds the receipt to the current sample profile and RTL SHA, rehashes the current pinned Yosys and nextpnr runtime files plus HX8K chip database, and checks the fixed flow, exact four-file directory shape, artifact size/SHA, utilization capacities and absence of fmax data. This is a no-launch local source/runtime/artifact consistency check. It is not a signature, execution attestation, independent verifier or producer evidence.

```powershell
$good = (Resolve-Path 'samples\HybridCPU\physical-experiment\results\nextpnr-product-host-20261126-033910-55c6e9b6').Path
$tampered = (Resolve-Path 'samples\HybridCPU\physical-experiment\results\nextpnr-product-host-tamper-fixture').Path
$profileTampered = (Resolve-Path 'samples\HybridCPU\physical-experiment\results\nextpnr-product-host-profile-tamper-fixture').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --verify-nextpnr-wsl-experiment $good
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --verify-nextpnr-wsl-experiment $tampered
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --verify-nextpnr-wsl-experiment $profileTampered
```

Expected: the saved run passes; the two named negative fixtures return exit code `2` respectively because one report byte differs from the receipt SHA and the receipt's profile digest differs from the active local profile. No tool runs in any verification command.

### OpenROAD stale runtime after UI startup · 2026-11-26

The native test copies the pinned OpenROAD runtime into a temporary directory, writes a matching temporary profile, opens the normal sample CMD, and only after the UI is ready changes one byte in the copied `libGL.so.1`. It then requests the explicit OpenROAD action. The host must report `Blocked`, expose no output artifact identity and start no WSL process. The active profile/runtime are not modified; the temporary runtime and profile are removed by the harness.

```powershell
$cmd = (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$project = (Resolve-Path 'samples\HybridCPU\studio.project.json').Path
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-restore
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- --sample-cmd $cmd $project $profile --openroad-stale-runtime
```

Observed: PASS, exit `0`; post-startup runtime mutation was refused in UI with no result identities and no new known EDA process. NativeE2E observes process-ID deltas for WSL, Yosys, yosys-abc, nextpnr-ice40, OpenROAD/OpenSTA, Icarus/vvp, Verilator, GTKWave, CIRCT, Slang Server and Verible. The active runtime `libGL.so.1` remained byte-identical to its lock SHA `67F471213576D225D38347A0B6D2A08A231980685301FF6461BD74D3994E5027`. This covers a deterministic pinned-file mutation after profile admission; raw-device access, elevated namespace mutation and randomized/kernel-level stress remain NotRun.

### Current checkout replay · 2026-11-26

After the current UIv2 and NativeE2E builds, the supported sample CMD path was replayed and exited `0`:

```powershell
$cmd = (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$project = (Resolve-Path 'samples\HybridCPU\studio.project.json').Path
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- --sample-cmd $cmd $project $profile
```

Observed PASS: sample publication/profile opened without any new known EDA process at startup; Physical Design selected `scalar_addw_preview`; two explicit Yosys HX runs matched; nextpnr cancellation returned `Cancelled` without utilization, then two explicit nextpnr runs displayed the pinned boardless HX8K candidate and `Unmapped` lineage; two SKY130 HD Liberty area runs matched; two Yosys→OpenROAD runs displayed identical mapped netlist, SDC, critical path, slack and placement metrics. These are experimental observations on the handwritten RTL candidate, not Core-compiled output or producer-qualified evidence. The UI result remains `CompletedUnqualified` / `Unmapped`; no board fit, target timing acceptance, routed extraction, power or signoff is established.

## Core candidate publication replay · 2026-11-26

Re-audited the clean Core checkout at HEAD `8022bce4a6cfe89dda807630070c73094d893958` without changes. All **482** `artifacts/**/studio.project.json` files parsed successfully; none references netlist, physical, constraints, timing, placement, routing, SDC, LEF, DEF, ASC or Yosys outputs. Current Core publications therefore still lack a manifest-bound Stage 8 output, selected target, constraints and physical lineage. Core `docs/current/STATUS.md` continues to list `STUDIO-01` as P1.

The current AddWord publication `artifacts/processor-20261114/integration-20261121/addword-studio/studio.project.json` (`hybridcpu-golden-addword-raw`) passed ConsumerE2E **18/18** through `StudioWorkspaceLoader`. Artifact `rtl-000` is 394 bytes with SHA-256 `7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C`. Its bytes are admitted only as an unqualified RTL candidate; no physical claim is admitted.

Debug UIv2 rebuilt via `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Debug --no-restore` (0 warnings/errors). NativeE2E opened that exact Core publication with the active sample profile, selected `scalar_addw`, and explicitly ran the pinned Yosys→OpenROAD experiment twice. Both runs matched netlist SHA `AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE`, metrics SHA `F53165CAF57F1415DF3B915BE9283788FD1F1DB62EEA97B64428EB988B648D5E`, and SDC SHA `2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8`. Observed measurements: 982.192 µm² mapped SKY130 HD cells; 150/150 cells placed on the arbitrary 100×100 µm test die; −0.07898 ns experimental virtual-clock slack. Receipts are `samples/HybridCPU/physical-experiment/asic/results/openroad-producer-candidate-report-01.json` and `-02.json`.

These outputs are `CompletedUnqualified` / `Unmapped`. The RTL is Core-published, but the publication has no netlist, target, constraints or ordered physical lineage contract; the experimental SDC, die and clock do not establish project timing acceptance. No routing, power or signoff is claimed. The NativeE2E harness now activates Physical through the persistent stage navigator when the overview card leaves it inactive. The separate sample-CMD native run also passed passive startup, explicit/repeated Yosys HX, nextpnr cancel and utilization, SKY130 mapping, and repeated OpenROAD analysis. No EDA process launched on opening either project.

## Offline verification of the saved Core-candidate experiment · 2026-11-26

Added `--verify-openroad-producer-candidate`. The verifier does not launch Yosys, OpenROAD or WSL. It validates the current AddWord manifest SHA and project ID, finds exactly one `rtl-000` SystemVerilog artifact, checks its content-addressed relative path and manifest SHA/length, and reads the exact artifact bytes. It validates both saved report pairs, compares the sample-alias and Core artifact runs while accounting for their distinct artifact IDs, hashes the embedded metrics/timing payloads, and re-hashes the current Yosys/OpenROAD runtime and SKY130 collateral pins. It requires the result to remain `CompletedUnqualified` / `Unmapped`. This is local reproducibility/integrity checking, not a signature, independent authority, or proof that the receipt was produced by a particular process.

```powershell
$results = (Resolve-Path 'samples\HybridCPU\physical-experiment\asic\results').Path
$publication = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\studio.project.json'
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug -- --verify-openroad-producer-candidate `
  (Join-Path $results 'openroad-producer-candidate-report-01.json') `
  (Join-Path $results 'openroad-producer-candidate-report-02.json') $publication $profile
```

Observed: positive receipts passed with no EDA launch. The preserved [tamper fixture](results/openroad-producer-candidate-tamper-fixture/) changes one hex digit of the metrics SHA; replay refused with exit `2` at `Repeated run receipt differs at field: MetricsSha256`. This verifies a bounded mutation path, not all malformed JSON, file replacement races, profile attacks or a cryptographic producer signature.

## Core candidate Yosys HX → nextpnr experiment · 2026-11-26

The same Core AddWord `rtl-000` publication was explicitly run through Yosys HX synthesis and nextpnr-ice40 `0.9-3`, using the profile's experimental iCE40 HX8K / CT256 settings. In the UI, select top `scalar_addw`, explicitly run **iCE40 HX-family synthesis**, then explicitly run **boardless nextpnr HX8K experiment**. The sample CMD still loads the handwritten sample and does not select this Core publication. The retained full UIA replay (including Yosys synthesis, nextpnr cancellation and repeated successful nextpnr UI action) is:

```powershell
$ui = (Resolve-Path 'src\CircuitWeave.Studio.UIv2\bin\Debug\net11.0-windows10.0.22621.0\win-x64\CircuitWeave.Studio.UIv2.exe').Path
$publication = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\studio.project.json'
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --candidate-project $ui $publication $profile rtl-000 7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C scalar_addw --nextpnr-only
```

The UI action repeated the same result twice: `ICESTORM_LC=34/7680`, `SB_IO=192/256`, `ICESTORM_RAM=0/32`, `ICESTORM_PLL=0/2`. The pinned Yosys HX netlist SHA is `71E6E15A54B5C6E41EB75D13B52FDCD97FB963D55259ACEA3F2BAA4848E78BFD`; nextpnr ASC SHA is `ECDE091408CF2E94E6AFA95B63FB4B0FB94A6F5EF11DE6BDC22857515A1B6B15`; report SHA is `4530CFB6D9302E61F1C646BF9CC81CB9D88362D8CB3316919B44EC941EE2DA6A`. The exact CLI replay also saved `netlist.json`, `result.asc`, `report.json` and `receipt.json` under [the run directory](../results/nextpnr-product-host-20261126-071720-06329170/receipt.json). Tool identities: Yosys executable `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`, Yosys runtime `51B5715217A60FC8CE92F28C655E1FF8D5C841B433D4830292D92C293163642C`; nextpnr executable `996ED85E63096226880937E18FE967C6B6E3B6C0813A111279D4CB053A0DCAC9`, runtime `665162EF831BEB63FEC57CC1FABF026D4F584BEF9914E9F35F6D481AB29813CB`; HX8K chip database `9D6B5B39DE8CFADE7C7826FDFADB58BC223A85B97C2AB699B5D2CF6DDA013F10`. The empty PCF leaves every top-level port unconstrained; this is why the UI reports “all top-level ports” instead of hard-coding the sample's 128-port count. There is no clock/SDC or `fmax` result. This is boardless device-resource utilization, not a board fit, area/power estimate or signoff: status remains `CompletedUnqualified` / `Unmapped`.

Replay the host experiment and save a fresh run receipt (it stages the exact source bytes supplied below and the profile-pinned runtimes):

```powershell
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtl = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\snapshots\15f49a2e8eaff6f33061294819b4f72bc8d13003950a79d13d71ed4517e7f8c4\rtl-000.sv'
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- `
  --nextpnr-wsl-experiment $profile $rtl scalar_addw rtl-000
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build --no-restore -- `
  --verify-nextpnr-wsl-experiment (Resolve-Path 'samples\HybridCPU\physical-experiment\results\nextpnr-product-host-20261126-071720-06329170').Path `
  --core-publication 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\studio.project.json'
```

## Core candidate synthetic activity power experiment · 2026-11-26

This is a separate explicit UI and CLI experiment. It accepts only Core `rtl-000` (`scalar_addw`, source SHA-256 `7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C`) and the exact Icarus VCD/receipt pair in [the activity experiment](../icarus-wsl/README.md#core-activity-trace-experiment). The experiment re-synthesizes those exact RTL bytes with pinned Yosys, maps to the pinned SKY130 HD typical Liberty, performs the existing arbitrary-die placement, reads the VCD under scope `cw_addword_activity_tb/dut`, reports direct activity annotation, then runs OpenSTA `report_power`. The UI action is only enabled when the loaded publication's artifact ID/SHA/top match those pins; it is not offered for the handwritten sample `scalar_addw_preview`. To use it interactively, open the Core publication with the sample profile:

```powershell
$publication = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\studio.project.json'
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
& '.\Run-CircuitWeave-Studio.cmd' --project $publication --external-tools-profile $profile
```

In Physical Design, set top to `scalar_addw` and explicitly choose **Run synthetic activity power experiment**. Passive load does not launch EDA. The UI displays total power, raw report, annotation coverage and source/VCD/receipt/netlist/Liberty/tool identities. **The NativeE2E custom-project pass ran this UI action twice and matched the expected 0.3375984 mW; a separate UIA run cancelled it and confirmed `Cancelled`, no activity receipt identity, and no surviving known EDA process.** Reproduce the native UI actions (this drives UI Automation and launches the app):

```powershell
$ui = (Resolve-Path 'src\CircuitWeave.Studio.UIv2\bin\Debug\net11.0-windows10.0.22621.0\win-x64\CircuitWeave.Studio.UIv2.exe').Path
$publication = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\integration-20261121\addword-studio\studio.project.json'
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --candidate-project $ui $publication $profile rtl-000 7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C scalar_addw --power-only
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --candidate-project $ui $publication $profile rtl-000 7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C scalar_addw --power-cancel
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E --no-build -- --candidate-project $ui $publication $profile rtl-000 7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C scalar_addw --power-missing-activity
```

The third replay changes only a temporary profile copy to point at a missing VCD while preserving the pinned SHA fields. It must render `Blocked`, omit activity identities and start no EDA process.

For a saved command-line receipt, the fixed command remains an explicit user invocation:

Before either run, the local VCD and receipt pins can be verified without launching EDA. This accepts the exact pair and refuses one-byte VCD/receipt changes or an altered configured receipt SHA:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- `
  --verify-openroad-power-activity samples\HybridCPU\external-tools.local.json
```

```powershell
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtl = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\addword-current-core-20261124\output\addword.sv'
$vcd = (Resolve-Path 'samples\HybridCPU\physical-experiment\icarus-wsl\results\core-rtl-activity.vcd').Path
$report = Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic\results').Path 'openroad-core-power-experiment-05.json'
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug -- `
  --openroad-wsl-core-power-experiment $profile $rtl $vcd $report
```

The WSL guest cancellation probe (explicitly stops after the pinned guest process launches, verifies cgroup cleanup, and admits no result identities) is:

```powershell
$profile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
$rtl = 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\addword-current-core-20261124\output\addword.sv'
$vcd = (Resolve-Path 'samples\HybridCPU\physical-experiment\icarus-wsl\results\core-rtl-activity.vcd').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug --no-build -- `
  --openroad-wsl-core-power-cancel-probe $profile $rtl $vcd
```

Its outcome is retained in [the cancellation probe receipt](results/openroad-core-power-cancel-probe-2026-11-26.json).

The adjacent Icarus sidecar receipt must match its source/VCD SHA, artifact/top, 263 checks and vectors. Runs [05](results/openroad-core-power-experiment-05.json) and [06](results/openroad-core-power-experiment-06.json) repeated exactly: mapped netlist SHA `AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE`; VCD SHA `2F7C090851D791677B66C948F9850F1682ACF66C2B72E0F15F64AC9D341CDD5E`; activity report SHA `A7FA4CF858AC6EAC04D82077CD1E735B7C9CC4B9B0C4BBDDB730BE63DF342BE9`; power report SHA `E34306154B48DE1772812FEC428B36AAE82B8BB3EE7D12593CE5A169CAD99EB4`. The [repeat check](results/openroad-core-power-repeat-check.json) confirms matching source, VCD, testbench, tool/runtime/Liberty, netlist, metrics, annotation and power identities. The product NativeE2E power repeat had the same mapped netlist, VCD and report values.

OpenSTA directly annotated all **192/192 top-level VCD bits** (`op1[63:0]`, `op2[63:0]`, `result[63:0]`); it lists 505 standard-cell pins as not directly VCD-annotated. `report_power` propagates probabilistic activities from annotated inputs through the combinational netlist using Liberty power models. The report gives **0.0003375984 W (0.3375984 mW)** total: 0.1487902 mW internal, 0.1888079 mW switching, 3.245356×10⁻¹⁰ W leakage. The pinned library is SKY130 HD `tt_025C_1v80` (25 °C, 1.80 V); OpenROAD uses placement-based estimated parasitics on an arbitrary 100 × 100 µm test die. Activity is a synthetic 263-vector directed/LFSR trace spaced 10 ns apart (assumed 100 MHz vector rate), not representative workload. This is only a synthetic static estimate, `CompletedUnqualified` / `Unmapped`; not project power, a board measurement, signoff, or normal application workload. The UI action is available only for the exact bound Core candidate; the HybridCPU handwritten RTL still shows power `NotRun`.

## Product Yosys wall-time boundary probe · 2026-11-26

The internal ToolProviders probe `--yosys-wsl-wall-timeout-probe <profile>` exercised the actual Yosys product host's pinned WSL/bubblewrap/cgroup supervisor with an internal-only guest busy loop and a reduced **3 s** wall budget. It returned `Blocked` with no JSON/result identity after timeout; `WslCgroupProcessRunner` completed and confirmed cgroup cleanup before returning. The test command is:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug -- --yosys-wsl-wall-timeout-probe (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
```

Observed: `PASS live product Yosys guest wall timeout · 3 s test ceiling · no JSON/result identity · cgroup cleanup confirmed`. This validates timeout propagation and cleanup in the product host; the guest workload is a test-only shell loop, not Yosys, and the production 20 s deadline was not exhausted. The separate laboratory wall-time probe remains a different bwrap path. Icarus production 120 s wall timeout is verified separately with a live nonterminating VVP workload; see the [Icarus experiment log](../icarus-wsl/README.md#live-icarus-product-host-wall-timeout--2026-11-26).

## Sample CMD native replay after Yosys timeout-host change · 2026-11-26

Rebuilt the current NativeE2E harness and reran the actual user launcher against the sample publication/profile:

```powershell
dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-restore
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E -c Debug --no-build -- --sample-cmd (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path (Resolve-Path 'samples\HybridCPU\studio.project.json').Path (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
```

Observed PASS: startup stayed passive (no known EDA process); Physical Design/top selection succeeded; explicit Yosys HX and repeat matched; nextpnr Cancel withheld utilization, then nextpnr run/repeat matched; SKY130 HD Liberty area run/repeat matched; Yosys→OpenROAD placement/virtual-clock STA run/repeat rendered matching netlist, SDC, path, slack and placement metrics. The native UI run is sample RTL only and remains `CompletedUnqualified` / `Unmapped`. Separate exact Core `rtl-000` UI runs are documented above; they are not this sample-CMD run.

Latest current-tree replay details, including Studio/Core/HardwareBridge revisions, active input hashes, tool pins, UI results and limits, are preserved in [the sample CMD NativeE2E record](../results/native-e2e-sample-cmd-20261126.md).

### Sample-only SKY130 HD detailed-routing experiment · 2026-11-26

The existing Physical Design OpenROAD button now runs the pinned fixed Yosys→OpenROAD path through global and detailed routing for the selected accepted RTL snapshot. The experiment uses the unchanged local pins in `external-tools.local.json`: Yosys/OpenROAD WSL runtime identities and SHA-locked SKY130 HD TT Liberty, technology LEF and merged cell LEF. It retains explicit user action, selected top, cancellation, 180 s wall limit, 4 GiB cgroup memory, 2 CPU cores, 64 PIDs, read-only staged runtime/inputs, 64 MiB output/tmpfs mounts and 256 KiB per-artifact output cap. Global routing refuses residual congestion (no `-allow_congestion`); detailed routing is bounded to 10 iterations. The fixed script creates tracks li1/met1-met5, selects met1-met5, assigns nominal wire RC from met2/met5, then runs global route, detailed route and `estimate_parasitics -global_routing` before the virtual-clock STA report. This is still an arbitrary 100 × 100 µm floorplan, not a project target.

Source is the manually written `samples/HybridCPU/scalar_addw.sample.sv`, top `scalar_addw_preview`, SHA-256 `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`; it is not Core-generated RTL. Pinned OpenROAD version `26Q2-1164-g08f67ee5ec`, executable SHA `FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3`, runtime identity `3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3`. Two actual product-host runs completed `CompletedUnqualified` with identical source/netlist/route wirelength/via/DRC metrics and guide-coverage SHA: global route 8321 DBU and 953 vias; detailed route 6161 DBU and 995 vias; final OpenROAD `route__drc_errors=0`. The OpenROAD `congestion.rpt` and `drc.rpt` files were empty (zero bytes); therefore the DRC number comes from pinned metrics JSON, not a parsed raw DRC report. The detailed-route guide-coverage report is 8,553 bytes and its SHA is `262E7161091E8E59657E2383FB180A744FFD3E08A9F834DC0570BC24B2496EB1`. OpenROAD emitted 11 warnings (10 `DRT-0349`, 1 `IFP-0028`); warning counts and message codes are preserved in the metrics JSON; full warning text is not saved or independently classified. Full metrics SHA differs between runs because FastRoute phase timing fields vary; route counts, wirelength, final DRC, guide-coverage bytes and hash repeat.

Global-route estimated parasitics change the sample-only STA observation to `b[1] → result[48]`, −1.457114 ns, report SHA `BCCE67B2661E0ECE3C07B025C23B39E5BCE40CC6CFE9AE483E24E5F3535D5AD2`. This is not detailed-route parasitic extraction, target timing acceptance, independent DRC, LVS, signoff, or power evidence. No PDN, CTS, antenna check/repair, target pinout or producer physical lineage is present. The result remains `CompletedUnqualified` / `Unmapped`.

Reproduce from the Studio checkout root after the tool profile has passed its pinned identity checks:

```powershell
dotnet build tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Debug --no-restore
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --openroad-wsl-route-experiment samples\HybridCPU\external-tools.local.json samples\HybridCPU\scalar_addw.sample.sv scalar_addw_preview samples\HybridCPU\physical-experiment\asic\results\openroad-routing-experiment-2026-11-26.json
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-build -- --openroad-wsl-route-experiment samples\HybridCPU\external-tools.local.json samples\HybridCPU\scalar_addw.sample.sv scalar_addw_preview samples\HybridCPU\physical-experiment\asic\results\openroad-routing-experiment-2026-11-26-repeat.json
```

Receipts: [first route](results/openroad-routing-experiment-2026-11-26.json), [repeat](results/openroad-routing-experiment-2026-11-26-repeat.json), and [repeat comparison](results/openroad-routing-repeat-check-2026-11-26.json). The command above exercises the production host directly. UI summary/pure smoke is updated; a native UI route replay on the new binary is `NotRun`: the pre-existing Debug UI process PID 24908 locked its binaries, and an isolated Release UI NativeE2E attempt stopped when UI Automation could not find the Top module control after Physical navigation. The process was left open. Re-run `Open-HybridCPU-UIv2.cmd` + NativeE2E after closing that existing window to verify the new route values in native UI and cancellation during TritonRoute.

### Native UI OpenROAD route acceptance · 2026-11-26

The newly added OpenROAD route was also exercised through the Physical Design UI via NativeE2E. The run used a temporary Release launcher with the sample's exact `studio.project.json` and `external-tools.local.json`; the standard Debug `Open-HybridCPU-UIv2.cmd` output was held by existing Studio PID 24908. NativeE2E passed passive startup, top selection, Cancel (`Cancelled`, no result identities), and two route runs. UI displayed matching source/netlist, global/detailed routing metrics and guide coverage, and global-route estimated virtual-clock STA (`b[1] → result[48]`, `−1.457114 ns`). Therefore route action UI/cancel/repeat is now confirmed on Release; standard Debug CMD replay remains `NotRun` while its current app holds the output. Exact command, launcher text, UI binary SHA and harness SHA are in [native route replay notes](../results/native-e2e-sample-cmd-20261126.md#native-ui-routed-openroad-replay--2026-11-26).

### Independent Magic routing DRC comparison · 2026-11-26

Installed Magic 8.3.706 from the retained official source archive, built a relocatable runtime, and source-pinned the Open_PDKs SKY130A Magic technology plus the matching ORFS SKY130HD GDS/LEF. Locks are `magic-independent-drc/magic-runtime.lock.json` and `magic-independent-drc/sky130a-drc-lock.json`. The checker executes under WSL bubblewrap with all namespaces unshared (including network), uid/gid 65534, read-only runtime/tech/GDS/LEF/DEF, 64 MiB tmpfs, 120 s wall/CPU, 4 GiB address-space, 128 KiB output-file, 32-process and 1024-FD limits. `verify_magic_inputs.py` rejects changed runtime, tech, GDS, LEF/Liberty, OpenROAD receipt, route DEF or sample RTL before launch.

Reproduce from Studio root (WSL Ubuntu-24.04 is required):

```powershell
wsl -d Ubuntu-24.04 -- bash -lc 'cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main && bash samples/HybridCPU/physical-experiment/asic/magic-independent-drc/run-magic-drc.sh samples/HybridCPU/physical-experiment/asic/results/openroad-routing-magic-input-2026-11-26.json samples/HybridCPU/physical-experiment/asic/results/openroad-routing-magic-input-2026-11-26.routed.def samples/HybridCPU/physical-experiment/asic/magic-independent-drc/results/recheck-2026-11-26'
```

The preflight passed. Magic `drc(routing)` reported **90 error tiles** on routed DEF and **78** on route-free/cells-only controls. The 78 route-free boxes were then correlated against placed component bounds using exact LEF macro sizes: all 78 centers are inside macro bounds, 76 in `nand2_1` and 2 in `a31oi_1`. More directly, isolated DEFs containing one `nand2_1` or one `a31oi_1`, with no pins, nets or neighboring instances, reproduce respectively 4 `li.3` tiles and 2 `li.3` plus 1 `li.1` tile. This strongly implicates cell-master geometry in the baseline; the bounding-box mapping alone does not identify the exact offending polygons. The **12 route-only** box centers also lie within macro bounds (4 `lpflow_isobufsrc_1`, 4 `nand2_1`, 2 `a31oi_1`, 2 `maj3_1`), so their ownership still needs geometry-level analysis. A single clean inverter is 0; the intentional 0.01 µm LI1 defect is 12. OpenROAD still reports `route__drc_errors=0`, and KLayout's route/control/cells-only sets do not contain route-only findings. This remains diagnostic, not signoff. Original route receipts/logs: `magic-independent-drc/results/recheck-2026-11-26/`; baseline/master correlation and isolated fixture receipts/logs: `magic-independent-drc/results/library-cell-probes-2026-11-26/`.

Magic 8.3.706 archive SHA-256: `1C811B442AA063C6544A8187DEF9903431C42C08E0B160A51DBD351F0BCC6444`; binary SHA-256: `CBDB1847BF8FB30AF496B6532F1EF0A60B6B96C3C4B740E3EF81CC196F13B7D6`; runtime identity: `179FC3370DBD242B1159453D5B343C8BAB7C92C1B9E253B70841289A56509EBD`. The independent DRC remains a manual sample experiment and is not wired into the UI action or result qualification.

### KLayout secondary checker fixtures · 2026-11-26

Installed and pinned KLayout 0.28.16 plus the Efabless SKY130A manufacturing-rule deck. Under bounded network-isolated WSL runs, the library inverter fixture produced 0 report items and a deliberate 0.01 µm LI1 spacing defect produced 7, including one `li.3`. A three-way diagnostic streamout checks the exact routed DEF, route-free control, and cells-only control through pinned Magic with the matching standard-cell GDS, then checks each top with the pinned KLayout deck. All three produce 20 findings (`nwell.1` 2, `nwell.2a` 16, `npc.2` 1, `psdm.1` 1); canonical finding signatures match, so KLayout has no route-only finding in this run and its findings are present in the cells-only control. Raw report database hashes differ because the databases contain streamout-specific metadata. This does not explain Magic's 12 route-only tiles or OpenROAD's zero route DRC metric. Exact run and receipt: `klayout-secondary-drc/run-openroad-route-drc.sh` and `results/cross-engine-route-control-2026-11-26/klayout-route-comparison-receipt.json`. This remains diagnostic, not signoff evidence.

Reproduce the paired comparison from the Studio root:

```powershell
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/klayout-secondary-drc/run-openroad-route-drc.sh samples/HybridCPU/physical-experiment/asic/results/openroad-routing-magic-input-2026-11-26.json samples/HybridCPU/physical-experiment/asic/results/openroad-routing-magic-input-2026-11-26.routed.def samples/HybridCPU/physical-experiment/asic/klayout-secondary-drc/results/cross-engine-route-control-2026-11-26
```

The script verifies the receipt/DEF/current RTL and pinned tool/deck identities before streamout. Next investigate the 78-tile Magic placement baseline and why its route-only findings are absent from KLayout's route/control/cells-only comparison.

**Native UI recheck after DEF export · 2026-11-26:** Rebuilt UIv2 Release (`dotnet build src\CircuitWeave.Studio.UIv2\CircuitWeave.Studio.UIv2.csproj -c Release -r win-x64 -p:Platform=x64 --no-restore`; 0 errors, 65 warnings). The NativeE2E `--openroad-only` replay through the sample CMD/profile passed passive startup, explicit top selection, cancellation with no result identities, and two repeated route runs with matching source/netlist/route metrics/guide coverage/global-route estimated STA. The direct ToolProviders smoke and UIv2 pure smoke both exited 0; the host-privileged symlink negative remains skipped. This UI run validates the route path after adding the retained DEF identity; Magic DRC stays a separately invoked manual command.

Magic input-integrity negative: copied the routed DEF to a temporary file, appended one byte, and invoked `verify_magic_inputs.py` against the pinned receipt. It failed closed with `OpenROAD receipt/status/DEF hash mismatch`; Magic was not launched. The temporary file was removed by the probe.

### Magic DRC metric comparison · 2026-11-26

A follow-up ran the same locked inputs and calibration fixtures with Magic drc euclidean on while keeping drc(routing). The results were routed **0**, route-free **0**, cells-only **0**, clean inverter **0**, deliberate LI1 spacing defect **12** (including li.3 and li.c2), and overlap-scope control **0**. The prior default Manhattan run was 90/78/78 for routed/route-free/cells-only. This shows that the sample findings disappear under Euclidean distance while a known spacing violation remains detectable; it strongly points to corner-distance metric mismatch as the reason for the prior discrepancy. Magic's pinned manual says Euclidean mode is useful when vendor rules specify minimum linear distance, while its default is Manhattan; the pinned SKY130A deck explicitly defines li.3 with Euclidean spacing. The deck SHA-256 is CAF4A6B08CB12F78D6BB2D120737424C786B3BAE8D6489234B9B269E91107BFC and the Magic manual SHA-256 is FA10D34B86544DACAEF3DD6B99DA0CCB7AE717CEAF04FDD0858504339C804E66. This supports using Euclidean for this li.3 comparison, but does not establish semantics for every rule or qualify the run as signoff. Receipt and per-case logs: magic-independent-drc/results/euclidean-probe-2026-11-26/; reproducer: magic-independent-drc/results/run-magic-euclidean-probe.sh. The original Manhattan run is preserved at magic-independent-drc/results/recheck-2026-11-26/manhattan-default-baseline-2026-11-26/.

### Independent DRC on the older Core RTL candidate · 2026-11-26

Using exact older Core publication `rtl-000` (`scalar_addw`, SHA `7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C`), the retained OpenROAD routed DEF was checked with pinned Magic and KLayout against route-free and cells-only controls. Magic reported 92/79/79 error tiles in default Manhattan mode and 0/0/0 with `drc euclidean on`; the clean inverter fixture stayed 0 and the injected LI1 spacing defect produced 12 in both modes. KLayout reported 19 canonical findings in all three controls, with no route-only signatures. These are different rule sets and diagnostics; they do not establish a clean design or signoff. The source publication predates current Core HEAD, whose latest publication has no RTL. Full commands, hashes and limits: [producer RTL DRC comparison](../results/core-rtl-independent-drc-comparison-20261126.md).

### Full-rule Magic scope check on producer RTL · 2026-11-26

A follow-up used Magic `drc(full)` to compare scope with KLayout's manufacturing-rule deck. Full mode reports 909/898/898 Manhattan and 877/877/877 Euclidean tiles (routed/route-free/cells-only). The 877-tile baseline is dominated by tap/well context checks; this DEF exports no tapcell references and is not a full-chip signoff layout. KLayout's 19 findings cover a narrower/different effective rule set. This supersedes the preliminary suggestion that distance metric alone explained the cross-check. See the [producer RTL comparison](../results/core-rtl-independent-drc-comparison-20261126.md#magic-rule-scope-probe-on-the-same-producer-def--2026-11-26).

**Tapcell-aware follow-up · 2026-11-26:** The sample OpenROAD route now inserts 102 SKY130HD tapcells at 14 µm spacing before placement. On the same exact producer RTL, Magic full DRC fell to 170/160/160 Manhattan and 122/122/122 Euclidean tiles (routed/route-free/cells-only); KLayout produced 61 identical canonical findings in each control, with zero route-only delta. This reduces but does not clear the tap/well baseline; no PDN/connectivity is generated, and neither checker is a signoff pass. The UI exposes explicit route and activity-based power experiments, with the full generated OpenROAD script SHA. Results and reproduction commands: [tapcell experiment](../../physical-experiment/results/core-rtl-tapcell-openroad-native-e2e-20261126.md). The current Core HEAD publication still has no RTL; this remains an older exact producer artifact and `CompletedUnqualified`/`Unmapped`.

**Tapcell-aware current-tree CMD recheck · 2026-11-26:** The documented `Open-HybridCPU-UIv2.cmd` NativeE2E flow was rebuilt and passed on the current x64 Debug apphost. Startup stayed passive; explicit Yosys HX ran twice, nextpnr cancellation withheld utilization and a repeat succeeded, SKY130 HD mapping repeated, and OpenROAD route/STA completed twice with stable values. The sample route now reports 102 tapcells (14 µm), global 8411 DBU/954 vias, detailed 6204 DBU/983 vias and virtual-clock slack −1.454103 ns. This is still synthetic sample RTL with arbitrary die and virtual constraints, `CompletedUnqualified`/`Unmapped`; exact command and hashes: [current-tree replay record](physical-experiment/results/native-e2e-sample-cmd-20261126.md#current-tree-tapcell-aware-cmd-replay--2026-11-26).

### Experimental SKY130HD standard-cell PDN · 2026-11-26

The route now creates experimental VDD/VSS special nets and a 327-segment met1/met4/met5 stripe grid following the standard-cell-only subset of pinned ORFS `sky130hd/global_connect.tcl` and `pdn.tcl` at commit `7aee0ab06c2d77b794ed8ae8f21883af676ce8d0`. Git blob IDs and content SHA-256 are saved in `openroad-pdn-experiment/pdn-source.lock.json`; the exact generated Tcl identity is carried in each OpenROAD receipt. This is a small internal grid only: the recipe has no macro grids, IO/pad ring, package or board connection, and makes no IR/EM/signoff claim.

For the exact old producer `rtl-000` candidate, Magic full DRC is 164/160/160 Manhattan and 122/122/122 Euclidean tiles; against the tapcell-only receipt the Manhattan route-only delta falls from +10 to +4, while cells-only findings remain. KLayout reports 61/61/61 matching canonical findings and route-only zero. For the hand-written sample RTL, Magic reports 153/143/143 and 96/96/96; tapcell-only was 152/143/143 and 96/96/96. KLayout is 46/46/46 with zero route-only. The mixed outcome does not fix the well/tap baseline and is not a general DRC pass.

The full sample-CMD UI replay, exact producer route/repeats, independent Magic/KLayout comparisons and power repeat are recorded in the [PDN NativeE2E report](../results/core-rtl-pdn-openroad-native-e2e-20261126.md). Results remain `CompletedUnqualified` / `Unmapped`.

### Current sample OpenROAD route identity · 2026-11-26

The current `sample-rtl` route is saved as `results/sample-rtl-openroad-ui-replay-complete-2026-11-26.json` plus its `.routed.def`. The receipt SHA is `11E0AB8DFAB83F4CA3047D68AAEA7888E0903699A323D39A436B2A04532ED42F`; generated Tcl SHA is `B7914AFB090C62D76335D7E7214F4D0CD2BA2567E88780FC4EDA2A9B92D88CE7`; routed DEF SHA is `DD5194EA37474CFCEE3363F35C0D296418B1BB9BD3252C734C509028ED5954B4`. These pins supersede the older sample Tcl digest for current-tree runs only. The receipt binds the active profile, source, runtimes, Yosys netlist, Liberty/LEF, SDC, timing report and route metrics, with `CompletedUnqualified`/`Unmapped` status. Full reproduction details are in [the NativeE2E report](../results/native-e2e-sample-cmd-20261126.md).

**Independent DRC on the current sample receipt · 2026-11-26:** Magic full rules report Manhattan 153/143/143 and Euclidean 96/96/96 routed/route-free/cells-only; KLayout reports 46 matching canonical findings in each control and route-only zero. Exact current sample receipt/DEF/source hashes are bound in both checker receipts. Findings remain diagnostic, not signoff; the Magic/KLayout and distance-metric discrepancy remains unresolved. Commands, checker identities and receipts: `physical-experiment/results/native-e2e-sample-cmd-20261126.md`.

### Independent DRC repeat on the persisted sample UI receipt · 2026-11-26

Repeated the pinned Magic and KLayout diagnostics against the same receipt, routed DEF and hand-written RTL. Magic reproduced Manhattan routed/route-free/cells-only `153/143/143` and Euclidean `96/96/96`. KLayout reproduced `46/46/46` canonical findings, matching control sets and zero route-only findings; repeat canonical hashes match the initial KLayout comparison. The metrics remain unqualified: Magic distance metrics disagree, KLayout finds the same baseline in all controls, and these checks do not establish signoff. Exact receipts, hashes and commands: [repeat report](../results/sample-ui-independent-drc-repeat-20261126.md).

### Magic Manhattan route delta attribution · 2026-11-26

The repeat receipt's rule counts isolate the 10-tile Manhattan route delta entirely to `li.3`: 49 routed versus 39 route-free; every other reported Manhattan rule count matches. Under Magic Euclidean mode, routed/route-free/cells-only are all 96 and `li.3` is absent. The pinned KLayout SKY130A deck defines `li.3` with `.space(0.17, euclidian)`, consistent with a metric mismatch explaining that route-only Manhattan delta. This does not resolve Magic's 96-tile Euclidean baseline versus KLayout's 46 findings, or the cells-only violations; no clean DRC/signoff claim follows. Detail: [repeat report](../results/sample-ui-independent-drc-repeat-20261126.md).

### Netgen verifier calibration · 2026-11-26

WSL Ubuntu 24.04 now has pinned `netgen-lvs` 1.5.133-1.2 from Ubuntu noble/universe. Its bounded bubblewrap calibration passed an equivalent SPICE pair and detected a resistor-value mismatch. This is tool calibration only; no sample LVS result is claimed. The exact package, executable/runtime hashes, fixture inputs and command are in [the Netgen probe](netgen-lvs-probe/README.md).

The independent LEF-derived bulk/supply endpoint comparison currently fails and is explicitly unqualified. See the [bulk/PDN endpoint follow-up](../results/netgen-lvs-source-correlation-20261126.md#independent-bulk--pdn-endpoint-follow-up--2026-11-26) before interpreting the signal-only Netgen match.

### NWELL/tap connectivity correction · 2026-11-26

The initial independent-supply LVS exposed a real geometry issue in this sample experiment: 98/150 standard-cell VPB LEF-center points were outside every GDS NWELL region containing a tap VPWR point. The same `52/150` result reproduced across routed, route-free and cells-only GDS controls (KLayout 0.28.16, GDS layer/datatype 64/20); Magic extracted local VPB islands consistently. The cells were placed sparsely and no row-gap filler cells were present.

OpenROAD `filler_placement` with the pinned SKY130HD `fill_1`, `fill_2`, `fill_4`, `fill_8` masters inserts 915 fillers (105/126/119/565). On the same exact routed DEF, the post-fill Magic streamout has 150/150 standard VPB centers and 915/915 filler VPB centers in NWELL regions connected to tap VPWR centers; no tested pin center lies outside NWELL. Independent Netgen with reference supplies derived from LEF reports `UniqueMatch`, while the deliberate `_252_` signal mutation still reports `Mismatch`. This is a diagnostic geometry and structural comparison, not DRC/LVS signoff or package/board/IR/EM qualification.

The product OpenROAD recipe now runs filler placement after detailed placement and before routing. UIv2 displays the inserted filler count and masters. The serialized routed DEF cap is 512 KiB because this reproducible filler DEF is 287,760 bytes; all other small report caps remain 256 KiB. NativeE2E on the standard sample CMD passed the entire scenario: passive profile/publication load, explicit Yosys cancel/HX runs, nextpnr cancel/boardless utilization, repeated SKY130 HD mapping, OpenROAD cancel, and two repeat-stable route runs. Current UI run script SHA `86F09A8B80575AA103D32C9EC4E73387AB34801A2098D72FFB586D1EF7636F4A`; routed DEF SHA `47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE`. This is `sample-rtl` / `CompletedUnqualified` / `Unmapped`, not producer RTL or signoff.

Reproduce the independent filler trial from checkout root in WSL Ubuntu 24.04:

```powershell
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-sample-nwell-filler-probe.sh samples/HybridCPU/physical-experiment/asic/results/sample-rtl-openroad-ui-replay-complete-2026-11-26.json samples/HybridCPU/physical-experiment/asic/results/sample-rtl-openroad-ui-replay-complete-2026-11-26.routed.def samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-openroad-nwell-filler-repro-2026-11-26
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-magic-layout-extract.sh samples/HybridCPU/physical-experiment/asic/results/sample-rtl-openroad-ui-replay-complete-2026-11-26.json samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-openroad-nwell-filler-repro-2026-11-26/output/filler-placed.def samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-layout-openroad-filler-repro-2026-11-26 C72D1FC58C06E1211937788BA8CF45266CA7783BA1544BE380136E0D71123E4D 23
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-sample-connectivity-check.sh samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-layout-openroad-filler-repro-2026-11-26/layout-extracted.spice samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-netgen-openroad-filler-repro-2026-11-26 samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/cell-views-source-ac7fb61/cells lef-global match 2434E7B1AF1B780ABE16681F0B095FAB7CEA35DB82B752CE5B4F09466AF0D88C
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-magic-streamout-def.sh samples/HybridCPU/physical-experiment/asic/results/sample-rtl-openroad-ui-replay-complete-2026-11-26.json samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-openroad-nwell-filler-repro-2026-11-26/output/filler-placed.def samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-magic-nwell-filled-2026-11-26
wsl -d Ubuntu-24.04 -- klayout -b -r samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/audit-nwell-tap-connectivity.py -rd input=samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-magic-nwell-filled-2026-11-26/design.gds -rd lef=samples/HybridCPU/physical-experiment/asic/sky130hd/lef/sky130_fd_sc_hd_merged.lef -rd output=samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/nwell-tap-filled-geometric-audit-2026-11-26.json
```

The filler-probe receipt SHA is `F4921E8B9135C56FA402D7142428FF5DFBDE8CBB2FA81101DD40E673EE962363`; streamed GDS SHA `128E7689D2A0D1A44B3295058B365D2793072CEAC05F16B5EA24E48C00D12EFE`; KLayout 0.28.16 streamout receipt SHA `A4C6290002366C5F817CD0224602E91F774CCEA8174C665B0E70FB9A4B006611`, filled audit SHA `037E490EBAD97C1E70E7234F9F257943971A0363584E041D806187A55DA2B4E6`; Netgen receipt SHA `376185E5B41E22AF8CCA168F0B29E52B50D6893AD2DCA7F9DFA1A89138E0E03C`. The matching receipt explicitly uses source-correlated SkyWater cell models and a LEF-derived power policy; see [the Netgen follow-up](../results/netgen-lvs-source-correlation-20261126.md#nwell-gap-filler-correction--2026-11-26).

### Exact UI-emitted route capture and independent checks · 2026-11-27

The Physical Design result now has an explicit **Copy exact routed DEF** action. It checks that the UTF-8 bytes represented by the copied text match the routed-DEF SHA shown in the UI. NativeE2E uses this user-visible action and saves the copied text plus a small receipt; it never reads the host runner's temporary files. This lets the independent checks below consume the artifact actually returned by the UI route.

Captured sample route:

- DEF: `results/sample-ui-native-e2e-captured-2026-11-27.routed.def`, 272,259 bytes, SHA-256 `47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE`.
- Capture receipt: `results/sample-ui-native-e2e-captured-2026-11-27.routed.def.receipt.json`, SHA-256 `FFED1FF12287DA3C94033647212E6393B197C482F730298093557094467FBEA9`. It binds `sample-rtl`, `scalar_addw_preview`, source SHA, the UI-reported OpenROAD script SHA `86F09A8B80575AA103D32C9EC4E73387AB34801A2098D72FFB586D1EF7636F4A`, and the exact DEF SHA. `producerPublication` is null.
- The raw route is experimental sample output, `CompletedUnqualified` / `Unmapped`, not a C# compilation result or producer publication.

Magic 8.3.706 `drc(full)` on the exact UI DEF reported 111 Manhattan tiles, versus 99 on both route-free and cells-only controls. The 12 route-added tiles are all `li.3` (90 routed versus 78 route-free); `li.1` (1) and `poly.2` (20) are unchanged. Euclidean mode reported 0/0/0 for routed/route-free/cells-only. The checker calibration's nominal clean inverter still produces 3 full-rule tiles; the injected LI1 defect produces 6. This fixture limitation prevents interpreting either count as a signoff pass. Magic receipt SHA-256 `71A5C3D58CAFCF83F502FDB995594213763BBBD2408EB4539C5B2D3AA0E5561F`.

KLayout 0.28.16 with the pinned Efabless SKY130A deck reported 2/2/2 findings for routed/route-free/cells-only; canonical signatures match and route-only is zero. Receipt SHA-256 `448E5401C316F0C4D21FE879391B3E67634EDBE190FF9852BCE3C63F8BD23086`. This differs from Magic's per-rule count and remains a diagnostic comparison.

Magic extraction from that exact UI DEF created 23 `.ext` files and `layout-extracted.spice` SHA-256 `2434E7B1AF1B780ABE16681F0B095FAB7CEA35DB82B752CE5B4F09466AF0D88C`. Source-correlated Netgen 1.5.133 using SkyWater cell views at commit `ac7fb61f06e6470b94e8afdf7c25268f62fbd7b1` returned `UniqueMatch`; the deliberate mapped-input mutation returned `Mismatch`. The receipt independently binds all 600 supply/body endpoints to the LEF-derived policy (zero mismatches). Netgen receipt SHA-256 `AA44D2A16C11C3DC7F022A791A22DBAC3F6FB6AEC63835DC168DCA70494B7C2A`. This is an unqualified transistor-level structural comparison; it excludes PDN integrity and signoff.

Reproduce from the Studio root. The environment variable only tells the test harness where to save what it copies from the UI clipboard:

```powershell
$env:CW_CAPTURE_OPENROAD_DEF=(Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic\results').Path 'sample-ui-native-e2e-captured-2026-11-27.routed.def')
$cmdPath=(Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$projectPath=(Resolve-Path 'samples\HybridCPU\studio.project.json').Path
$profilePath=(Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- --sample-cmd $cmdPath $projectPath $profilePath
Remove-Item Env:CW_CAPTURE_OPENROAD_DEF -ErrorAction SilentlyContinue
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/magic-independent-drc/run-openroad-full-metric-drc.sh samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-2026-11-27.routed.def.receipt.json samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-2026-11-27.routed.def samples/HybridCPU/scalar_addw.sample.sv samples/HybridCPU/physical-experiment/asic/magic-independent-drc/results/native-e2e-captured-ui-route-2026-11-27
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/klayout-secondary-drc/run-openroad-route-drc.sh samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-2026-11-27.routed.def.receipt.json samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-2026-11-27.routed.def samples/HybridCPU/physical-experiment/asic/klayout-secondary-drc/results/native-e2e-captured-ui-route-2026-11-27 samples/HybridCPU/scalar_addw.sample.sv
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-magic-layout-extract.sh samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-2026-11-27.routed.def.receipt.json samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-2026-11-27.routed.def samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-exact-ui-layout-extract-2026-11-27 47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE 23
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-sample-connectivity-check.sh samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-exact-ui-layout-extract-2026-11-27/layout-extracted.spice samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-exact-ui-netgen-lvs-2026-11-27 samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/cell-views-source-ac7fb61/cells lef-global match 2434E7B1AF1B780ABE16681F0B095FAB7CEA35DB82B752CE5B4F09466AF0D88C
```

**Correction to 2026-11-26 records:** the persisted `sample-rtl-openroad-ui-replay-complete-2026-11-26` receipt (`DD5194…`) came from the direct ToolProviders OpenROAD experiment, not from the newer NativeE2E UI route (`47D8…`). A 2026-11-27 recheck initially used that older receipt; its result directories have been renamed `sample-openroad-toolprovider-recheck-2026-11-27`. Those comparisons must not be cited as checks of the current UI-emitted route. The commands and results in this section are bound to the UI-captured `47D8…` DEF.

### Identity-bound UI route replay · 2026-11-27

A follow-up capture repeats the explicit UI copy action and stores the hashes shown in the UI summary for the mapped netlist, Yosys/OpenROAD executables and runtime identities, Liberty, both LEFs, metrics, script, source and routed DEF. This is the preferred input set for replays; it supersedes the earlier minimal capture receipt in the preceding subsection. DEF bytes remained identical at SHA-256 `47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE` (272,259 bytes). Identity-bound capture receipt SHA-256 `DDE4C8F3805EB849ABE078230112CF2760E07C0D41D178853445454EDE76A0D6`.

The final independent receipts bind that identity-complete sidecar and exact DEF: Magic `955BF9F29116B78FF8DC60B6DC322914B4F48C49B6F75B5AD3877E42590AD30D`, KLayout `9B9717F67A2F9451FC73384EE03EDEDB140E9BCE8EFFDC36840868EDC28EC519`, and Netgen `7280C4D5292A80232275E0D6F691B2DBF8C9A2B06BB2AF0C4058E96D1B4788E7`. Results reproduced: Magic 111/99/99 Manhattan, 0/0/0 Euclidean; KLayout 2/2/2 and zero route-only; Netgen `UniqueMatch` with deliberate mutation `Mismatch`. Current output paths include `identity` in their names. The default `sample-ui-native-e2e-captured-2026-11-27` files remain as the initial exact capture and matching independent run. Both captures have the same routed DEF SHA.

Reproduce the final identity-bound run from the Studio root (the full sample mode additionally exercises Yosys/nextpnr before OpenROAD; `--openroad-only` is the shorter identity-capture replay):

```powershell
$env:CW_CAPTURE_OPENROAD_DEF=(Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic\results').Path 'sample-ui-native-e2e-captured-identity-2026-11-27.routed.def')
$cmdPath=(Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path
$projectPath=(Resolve-Path 'samples\HybridCPU\studio.project.json').Path
$profilePath=(Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- --sample-cmd $cmdPath $projectPath $profilePath --openroad-only
Remove-Item Env:CW_CAPTURE_OPENROAD_DEF -ErrorAction SilentlyContinue
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/magic-independent-drc/run-openroad-full-metric-drc.sh samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-identity-2026-11-27.routed.def.receipt.json samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-identity-2026-11-27.routed.def samples/HybridCPU/scalar_addw.sample.sv samples/HybridCPU/physical-experiment/asic/magic-independent-drc/results/native-e2e-captured-ui-route-identity-2026-11-27
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/klayout-secondary-drc/run-openroad-route-drc.sh samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-identity-2026-11-27.routed.def.receipt.json samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-identity-2026-11-27.routed.def samples/HybridCPU/physical-experiment/asic/klayout-secondary-drc/results/native-e2e-captured-ui-route-identity-2026-11-27 samples/HybridCPU/scalar_addw.sample.sv
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-magic-layout-extract.sh samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-identity-2026-11-27.routed.def.receipt.json samples/HybridCPU/physical-experiment/asic/results/sample-ui-native-e2e-captured-identity-2026-11-27.routed.def samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-exact-ui-layout-extract-identity-2026-11-27 47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE 23
wsl -d Ubuntu-24.04 -- bash samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/run-sample-connectivity-check.sh samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-exact-ui-layout-extract-identity-2026-11-27/layout-extracted.spice samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/results/sample-exact-ui-netgen-lvs-identity-2026-11-27 samples/HybridCPU/physical-experiment/asic/netgen-lvs-probe/cell-views-source-ac7fb61/cells lef-global match 2434E7B1AF1B780ABE16681F0B095FAB7CEA35DB82B752CE5B4F09466AF0D88C
```

### UI ZIP → independent verifier replay · 2026-11-27

A bundle consumer/replay path now validates the actual Physical Design Save ZIP before running the already pinned independent checkers. Verified bundle SHA `4DE18E54DBDB7FD905E6963CC30D99A755B92AE6D9084DE9B6C2B5797578A054`; product receipt SHA `F874AB06C48FCE3080FFCC1B08FDF00D37C3EB1E846AAFC08B3E8CF973C59CFA`; exact routed DEF SHA `47D8CADDCAAA98D10514F68BB2898E4A1662F809E84D148646652FFB67201ACE`; source SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`. Bundle artifact ID is `scalar_addw.sample.sv`, top `scalar_addw_preview`; it remains a manual sample RTL candidate.

The verifier rejects duplicate/unsafe ZIP paths, over-limit members/payload, CRC errors, changed report or DEF bytes, source mismatch, unexpected status/lineage and existing output. It created only an extracted exact DEF and compatibility receipt for the independent runners. Unit tests passed **5/5**: valid bundle, changed DEF, changed source, zip-slip, and overwrite preservation. The orchestrator ran the pinned sandboxed tools on those verified bytes. Magic `drc(full)` reported Manhattan 111/99/99 (routed/route-free/cells-only, 12 route-added `li.3`) and Euclidean 0/0/0; calibration fixtures were 3 clean-inverter baseline findings and 6 injected spacing-defect findings. KLayout reported 2/2/2 canonical matching findings with zero route-only. A later tile-localization run mapped all 12 Magic route-only tiles to KLayout square-metric edge endpoints; matched geometry has Euclidean spacing above 0.17 µm, explaining why Euclidean and Manhattan results differ. Magic extraction emitted 23 `.ext` files (SPICE SHA `2434E7B1AF1B780ABE16681F0B095FAB7CEA35DB82B752CE5B4F09466AF0D88C`). Netgen reported positive `UniqueMatch`, deliberate mutation `Mismatch`, and 600/600 matching supply/body endpoints. These are diagnostics, not signoff.

Exact summary receipt: `results/ui-route-bundle-independent-replay-2026-11-27-final/bundle-independent-replay-receipt.json`. Individual tool receipts remain next to each checker output; KLayout's output is under `klayout-secondary-drc/results/ui-route-bundle-independent-replay-2026-11-27-final/`. Replay instructions and exact hashes are in [`bundle-replay/README.md`](bundle-replay/README.md). The tested user export is retained outside the accepted publication at `C:\Users\Yuriy\Desktop\openroad-route-experiment-20261126-222854-253.zip`.

### DRC metric sensitivity follow-up · 2026-11-27

A receipt-bound KLayout diagnostic deck changed only core LI spacing from 0.14 µm to 0.17 µm and added whole-LI Euclidean and square-metric probes on the same routed/control GDS. Euclidean produced no LI findings; the square probe produced 36/6/6 routed/route-free/cells-only findings (31 route-only, one route-free-only). Magic `drc find` localized all 12 route-only LI tiles; 12/12 endpoints coincide with route-only square-metric edge-pair endpoints on the same DEF. Their axis gaps are below 0.17 µm while Euclidean distances are 0.17557–0.21639 µm, explaining the metric-dependent results. Magic tile and KLayout edge-pair counts differ by representation. This is metric-specific diagnostic evidence, not a DRC verdict. The locked deck is untouched. See [receipts and reproduction](bundle-replay/README.md#drc-rule-and-metric-sensitivity--2026-11-27).

## Independent OpenSTA timing replay · 2026-11-27

Standalone OpenSTA 3.1.0 from the local pinned OpenROAD WSL package was run twice in bubblewrap against the exact Yosys mapped `sample-rtl` netlist, TT Liberty and virtual-clock SDC. Worst path `b[1] → result[31]`, slack `−0.078980 ns`; no placement parasitics/SPEF. The isolated Tcl run refused the broad-ACL Windows `hosts` file. This is diagnostic only and does not qualify target timing or producer lineage. See [lock, commands and results](opensta-independent/README.md).
