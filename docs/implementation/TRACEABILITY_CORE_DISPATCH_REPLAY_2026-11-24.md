# Core dispatch publication Traceability replay · 2026-11-24

## Axis-level stale and ambiguity propagation · 2026-11-24

`TraceabilityProjector.SourceArtifactRelation` and `RtlRelation` previously returned `Unmapped` for every row, collapsing absent endpoints with stale/unavailable and ambiguous source-map rows. Both now propagate the enclosing row's `Ambiguous` and `NotAvailable` states; only usable rows lacking the producer-owned endpoint remain `Unmapped`. The explorer summary reports `Unmapped`, `Ambiguous` and `NotAvailable` counts separately for source-artifact and RTL axes. UIv2 pure smoke passed **1,097 checks**, including synthetic ambiguous and stale negatives. Live dispatch-v7 traceability passed **1,105 checks** with 8,679 exact map→graph rows, 240 graph-only rows, 0 ambiguous/unavailable and source-byte/RTL axes still `Unmapped`. Release x64 build passed **0 errors / 64 warnings**. No native UI or EDA run occurred.

## Current exact-payload consumer replay · 2026-11-24

Re-ran the live Traceability mode against current dispatch-v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1` through `StudioWorkspaceLoader`: **1,105 checks passed**. It projected 8,679 `SourceMap row→HWIR graph` correspondences and 240 graph-only `Unmapped` rows, with 0 ambiguous, 0 unavailable and 0 RTL endpoint rows. This exact-map status is only the source-map artifact's structural correspondence to a unique pinned graph node. The separate source-byte relation remains `Unmapped` because SourceMap v1 has no captured-source artifact ID/SHA or digest-domain binding; RTL remains `Unmapped` because there are no exact RTL artifact/SHA, revision, endpoint and lineage fields. The sample captured file SHA and opaque `sourceIdentityDigest` still differ. This is the expected fail-closed result; no producer change or EDA process occurred. Native GUI/F12, Narrator, High Contrast and DPI are not established by this console run.

The Traceability Explorer now displays separate counts for mapped rows whose source-artifact relation and RTL-endpoint relation remain `Unmapped`; it does not fold these into the 8,679 structural map→graph count. UIv2 contract smoke passed **1,097 checks** and the isolated Release x64 UIv2 build passed **0 errors / 64 warnings** after this display change.

## Current dirty-tree replay follow-up · 2026-11-24

The current Studio sources still replay the exact manifest below: ConsumerE2E **17/17**, live Traceability smoke **1,076 checks** with 8,679 exact source→HWIR rows, 240 graph-only `Unmapped`, 0 `Ambiguous`, and 0 RTL endpoint rows. Made the source-location null admission explicit in `TraceabilityProjector`; status semantics remain fail-closed and the compiler nullable warning at that projection line is gone. Pure UIv2 smoke passed **1,069**, current pure/live p95 were **41.68/54.40 ms** over eight runs (not GUI timing), and Release x64 build passed **0 errors / 64 warnings**. Native GUI/accessibility/system-mode checks and EDA execution remain `NotRun`.

## Revisions and tree state

- Studio HEAD: `a05a091196af21a69510dfdf1f1b87f15a571f12`, dirty working tree retained.
- Core HEAD: `23c01bf5baeb1377a1317e2523a25f96713a1c75`, 72 dirty paths; read-only.
- HardwareBridge HEAD: `2be1784125193911ea635cbf4ce0661b0b4a4bda`, 9 dirty paths; read-only.
- New Core publication: `artifacts/processor-20261114/dispatch-current-core-regenerated-release-20261124-v6/studio.project.json`.
- Manifest SHA-256: `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6B3FDB2A6342DB1`.
- Project ID: `hybridcpu-working-scalar-dispatch`.

## Producer payload

The manifest contains eight admitted artifact declarations: bridge provenance, captured sources, DOT, HWIR, MLIR, source dependencies, source inventory and SourceMap. Its `cwstudio.sourcemap/v1` is `partial`, with **8,679** rows carrying source locations and explicit `graphNodeId` values. **8,518** rows also have an `hwirNodeId` hint; the producer contract makes `graphNodeId` the graph endpoint. No row contains an RTL signal/endpoint. `bridge-provenance.json` identifies itself as `candidateUnqualified`; it is not compilation authentication or hardware evidence. The publication contains no RTL, netlist, SDC/PCF, technology, PDK, or physical report artifacts.

## Studio changes and evidence

`TraceabilityProjector` previously treated any source location repeated across rows as ambiguous. In this publication a source span can emit multiple HWIR nodes; every row explicitly identifies its graph endpoint. The projector now keeps those one-to-many rows distinct, while duplicate graph IDs, contradictory node origins, missing graph nodes and invalid identities remain `Ambiguous`/`Unmapped`.

The Core exporter also writes its optional `hwirNodeId` as the graph ID without the `hwir:` prefix. `ExactSourceTargets` previously compared this hint with the full graph ID and refused F12. It now accepts either the full ID or that exact suffix form and still rejects an unrelated hint. Four representative live publication rows were resolved to exact digest-bound F12 targets.

The bounded projection cap increased from 4,096 to **16,384**. A real load produces **8,919** total rows: **8,679 ExactPublished** SourceMap rows and **240 Unmapped** graph-only nodes. It is not truncated, so all admitted rows can be filtered and paged. The source map remains `partial`, so the total is not a completeness denominator.

Checks against the exact manifest:

- `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj --no-restore`: **1,069 checks passed**.
- `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj --no-restore -- --traceability-publication "C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\dispatch-current-core-regenerated-release-20261124-v6\studio.project.json"`: **1,076 checks passed**, asserting 8,679 ExactPublished rows, 240 Unmapped graph-only nodes, 0 Ambiguous and 0 NotAvailable rows; four representative Core `hwirNodeId` suffixes resolve through exact SHA-bound F12 targets; RTL relation rows remain unmapped.
- `dotnet run --project tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke.csproj --no-restore -- --publication "C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\dispatch-current-core-regenerated-release-20261124-v6\studio.project.json" hybridcpu-working-scalar-dispatch`: **17/17 passed**; HWIR remains `StructuralOnly`, physical remains `NotAssessed`, and no execution/evidence/tool capability is granted.
- `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj --configuration Release --no-restore -p:Platform=x64 -p:OutDir="C:\Users\Yuriy\AppData\Local\Temp\cw-studio-traceability-c2434ea281924e25b850c96550e973ca\"`: **0 errors / 65 warnings**.

