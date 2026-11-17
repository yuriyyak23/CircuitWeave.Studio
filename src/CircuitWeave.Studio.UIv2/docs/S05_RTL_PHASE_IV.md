# S05 — indexed read-only RTL editor, full admitted preview (functional phase IV)

**Scope:** CircuitWeave.Studio / UIv2 only. Base: master 7bcc4c2c6a28d7d10971577e55ea5398980f77c9, 2026-11-17. Previous UIv2 S05 phases I–III were merged (PR #12, PR #22). This phase changes the **RTL code viewer only**; no Core/producer, shared shell or external EDA changes.

**Implementation status:** source changes and synthetic negative smoke added. Windows .NET 11 build/smoke, native UIA/Narrator/High Contrast/DPI, screenshots and p95 benchmark **NotRun** in this authoring environment. The application reportedly launched after the prior merged PR; that does **not** prove the newly proposed changes are tested.

## Actual admitted data and trust boundary

| Owner | Contract / rule |
|---|---|
| Core/CircuitWeave | Producer of actual CIRCT-derived RTL, qualified mapping if one exists, provenance and evidence. None of these is implemented in UIv2. |
| StudioWorkspaceLoader | Accepts studio.project.json, validates path containment, manifest artifact SHA-256 and byte size, captures immutable private bytes and decodes SystemVerilog previews via strict UTF-8. Each preview is bounded to 1 MiB. |
| RtlWorkspaceProjection.From | Requires unique declared artifact ID, admitted inspection, matching actual/declared SHA-256, size, path and unique RtlPreview; rejects replacement-character/NUL text. This is **byte integrity**, not proof. |
| RtlTextProjection (existing phase II) | Immediate bounded prefix of 65,536 UTF-16 units, at most 4,096 display lines, 512 visible units/line, 36/page, 80 prefix search hits. Maintained as fallback. |
| RtlIndexedTextProjection (new phase IV) | Pure index over that **same already admitted string** (no file read), built on worker after selection. Can address up to 1,000,000 captured UTF-16 units, 100,000 indexed lines. Materializes only 36 lines per page, max 512 displayed units per line. |

The loader's 1 MiB limit is a **byte** limit; the new 1,000,000-unit UI cap is a conservative **character** bound. A rejected/oversized real artifact cannot bypass loader restrictions. If data exceed an indexing limit in test-only direct DTOs, the index displays PARTIAL, never a false complete view. UIv2 cannot claim to display original bytes not admitted by the producer/loader.

## UX delta

**Before:** an admitted 150-kB RTL preview had no accessible GoTo, search or lexical marker beyond its first 65,536 characters even though the loader admitted the full preview. All line pages were eagerly made from the short prefix.

**After:** the initial editor opens immediately with the legacy **safe prefix** while the full preview line/offset index is prepared off the UI dispatcher. Once indexed:

- Previous/Next and GoTo operate on **all indexed lines**; Ctrl+G focuses the native line input. The whole admitted preview is not copied into 100k UI controls.
- A user explicitly chooses **Search all** (or Ctrl+Enter). Only then does a cancellable background literal scan cover the indexed admitted preview. Preview-prefix F3 navigation remains available until the full result arrives; after results arrive, F3/Shift+F3 uses exact full-preview line/column hits. The list is capped to 80 hits with a limit indication.
- Navigation to a match beyond visible column 512 shows a 512-unit horizontal **window around the matched column**, with exact line/column and visible starting column. Copy page copies **only current displayed line windows**, with a CANDIDATE/UNQUALIFIED warning, not undisplayed bytes.
- Text markers (up to 64) now search across indexed lines; they remain **lexical-only text hints** and cannot authorize GoTo Definition, RTL symbol hierarchy, typed port, HWIR/source mapping or evidence.
- Session/revision/artifact ID/SHA/view-kind bind the index; query results bind the index and literal query. Stale project, changed identity or user cancellation cannot silently promote data or revive another document's search result.

## Files changed

- New UIv2/Rtl/RtlIndexedTextProjection.cs: sorted line spans in already decoded immutable text, bounded window paging, 80-hit literal scan with cancellation, 64 text markers, exact capture guard.
- UIv2/Views/RtlWorkspacePage.cs: asynchronous index + search lifecycle, prefix fallback, full-preview line/column navigation, native Search all, Ctrl+G/Ctrl+Enter, window-aware copy/status and stale cancellation.
- tests/CircuitWeave.Studio.UIv2.Smoke/RtlS05Smoke.cs: test-only full-index fixtures, >65k late lines/markers, 100k-line cap, long-line match beyond col512, surrogate boundaries, wrong identity/sha/revision/session, cap and cancellation.
- docs/strategy/05-RTL.md and this phase ledger: current implementation vs target and open dependencies.

## State matrix

| Capability | Result | Remaining gate |
|---|---|---|
| RTL preview admitted with unique SHA/size/path | Existing/unchanged | Real manifest negative QA on Windows |
| Full indexed read-only line pages | Implemented in source | Native WinUI build, memory and p95 UI measurements NotRun |
| Full captured-preview literal search | Implemented in source | Search is explicit background action, not RTL semantics; native keyboard QA NotRun |
| 512-character selected-line horizontal context | Implemented in source | UIA/Narrator and horizontal fit NotRun |
| Markers across indexed lines | Implemented in source | Lexical only; no admitted declaration hierarchy |
| Netlist structural bit connectivity | Existing phase III, unchanged | Native perf/UIA and real-firmware data remain NotRun |
| Per-artifact compiler diagnostics with line/column | Blocked upstream | StudioWorkspaceSession currently exposes only unpositioned project diagnostics |
| Qualified RTL ↔ HWIR/source exact cross-probe | Blocked upstream | No producer-owned digest/instance/bit scope with independent qualification |
| Cross-revision artifact-specific tabs and pinned split | Partial, shared shell | UXV2-DOCS separate shared shell PR |
| Verible/Yosys/Slang external execution | Blocked | Isolation, pinned tool hash, one-use explicit host consent and security QA |
| Verification/equivalence and physical design claims | NotRun/Unqualified | Never inferred from accepted text, search, syntax or Yosys structure |

## Negative smoke to execute

A synthetic \`RtlArtifactDocument\` is **test-only**: it is never evidence of RTL compilation or correctness. Smoke checks cover exact identity and stale capture invalidation; invalid digest and replacement character; cancellation at start of build/search; invalid line/query; >65,536-character late module marker and find hit; 512-character clipping and selected-column window; surrogate pair at clipping boundary; 80-hit limit; 1,000,000-character and 100,000-line caps; LF/CRLF final line.

The existing RtlS05Smoke also validates absent RTL, mismatched SHA/size, duplicate preview, netlist TOCTOU and module-local bit isolation. No changes to independent evidence authority.

## Windows 11 x64 acceptance checklist

1. Restore/build the UIv2 solution, run S05/UIv2 and Schematic smoke. Capture exact command, SDK version, exit code and step logs. Do not call unexecuted tests PASS.
2. Open real admitted CIRCT/HybridCPU RTL preview between 65k and 1MiB. Confirm first content visible immediately, indexed status appears, GoTo line beyond the prefix works, and no file/process execution starts on render.
3. Search all a literal only on a late line and on column >512. Verify exact line/column, native focus, Ctrl+F, Ctrl+G, Ctrl+Enter, F3/Shift+F3, copy window and partial/limit indicators; ensure no guessed semantic symbols.
4. Switch project, revision, RTL artifact and stage while indexing/searching. Old index/results/cursor/clipboard controls must not bind to new snapshot; stale warning remains distinct from proof.
5. Exercise malformed UTF-8, NUL/replacement decoder, incorrect size/digest, duplicated previews, no RTL, refused >1MiB preview, 100k test lines, 80+ hits, cancellation and search focus when inspector/problem panes open.
6. Screenshot 1366×768 / 1440×900 at DPI 100/125/150/200, native Light/Dark/High Contrast and Narrator/UIA; record real hardware p95 action latency, UI thread non-blocking and RSS. Record zero unsolicited EDA processes via instrumented process count.

Commands (adjust project-specific solution paths from repository CI before execution):

    dotnet --info
    dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release -p:Platform=x64
    dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
    dotnet run --project tests/CircuitWeave.Studio.Schematic.Smoke -c Release

**Independent evidence status:** NotRun/Unqualified. **Build:** NotRun locally. **Smoke:** NotRun locally. **Windows native QA:** NotRun. **Performance:** NotRun. **No-EDA process instrumentation:** NotRun. Do not mark S05 release-accepted without these gates.

## Next S05 increments after merge

1. Producer-owned typed and versioned SystemVerilog declarations, module/port/signal ranges and exact digest-bound diagnostics before claiming a semantic hierarchy.
2. Stable cross-revision artifact-specific shared TabView and split via UXV2-DOCS, not an S05-only second document manager.
3. Measured native layout/virtualized source lines beyond 1 MiB **only** with a new approved loader/reader budget; do not bypass the strict UTF-8 admitted-preview limit.
4. Approved optional external lint/netlist viewer integration in a separate security-qualified PR, not by direct tool launch from render.
