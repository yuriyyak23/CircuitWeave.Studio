# S03 Stage IV — capture-bound HWIR search and exact navigation

Date: 2026-11-17. This is a read-only UIv2 source implementation
ledger, **not** native Windows certification or hardware verification.

## Baseline and actual ownership

- Base master: 7bcc4c2c6a28d7d10971577e55ea5398980f77c9.
- Prior S03 PR #16 (viewport-first layout) and PR #19 (bounded
  graph windows) were merged before this task; application launch
  is user-confirmed. These facts do not prove this Stage IV diff.
- Actual contracts: StudioGraphSnapshot.Nodes/Edges, unique
  StudioGraphNode.Id, display name, kind, ModuleId, nullable Width and
  accepted snapshot/Artifact SHA in HwirGraphCapture; **no** typed pin
  identity, full instance path, admitted source→RTL exact relation.
- Index.Create in shared legacy HwirGraphProjection remains the one
  admission/quarantine index. Duplicate identities and edges with
  unresolved endpoints are excluded before navigation.
- UIv2 HwirWorkspacePage continues to use StudioWorkspaceSession
  and the capture guard for immutable user-approved publications.
  No direct HWIR file open, parser or Graphviz execution was added.

## Stage IV implementation and design choices

1. Shared HwirGraphProjection.Index.FindMatch performs an
   **off-Render**, cancellable, constant-extra-memory scan over the
   already indexed unique published nodes. Exact case-sensitive node
   ID has precedence; otherwise an ordinal-ID-ordered sequence matches
   case-insensitive ID substring, DisplayName substring or node Kind.
   Returned SearchHit has exact Node ID, 1-based position, exact count,
   wrapped state and exact-ID flag. No list of 10k native results.
2. Find starts at the first match. Find Next / Previous navigate
   stable published IDs, including explicit wrap. The UI shows
   position/count and an honest NoMatch outcome. Same display text
   can yield many distinct exact IDs but never an automatic identity
   join to C#, RTL or another snapshot.
3. HwirWorkspacePage search is an explicit, cancellable Task.Run
   request. It includes exact inspected capture, Index instance,
   query, after-ID, request sequence and pre-search selected ID.
   Completion is accepted only when capture/revision still match and
   source is not Stale; a user selection change during the scan also
   refuses the callback. A new typed query or capture invalidates
   prior match/request. UI uses Find, previous/next buttons,
   Ctrl+F focus, Enter, F3 and Shift+F3; no global hotkey registry.
4. Successful lookup clears hidden group/collapse/typed constraints,
   returns to Graph mode and selects the **published exact ID** with
   bounded two-hop focus. Search does not require project-wide native
   drawing and never performs automatic external tool launches.
5. A previously hidden risk was fixed in existing shared
   Index.Project: when focus is enabled and a high-fan-in selected
   node is lexicographically behind >56 neighbours, it is placed
   first within the native 56-node slice. The focus visited set
   remains bounded by MaxFocusVisits=4096, and the 96-edge rule
   still requires **both** actual published endpoints in the window.
   Only UI ordering changes; no new graph topology/semantic claim.
6. Tests/S03SearchNavigationSmoke.cs (TEST-ONLY) exercises 10k
   nodes sharing a display name, exact-ID precedence, partial
   case-insensitive find, next/previous/wrap, stable ordinal IDs,
   missing cursor, no match, kind find, duplicate-ID quarantine,
   cancellation, B snapshot with same name but different ID and
   high-fan-in 70→1 focus with no phantom edge. Called from
   UIv2.Smoke Program.cs.

## Regression / migration matrix

| Source | Decision | Impact |
| --- | --- | --- |
| WinUI HwirGraphProjection.Index | Reused, additive FindMatch | Old Search/Find/Project signatures remain |
| UIv2 HwirWorkspacePage | Extended | Native read-only keyboard/search UX |
| UIv2 HwirDirectedLayout | Unchanged | Uses existing bounded slice |
| HwirGraphCapture/loader | Unchanged | SHA/size/current-revision gate |
| S03GraphWindowSmoke + UX04 legacy | Unchanged | Must rerun |
| StudioRoot / route / S01-S08 pages | Unchanged | Parallel work unaffected |
| Core producer/Graphviz/SourceMap/ToolBridge | Unchanged | No new execution authority |

The choice to focus the exact selected node even when large fan-in
exists is presentation-only; the remaining upstream source/RTL
mapping cannot be inferred by names or layout.

## Status at PR creation — independent gates

| Gate | Evidence and honest state |
| --- | --- |
| Current master and existing published contract | Inspected source |
| Exact-ID / repeated-name search and next/previous | Implemented in source |
| Search cursor cancellation, stale capture and selection guard | Implemented in source; native races NotRun |
| 10k and 70-fan-in negative tests | Authored TEST-ONLY; execution NotRun |
| Legacy UX04 smoke / .NET 11 Release x64 build | NotRun locally |
| Actual accepted HybridCPU loaded Graph | NotRun for this diff |
| Native screenshots at 1366x768 / 1440x900 | NotRun |
| 100/125/150/200% DPI, Narrator, HC, pointer/keyboard | NotRun |
| UI-action p95, memory, event timing, no ambient EDA | NotRun |
| External approved one-use Graphviz | Blocked on host contract |
| Exact Source/C#↔RTL cross-probe | Blocked on producer-owned map |
| Accepted independent HW verification | Unqualified/NotRun |

This source review cannot promote the stage to fully verified or
completed: formal owner/verification claims are out of UIv2 scope.
Reported user application startup applies only to merged baseline.

## Native operator acceptance checklist (Windows 11 x64)

~~~powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
~~~

Open a real accepted publication, verify exact ID find and
case-insensitive repeated-name cycling; inspect visible 1/N
position, F3 wrap, Shift+F3 reverse and empty search. Verify that
Find works on a node outside the current graph page and clears
collapsed/port scope so the exact node is visible. Check focus
when one selected node has more than 56 incoming edges; no invented
links or wrong endpoint allowed. Switch A→B mid-search (same
display name but different ID), reject wrong SHA, cancel search,
change selection mid-worker and confirm no stale callback.

Capture native screenshots, UIA/Narrator tree, DPI theme checks,
actual process start instrumentation and measured latency/peak
memory on Windows. Local environment has no dotnet/WinUI runtime:
**do not claim these tests ran**.

After merge update the stage strategy implementation statuses only
with the corresponding source and QA facts; do not erase prior
NotRun/Blocked evidence. This PR includes that strategy update.


## CI observations for Draft PR #30

At the PR head initially checked (a3e9479d2df9a90ef6ab90a849a6f28b20516b9f),
GitHub Actions reported:
- [UIv2 Windows build and smoke run 44159233713](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159233713):
  job 134308251409 => **Failure**, steps unavailable.
- [External tools no-EDA validation run 44159233723](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159233723):
  job 134308252589 => **Failure**, steps unavailable.

For both jobs, the GitHub job-step endpoint returned empty steps and
the downloadable job log returned **HTTP 404 BlobNotFound**. Exact
failure cause remains **Unknown**: do not attribute to compiler,
test assertions, Windows runner provisioning or security policy
without recovered logs. These red CI statuses do not make authored
smoke assertions a PASS, nor prove the hardware unsafe. Real Windows
restore/build/smoke and native QA evidence remain required.
