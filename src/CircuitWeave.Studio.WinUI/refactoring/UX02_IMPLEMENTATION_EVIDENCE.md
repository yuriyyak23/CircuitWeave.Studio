# UX02 implementation evidence — 15 November 2026

> **Scope:** only `src/CircuitWeave.Studio.WinUI/**`. Base: `master` at `9ec2918b74f3f77c076a57c00a475443eaae1122` (initial inventory: `ec37538e9de4d4ad7b784d544adbebc14ca42471`; prior UX01 sync: `6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c`).
> **Delivery:** draft PR / Windows verification pending; **do not mark UX02 complete** until the outstanding gates below are satisfied.
>
> The normative checklist remains [UX02-navigation-tabs.md](UX02-navigation-tabs.md);
> this file records exactly what was implemented, what was not, and how to roll back.

## Baseline and architectural diff

- Before: `WorkbenchTabs.cs` uses a button strip; `StudioWorkbench` mounts a flat `WorkbenchNavigationBar`. The old `WorkbenchNavigation` owns the eleven panel names and revision-checked `SelectNode`, while `WorkbenchLoadGate` controls watcher versus manual loads.
- UX01 and UX03 were merged during this work; UX02 was reconciled onto the newer master and plugs into the existing `EngineeringShell` content slot without replacing its activity bar, presets, tool safety boundary or layout store.\n- After: `WorkbenchDocuments` adds a bounded, immutable, UI-only **secondary document projection**, not a second hardware or selection authority. `WorkbenchNavigation.Navigate/SelectNode/ReconcileSnapshot` remain the panel and selection authority. `WorkbenchNavigationSurface` renders Reactor-native `NavigationView`, `TabView` and `BreadcrumbBar`, with a local UI-only searchable command palette.
- Scope: added `Components/WorkbenchDocuments.cs`, `Components/WorkbenchLayoutStore.cs`, `Components/WorkbenchNavigationSurface.cs`, `Components/Ux02Smoke.cs`; scoped changes to `StudioWorkbench.cs` and `Program.cs`. Other projects, tools, schema, tests and workflows are unchanged. `WorkbenchTabs.cs`/legacy navigation remains untouched for fallback.
- `WorkbenchLayoutStore.SnapshotStamp` hashes project path, project ID, graph ID/provenance and all inspected artifact IDs/digests/sizes. Document keys bind `ViewKind + WorkspaceIdentity + SnapshotRevision + admitted ArtifactId/digest + optional selection`. No name-only restore.
- Only the accepted async load result advances the epoch and reconciles docs; manual loads continue to outrank watcher refresh via the existing `WorkbenchLoadGate`. Failed/cancelled imports retain previous immutable workspace.
- A separate current-snapshot validation gate applies before a new artifact tab is opened. Renderer does **not** choose an unvalidated source/HWIR/RTL relation or start a tool.

## UX-ID coverage

| UX-ID | Code subset | Implementation status | Remaining acceptance / evidence |
|---|---|---|---|
| UX-002 | Grouped `NavigationView` with all 11 view tags and section headers | Implemented (code) | Actual click-through/keyboard/Narrator: **NotRun** |
| UX-003 | Native Reactor `TabView`, controlled selection and close, selected view content | Implemented (code) | WinUI layout/focus/build: **NotRun** |
| UX-004 | Distinct `DocumentKey.UiKey` per snapshot/artifact, bounded 24 tabs | **Partial** | Existing WorkbenchContent is project-wide; exact independent artifact-specific pane projection is not exposed in its public props |
| UX-005 | Pin/unpin control and pinned native tabs `IsClosable=false`, guarded close | Implemented (code) | Native close button/Narrator confirmation: **NotRun** |
| UX-006 | Deterministic move-left/right tab reorder, persisted array order | **Partial** | Native drag/drop reorder not wired; only explicit UI reorder |
| UX-007 | Two `WorkbenchContent` instances in separate `Grid` cells, right-pane picker | **Partial** | Independent scrolling/focus not GUI-tested; both views share the existing selected graph node |
| UX-008 | `Ctrl+Tab` / `Ctrl+Shift+Tab` MRU cycling | Implemented (code) | Windows key event focus: **NotRun** |
| UX-009 | Separate bounded route Back/Forward stacks, Alt+Left/Right | Implemented (code) | Windows key event focus: **NotRun** |
| UX-010 | Native `BreadcrumbBar`, exact current project/module/object/view IDs | **Partial** | Module relation availability may be `Unmapped`; no inferred cross-probe |
| UX-012 | Current-snapshot view and exact-node favorites plus recent; view-only bounded restore | **Partial** | Object favorites are session-only and deliberately dropped on restart rather than restored by name; Windows QA **NotRun** |
| UX-013 | Local searchable view/action palette; Ctrl+K, Enter, arrows, Escape | Implemented (code) | Windows focus/IME/Narrator: **NotRun** |
| UX-015 | Strict schema-v1, max 64KiB, fixed local preferences path, exact snapshot/artifact hash validation; tabs/order/pin/split/recent/favorites restored | **Partial** | Panel-specific filter state is not publicly exportable through existing WorkbenchContent; GUI on Windows NotRun |
| UX-017 | Textual availability `NoProject`, `NoData`, `NotRun`, `StructuralOnly`, `Unqualified`, `Stale` in menu and tab | **Partial** | Detailed per-artifact/proof status upstream is not available for each panel; conservative labels never say Verified |

