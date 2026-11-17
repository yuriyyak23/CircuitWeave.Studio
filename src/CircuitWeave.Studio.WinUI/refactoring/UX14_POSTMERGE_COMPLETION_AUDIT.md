# UX14 post-merge completeness and correctness audit — 2026-11-15

**Scope**: `src/CircuitWeave.Studio.WinUI/**` only. **Status**: bounded corrections in a separate draft PR; not full native Windows acceptance. **Initial audit base**: `CircuitWeave.Studio/master` `ddbcb93bd3777a05c479cff96f1c7abbf34de625`. Original UX14 PR [#15](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/15) merged at 2026-11-15 00:42 UTC. All 20 original task checkboxes remain open pending real Windows acceptance.

## Audited normative inputs and related current features

- `refactoring/UX14-accessibility.md`, `README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`, original `UX14_IMPLEMENTATION_REPORT.md`.
- Current WinUI `StudioWorkbench`, `Ux14Interaction`, `Ux14PalettePanel`, `Ux14Smoke`, `WorkbenchNavigationSurface` (UX02), `EngineeringShell` (UX01), `TraceabilityProjection` / `TraceabilityExplorer` (UX06), `WorkbenchContent`, `WaveformTimelinePanel`, and source/RTL viewer contracts.
- Validated from repository source that incoming phases changed navigation and shell after original UX14 implementation; no Windows CI run is available from the GitHub Actions results retrieved. Original UX14 smoke existed but its presence is not execution evidence.

## Post-merge defects and actual corrections

| Finding | Impact | Correction |
|---|---|---|
| Keyboard `OnPreviewKeyDown` was attached **only to legacy Grid**, while UX01 shell is enabled by default | Ctrl+P, Ctrl+Shift+P, Ctrl+F, Ctrl+Tab, F12, Alt+Left/Right and Escape were not routed from the main default shell | One shared `HandleWorkbenchShortcut` attached to both actual Reactor return paths; no I/O in Render |
| UX02 `WorkbenchDocuments` owns real open documents/history, while legacy UX14 shortcuts checked `WorkbenchNavigation.Tabs` / `Ux14History` **before** delegating | Keyboard tab cycling and history were incorrectly suppressed on active UX02 documents | `Ux14ShortcutPolicy` selects actual owner; Ctrl+Tab uses document tab count and Alt+Left/Right uses UX02 back/forward destination; old bounded revision-safe routing stays for legacy |
| New UX05 read-only code viewer ignored UX14 monospace font and size preferences | Changing shell typography did not affect the default code viewer or its comparison pane | Pass allowlisted font/size through `WorkbenchContent → CodeWorkbench → CodeDocumentView → CodeLineView`; preserve local +/- size controls and decoded text identity |
| Pre-existing unmatched closing parenthesis at end of `TraceabilityExplorer.Render()` | Static delimiter analysis identified malformed view expression in a file required by the exact F12 path | Remove only the extra `)`; re-check balanced delimiters (not a substitute for C# compiler) |
| Duplicate consecutive `if (ux01Shell)` returns in `StudioWorkbench` | Dead code with obsolete `EngineeringShellProps` argument set, confusing which surface receives keyboard events and risking compilation | Remove unreachable duplicate; retain existing active UX01/UX02 content and legacy fallback |
| Original F12 always blocked despite an admitted exact source-map projection | Known, unique, digest-pinned source definitions could not be reached from keyboard | `Ux14ExactDefinition.Resolve` requires current project/snapshot, single accepted map digest, exactly one `ExactPublished` mapping and positive source line; F12 opens current read-only Traceability details; missing/ambiguous/stale/mismatched data remains blocked |
| Native UX02 and UX01 activity bar retained English shell labels when Russian selected; new UX06/UX10/UX17 panels absent from UX14 shell map | Inconsistent RU/EN navigation and Narrator name in the default shell | Pass `russian` to UX02 and UX01; localize visible view/activity labels while preserving stable English IDs/tags and engineering data bytes |
| Post-merge keyboard scenarios were absent in UX14 smoke | Regression not recognized by pure tests | Add UX02-vs-legacy history/tab policy scenarios and fail-closed F12 null-data checks |

All changes are Reactors/WinUI-local presentation and input routing. Opening a view or F12 never starts an EDA process, changes tool approval, invents relations or grants independent verification authority. The UI's exact published source location is **STRUCTURAL ONLY**, not formal/RTL equivalence.

## Exact 20-ID status matrix

**Interpretation**: `implemented*` = code implemented, **Windows GUI and build still NotRun**. `partial` = incomplete coverage or unverified native lifecycle. `blocked` = full acceptance needs Windows or exact upstream data. Every row lists a code evidence / test target and remaining gate.

| ID | Status | Implementation / evidence, remaining test |
|---|---|---|
| UX-243 | implemented* | `Ux14Keyboard.Resolve`, Help shortcut guide; local smoke source; Windows keyboard NotRun |
| UX-244 | implemented* | Ctrl+P known views, explicit OS file picker only; no arbitrary file search; picker GUI NotRun |
| UX-245 | implemented* | Ctrl+Shift+P localized allowlisted UI-only palette; focus/commands GUI NotRun |
| UX-246 | partial | Ctrl+F selected graph panel search works in Architecture/HWIR; generic per-active-view focus for UX05/UX07/UX09 incomplete |
| UX-247 | implemented* | **Fixed** shared default shell handler + UX02 MRU tab owner; smoke cases added, WinUI GUI NotRun |
| UX-248 | partial | **Improved** accepted current exact source-map location route to Traceability; missing/ambiguous/stale/duplicate/not-lineated refs stay Blocked. Exact RTL/physical jump unavailable |
| UX-249 | implemented* | **Fixed** UX02 history ownership and legacy revision-scoped fallback; smoke source, GUI NotRun |
| UX-250 | partial | Escape transient panel / `WorkbenchLoadGate` cancel; native nested dialogs and all popups not yet tested |
| UX-251 | partial | UX01 ActivityBar/Explorer/Document/Inspector/bottom, UX02 native tabs; no measured keyboard focus sequence or all-pane focus return |
| UX-252 | partial | Existing node/edge/signal/status spoken labels; exact source row can be exposed, evidence/physical UIA coverage not audited in Windows |
| UX-253 | partial | New/updated shell controls and UX02 navigation have UIA names; complete accessibility tree audit NotRun |
| UX-254 | partial | Distinct textual NonVerified trust states and source availability; all tool/physical widgets not manually validated |
| UX-255 | partial | OS theme resources and no forced Import Wizard light; Windows High Contrast contrast measurement NotRun |
| UX-256 | blocked | 100/125/150/200% DPI layout testing requires Windows GUI; NotRun |
| UX-257 | partial | Existing 40-DIP shell touch targets and code text scaling, WinUI larger OS text/hit-target checks NotRun |
| UX-258 | partial | **Improved** native UX01/UX02 bilingual view/activity labels and UX06/UX10/UX17 names; remaining child/tool panels intentionally untranslated, source/evidence content unaffected |
| UX-259 | partial | Existing distinct bilingual Blocked/NotRun/Unqualified/Stale semantics; integrated Narrator pronunciation and all views NotRun |
| UX-260 | partial | Existing bounded allowlisted code font/size for RTL/MLIR; remaining code/IDs viewer integration incomplete |
| UX-261 | partial | Existing keyboard graph selection and VCD signal row selection; full graph/waveform/physical spatial UX NotRun/incomplete |
| UX-262 | partial | Existing UI Reduce Motion preference suppresses indeterminate loading spinner; automatic OS animations policy subscription and QA NotRun |

## Reproducible checks

**Environment:** this conversation's container is Linux x86-64, with `git` but **without `dotnet`, `msbuild`, `mono`, Windows runtime or Narrator**. GitHub private repository is accessible through the connected GitHub tool; local unauthenticated git network is unavailable. Therefore no claim of compiled executable, QA screenshots, native UI Automation success, DPI measurements or running the added smoke checks.

| Check | Invocation | Result |
|---|---|---|
| Repository diff against accepted baseline | GitHub compare branch against master; verify every filename starts `src/CircuitWeave.Studio.WinUI/` | PASS (connector scope inspection) |
| Static delimiter/lexical balance of 10 changed C# files | In-session structural scanner; braces/parentheses/brackets and basic string/comment pairing | **PASS** (structural only, not C# compilation) |
| Windows Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** (Windows/.NET11 host missing) |
| UX14 smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux14-self-test` | **NotRun** |
| Existing UX00/01/02 and Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` and current WinUI self-test switches | **NotRun** |
| Keyboard-only | Open → Explore → Select → Inspect → Alt+Left/Right, Ctrl+P, Ctrl+Shift+P, Ctrl+Tab, Ctrl+F, F12, Escape, UX01/legacy/UX02 on/off, native focus/pickers | **NotRun** |
| Narrator/UIA | Full UIA tree & role/name/readonly, keyboard selection, separate Blocked/NotRun/Unqualified/Stale, missing source and scope | **NotRun** |
| Windows themes/DPI | System/Light/Dark/High Contrast, DPI 100/125/150/200%, larger fonts, touch-target rectangles; capture screenshots only when real | **NotRun** |
| Snapshot negative cases | NoProject, missing map digest, duplicate/ambiguous relation, foreign digest, stale warning, no line, corrupt/refused candidate preserving previous revision, large 10k | **NotRun** |
| Performance and security | p95/realized controls/RSS; open tools/verification/waveforms/physical without native launch; preserve X/Z, no status promotion | **NotRun** |

## Regression risks and manual QA before merge

1. This is a **draft**, do not merge on the strength of source inspection alone. Verify the exact pinned Reactor preview.18 API for root `OnPreviewKeyDown` on default EngineeringShell, the .NET 11 WinUI Release build and behavior of child `NavigationView` preview handlers.
2. Assert Ctrl+Tab switches UX02 MRU when `WorkbenchNavigation.Tabs` contains only Architecture, and that empty UX02 history is not accidentally populated from legacy history.
3. Assert F12 is **only** enabled for a unique current admitted source-map row and positive source line. Confirm the Traceability detail selects the exact row, and the user can view captured text when available. Reject stale/foreign digest/duplicate/missing source, even if names match. Never label this path Verified.
4. Test RU/EN changes only displayed shell labels, not `WorkbenchDocumentKey`, identifiers, parsed data, tool receipts or file/export bytes; ensure ActivityBar and native view selection still route to stable English tags.
5. Keyboard accessibility across UX01 focus and compact shell, UX02 TabView/NavigationView and UX03 Explorer; confirm no focus trap and usable UIA names.
6. Complete remaining UX14 checklist after native Windows acceptance, not by checking all boxes in Markdown without evidence.

## Rollback

Keep current default UX01/UX02/UX03 content and legacy Workbench fallback. If this draft fails QA, close it without merge. If later merged and a regression appears, revert only its commits; do not roll back unrelated UX phases. No change to Contracts, Model, Integration, ToolProviders, producer, tool pins/consent, source execution block, published schemas, immutable HDL/HWIR/RTL/evidence or physical mapping. Preferences, snapshot identities and accepted `WorkbenchLoadGate` are not changed by this PR.
