# RTL candidate publication replay · 2026-11-24

## Exact publication and artifacts

Core publication `hybridcpu-golden-multiplyword-raw` at `artifacts/processor-20261114/integration-20261121/multiplyword-studio/studio.project.json` has SHA-256 `60000E8B3E3D4CE9AE3BB96196F8F973EBB45DB21143F6DE52E321D942A0BE78`. The manifest declares:

| Artifact ID | Kind | SHA-256 | Bytes |
|---|---|---|---:|
| `rtl-000` | `systemVerilog` | `286698EF3AE987F7FB04B01BC08F3A23A0C491AF802D472D9F19ED9393A1A4A8` | 528 |
| `source-map` | `sourceMap` | `4E9EED50D895F476875A24C233C05AEEF94A1546AE6A04EB9EEE1A74749FADF3` | 6,949 |
| `hwir` | `hardwareIr` | `DD63EF6AEAC1610F23AD8E87CFC8F8C297FC4872F5BBD50F463F79785CF29386` | 11,657 |
| `golden-waveform` | `vcdWaveform` | `13CDEA652937832F200DA3127FBC8E598ACEEC02021437895E6CCDC829E26159` | 4,466,889 |
| `native-run-provenance` | `candidateRunProvenance` | `9E2FB18FD7550952EFF50AF53B2A1AD35B967E9F17F0421B6C06639375963C03` | 2,797 |

The manifest also includes DOT and MLIR. It contains no physical netlist, device/technology, SDC/PCF, placement, timing or physical report roles.

## Studio consumer replay

On Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12` with the pre-existing dirty tree retained:

- `CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke --publication <manifest> hybridcpu-golden-multiplyword-raw`: **17/17**. Loader admitted the publication, projected candidate RTL and VCD inventory, kept HWIR `StructuralOnly`, and granted no execution, approved-tool or verified-evidence capability. This is a file/consumer replay; no external tool was run.
- UIv2 live traceability mode: **1,076 checks**. It projected 11 `ExactPublished` SourceMap rows and 3 graph-only `Unmapped` rows, with 0 ambiguous or RTL endpoint rows. The source map has no positive source-line spans, so all 11 exact graph associations correctly fail closed for F12 source navigation.
- Native Project Overview UIA showed Stage 01 C# Sources and Stage 02 Bindings as `Absent`; Stage 03 HWIR had 14 nodes; Stage 04 MLIR, Stage 05 RTL and Stage 06 VCD each had one admitted artifact; Stage 07 verification was absent; Stage 08 Physical was `Not assessed`. The source-map's external C# locations do not substitute for a published captured-source/source-inventory artifact.

This publication revealed that the live smoke had encoded a v6-specific assumption that four mappings must include `hwirNodeId` hints and F12 coordinates. The smoke now selects F12 samples only from rows with positive source lines; for a publication without such spans, it asserts that exact source navigation remains unavailable. RTL names remain `CandidateOnly` hints and are never promoted to source↔RTL or HWIR↔RTL relations. Replays against both this older source-span-free publication and the current Core v6 publication pass: the latter has 8,679 exact source→HWIR rows and four positive F12 samples.

The published `candidateRunProvenance` payload uses schema `circuitweave.golden-word-bounded-native-comparison/v1`, reports `finite-vector-match` for 8,292 vectors, and marks its scope `Candidate only`; it pins Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5` while the current dirty Core HEAD is `23c01bf5baeb1377a1317e2523a25f96713a1c75`. Its SDK `11.0.100-rc.2.26504.105` matches Core's current `global.json`, but the old producer revision and candidate-only scope prevent treating it as current admitted evidence. Treat this as an unqualified historical candidate report, not current execution or independent hardware evidence. Native UIv2 opened the RTL and Physical Design pages for this publication; basic keyboard focus moved, but UIA focus attribution did not follow the visible outline, so native keyboard/UIA acceptance is partial. Narrator, High Contrast and DPI remain `NotRun`. No Icarus/Verible action was activated; launch still requires an explicit user action and one-use approval through the existing host. Stage 8 remains `NotAssessed` because this publication has no physical roles and the reviewed physical broker is absent.
