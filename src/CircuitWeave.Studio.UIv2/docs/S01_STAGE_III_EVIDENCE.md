# S01 Stage III — persistent source editor and exact source-only facts

**Scope:** UI-only S01 iteration on merged PR #13, base master e0833c4a69992cad8b5f925e6ab4df22dbbfaace. .NET 11 / WinUI 3 / Microsoft.UI.Reactor remain mandatory. No CircuitWeave/Core edits, Roslyn authority, ToolBridge, external execution or verification.

**Status:** code changes for review, Windows build/native GUI performance and accessibility NotRun. User reports prior merged application starts; this is NOT Windows QA evidence for the new branch.

## Actual inputs and defects observed

- src/CircuitWeave.Studio.UIv2/docs/strategy/01-SOURCES.md, SHARED-UX.md, DATA-AND-TRUST.md, DELIVERY-PLAN.md, ACCEPTANCE.md — authoritative stage plan
- src/CircuitWeave.Studio.UIv2/Shell/DocumentTabHost.cs substitutes an Inactive document placeholder for unselected stages; SourceWorkspacePage had page-local UseState and so lost search/selection/cursor when its view was unmounted
- SourceDocumentModel.Search returns up to 256 bounded results; SourceWorkspacePage separately displayed only first 60 of those results
- ObjectInspectorPanel previously used string-concatenated assembly|type|member keys to attach SourceDependencies rows, without checking for producer-key collisions
- src/CircuitWeave.Studio.Integration/StudioWorkspaceSession.cs + WorkspaceReload/StudioWorkspaceLoader.cs provide individually inspected SourceInventory/CapturedSources byte integrity, publication/revision identity, source-only observed dependencies, and bridge-wide provenance. No per-member Roslyn admission or unique digest-bound inverse member-to-HWIR relation is published

## Delivered interaction model

1. Open an accepted source overload, search captured text, navigate to a decoded line, switch to HWIR/Bindings/RTL, then return: exact selected member key, symbol/code search, cursor/page, zoom, collapse and comparison-display state are retained by shell-owned SourceEditorUiState. Successful publication acceptance resets the entire state to the new project/revision; failed/cancelled re-open retains the last accepted session and state. Old callbacks are checked against exact accepted session reference/project/revision by StudioRoot.
2. Search All Hits displays every hit in the existing 256-result cap through a virtualized list, not the former first 60 only. F3/Shift+F3 continue local search. This does NOT claim search beyond the admitted 2 MiB decoded text or any omitted/partial line.
3. Hide/show the optional 295-DIP local source outline for more editor width at narrow resolutions. Ctrl+Shift+O focuses its search box when visible, or reveals the pane when hidden. Main global Project Explorer, shell MenuBar, TabView, S01–S08 routes, Inspector and Output remain unchanged.
4. Open a bounded 170-DIP facts drawer below the main source editor without displacing the code workspace. It displays exact assembly/type/full overload, source coordinate, producer-declared raw SHA (not evidence), source-only blocking observations, reported stage statuses and bounded dependency rows. Copy facts writes an explicitly SOURCE-ONLY / UNQUALIFIED report with a 64k-character cap and partial marker; it does not invoke Roslyn or EDA.
5. The global Inspector now shares SourceSymbolFacts exact-identity validation and rejects ambiguous pipe-key or duplicate rows instead of silently displaying a potentially unrelated dependency. Missing/duplicate inventory, SHA/size drift, wrong member/location, stale and absent source are negative cases.

## Source and reuse matrix

| File | Change |
|---|---|
| Source/SourceEditorUiState.cs | Pure accepted project/revision-keyed state + controlled query/selection/line/outline |
| Source/SourceSymbolFacts.cs | Pure exact identity check, bounded source-only dependency projection and clipboard |
| Views/SourceWorkspacePage.cs | Hoisted state, full bounded search-hit virtualization, outline collapse/shortcut, copyable fact drawer |
| Application/StudioRoot.cs | Single owner of source editor state and old-callback guard; reset on accepted publication |
| Pages/SessionPageProps.cs; Pages/WorkspaceRouter.cs | Typed S01 props, no other routes altered |
| Panels/ObjectInspectorPanel.cs | Shared exact source-only facts, no delimiter-based guess |
| tests/CircuitWeave.Studio.UIv2.Smoke/SourceStageThreeChecks.cs, Program.cs, .csproj | New fixtures tied to production models |

Legacy CodeDocumentView/CodeViewerModel techniques are already adapted into existing SourceDocumentModel; no whole legacy editor or alternative shell is copied. TraceabilityProjection.ExactPublished does NOT imply the required reverse Roslyn Member.Id-to-GraphNodeId relation.

## Trust and upstream dependencies

