# S01 Stage IV — accepted C# file tabs and QA ledger

Date: 17 November 2026. Base master: 7bcc4c2c6a28d7d10971577e55ea5398980f77c9, after merged S01-III PR #26.

**Scope:** source-only WinUI 3/Reactor and pure UI state; no Core, compiler, ToolBridge or independent verification changes. Status **implemented as code for Draft PR; native build/smoke/GUI not verified**. The reported launch of the previously merged application is not a build or acceptance result for this PR.

## Contract inventory and trust

Only the existing accepted StudioWorkspaceSession from StudioWorkspaceLoader is consumed. SourceInventory and CapturedSourceTexts are pinned by the single loader with artifact manifest SHA/size; SourceDocumentIdentity.Capture binds inventory and captured-container IDs/SHAs, exact file path/raw file SHA/length, project/revision, assembly/type/full member ID and published location. Decoded source text hash does not replace original raw SHA; publication-wide BridgeProvenance status does not become method-specific evidence. SourceWorkspaceIndex and its four-file decoded-model cache remain read-only and session-scoped.

**Versioned local file-tab key:** cwstudio.uiv2.source-file-tab/v1, length-prefixed over schema, project ID, accepted UI revision, inventory + capture artifact ID/SHA, assembly, captured file path, raw-file SHA and length. File basename and method display name are NOT identity. A new exact overload in the same file re-anchors the existing tab instead of creating a duplicate. SourceOpenDocument.IsCurrent rechecks the accepted exact selected member/location before UI activation.

The open-file tab strip is local to S01. It is deliberately NOT a new global artifact-specific DocumentTabHost/split coordinator and does not reread publication metadata or start an external process.

## User scenarios: before/after

Before: selecting another C# source replaced the editor selection; returning required the tree search again. There was no close/switch lifecycle for individual accepted file captures.

After: choose a published exact source method to open its file tab, open up to four distinct accepted source file tabs, switch with buttons or Ctrl+PageDown/PageUp, retain each tab's selected overload, search query, current line/column, page anchor, hits and comparison display, and close tabs individually. Opening a fifth tab is REFUSED with a reason until the user explicitly closes another; an unrelated decoded-document cache eviction never closes an open tab. Different assemblies, raw SHA, path or revisions never alias on a filename-only key.

On success loading a new accepted publication, SourceEditorUiState.Initial clears all file tabs and cursor contexts. On rejected/cancelled reopen, the previous accepted snapshot remains STALE and new selection/activation is disabled. Tab activation refuses stale or ambiguous identities; there is no fallback to the current filesystem or guessed member name. Closing a tab is an in-memory UI action only.

## Changes and reuse

- Source/SourceOpenDocument.cs: exact versioned file identity, per-file search/cursor snapshot and IsCurrent guard
- Source/SourceEditorUiState.cs: bounded four-tab OpenDocument/ActivateDocument/CycleDocument/CloseDocument and RememberActiveDocument
- Views/SourceWorkspacePage.cs: source-file strip with accessible file buttons, close actions, Ctrl+PageUp/PageDown, gated exact accepted source selection
- tests/CircuitWeave.Studio.UIv2.Smoke/SourceStageFourChecks.cs: test-only file-tab model negative matrix
- tests/CircuitWeave.Studio.UIv2.Smoke/SourceStageThreeChecks.cs and .csproj: Stage III chains the Stage IV suite; project links the production model
- docs/strategy/01-SOURCES.md: updated authoritative S01 implementation checkpoint and next steps
- docs/S01_STAGE_IV_EVIDENCE.md: this current ledger

The existing SourceDocumentModel, SourceWorkspaceIndex, SourceDocumentIdentity, SourceSymbolFacts, SourceSnapshotComparison, global StudioRoot and other S01–S08 routes are reused without replacing the native shared shell or importer. Old CodeWorkbench is not transplanted.

## QA evidence and release disposition

