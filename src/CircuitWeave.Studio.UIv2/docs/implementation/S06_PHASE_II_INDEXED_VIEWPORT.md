# S06 phase II — indexed multi-row waveform viewport: implementation ledger

**Baseline:** `master` at `ee0f999c6f9a449fb2e30d9985c6a9fd9a938757` (2026-11-17).
**Repository boundary:** only CircuitWeave.Studio. No CircuitWeave/Core changes.
**Status:** code prepared for Draft PR; Windows compile/GUI/security validation separately NotRun until CI/operator evidence exists.

## Actual admitted data and limits

| Read-only type (real source) | Fields and admitted meaning | Missing authority |
|---|---|---|
| `StudioWorkspaceSession` / `StudioWorkspaceLoader` | `ProjectPath`, `Project.ProjectId`, `Artifacts`, `Signals`, `Timeline`, `RetireTraces`, `Diagnostics`; publication admitted through `studio.project.json`, size/SHA/path containment checks and accepted snapshot | No hardware verification assertion implied by accepted bytes |
| `StudioArtifactInspection` / `StudioWaveformArtifactSelection` | Artifact ID/kind, absolute contained path, declared and observed SHA-256 and size; `IsCurrent` against accepted session | No real simulator-run identity just from SHA |
| `StudioVcdTimeline` | `Catalog`, up to 100k ordered `Transitions` as raw `ulong` ticks, `LastTimestamp`, `Truncated`. **No `Timescale` field** | No physical units or complete indexed tail without pinned VCD |
| `PinnedVcdIndex` / `VcdTimelineIndex` | SHA-bound VCD bytes, signal codes/scopes, `LastTimestamp`, optional parsed `VcdTimescale.FemtosecondsPerTick`; existing `VcdRangePage` up to 100 events in pinned API | Neither independent evidence nor run attestation |
| `StudioRetireTraceDocument` | Candidate/Unqualified Golden/RTL observations | No exact accepted cycle/retire-to-VCD correlation contract |

**Input categories:** admitted published VCD is the only UIv2 waveform source. No operator-selected file or bundled demo is automatically imported; the synthetic smoke VCD is test-only. Ambiguous same-basename artifact association, missing declared hash/size, catalog disagreement, refused/reopened/stale workspace block indexed access. Failure never discards the separately retained accepted workspace.

## Implemented code and ownership

1. `src/CircuitWeave.Studio.Traces/VcdIndex/VcdIndexedReader.cs` adds `ReadCarryInAsync`: only an actually observed prior event, from a per-code checkpoint (not an unsafe global checkpoint). Scan is capped at 32 MiB per query; failure to establish carry-in yields `Complete=false` and Unknown, never inferred constant.
2. `src/CircuitWeave.Studio.Traces/VcdIndex/PinnedVcdSummary.cs` adds `ReadViewportAsync`: 1–16 exact distinct IDs, one inclusive window, up to two concurrent readers, SHA revalidation before and after the complete batch, exactly 100 indexed events maximum per row, no trust elevation. Partial continuation remains explicit. The group publishes atomically or fails.
3. `Waveforms/WaveformIndexedViewport.cs` is a pure bounded projection (<=16 row inputs; UI pages at 8) that rejects identity/width/order/interval discrepancies, rejects interpolation past partial pages, conservatively treats the last displayed same-tick sample as non-final when a continuation exists, and uses `BigInteger` to avoid overflow converting only SHA-checked indexed timescale to exact physical units.
4. `Views/SimulationWorkspacePage.cs` keeps the existing preview and native Reactor canvas and upgrades it to an asynchronous single-ticket indexed multirow viewport. Snapshot/revision/index/window/IDs/cancellation must all match before atomic swap. A common horizontal ScrollView owns ruler and all rows; pinned rows are bounded/page-recycled, explicit order-up/down actions provide accessible reorder, and legacy `WaveformSignalHierarchy` supplies scope tree/aliases. Cursor inspector uses exact row values after indexing, never extends preview into the tail. A/B markers snap to observed edges, Prev/Next never infer unseen edges; UI-only bookmarks/range selection, indexed transition table and collapsible source disclosures are provided.
5. `CircuitWeave.Studio.UIv2.csproj` links the **unchanged pure** legacy hierarchy source; the old WinUI executable and its tool host remain untouched.
6. `tests/CircuitWeave.Studio.UIv2.Smoke/WaveformSmoke.cs` now exercises a temporary real-on-disk **test-only** VCD through the production pinned reader: three-row independent values, same-tick aliases, X/Z, unknown before first sample, exact units and no-timescale, uint64 maximum, partial continuation, duplicate IDs, wrong/stale SHA and cancellation. It asserts no simulator authority.

## Legacy reuse matrix

| Original consumer | Decision | Reason |
|---|---|---|
| `WaveformSignalHierarchy.cs` | **Reuse unchanged, source linked** | Bounded scope graph/alias notices; no parser, process, or standalone host |
| `WaveformTimelineProjection.cs` | **Adapt principles, not duplicate** | Exact tick-ruler/marker/dense patterns; UIv2 already owns `WaveformPreviewIndex` |
| `WaveformTimelinePanel.cs` | **Selective adaptation** | Native Canvas and bounded row practice, but no second WinUI workbench |
| `WaveformViewerPreviewPanel.cs` | **Reference only** | Existing explicit viewer policy, but UIv2 cannot authorize launches |
| `ToolCenterHostSession.cs` | **Reject autonomous import** | Approval/runtime lifecycle requires separate Studio UX/security integration |

