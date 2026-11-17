# UX12 implementation evidence — scoped draft (2026-11-15)

> **Branch:** `feat/ux12-import-wizard-template-only-20261115` forked from
> `master ec37538e9de4d4ad7b784d544adbebc14ca42471`, merged forward
> through `master 6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c` on 2026-11-15.
> **Verification status:** source-level review / local test harness authored;
> Windows .NET 11 build, local smoke execution and native GUI are **NotRun**.
> **Scope:** only `src/CircuitWeave.Studio.WinUI/**`. The normative
> [UX12 checklist](UX12-import-wizard.md) retains all unchecked acceptance
> boxes until independent Windows verification.

## Baseline inventory and architectural diff

- Baseline: WinUI 3 + Reactor 0.1.0-preview.18, WindowsAppSDK 2.6.6-experimental,
  Roslyn 5.12.0, native owner-bound file/folder pickers, `SourceAnalyzer` syntax
  inventory, `ImportArtifactWriter.WriteNewFileAsync` CreateNew + atomic no-overwrite
  rename. Existing 8080-specific sample documents and
  `CircuitWeave.Template.v1` schemas have not been intentionally changed.
- Existing smoke project: `tests/CircuitWeave.Studio.Workbench.Smoke` (read-only;
  no edits). `samples/HybridCPU` is available. At the inspected HEAD,
  `.github/workflows` was not found through the connected GitHub API;
  no new CI workflow is in this PR.
- Before: horizontal joined step string, button checkmarks, non-virtualized
  scroll-list of types/files, incomplete output targets, mixed error outcomes.
- After: fixed five-row stepper, keyed `LazyVStack<T>` in finite viewports and virtualization,
  actual `CheckBox`, failed-read and warning filters, syntax type preview,
  clear manual-review categories, immutable preflight output plan and complete
  JSON preview payload, explicit human approval, exact planned-path Create,
  distinct Written/Skipped/Failed results, optional Open Template/Show Folder
  only after a successful new write. UI has no outer ScrollView containing a ListView.
- Changes to selected input paths after syntax inventory are marked stale and block Preview/Create until reanalysis.
- User picker cancellation preserves prior path/list; while busy, repeated
  picker invocations are guarded. Best-effort `Window.Activate` returns owner
  focus after picker. Native focused-control restoration remains a manual QA gate.
- The preflight plan is created outside Reactor `Render()` on a user
  action. It includes all three **explicit legacy 8080** example outputs and
  one template per selected type; duplicate names and pre-existing paths
  are disambiguated. A race creating the target after preview leads to
  `Skipped`, not a silent different filename or overwrite.
- `SourceType.StartOffset` is WinUI-local syntax location metadata for stable
  row identity. No hardware or Roslyn semantic admission is added.
- The exact pre-refactor UX12 interface is retained as `LegacyImportWizardWindow`.
  At startup, set `CW_STUDIO_UX12_LEGACY=1` before opening the wizard to use
  the old panel instead; default is the new wizard. `StudioWorkbench` routing is
  a small local conditional. All existing session/watch/load guards remain.
- No published `studio.project.json`, HWIR, SV, waveform, provenance,
  physical or evidence is created, opened automatically, modified or approved.

## UX-ID coverage

In the table, **Implemented (code)** means present in the unverified draft;
it does **not** mean Windows acceptance passed.

| ID | Status | Code evidence | Verification |
|---|---|---|---|
| UX-208 | Implemented (code) | Fixed 5-row stepper with active/previous labels and UIA step names | Windows keyboard/Narrator NotRun |
| UX-209 | Implemented (code) | `LazyVStack<SourceFile>` with real `CheckBox`, stable path keys, finite height | Windows click-through NotRun |
| UX-210 | Implemented (code) | `failedOnly` files filter and `warningsOnly` types filter | Windows interactions NotRun |
| UX-211 | Implemented (code) | File/type count, kinds, error/warning classes and total warnings | Empty/corrupt fixture NotRun |
| UX-212 | Implemented (code) | Select type → bounded monospace read-only declaration, truncation labeled | Windows preview NotRun |
| UX-213 | Implemented (code) | Manual review + NotRun labels; never C#→RTL or Verified | Code check; GUI NotRun |
| UX-214 | Implemented (code) | Keyed structured `LazyVStack` for source warnings | Windows long-list NotRun |
| UX-215 | Implemented (code) | Exact planned JSON payload preview before Create (bounded visible excerpt) | JSON schema smoke authored; NotRun |
| UX-216 | Implemented (code) | All 3 legacy + per-type actual collision-safe planned filenames | Name-collision smoke authored; NotRun |
| UX-217 | Implemented (code) | `ImportWriteResult` with Written/Skipped/Failed classification and summary | Writer smoke authored; NotRun |
| UX-218 | Implemented (code) | Back retains selections; reanalysis matches span-aware type keys; changed file selection blocks stale Preview/Create | Windows navigation NotRun |
| UX-219 | Implemented (code) | Template-only + no HWIR/RTL/evidence at all five phases | Code review; GUI NotRun |
| UX-220 | **Partial** | Owned picker guards, busy, OS Escape cancellation, owner activate, accessible names | Native picker focus/cancellation/keyboard NotRun |
| UX-221 | **Partial** | Open only a successfully written `.cwtemplate.json`; explicit `Launcher.LaunchFolderAsync` after write | Windows unpackaged Launcher + focus NotRun |
| UX-222 | Implemented (code) | Neutral C# source terminology; legacy 8080 sample called out explicitly | Snapshot/schema smoke authored; NotRun |

