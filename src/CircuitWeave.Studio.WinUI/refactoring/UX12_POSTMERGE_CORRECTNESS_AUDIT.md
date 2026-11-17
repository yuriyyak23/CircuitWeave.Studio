# UX12 post-merge correctness audit and follow-up — 2026-11-15

> Scope: **only** `src/CircuitWeave.Studio.WinUI/**`. This is not an
> independent Windows GUI or CI verification. The previously merged PR
> [#10](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/10) remains
> in `master`; this follow-up addresses correctness regressions without
> rewriting StudioWorkbench, the importer schema, or another project.

## Baseline

- Inspected post-merge `master ddbcb93bd3777a05c479cff96f1c7abbf34de625`.
- UX12 merge commit `fa57341f287eabdeabc8271631647cfd556beabf`.
- Mandatory phase source: [UX12-import-wizard.md](UX12-import-wizard.md);
  also rechecked [README](README.md),
  [architecture guards](ARCHITECTURE_GUARDS.md),
  [dependency gates](DEPENDENCY_GATES.md),
  [baseline problems](BASELINE_PROBLEMS.md),
  and [15 Nov audit](AUDIT_2026-11-15.md).
- Existing WinUI imports: `ImportWizardWindow`, `LegacyImportWizardWindow`,
  `ImportModels/SourceAnalyzer`, `ImportWizardWorkflow`,
  `Ux12Smoke`, `TemplatePreviewPanel`, `StudioFilePicker`.
- Current UI framework remains `Microsoft.UI.Reactor 0.1.0-preview.18` +
  WinUI 3 / WindowsAppSDK 2.6.6-experimental, Roslyn 5.12.0 on .NET 11.
- Existing `tests/CircuitWeave.Studio.Workbench.Smoke` and
  `samples/HybridCPU` are present (read-only). No approved cross-project
  contract or CI changes were made.
- Neither a Windows host nor a dotnet SDK is available in the auditing
  environment. Prior UX12 PR had no demonstrated successful Release build or
  native click-through; merging it did **not** establish those acceptance gates.

## Confirmed defects and scoped corrections

| Severity | Defect in merged source | Follow-up correction |
|---|---|---|
| High | `SelectionMatchesAnalysis()` only compared selected **paths**; same-path edits/deletions could be exported as if current. | Analyzer now fingerprints the exact *decoded C# text* it parsed. Preview/destination planning and Create re-read selected files and refuse changed/deleted/unreadable/un-analyzed inputs before any output write. This is a local freshness guard, **not** an admitted digest/byte identity or hardware proof. |
| High | Owner HWND was read through a static `OwnerWindow` (or primary window fallback) in every wizard instance, so sibling imports could open a picker under the wrong window. | Use documented Reactor `UseWindow()` inside each actual wizard and its legacy fallback; owner HWND and best-effort focus restoration are instance-scoped. Static legacy property remains only for compatibility, not for picker selection. |
| Medium | Rescanning a folder replaced the file list and silently discarded manually picked sources and unchecked selections. | `MergeScannedFiles` merges paths with `OrdinalIgnoreCase` identity; existing selection and manual paths win; new source paths are selected by default. |
| Medium | The source scan traversed directory reparse entries and could follow recursive junctions/symlinks. | The scan rejects a reparse source root and excludes reparse file/directory entries from recursion. Explicit manually picked files are unaffected. |
| Medium | Selected failed-read rows were shown, but output could still be created from a partial type list without a freshness/availability gate. | Any selected missing error/fingerprint now rejects Preview/Create with an explicit reason; user may unselect and re-analyze. |

**Unchanged:** legacy 8080 sample semantics and filenames,
`CircuitWeave.Template.v1` serializer shape,
`ImportArtifactWriter.WriteNewFileAsync` CreateNew/atomic Move
collision behavior, destination fixed-drive/reparse guards, three
additional 8080 example artifacts, all independent hardware authority
boundaries, `WorkbenchLoadGate` and accepted snapshot behavior.

## UX-208…UX-222 coverage after merged PR and follow-up

Status below describes **code**; no item is independently verified on
Windows until a suitable host runs the gates.

| ID | Code status | Evidence/remaining verification |
|---|---|---|
| UX-208 | Implemented (unverified) | Five-row stepper + current/previous UIA labels; keyboard/Narrator NotRun |
| UX-209 | Implemented (unverified) | Finite-height keyed `LazyVStack<SourceFile>` with genuine checkboxes; GUI NotRun |
| UX-210 | Implemented (unverified) | failed-read and warning filters; selected failed reads now block Create; GUI NotRun |
| UX-211 | Implemented (unverified) | Counts by files/types/kind and warning groups; malformed source GUI NotRun |
| UX-212 | Implemented (unverified) | Read-only bounded C# declaration preview; GUI NotRun |
| UX-213 | Implemented (unverified) | NotRun + manual review + source stage explanation; GUI NotRun |
| UX-214 | Implemented (unverified) | Structured source-warning lazy list; GUI NotRun |
| UX-215 | Implemented (unverified) | Precomputed preview JSON; contents now rechecked against analysis before Create; smoke authored, NotRun |
| UX-216 | Implemented (unverified) | Complete exact paths before explicit Create; source and destination preflight; smoke authored, NotRun |
| UX-217 | Implemented (unverified) | Written / Skipped / Failed records and collision-safe writer; smoke authored, NotRun |
| UX-218 | Implemented (unverified) | Back state, duplicate type keys, retained checkbox/manual file paths after rescan; smoke authored, NotRun |
| UX-219 | Implemented (unverified) | Template-only, no compiler/evidence authority; code review |
| UX-220 | **Partial** | Per-window owner-bound native picker, guarded busy/cancel and activation; real Windows focus, Escape, UIA and denial NotRun |
| UX-221 | **Partial** | Only written templates can be opened, Show Folder requires click; Windows unpackaged launcher/click-through NotRun |
| UX-222 | Implemented (unverified) | Generic C# shell terminology and named legacy 8080 sample; schema smoke authored, NotRun |

## Negative acceptance cases and verification

WinUI-local `--ux12-self-test` has been **expanded but not executed**:
the prior checks for JSON v1, manual review, duplicate type names,
new-file collisions, preview equality, cancellation and no fake proof
are supplemented with exact decoded-text fingerprint validation, a
same-path edit, source deletion, selected failed read, unknown fingerprint,
empty selection, cancellation during revalidation, and retained
selection/manual entries during rescan.

**Commands to run on suitable Windows/.NET 11 host**:

```powershell
dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
dotnet src/CircuitWeave.Studio.WinUI/bin/Release/net11.0-windows10.0.22621.0/win-x64/CircuitWeave.Studio.WinUI.dll --ux12-self-test
dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
```

| Validation | Actual outcome |
|---|---|
| GitHub scope/diff and native API source review | Inspected; see resulting PR diff |
| Release build / C# compiler | **NotRun**: no dotnet/Windows SDK available |
| WinUI-local smoke | **NotRun**: source authored, not executed |
| Workbench.Smoke / real snapshots | **NotRun** |
| Native picker Windows keyboard/denial/cancellation/focus | **NotRun** |
| Windows GUI, Narrator, contrast, DPI 100/150/200% | **NotRun** |
| Large selection / scroll virtualization / p95 + RSS | **NotRun** |
| Empty/corrupt/stale external publication, watcher reload | **NotRun**; unrelated Workbench paths unchanged |
| Independent RTL/physical/formal verification | **NotRun / outside UX12 scope** |

**Manual QA still required:** 2 simultaneous Wizard windows opening
different pickers, Escape cancel while preserving state, denial and
window-close mid-picker, 1→2→3→4→Back→2→4 selection retention,
source edited in place after Analyze or Preview, selected unreadable
source, new-file collision created after preflight, cancel at each
operation phase, High Contrast/Narrator/DPI and large source collections.

## Rollback and evidence boundary

Rollback by reverting the follow-up PR to return to merged UX12 code.
For pre-UX12 UI, `CW_STUDIO_UX12_LEGACY=1` remains the permitted
visual fallback, but it does **not** make the old workflow an accepted
hardware compiler or source-provenance authority. No previously
published HDL, HWIR, RTL, source maps, artifacts, receipts, evidence,
manifests, tool settings or user-created output files are altered.
Do not mark all UX12 acceptance boxes complete until Windows build,
smoke and GUI evidence exist.
