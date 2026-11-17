# UX00 implementation evidence — bounded WinUI-only pilot (draft, 2026-11-15)

**Base:** `master` at `117ab2b921be855e6f94e774c6431fbe68f86c1a`.
**Normative source:** [UX00-design-system.md](UX00-design-system.md), [README](README.md),
[ARCHITECTURE_GUARDS](ARCHITECTURE_GUARDS.md), [DEPENDENCY_GATES](DEPENDENCY_GATES.md),
[BASELINE_PROBLEMS](BASELINE_PROBLEMS.md), [AUDIT_2026-11-15](AUDIT_2026-11-15.md).

**Scope:** only `src/CircuitWeave.Studio.WinUI/**`. This is NOT a claim that UX00 is fully accepted.
No other Studio project, compiler, schema, test project, workflow, tool provider, artifact, or pin changed.
There are no new executable tool entry points or hardware verification claims.

## Baseline inventory (before edits)

- WinUI host: `Program.cs`, `StudioWorkbench.cs`, `Components/WorkbenchContent.cs`,
  `Components/SystemVerilogCodeView.cs`, `Components/WorkbenchTabs.cs`,
  `Components/ExternalTools/FormalReportPanel.cs` and sibling tool panels.
- Target: `net11.0-windows10.0.22621.0`, x64, Reactor `0.1.0-preview.18`,
  WindowsAppSDK `2.6.6-experimental`. Neither dependency was changed.
- Old shell forcibly used `ElementTheme.Light`; RTL preview used four fixed hex colors.
  Some shell/Tools module buttons used emoji traffic lights that could suggest proof.
- Existing `WorkbenchLoadGate`, `StudioWorkspaceSession`, watcher cancellation,
  `WorkbenchNavigation.ReconcileSnapshot` and `SelectNode(...expectedSnapshotRevision)`
  were inspected and left intact.
- Existing `Workbench.Smoke` (outside permitted scope) is a validation target only;
  `samples/HybridCPU/scalar_addw.sample.vcd` is referenced from the WinUI csproj.
- The GitHub connector returned **no combined status checks and no PR-triggered
  workflow runs** for the inspected base SHA. No compilation or GUI screenshots were
  supplied by that read. Repository `.github/workflows` lookup was not found.
- Execution host available in this session: Linux x86_64, **no `dotnet` executable**,
  no Windows compositor/WinUI runtime; direct `git ls-remote` DNS unavailable.
  GitHub branch/file writes were made using authenticated repository APIs.
  Build and runtime tests below remain **NotRun**, not PASS.

## Architecture diff / shipped source

- `DesignSystem/StudioDesignSystem.cs`: restricted display-state vocabulary, precise
  non-verified semantics, Fluent glyph IDs, neutral/caution/critical presentation tones,
  scalable font family and layout spacing constants. A tool string containing "PASS",
  "verified" or `CompletedUnqualified` never creates verified evidence.
- `DesignSystem/StudioVisuals.cs`: reusable text+icon status, source-aware header,
  empty state, contextual navigation, selected-node action, loading indicator.
  Native WinUI theme brushes replace semantic hex colors.
- `DesignSystem/StudioAppearanceStore.cs`: bounded versioned UI preferences under
  `%LOCALAPPDATA%\CircuitWeaveStudio\appearance-v1.json`; unknown/corrupt settings
  fail to System/Balanced. Read once before Reactor starts, write only from a click
  handler; never from `Render`.
- `DesignSystem/Ux00Smoke.cs`: WinUI-local, no-GUI executable semantic checks. They
  test all named status icons, fail-closed receipt classification, corrupt settings
  and density spacing. Exposed by `Program.cs --ux00-self-test`.
- `StudioWorkbench.cs`: native System/Light/Dark theme selection, OS High Contrast
  override, preference controls, density selection, read-only status in shell and
  Modules panel, retained accepted snapshot during scoped loading, NoProject/NoArtifact.
  "UX00 pilot / legacy fallback" switch affects only the content view.
- `Components/WorkbenchContent.cs`: Architecture pilot with status/source header,
  Stale and Unqualified status, contextual pagination, explicit selected-node text;
  summary cards stay aggregates, bounded 80-node pages stay bounded.
- `Components/SystemVerilogCodeView.cs`: token foregrounds resolve to native
  theme brushes; lexical (not semantic) preview remains read-only and bounded by
  the existing call site.
- `Components/ExternalTools/FormalReportPanel.cs`: one Tool panel explicitly
  distinguishes captured candidate receipt from independent proof; raw verdicts,
  diagnostics, hashes and paginated raw text remain accessible.
- `Components/WorkbenchTabs.cs`: explicit active/close labels replace ambiguous
  circle/cross symbols on navigation controls.
- **No** compiler, ToolProvider, pin, shell approval, import writer, snapshot, source
  mapping or contract touched.

## All 18 UX tasks — code coverage vs acceptance

"Partial" means code contribution exists but phase-wide behavior and/or Windows QA
is not established. A future Windows acceptance PR may upgrade states only after
actual evidence. An existing UI state is not proof.

