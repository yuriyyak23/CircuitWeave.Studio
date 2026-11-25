# Source admission summary on Core dispatch · 2026-11-24

## Raw Csc source-join candidate recheck · 2026-11-24

Core receipt `processor-root-source-capture-join-20261124/receipt.json` SHA-256 `04bc1b1e9c8dbb2c4da07058de94035c319c55a3812b1c286c8d405fab819ab0` is `MismatchRequiresReview` / `NotAdmitted`. Its candidate source SHA differs from the exact raw Csc capture SHA (`f1726c…` vs `b104f5…`); the receipt says the byte join cannot infer equivalence or repair the candidate review. Studio's `--reject-publication` path passed **3/3** through `StudioWorkspaceLoader`, producing no session or stage projection. This does not change captured-source admission for the dispatched v7 manifest and is not an importer request; await a corrected owner-reviewed, manifest-bound crosswalk. No producer tree was changed.

## Exact input and producer state

- Studio HEAD: `a05a091196af21a69510dfdf1f1b87f15a571f12`; working tree remains dirty.
- Core HEAD: `23c01bf5baeb1377a1317e2523a25f96713a1c75`; 74 dirty paths, read-only in this iteration.
- HardwareBridge HEAD: `2be1784125193911ea635cbf4ce0661b0b4a4bda`; 9 dirty paths, read-only.
- Publication: `hybridcpu-working-scalar-dispatch`.
- Manifest SHA-256: `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`.

The manifest has eight artifacts: bridge provenance, captured C# sources, DOT, HWIR, MLIR, source dependencies, source inventory and SourceMap. Captured-source file identities contain **1,239 C# files**. The source inventory is `incomplete-unqualified`; its producer reports 1,576 listed inputs matched, root project `matched`, and 138 imports / 6 projects / 821 file occurrences. It contains 3,183 symbol rows with producer-declared stage labels and source-only blocking reasons. It publishes zero generated-source files/provenance and no source-reachability summary. The source-inventory limitations explicitly leave final MSBuild Csc/analyzer configuration, complete source reachability, HWIR elaboration and RTL equivalence unestablished.

## Studio behavior

`StudioSourceInventory` retains the admitted disposition. `SourceAdmissionProjection` displays only loader-admitted typed fields in the Sources → Projects panel. Producer claims remain labeled unqualified; Roslyn/Csc admission and source reachability are rendered `Not established`. Missing inventory and stale snapshots fail closed. The projection does not read local source paths, parse argv or sidecars, or change evidence/tool status.

## Verification

- UIv2 pure contract smoke: **1,072 checks passed**; source-admission fixtures cover absent inventory, producer-only claims, stale snapshot, missing generator/reachability and unknown disposition.
- Same-publication ConsumerE2E through `StudioWorkspaceLoader`: **20/20 passed**; exact identity/SHA/size admission plus source-inventory values and unqualified state.
- `WorkspaceReload.Smoke`: **PASS**.
- Release x64 UIv2 build to `C:\Users\Yuriy\AppData\Local\Temp\cw-studio-source-admission-e3bc65a329134dd2b9a07bb1f225f4cb`: **0 errors / 64 warnings**.
- Final source-tree rebuild after the stale/missing-inventory negative fixture, isolated at `C:\Users\Yuriy\AppData\Local\Temp\cw-studio-source-admission-final-42f91024dfa24b0f982fecf76bbf23d5`: **0 errors / 64 warnings**.
- Native UIA opened the same publication's Sources → Projects. It showed the source inventory and the producer claims listed above, `Roslyn/Csc admission: Not established`, and `Source reachability: Not established`.
- No external EDA process matched after opening the app. Narrator, High Contrast and DPI remain `NotRun`.

This improves S01 admission visibility only. Current dispatch has no RTL, netlist, target, constraints or physical reports; Stage 8 remains `NotAssessed` and no C#→physical run is claimed. Producer-side complete Roslyn admission and exact Source↔HWIR↔RTL lineage remain open.

## Bridge-to-HWIR digest membership hardening · 2026-11-24

`BridgeHwirDigestProjection` previously checked the inspected HWIR SHA/size but did not require that exact inspection to be the unique matching `studio.project.json` entry. It now rejects an orphan inspection, a duplicate manifest ID, or a same-ID entry with altered metadata before comparing digests. This byte comparison still establishes no source lineage, compiler admission, or hardware evidence.

