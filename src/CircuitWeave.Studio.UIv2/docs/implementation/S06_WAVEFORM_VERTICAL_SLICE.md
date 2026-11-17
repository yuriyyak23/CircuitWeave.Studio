# S06 — Simulation & Waveforms: implementation evidence and next gates

**Scope:** UIv2 only, branch `feat/uiv2-s06-waveform-canvas-20261117`.
**Trust:** published observation preview, never actual simulator-run attestation or hardware proof.
This is an **implementation record**, not a statement that the strategy's full S06 DoD passed.

## Re-checked master baseline (2026-11-17)

- `SimulationWorkspacePage` showed 8 text-only samples (up to 12 transitions each).
- `ObservedTimelineModel` was a per-signal bounded preview, not a canvas or indexed multitrace view.
- `StudioVcdTimeline` exposes `ulong Timestamp`, code, values, preview truncation and last tick, **no timescale**.
- `VcdTimelineReader` caps preview at 100,000 observations; `VcdIndexedReader` + `PinnedVcdSummary` offer SHA-checked, paged exact-signal range queries; a page is at most 100 transitions through the pinned wrapper.
- `StudioWaveformArtifactSelection` captures a specific inspected VCD artifact; `ExternalViewerPolicy` intentionally grants no launch capability in UIv2.
- Legacy WinUI has `WaveformTimelinePanel` and `WaveformTimelineProjection` including explicit approved-viewer panel integration, but UIv2 must not import a second executable launcher.
- `StudioWorkspaceLoader` alone admits `studio.project.json` and creates `StudioWorkspaceSession`; UIv2 never accepts arbitrary source JSON.

## This PR: S06-A preview vertical slice and bounded S06-B inspection

- New `WaveformArtifactAssociation`: unique catalog/name/digest/byte-length match of inspected VCD; duplicate basename, incorrect SHA or size and drift refuse to associate observations with an artifact. This is a byte-identity gate, not source attestation.
- New pure `WaveformPreviewIndex`: worker-built VCD code index, validates ordered uint64 ticks and declared alias widths, restricts index to 100k published preview transitions; 8 visible rows and max 96 changes/row at Render. Dense intervals are explicitly marked, not falsified by thinning. Same-tick changes are retained in input order.
- Main `SimulationWorkspacePage` has a tick ruler and native Reactor `Canvas`/`Line` digital waveform rows. Left-side name/code search, 10-row signal pages, eight initially visible/pinned signals, selectable rows, Fit, zoom around cursor, half-window pan, exact-tick Go, observed previous/next event and A/B tick delta. X/Z/Unknown are explicit; aliases share VCD codes; multibit vectors retain their exact raw bits in the inspector. Unknown preceding the first observed transition remains Unknown.
- All range geometry uses `decimal` ratios and `ulong` timestamps, without floating-point tick addition, rounded integer units or fabricated ns; zero-duration is not expanded. Preview truncation limits the visible range to the final preview event, **not** the full VCD `LastTimestamp`.
- One manual `SHA-checked VCD index` action calls the existing `StudioWaveformArtifactSelection` /`PinnedVcdSummary` from an inspected, unique manifest VCD. Separate selected-signal indexed pages (up to 100 exact observations and authenticated continuation) are read explicitly with cancellation and snapshot guards; a partial page is **not** drawn as a complete signal or asserted to contain prior state.
- `SessionPageProps.Revision` is passed from the accepted `DocumentWorkspace` revision on the simulation route; worker results are discarded when the session object/revision no longer matches. Index reads re-hash the selected file, refuse changed bytes, and do not execute tools.
- The prior text-transitions representation remains available behind **Text fallback**. A missing project, missing VCD, refused data, stale session and indexed query failure produce explicit safe states.

### Data origin and limits

Only `StudioWorkspaceSession.Timeline` and inspected manifest `Artifacts` are read. In UIv2, the source is **published/inspected VCD bytes, run provenance unproven**. There is no local standalone selected-VCD import flow and no bundled demo auto-load in this view. A test-only VCD is not a producer simulation. Existing `StudioRetireTraceDocument` remains candidate / Unqualified; the new timing canvas does **not** compute Golden/RTL first mismatch or equivalence.

