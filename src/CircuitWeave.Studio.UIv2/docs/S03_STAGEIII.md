# S03 Stage III — bounded graph exploration

Date: 2026-11-17. Studio-only change after merged PR #16.
This ledger documents source and proposed QA, not compiled/verified hardware.

## Actual baseline

Master: e0833c4a69992cad8b5f925e6ab4df22dbbfaace.
PR #16 merged: 945de1407d60b56dcc8e9aef8617e5c7cec94379.
Reviewed strategy/03-HWIR.md, DELIVERY-PLAN.md, ACCEPTANCE.md and actual
HwirGraphProjection, HwirDirectedLayout, HwirWorkspacePage, HwirGraphCapture,
StudioWorkspaceSession and legacy projection consumers.

The shared HwirGraphProjection.Index already owns exact unique identities,
valid directed edge admission, module/kind/instance order and issue previews.
Its Project method used to select the FIRST 56 matching nodes only. Thus a
10k-node graph had bounded native controls but no ordinary next/previous
graph window navigation. No second index is introduced.

## Implemented source changes

1. Add optional windowOffset parameter to the existing shared Index.Project
   AFTER its existing CancellationToken parameter. Positional and named
   legacy calls are unchanged. A cancellable enumeration computes exact
   number of matching unique published node IDs, retains only 56 native
   nodes and clamps an offset beyond the end to the last nonempty window.
   An empty/unknown scope remains empty, with no fallback or guessed IDs.
   Slice now carries exact MatchedNodes and WindowStart. Directed edges
   still must have both unique published endpoints in this window; 96 max.
2. DirectedLayout.Arrange preserves the window/matched metadata while
   changing only presentation coordinates, never topology or evidence.
3. HwirWorkspacePage adds a pinned-background WindowOffset request, compact
   Previous/Next controls and exact interval/page counters in the status
   row, PageUp/PageDown keyboard navigation and clear automation labels.
   Scope and focus actions reset the page. Resize-aware Fit remains tied
   to the current native viewport. If the global selection is outside
   the window, show a navigation hint rather than selecting by name.
   Inspector, Graph, Table and Hierarchy share the bounded slice.
4. S03GraphWindowSmoke.cs tests 10k synthetic operations + root module,
   9,999 synthetic edges, adjacent non-overlapping windows, last-page
   clamp, exact match counts, equal display names, empty scope,
   filter narrowing, cancellation, A-to-B identity segregation and
   no phantom cross-page wiring. The existing Program.cs calls the tests.
   All fixtures are TEST-ONLY, not hardware or independent proof.

No Core change, alternate parser, source mapper, executor, native registry,
tool launch, Graphviz, UI-generated hardware semantics or verification status.
Studio still consumes only accepted immutable HWIR through the established
loader/capture. The index scan is bounded by the already admitted node count
and executes off Render. No 10k native WinUI controls are created.

## Scope boundaries and follow-ups

| Requirement | Status |
| --- | --- |
| Real windowed navigation and exact counts | Implemented in source; Windows QA NotRun |
| Selection/keyboard/pager accessibility | Implemented in source; UIA NotRun |
| Synthetic large-graph and negative QA | Authored, NotRun |
| Actual accepted HybridCPU and 1366x768/1440x900 screenshots | NotRun |
| Measured native p95, memory, DPI 100/125/150/200, Narrator, HC | NotRun |
| Source/RTL cross-probe, typed pin widths, full instance paths | Blocked on producer-owned exact contracts |
| One-use Graphviz export/layout | Blocked on approved host, no implicit run |
| Independent verification | Unqualified/NotRun, never promoted by UI |

Legacy reuse: HwirGraphProjection.Index is updated in place, and legacy
callers may omit windowOffset. Match counts are now exact, replacing the
historical first-window-plus-one approximation. Keep older WinUI/UX04
smokes in the regression run; do not claim their execution without logs.

## Required operator acceptance

From repository root on Windows 11 x64 with pinned .NET 11:

~~~powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
~~~

Open a real accepted HybridCPU 6-node graph: pager must be disabled. Open a
larger accepted graph: PageDown, PageUp, Prev, Next, exact counts, edge
Inspector, Table/Hierarchy parity; verify scope changes reset page and
filtered empty states are honest. Switch A to B mid-index/paging and confirm
no stale selection or process launch. Test wrong SHA/size/reload rollback.
Capture actual native screenshots, profiler p95/memory and UIA/Narrator
screens at requested resolutions/DPI/themes.

Authoring environment has no dotnet or native Windows GUI. Build, smoke,
screenshots, process instrumentation and runtime p95 MUST remain NotRun
until evidence exists. Do not merge Draft PR automatically.