## Security, trust and negative acceptance

- **Input change after analysis:** a different selected source path set rejects Preview/Create
  until a new syntax scan; no hidden reuse of type proposals from a previous
  file selection. This does not assert byte identity for files changed in place.
- **No-write:** scanning, filtering, Cancel before Create, Back, syntax/JSON
  preview and picker cancellation have no file-creation calls.
- **No overwrite:** `FileMode.CreateNew` temporary + `File.Move(..., overwrite:false)`;
  the selected destination must be an existing local fixed-drive directory
  with no reparse path components, revalidated before Create. The same preflight
  target names are used for actual write. Existing source files are read-only.
- **Cancellation of committed writes:** already-written files remain (explicitly
  displayed); no false all-or-nothing rollback is promised.
- **Payload:** no automatic C# compilation, execution, HWIR/RTL generation,
  verification, source-map guess, independent proof or external EDA launch.
  Source identity is explicitly *local path/selection only*, not an admitted
  digest or validated cross-layer provenance. Manual review is required.
- **No false compiled result:** `Open Template` is an editor action and is
  available only for actually written templates. `Open compiled result`
  is not provided, since a template is not an independently published manifest.
- **Unknown/stale/corrupt/mismatched:** this wizard has no external
  snapshot-matching authority. It reports NotRun/manual review and never
  promotes missing/corrupt/unmatched source or tool observations to Verified.
  Retained Workbench session/load/watch behavior is not modified.

## Test commands and observed results

| Verification | Command / procedure | Actual status |
|---|---|---|
| Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** — current host Linux, no `dotnet` |
| WinUI-local smoke | `dotnet src/CircuitWeave.Studio.WinUI/bin/Release/net11.0-windows10.0.22621.0/win-x64/CircuitWeave.Studio.WinUI.dll --ux12-self-test` | **NotRun** — `Ux12Smoke` source added |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| Windows native picker | Add files, folder, Escape, cancellation during analysis, repeated clicks, Back/Next | **NotRun** — Windows GUI unavailable |
| Windows launch / accessibility | Mouse, Tab/Shift+Tab, focus, Narrator, High Contrast, 100/150/200% DPI | **NotRun** |
| Large list / performance | 10/100/884/10k files/types, measured p95, RSS, realized rows | **NotRun** |
| Partial/stale publication regression | NoProject, empty/corrupt/stale snapshot and watcher vs manual project load | **NotRun**; unchanged Workbench code |
| PR CI | Check PR status and workflow presence after push | No workflow found at baseline; check separately |

### Optional smoke behavior (when run)

`--ux12-self-test` creates and removes files **only inside a fresh temporary
test directory**, and asserts preflight does not overwrite pre-existing names,
duplicate type names resolve uniquely, v1 format is preserved,
`manualImplementationRequired` remains true, source origin is present,
there is no fabricated Verified property, payload preview equals written bytes,
collisions do not overwrite, pre-cancelled write creates no target, and source
warnings are counted as warnings only. These assertions have been written
but have **not** been executed here.

## Required Windows manual scenarios before calling UX12 complete

1. Native picker: Escape, file selection, empty picker result, denied folder,
   fixed-drive vs reparse, repeated click, focus restoration and keyboard-only navigation.
2. Go 1→2→3→4→Back→2→4 with selected files/types/warnings retained.
3. Preview exact target paths, then cause an external collision before Create;
   confirm Skipped, old bytes untouched and written results distinguish partial cancel.
4. Preview/Back/Cancel result in zero new files. Create produces only new
   `.cwtemplate.json` and existing 8080 reports with unchanged v1 semantics.
5. Open Template and Show Folder only for actual written files; no EDA process
   on navigation, no accepted hardware snapshot from a template.
6. Empty, failed read, malformed C#, duplicate type names, high-DPI/Narrator
   and large selections; no inferred cross-layer proof, false PASS or Verified.

## Rollback

The original wizard is available by setting `CW_STUDIO_UX12_LEGACY=1`
for a rollback without deploying another build. Keep the pre-existing wizard
and `TemplatePreviewPanel`; no changes
to outside projects, snapshot loader, compiler, pins or security policy.
Revert this draft PR (its WinUI-local commits) to restore the original
`ImportWizardWindow` screen and original write route. Existing newly created
user files are **not** reverted automatically; they are owned by the user and
are never silently deleted. Do not merge until Windows build and GUI acceptance
can be demonstrated independently.
