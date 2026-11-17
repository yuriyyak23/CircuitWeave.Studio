# UX14 implementation evidence — bounded WinUI-only draft

> **Baseline:** `master` at `ec37538e9de4d4ad7b784d544adbebc14ca42471` (2026-11-15).
> **Scope:** only `src/CircuitWeave.Studio.WinUI/**`. **Captured baseline:** same SHA before the concurrent UX00/UX01 changes. **Later reconciled:** master `6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c` by explicit merge commit, preserving both phases. **State:** incomplete implementation draft, **not** a UX14 acceptance sign-off.
> Source-of-truth specification: [UX14-accessibility.md](UX14-accessibility.md). Also inspected README, ARCHITECTURE_GUARDS, DEPENDENCY_GATES, BASELINE_PROBLEMS and AUDIT_2026-11-15 at baseline.
> The 20 task checkboxes in that normative document remain unchecked until each acceptance gate is actually met.

## Architecture diff

- Pure WinUI-only `Accessibility/Ux14Interaction.cs`: keyboard chord map, bounded per-`SnapshotRevision` UI history, fixed RU/EN *shell identifiers only*, and spoken trust meanings.
- Reactor `Ux14PalettePanel`: native focus and text box, bounded accepted-graph node search (maximum 40 per view), explicit native project picker, and known-view navigation. No arbitrary disk search, run command, source execution or new authority.
- Scoped `StudioWorkbench` shell integration: PreviewKeyDown, Ctrl+P, Ctrl+Shift+P, Ctrl+F, Ctrl+Tab, F12 **blocked without exact navigable declaration**, Alt+Left/Right, Escape. New state does not alter `WorkbenchLoadGate`, watcher arbitration, accepted snapshot, producer bytes, provenance, or ToolProvider consent. Old workbench remains default content/fallback.
- Existing `WorkbenchTabs` RU/EN visible/spoken view names; signal and edge UIA descriptions; glyphs hidden when semantic status text already carries full spoken meaning. Bilingual descriptions distinguish Blocked, NotRun, Unqualified and Stale.
- High Contrast improvement: remove Import Wizard's forced Light theme; shell uses native brushes. Root chrome rows use auto height; visible new buttons use minimum 40 px.
- UI-only appearance preference: allowlisted `Cascadia Mono`, `Consolas`, `Courier New`, bounded 12–24 DIP and Reduce Motion preference; existing v1 JSON remains readable. Only decoded RTL/MLIR rich-text preview currently applies font preferences; immutable content and data identities unchanged. No optional new animations are created.

## Exact UX-ID coverage

Here `implemented` means a code path was written, **not** Windows-verified. `partial` means the code path or coverage is incomplete. `blocked` means an external prerequisite or incompatible current exact identity prevents safe behavior. **No tests have been executed** on a Windows/.NET 11 host.

| ID | Code status | Evidence / test target |
|---|---|---|
| UX-243 | implemented (unverified) | Keyboard map and Help panel, `Ux14Keyboard.Resolve`; `--ux14-self-test` NotRun |
| UX-244 | implemented (unverified) | Ctrl+P opens known view picker or explicit `StudioFilePicker.PickProjectAsync`, never filesystem scan; keyboard GUI NotRun |
| UX-245 | implemented (unverified) | Ctrl+Shift+P opens a localized, searchable, allowlisted UI-only command palette; GUI NotRun |
| UX-246 | partial | Ctrl+F filters accepted Architecture/HWIR Graph node identities, other views report Unsupported and retain existing per-view search; GUI NotRun |
| UX-247 | implemented (unverified) | Ctrl+Tab cycles `navigation.Tabs`; smoke and GUI NotRun |
| UX-248 | blocked | F12 explicitly refuses unless an exact destination is validated. Existing UI does not expose a safe complete Go-to-Definition view target; no name-based inference |
| UX-249 | implemented (unverified) | Alt+Left/Right bounded Back/Forward per `SnapshotRevision`; smoke and GUI NotRun |
| UX-250 | partial | Escape closes shell transient or cancels `WorkbenchLoadGate` load; third-party/picker and all nested panels not audited; GUI NotRun |
| UX-251 | partial | Top-level UI tree order toolbar → navigation → explorer → document → inspector → status; focus in transient closes to shell button; no exhaustive focus-order/trap validation or native Windows test |
| UX-252 | partial | Spoken status, graph edge, VCD signal/transition and existing node names; not every tool/native control, graph or physical surface audited; Narrator NotRun |
| UX-253 | partial | AutomationName/HelpText on new panel and shell controls; exhaustive controls/accessibility scan NotRun |
| UX-254 | partial | Bilingual status words alongside glyphs and distinct non-proving meanings; entire legacy app not audited |
| UX-255 | partial | Native theme tokens, forced Light removed from Import Wizard; Windows High Contrast / contrast measurement NotRun |
| UX-256 | blocked | Dynamic shell chrome rows, but 100/125/150/200% Windows DPI GUI validation NotRun |
| UX-257 | partial | 40-px new actions and auto chrome rows, bounded code text size; large-text/hit-target measurement NotRun |
| UX-258 | partial | RU/EN primary toolbar, tab navigation, palette and settings; existing engineering tool panels and remaining shell labels not fully translated; raw content untouched by localization code |
| UX-259 | implemented (unverified) | `StudioStatusSemantics` + `Ux14ShellText.StatusMeaning`, distinct spoken status definitions; Narrator NotRun |
| UX-260 | partial | Persist allowlisted code font/size, apply to RTL and MLIR preview; other ID/code views not covered; GUI NotRun |
| UX-261 | partial | Graph node ComboBox/actions and keyboard-selectable bounded VCD signal rows (Tab/Enter/Space), selection bound to accepted session; no full graph/physical arrow-navigation; GUI NotRun |
| UX-262 | partial | Persist Reduce Motion UI preference; no newly introduced optional animations, but no live OS animation-setting integration or Windows test |

