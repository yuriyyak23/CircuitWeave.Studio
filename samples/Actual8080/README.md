# Actual8080 current snapshot

This directory pins the freshest available run `20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd` and its three current ToolBridge RTL candidates (GetLow, GetHigh, GetValue). It is an **evidence-only CandidateOnly snapshot**, not an imported/qualified Studio project.

## Separate current GetLow project

The latest [Studio-owned GetLow project](../../artifacts/csharp-hls/actual8080/20261210T235016015Z-741b85c47a574195bf773a40a6e57e14/studio.project.json) was assembled from Core run `20261210T235016015Z-741b85c47a574195bf773a40a6e57e14`. The ordinary StudioWorkspaceLoader accepted it as `CandidateOnly / StructuralOnly` with selected top `get_low_u16`. The [loader recheck](../../artifacts/csharp-hls/actual8080/20261210T235016015Z-741b85c47a574195bf773a40a6e57e14-loader-recheck.json) pins the manifest and all 30 artifacts and records refusal, cancellation and last-good replay. The project is addressed by its own manifest. The default sample opener still resolves the separately pinned b107 project below.

## State

- Fresh source tree SHA-256: `66988f2a678119c513af14c995aa9c569d77fc5916e46e06c0eaba0a08400805`; captured `Utils.cs`: 2,501 bytes, SHA-256 `1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6`.
- GetLow RTL: 263 bytes, SHA-256 `04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`.
- GetHigh RTL: 266 bytes, SHA-256 `633f62deb04373bcde707de7929debf83157fef080fa39a66f87783660c934a8`.
- GetValue RTL: 349 bytes, SHA-256 `75ac12d3a76b244713041b62728c5061ad793b50848fecd0c32df43b325250de`.
- All three are CandidateOnly. Canonical HWIR is `NotRun:Refused(HWI0301)`, producer effective mode `NotEstablished`, source revision `NotEstablished`, Source→RTL `Unmapped`, and `sdkClosureComplete=false`.
- `manifest.json` records size and SHA-256 for every copied byte. `current.json` is atomically replaced last and pins that manifest. Snapshot data is immutable under `snapshots/<runId>`.
- No loader-native `cwstudio.project/v1` publication is provided from these inputs. The existing GetLow StructuralOnly projection lives separately under `samples/HybridCPU/Intel8080-current-r2-candidate`; this evidence snapshot does not claim that projection loaded these three methods.

## Scripts

- `Open-Actual8080-UIv2.ps1` / `.cmd` verify current pointer, manifest hash, every file size/hash, run ID and evidence-only state, then start the normal non-WinUI UIv2 workspace without importing this evidence.
- `Open-Actual8080-Publication.ps1` / `.cmd` is a separate hash-pinned publication path. It currently fails closed because this snapshot has no loader-native publication. It will only pass a future explicit `cwstudio.project/v1` manifest pin after rechecking the current pointer and bytes.

## Refresh procedure

For a later fresh run, copy exact run-bound evidence into a new `snapshots/<runId>` directory, generate a new manifest with measured byte lengths and SHA-256 values, verify it, then replace `current.json` via a temp file and same-volume rename. Never overwrite an old snapshot or infer freshness from the folder name. Keep the two open paths distinct until an ordinary loader accepts a compatible publication and that result is recorded against exact bytes.

- Update-Actual8080.ps1 / .cmd compare the evidence index samples/HybridCPU/Intel8080-current-evidence-v1.json against current.json; they verify-and-no-op for this run and refuse a different run until the complete exact evidence inventory is ingested. This is deliberate: no automatic evidence copier is yet authorized to infer candidate bytes or qualification.

## Candidate Studio projects and default launch

UIv2 already supports `.cwsolution` and `.cwproject` with the versioned `cwstudio.solution/v1` reader. `Actual8080.cwsolution` is the default no-argument entrypoint; it uses relative links to the GetLow CandidateOnly publication and the 8080 Core `.csproj`. `Actual8080.cwproject` is the same pinned GetLow view without a C# input list. These are standard UIv2 containers, not replacement project formats.

`samples/Actual8080/Open-Actual8080.cmd` and `Open-Actual8080-Candidate.cmd` with no arguments validate the index and all pins, then call the ordinary non-WinUI UIv2 launcher with an absolute path to `Actual8080.cwsolution`. The default is GetLow, explicitly `CandidateOnly / StructuralOnly`; canonical HWIR remains `NotRun:Refused(HWI0301)`. To choose another method, pass `GetHigh` or `GetValue`; that route opens the selected pinned `studio.project.json` directly. `-Container cwproject` selects the standard `.cwproject` container for the GetLow default. Add `-VerifyOnly` to validate pins without launching UI.

