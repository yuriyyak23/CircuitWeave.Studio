# 8080-style six-output ALU experiment

This standalone sample exposes the current synthetic U4 ALU artifact through the ordinary `cwstudio.project/v1` reader. It is an 8-bit ALU experiment with `result`, carry (`cy`), auxiliary carry (`ac`), zero (`z`), sign (`s`) and parity (`p`) outputs, plus a selectable carry-in.

## Artifact currency recheck · 2026-12-15

All 12 synthetic experiment artifacts and the 13 ordinary project artifact pins match their measured lengths and SHA-256 values. The payload remains run `u4-alu-cbba266305ef4a7d947582ad263517b7`; the latest Core R107 helper-fault diagnostic and HardwareBridge R43 capture-contract recheck produced no replacement ALU request, HWIR or RTL bytes. Status remains `SyntheticOnly/CandidateOnly/NotAdmitted`, `actualOpsAdc=NotEstablished`, and Source→RTL `Unmapped`. See the [currency recheck record](artifact-currency-recheck-2026-12-15.json); it is audit metadata and is not included in the loader project.

## Import in Studio UIv2

Open `studio.project.json` with the ordinary UIv2 project import. The default graph is the pinned canonical HWIR; the project also includes the pinned SystemVerilog candidate. Both are byte-pinned in the project manifest. `experiment-manifest.json` pins the wider experiment bundle.

## Historical ordinary UIv2 import r3 · 2026-12-14

The current non-WinUI UIv2 smoke opened this exact sample through the ordinary project loader and passed 11 checks on SDK `11.0.101` (Studio HEAD `1584231efccf106f040af6bbf18d06e8033fe166`, Core HEAD `bc68c1a08ff6625ae040b4143662b3cd48b6c7d9`). It checked containment and byte length/SHA for all 12 experiment artifacts, refused a one-byte artifact mutation and status promotion, verified the graph at `StructuralOnly` trust, refused a bad project digest, and retained the last accepted in-memory state.

The Core [r3 receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-u4-alu8080-sample-uiv2-r3/receipt.json) is 880 B / SHA-256 `2512ee124052f8a8149a5771e927863adb7ed6c961602c76fdda1bc34c0d2af6`; its [run log](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-u4-alu8080-sample-uiv2-r3/run.log) is 134 B / `f8cd325f51b42864218c21d9ddf1869e7d0aeaddf295192efd972ef080f38263`. The ancestor-directory symlink escape probe is implemented but explicitly `Skipped` because this host denied link creation. The clean-checkout Windows workflow run is pending. This is a local synthetic consumer check; it does not establish Actual8080 semantics, publication, qualification, or Source→RTL lineage.

## Current ordinary UIv2 import with Actual ADC status-negative case r4 · 2026-12-14

The focused ordinary UIv2 smoke exited `0` with 12 checks on SDK `11.0.101`. In addition to the prior import and refusal checks, it rejected promotion of `actualOpsAdc` from `NotEstablished` to `Equivalent`; artifact-byte and scope-promotion mutations were also refused. The result remains `SyntheticOnly/CandidateOnly/StructuralOnly`, with Actual8080 import `NotRun`, Source→RTL `Unmapped`, and qualification `NotAdmitted`.

The Core [r4 receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261214-uiv2-actualopsadc-negative-r4/receipt.json) is 1,651 B / SHA-256 `97b988912f79ff81926f607ea75905fcd8fd48efe3b12e5efca1b5e664deebec`; its [run log](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261214-uiv2-actualopsadc-negative-r4/run.log) is 134 B / `591e8484f5cc5652512586af0f53c1774c829c9bbb37f2813263a95dbb0e9b8a`. The ancestor-directory symlink probe remains skipped because the host denied link creation. This negative status check does not establish actual `Ops.ADC` equivalence or source-to-RTL lineage.

## Ordinary UIv2 experiment inspection · 2026-12-14

The ordinary `cwstudio.project/v1` sample now declares the experiment manifest and all 12 referenced artifacts with exact lengths and SHA-256 pins. The manifest uses the existing `candidateRunProvenance` artifact kind plus the `application/vnd.circuitweave.synthetic-alu-experiment+json` media type, so the v1 project enum stays unchanged. The existing read-only loader validates the manifest against its already captured project artifact bytes; it does not follow paths found only inside the experiment manifest. UIv2 Overview shows scope, qualification/admission, requested/effective mode, `actualOpsAdc`, Source→RTL status, top, request SHA, manifest SHA, and the 12 verified artifact paths, including vectors, simulator and ToolBridge receipt. It stays `SyntheticOnly/CandidateOnly/NotAdmitted`, with graph trust `StructuralOnly`.

The focused ordinary-import smoke passed 20 checks on SDK `11.0.101`, exit `0`. It verified the exposed fields, rejects missing/duplicate bundle artifacts and digest/status mutations (including a duplicate pin after recomputing the outer project pin), and confirms failed replacement retains the last accepted workspace. The host could not create the ancestor symlink, so that probe was explicitly skipped. The non-WinUI UIv2 Release build also succeeded with 0 errors and 123 existing compiler/analyzer/resource warnings. The UIv2 Windows workflow already invokes this ordinary-import smoke in clean CI.

