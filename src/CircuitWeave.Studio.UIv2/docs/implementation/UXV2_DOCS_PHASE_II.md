# UXV2-DOCS Phase II — conflict-resolution integration ledger

Source snapshot: `master` `db44d1d48802c6b6341698e21f9e52732eb2e64a`.
This document replaces the original PR #28 pre-merge plan after newer UXv2
MRU/Command Palette work landed in master. It describes source changes in PR #28,
**not** successful Windows/native acceptance or a hardware proof.

## Reconciliation with concurrent shell work

The current master already owns:
- `WorkspaceShortcutIndex` for native Ctrl+O/W/Tab/Shift+Tab/P/Shift+P/Esc;
- `DocumentWorkspace.Recent` and `CycleRecent` with **MRU** Ctrl+Tab semantics;
- `ShellPalettePanel`, `WorkspaceLayout.OnPreviewKeyDown`, MenuBar
  Quick Open/Commands entries and the existing `StudioRoot` state.

**Retained from master:** these keyboard chords, palette UI, MRU selection,
binding-artifact choice gate, all other stage view callbacks and source editor
state. No competing `DocumentShortcutResolver`, second keyboard event handler
or replacement shell grid is introduced.

**Added from PR #28, adapted to master:**
- `StageTabKey(projectId, accepted revision, view)` for a stage/utility tab;
  this is NOT an artifact-ID/SHA/view-kind document identity.
- Bounded Back/Forward history (32 entries), pruned when tabs close,
  invalidated on manual navigation and cleared after newly accepted publication.
- Existing MRU survives; closing active tab selects the recent remaining tab.
- Explicit `PreviousDocument` and visual-order `Cycle` remain pure helpers;
  **native Ctrl+Tab continues to use master `CycleRecent` (MRU)**.
- `WorkspaceShortcutIndex` receives only Alt+Left/Right Back/Forward, with
  no Ctrl/Shift/Alt ambiguity, preserving Ctrl+P and Ctrl+Shift+P.
- Native Window menu exposes Back, Forward and Return to recent.
- `StudioRoot` guards document navigation callbacks using accepted session
  reference, revision and projectId; accepted publication resets tab state.
- The existing TabView component receives a project/revision key, so
  retained component state cannot transfer to another accepted snapshot.

## Read-only and authority boundary

All changes remain in Studio UIv2 and portable smoke; existing validated
`StudioWorkspaceLoader` remains the sole publication admission path.
No EDA execution, independent verification or claim elevation is introduced.
Ctrl+F and F12 mapping remain scope-gated; a tab title never establishes
a cross-stage relation or SHA-bound artifact document.

## Smoke coverage (synthetic UI-only fixtures)

`DocumentNavigationSmoke.Run` is called from the existing
`OverviewCapabilitiesSmoke.Run` entry point, deliberately leaving the
shared `tests/.../Program.cs` unchanged for the parallel S03 PR.
It checks Overview permanence, invalid views, no duplicate tabs,
visual-order helper and MRU native semantics, Back/Forward branching,
history bounds, close/eviction, project/revision change, stage key
staleness and disallowed keyboard chords. It also checks preservation
of the existing Ctrl+P / Ctrl+Shift+P native palette routing.

These checks are authored but **NotRun** in the current connector environment.
A green GitHub mergeability result does not mean a Windows build passed.

## Native QA / next phase

| Gate | State |
|---|---|
| New navigation source and contract integration | Authored; requires review |
| Negative test source + existing smoke hook | Authored; NotRun |
| CI Windows build and smoke | Not independently confirmed |
| Native TabView focus, input ordering, Back/Forward | NotRun |
| Wrong project/sha/refusal/cancellation race | NotRun |
| Windows 1366×768 and 1440×900, DPI 100–200% | NotRun |
| UIA/Narrator, High Contrast | NotRun |
| Zero external EDA processes on navigation | Source contains no launcher; native instrumentation NotRun |
| Artifact SHA-bound tabs, split, focus restore | Blocked / separate PR |

The earlier PR head had GitHub Actions failure reports without useful job steps;
the original runs are linked in PR #28. Their root cause remains unknown.
Do not merge or certify UXV2-DOCS release on the basis of this conflict-only fix.
