# Actual8080 current snapshot

This directory pins the freshest available run `20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd` and its three current ToolBridge RTL candidates (GetLow, GetHigh, GetValue). It is an **evidence-only CandidateOnly snapshot**, not an imported/qualified Studio project.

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
