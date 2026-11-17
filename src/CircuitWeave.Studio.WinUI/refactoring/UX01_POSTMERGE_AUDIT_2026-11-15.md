# UX01 post-merge correctness audit — bounded WinUI-only follow-up

Date: 2026-11-15. Owner: UX01 Engineering Shell.
Merged original: PR #12, merge commit `6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c`.
Follow-up branch: `fix/ux01-postmerge-shell-correctness-20261115`.
Normative documents re-read from master: UX01-engineering-shell.md, README.md,
ARCHITECTURE_GUARDS.md, DEPENDENCY_GATES.md, BASELINE_PROBLEMS.md,
AUDIT_2026-11-15.md, TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md.

## Audit result

**UX01 was not complete at merge.** UI code is present but native Windows
Release compilation, keyboard focus, High Contrast, DPI and actual large
snapshot testing were not performed. The follow-up addresses code-level
correctness gaps without claiming those acceptance gates are green.

| Issue | Severity | Root cause and correction |
|---|---|---|
| Shell pane width slider writes preferences on every value-changed tick | High / perf | Slider now updates UI memory only; visible **Save sizes** persists once after adjustment; pan commits once on release |
| OnPan re-renders the entire shell at input-event rate | High / perf | Native pan previews throttled to at most 20 updates/second, end always commits exact final size; keyboard/UIA slider remains available |
| Nested Inspector VStack passes unbounded height to its ScrollView | High / viewport | Inspector shell wrapper now has an explicit finite Grid Star viewport, not a vertical StackPanel |
| Preset change while focused can make Restore target another Fullscreen | High / UX | Apply now restores the nonfocused prior layout before changing preset; orphaned focus state fails back to Explore |
| Async tool/menu switch while focused can leave unsupported content fullscreen | High / UX | Parent renders a safe unfocused projection immediately and clears focus in unconditional Reactor UseEffect |
| Focus displays UX02's navigation/tab chrome instead of the document | Medium / UX | Dedicated FocusDocument prop uses existing bounded active view, while the nonfocused shell retains UX02 navigation |
| Focus Escape may be eaten by an inner view | Medium / keyboard | Root uses tunneling OnPreviewKeyDown(Escape), marks event handled, and retains visible Exit focus button |
| 92/66/38 px shell rows can clip at text scaling/DPI | Medium / adaptive | Header, system toolbar and status use Auto-sized rows; header has nonzero MinHeight; bottom diagnostics scrolls in finite track |
| 1024-DIP baseline toolbar overflows system actions | Medium / adaptive | Compact File/Edit/View/Modules/Tools/Help toolbar calls only the existing WinUI menu state; wide mode retains the original toolbar |
| Preference loader accepts unknown/doubled/missing JSON keys | Medium / integrity | Strict exact v1 schema, named presets only, finite clamped dimensions, no fullscreen rehydration |
| Preference file can follow a reparse-point path | High / read-only | Reject app-owned reparse directory/file on read/write, atomic same-directory temporary file replacement; published artifacts remain untouched |

### Concurrent UX02/UX03/UX13/UX05/UX07 integration

The master advanced during this audit. UX02 now computes an inspected-artifact
`WorkbenchLayoutStore.SnapshotStamp` with path, project and graph identities,
all admitted artifact SHAs/sizes and graph provenance, and uses that stamp in
`WorkbenchNavigation.ReconcileSnapshot`. This is stronger than the original
UX01 `path + ProjectId` identity. **No competing identity implementation is
introduced by this follow-up**; the existing UX02 stamp remains authoritative.
UX03 Inspector/Explorer read-only projections, UX13 finite viewport measures,
UX05 code document and UX07 waveform timeline remain intact.

No additional data or relationship is synthesized by the UI. Workbench receives
accepted `StudioWorkspaceSession` only through its unchanged read-only
`StudioWorkspaceLoader.OpenAsync`, latest-request-wins `WorkbenchLoadGate`,
manual-over-watcher ownership, cancellation token and revision-scoped selection.

## Five UX-ID coverage / interpretation

