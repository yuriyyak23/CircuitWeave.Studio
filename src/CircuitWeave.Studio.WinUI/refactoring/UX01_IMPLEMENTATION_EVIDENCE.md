# UX01 — Engineering Shell implementation evidence (draft, 2026-11-15)

**Base SHA:** 81619ce1a7bd0d8293a8340d598f897502ab32c4.
**Specification:** UX01-engineering-shell.md, README.md, ARCHITECTURE_GUARDS.md,
DEPENDENCY_GATES.md, BASELINE_PROBLEMS.md, AUDIT_2026-11-15.md, all read from master.
**Status:** a scoped code implementation with **unverified native compilation and UX**,
not a claim that the entire phase is complete.

## Baseline

- StudioWorkbench.cs (502 lines at base) owned the read-only StudioWorkspaceSession,
  gated OpenAsync, watcher, cancellation, revision-aware WorkbenchNavigation, old
  horizontal navigation, fixed 256/282px panels and narrow 150/150px strips.
- WorkbenchContent.cs and WorkbenchSidePanels.cs, the 11 legacy views and their
  current public contracts remain untouched. The existing tests/Workbench.Smoke
  and HybridCPU sample VCD are read-only validation candidates.
- Platform: .NET 11 / C# 15 WinExe, WinUI 3, Microsoft.UI.Reactor
  0.1.0-preview.18 and Microsoft.WindowsAppSDK 2.6.6-experimental.
- The inspected StudioWorkspaceSession is a read-only publication snapshot;
  existing WorkbenchNavigation.ReconcileSnapshot and SelectNode reject
  mismatched revisions. No producer, external execution, or proof API modified.
- Current GitHub Actions runs listing was empty. Linux execution host has no
  dotnet, csc, Windows compositor or WinUI runtime; remote git clone DNS failed.
- The official versioned Reactor docs place DockManager, DockSplit and
  DockTabGroup in the separate optional Microsoft.UI.Reactor.Advanced package
  and require DockingNativeInterop.Register. The pinned WinUI csproj only
  references the base package. **Compile spike: NotRun. Runtime spike: NotRun.**
  Missing package is evidenced; runtime incompatibility was NOT proven.
  Advanced was not added without qualification; the fallback is a bounded
  Reactor Grid, native Slider, and Reactor pan grips, NOT a custom docking engine.

## Changed architecture

- Shell/ShellLayoutState.cs: local, finite preset/visibility/sizing state and
  schema-v1 JSON preferences under LocalApplicationData/CircuitWeaveStudio.
  Whitelisted preset names; widths 180–360px, bottom 72–260px; fail-closed
  corrupt/unknown versions. No artifact paths, tool IDs, URLs or executable
  widget IDs can be rehydrated. Layout saving is a user-action callback.
- Shell/EngineeringShell.cs: Activity Bar, Explorer, Document Workspace,
  Context Inspector, Bottom Panel, Status Bar. On width 1366+ logical px
  resizable side panels surround a Star center; on narrow widths Document,
  Explorer and Inspector become mutually exclusive switchable surfaces, not
  stacked 150px strips. Bottom can hide/resize. Toolbar/system nav remains
  separate from active-view context header.
- StudioWorkbench.cs: same already-rendered explorer/inspector/document and
  accepted session, new shell chosen by a settings toggle; legacy Grid is
  retained verbatim as fallback. Existing load gate, watcher, selection,
  ToolProviders and ImportWizard remain unchanged. Header shows accepted
  project, revision, textual trust and previous accepted snapshot on stale.
- Focus mode only for HWIR Graph, SystemVerilog and Waveforms, with an
  explicit Exit focus button and Escape handler. Restore keeps the prior
  layout; View menu retains access to all 11 existing legacy panels.
- Activity Bar routes Project/Design/Sources/RTL/Simulation/Verification and
  Tools to existing views. Physical is visibly disabled because the current
  workbench has no admitted physical view. Opening Tools only displays the
  existing tool catalog.
- Shell/Ux01Smoke.cs and Program.cs --ux01-self-test add local state checks;
  no fixtures are fabricated and no artifact or external tool is opened.

## UX-ID coverage: code vs acceptance

| ID | Result | Code evidence | Unfinished acceptance |
|---|---|---|---|
| UX-001 | **Partial** | Eight Activity Bar groups, existing navigation routes, Physical disabled | Physical reports UI/upstream outside scope; native click-through NotRun |
| UX-011 | **Partial** | WorkspaceHeader has view-specific Focus/Exit, trust/revision, inspector/diagnostic controls separate from Activity Bar | Full legacy internal command migration belongs to UX02 and view phases; native QA NotRun |
| UX-014 | **Partial** | Explore/Debug/Waveform/Verification/Fullscreen, reversible Restore, size persistence | Native resize, session restoration, keyboard and DPI NotRun |
| UX-016 | **Partial** | HWIR/RTL/Waveforms focus; visible exit and Escape; snapshot stays parent-owned | Real focus and no-tool-launch smoke NotRun |
| UX-018 | **Partial** | Layout actions do not call loader, open files or change accepted revision; original gate and revision-aware selection kept | Watcher/cancel races, stale and large real snapshots NotRun |

## Negative engineering semantics

NoProject remains the original explicit empty state with NOT VERIFIED.
A refused, failed or cancelled import keeps the previously accepted snapshot
and raises the pre-existing stale warning in the new header. StructuralOnly,
NotRun, Unqualified, Blocked, Stale and tool PASS do not become Verified.
Changing layout neither generates exact source/RTL/physical relations nor
promotes tool receipts. An unavailable physical view stays disabled. Existing
bounded readers and execution/security/consent policy are untouched.
The smoke source asserts invalid JSON preferences, unknown version, clamp,
revision mismatch, unknown node ID, manual-watcher ownership and cancellation.

The shell establishes a finite Grid viewport and does not introduce nested
unbounded ListView-in-ScrollView; the **existing** content/list virtualization
and large snapshots remain UX03/UX13 responsibilities. Source and identity
validation continue in the existing immutable session/reader APIs.

## Validation matrix

| Gate | Exact command or procedure | Result |
|---|---|---|
| Release build | dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 | **NotRun**: no dotnet/Windows host |
| Local UX01 smoke | dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux01-self-test | **NotRun**: test source added, not executed |
| Existing smoke | dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release | **NotRun**: SDK missing; external tests unmodified |
| GUI | actual Open/Refresh/Cancel/watchers, Activity Bar, tools, view switching, focus/restore, split controls | **NotRun**: Windows absent |
| DPI/accessibility | 1024/1366/1920 logical px at 125/150/200%, Tab, arrows, Escape, Narrator, High Contrast | **NotRun** |
| Large snapshots | 10/100/884/10k items, RSS, p95 latency, recycling/visual element count | **NotRun** |
| Security | inspect NoProject, stale, blocked/unsupported/ambiguous, tool execution absent on layout navigation | **NotRun** at runtime; code review only |

No screenshots are supplied: none were captured. Do not mark any UX01 checkbox
complete until native Release build, GUI/keyboard/DPI, load-gate, real snapshot
and external tool safety evidence is produced.

## Rollback / upstream

User runtime fallback: **Edit > Settings > Use legacy shell**, with the
previous layout intact; the accepted workspace is not reloaded. Source rollback
is a revert of the WinUI-only UX01 PR. Optionally delete the local
ux01-shell-v1.json preference file; published artifacts never change.
The optional Advanced docking package must be evaluated on a suitable Windows
host before claiming real DockManager capability. No external contract,
CI workflow, artifact producer, pinned tool or other repository was edited.
Leave the PR draft and unmerged until acceptance.
