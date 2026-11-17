# UX07 implementation evidence — bounded VCD Waveform Timeline

> Draft implementation branch `feat/ux07-bounded-vcd-timeline-20261115`, initially inventoried against `master` `ec37538e9de4d4ad7b784d544adbebc14ca42471`, then rebased onto `master` `81619ce1a7bd0d8293a8340d598f897502ab32c4` after concurrent UX00 merges (2026-11-15). **Not a completed or verified UX07 phase.** No Windows host, .NET SDK or real UI automation runner is accessible from this session.

## Baseline inventory and architectural diff

- Normative: [UX07-waveform.md](UX07-waveform.md), [README.md](README.md), [ARCHITECTURE_GUARDS.md](ARCHITECTURE_GUARDS.md), [DEPENDENCY_GATES.md](DEPENDENCY_GATES.md), [BASELINE_PROBLEMS.md](BASELINE_PROBLEMS.md), [AUDIT_2026-11-15.md](AUDIT_2026-11-15.md), [TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md). All checked against the exact initial `master` SHA above, not an earlier roadmap summary.
- Existing WinUI source: `Components/WorkbenchContent.cs` Waveforms tab displays paged 80-row signal and transition tables. `Components/ExternalTools/WaveformViewerPreviewPanel.cs` already owns local SHA-checked indexing and approved GTKWave launch. Neither launch policy nor that panel was edited.
- Read-only upstream public contracts: `StudioWorkspaceSession.Signals`, `StudioWorkspaceSession.Timeline`, `StudioWaveformArtifactSelection.CaptureVcdIndexAsync`, `PinnedVcdSummary.RequireCurrentAsync`, `VcdTimelineIndex.Timescale`; `StudioVcdTimeline` **does not contain timescale** and caps preview at 100,000 transitions. `VcdIndexedReader` provides a separately paged exact signal query; no extended parser implemented.
- Existing samples/tests: `samples/HybridCPU/scalar_addw.sample.vcd`, `tests/CircuitWeave.Studio.Workbench.Smoke`, `tests/CircuitWeave.Studio.VcdIndex.Smoke`, `tests/CircuitWeave.Studio.EXT03.LargeWaveform`. All outside WinUI; untouched.
- Baseline CI: querying workflow runs for `master` returned 0 and combined commit statuses empty. No CI claim is made.
- Code change: new `WaveformTimelineProjection` creates one per-snapshot in-memory code-keyed index **off the UI thread** from already published bounded transitions (cancellation and session-identity guard); slices are bounded at 8 rows × 96 visible transitions, with exact tick coordinate mapping and dense fail-closed fallback. `WaveformTimelinePanel` uses Reactor Canvas/Line/TextBlock, one shared scroll host for ruler and rows, immutable session-aware UI selections, explicit time control and no file I/O in Render. Existing old tables remain mounted immediately below for rollback.
- Explicit user-only export: `Microsoft.Windows.Storage.Pickers.FileSavePicker`, new `.svg` image only with `FileMode.CreateNew`; no changes to VCD/artifact files. If a SHA-index was loaded, revalidate it before writing. Source and unqualified notice are visibly embedded; this is not evidence.

## UX-ID matrix

`Implemented` below means **code exists**, not that the Windows build or click-through has passed. `Partial` means a necessary limit or dependency remains. No phase checklist checkbox has been checked off.

| UX-ID | Status | Code / evidence and check |
|---|---|---|
| UX-121 | Implemented (unverified) | `WaveformTimelineProjection.Slice`, `WaveformTimelinePanel.DrawRow`; exact transition positions, 8×96 cap; local 100k self-check authored but NotRun |
| UX-122 | Partial | Ruler and rows share one scroll host and interval with pan buttons, but native horizontal scroll interaction needs GUI confirmation |
| UX-123 | Implemented (unverified) | Zoom ± powers of two and Fit range; inspect exact boundary calculation; Windows click-through NotRun |
| UX-124 | Implemented (unverified) | Tick cursor and `Time` in exact VCD units when index supplies timescale; absent scale visibly unavailable |
| UX-125 | Implemented (unverified) | Markers A/B from cursor, clear and vertical guides; click-through NotRun |
| UX-126 | Implemented (unverified) | `BigInteger` unsigned tick subtraction and exact magnitude-unit formatting; synthetic overflow check authored but NotRun |
| UX-127 | Partial | Paged published-scope browser, not a native hierarchical TreeView with node expansion |
| UX-128 | Implemented (unverified) | Case-insensitive full names plus ordinal VCD code search, paged at 20; local check authored |
| UX-129 | Implemented (unverified) | Eight bounded pin slots stored only in Reactor state; no artifact mutation |
| UX-130 | Partial | Deterministic published module/scope grouping, paged 8 scopes; no multilevel scope TreeView |
| UX-131 | Implemented (unverified) | Raw binary; hex/decimal only if all 0/1, width exact and ≤256; X/Z/width mismatch explicitly unavailable |
| UX-132 | Implemented (unverified) | Distinct 0/1 high/low and X/Z/? labels, raw values in Inspector; no zeroing or interpolation; local check authored |
| UX-133 | Implemented (unverified) | Each vertical edge comes from a published `StudioVcdTransition`; dense rows decline to draw instead of sampling invented edges |
| UX-134 | Partial | Exact next/previous for bounded preview, excluding current tick; later data beyond truncated preview requires existing paged index reader |
| UX-135 | Partial | Exact nonnegative tick Go-To validates preview bounds; physical unit timestamp input requires upstream timescale and future work |
| UX-136 | Partial | SHA-checked `VcdTimelineIndex.Timescale` loaded only after explicit user action and unique artifact binding; until then labeled ticks |
| UX-137 | Implemented (unverified) | Alias labels by **identical VCD code**; no name-based net identity or cross-layer proof |
| UX-138 | Implemented (unverified) | Inspector: scope, width, kind, VCD code, exact time/current prior observed value, source notice |
| UX-139 | Implemented (unverified) | Pins/search/selected signal and markers kept only in UI state, cleared on workspace object change |
| UX-140 | Implemented (unverified) | New SVG viewport image with scale/ticks/source notice and CreateNew safe write; actual picker/visual validation NotRun |
| UX-141 | Partial | Clear context notice points to the **existing** GTKWave approved action; direct handoff from row was deliberately not wired without a typed navigation API |
| UX-142 | Implemented (unverified) | WorkbenchContent original paged signal/transition tables retained unchanged below new panel |