UIv2 pure smoke passed **1,103 checks**, including orphan, duplicate-ID and altered-entry negatives. ConsumerE2E on dispatch-v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1` passed **21/21**. The Release x64 app build passed with **0 errors / 65 warnings** in an isolated temporary output. Native acceptance after this change remains `NotRun`; Core and HardwareBridge were read-only.

Exact revisions for that check: Studio `a05a091196af21a69510dfdf1f1b87f15a571f12`, Core `23c01bf5baeb1377a1317e2523a25f96713a1c75`, HardwareBridge `2be1784125193911ea635cbf4ce0661b0b4a4bda`. All three worktrees were dirty; only Studio received this change.

## Bridge inspection-ID collision follow-up · 2026-11-25

The prior membership gate verified that the selected HWIR inspection exactly matched one manifest entry, but did not reject a second `session.Artifacts` inspection with the same ID under another kind while the manifest had only one HWIR entry. `BridgeHwirDigestProjection` now requires the selected ID to occur exactly once across the full accepted inspection inventory before reporting `DigestMatch`/`DigestMismatch`.

UIv2 pure smoke passed **1,109 checks**, including the conflicting same-ID/different-kind inspection; dispatch-v7 ConsumerE2E passed **21/21**. Isolated Release x64 UI build passed **0 errors / 63 warnings**. The comparison remains byte-digest-only and does not establish lineage or evidence. Core and HardwareBridge were inspected read-only and not changed.

## Traceability rejects conflicting HWIR endpoint hints · 2026-11-25

`TraceabilityProjector` previously accepted a SourceMap row when its `graphNodeId` uniquely matched a graph node, even when its optional `hwirNodeId` contradicted that endpoint. `ExactSourceTargets` already refused this case, so the table could show `ExactPublished` while exact navigation correctly failed. The projector now shares the resolver's endpoint-hint comparison and shows the row as `Unmapped` with a specific conflict reason. A missing optional hint remains allowed when the exact graph endpoint itself is published; RTL and captured-source artifact axes remain separate and `Unmapped` without their own exact artifact bindings.

Regression coverage proves the matching stripped `hwirNodeId` remains `ExactPublished`, while a conflicting hint is `Unmapped` and cannot be selected as an exact row. UIv2 pure smoke **1,113 checks**; dispatch-v7 ConsumerE2E **21/21**. The real current manifest was also replayed through `StudioWorkspaceLoader` and `TraceabilityProjector`: **8,679** map rows, **8,679 ExactPublished**, 240 graph-only unmapped, 0 ambiguous; captured-source links remain `Unmapped`, RTL endpoint rows **0**. Its 8,518 non-empty `hwirNodeId` values all match their graph IDs; 161 rows omit that optional hint. Isolated Release x64 build passed **0 errors / 63 existing warnings**. Core and HardwareBridge remained read-only; no EDA ran. This is SourceMap-to-HWIR endpoint consistency, not source-byte provenance or Source→RTL lineage.
## F12 exact-origin artifact-ID collision gate · 2026-11-25

`ExactSourceTargets` checked the SourceMap ID only against entries of `SourceMap` kind. A same-ID inspection or manifest entry under another kind could therefore leave the resolver with one filtered SourceMap while the artifact ID itself was ambiguous. F12 now requires both graph and SourceMap IDs to be unique across the entire accepted inspection inventory and manifest, each inspection to be exactly the manifest member, and SHA/length integrity to match the captured graph identity.

UIv2 pure contract smoke passed **1,111 checks**, including cross-kind same-ID negatives in both `session.Artifacts` and `Project.Artifacts` for graph and SourceMap. Dispatch-v7 ConsumerE2E passed **21/21** on manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`; isolated Release x64 application build passed **0 errors / 63 warnings**. The guard establishes exact navigation origins only; current Core still does not bind SourceMap to captured source artifact bytes or exact RTL endpoints.
## Shared HWIR capture membership gate · 2026-11-25

Follow-up to the F12 collision fix: `HwirGraphCapture` is shared by the HWIR workspace, comparison, analytics and traceability, but previously selected one inspected row by ID/kind without validating that it was the one exact manifest member. It now requires one inspection for the selected ID across all kinds, one exact matching manifest entry, expected graph artifact kind, and declared SHA/size equality with captured bytes. F12 repeats this invariant for both graph and SourceMap before navigation.

UIv2 pure smoke passed **1,112 checks**, including orphan graph reference and same-ID/different-kind collisions independently in the inspection inventory and manifest. Dispatch-v7 ConsumerE2E passed **21/21**; isolated Release x64 UIv2 build passed **0 errors / 63 warnings**. The change secures artifact origin only; SourceMap v1 still provides neither captured-source byte binding nor exact RTL endpoints.
