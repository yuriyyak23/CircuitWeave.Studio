# UX05 — implementation evidence, 2026-11-15

**Status: draft implementation; not accepted or Windows-tested.** Normative scope is UX05-source-rtl-viewer.md at master ec37538e9de4d4ad7b784d544adbebc14ca42471. All UX05 roadmap checkboxes remain open until acceptance.

## Baseline

- Master HEAD ec37538e9de4d4ad7b784d544adbebc14ca42471. Scope strictly src/CircuitWeave.Studio.WinUI/**.
- Original SystemVerilogCodeView rendered a single regex-colored RichTextBlock on a truncated string. SelectModule uses unqualified name matching; this code remains as a switchable fallback.
- WorkbenchContent previously showed single RTL text and independent MLIR previews. WorkbenchSidePanels extracts C# excerpts with normalized EOL for display; the new projection uses the original decoded string instead.
- Public upstream data: StudioWorkspaceSession.RtlPreviews, MlirPreviews, CapturedSourceTexts, SourceInventory, Artifacts, Diagnostics, SourceMap. SourceMap mappings publish source points and an optional RTL signal **name**, not a digest-scoped RTL line span. Diagnostics are plain strings without typed source spans.
- Pinned Microsoft.UI.Reactor 0.1.0-preview.18, WindowsAppSDK 2.6.6-experimental, .NET 11/C# 15 retained.
- Available external fixtures: tests/CircuitWeave.Studio.Workbench.Smoke and tests/CircuitWeave.Studio.RtlSource.Smoke; neither modified. GitHub Actions master run listing returned zero runs at baseline inspection (not a CI success).
- Execution environment: Linux x86_64; dotnet, Windows SDK, pwsh, WinUI GUI, Narrator and EDA executables unavailable. Build, test, GUI, DPI, and performance results: **NotRun**.

## Implementation

- Components/CodeViewerModel.cs: pure bounded decoded text projection, original decoded CRLF/LF/CR preservation, Unicode/CRLF clipping, local search, lexical headings/folding, artifact identity and source point filtering.
- Components/CodeDocumentView.cs: Reactor native read-only code view; numbered bounded segments, selected line, search match accents, go-to-line, lexical folding, overview, font/spacing, horizontal scroll, explicit clipboard copy of decoded displayed line ranges.
- Components/CodeWorkbench.cs: published C#, RTL and MLIR text selector; side-by-side ordinal line-aligned textual differences, independent identity/digest text, diagnostics with disabled links.
- Components/WorkbenchContent.cs, StudioWorkbench.cs: route existing SystemVerilog tab to UX05, keep original RTL/MLIR viewer behind Legacy fallback, pass accepted SnapshotRevision and High Contrast. WorkbenchLoadGate and watcher/manual load logic unchanged.
- UX05.Smoke/Program.cs and UX05.Smoke.csproj: separate WinUI-local plain .NET 11 smoke that compiles the exact model source without WinUI; app csproj excludes its Program entry point.

Preview bounds: 65,536 UTF-16 units per artifact; 4,096 lines; 2,048 units/visible line; 36 lines/segment; 80 matches; 128-unit query; 64 lexical headings; 96 artifacts; 20 diagnostics; 256 lines per copy. All truncation is explicitly marked; no changes to published file bytes or paths.

## Complete UX-ID matrix

| ID | Status | Evidence / test (all tests NotRun on Linux) |
|---|---|---|
| UX-102 | Implemented in code | CodeLineView separate numbered lines. Mixed EOL model smoke authored. |
| UX-103 | Partial | Local active line / published C# point. No published end span, so no invented active range. GUI NotRun. |
| UX-104 | Implemented in code | CodeDocumentModel.Search with 80 hits maximum and 128-unit query. Smoke authored. |
| UX-105 | Implemented in code | TryGoToLine validates boundaries and numeric input. Smoke authored. |
| UX-106 | Implemented in code | Bounded CodeLineView substring match colored in accent, decoded text unchanged. GUI NotRun. |
| UX-107 | Partial | SV module/function/always lexical folding when closing marker occurs within 512 lines. Not a parser, no general C#/MLIR fold. Smoke authored. |
| UX-108 | Implemented in code | Up to 12 minimap/overview jump stops across captured segments. GUI NotRun. |
| UX-109 | Partial | Up to 64 clearly labeled lexical declarations, not semantic or comprehensive module inventory. Smoke authored. |
| UX-110 | Partial | Exact same-captured-file producer C# declaration line/column point; cross-file Go Definition disabled. Foreign path smoke authored. |
| UX-111 | Implemented in code | Copy displayed decoded selected line range preserves its captured EOL via model; byte/encoding/BOM identity not claimed. Actual clipboard NotRun. |
| UX-112 | Blocked outside WinUI scope | No validated RTL source-location span/digest mapping in public StudioImportedSourceMapping. Go Definition disabled with reason. |
| UX-113 | Implemented in code | Separate MLIR choice from accepted MlirPreviews. Real MLIR GUI NotRun. |
| UX-114 | Partial | Adaptive lexer/plain local toggle; plain forced for High Contrast. HC GUI NotRun. |
| UX-115 | Implemented in code | Monospace 10–23pt and 0/2/4 row spacing. DPI NotRun. |
| UX-116 | Implemented in code | NoWrap RichTextBlock; native ScrollView ContentOrientation.Both and horizontal scroll enabled. GUI NotRun. |
| UX-117 | Partial / blocked links | Published diagnostics string panel, max 20. No exact typed location -> links disabled. Negative UI NotRun. |
| UX-118 | Implemented in code | Side-by-side of two snapshot artifacts, each labeled; ≠ for ordinal displayed line changes only. No semantic equivalence. Paired GUI NotRun. |
| UX-119 | Partial | Artifact path, observed SHA/bytes and manifest-digest flag where available; producer-captured C# remains unqualified. GUI NotRun. |
| UX-120 | Implemented in code | Text and line caps explicitly labeled Truncated/Partial, missing text unavailable, never writes files. Smoke authored. |

**Phase cannot be marked complete** due to partial/blocked tasks UX-103/107/109/110/112/114/117/119 and missing Windows acceptance.

## Required commands (not executed here)

    dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
    dotnet run --project src/CircuitWeave.Studio.WinUI/UX05.Smoke/UX05.Smoke.csproj -c Release
    dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
    dotnet run --project tests/CircuitWeave.Studio.RtlSource.Smoke/CircuitWeave.Studio.RtlSource.Smoke.csproj -c Release

## Unverified manual acceptance

NotRun: real C#/RTL/MLIR project, no project, missing/invalid or partial artifacts, previous stale snapshot, watcher-versus-manual load, identical symbol names with foreign SHA, absence of exact mapping, side-by-side different SHA/snapshots, X/Z/long tabs/indentation and mixed CRLF, search/copy selection, light/dark/high-contrast, keyboard + Narrator, DPI 100–200%, 10/100/884/10k lines, scroll and p95 latency/RSS. No GUI screenshots were captured.

## Security and rollback

No file I/O, Process.Start, tool launch, source execution, LSP auto-start, compiler invocation or evidence promotion in new Render. Clipboard is called only from an explicit click handler; no byte-identical export. The C# source digest is a producer observation rather than a live recheck. Ordinal diff is text presentation, never verification. No cross-artifact relation from similar names, unqualified nodes, stale digest or RTL signal strings.

Risks until Windows compile/QA: Reactor fluent API compatibility, horizontal scroll layout, native selection EOL behavior (use explicit range-copy for EOL-preserving path), focus/Narrator/high-contrast, performance on large real snapshots. Rollback immediately by choosing Legacy fallback; full rollback by reverting this PR. No persistent format, package, tool security or external project changes.
