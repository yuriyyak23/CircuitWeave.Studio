# UX02 post-merge audit and corrections — 15 November 2026

> **Baseline:** `CircuitWeave.Studio/master` `ddbcb93bd3777a05c479cff96f1c7abbf34de625`.
> The original [UX02 PR #24](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/24) merged as `9a5c39bd7508d5fb965eae1a7d402d6e9faa6000`.
> The original evidence file was a **pre-Windows-QA implementation report**, not a completion certificate.
> This follow-up changes only `src/CircuitWeave.Studio.WinUI/**`, never Contracts, producers, ToolProviders, tool pins or published HDL/HWIR/RTL/evidence.

## 1. Confirmed defects and remedies

| Finding | Why the merged implementation was incorrect/incomplete | Corrective change |
|---|---|---|
| F-01 (high), UX-015 | One `ux02-layout-v1.json` was overwritten on each accepted project. Returning to an earlier publication lost its tabs/pins/favorites. | Use deterministic *per-accepted-snapshot* preference filenames under `%LOCALAPPDATA%/CircuitWeaveStudio/ux02-layout-v1/<SHA256>.json`; strictly verify SHA-shaped file name; legacy single file read-only migration if its embedded stamp matches. |
| F-02 (high), UX-004/015 | Restoration checked artifact ID/digest but not expected artifact kind; a VCD with a matching ID/SHA could be offered as an RTL/HWIR tab. | Central closed `WorkbenchArtifactViews` mapping: exact kind + ID + actual inspected SHA must match at restore, open and render. Rejected items are blocked/no-data; no file is opened. |
| F-03 (high), UX-004/017 | Artifact-specific tabs hosted project-wide `WorkbenchContent` even when its content belonged to another artifact. | New `WorkbenchArtifactDocumentPanel` projects only the exact inspected record. A decoded SV preview appears *only* when `StudioRtlPreview.ArtifactId` and `.Sha256` match the accepted inspection; otherwise explanation and `NoData`. Hardware proof is never inferred. |
| F-04 (medium), UX-007 | Split right pane reused primary graph selection: selecting a node there changed the left context. | Separate `SecondarySelectionId` stored only in bounded UI documents, guarded by current revision and visible exact graph-node IDs. Reset on project/watcher switch, changing secondary tab or ending split. |
| F-05 (medium), UX-006 | Move-left/right worked; pointer-native reordering did not update the persisted document model. | Enable native `TabView.CanDragTabs/CanReorderTabs`; correlate `OnTabDragStarting` original document key with `OnTabDragCompleted` destination index, update immutable ordered tabs; keep keyboard move actions. Tear-out and cross-window drop remain off. |
| F-06 (medium), UX-008/009/013 | Ctrl+Tab/Alt+arrows/Ctrl+K worked only if focus was within the `NavigationView`; UX01 Activity Bar and inspector are outside its routed subtree. | Move UX02 shortcut ownership to the top-level UX01 shell `PreviewKeyDown`, with controlled palette state and handled events; the existing local surface path remains fallback. |
| F-07 (medium), UX-012 | Object bookmarks were dropped on disk rather than restored by exact admitted node IDs. | Backward-compatible favorites format can now retain view, optional exact artifact ID/digest, optional graph node ID. Restore only if the snapshot stamp matches, artifact kind/digest is inspected and/or graph node ID exists; no name fallback. |
| F-08 (low), UX-002 | Explicit Settings entry coexisted with WinUI's built-in Settings entry, whose reserved tag did not navigate. | Hide the native reserved Settings/back affordances; the one explicit Settings tab remains reachable in the 11-view catalog. |
| F-09 (high), UX-015 | A size check on `FileInfo` was followed by an unbounded `File.ReadAllText`; concurrent file growth bypassed the read limit. | Read the preferences with `FileStream` into at most `MaxBytes+1` bytes; reject oversized/corrupt UTF-8 and reparse-point files/directories. The only generated path is inside the fixed app preference directory and a validated digest. |
| F-10 (high), UX-008/009/013 + UX01 compatibility | Two `if (ux01Shell)` blocks were present in `StudioWorkbench`; the first returned and the second was unreachable, using a stale `EngineeringShellProps` signature. The global UX02 keyboard handler was attached to the unreachable block. | Remove the dead duplicate block and attach `OnPreviewKeyDown` to the active, current-signature `EngineeringShell` root. |
| F-11 (medium), UX-004/017 | During an accepted workspace switch the new session state may render before `WorkbenchNavigation` reducer applies the next revision, temporarily allowing old tab metadata to appear over the new session. | Explicit `!CurrentEpoch()` stale classification on artifact-specific content until accepted workspace and navigation revision agree. |
| F-12 (medium), UX-015 | Legacy `Encoding.UTF8` writes may contain a BOM; a strict bounded byte decoder must not feed that BOM to a JSON parser. | Strip only UTF-8 BOM on bounded read, save new preferences using BOM-free strict UTF-8. |


## 2. Architecture and security invariants

- **One authority:** `WorkbenchNavigation` still owns selected graph node, panels and accepted revision; `WorkbenchDocuments` is an immutable UI projection with strict workspace/revision reconciliation.
- **No privilege escalation:** no parsing of preference paths as commands, no direct program invocation, external URL, ToolProvider bypass, file open from a favorite or auto launch from a TabView event.
- **No invented engineering content:** an artifact tab cannot display a project-wide graph or an unrelated RTL preview; `Stale`, `NoData`, `Blocked` and `StructuralOnly` never become `Verified`.
- **Immutable session:** `StudioWorkspaceSession`, the graph, RTL previews and artifact inspections are read-only. New I/O occurs only in `WorkbenchLayoutStore.TryLoad/TrySave` invoked after accepted loader/event/effect handling, never from Reactor `Render`.
- **Legacy fallback:** `ux02Pilot` preference remains a runtime toggle; `WorkbenchNavigationBar` and prior `WorkbenchContent` are untouched.
- **Concurrency:** `WorkbenchLoadGate` still gives manual imports priority over watcher loads. Per-revision documents and secondary selection are invalidated on incompatible reloads; no matching by display label.

## 3. All thirteen UX task IDs (code vs Windows acceptance separated)

| UX ID | Code status in this PR plus merged UX02 | Test / evidence | Remaining or blocked |
|---|---|---|---|
| UX-002 | Implemented | 11 navigation IDs; single valid Settings item | Windows click-through/UIA **NotRun** |
| UX-003 | Implemented | Native Reactor `TabView` controlled select/close and scoped content | WinUI build/layout **NotRun** |
| UX-004 | **Partial** | Different artifact identities, SHA/type-gated view; exactly scoped SV preview/metadata | Other producers may not expose independently captured content per artifact; no invented HWIR/trace engine |
| UX-005 | Implemented | Pinned tab cannot be closed, unpin permits close; original UX02 smoke | Native close button GUI **NotRun** |
| UX-006 | Implemented in code | Native drag → keyed `MoveToIndex`, keyboard left/right alternative; semantic smoke | Drag/keyboard UIA **NotRun** |
| UX-007 | Implemented in code, GUI not qualified | Two finite Grid panes, isolated `SecondarySelectionId`, stale callback negative test | Independent scroll/p95/focus GUI **NotRun** |
| UX-008 | Implemented in code | Top-level UX01 shell Ctrl+Tab/Ctrl+Shift+Tab; MRU smoke | Real keyboard focus **NotRun** |
| UX-009 | Implemented in code | Back/Forward separate from tab switching, guarded revision, global Alt+left/right | Real keyboard focus **NotRun** |
| UX-010 | **Partial** | Native breadcrumbs use exact graph node/module identity where available | Typed semantic source/RTL/physical relations absent: **Blocked outside WinUI scope** |
| UX-012 | Implemented in code | Snapshot-specific view/object/artifact favorites restored only with admitted exact IDs/digests; negative tests | Real persistence UI smoke **NotRun** |
| UX-013 | Implemented in code | Local whitelisted search palette; UX01 shell-wide Ctrl+K, Escape | IME/Narrator/focus **NotRun** |
| UX-015 | **Partial** | Scoped schema-v1 tab/pin/order/split/favorites/recent restoration; bounded bytes/kind/digest; migration | Internal per-panel filters/page states not currently exposed as scoped persisted UI state |
| UX-017 | **Partial** | Textual NoProject/NotRun/NoData/Stale/Blocked/StructuralOnly labels; exact artifact status | Per-view independent proof classification not universally available upstream |

**No formal phase completion claim.** “Implemented code” is not “Windows GUI PASS”.

## 4. Tests and exact commands

Existing `src/CircuitWeave.Studio.WinUI/Components/Ux02Smoke.cs` is extended to reject: wrong snapshot digest, same-name different graph-node ID, wrong artifact kind with same SHA, malformed/oversized preference JSON, path traversal stamps, stale second-pane selection, wrong artifact-specific RTL preview, and false migration of object favorites. Positive cases check native drag model reorder, exact object/RTL restoration, 11 panels, pin, route history, recent/favorites and split.

Reproduce on an appropriate Windows 11 host with the pinned WinUI/.NET11/Windows App SDK toolchain:

```powershell
dotnet --info
dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux02-self-test
dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux00-self-test
dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux01-self-test
```

**Execution evidence this session:** GitHub source and diff were inspected. Local execution is a Linux container without `dotnet`, C# compiler, Windows App SDK runtime or Windows GUI. Therefore **Release build, Workbench smoke, UX02 smoke, real 1-/2-snapshot GUI clicks, keyboard, Narrator/UIA, High Contrast, 100–200% DPI, performance/p95/RSS and screenshots = NotRun**, never PASS. No existing GitHub Actions/status result is presented as proof. Static source checks confirmed changed-path scope, balanced delimiters and no external execution APIs in the newly introduced navigation/model/projection files; these checks are **not** C# compilation.

## 5. Remaining QA, limitations and rollback

On Windows, verify real published projects with same display node names but different digests, failed/manual/watcher interleavings, invalid preference payloads, native TabView drag/close/pin/reorder, right-pane node selection and independent scroll, clipboard and typed relation blocker labels. Check 10/100/884/10k graph workloads and accessibility text (including native Settings count and dialog focus).

This PR does **not** implement a new verification authority, universal RTL parser, process runner, docking framework, physical GUI handoff, or change `ExternalTools` permissions. Rich artifact-specific viewers outside the admitted in-memory SV preview remain limited to inspected metadata, explicitly labeled `NoData`.

**Soft rollback:** Settings → “Use legacy navigation buttons” (and existing UX01 shell fallback as needed). **Git rollback:** revert only the corrective PR; revert leaves the merged UX02 baseline intact. New snapshot-keyed preference JSON is optional and can be deleted from the user-local application data directory. Existing immutable publications and external providers are never changed.
