# SKY130 HD Yosys area experiment

This is sample-only technology collateral and an experiment record. It is not a Core publication, producer semantic claim, verified physical result, or signoff artifact. The RTL is the handwritten synthetic candidate `scalar_addw.sample.sv` (SHA-256 `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`), with explicitly selected top `scalar_addw_preview`.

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

OpenROAD is now available as a **separate, explicit sample experiment** on this workstation. The regular UIv2 workflow still exposes the Yosys area action; `external-tools.local.json` does not yet configure or launch OpenROAD. This distinction prevents a local WSL installation from being mistaken for a product integration.

- Runtime and package provenance: [OpenROAD runtime lock](openroad-runtime.lock.json) and [observed Ubuntu package inventory](openroad-ubuntu-24.04-packages.json).
- OpenROAD `26Q2-1164-g08f67ee5ec` is pinned by package SHA-256 `F3F1EEAA18F327503F72CC45DCEF5B1514EC2E89726EC53B4553BF4F951168A3` and executable SHA-256 `FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3`.
- The script verifies the Ubuntu 24.04 version, tool versions and hashes, all 297 files in the Yosys runtime lock, and staged RTL/Liberty/LEF hashes. It snapshots those inputs into a read-only temporary WSL directory, then runs Yosys and OpenROAD with `timeout` and `prlimit` caps. Each result directory is new; the script refuses to overwrite an existing one.
- Exact sample command (run from PowerShell, replacing the output directory with a new path):

  ```powershell
  wsl.exe -d Ubuntu-24.04 --exec /bin/bash -lc 'CW_RESULT_DIR=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/HybridCPU/physical-experiment/asic/results/run-11 bash /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/HybridCPU/physical-experiment/asic/run-sky130hd-place-probe.sh'
  ```

Two runs completed with identical mapped netlist, OpenROAD metrics, DEF and ODB hashes. OpenROAD floorplanned a **test-only 100 × 100 µm die** and 5 µm nominal core margin, automatically placed pins, globally placed and legally placed all 150 mapped instances with zero placement failures. The snapped core area was 7,807.488 µm²; the report design area was 982.192 µm² and legalized utilization was 12.5801%. The only OpenROAD warning was core-edge snapping to site/row boundaries.

This is a pre-route floorplan and placement probe, not P&R completion or physical signoff. No SDC, clock, timing acceptance, routing, power grid, power, GDS, DRC, LVS, package model, board-derived dimensions, or independent verification was used. Results and exact repeat hashes: [probe report](openroad-place-probe-report.json), [run 9](results/run-9/sha256sums.txt), [run 10](results/run-10/sha256sums.txt). The result remains `CompletedUnqualified` and lineage remains `Unmapped`.

## Product action and result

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