Focused command: `dotnet run --configuration Release --no-restore --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -- --synthetic-alu-ordinary-import samples/ALU8080/studio.project.json`. The [run log](../../TempEnv/20261214-alu8080-uiv2-experiment-inspection-r1.log) is 8,756 B / SHA-256 `4da4ea566e62530add38adaa3aacfb968cf2c2fdec618e9e171507c20c7b0928`. The targeted UIv2 project build on the same SDK exited `0` with 0 warnings and 0 errors; its [log](../../TempEnv/20261214-alu8080-uiv2-project-build-r2.log) is 152 B / SHA-256 `cbdd0ede2e1713f63904b6e199de4a8dc932d812247280c733ce82855e9574d7`. The Core [bounded receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261214-uiv2-alu-experiment-inspection-r1/receipt.json) is 3,689 B / SHA-256 `86eefa1f0595ae1aec30d8e6d2c5c675c8bc9d26c21b252fb3190db355ecf7ac`; it pins the smoke/build logs and changed loader, contract, view, test and project inputs.

Separately, the Core [independent ALU verification receipt](../../../CircuitWeave-main/artifacts/csharp-hls/contract-verifications/20261214-alu8080-independent-oracle-r1/receipt.json) is 5,499 B / SHA-256 `3645b17c91161f3dd4c18213bce15bbaca64317a55f72080cdce963db4f7d324`. An independent arithmetic oracle and pinned Icarus simulation both exited `0` across 131,072 ordered vectors and six outputs (`result`, `CY`, `AC`, `Z`, `S`, `P`). This verifies the synthetic model and RTL artifacts only; it does not establish `emu8080.Core.Ops.ADC` equivalence, Source→RTL lineage, admission, or qualification.

## UIv2 experiment inspection details r2 · 2026-12-14

The overview now renders all 12 full manifest-relative artifact paths, the experiment check summary, validator digest, request digest, top and status axes. This makes the vector, simulator, RTL, and ToolBridge receipt locations explicit. Focused non-WinUI smoke passed 21 checks on SDK `11.0.101`; it validates exact ordered paths, check summary, validator SHA, graph trust, mutations, refusal and last-good retention. The host symlink probe remains skipped.

The targeted UIv2 project Release build exited `0` with 0 warnings and 0 errors. The Core [r2 bounded receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261214-uiv2-alu-experiment-inspection-r2/receipt.json) is 3,621 B / SHA-256 `93f7755a5f39fa12d9aa19e63f723d9a2ddbe14f09e961348b4a8ab05ecd2313`; it pins the 8,756 B [smoke log](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261214-uiv2-alu-experiment-inspection-r2/smoke-run.log), SHA-256 `315dfc66ad76827bcf1a8514751c2ce5aeae2e43446c65cd9d579d7b9dc02d04`, and 152 B [targeted build log](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261214-uiv2-alu-experiment-inspection-r2/uiv2-build.log), SHA-256 `766f0dc395691ebd773da7a9573ad0834f4aa5d52ab05489ee458b2e16557e3d`.

## Evidence and limits

The inherited run record reports 131,072 vectors across all byte pairs and carry-in values, a positive RTL simulation, and detection of inverted-carry and swapped-carry/aux-carry mutations. The exact vector file and testbench are included for repeatable examination. This is a `SyntheticOnly`, `CandidateOnly`, `NotAdmitted` Prototype experiment. It is not a capture of `emu8080.Core`, does not prove actual `Ops.ADC` ordered effects, has no accepted Source→RTL lineage (`Unmapped`), and is not qualification evidence. The ToolBridge profile is Proposed; this sample does not promote its status.

The immutable source package is Core `artifacts/csharp-hls/contract-verifications/20261213-u4-alu-rtl-cbba2663/evidence.zip`; `experiment-manifest.json` records byte lengths and SHA-256 values for the included artifacts. No Studio.WinUI project is involved.

## Raw Git integrity gate

The outer `studio.project.json` pin now binds the LF-normalized Git bytes of `experiment-manifest.json`; `.gitattributes` fixes both JSON manifests to LF while keeping the experiment artifacts byte-preserved. The focused verifier compares worktree bytes to raw `HEAD` blobs for the project, experiment manifest, and all 12 pinned artifacts, then checks the outer and inner lengths/SHA-256 pins:

```powershell
python tests/ALU8080GitIntegrity/verify_git_manifest_integrity.py
python tests/ALU8080GitIntegrity/verify_git_manifest_integrity.py --self-test
```

Run the positive check from a clean checkout. It refuses when any sample file differs from its committed Git blob; the self-test confirms the raw-byte mutation is refused. The `ui-v2-windows` workflow runs both checks independently of the UIv2 build. This gate establishes repository byte integrity only; it does not change `SyntheticOnly`, `CandidateOnly`, `NotAdmitted`, or Actual8080 status.