| ID | Status | Code / evidence | Remaining gate |
|---|---|---|---|
| UX-019 | **Partial** | `StudioAppearanceStore`, System/Light/Dark picker, root `RequestedTheme` | Windows theme/persistence click-through **NotRun** |
| UX-020 | **Partial** | native WinUI theme tokens; OS HighContrast chooses `ElementTheme.Default` | High Contrast 1/2 and Narrator **NotRun** |
| UX-021 | **Partial** | local `StudioDesignTokens`: size, spacing, type, icon families, semantic tone | complete radius/layer/state tokens and visual regression |
| UX-022 | **Partial** | Segoe UI Variable shell/header, Cascadia Mono RTL; body unchanged by density | Windows font fallback/text scale 100–200% **NotRun** |
| UX-023 | **Partial** | caution/critical/neutral glyph+brush; selected architecture row differentiated | all views/tokens and High Contrast contrasts unverified |
| UX-024 | **Partial** | status text, icon, automation names; conservative receipt classifier; shell + formal pilot | remaining ExternalTools and panels use legacy text |
| UX-025 | **Partial** | header / source / state / section / selected object in WorkbenchContent | consistent hierarchy in all other views not migrated |
| UX-026 | **Partial** | Segoe Fluent Icons on reusable states, active navigation text, no traffic-light Modules | legacy symbols elsewhere remain |
| UX-027 | **Partial** | `ViewHeader` on WorkbenchContent and FormalReportPanel | contextual actions across all views not migrated |
| UX-028 | **Partial** | NoProject/NoArtifact/NotRun in pilot; Blocked/Unsupported/Error reusable enum states | runtime screen scenarios and all empty states not visually tested |
| UX-029 | **Partial** | Architecture retains aggregate-only cards, bounded dense object actions | rest of Workbench still has repeated cards |
| UX-030 | **Partial** | `SelectedNodeAction` includes selection text and themed highlight on Architecture | Explorer/graph/table/Inspector selection not yet unified |
| UX-031 | **Partial** | Architecture contextual pagination visually separated from shell navigation | other views' actions still mixed |
| UX-032 | **Partial** | tooltips + UI Automation definition for trust-state labels | glossary/terms outside pilot not audited |
| UX-033 | **Partial** | no custom animation or node-array animation added; native WinUI behavior preserved | Windows Reduced Motion acceptance **NotRun** |
| UX-034 | **Partial** | comfortable/balanced/compact alter content gaps and padding, not fonts or hit targets | other panels, touch/DPI target checks **NotRun** |
| UX-035 | **Partial** | read-only labels distinct from Settings and formal candidate receipts; no launch on tab open | remaining consent UX requires tool-by-tool audit |
| UX-036 | **Partial** | scoped progress + explicit old-snapshot retention while `WorkbenchLoadGate` runs | click-through watcher/cancel/stale regression **NotRun** |

The package is **not complete** while the above items remain partial; no UX checkboxes
in `UX00-design-system.md` were changed.

## Verification commands and results

| Check | Command / method | Result |
|---|---|---|
| Target Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun**, Linux host without .NET 11 and WinUI |
| WinUI-local semantic smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux00-self-test` | **NotRun**, runner unavailable; test source added |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun**, outside allowed edits and runner unavailable |
| Native GUI | load, cancel, watcher refresh, theme and fallback click-through on Windows | **NotRun** |
| Accessibility | UI Automation, Tab/Shift+Tab, keyboard, Narrator, reduced motion | **NotRun** |
| DPI, High Contrast | 100%, 125%, 150%, 200%; OS Light, Dark, High Contrast 1/2 | **NotRun** |
| Perf/large snapshots | 10/100/884/10k objects, p95, memory, virtualization | **NotRun**; legacy 80-node page bound retained |
| Tool safety | open formal/tools/RTL/waveform panels and prove zero implicit processes | **NotRun** GUI; code does not introduce launch |

**Negative acceptance cases:** no project, absent RTL/source-map, partial structural
snapshot, blocked native receipt, unqualified tool completion, stale watcher snapshot,
corrupt manifest/digest, mismatched identity, refused/cancelled import. None was
executed in a Windows runtime here. The in-code pure smoke asserts missing/unknown
and "PASS"/"verified" strings cannot create an independent verification label.
It does **not** replace artifact loader/GUI tests.

## Manual Windows acceptance (required before merging)

1. Build Release and run `--ux00-self-test`; require exit code 0 and individual PASS
   output. Run the unmodified Workbench.Smoke suite separately.
2. Start with no project, then load a real validated `studio.project.json`. Switch
   System→Light→Dark, restart, test persistence and the legacy content switch.
3. Change density, shell language and Windows High Contrast. Verify accepted
   `SnapshotRevision`, project digest and artifact bytes do not change.
4. Select a node, change to another snapshot, attempt a delayed old selection;
   check old revision rejection and watcher/manual priority.
5. Trigger a missing/corrupt/stale project and cancel a new load; the last accepted
   graph remains in view and cannot appear Verified.
6. Open formal/tool tabs; review raw report without accidental EDA execution and
   without treating native PASS or CompletedUnqualified as verified.
7. Use keyboard and Narrator at 100/125/150/200% DPI, both HC modes; inspect
   no-overlap and touch hit regions. Compare p95/recycling before/after.

## Risk and rollback

- **Risk:** uncompiled preview.18 modifier overloads / type inference, native HC brush
  resolution, one-line toolbar overflow on narrow windows, mixed legacy icons elsewhere,
  local preference I/O denial, screen-reader duplicate status announcements.
- **Fallback:** Settings → "Switch to legacy content layout" restores the previous
  Architecture header/actions within the same accepted session. Incomplete
  acceptance should prevent merge, not trigger changes to Contracts/ToolProviders.
- **Full rollback:** revert this PR or delete the head branch; the isolated preferences
  file may be removed by the user (not a published artifact). No schema migrations,
  published outputs, verification authorities or cross-project changes are involved.
- Preserved security invariants: readonly accepted snapshots and source identity,
  `WorkbenchLoadGate` cancellation/commit, manual priority over watcher,
  explicit import/export permissions, tool pins, single-use consent and blocked
  Yosys/Slang/physical handoff. UI-only theme/density state never counts as evidence.
