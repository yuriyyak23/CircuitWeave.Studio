# S06 — follow-up iteration: exact cursor probe, large-catalog signal search, adaptive viewport

**Base:** `master` at `e0833c4a69992cad8b5f925e6ab4df22dbbfaace` (2026-11-17).
**Ownership:** CircuitWeave.Studio (Studio.Traces + UIv2 + pure smoke); no CircuitWeave/Core or old WinUI modification.
**Source:** [06-SIMULATION](../strategy/06-SIMULATION.md), [SHARED-UX](../strategy/SHARED-UX.md),
[DATA-AND-TRUST](../strategy/DATA-AND-TRUST.md), [ACCEPTANCE](../strategy/ACCEPTANCE.md).

## Actual source contracts and exposed problem

- `StudioWorkspaceSession.Timeline` is bounded published preview, raw `ulong` ticks, no timescale.
- `StudioWaveformArtifactSelection` captures the unique inspected, manifest-linked VCD path/size/SHA only within a current accepted workspace. `PinnedVcdIndex` and `VcdTimelineIndex` hold code aliases, validated `LastTimestamp`, optional accepted VCD timescale. SHA integrity **does not attest simulator execution**.
- `VcdRangePage` returns at most 100 SHA-checked events per pinned request, with a continuation; a first page of a dense multirow viewport does **not** establish cursor value beyond that page.
- `VcdIndexedReader.ReadCarryInAsync` is **strict-before** start and cannot be used unchanged to answer at the exact start tick, particularly for multiple same-tick events or `ulong.MaxValue`.
- `StudioRetireTraceDocument` exists but lacks a producer-owned exact VCD clock/time/RTL/Golden signal/retire relationship; no candidate first-mismatch alignment is inferred from similar names. `ToolCenterHostSession` and GTKWave integration are still legacy-specific and require a separate approved one-use host in UIv2.

## This iteration: implemented source

| File | Read-only change |
|---|---|
| `src/CircuitWeave.Studio.Traces/VcdIndex/VcdIndexedReader.cs` | Share bounded predecessor scan for two distinct operations: strict-before carry-in and inclusive at-or-before cursor. Only per-VCD-code sparse checkpoints; preserve same-tick file order and `ulong.MaxValue`, 32 MiB scan budget yields `Complete=false` rather than value invention |
| `src/CircuitWeave.Studio.Traces/VcdIndex/PinnedVcdSummary.cs` | `ReadCursorAsync` surrounds inclusive query with two whole-file SHA-256 validations, exact name and timestamp bound; no simulator process |
| `src/CircuitWeave.Studio.UIv2/Waveforms/WaveformCursorResolution.cs` | Pure tri-state `Observed`, `BeforeFirstObservation`, `Unresolved` for preview/index/probe; partial continuation cannot turn unknown into asserted signal value |
| `src/CircuitWeave.Studio.UIv2/Waveforms/WaveformSignalSearch.cs` | Cancellable, no-IO, worker-only signal search; max 100k catalog, max 256-character query, max six results per page; exact ordinal `code:<VCD-code>` and prefix-scoped hierarchy, case-insensitive display-name search only |
| `src/CircuitWeave.Studio.UIv2/Waveforms/WaveformRulerProjection.cs` | Pure bounded native ruler labels adapt to 220–1600 px, suppress duplicate ticks in narrow windows, prevent end-label clipping and expose full exact tick in UIA even if visible text must be abbreviated |
| `src/CircuitWeave.Studio.UIv2/Views/SimulationWorkspacePage.cs` | Revision/ticket/cancellation-bound async signal pages and explicit `Probe exact tick` action; on value/probe identity mismatch no display; shared waveform ruler adapts to grid-allocated available width; `Zoom range` uses UI-only marked raw tick selection |
| `tests/CircuitWeave.Studio.UIv2.Smoke/` | Pure models linked into smoke project, expanded test-only on-disk VCD and synthetic large-catalog test fixtures |

**No heavy file IO, hashing, filtering 100k signals or VCD indexing in Reactor `Render()`.** The pure bounded projection for the current eight plotted rows remains as in merged S06-A/B; this increment does not silently widen the renderer's transition budget.

## Usability flows to validate natively