## Test commands and truthful results

Execution environment of this session: **Linux container**, `dotnet` **not installed**, Windows desktop and Narrator unavailable. Therefore no compile, x64 WinUI runtime, GUI, UI Automation tree, DPI matrix, performance baseline, real snapshot click-through, or screenshot was produced.

| Check | Command / procedure | Result |
|---|---|---|
| .NET 11 Windows Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** — Windows SDK/.NET 11 unavailable |
| UX14 local semantics | `dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux14-self-test` | **NotRun** |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| UX00 existing semantics | `dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux00-self-test` | **NotRun** |
| UI keyboard flow | Native Windows: Open Project → Ctrl+P/Explore → Select → Inspect → Alt+Left → Escape, then repeat Shift+Tab in every pane | **NotRun** |
| Narrator/UIA | Win+Ctrl+Enter, Accessibility Insights inspect AutomationName/state; verify Blocked, NotRun, Unqualified, Stale separately | **NotRun** |
| DPI/font & High Contrast | Windows Settings 100%, 125%, 150%, 200%, 200% text size; light/dark/high contrast; 40 logical-px hit targets; screenshots only if captured | **NotRun** |
| Performance | Loaded/empty/partial/stale/corrupt/mismatched snapshots; 10/100/884/10k rows; GUI latency p95/RSS and bounded scrolling | **NotRun** |
| Tool safety | Open panels for Yosys, Slang, waveform, formal; ensure no auto-launch, no approval bypass, no promotion to Verified | **NotRun** |
| CI | GitHub Actions run-list queried at baseline; no associated successful UX14 build is available | **NotRun** |

## Negative scenarios and known omissions

- On missing project, palette contains **no fake graph nodes**. Search only draws nodes from the *accepted* `StudioGraphSnapshot`. Unknown panel names are excluded.
- Unqualified/Blocked/NotRun/Stale have distinct immutable semantic categories and RU/EN spoken explanations. No generic text `PASS` or `Verified` promotes independent proof; `StudioStatusSemantics.FromReceipt` remains unchanged.
- Palette does not create file paths or inferred source → HWIR → RTL/physical links. F12 fails closed without an exact selected declaration. On new accepted revision, back/forward history is invalidated. Partial, stale and mismatched data remain whatever the existing loader admits.
- No source/RTL/evidence bytes rewritten or translated. Language only switches UI-created captions/statuses. A decoded preview is *not* proof of original byte identity.
- Waveforms offer bounded textual pages and native keyboard-selectable VCD signal rows; **full graph/physical spatial arrow-selection** and cross-evidence explanation flows are not finished. External tool and other UX phases remain untouched.
- UI-only changes cannot supply missing upstream exact mappings, proof scope, physical units/coordinates, or qualified evidence. Treat end-to-end cross-probe and proof explanation as blocked without those sources.
- Reactor APIs were checked against pinned documentation; package/runtime compilation has **not** been validated. The code must not be merged based only on these inspections.
- The quick command panel's search is not a full command filter; current native/shell focus restoration, renderer high-contrast and DPI reflow need actual Windows acceptance.

## Acceptance protocol before marking tasks completed

1. Use Windows 11 x64 + exact NuGet-pinned Reactor / WindowsAppSDK versions and .NET 11; record OS build, SDK, log, warnings, exit codes and full touched paths.
2. Verify `--ux14-self-test` and `--ux00-self-test`, existing Workbench smoke; capture output and FAIL tests as failures, not NotRun.
3. Run full keyboard-only project wizard + native picker, tab/shift-tab, scroll through Explorer, open graph and VCD pages, select/inspect/back; do not invoke external tools accidentally.
4. Narrator + Accessibility Insights: status role/name, readonly state, unique graph node/edge/signal names and ambiguous/unmapped/blocked evidence; inspect focus traps on every transient.
5. Compare 100/125/150/200% display scale and enlarged OS text in System/Light/Dark/High Contrast; measure contrast and hit boxes; verify no clipped toolbar, picker, Import Wizard or inspector.
6. Load NoProject, exact published project, stale (watcher), mismatched digest, corrupt, ambiguous source mapping and 10k row actual snapshots. Verify refusal keeps old accepted snapshot and never implies Verified.
7. Recheck PR path scope and security posture before rebase/review. Keep UX14 task checkboxes open where the matrix is partial/blocked or testing NotRun.

## Rollback

Unmerged draft: delete the feature branch / close its draft PR without merge; master and published artifacts remain unchanged. If merged after acceptance, revert only this UX14 commit series; legacy views in `StudioWorkbench` and `WorkbenchContent` remain intact. A v1 appearance preferences file with optional fields can be ignored by older code (backwards-compatible parsing of Theme/Density). No schema, tool pin, ToolProvider, external process authority, approved publication or evidence format changed. No Windows screenshots exist.
