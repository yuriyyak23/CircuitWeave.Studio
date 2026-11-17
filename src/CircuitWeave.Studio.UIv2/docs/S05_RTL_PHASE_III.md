# S05 — Netlist Connectivity Explorer (functional phase III)

**Implementation ledger; native Windows acceptance NotRun.** Base CircuitWeave.Studio master: e0833c4a69992cad8b5f925e6ab4df22dbbfaace (2026-11-17). Follows merged PR #12 and S05_RTL_PHASE_II.md. Studio UIv2 only; CircuitWeave/Core unchanged.

## Why this increment

Before: the read-only Yosys netlist view listed modules, cells, ports, net names and the first twelve numeric bit IDs, but no action exposed all observed endpoints or alias labels of a selected bit. Engineers could not trace connectivity interactively without manually comparing truncated strings.

After: the native Netlist workspace has a BIT CONNECTIVITY browser. It offers exact module-local numeric ID entry, 32-row indexed paging, selectable bit rows, and real port/cell-pin/net-alias endpoints from the already admitted Yosys JSON. Counts are complete within the existing validated subset, with at most 40 endpoint labels and 20 alias labels displayed per selection. Partial preview is marked explicitly.

## Actual accepted contracts and trust

- StudioWorkspaceLoader remains the exclusive manifest importer with private pinned artifact bytes, declared/actual SHA-256 and size checks. RtlNetlistProjection.InspectAsync already explicitly re-reads the pinned JSON, rejects drift/unsafe paths and invokes the existing bounded YosysNetlistInspector; no tool run.
- The reused DTOs are SchematicSnapshot, SchematicModule, SchematicPort, SchematicCell, SchematicPin, SchematicNet, SchematicBit. NumericId is Yosys module-local, not an RTL source signal, HDL identity, waveform mapping or proof. Constants 0/1/x/z never create numeric rails.
- RtlNetlistConnectivityIndex and RtlModuleBitIndex are pure, no-file-I/O projections built on the same explicit background worker after verified JSON inspection, not inside Render. They refuse duplicate/invalid module IDs or excessive bit references (100,000 contract budget). Indexing is deterministic and module-scoped.
- On an actual user selection, RtlModuleBitIndex.Inspect reuses existing SchematicConnectivityLayout.FindBit, cross-checks counts and returns bounded endpoint/alias previews; the UI request runs via Task.Run and is guarded by current loaded netlist, module ID, bit ID, revision, cancellation and stale state.
- Four axes remain separate: Inspected artifact, Execution NotRun, Evidence Unqualified/NotRun, Tool capability Blocked. Structural topology is NOT accepted RTL equivalence or an independently qualified mapping.

## Changes

- UIv2/Rtl/RtlNetlistConnectivityIndex.cs: sorted per-module bit lookup, count by ports / pins / aliases, direct exact numeric lookup, 32-row pagination and selected bit detail.
- UIv2/Rtl/RtlNetlistProjection.cs: prepare index off-dispatcher as part of explicit accepted netlist inspection.
- UIv2/Views/RtlWorkspacePage.cs: interactive right-side connectivity pane, exact bit input/selection, bounded endpoint inspector, cancellation and identity guards on module/netlist/document switch. Existing Code / Netlist / Diff / Problems / Inspector shell kept intact.
- tests/CircuitWeave.Studio.UIv2.Smoke/RtlS05Smoke.cs: synthetic test-only positive and negative contracts.

## Reuse and ownership

| Existing consumer | Decision | Reason |
|---|---|---|
| SchematicConnectivityLayout.FindBit / FindAliases | **Reuse unchanged** | Exact module-scoped structural port/cell-pin/net alias observations; no EDA |
| YosysFileInspection / YosysNetlistInspector | **Reuse unchanged** | SHA/size/TOCTOU/safe path and bounded write_json validation |
| ToolCenterHostSession / YosysNetlistPanel process UI | **Reject integration** | UIv2 lacks qualified consent/runtime, must not launch tools |
| SystemVerilogCodeView regex matches | **Reject semantic join** | Text names cannot establish accepted RTL↔netlist equivalence |
| Existing UIv2 shell routes | **Preserve unchanged** | No duplicate TabView, source resolver or common shell replacement |

## Functional tasks and statuses

| Task | Status | Note |
|---|---|---|
| Exact Yosys numeric bit index | Implemented, native NotRun | Bounded, off-dispatcher, unique module scope |
| Interactive bit selection / jump | Implemented, native NotRun | Typed numeric ID + 32-bit pages, no cross-stage jumps |
| Endpoints and net alias inspector | Implemented, native NotRun | Existing FindBit consumer, 40 / 20 displayed items max, complete counts |
| Identity/stale/cancellation protection | Implemented, native NotRun | Session reference, revision, module ID, bit ID, cancellation |
| Negative smoke source | Added, execution NotRun | Ambiguous module IDs, same bit number in different modules, missing bits, constants, endpoint/alias truncation, paged navigation, cancellation |
| RTL module/signal typed index and diagnostics | Blocked upstream | No accepted producer-owned exact coordinate contract |
| RTL↔HWIR/source mapping | Blocked | RtlMappingCandidates remains candidate/unqualified |
| Cross-revision TabView pins | Partial, shared UX | One-stage-tab model; no second shell in S05 |
| Verible/Slang/Yosys source execution | Blocked | No approved one-use UIv2 host/security qualification |
| Windows GUI, UIA/Narrator, High Contrast, DPI/perf | NotRun | No Windows 11/WinUI interactive host or .NET 11 SDK |

## Windows operator acceptance checklist

1. Open a real accepted HybridCPU publication. Choose Netlist then explicitly Inspect netlist. Confirm no external processes start.
2. Select a module; choose a numeric bit row or enter an exact numeric ID. Read actual port/cell pin/alias labels and counts; check module scope when changing modules.
3. Inspect a module with over 32 bits, over 40 endpoints and over 20 aliases; verify pagination and explicit bounded preview, with no hidden-content PASS claim.
4. Change project, revision, netlist, or module during an active inspection; stale details must not reappear.
5. Test missing netlist, malformed/changed JSON, wrong SHA/size, duplicate artifact/module identities, invalid UTF-8, missing bit IDs, constants, cancellation and no-EDA-process instrumentation.
6. Record screenshots at 1366x768 / 1440x900, DPI 100/125/150/200, Light/Dark/High Contrast; keyboard/UIA/Narrator, p95, UI thread latency and memory on real accepted files.

### Reproduce on Windows 11 x64

    dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
    dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
    dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
    dotnet run --project tests/CircuitWeave.Studio.Schematic.Smoke -c Release

**Evidence:** static source audit completed; Windows Build NotRun locally; Smoke NotRun locally; GUI NotRun; Security/source paths reviewed but native no-EDA instrumentation NotRun; independent verification NotRun/Unqualified. Test fixtures do not represent built or verified hardware. A CI failure without logs has Unknown root cause.

## Open gaps / next increment

Scalable indexed native RTL text paging beyond current 65,536-unit captured prefix; synchronized text/gutter and actual editor performance measurements; producer-owned exact diagnostic spans and qualified RTL-HWIR-source relation; shared artifact-specific TabView across accepted revisions; optional native connectivity canvas only after measurement/QA. Do not infer circuit equivalence from an inspected netlist.