1. Open an accepted VCD publication via existing `StudioWorkspaceLoader`. The initial viewport still displays published preview without invoking an external tool.
2. Search within hierarchical scope; enter a display-name fragment or exact `code:!`, page six results, pin alias and inspect declared width.
3. Load explicit SHA-checked VCD index; use Fit/Go to seek an event beyond the first 100 in a dense signal. The Inspector displays **Unresolved**, not a fabricated value, until an exact indexed value is available.
4. Click **Probe exact tick** once. The worker checks VCD SHA before/after the inclusive query; the resulting value includes all same-tick transitions in file order. **Unknown** before the first real event is distinct from **Unresolved** if the 32 MiB scan cap is exceeded.
5. Change cursor/signal/snapshot while a cursor probe or catalog search is pending: old operation is cancelled and state is keyed by session, revision, index, signal and tick. Failed re-open must not discard last accepted loader snapshot.
6. Resize window 1366×768 → 1440×900 (DPI 100/125/150/200, Light/Dark/High Contrast). Plot width reacts to central grid instead of remaining a fixed 580 px; ruler and rows still use one `X` transform and one scroll viewport. Narrow labels are abbreviated visibly, with the exact untruncated tick exposed in UI Automation and top bar.
7. Mark Range start/end and click **Zoom range**: bounds are exact unsigned raw ticks. For a published VCD without a SHA-admitted timescale, the ruler never invents ns; independent execution/verification statuses remain NotRun/Unqualified.

## QA evidence and negative scenarios

- **Source-level smoke added, execution NotRun locally:** adaptive 220/580-px ruler labels and exact uint64 endpoint, temporary test-only VCD covers same-tick `0/1` aliases, `X/Z`, value at tick 0, value beyond 100 events, unsigned max timestamp, missing timescale, stale/changed SHA, strict ordinal signal IDs, duplicate names, cancellation. The pinned decoder canonicalizes X/Z to uppercase; on-disk fixture expectations follow that contract. Synthetic 15/100k catalogs cover exact-code filter, scope boundaries, deterministic six-signal pages, sparse match at the last entry, oversized query/catalog rejection, and cancelled worker.
- **Build:** NotRun locally (Windows/.NET 11 SDK absent in connected execution runtime). Windows Actions for this branch reported **Failed** ([UIv2 run 44154916761](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44154916761), [External Tools run 44154916833](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44154916833)), with no available job steps/logs in connector (prior attempts returned HTTP 404 BlobNotFound). **Cause unknown — not established as a compiler error.** Windows commands: `dotnet restore CircuitWeave.Studio.UIv2.slnx`; `dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64`.
- **Smoke:** NotRun locally; `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release`, `dotnet run --project tests/CircuitWeave.Studio.VcdIndex.Smoke -c Release`.
- **Windows GUI/UIA/Narrator:** NotRun; no captured screenshots or p95/RSS. Native QA and external-tools no-process assertions must be executed on an accepted HybridCPU publication.
- **Security/Tool:** No executor, untrusted source parser, independently fabricated proof or auto-launch. Native no-EDA-process check NotRun; GTKWave remains blocked without approved host.
- **Evidence:** Fixture observations are for tests only; no actual hardware run, qualification or independent verifier results claimed.

## Completion by requested phase

| Strategy item | Status after this increment |
|---|---|
| S06-A bounded preview and pinned Canvas | Existing merged; retained |
| S06-B indexed multirow + cursor value | **Improved in code** — explicit precise inclusive probe, no silent promotion of partial pages; native verification NotRun |
| S06-C candidate retire / first mismatch | **Blocked** on producer-owned digest-bound RTL, VCD, Golden, clock/reset, retire-ID and timebase correlation |
| S06-D approved external GTKWave / Surfer | **Blocked** on one-use pinned ToolCenter host integration and native security QA |
| S06-E scale/search/keyboard/UIA/perf | **Partial** — 100k worker signal search, reactive plot width, UIA text/actions; p95 native scroll, keyboard/drag, 1366/1440 screenshots and accessibility QA NotRun |

## Open follow-ups

True bounded backwards/forwards indexed edge navigation across pages, selected-page continuation handling for arbitrary multirow dense intervals, drag reordering/multiselection, automatic cursor mouse gestures, physical-time ruler label collision avoidance, sample-trace QA, approved external viewer, and producer-owned retire correlation are **not** declared completed by this PR.

## Integration note

Before merge, compare branch to current `master`, preserve UIv2 navigation routes S01–S08 and old WinUI, and read any GitHub Actions job logs if available. A workflow displaying `failure` without job steps/log is **Failed / cause unknown**, not a proven compiler diagnostic.