| ID | Implementation after fix | Acceptance status |
|---|---|---|
| UX-001 | Eight Activity Bar groups, safe existing navigation and Tools catalog; Physical disabled instead of inventing authority | **Partial**: physical viewer upstream unavailable; Windows click-through NotRun |
| UX-011 | View-local header with actual Project/SnapshotId/revision/trust, Focus/Exit/Inspector/Bottom/Views; compact system actions separate | **Partial**: per-view command migration outside UX01 and Windows QA NotRun |
| UX-014 | Explore/Debug/Waveform/Verification/Fullscreen, one-level restore, width/visibility preferences, bounded slider/pan, strict local JSON | **Partial**: native mouse/keyboard/restore QA NotRun |
| UX-016 | HWIR/RTL/Waveforms focus isolates the actual active view (without UX02 nav chrome); explicit Exit and tunneling Escape; invalid active tool/menu exits | **Partial**: real focus tests NotRun |
| UX-018 | Pane state changes stay in local UI and do not call OpenAsync, ToolProvider or parser; UX02 exact all-artifact stamp and original gate preserve revision/snapshot/selection | **Partial**: watcher/cancel/mismatched real publication QA NotRun |

### Required negative data scenarios

- NoProject: original empty state and `NO PROJECT · NOT VERIFIED` remain.
- Refused/corrupt/incomplete/stale or cancelled load: previously accepted
  workspace persists, stale warning labels it as previous capture.
- Same display name/ID but different HWIR bytes: UX02 all-artifact
  `SnapshotStamp` changes; revision-aware selection and history cannot be
  promoted by name matching. This is a code-level guarantee; actual GUI
  publication switching still requires Windows acceptance.
- Unsupported/ambiguous/unmapped source relation: original Workbench inspector
  shows unavailable/ambiguous captured excerpt, not an invented link.
- Tool PASS, NotRun, Blocked, Unqualified, StructuralOnly, Stale:
  no proof promotion. Physical stays disabled. Opening a panel must not
  run native tools or bypass one-use consent; runtime observation is NotRun.
- Preferences can only contain eight exact UI-owned fields, with no path,
  URL, widget IDs or tool-executable rehydration. Symlink write/read guards
  protect the separate local user-owned UI preference path.

## Build and validation — precise evidence

The available execution host is Linux x86_64, with no dotnet binary and
no Windows WinUI runtime/compositor. Git HTTPS DNS is unavailable in the
container; source and ref changes were made via authenticated GitHub API.
Do not report a compiler or GUI pass from inspection of C# files.

| Check | How to run on Windows with .NET 11 and SDK | Status |
|---|---|---|
| Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** |
| UX01 local smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux01-self-test` | **NotRun** (code updated) |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** (outside scope, not edited) |
| UX02/03/13 integration smoke | Run the applicable existing WinUI-local entrypoints against current master with the pinned SDK | **NotRun** |
| Native GUI | Project Open/Refresh/Cancel/watcher, 1024/1366/1920 logical width, side drag and slider, Save sizes, restore/restart | **NotRun** |
| Focus | Select HWIR/RTL/Waveforms, enter/exit via Escape and button; open Tool pane asynchronously | **NotRun** |
| Accessibility | 125/150/200% DPI, High Contrast, Narrator and keyboard navigation, touch/pen splitters | **NotRun** |
| Large real snapshots | 10/100/884/10k nodes, p95 latency, UI counts, RSS, scrolling and cancellation | **NotRun** |
| Security | Snapshot digest mismatch, blocked tool pane, no implicit EDA process, symlinked preference negative | **NotRun** |
| GitHub scope diff | Confirm every changed path starts with src/CircuitWeave.Studio.WinUI/ | Check separately at PR creation |

Reactor 0.1.0-preview.18 documents `OnPan`, `OnPreviewKeyDown`,
`Slider(value,min,max,onChange)` and `GridSize.Auto/Star`.
`DockManager`, `DockSplit`, `DockTabGroup` require the optional
`Microsoft.UI.Reactor.Advanced` + native registration; the pinned
base-only csproj does not qualify that package. **Docking compile
spike NotRun / runtime spike NotRun.** The fallback remains a bounded
Reactor Grid/Slider/pan layout — no tear-off, custom docking persistence,
new executor or source parsing.

## Boundaries, regression risk and rollback

Possible defects still require a Windows host: Reactor API compilation,
native pan/slider event interaction, popup/keyboard focus, DPI clipping,
read-only real snapshots and process launch telemetry. No screenshots were
taken; do not fabricate them. UX02/03/05/07/13/14/18 own their separate
view/QA tasks; their runtime work is not silently claimed under UX01.

Runtime rollback: **Edit > Settings > Use legacy shell**. This preserves
the original `StudioWorkbench` Grid route, accepted session and watcher.
Code rollback: revert the follow-up PR only. The local optional
`ux01-shell-v1.json` preferences can be deleted without affecting any
published manifest/HWIR/RTL/evidence, other Studio projects or ToolProviders.
Keep the fix PR **draft** until Windows Release, UIA/Narrator/DPI and smoke
evidence are available; do not mark UX01 fully complete.
