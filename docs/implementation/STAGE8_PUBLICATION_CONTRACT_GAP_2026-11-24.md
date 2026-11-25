# Stage 8 publication contract gap · 2026-11-24

## Current source-rich Core consumer replay · 2026-11-24 (latest workspace state)

Read-only Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` has 78 dirty paths; HardwareBridge HEAD `2be1784125193911ea635cbf4ce0661b0b4a4bda` has 25 dirty paths in its allowed subtree. Studio did not modify either producer tree. Core `assist-reservation-v2/studio.project.json` SHA-256 `1EE5A059D1476F9DB23798044F31E88726A1A5CADB33AD321ADB3A5E464AE44C` passed ConsumerE2E **20/20** through `StudioWorkspaceLoader`; it declares captured C# source, partial SourceMap, HWIR, candidate SystemVerilog, testbench and VCD. The SourceMap contains source spans and HWIR node IDs but no `rtlSignal`/RTL endpoint; the manifest has no Bridge provenance, Yosys netlist, constraints, target/PDK, or physical-stage outputs. Dispatch-v7 SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1` passed **21/21** in the same consumer smoke; it includes Bridge provenance but still no RTL/netlist/physical kinds. The current 482-manifest Core inventory parsed without JSON failures and found zero physical-ish artifact kinds. No EDA process ran. These are publication admission results, not semantic Source↔RTL lineage or physical execution evidence.

The same v2 publication was opened with `--project` in a separate Release x64 UIv2 instance. Native UI Automation reported the matching `HybridCPU Assist reservation… (STRUCTURAL ONLY — NOT VERIFIED)` title and Overview, with read-only accepted-snapshot status and routes to published Source, RTL and VCD. Physical Design was not opened in this UIA pass; its state for v2 is therefore `NotRun` here. No tool action was activated.

The next integration deliverable remains producer-owned: publish exact source/HWIR/RTL artifact IDs and SHA with endpoint mappings, then physical inputs and ordered stage IO lineage in a versioned bounded manifest artifact. Studio must consume it through `StudioWorkspaceLoader`; `Unmapped` remains correct wherever an endpoint is absent or ambiguous. Stage 8 execution additionally awaits pinned qualified physical runtime/PDK and the reviewed isolated cancellable broker.

## Current inventory replay · 2026-11-24

On the current read-only Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75`, re-parsed all 482 `studio.project.json` files and counted artifact kinds. No manifest reference has a physical, netlist, constraint, placement, routing, timing, SDC, LEF or DEF kind. The newest dispatch-v7 manifest remains SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1` with eight source/HWIR/graph/provenance roles. Studio ConsumerE2E against that exact path passed **21/21**; the loader admitted exact IDs/SHA/lengths and projections retained RTL candidate/unqualified semantics, Physical `NotAssessed`, and no execution/evidence promotion. HardwareBridge HEAD `2be1784125193911ea635cbf4ce0661b0b4a4bda` was unchanged and read-only. This confirms there is no new producer contract for Studio to admit; it does not prove all artifact files are byte-valid outside the consumer replay. No EDA process was launched.

## Current repository evidence

- Studio HEAD: `a05a091196af21a69510dfdf1f1b87f15a571f12`; worktree contains pre-existing local modifications, preserved.
- Core HEAD: `23c01bf5baeb1377a1317e2523a25f96713a1c75`; dirty tree inspected read-only.
- HardwareBridge HEAD: `2be1784125193911ea635cbf4ce0661b0b4a4bda`; dirty tree inspected read-only.
- Core artifact inventory: `rg --files C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts -g studio.project.json` found **482 manifest files**. Parsing their declared artifacts yielded 513 `systemVerilog`, 0 `yosysNetlist`, 0 `verificationReport`, and no dedicated physical/timing/placement/routing report artifact kind. Snapshot copies can repeat projects, so these are artifact occurrences, not unique project counts.
- Latest `hybridcpu-working-scalar-dispatch` publication was rechecked in [Core v7 provenance replay](CORE_BRIDGE_PROVENANCE_V7_2026-11-24.md): it has captured C# source and HWIR but no RTL or physical artifact. SourceMap lacks an exact RTL endpoint; bridge sidecar's HWIR digest is not the manifest HWIR artifact digest. Source↔HWIR↔RTL remains `Unmapped`.

