# CW-INT-03 staged Bridge producer parity · evidence audit

## Csc re-emit profile audit rejected at the Studio boundary · 2026-11-24

Core's `csc-reemit-profile-audit-20261124/receipt.json` is `MappingOnly` / `PassedCandidateOnly`; execution and independent replay are `NotRun`, admission is `NotAdmitted`, composition is unauthorized, and integration is incomplete. It explicitly does not run `CSharpCompilation.Emit` or the qualified pipeline. Studio ConsumerE2E `--reject-publication` passed **3/3**, returning no session or projection. The receipt pins source SHA `7ED81E3A34AEA4F6B442C53AF93701602A301E9D30CA21F231199A4D7E9E2BD3`, but current dirty Core source hashes to `4AA02C22631EFEA027ECC7CCEEF3AFA4895513CA06435E15DAF7F7109DF4CD01`; its solution-build log pin also differs from current bytes and the reported warning count conflicts with that log. The final pinned CWR3 recheck log SHA is `0ACD5BF9E16C96C34F623347698EED3633D978802F3E053F6EA8963ED8F34466`; it reports 15 transport checks passed while the real profile audit fails closed on missing/altered/duplicate input rows 208/209 and unbound extras. The V4 report remains `CandidateOnly`, with no composition, admission, session or stage receipt. This candidate cannot support a Studio provenance inspector. Continue consuming only a Core-owned, versioned bounded export published through `studio.project.json` with exact artifact IDs/SHA, revision, endpoints and lineage. No Core or HardwareBridge files were changed.

## HardwareBridge segmented Csc output capture candidate · 2026-11-24

Core's current artifact `artifacts/processor-20261114/bridge-csc-output-v1-20261124/receipt.json` has SHA-256 `40433828AB571F70CEF37B76ACA05C3D08B74D1D45D5A4331619A32628D325CB`. The current receipt-pinned Bridge source, test and unittest-log hashes all match. The log records **11 synthetic tests passed**, including primary Csc argv binding, output cardinality, stale-parent refusal, payload mutation refusal, and alternate absolute source-path rejection. The report also records an archived exact-RC2 response-replay output supplement (three roles: compiler PE/PDB/refout; 9,131,180 bytes total) and Core V4 importer disposition `Candidate / CWINT03_V4_OUTPUTS_UNQUALIFIED`. It explicitly says this replay does not prove that the original Csc task consumed those outputs. Execution, response consumption, task witness and provenance remain `NotEstablished`; admission is `NotAdmitted`; integration is `INCOMPLETE`.

Studio ConsumerE2E `--reject-publication` against this exact receipt SHA passed **3/3**: `StudioWorkspaceLoader` returned no session and no project/execution/evidence/tool projection. Receipt revisions match current dirty, read-only Core `23c01bf5baeb1377a1317e2523a25f96713a1c75` and HardwareBridge `2be1784125193911ea635cbf4ce0661b0b4a4bda` heads. This is negative boundary coverage, not a Studio publication or admitted compiler provenance. The next Studio consumer step requires a Core-owned versioned bounded export through `studio.project.json` with selected source/symbol/span, MethodDef, PE/PDB and diagnostics bound to exact artifact IDs/SHA, revision and endpoints. Stage 8 physical inputs and run lineage remain separate missing publication roles.

