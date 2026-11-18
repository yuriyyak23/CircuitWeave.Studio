# UXV2-DOCS III · exact artifact tabs and UI-only split (Draft PR)

Date: 2026-11-18. Source base: `master` `9eb44128f424d20407b4cd28d3354aa823e598ab`.
**Source implementation in draft; Windows/native acceptance NotRun.** The existing stage
TabView, command palette, MRU, Back/Forward and four-axis Project Overview remain authoritative.

## Old reference → actual UIv2 implementation

| Old internal reference (not imported) | UIv2 implementation |
|---|---|
| `WorkbenchDocumentKey` / `WorkbenchDocuments` | `ArtifactDocumentIdentity` five-part key; `ArtifactTabState` reducer inside existing `DocumentWorkspace` |
| `WorkbenchArtifactDocumentPanel` | `WorkspaceRouter.RenderArtifact` → `ArtifactDocumentPanel`; only exact admitted bounded RTL preview or explicit NoData |
| `WorkbenchTabs` / `WorkbenchNavigationSurface` | Existing `DocumentTabHost` native TabView; same `WorkspaceLayout`; pin/reorder/split actions |
| `WorkbenchLayoutStore` / `ShellLayoutState` | `UiLayoutState.Normalize`, `UiLayoutStore` strict bounded UI-only JSON; no project/verification state persisted |
| `EngineeringShell` / `StudioAppearanceStore` | Existing `StudioRoot` callbacks, `MainMenuBar` View/Window actions; no old internal `using` or duplicate appearance service |

## Exact wiring

`ReadOnlyProjectGateway` → the one `StudioWorkspaceLoader` → accepted
`StudioWorkspaceSession` → `StudioRoot` revision/reference guard →
`ProjectOverviewPage` admitted-artifact picker (first 16 presented) →
`ArtifactDocumentIdentity.Capture` and `IsAdmitted` →
`DocumentWorkspace.OpenArtifact` / `ArtifactTabState` reducer →
`DocumentTabHost` native `TabView` →
`WorkspaceRouter.RenderArtifact` → `ArtifactDocumentPanel`.

An artifact key requires `projectId/revision/artifactId/SHA-256/viewKind` and
exactly one declared + inspected artifact with matching kind, digest and
positive byte length. Wrong SHA/size, duplicates, absent artifact, stale epoch
or unsupported kind become Blocked/NoData. A SHA match alone is insufficient.
`StudioRoot` owns accepted-session epoch, never a second parser/loader.
`SourceWorkspacePage`'s internal C# file tabs/editor state are untouched:
opening a captured-source artifact gives only an exact metadata panel, not a
second C# editor. No implicit relations, selection propagation or proof authority.

`MainMenuBar`: View → Save/Restore/Reset UI layout; Window → Toggle split,
Reopen last closed artifact. `DocumentTabHost` → Pin/Unpin and native TabView
reorder callback; secondary-pane selection is per artifact key and does not
call primary inspector/graph selection. Ctrl+Tab retains existing keyboard
router and uses bounded artifact/stage recency; palette is unchanged.

`UiLayoutStore` saves at most 8192 bytes to user-local UI settings only, with
reparse-path rejection and best-effort atomic write. Restore is explicit in
the View menu and validates every stored ID/SHA/kind against the CURRENT accepted
session/revision, rebuilding current keys; invalid or unreadable settings reset
to safe UI-only defaults. No artifact bytes, file paths, permission tokens or
tool profiles are serialized. Existing `ProjectPicker` remains the publication
picker; no new DI registration or ProjectReference is introduced. Tool profiles
are out of scope and not read by this flow.

## Three focused scenarios (existing UIv2 Smoke)

1. Synthetic wrong SHA/stale revision/duplicate admitted inspection: refused.
2. Close a secondary artifact: split safely collapses, primary line selection remains.
3. Malformed layout JSON: state safely resets at the same accepted revision.

Test source is present. **Execution: NotRun until actual CI results are observed.**
No local Windows/.NET 11 is assumed and synthetic DTOs are not hardware evidence.

## Blocked / deferred

- Native TabView drag/focus/keyboard, UIA/Narrator, High Contrast, DPI
  100/125/150/200%, 1366×768/1440×900: separate Windows acceptance gate.
- Full artifact-specific HWIR/source-map/waveform/formal content needs exact
  producer-backed views and scope mapping; structural-only NoData is intentional.
- True resize pointer grips, language/theme/accessibility preference transfer,
  persisted cross-session navigation history and F12 exact source maps:
  separate UXV2-BASE/UXV2-DOCS increments.
- External tool profile/setup, EDA launches, verification/admission authority:
  not introduced and remain under their respective owners.

## CI evidence

`ui-v2-windows.yml` is available (Windows 2025, .NET 11 restore, build and
portable smoke). **Observed on first PR head `2d81b2c0aa65`:**
- UIv2 Windows build/smoke [run #163](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202453534): workflow **Failure**, job `build` **Failure**, executed step summaries **empty**; job log retrieval returned BlobNotFound/404. Therefore **Infrastructure/Unknown**, restore/build/smoke **NotRun**; no C# compiler failure can be attributed.
- External-tools no-EDA [run #923](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202453649): workflow **Failure**, job `Windows contracts and static WinUI build` **Failure**, steps **empty**, logs BlobNotFound/404. **Infrastructure/Unknown**, no claim of tools/security test execution.

These observations are for the first PR head only. An updated head requires
a new CI read. Native keyboard/UIA/Narrator/High Contrast/DPI remain **NotRun**.
