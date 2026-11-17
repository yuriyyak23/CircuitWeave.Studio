# S05 — RTL editor / netlist / textual diff (functional phase II)

**Status: implementation proposed; Windows native acceptance NOT RUN.** Baseline master observed 2026-11-17: ee0f999c6f9a449fb2e30d9985c6a9fd9a938757. Studio only; Core untouched. This file supplements the original S05_RTL_IMPLEMENTATION.md and strategy/05-RTL.md.

## A. Actual accepted contracts and trust boundaries (sequential audit, no agent delegation available)

- Integration/StudioWorkspaceSession.cs: Project (projectId, artifact manifest), Artifacts (StudioArtifactInspection with private pinned AbsolutePath, actual SHA/size and digest-presence), RtlPreviews (artifactId/path/SHA/size/strict UTF-8 decoded text/refusal reason), RtlText, RtlArtifactPath, Diagnostics (project-wide strings), RtlMappingCandidates, SourceMap and Graph. No typed RTL module/port/signal coordinates or digest-bound RTL diagnostic coordinates.
- Integration/WorkspaceReload/StudioWorkspaceLoader.cs: copy-before-parse into private pinned workspace storage; SHA/size/path checks; strict UTF-8 decode for up to eight SystemVerilog artifacts, at most 1,000,000 bytes each. Legacy RtlText uses replacement fallback and is not the exact display source.
- UIv2/Rtl/RtlWorkspaceProjection.cs: unique ID/manifest/inspection/preview, exact pinned path, declared-vs-observed SHA and size, invalid/binary refusal. Bounded text capture: 65,536 UTF-16 units, 4,096 lines, 512 visible units/line, 36 lines/page, 80 search hits.
- Schematic/YosysNetlistInspector.cs and Schematic/External/YosysFileInspection.cs: existing bounded read-only Yosys write_json subset (4 MiB, 32 modules, bounded cells/bits/edges), safe path, re-read TOCTOU detection, top and connectivity validation. YosysNetlist artifact structural observation is **not** a relation to selected RTL or independent verification.
- RtlSource/External/LanguageDiagnosticContracts.cs is a separate external HDL diagnostics API, NOT carried by admitted StudioWorkspaceSession with a trustworthy document digest/version/line/column binding.
- RtlMappingCandidates comes from candidate sidecars. It is UNQUALIFIED: never enable exact S01/S03 cross-probe by matching a module name, artifact name or path.

Four axes stay separate: Artifact Inspected, Execution NotRun, Evidence Unqualified/NotRun, Tool capability Blocked. A valid digest is byte integrity only. No tool run or proof is implied.

## B. Legacy reuse matrix (sequential audit)

| Legacy component | Decision | Reason |
|---|---|---|
| WinUI/Components/CodeViewerModel.cs | Adapt pure bounded segmented projection | Local text search/selection bounds; no HDL semantic authority |
| WinUI/Components/CodeDocumentView.cs | Adapt native code-surface idea | Existing button rows and legacy WinUI-specific props cannot be moved blindly |
| WinUI/Components/SystemVerilogCodeView.cs | Reject regex semantic mapping | Name matching is unqualified, may be ambiguous |
| WinUI/Components/ExternalTools/YosysNetlistPanel.cs | Reuse existing Schematic consumer instead | Panel also contains installation/execution controls outside UIv2 scope |
| WinUI/Components/ExternalTools/YosysConnectivityView.cs | Optional future guarded native layout | Existing bounded rails depend on full native perf/UIA review; phase II exposes exact cell/pin/bit data instead |
| WinUI/Components/ExternalTools/ToolCenterHostSession.cs | Block runtime handoff | One-use consent, approved profile/version/hash, source binding and isolation are not connected to UIv2 |

## C. Implemented UI path (sequential UX integration)

- RTL center is star-sized; 168px left accepted-document/lexical text-marker explorer; 205px optional collapsed-by-default provenance Inspector. Bottom Problems is optional, ten producer-reported unpositioned messages/page. No fake compiler error navigation.
- Code mode uses native read-only TextBox for contiguous caret/selection and Ctrl+C, separate line gutter, bounded pages, Find Next/Previous, Ctrl+F focus, F3 / Shift+F3, GoTo and explicit copy-page. Local text markers are marked lexical, not parsed SystemVerilog declarations. No edit/save path.
- Netlist mode offers explicit Inspect of separately accepted YosysNetlist. RtlNetlistProjection only enumerates manifest-bound inspected artifacts; InspectAsync uses existing YosysFileInspection on demand off dispatcher, SHA/size verification, cancellation and exact current session/revision/stale guards. Native view lists modules, ports, nets, cells and selected pin bit connectivity with bounded lists/pages. No synthesis or inferred RTL↔netlist mapping.
- Diff mode accepts distinct digest-identified RtlArtifactDocument instances; bounded deterministic LCS over at most 320 lines per side, non-match for truncated lines, read-only paired text. UIv2 stage shell currently allows selection of **two current-session artifacts**. The pure component is capable of comparing independently supplied accepted revisions; shell cross-revision document pins require a separate shared UI workstream.
- No tool launch, source/HWIR jump or independent proof path added.

**Before/after planned layout:** previous 195px Explorer + 205px always-visible Inspector plus clickable code-row buttons; new 168px Explorer + star center containing selectable text/netlist/diff and optional 205px Inspector. Actual usable editor area and focus require a Windows screenshot, not an inferred pixel-performance PASS.