Summary: UIv2 pure contract smoke **1,069**; live publication mode **1,076 total**; ConsumerE2E **17/17**; Release x64 build **0 errors / 65 warnings**. The tests were run on current dirty Studio sources; no EDA process ran. Core and HardwareBridge trees were read-only.

- The latest UIv2 smoke's 10k-index pure projection measured 43.85 ms p95 (eight runs); live-publication mode measured 48.36 ms p95. These are contract/projection measurements, not GUI render or interaction latency.

No EDA process ran. Native Traceability/F12, UIA/Narrator, High Contrast, DPI, and keyboard acceptance against this publication remain `NotRun`. No Core/HWBridge source or user profile was modified. Stage 8 remains `NotAssessed` because the publication has no physical inputs or outputs.

## Source artifact endpoint recheck · 2026-11-24

The same manifest pins `source-map` `4d83bf02128f935b25db4dc306802e73b5c7a9ac5a4d0985a51109f8aeb19665`, `hwir` `33e231a7df2461dfaff3a05cc433366aad7facf9a89483610055735c272f6b9c`, and `captured-sources` `ff15d6e89a3420235859dc8796a7bd7d5da4b326022e8ce419319dbf97ffaa70`. A sample SourceMap row points to `ScalarAluOps.cs` / `hwir:scalar_add_uw:drive` and carries `SourceIdentityDigest=782c5e9347705b024bb28e89f4cbccc6c000402874c58d8d799f22f36c0031fc`. The matching captured-source path in the source inventory has SHA-256 `83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62` and 23,341 bytes; these digests differ. Studio's EXT08 contract describes `SourceIdentityDigest` as opaque, so this is not evidence of corruption or equality. The v1 row has no explicit captured-source artifact ID/SHA endpoint or digest-domain mapping. Preserve the published graph/source-location row as structural metadata, but do not interpret the opaque digest as captured-file identity or compiler provenance. The owner contract needs a versioned exact source-artifact crosswalk before byte-level source↔HWIR lineage can be admitted.

**Live current-publication regression · 2026-11-24:** UIv2 `--traceability-publication` passed **1,080 checks** against dispatch v7 through `StudioWorkspaceLoader`. It projected 8,919 rows: 8,679 pinned SourceMap→graph rows, 240 graph-only `Unmapped`, 0 ambiguous, and 4 positive-span F12 locations. The source artifact relation for all SourceMap rows is separately `Unmapped`; there are no RTL endpoint fields. A pinned SourceMap row/graph endpoint is not proof that the opaque source identity digest matches captured source bytes. No RTL or physical relation was admitted.