## Negative scenarios, fixtures and commands

Available baseline fixture/code: `tests/CircuitWeave.Studio.Workbench.Smoke` compiles `WorkbenchNavigation.cs` (read-only); WinUI has existing `DesignSystem/Ux00Smoke`, plus this PR's local `Components/Ux02Smoke`. Published fixtures and real 10/100/884/10k graph snapshots must be supplied to the Windows runner.

Code-level `Ux02Smoke` covers all 11 panels; unknown view refusal; multiple artifacts with different exact IDs; pin close protection; reorder; reversible split; history versus tab activation; Back/Forward; MRU; favorites; last-tab fallback; revision invalidation; cross-project digest mismatch; strict preferences with wrong version, absent/mismatched artifact digest, corrupt/oversized JSON, and fixed catalog.

Suggested Windows 11, VS/.NET11 and Windows App SDK runner:

```pwsh
dotnet --info
dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux02-self-test
dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux00-self-test
```

**Recorded environment:** non-Windows Linux container; `dotnet`, C# compiler, WinUI runtime and Windows GUI not installed. Thus all build/smoke execution, real Windows click-through, keyboard, UI Automation/Narrator, High Contrast, 100–200% DPI, large snapshot p95/RSS, and screenshots are **NotRun**, **not PASS**. No CI status checks were published on baseline master at inspection; repository does not expose a `.github/workflows` directory.

## Data and trust limitations

- The published artifact selection is admitted by exact `ArtifactId` plus the inspected `ActualSha256`; the *existing* `WorkbenchContent` renderer exposes project-level view parameters, not artifact-specific view parameters. The active TabView content therefore explicitly says **project-wide renderer; per-artifact projection unavailable**. This is a bounded fallback, not a claim of exact cross-probing. UX-004/017 remain partial for this reason.
- The current contract does not permit a guaranteed source→HWIR→RTL→physical drill-down with provenance, semantic scope, ambiguity classification and independent evidence in every view. `Go to` on these unvalidated mappings is not fabricated; unavailable/ambiguous/stale data remains `Unmapped`/disabled.
- Watcher updates that change the inspected snapshot stamp discard old artifact tabs, selection and route/favorite history. Tabs with view-only keys may be reopened in the new epoch. A same-name different-digest artifact is **never** treated as identical.
- Selected-node favorites are live UI-only preferences; no unvalidated node ID is serialized for restoration. A mismatched or missing node is dropped, never downgraded to a same-name view favorite.\n- The layout file is owned solely by the app under `%LOCALAPPDATA%/CircuitWeaveStudio/ux02-layout-v1.json`. It is a user preference, not an evidence receipt. No JSON field is interpreted as a filesystem path, URL, program name, executable or user consent; no restore path launches EDA or opens files.
- ToolProviders, read-only publication readers, single-use approval, Yosys/Slang blocks and physical GUI handoff remain untouched.

## Manual Windows UX acceptance (pending)

1. Empty project: all 11 menu items and native tab open/close; labels must say NoProject/NotRun, not Verified.
2. Load two actual published projects, with same graph node names but different identities; switch and watcher reload; ensure no stale ID/cross-probe; check that cancelled/failed manual loads retain the previous snapshot.
3. Open same view for two independently inspected artifacts; verify distinct tab keys, close, pin, reorder and split. Check the explicit project-wide limitation label.
4. Validate real `Ctrl+Tab`, `Ctrl+Shift+Tab`, `Ctrl+K`, Escape, Alt+Left/Right, breadcrumbs, native focus/Tab stops and screen reader names.
5. Resize 100–200% DPI, narrow layout, High Contrast, light/dark themes. Check scrolling and no unbounded virtualized lists.
6. Inject wrong-version/corrupt/big preference JSON and mismatched SHA, verify no arbitrary file read/URL or process launch.
7. Check a large actual snapshot for p95 input latency, UI visual tree count and RSS. Record real screenshot/video only after executing the tests.

## Rollback

One PR with only WinUI-local changes, no migrations or upstream changes. Immediate soft rollback: Settings → **Use legacy navigation buttons** (`ux02Pilot=false`). Git rollback: revert this PR; `WorkbenchTabs.cs`, the flat `WorkbenchNavigationBar`, existing `WorkbenchContent`, loader and ToolProviders remain. The optional JSON preferences file may be deleted locally; deleting it never modifies imported or published evidence. Never merge until Windows build and GUI accessibility evidence is recorded and partial tasks are explicitly accepted/closed by a follow-up.