The three separate manifests are under `candidate-projects/GetLow`, `GetHigh`, and `GetValue`. Each graph artifact is the exact raw candidate graph payload; GetHigh/GetValue wrappers are pinned separately as `payload-envelope.bin`, their base64 was decoded, and the inner SHA-256 was compared to `payloadSha256` before the graph pin was made. Their decoded graph schema is `hwir/v0.1`. These graph bytes are candidate evidence and are not represented as canonical HWIR. Each project pins its exact RTL, MLIR, source inventory/snapshot, run manifest/capture/handoff, ToolBridge receipt and method verifier receipt. All three pass through the normal `StudioWorkspaceLoader` as `StructuralOnly`.

Candidate index `candidate-projects/index.json` pins each project manifest by exact size/SHA and records the graph hash and status. No root `current.json` or evidence snapshot pointer is changed by these loader-native projections.

## Path validation

Both Actual8080 openers use separator-aware canonical path containment checks and refuse any existing reparse-point component (including the allowed root and final path). Run `pwsh -NoProfile -File tests/Actual8080PathSafety.Tests.ps1` to exercise relative, absolute, UNC, sibling-prefix, traversal, and injected reparse-point cases.

## Physical design runtime status · 2026-12-11

The pinned-runtime audit and repair preflight both exited 2. Windows CIRCT and Icarus executable/runtime pins matched. The WSL Yosys lock matched 27 of 304 files, with 18 missing and 259 differing in both length and SHA-256. The WSL nextpnr lock pin and the Windows nextpnr Python-tree digest differed. The configured WSL OpenROAD and OpenSTA runtime directories were unavailable. See the [audit](../../artifacts/runtime-tools-audit/20261211-8080-eb3c836/u0-20261211-audit.json) and [repair preflight](../../artifacts/runtime-tools-audit/20261211-8080-eb3c836/u0-20261211-repair-preflight.json).

Runtime repair remains `EvidenceUnavailable`. The external-toolchain owner needs the exact packages with the expected archive SHA-256 and full per-file length/SHA-256 maps. Retry the runtime audit after restoration, then run target-specific synthesis, implementation and timing with the applicable constraints. The Yosys structural smoke command `pwsh -NoProfile -File samples/HybridCPU/Run-YosysWslExperiment.ps1` has its own fixture. Actual8080 physical design remains `Blocked`, and its synthesis and implementation are `NotRun`.

## Fresh GetLow default and historical method candidates · 2026-12-11

No-argument `Open-Actual8080.cmd` now opens the fresh GetLow project through `Actual8080-b107.cwsolution`; passing `-Container cwproject` selects `Actual8080-b107.cwproject`, which points to the same project. These new ordinary UIv2 containers resolve to `candidate-projects/GetLowPostB107/studio.project.json`, whose manifest pins the full fresh candidate bundle. Its RTL is 263 B / SHA-256 `04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`; independent verification passed all 65,536 `UInt16` inputs and refused a width mutation while preserving the previous candidate and receipt. The original `Actual8080.cwsolution`, `Actual8080.cwproject`, and v1 `candidate-projects/index.json` remain byte-for-byte unchanged because the root historical evidence manifest pins them.

The additive `candidate-projects/index-b107.json` v2 index records a run ID and evidence scope per method. GetLow is the fresh Core run `20261210T221615475Z-5692af86d0554ea5a906c0834368103f`. Explicit `GetHigh` and `GetValue` selections still open their unchanged immutable project folders and are identified as historical run `20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd`.

The v2 index is 2,798 B / SHA-256 `10daa67e10460b27a34208350007499cef392b0e1e2afb0939d0e9de0cb3f5d8`, and the default opener enforces this exact pin as well as every indexed project, artifact, run-manifest and container pin. `Actual8080-b107.cwsolution` is 337 B / `8ffbd1676c082bd3cb549b406561b4713a90886cbea3164f33994ddb993cc435`; `Actual8080-b107.cwproject` is 243 B / `905cb4513f2ede76a7a02d17c451364e69033d2a1e6fb4145e56cef05203fe37`.

All three projects remain `CandidateOnly` / `StructuralOnly`. The fresh GetLow canonical HWIR route is `NotRun:Refused(HWI0301)`, source revision is `NotEstablished`, and Source→RTL is `Unmapped`. These states are not promoted by the new default route. The root `current.json`, evidence `manifest.json`, and the two original container files remain on their historical `EvidenceOnly` snapshot with `studioLoadable=false`; they are not refreshed by the candidate index.