## D. Task-by-task ledger

| Priority | Status | Source evidence or upstream blocker |
|---|---|---|
| 1. Accepted RTL/netlist and trust inventory | Completed source audit | Session/loader/Schematic/public schema inspected |
| 2. Native editor and shortcuts | Partial | Native selectable read-only bounded text/Find/GoTo/clipboard; long-document virtualization and Windows native acceptance NotRun |
| 3. RTL module/port/signal hierarchy | Blocked / Partial | Explicit lexical markers only; needs typed producer coordinates |
| 4. Problems and exact compiler coordinates | Partial | Paged producer diagnostics displayed, navigation blocked absent bound coordinates |
| 5. Accepted netlist connectivity | Implemented; GUI NotRun | Existing bounded Yosys reader reused; read-only modules/ports/cells/pins/nets |
| 6. Two-version immutable diff | Partial | Independent exact DTO and same-session picker; shared shell cross-revision pinning missing |
| 7. Exact S05→S03/S01 probe | Blocked | Only candidate mappings in session, no bidirectional qualified digest/scope |
| 8. Verible handoff | Blocked | No approved UIv2 one-use host consent/session/runtime binding; Slang/Yosys source execution prohibited |
| 9. Content-first layout | Implemented; GUI NotRun | Central star sizing, default collapsed Inspector/Problems |
| 10. Negative QA | Partial / NotRun | Added smoke fixtures; native UIA/High Contrast/DPI/benchmarks and real HybridCPU GUI NotRun |

## E. Producer dependency proposal (separate repository and review)

Propose a versioned producer-owned rtl-index schema, declared as a SHA/length-bound artifact in studio.project.json. Exact identity and coordinates must be a contract, not UIv2 regex parsing. Suggested typed DTOs:

- RtlIndexScope(projectId, snapshotDigest, rtlArtifactId, rtlSha256, rtlSize, toolchainDigest?)
- RtlDeclaration(id, parentId?, kind, rtlArtifactId, startLine, startUtf16Column, endLine, endUtf16Column, instancePath?, width?, bitSlice?)
- RtlDiagnostic(id, severity, code, text, rtlArtifactId, rtlSha256, range, origin, toolProfileDigest?, reportVersion?)
- QualifiedRtlCrossProbe(rtlScope, rtlDeclarationId, hwirSnapshotDigest, hwirNodeId, sourceIdentityDigest, sourceRange?, instancePath, bitSlice?, relationEvidenceDigest, qualifierIdentity)

Producer/consumer tests must refuse unsupported schema, duplicate/missing IDs, wrong artifact SHA/size, empty or out-of-range coordinates, invalid UTF-8 and bit slices, stale revision, same-name candidates/ambiguous targets, and missing independent qualifier. Renaming rtl-mapping-candidate.json is not evidence.

## F. Security, QA and operator checks

No render, tab selection, project open, diff, or passive preview launches external EDA. Netlist Inspect performs only a bounded read of loader-pinned admitted JSON. External Verible, Slang, Yosys source execution remain Blocked. Syntax success/parsed netlist does not confer Verified.

Negative smoke source includes: invalid UTF-8/replacement decode, oversized RTL and hidden bytes, ambiguous preview, wrong digest/size, missing digest, lexical markers bound, distinct same-name document digests, stale revision, partial diff, mismatched/ambiguous netlist artifact, changed JSON, cancel and session epoch. Fixtures are **test-only**, not hardware proof.

Required Windows operator acceptance, all currently NOT RUN:
1. Load real HybridCPU publication, inspect actual accepted RTL, select/copy contiguous text, Ctrl+F, F3/Shift+F3, GoTo and page navigation.
2. Inspect real accepted Yosys netlist; confirm module top and known pin/bit relationships, with zero spawned EDA processes. Missing/invalid artifact must be NotRun/Blocked.
3. Compare two accepted RTL documents; check identical filename but different digest, revisions and stale document preservation. Cross-revision shell remains a known blocker.
4. Keyboard/UIA/Narrator, High Contrast, Light/Dark, 1366×768 and 1440×900 at 100/125/150/200% DPI; take before/after screenshots.
5. Record host identity, measured action p95, UI thread responsiveness and RSS on large RTL/netlist fixtures. Do not infer a performance PASS.

## G. Build / Smoke / Windows GUI / Tool / Evidence / open gaps

- Build: **NotRun locally**; no .NET 11 / Windows WinUI SDK in this execution environment.
- Smoke: **NotRun locally**; source tests added but not executed.
- Windows GUI: **NotRun**; screenshot, UIA, Narrator and actual HybridCPU visual tests unavailable.
- Security/Tool: source-only fail-closed path implemented; approved external execution Blocked.
- Evidence: **NotRun / Unqualified**, StructuralOnly for topology. No authority promoted to Verified.
- Open: full long-file virtualization, typed RTL index and exact diagnostic coordinates, independent cross-probe and RTL↔netlist scope, shared shell cross-revision document tab pinning, native GUI QA, measured performance and optional approved tool runtime.

Windows 11 x64 reproduction from repository root:

    dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
    dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
    dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
    dotnet run --project tests/CircuitWeave.Studio.Schematic.Smoke -c Release

Do not merge automatically until build/smoke/native acceptance is reviewed. A workflow failed without job-step logs has unknown root cause, not a compiler diagnostic.