## Current cross-repository state · 2026-11-24

Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` and HardwareBridge HEAD `2be1784125193911ea635cbf4ce0661b0b4a4bda` both have pre-existing working-tree changes. This Studio note is a read-only audit of their current files; neither producer tree was modified.

Core's `artifacts/processor-20261114/roslyn-sandbox-request-v3-20261123/receipt.json` has current file SHA-256 `2E403576F664FD6CB507229227C1E488CF16480529D29379EB26DA94D745FE5D`. The receipt declares `PassedCrossRuntimeCandidateOnly`, contract assertions 28, native assertions 20, and `Execution/Provenance/Admission = NotEstablished/NotEstablished/NotAdmitted`. Its own `files` list names 15 source, test, binary and log artifacts. All 15 paths exist, but **13 current files differ from their recorded byte length or SHA-256**. The receipt therefore does not bind the current dirty Core files/logs and cannot qualify the current worktree.

The three current files in that bundle report:

| File | Current bytes | Current SHA-256 | Observed content |
|---|---:|---|---|
| `linux-rc2-build.log` | 1,397 | `DEDBF234ABFD2BB75032928A5F21F1BCEA3D3397C42611E170F6D8AFA92142B5` | Build succeeded, 0 warnings, 0 errors |
| `linux-contract-v3.log` | 1,498 | `7EFD3CE1D5AB23027FA0F822C0DE5335B7C560EBEB5FE32CC8B89570343C4395` | Contract tests report 29 passes; receipt claims 28 |
| `linux-native-sandbox-v3.log` | 2,086 | `0616CF4608B8F6F0D323F38312436D3C9DBFCC33AF07E71F622779518DBBA64F` | Native sandbox tests report 21 passes; receipt claims 20 |

These logs show test output, but their hashes do not match the receipt's pinned files, and multiple implementation/test source pins also differ. They are historical local logs, not proof that the current dirty source produced those results. Do not silently reconcile the counts or treat them as current-Core CI.

## Candidate mapping evidence

`artifacts/processor-20261114/csc-candidate-sandbox-map-20261123/receipt.json` currently hashes to `9F65490F0789C1C4FA63C8C2430B3221459A84F7D4D17507F0755C050AFD9135` and declares `PassedCandidateOnly`, `Execution/Provenance = NotEstablished`, and `Admission = NotAdmitted`. Its four pinned files all exist, but three differ from the current bytes. The present `linux-cwr3-v4-regression.log` is 20,313 bytes, SHA-256 `126CF1B68770288DDF6AA980AD549FFA3CD3FBEE282E66CDFB86DDF278EEB889`; it reports 15 synthetic checks plus a real pinned mapping probe, with `composition=NotRun` and `admission=NotAdmitted`. The report explicitly says it stopped before CWR3 composition.

The current staged map records 1,104 source rows, 180 references, 10 analyzers, two analyzer-config files and three embedded files. It does not execute the selected Csc task or prove that Csc consumed those bytes; the compiler profile remains caller-supplied. No Golden replay, independent output admission, or Studio publication follows from this mapping.

## Studio integration boundary and next owner step

These receipts are Core-owned candidate evidence, not `studio.project.json` publications. Studio must not parse them as producer DTOs or infer Source ↔ HWIR ↔ RTL lineage; the current links remain `Unmapped`. The existing `StudioWorkspaceLoader` still has no current-Core publication for this staged request, and none of this compiler-capture work supplies netlist, SDC, Liberty/LEF/RC, PDK/corner or physical-stage outputs.

On dirty Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12`, ConsumerE2E `--reject-publication` passed **3/3 checks** independently for each current raw receipt (request-v3 and candidate-map). The loader returned no session and the rejected files did not project as project, execution, evidence or tool status. This verifies the existing consumer boundary for these two exact files; it does not qualify their internal receipts or native execution.

Core's next evidence action is to regenerate the receipts after the current source/test/log set is frozen, make every listed length/SHA match, and publish only after independently checking the selected source/Csc profile and candidate output bindings. Until a versioned bounded publication carries exact artifact IDs/SHA, revision, endpoints and lineage, Studio has no admission contract. Stage 8 separately remains blocked on authenticated isolated execution, exact EDA/runtime/PDK pins and a reviewed bounded broker. Source execution/provenance/admission and physical signoff remain `NotEstablished`/`NotAdmitted`/`NotRun` as applicable.

## New Core crosswalk-v2 capture remains outside Studio publication · 2026-11-24