## Status by the ten requested tasks

| Task | Status | Evidence / remaining gate |
|---|---|---|
| 1. Input semantics and origin | **Completed** (contract audit) | Preview vs indexed Timescale documented; run authority absent |
| 2. Indexed synchronized multi-row and carry-in | **Completed in code; Windows validation NotRun** | New reader, SHA-bound concurrent batch, atomic snapshot/revision swap |
| 3. Signal tree, aliases, pin/reorder | **Partial** | Pure legacy hierarchy linked; scope search/paging, up/down reorder and exact-code search; drag gesture and arbitrary multi-select not implemented |
| 4. Shared time axis and units | **Partial** | One raw-tick ruler, exact SHA-indexed physical unit formatting, A/B snap; native scroll/DPI verification NotRun |
| 5. Paging/virtual rows/density/performance | **Partial** | 8-row recycler, 64 pinned maximum, 100 events per indexed row, explicit partial/dense states; measured p95/RSS NotRun |
| 6. Retire/first mismatch | **Blocked — producer-owned** | No digest-bound retire-to-VCD timebase/signal mapping, no inferred equivalence |
| 7. External GTKWave handoff | **Blocked — security/host integration** | No implicit launch, no independent executor. One-use pinned-host QA not available in UIv2 |
| 8. Content-first waveform composition | **Completed in source; GUI acceptance NotRun** | Visible synchronized plot, Details disclosure and exact table |
| 9. Navigation/bookmarks/range selection | **Partial** | Fit/zoom/pan/Go/observed Prev/Next/A-B/bookmarks/UI-only range; drag reorder and high-DPI validation NotRun |
| 10. Negative QA | **Partial** | Programmatic fixture added; Windows build, 1366x768/1440x900, UIA, screenshot, p95 remain NotRun |

## Producer-owned contract required for retire/cycle lanes

A future independent accepted document must include schema/version, project ID, accepted publication revision, **RTL artifact SHA-256**, **VCD artifact SHA-256**, admitted simulation-run ID plus stimulus/toolchain digests, reset/clock edge model, VCD timescale/time origin, Golden oracle version/digest, exact signal and retire-ID maps with cardinality/uniqueness, candidate expected/observed values and their precise VCD tick. Invalid/ambiguous/partial/cross-revision links **must block**, and all comparisons remain candidate/unqualified until independently verified. This document is a proposed DTO contract, **not** a claim that Studio or the producer currently publishes it.

## Security and acceptance evidence

- **Build:** NotRun locally: this execution environment has no `dotnet` installation and no Windows WinUI runtime. Initial GitHub Windows build workflow [run 44145701823](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44145701823) reported **Failed** within seconds, but the connector returned **no job steps** and job-log download returned HTTP 404 BlobNotFound. **Cause unknown; not a compiler diagnostic or smoke failure.** Suggested Windows command: `dotnet restore CircuitWeave.Studio.UIv2.slnx && dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64`.
- **Smoke:** NotRun locally. Suggested: `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release`, plus existing `CircuitWeave.Studio.VcdIndex.Smoke` and `CircuitWeave.Studio.Smoke`. A green workflow is evidence only for steps actually executed.
- **Windows GUI:** NotRun. Run accepted HybridCPU publication, screenshot 1440x900/1366x768, DPI 100/125/150/200, Dark/Light/High Contrast, keyboard/UIA/Narrator, horizontal/vertical scroll, multi-row zoom/pan, 8–16 pins, cancellation/re-open, selected exact value, p95 and RSS measurements. Before/after screenshots currently unavailable.
- **Security/Tool:** No new process or registry code. Initial [external-tools workflow run 44145701876](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44145701876) reported **Failed** without reported job steps/log (404 BlobNotFound). Root cause unknown; no negative-tool test result can be inferred. Native no-EDA-process instrumentation NotRun. Existing `ExternalViewerPolicy` test code refuses launch.
- **Evidence:** Synthetic smoke data must not be reported as producer hardware or verified simulation. Completion labels require independent Windows execution and observability.

## Operator tasks for native acceptance

1. Open accepted HybridCPU `studio.project.json`, switch to Simulation: preview eight rows and common ruler immediately.
2. Click **Index VCD**, wait for accepted SHA revalidation, fit entire indexed file and pan beyond preview; all visible rows reload together.
3. Scope browse/filter, pin an alias, reorder and page rows; compare values, unknown and X/Z at exact cursor.
4. Snap A/B, inspect signed-free raw tick delta / trusted physical units, use bookmarks, range selection and exact transition table; exercise dense/partial pages.
5. Modify test copy of VCD or reopen a different snapshot while a query is running: stale results must never replace the new view.
6. Confirm tab navigation and passive waveform actions launch **zero** EDA or viewer processes; GTKWave remains Blocked without separate approved one-use host.