## Additional traceability / evidence constraints

- Published alias = same VCD `VcdCode`, **not** an admitted RTL/net equality. The chosen wave comes from a unique inspected artifact with matching catalog; ambiguous source association disables indexing. Current `StudioWorkspaceSession` does not expose a complete bit-range/digest-bound `net-to-signal`/formal-witness relation in this view. Cross-layer navigation is **Blocked (outside WinUI scope)** rather than invented.
- Cursor Δt is **UI-derived**, not a simulator-observed transition or a formal witness; unqualified evidence and unreadable physical time are textually labeled.
- `SnapshotWarning` blocks export/index operations. A session object replacement immediately ignores prior selections, cached timescale and pin state; effect cleanup cancels in-flight SHA indexing. Watcher/manual precedence remains owned by existing `WorkbenchLoadGate`; no alteration made.
- Missing/corrupt VCD: no fabricated samples when `Timeline == null`; legacy signal table remains. Truncated previews and dense intervals explicitly state limits. Unknown at start stays unknown.
- Untrusted artifact bytes are never executed. No `Process.Start`, no custom parser, no native GUI launch, no evidence qualification, no changed ToolProviders/pins/consent or other projects.

## Checks / commands and status (actual)

| Gate | Command / conditions | Status |
|---|---|---|
| Release Windows build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** — Linux container, dotnet absent, no Windows host |
| Existing Workbench smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** — SDK absent; external tests untouched |
| VCD-index smoke | `dotnet run --project tests/CircuitWeave.Studio.VcdIndex.Smoke/CircuitWeave.Studio.VcdIndex.Smoke.csproj -c Release` | **NotRun** — SDK absent |
| WinUI-local synthetic checks | In the Waveforms tab, click **Run UX07 local projection checks**; includes alias, X/Z, missing prior sample, exact Δt and 100k dense path | **NotRun** — WinUI runtime absent. Synthetic only, not hardware evidence |
| GUI / keyboard / Narrator | Load valid/empty/corrupt/stale snapshot, use Tab/Shift+Tab, seek, pin, pan, export, navigate back | **NotRun** — Windows GUI unavailable |
| Light/Dark/High Contrast/100–200% DPI | Switch Windows themes and DPI on host; ensure marks and labels readable and export content legible | **NotRun** |
| Large real published VCD | 100k+ preview transitions, 100k signal catalog, measure p95 UI latency, realized XAML elements, RSS and smooth pan/zoom | **NotRun** — bounded source inspected only; no measurement |
| Security / launch audit | Open Waveforms, zoom, index and export, verify no EDA process; external handoff still requires pins and single-use approval | **NotRun** — code path has no launch call |
| Static GitHub change-scope review | Compare head to original SHA; require every changed path prefix `src/CircuitWeave.Studio.WinUI/` | **Run in PR creation verification** |

## Windows acceptance still required

Load a real published VCD and verify exact X/Z, simultaneous timestamp edges, aliases, timescale with `10 ns` and `1 ps`, missing timescale, width 1/256/>256, >100k transitions, multiple same-name publications, corrupt files, sample and loaded snapshot revision races. Test cursor/marker delta including `ulong.MaxValue`, dark/high-contrast and Narrator UIA labels. Verify SVG is well-formed and never overwrites existing file; test cancel and read-only directory failures. Confirm GTKWave is not launched except via existing one-use approved handoff. If any compile/API mismatch is discovered, **leave this draft unmerged** and correct only WinUI files.

## Scope, risks, and rollback

Risk areas: uncompiled Reactor `Canvas/Line` API/WinAppSDK file-picker integration, UIA for overlaid shapes, nested outer ScrollView, theme brush availability, per-snapshot `UseEffect` cleanup, large catalog filtering, no actual visual/perf measurements. Not all 22 tasks are complete; UX-122/127/130/134/135/136/141 and direct cross-layer navigation are explicitly partial or blocked.

Rollback: remove `Component<WaveformTimelinePanel,...>` call from the Waveforms case in `WorkbenchContent.cs`; the old paged table is unchanged. Delete three new WinUI-only C# files and this evidence doc, or revert the separate PR. Published artifacts, immutable snapshots, ToolProviders and compiler contracts are unaffected.