Rechecked the newest Core directory `artifacts/processor-20261114/golden-windows-csharp-crosswalk-v2-20261124/receipt.json`, file SHA-256 `FD9954B4F57C3F87AF485D6FFC616CE7439C73E91A0C949F8263EBF99C81AF17`, schema `circuitweave.hardwarebridge-fresh-csharp-crosswalk-capture/v1`. It reports `FreshGoldenCsharpCrosswalkObservationAndCoreCandidateImportPassed`, but its own `coreImport` is `UnqualifiedByteInventory` / `CandidateOnly` / `NotAdmitted`, with `cscReadConsumption` and `trustedHandoff` `NotEstablished`, processor/RTL `NotPerformed`, and integration `INCOMPLETE`. It names 2,218 staged inputs and 2,249 artifact-file entries. There is no adjacent `studio.project.json`; Studio ConsumerE2E has no publication to admit. Do not parse this raw receipt/chunk tree in Studio. It advances neither compiler provenance nor Source↔HWIR↔RTL lineage, and provides no physical/netlist inputs.

Current producer tree observations: Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` with 81 dirty paths; HardwareBridge HEAD `2be1784125193911ea635cbf4ce0661b0b4a4bda` with 32 dirty paths; both remain read-only. Reparsed 482 `studio.project.json` manifests: zero JSON failures and zero physical/netlist/constraint/placement/routing/timing/SDC/LEF/DEF/stage-chain roles. The new capture is owner-side candidate evidence only, not a consumer unlock.

Studio ConsumerE2E `--reject-publication` against the exact raw receipt passed **3/3**: `StudioWorkspaceLoader` returned no session and the receipt projected no project, execution, evidence or tool status. This verifies the fail-closed boundary on this new file; it does not validate its internal capture or admission claims.

### Newest Core DivideWord oracle receipt rejected by Studio · 2026-11-24

Read-only audit of `artifacts/processor-20261114/divideword-pe-oracle-20261124/receipt.json` on Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75`: receipt SHA-256 `A4229A16F70CEF072ADD3DF3403A57750AD6739827B1A9325F6DF910D12F6FAF`, schema `circuitweave.processor-slice-oracle-evidence/v1`, status `PassedBoundedNativeAndSourceModelFormal_CandidateOnly`. Its declared scope is pinned Golden PE invocation and ordered output vectors only; Core fields say candidate compiler support and signed HWIR division support are absent, admission is `NotAdmitted`, RTL/simulation/formal are `NotRun`, and integration is `INCOMPLETE`. There is no adjacent `studio.project.json` and no HardwareBridge binding in this receipt.

Studio ConsumerE2E `--reject-publication` against this exact receipt passed **3/3**: the loader returned no session and projected no project, execution, evidence or tool state. This is fresh negative evidence for the Core→Studio boundary, not proof of C#→HWIR→RTL or physical flow. Do not ingest the raw oracle receipt. The unlock is still a Core-owned versioned bounded publication with selected source/method, HWIR and RTL endpoints/lineage; Stage 8 physical roles and approved execution remain separate requirements.

### Current Csc output profile remains outside the Studio contract · 2026-11-24

Core's `csc-captured-compiler-output-profile-v4-candidate.json` currently hashes to `C73060859821C2C87B41823A9B98B63FD8ED05299860A49BC123A13E18C4CBBD`. It declares `candidate-only`, `Execution/Provenance=NotEstablished`, `Admission=NotAdmitted`, `IndependentReplay=NotRun`, and three output roles (`compiler-pe`, `compiler-pdb`, `compiler-refout`). Its bounded top-level fields pin output/closure/capture hashes and an argv hash but do not contain the selected source/symbol/span, MethodDef and diagnostic mapping required for a Studio Inspector. No `studio.project.json` references this sidecar. Studio ConsumerE2E `--reject-publication` passed **3/3** against the exact file: no session or project/execution/evidence/tool projection. Keep raw V4/profile data outside UIv2 until Core publishes the required versioned bounded export through the normal manifest loader.