| Gate | Status | Required |
|---|---|---|
| Exact file tab identity/overload and cap model | Implemented code; smoke authored | Code review, execute smoke |
| Wrong revision, mixed assembly/digest/path, duplicate or invalid tab | Negative fixtures authored | Execute tests with pinned .NET 11 |
| .NET 11 x64 Release build | NotRun locally | Restore/build on Windows native host and inspect logs |
| Existing source-loader/security regressions | NotRun here | Real producer-published captured C# with wrong SHA, size, invalid UTF-8, rejected reopen |
| Keyboard, Narrator, UIA/focus, clipboard | NotRun | Native Windows automation and manual inspection |
| Responsive layout / screenshots | NotRun | 1366×768, 1440×900, DPI 100/125/150/200, Light/Dark/High Contrast |
| Performance | NotRun | Named p95/RSS benchmarks with 1k/25k symbols and four open captures |
| Zero external processes | Static no-launch path, native instrumentation NotRun | Instrument file switch/search/close and assert no EDA/compilers |
| Independent hardware evidence | NotRun / Unqualified | No UI action is a verified lowering or equivalence |

Fixture-only smoke cases: same-file different exact overload shares one tab and changes anchor; same label across assembly/raw SHA/revision has distinct key; tab revalidation rejects new revision/absent source inventory; independent search/line cursor restoration; forward/backward keyboard cycle; closing active/background tabs; four-tab limit rejects fifth without silent eviction; accepted revision and project reset tabs. No fake test source data is treated as hardware producer evidence.

Windows x64 commands from repository root:

    dotnet restore CircuitWeave.Studio.UIv2.slnx
    dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
    dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
    dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke -c Release
    dotnet run --project tests/CircuitWeave.Studio.WorkspaceSecurity.Smoke -c Release

## Remaining stage work

- S01-A: native read-only editor, typed source outline, local file tabs and user navigation — Implemented UI-only; Windows QA NotRun.
- S01-B: facts/Inspector partial. Versioned producer per-member Roslyn CFG/effects/admission/diagnostic ranges remain Blocked.
- S01-C: exact member→HWIR cross-probe Blocked under S01-C-MEMBER-RELATION-UNPUBLISHED, pending validated digest-bound producer relation with unique full overload ID. Open HWIR remains disabled.
- S01-D: smoke authored, execution/Windows UIA/Narrator, genuine accepted HybridCPU content, p95 and DPI QA NotRun.
- UXV2-DOCS: global artifact tabs, split view, MRU, native focus restoration remain separate shell-owned work.

**Do not mark the overall stage Done or the PR merged without native QA.** SHA, producer-reported status, visual tabs and compiler-like text cannot confer Verified.


## Final source-tab identity and render-budget review

Additional fail-closed review made these corrections before PR:
- SourceEditorUiState.OpenDocument independently checks exact assembly, full type, full Member.Id, file path, source raw SHA and entry key against the supplied accepted SourceDocumentIdentity, even if a caller bypasses the native selection action. This is defense in depth; the UI additionally captures identity from the accepted loader session.
- Closing the active file tab updates the existing global source Inspector to the newly active exact selection, or clears it. Closing an inactive tab leaves the Inspector selection unchanged.
- SourceWorkspaceIndex.FindUniqueByKey provides a bounded O(1) exact identity map over the already capped 25,000 entries; duplicate keys are quarantined and return null, never the first same-named record.
- The native file-tab admission state is memoized by accepted session + revision + length-prefixed file key and exact selected entry anchor; editing a file-local search query does not re-scan 25k source symbols just to revalidate four unchanged tabs.
- New test-only negatives reject forged assembly/full member/raw file SHA, ambiguous duplicate exact key, incorrect accepted revision and source inventory removal. Real WinUI p95 and 25k-symbol UX remain NotRun; these changes are algorithmic limits, not a measured performance result.


## Observed Draft PR #34 GitHub Actions (initial head, 17 November 2026)

Initial Draft head d7d0672c57c52dbf252dfb2e463efc5d7c3c5f35:
- UIv2 Windows build and smoke: https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159989119 — GitHub reports conclusion **failure**.
- External tools no-EDA validation: https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159989185 — GitHub reports conclusion **failure**.

Jobs 134310891070 and 134310892935 returned **no recorded steps**; attempts to download decoded job logs yielded HTTP **404 BlobNotFound**. Consequently the specific compiler/test failure is **Unknown**. Do not interpret the workflow conclusion as a verified compiler error, a passed smoke test, or any Windows GUI evidence. The Windows QA, pinned .NET 11 test execution and genuine accepted producer fixture remain **NotRun as inspectable evidence** in this environment. Subsequent branch pushes require independent CI inspection.