## What the Core physical types mean

`Ice40RawReportImporter` (`cw.int15.raw-output.v1`) accepts only a caller-supplied three-role bundle (`nextpnr-report`, `placed-asc`, `synth-netlist`) after comparing it with an already pinned preflight. It returns `ReportOnly`; it does not invoke Yosys/nextpnr or authenticate the invocation.

`Sky130HdStageReceiptInspector` (`cw.int16.sky130hd.stage-chain.v1`) checks twelve ordered roles: synth, floorplan, place, CTS, route, extract, setup STA, hold STA, DRC, LVS, area, and power. Its audit DTOs and stage digests are caller supplied and explicitly forgeable; its result is not independent physical evidence or signoff. The synthetic 57 + 24 contract checks do not constitute a native run or a Studio publication.

## Studio admission unlock

Do not parse these Core DTOs out of unreferenced files. To enable an end-to-end published Stage 8 view through `StudioWorkspaceLoader`, Core must publish a versioned bounded index as a manifest-bound artifact. Minimum fields for Studio review:

1. Exact producer revision, publication/snapshot ID and stable run ID.
2. Accepted RTL artifact ID/SHA/length and the exact endpoint/lineage back to Source and HWIR artifact IDs/SHA, with digest domain stated. Missing or ambiguous edges remain `Unmapped`.
3. Exact input and output artifact IDs, roles, SHA-256 and sizes for each ordered physical step; stage input digests must equal prior outputs or pinned initial inputs.
4. Independently selected target and design scope: ASIC/FPGA, top, part/device, constraints, PDK/device DB, corners and units, each with exact artifact identity and version/digest.
5. Per-stage tool ID, version, executable/runtime identity, invocation identity, exit status and bounded output artifact references, with separate producer execution claim and trust classification.
6. Explicit incomplete/failed/cancelled states. Raw importer or stage receipt presence cannot become `Verified` or signoff; independent verifier evidence remains a separate axis.

Studio then admits only the outer manifest artifacts through the existing loader, validates bounded schema and cross-artifact references against the inspected session, and presents candidate observations. It must not deserialize raw `argv` or process capture as compiler provenance, nor elevate producer claims to hardware evidence.

Separately, physical execution needs an approved isolated host with pinned tool/runtime/PDK, immutable staged inputs, bounded outputs/resources and cancellation owned by the existing broker. Current WSL/bwrap observations are capability probes only; no Stage 8 action is enabled. **Current physical execution and native acceptance: `NotRun`.**

## Native UIv2 Stage 8 publication display · 2026-11-24