The SourceInventory artifact SHA+size, CapturedSources container SHA and original raw-file SHA are distinct identities; BOM-stripped decoded display SHA must not be equated with raw bytes. BridgeProvenance.BaseCommit is publication-wide, NOT an exact member commit. ProducerStageStatus fields are reported source-only facts; neither a SHA nor a reported Verified-looking string grants independent evidence. The HWIR cross-probe remains BLOCKED under S01-C-MEMBER-RELATION-UNPUBLISHED.

Producer-owned blockers, unchanged: versioned per-member Roslyn admission/typed CFG/effects/diagnostics with original capture SHA and assembly+full overload identity; versioned unambiguous digest-bound member-to-canonical-HWIR graph contract with independently validated scope. Future separate shell dependency: artifact-specific source TabView and split editor, plus native focus restoration.

## Task dispositions

| Task | Status |
|---|---|
| Persist state across stage tabs; reset on new accepted revision | Completed UI-only; native keyboard validation NotRun |
| Show all 256 bounded search hits and collapse redundant local outline | Completed UI-only; DPI screenshot NotRun |
| Source-only symbol facts and clipboard | Completed UI-only; native clipboard QA NotRun |
| Guard global Inspector against ambiguous dependency keys | Completed UI-only; production loader fixture NotRun |
| Exact member-to-HWIR navigation | Blocked producer, not enabled |
| Compiler-specific Roslyn diagnostics/admission overlay | Blocked producer, never inferred |
| Full artifact-specific tabs/split and keyboard focus restoration | Partial, requires shared UX shell PR |
| WinUI Native/Light/Dark/High Contrast/UIA/Narrator | NotRun |
| Accepted HybridCPU sample, p95, 25k symbols benchmark and screenshots | NotRun |

## Negative smoke, performance and QA

SourceStageThreeChecks (TEST ONLY, no hardware proof) covers wrong SourceInventory digest and missing inspection, no project/inventory, stale selection, duplicate overload/file/coordinate, legacy pipe-delimiter key collision, source-only copy disclaimer, accepted-revision edit state, 128-char query limit, and 25,005 synthetic symbols capped to 25,000 with explicit Truncated. Original S01 negative fixtures and all eight routes remain in the existing smoke project.

**Build:** NotRun in authoring environment (no pinned .NET 11 SDK / Windows host). **Smoke:** NotRun until CI or Windows host actually executes. **Windows GUI:** NotRun; no screenshot before/after, accepted real HybridCPU project, UIA/Narrator, DPI 100/125/150/200, responsive p95/RSS or clipboard instrumentation. **Security/Tool:** static code uses no process launch / live source read; native zero-process assertion NotRun. **Evidence:** NotRun / Unqualified; no verification promotion.

On Windows 11 x64 with pinned .NET 11, execute from repo root:

~~~powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
~~~

Also execute existing WorkspaceReload/WorkspaceSecurity regressions and manually test real accepted HybridCPU C# overload, stale/wrong SHA re-open, 1366x768 and 1440x900 screenshots, high contrast, UIA/Narrator focus and measured p95 at 1k/25k symbols. A workflow conclusion without steps/logs is NOT a proven compiler diagnostic. Keep PR Draft; do not merge automatically.


## Bounded source model performance follow-up

SourceWorkspaceIndex now caches **at most four** decoded SourceDocumentModel instances per accepted index, keyed by exact file path and original-file SHA, with LRU eviction. Selecting several methods/overloads within one captured file reuses the same bounded line index and decoded display hash; cache never reads files or crosses accepted index/session boundaries. Its membership check for source entries uses a prebuilt HashSet instead of linear scan on every opening. These are CPU/memory-bounded projections, not measured p95. SourceStageThreeChecks includes same-file reference sharing, LRU eviction across six distinct synthetic files and unchanged digest semantics. Windows memory, responsiveness and end-to-end performance remain **NotRun**.


## Post-PR integration audit / CI status

Post-PR first head 29384c844e8010d8630a3863b8dc1d4953b40406 triggered:
- UIv2 Windows build and smoke: https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44154238802 — GitHub conclusion failure
- External tools no-EDA validation: https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44154238912 — GitHub conclusion failure

Jobs 134290526211 and 134290526737 report zero steps; GitHub decoded log endpoint returned HTTP 404 BlobNotFound for both. There are **no actual compiler or smoke diagnostic lines** to analyze. Therefore workflow failure is observed, but root cause is **Unknown/Blocked by missing job evidence**, not compiler FAIL or test PASS. Do not infer success of tests; re-run/inspect the jobs on a Windows host. Newer branch commits must also be checked independently.

A further source-index lifetime correction introduced SourceWorkspaceIndex.ForAcceptedSession: ConditionalWeakTable keyed by the **accepted StudioWorkspaceSession object identity**, not project ID or title, retains one immutable bounded 25k-entry index plus four-document LRU between TabView unmount/remount. New accepted session instances cannot alias the old cache, and weak keys allow garbage collection. Fixture-only smoke covers same-object reuse and new-object separation. This improves worst-case repeated parsing but is **not a measured p95**.
