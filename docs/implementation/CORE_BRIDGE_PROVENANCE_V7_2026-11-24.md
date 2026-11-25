# Core Bridge provenance v7 replay · 2026-11-24

## Current raw-to-staged source join candidate refusal · 2026-11-24

Core's uncommitted `processor-root-source-capture-join-20261124/receipt.json` SHA-256 `04bc1b1e9c8dbb2c4da07058de94035c319c55a3812b1c286c8d405fab819ab0` reports `MismatchRequiresReview` / `NotAdmitted`: the candidate's claimed `ScalarAluOps.cs` SHA `f1726c...` differs from raw captured source SHA `b104f5...`, even though that raw source is present in the staged Csc closure. The receipt explicitly says this byte join does not infer source equivalence or repair the candidate review. Studio ConsumerE2E `--reject-publication` passed **3/3** against this exact receipt: `StudioWorkspaceLoader` returned no session and no project/execution/evidence/tool projection. This is a non-publication candidate, not a consumer contract. Core and HardwareBridge remain read-only; no code was added to parse or promote it. No EDA ran. Unlock requires a corrected owner-reviewed source hash bound to exact pinned PE/PDB and raw capture, then publication through the normal Core manifest.

## Scope and exact inputs

- Studio HEAD: `a05a091196af21a69510dfdf1f1b87f15a571f12` (working tree already contained extensive local changes; this replay added documentation only).
- Core HEAD: `23c01bf5baeb1377a1317e2523a25f96713a1c75` (read-only; dirty tree preserved).
- HardwareBridge HEAD: `2be1784125193911ea635cbf4ce0661b0b4a4bda` (read-only; dirty tree preserved).
- Publication: Core `dispatch-current-core-regenerated-release-20261124-v7/publisher-output/studio.project.json`, project `hybridcpu-working-scalar-dispatch`, manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6B3FDB2A6342DB1`.
- Manifest artifact `bridge-provenance`: SHA-256 `7831cd630bc98c8227c828f870080c7f2cc1ce01bbc647c09846c364810617f8`.
- Manifest artifact `hwir`: SHA-256 `33e231a7df2461dfaff3a05cc433366aad7facf9a89483610055735c272f6b9c`.
- Manifest artifact `source-map`: SHA-256 `4d83bf02128f935b25db4dc306802e73b5c7a9ac5a4d0985a51109f8aeb19665`.

## Replay result

`StudioWorkspaceLoader` ConsumerE2E accepted this publication and passed **20/20** checks. Exact declared artifact IDs, byte lengths and SHA-256 values were admitted; the source inventory remained incomplete/unqualified; HWIR remained `StructuralOnly`; RTL status followed the manifest inventory; physical reports remained `NotAssessed`; no execution, tool, independent evidence or verified state was granted. Command:

```powershell
dotnet run --project tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke.csproj --no-restore -- --publication "C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\dispatch-current-core-regenerated-release-20261124-v7\publisher-output\studio.project.json" hybridcpu-working-scalar-dispatch
```

The `circuitweave.bridge-hwir-provenance/v1` payload is explicitly `candidateUnqualified`. It records source commit `1bfe41a49cf11c80fa6c6aee87accb54b78b331f`, captured source SHA `5355938f42025ba63801677e9f226a3a39ca40f57d3f301e482084404f8a366c`, original document SHA `83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62`, and a `hwirSha256` value `a3270564a3ec27aa0d5abe381be581af2d322871262199ff1e7a60f131dd2f04`. That HWIR value is not the manifest `hwir` artifact SHA above, and the sidecar carries no manifest artifact ID or explicit digest-domain/transform binding to reconcile them. Treat the two values as different unlinked identities; do not infer a corruption, equality, or Source→HWIR relation from them.

This manifest contains no RTL artifact and no physical-stage artifacts. Its SourceMap is partial and does not publish RTL endpoint/lineage fields. Therefore Source↔HWIR↔RTL remains `Unmapped`; physical Stage 8 stays report-only / `NotRun`. The sidecar's dispatch observations and hashes do not authenticate compiler execution or hardware behavior.

## Next owner-side unlock

Core must version a bounded export that binds exact source and HWIR artifact IDs/SHA (including digest semantics), source coordinates or selected symbols, RTL artifact IDs/SHA and exact endpoints, producer revision, and ordered lineage. Stage 8 additionally needs exact netlist/target/constraints/technology inputs and ordered stage input/output identities. Only after that publication exists should Studio add a loader-backed trace projection. Independently, native physical execution remains blocked on pinned tool/runtime/PDK identities and the reviewed handle-bound isolated, cancellable broker. No EDA executable was launched in this replay.

## Studio digest cross-check follow-up · 2026-11-24

Studio now compares the provenance sidecar's `hwirSha256` with the one unique manifest-bound HWIR artifact, after checking the artifact ID, declared and observed SHA-256, byte length, and stale state. For this exact publication the result is `DigestMismatch`: Bridge reports `a3270564a3ec27aa0d5abe381be581af2d322871262199ff1e7a60f131dd2f04`, while manifest artifact `hwir` has SHA-256 `33e231a7df2461dfaff3a05cc433366aad7facf9a89483610055735c272f6b9c`. This records only that the byte digests differ; it does not explain why or establish a source, semantic, or execution relationship. Missing/duplicate HWIR, absent Bridge provenance, invalid artifact identity, and stale snapshot have separate fail-closed states covered by UIv2 smoke. Core ConsumerE2E passed **21/21**, including the real loader-backed assertion for this digest mismatch; UIv2 pure smoke passed **1,078 checks**. The Release x64 app build completed with **0 warnings / 0 errors** on this incremental build. UIv2 is open on the dispatch publication, but native rendering of this new inspector row and keyboard/accessibility/system-mode checks are `NotRun`. Stage 8 remains `NotAssessed`; no EDA was launched.

## Fresh Core Bridge V4 candidate refusal · 2026-11-24

Read the new uncommitted Core candidate receipt `artifacts/processor-20261114/bridge-v4-csharp-producer-42-20261124/receipt.json` (SHA-256 `87CF53AECD160939CC81E6C14A62C324EDCC7C5F876EF8CFCD60357E09215716`). Its build/test/CLI/Python log hashes match the receipt; the synthetic importer reports 42 checks passed, but the receipt itself states `Execution=NotEstablished`, `Admission=NotAdmitted`, `Provenance=NotEstablished`, and `Integration=INCOMPLETE`. The Python output has not been imported into Core V4, and no production Csc execution or trusted handoff is proven. Studio ConsumerE2E `--reject-publication` against this exact receipt passed **3/3** through `StudioWorkspaceLoader`, returning no session and no project/execution/evidence/tool projection. Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` and HardwareBridge HEAD `2be1784125193911ea635cbf4ce0661b0b4a4bda` remain dirty and were not modified by Studio. Next unlock is a Core-owned admitted manifest artifact with exact closure/source/symbol/span/MethodDef/PE/PDB/diagnostics pins, revision and lineage; raw receipt import remains out of scope.
**Latest Core candidate replay · 2026-11-24:** Candidate receipt `bridge-v4-golden-csharp-import-20261124/receipt.json` SHA-256 `EAA75D02EB3F32644C2AF895F43814389903941E0A7451404D16F9851547963A` was rejected by the Studio loader through ConsumerE2E **3/3** with no session or projection. Its own status is CandidateOnly/INCOMPLETE, admission and execution are not established, and no production Csc response consumption, trusted HWBridge receipt, RTL or physical publication is claimed. No producer tree was changed. The latest candidate adds no Stage 8 inputs; preserve the existing exact Core physical publication and isolated broker gates.