## SKY130 HD sample inputs · 2026-12-15

`physical/sky130hd/geometry-manifest.json` and `sample-virtual-clock.sdc` describe a diagnostic setup for `synthetic_selected_carry_alu`: 100 µm die, 5 µm core inset, 25% placement density and a 10 ns virtual clock. These are sample assumptions, not product timing or signoff constraints. Liberty, technology LEF, merged LEF and license bytes were reconstructed from local CRLF copies and match the original HybridCPU SKY130 HD lock lengths and SHA-256 exactly. The 2026-12-15 run below records the current execution status.

## SKY130 HD sample run · 2026-12-15

The isolated Yosys 0.52 runtime matched all 304 file pins before execution. Two bounded CLI runs synthesized and mapped `synthetic_selected_carry_alu` with ABC and the pinned SKY130 HD typical-corner Liberty. The mapped design uses 42 cells of 14 library types. The sum of their Liberty areas is **332.8192 µm²**. The repeated mapped Verilog and statistics JSON matched byte for byte. The run remains `SyntheticOnly / CandidateOnly / NotAdmitted` and Source→RTL remains `Unmapped`. Actual `Ops.ADC` remains `NotEstablished`. The historical 131,072-vector simulation applies to the pinned RTL.

The process-local `PATH` workaround restored WSL invocation from Codex PowerShell. Both registered distros are WSL 2 under WSL 3.0.5.0. The independent Ubuntu Snapshot signature and index checks established the exact `util-linux` archive used for `prlimit` and `setpriv`. The project runtime remains in an isolated staging directory.

The exact OpenROAD package and its installed package files were verified. The historical 369-file closure lock is missing and resolved system dependencies differ from the historical Ubuntu package manifest. The combined preflight returned `Blocked` before tool execution. Floorplan, placement, routing and experimental STA are `NotRun`, with physical evidence `EvidenceUnavailable`. The Studio EDA runtime owner can unblock the run by supplying the original closure lock and matching isolated files. The standalone Studio area action hit its 20-second wall limit on both the available smoke build and a fresh build of the current ToolProviders smoke project. The mapped artifacts above came from the sample CLI boundary.

The ordinary UIv2 loader accepted an isolated workspace with the pinned mapped JSON and passed 21 checks. A passive native UIv2 session displayed its unqualified structural summary of 1 module, 9 ports and 42 cells. The project still displayed `CandidateOnly / StructuralOnly` and the physical workspace showed no admitted receipt. The ancestor-directory symlink smoke remains skipped on this host.

The [run receipt](physical/sky130hd/receipt-2026-12-15.json) records commands, exit codes, hashes, the mutation refusals and the remaining closure pins. The local [mapped Verilog](../../TempEnv/20261215-alu8080-sky130hd/yosys-run-r2/alu_mapped.v), [statistics](../../TempEnv/20261215-alu8080-sky130hd/yosys-run-r2/yosys-stat.json), [mapped JSON](../../TempEnv/20261215-alu8080-sky130hd/yosys-run-r2/alu_mapped.json) and [UIv2 workspace](../../TempEnv/20261215-alu8080-sky130hd/uiv2-mapped-workspace/studio.project.json) are under the ignored `TempEnv` tree.

To replay the sample CLI on this checkout, use a fresh output directory and shorten `PATH` for the calling PowerShell process. From the repository root:

```powershell
$before = $env:Path
try {
    $env:Path = "$env:SystemRoot\System32;$env:ProgramFiles\dotnet"
    $repo = '/mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main'
    $runner = "$repo/samples/ALU8080/physical/sky130hd/run-alu-sky130hd-place-probe.sh"
    $runtime = "$repo/TempEnv/yosys-wsl-runtime-audit"
    $results = "$repo/TempEnv/alu-sky130hd-replay-$(Get-Date -Format yyyyMMddTHHmmss)"
    wsl.exe -d Ubuntu --exec /usr/bin/env "CW_YOSYS_RUNTIME=$runtime" "CW_RESULT_DIR=$results" /bin/bash $runner --yosys-only
} finally {
    $env:Path = $before
}
```

The `--all` mode uses `Ubuntu-24.04` and requires the original OpenROAD closure. `CW_OPENROAD_LOCK` and `CW_OPENROAD_RUNTIME` can point at isolated verified copies.


## Physical Design module selection

The [local Physical input workspace](../../TempEnv/20261215-alu8080-sky130hd/uiv2-physical-alu/studio.project.json) keeps the pinned testbench as experiment provenance and exposes only `alu-rtl` as design RTL. In SystemVerilog, select the line 2 module marker, then choose **Prepare selected module for Physical Design**. The resulting editable top hint is `synthetic_selected_carry_alu`. The loader passed 21 checks and the native Physical Design view displayed the expected artifact and top. The [follow-up record](../../TempEnv/20261215-alu8080-sky130hd/followup.json) includes the OpenROAD preflight refusal.