`StudioVcdTimeline` contains no timescale, so the canvas is **ticks only**. When the user explicitly requests a SHA-checked index, `VcdTimelineIndex.Timescale` can be inspected, but physical-unit labels and conversions are not silently added to the preview. Tool status is **Blocked** for UIv2 external viewer handoff: `ExternalViewerPolicy.IsAuthorizedForLaunch` remains false. Passive tab navigation starts **zero intentional external EDA commands**; native process instrumentation is still required to certify that property.

## Pure smoke: synthetic/test-only negative scenarios

`tests/CircuitWeave.Studio.UIv2.Smoke/WaveformSmoke.cs` contains checks for:
- unknown before initial sample; alias code identity; exact X/Z/bus values; same-tick ordering and strict transition navigation;
- `ulong.MaxValue`, one-tick/zero-tick windows, anchor zoom/pan and no overflow; invalid raw ticks or physical units;
- truncated preview and zero transitions; dense >96 per-signal changes; bounded 100k timeline; over-cap, unordered, wrong-width and incompatible aliased declarations;
- canceled worker projection; duplicate VCD artifact basename, wrong or missing SHA/size and catalog drift; UIv2 external viewer authorization always false.

**Execution status at authoring:** NotRun locally (the available Linux runner has no `dotnet` executable). GitHub Actions reported failure immediately without step details; this cannot be treated as a source-build diagnostic or a passing test. These are authored tests, **not reported passing tests**.

## Reproduction / release QA

From the repository root on a Windows 11 x64 host with SDK from `global.json`,
Windows SDK 22621 and the pinned Reactor/WindowsAppSDK packages:

```powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release -p:Platform=x64 -- --project C:\path\to\publication\studio.project.json
```

Run negative GUI smoke: NoProject, NoArtifact, stale/wrong SHA or size, canceled indexed read, ambiguous VCD filename, empty VCD, 100k/large index, same-tick transitions, no timescale, High Contrast/light/dark, keyboard/UIA/Narrator at 1366×768 and 1440×900, DPI 100/125/150/200%. Compare before/after screenshots. Collect named Windows-host hardware, p95 timestamp query/zoom/pan latency, dispatcher responsiveness and memory. **No screenshots, Windows GUI tests, native process instrumentation or p95 numbers have been collected in this execution.**

## Follow-up slices: not included / no PASS claim

1. **S06-B2:** multi-row paged indexed viewports with validated carry-in value/history, atomic row updates and cancellable ticket identity for every row; native scroll/zoom wheel, responsive raster canvas and large-file benchmark.
2. **S06-C:** read-only retire/cycle lane and candidate first-mismatch only after the producer supplies exact trace/clock/identity mapping. Without it: Unqualified / NotRun and no inferred equivalence.
3. **S06-D:** separate security-reviewed adapter to existing ToolCenter approved host/session, explicit per-attempt consent, pinned GTKWave/Surfer binary and VCD hash, revocation and cleanup. **Do not add Process.Start to UIv2**.
4. **S06-E:** interactive accessibility/focus/Narrator/keyboard and native UIA, 1366×768 + 1440×900 screenshots, DPI/theme, 100k benchmark and memory/p95 evidence; retain textual fallback through QA.
5. **Upstream CircuitWeave (separate producer PR only with authorization):** typed run identity, RTL/stimulus/toolchain/clock-reset/retire scope and immutable published timescale/trace relationship with schema and refusal tests. Do not fabricate these fields in Studio.

## Status axes (no cross-promotion)

| Gate | Status | Evidence |
|---|---|---|
| GitHub source changes | Implemented, not build-qualified | Commit / PR diff |
| .NET 11 Release build | **NotRun locally; CI failure, untriaged** | SDK absent locally; GitHub Actions jobs report failure but expose no readable steps/logs |
| Pure S06 smoke | **NotRun locally; CI failure, untriaged** | Tests authored; GitHub Actions does not expose a passed test result |
| Windows GUI, screenshot, DPI, UIA/Narrator | **NotRun** | Windows runner/host screenshots unavailable |
| External GTKWave/Surfer viewer | **Blocked** | No UIv2 approved handoff connected; no launch claim |
| Independent Golden↔RTL hardware verification | **NotRun / Unqualified** | No independent evidence, no inferred first mismatch |

Do not use this PR as a hardware verification certificate.