Opened the current Core dispatch v7 manifest (SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`) in the isolated Release x64 UIv2 apphost. The Physical Design tab displayed `Synthesis netlist: Absent`, `Constraints / SDC: Unknown`, `Libraries / corners: Unknown`, `Physical reports: NotSupported`, and `Signoff evidence: NotSupported`; the status line showed no admitted physical report or independent physical evidence. The page stated that it has structural data only and no EDA auto-launch. Passive navigation exposed no Stage 8 run action; no EDA process was launched.

This verifies publication opening and fail-closed Stage 8 rendering for this exact manifest. It does not verify keyboard/focus, UIA/Narrator, High Contrast, DPI, reload/cancel, or any EDA execution; those scenarios remain `NotRun`. Stage 8 unlock is unchanged: Core must publish a bounded manifest-bound contract with exact RTL/netlist/target/constraints/technology IDs and hashes, producer revision/run ID, ordered IO lineage and tool identities; deployment must supply a pinned qualified runtime/PDK and the reviewed isolated cancellable broker. Until then reports remain unavailable and signoff `NotRun`.

## Cross-publication Source → RTL → VCD consumer replay · 2026-11-24

Studio dirty HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12`; Core `23c01bf5baeb1377a1317e2523a25f96713a1c75` and HardwareBridge `2be1784125193911ea635cbf4ce0661b0b4a4bda` were inspected read-only and remain dirty. Core `assist-reservation-v1/studio.project.json` SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC` declares captured C# source bytes, HWIR, candidate SystemVerilog, testbench and VCD. Generic ConsumerE2E through `StudioWorkspaceLoader` passed 20/20 after the smoke was generalized; the same run passed for current dispatch v7 (20/20). A raw `divideword-pe-oracle` receipt remained rejected (3/3) with no session or stage projection.

The first assist-reservation ConsumerE2E attempt exposed a test-only defect: the generic publication case asserted dispatch-v7-specific producer counts. The smoke now checks the cross-publication contract instead: captured source remains incomplete/unqualified, optional producer counters are absent or nonnegative, and no source-reachability result is asserted without its separate summary. Product admission behavior was not weakened.

The exact assist-reservation publication was opened in the isolated Release x64 UIv2 apphost. Native Source Workspace displayed captured `MicroOpScheduler.Assist.cs` (read-only accepted bytes); RTL opened as `Candidate · Unqualified · proof NotRun`; Simulation opened its published VCD as raw ticks 0–11 with no timescale and independent verification `NotRun`. Physical Design correctly reported no netlist (`Absent`), no admitted SDC/target or libraries/corners (`Unknown`), physical reports/signoff (`NotSupported`), no pinned OpenROAD/OpenSTA/nextpnr, and no launch action. UI navigation launched no EDA process.

Regression commands on this dirty Studio tree: UIv2 pure smoke **1,072**; ToolProviders/S17 **299** (Icarus and nextpnr symlink-negative cases skipped because host privilege is unavailable); EXT13 Physical **45/45**; ConsumerE2E assist-reservation **20/20**, dispatch-v7 **20/20**, raw receipt refusal **3/3**. ToolProviders and EXT13 use fake-runner/contract checks here; no EDA binary ran. This turn did not run a Release build. The observed native scenario verifies publication viewing only, not keyboard/focus, UIA/Narrator, High Contrast, DPI, source-to-RTL endpoint lineage, or hardware evidence.

Stage 8 remains blocked on Core's versioned bounded manifest-bound physical export (exact RTL/netlist/constraints/technology IDs and hashes, selected endpoints, revision/run ID and ordered IO lineage) plus a pinned qualified target runtime/PDK and reviewed isolated cancellable broker. No Core/HWBridge files were changed.

## Physical execution dependency replay · 2026-11-24

The latest read-only Core owner note `docs/implementation/CW_INT16_Sky130HD.md` labels the durable S9 publisher, native flow and ASIC signoff blocked. `cw.int16.sky130hd.stage-chain.v1` is a data-only inspector for caller-provided reports; it is not execution authentication or a consumer publication contract. Current Studio ToolProviders/S17 passed **299 assertions** and EXT13 passed **45/45**, with fake-runner coverage only. The active local profile has 10 pins and no nextpnr/OpenROAD/OpenSTA; PATH lookup found none, and no EDA process was present. The exact next unlock remains Core-owned versioned bounded manifest-bound physical publication, then Studio loader admission; execution additionally requires qualified pinned runtime/PDK and the reviewed isolated cancellable broker. Studio and HardwareBridge/Core producer trees were not modified by this checkpoint; Stage 8 run and native physical acceptance are `NotRun`.

## Ambiguous synthesis netlist admission correction · 2026-11-24

`PhysicalWorkspaceProjection` previously marked the netlist prerequisite `Inspected` when it found any individually digest-valid netlist whose ID and SHA were unique among the listed rows. That was too permissive: multiple distinct valid netlists without a target/run reference left the selected physical input ambiguous. The projection now requires exactly one manifest netlist and exact declared/observed ID, size and SHA consistency; multiple or duplicate entries remain `NotSupported` and explicitly call out the missing target/run binding. Synthetic UIv2 PhysicalWorkspace smoke now covers two valid netlists with different SHA values and a duplicate entry. UIv2 pure smoke passed **1,080 checks**; Release x64 build passed **0 errors / 64 warnings**. This only tightens admission and creates no run or physical evidence; current Core dispatch v7 still has no netlist, and Stage 8 remains `NotAssessed`.

## Current loader/reload recheck · 2026-11-24

Core dispatch v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1` passed ConsumerE2E **21/21** through `StudioWorkspaceLoader`, including the Bridge ↔ HWIR digest mismatch assertion. The current manifest still has no RTL, Yosys netlist, SDC/target/library, or physical-stage output. Raw Core Bridge Csc receipt SHA-256 `40433828AB571F70CEF37B76ACA05C3D08B74D1D45D5A4331619A32628D325CB` was rejected by the loader **3/3** with no session/projection. WorkspaceReload smoke passed with exit 0. UIv2 pure smoke **1,080** and Release x64 build **0 errors / 64 warnings** passed on the same dirty Studio source iteration. The app's current Debug window showed fail-closed Physical prerequisites, but did not expose a manifest digest; keyboard focus attribution was inconclusive. No external tool ran.

## Local nextpnr profile generation/revalidation · 2026-11-24

Using the existing verified OSS CAD Suite 2026-11-10 install, the profile generator produced a temporary 11-tool profile. ToolProviders `--validate-profile` passed all executable SHA/native-x64 PE checks and the exact nextpnr runtime/HX8K data pins. nextpnr executable SHA-256: `0D2FCACD8EFDA637DAC782B0B8911415C05B958FF05FD680A87E9122AE21BF09`; composite runtime identity: `4B98291E8C80C97C42CC4936C2EA5F199BA64E73958C11012914EF5CEF2A75C7`; HX8K chipdb/timing identity: `AF734FC993D20C777BE4AF15858DB1176D86707CCD0896B926FE30D780BB0867`. Runtime includes 50 static files and a 10,535-file / 250,381,978-byte Python tree. Startup profile validation took 4,869.1 ms. The temporary profile was removed; the active user profile and all producer trees remain unchanged. No CLI ran. This confirms that an exact local profile candidate can expose only the existing explicit `--version` action after operator profile selection; it is not a physical host, target selection, synthesis, placement/routing or signoff gate.

## Latest Core and Bridge consumer replay · 2026-11-24

The latest Core manifest by file timestamp remains `dispatch-current-core-regenerated-release-20261124-v7/publisher-output/studio.project.json`, SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6B3FDB2A6342DB1`. It contains captured source, HWIR and source-map data but no RTL/netlist/constraints/physical outputs. The exact manifest passed current Studio ConsumerE2E **20/20** through `StudioWorkspaceLoader`, retaining `StructuralOnly`, incomplete/unqualified source admission and physical `NotAssessed`. The Core Bridge Csc candidate receipt SHA-256 `40433828AB571F70CEF37B76ACA05C3D08B74D1D45D5A4331619A32628D325CB` remains outside publication and was rejected **3/3**, without session or execution/evidence/tool projection. Core `23c01bf5baeb1377a1317e2523a25f96713a1c75` and HardwareBridge `2be1784125193911ea635cbf4ce0661b0b4a4bda` were read-only. This confirms there is no current producer artifact against which to implement a Studio physical/provenance consumer; no substitute parser was added.

## Selectable nextpnr profile · 2026-11-24

A separate profile now exists at `%LOCALAPPDATA%\CircuitWeaveStudio\profiles\nextpnr\external-tools.local.json`; passive validation passed for 11/11 tool pins and nextpnr runtime/HX8K inventories in 5,628.5 ms. UIv2 Settings' existing profile picker accepts this filename, but the profile is not auto-selected. The active default profile remains unchanged. This only makes the exact nextpnr identity available for its existing explicit `--version` action after operator selection and approval; it does not enable a physical run. Core manifest-bound physical inputs and the reviewed isolated cancellable host remain missing.

## Producer contract recheck · 2026-11-26

Read-only current producer state: Core HEAD 66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c and HardwareBridge HEAD 8749de2c1c5cefbae82c22ab7d418f57d640bd71; both worktrees clean. Core EXT12 remains a data-only descriptor planner: DescriptorOnlyTargetImplementationProvider returns NotRun / CW-EXT12-NATIVE-RUNNER-NOT-APPROVED, and the report importers accept caller-supplied unauthenticated bytes rather than publishing native stage outputs. No manifest-bound physical netlist, target, constraints, or ordered artifact lineage exists for this Studio sample. No producer repository was changed; the sample's experimental Yosys/nextpnr results remain explicitly separate and lineage stays Unmapped. The next unlock is a Core-owned versioned publication contract with exact IDs, raw SHA domains, endpoints and stage IO lineage; Studio then consumes only through StudioWorkspaceLoader.
