# EXT11 — snapshot, graph and waveform performance

## Same-corpus benchmark repeat · 2026-11-24

Revalidated manifest SHA-256 `968da08b4a80b1450c426c7bcb32165fc7a46c8645772ff4fed9348c7c6ebbc7` and its 21,507,509-byte VCD SHA-256 `cdbb60e18ff1e85b036bc94f563218a06e1e6a377e95f4ca7a687434a43d84b7`. The VCD is at `snapshots/95c6d87c97403617105285d757155caf0256147942064f5872ab41cdb082747d/candidate.vcd`; the earlier command below incorrectly pointed to a nonexistent root-level `dispatch.vcd`. Two fresh Release runs on Windows `10.0.26300` x64 / .NET `11.0.0`, 16 logical CPUs, both returned `PASS_FOR_MEASURED_STAGES_ONLY` with the same 8,911-node / 24,464-edge graph and 551,091 VCD events / 1,216 checkpoints.

| Stage | Run 1 | Run 2 |
|---|---:|---:|
| Workspace admission | 4,747 ms | 4,563 ms |
| Gross managed allocation | 1,127 MB | 1,144 MB |
| Sampled process peak working set | 477 MiB | 475 MiB |
| Snapshot revalidate/hash, 94,744,517 bytes | 317 ms | 316 ms |
| Graph CSR build | 83.7 ms | 81.9 ms |
| Injected cancellation at node 1,024 | 20.9 ms | 25.5 ms |
| VCD sparse index | 276 ms | 306 ms |
| First indexed VCD range | 1.34 ms | 0.85 ms |

The lower VCD-index times than the Nov-23 observation (1.20–1.24 s) are not treated as a product speedup: OS file cache was uncontrolled and run-to-run variation is expected. The same candidate manifest remains unqualified and is not output from current dirty Core HEAD. No Graphviz, Wellen, or EDA process ran; GUI latency and 1 GiB stress remain `NotRun`/blocked. Reproduction command below uses the verified content-addressed VCD path.

## Large local producer-corpus repeat · 2026-11-23

Ran the existing user-supplied-corpus benchmark twice against the same
absolute-path, SHA-256-pinned local candidate publication. Manifest:
`C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\dispatch-signedrem-publication-v1\studio.project.json`,
SHA-256 `968da08b4a80b1450c426c7bcb32165fc7a46c8645772ff4fed9348c7c6ebbc7`.
The publication declares 11 artifacts / 94,744,517 bytes and produces a
structural graph of 8,911 nodes / 24,464 edges. It is an unqualified local
candidate bundle, not authenticated output from the current dirty Core HEAD.

Host: Windows `10.0.26300`, X64, .NET `11.0.0` / SDK `11.0.100`, 16 logical
CPUs. Both runs exited 0 and reported `PASS_FOR_MEASURED_STAGES_ONLY`.

| Stage | Run 1 | Same-input repeat |
|---|---:|---:|
| Workspace admission | 5,383 ms | 4,487 ms |
| Gross managed allocation during admission | 1,174 MiB | 1,158 MiB |
| 20 ms sampled process working-set peak | 474 MiB | 476 MiB |
| Independent snapshot revalidation/hash | 303 ms | 270 ms |
| CSR graph build | 64.2 ms | 64.8 ms |
| 64 incident queries via CSR | 3.31 ms | 3.16 ms |
| Same 64 queries via linear control | 72.5 ms | 59.0 ms |
| Injected graph cancellation at node 1,024 | 1.43 ms | 1.44 ms |
| VCD sparse index (21,507,509 bytes) | 1,241 ms | 1,197 ms |
| First indexed VCD range | 1.70 ms | 1.50 ms |

The admitted VCD contained 551,091 events and 1,216 checkpoints; both runs
reported the same counts and checksum. Rehash covered 11 files / 94,744,517
bytes. The graph and VCD measurements are reader/index work only. OS file-cache
state was uncontrolled; these are repeat observations, not cold/warm claims or
release budgets. Sampled working set can miss short spikes and includes the
benchmark process only. Graphviz and Wellen were `NOT RUN`; no external process,
EDA execution or evidence promotion occurred. Trust stayed
`STRUCTURAL_ONLY_NOT_VERIFIED`, and the 1 GiB VCD stress case remains blocked by
the configured VCD limit.

Exact reproduction command (repeat it once for the second observation):

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj --no-restore -- --bench --project "C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\dispatch-signedrem-publication-v1\studio.project.json" --project-sha256 968da08b4a80b1450c426c7bcb32165fc7a46c8645772ff4fed9348c7c6ebbc7 --vcd "C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\dispatch-signedrem-publication-v1\snapshots\95c6d87c97403617105285d757155caf0256147942064f5872ab41cdb082747d\candidate.vcd" --vcd-sha256 cdbb60e18ff1e85b036bc94f563218a06e1e6a377e95f4ca7a687434a43d84b7
```

Supporting smaller candidate observations on the same host: the 16.6 MB
`dispatch-addiw` VCD indexed 427,355 events in 923 ms (884 graph nodes); the
`scheduler-outer-gate-refresh` graph had 2,010 nodes / 5,587 edges and passed
the injected cancellation check at node 1,024. These runs likewise do not
establish current-Core provenance. GUI render/interaction latency was `NotRun`;
loader/reader measurements do not substitute for native UI profiling.

## What is implemented

- Independent `net11.0` C# 15 console runner in `tests/CircuitWeave.Studio.EXT11.Performance/`, with no new packages, runner/registry, or shared `.slnx` changes. `dotnet run ... -- --test` is the **real test command**; this repo's smoke pattern uses executable tests, not MSTest/xUnit discovery. A successful `dotnet test` on a plain console project alone is **not** a test PASS.
- Negative controls: duplicate graph node/edge IDs, missing endpoint, long node/edge label, duplicate JSON key, malformed JSON/VCD, pre- and mid-build cancellation, cancelled paging, stale state with reused `SnapshotId`, stale VCD file and post-admission artifact/manifest mutation.
- A temporary, real-on-disk producer-shaped HWIR/manifest fixture is admitted via `StudioWorkspaceLoader`, rehashed via `SnapshotIndexReader` and cached through the **existing** `SnapshotLruCache`. This is an IO/security test, **not** a representative large-EDA measurement.
- Reproducible, explicitly labelled *synthetic regression control*: 20,001 nodes / 40,000 edges, 64 same-ID incident queries comparing existing CSR navigation to the exact linear scan. Reports elapsed time, gross GC allocated bytes and process working set/peak. The linear scan is a reference algorithm, **not** an invented external backend.
- User-supplied corpus mode: an **absolute, canonical, SHA-256-pinned** `studio.project.json`; loader, immutable re-hash, cache miss, **independent second byte revalidation followed by cache hit**, CSR build and exact linear baseline; optional SHA-pinned VCD indexed by existing `VcdIndexedReader`; optional explicit `GraphvizToolApproval` routed through **existing** `PinnedGraphvizLayoutProvider` with sanitized candidate SVG and tool SHA/version pins. No implicit native execution.
- The [Windows external tools workflow](../../.github/workflows/external-tools-gates.yml) defines the negative and synthetic test command. Hosted execution remains unconfirmed.

## Workspace capture budget

`StudioWorkspaceLoader` now applies the aggregate manifest-artifact budget while capturing the private workspace snapshot. Before copying each artifact it computes the remaining total allowance and combines it with the per-artifact limit. A source length preflight rejects known oversized files before creating the staged destination; the streaming copy remains authoritative and refuses a chunk before writing it if it crosses the remaining allowance. Hashing remains single-pass, with cancellation and staging cleanup retained. The bounded source inventory is optional input: malformed JSON values (including a property with the wrong JSON kind) omit that projection and preserve the structurally valid workspace fallback; manifest artifact pin failures still reject admission.

The targeted workspace-copy-budget smoke passed 10 assertions for exact/full/final-byte/zero allowance, empty input, digest preservation, simulated stream growth, and pre-cancelled plus mid-copy cancellation. The complete Studio cross-platform smoke and EXT11 `--test` (24 groups) also passed in this local run. These checks do not measure a representative large corpus. The budget is scoped to manifest artifacts; pointer and optional diagnostic sidecars have their own limits and are not included in this aggregate. Under concurrent source growth a read may consume one bounded buffer before detecting excess, but bytes beyond the allowance are not staged. Workspace capture still reads and hashes permitted artifacts and is not an atomic snapshot against a hostile local writer.

## Reproduction commands (within checkout)

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj
dotnet build tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj -c Release --no-build -- --test
```

Real input must be a genuinely accepted, producer-published `studio.project.json` with SHA-256-declared and current artifacts. The caller acquires and records every expected digest **out-of-band**, before invoking the runner. `--project-sha256` pins the manifest; the snapshot reader revalidates each artifact's own declared pin. Examples contain placeholders, not executable defaults:

```sh
dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance -c Release -- --bench \
  --project /absolute/corpus/studio.project.json --project-sha256 <64-lowercase-hex> \
  --vcd /absolute/corpus/actual-simulation.vcd --vcd-sha256 <64-lowercase-hex>
```

Only for an explicitly chosen, already approved **native, canonical non-symlink executable** with confirmed digest and exact `-V` output (the CLI flag is the user's deliberate approval, not a project property):

```sh
dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance -c Release -- --bench \
  --project /absolute/corpus/studio.project.json --project-sha256 <manifest-pin> \
  --approve-graphviz --graphviz-exe /absolute/canonical/dot-binary \
  --graphviz-sha256 <binary-pin> --graphviz-version 'exact single-line -V output'
```

No automatic installation, PATH lookup, shell, arbitrary arguments, remote scripts or opened-project-triggered launch. `GraphvizToolApproval` enforces the existing 30-second maximum, native-binary checks, strict digest, non-reparse path and output sanitization. Graphviz cannot render graphs exceeding its existing 10k-node policy; there is no truncation-as-success. Wellen and ELK.js have **no implementation or fallback equivalence** in this package.

The runner prints one JSON object per line, with `kind` and `payload`. Archive full stdout/stderr, exit codes, OS/runtime versions, input SHA-256/length and tool pins alongside numbers. **Do not upload private user waveforms, absolute file paths or design contents to untrusted public CI/artifacts.**

## Trust boundary and threat model

Input: untrusted, potentially oversized/malformed, concurrently edited manifest, graph, waveform or source artifact; malicious labels, duplicate identifiers, stale selection, compromised tool paths, binary replacement, output containing active SVG/script/URI content, local socket/FFI abuse and resource exhaustion. Controls: existing bounded ingress and schema admission; canonical absolute paths; explicit per-file SHA-256; rejection of input ancestor symlinks; revalidation before/after; no shell or metadata-provided executable; no implicit PATH; existing provider gate/version/SVG sanitizer; no WebView2 CSP relaxation; no network/FFI/wellen/ELK launch. Read-only/candidate data is never verified evidence, even when a tool exits zero or JSON claims PASS. No universal waveform parser, graph layout engine or second executor added.

Limitations: filesystem hashes and path checks are cooperative (not an atomic multi-file transaction), a hostile local writer can exploit races; sampled managed allocations are not true system-wide peak; graph labels may consume memory before preflight when the caller constructed a DTO; the current tool provider has a path-to-launch race documented upstream. Do not use EXT11 as a sandbox, compiler, verification authority or proof generator. A future benchmark needs a truly large licensable corpus (with source format provenance), wellen Windows ABI/ownership/cancel/hostile-file qualification, and an isolated pinned ELK.js worker to claim parity.

## Repeated Windows corpus observation (2026-11-17)

Refreshed the exact `dispatch-signedrem-publication-v1` inputs before measuring:
manifest SHA-256 `968da08b4a80b1450c426c7bcb32165fc7a46c8645772ff4fed9348c7c6ebbc7`
(4,120 bytes; 11 manifest artifacts totaling 94,736,277 declared bytes), and
manifest-bound VCD SHA-256
`cdbb60e18ff1e85b036bc94f563218a06e1e6a377e95f4ca7a687434a43d84b7`
(21,507,509 bytes). Both hashes matched current files. Five fresh EXT11 runner
processes on Windows 11 Pro for Workstations build 26300, win-x64, .NET SDK
11.0.100/runtime 11.0.0, 16 logical CPUs all returned
`PASS_FOR_MEASURED_STAGES_ONLY`; each indexed 551,091 events with 1,216
checkpoints. Median / nearest-rank p95 over these five process observations:

| Stage | p50 | p95 (max of five) | Range |
|---|---:|---:|---:|
| Workspace admission | 3,285 ms | 3,398 ms | 3,166–3,398 ms |
| Snapshot revalidate and hash | 316 ms | 333 ms | 308–333 ms |
| Revalidate before cache hit | 261 ms | 273 ms | 251–273 ms |
| Graph CSR build | 79 ms | 80 ms | 78–80 ms |
| 64 incident queries via CSR | 2.94 ms | 3.00 ms | 2.90–3.00 ms |
| 64-query linear baseline | 45.08 ms | 48.11 ms | 44.84–48.11 ms |
| Injected graph cancellation | 18.72 ms | 18.83 ms | 18.49–18.83 ms |
| VCD sparse index build | 963 ms | 1,017 ms | 920–1,017 ms |
| First indexed VCD range | 6.25 ms | 6.58 ms | 5.86–6.58 ms |

Maximum sampled process working set across stages was 452 MiB; workspace
admission gross managed allocations ranged 631–655 MiB. The 20 ms RSS sampling
can miss spikes and excludes child processes. OS file cache was not controlled;
these are repeated local observations on one host and one producer publication,
not independently authenticated EDA provenance, release budgets or qualification.
VCD indexing was the Studio reader only. Graphviz, Wellen, EDA execution and
proof/equivalence were not run; trust remains StructuralOnly and evidence
NotRun. This supplies the previously missing same-corpus repeatability signal,
not a completion of EXT11 or overall adoption.

EXT11 native Windows verification (2026-11-17): the exact executable regression
suite completed with `--test`, PASS for all 24 groups, including the synthetic
20k-node control, real temporary manifest pin/caching, tamper/stale negatives,
cancellation and VCD-reader boundary checks. The synthetic graph run took 122
ms with about 13.3 MiB gross allocation; it remains a synthetic control, not
an EDA performance claim. This test pass complements, but does not promote, the
five unqualified same-corpus measurements above.

## Larger nomination-repeat corpus observation (2026-11-17)

Rehashed the current `hybridcpu-smt-nomination-repeat` publication before the
run: manifest SHA-256
`d407c8d6d8b980b4f751887e751817b996fb65262e58cef1bfe1f82cd3b78e94`, 8
artifacts and 57,508,999 declared bytes (54.8 MiB). All eight current file sizes
and SHA-256 values matched their manifest pins. Five fresh `--bench` processes
on Windows 10.0.26300, win-x64, .NET 11.0.0 / SDK 11.0.100, 16 logical CPUs
returned `PASS_FOR_MEASURED_STAGES_ONLY` with identical graph identity (4,674
nodes / 12,170 edges). Median / nearest-rank p95 (maximum of five):

| Stage | p50 | p95 | Range |
|---|---:|---:|---:|
| Workspace admission | 2,428 ms | 3,746 ms | 2,289–3,746 ms |
| Snapshot revalidate and hash | 247 ms | 304 ms | 231–304 ms |
| Revalidate before cache hit | 256 ms | 371 ms | 204–371 ms |
| Graph CSR build | 75 ms | 213 ms | 56–213 ms |
| 64 incident queries via CSR | 4.05 ms | 5.01 ms | 3.14–5.01 ms |
| 64-query linear baseline | 65.66 ms | 130.56 ms | 37–131 ms |
| Injected graph cancellation | 2.73 ms | 2.88 ms | 2.63–2.88 ms |
| Reported rehash throughput | 222 MiB/s | 237 MiB/s | 181–237 MiB/s |

Maximum gross managed allocation during admission was 546 MiB; maximum 20 ms
sampled process working set across stages was 369 MiB. OS file cache was not
controlled and short RSS spikes may be missed; these are one-host local
observations, not a qualified representative EDA corpus, stable latency budget,
or release evidence. Source provenance remains unestablished by byte pins.
VCD and Graphviz were `NOT RUN`; no EDA or proof process ran. This adds the
larger local corpus and same-corpus repeatability signal. Controlled-cache and
independently sourced corpus measurements remain open.

## External-tool profile startup identity check (2026-11-24)

Instrumented the existing no-launch `ToolProviders.Smoke --validate-profile`
path around `ExternalToolStartupSettingsLoader.LoadAsync` only; this excludes
CLI startup, the preceding explicit executable/runtime probes, GUI rendering,
and all EDA execution. The current per-user profile (10 configured tools, no
nextpnr pin) measured **1,294.0 ms** in one sample. A temporary generated
profile with 11 configured tools and the paired nextpnr-ice40/HX8K data map
measured **1,349.2 ms** in one sample. Both commands exited 0 and validated
current pins without launching an executable. The 55.2 ms difference is not a
stable nextpnr cost estimate: cache state and other host activity were not
controlled, and no repeated p50/p95 set was collected. No GUI timing was
measured; native UI remains `NotRun`.

## HWIR inspector and traceability memoization · 2026-11-24

Follow-up build analysis found unstable `UseMemo` dependency arrays in the selected-node Object Inspector and Source↔HWIR Traceability panel. The inspector was rescanning all graph nodes and incident edges for unrelated rerenders; traceability was rebuilding/filtering its snapshot despite unchanged publication, query and status. Replaced those dependency arrays with typed hook dependencies and a memoized session/node identity. Exact selected IDs, revision and stale state remain inputs, so changed publication/selection/status still recomputes.

Release x64 UIv2 build passed with **0 errors / 75 warnings**; no `REACTOR_HOOKS_004` remains in `ObjectInspectorPanel.cs` or `TraceabilityExplorerPanel.cs`. The previously fixed HWIR Graphviz/index hooks and the RTL/Simulation action pages also have no `REACTOR_HOOKS_004` in this build. UIv2 pure smoke passed **1,059 checks**. These are memoization and contract checks; native trace selection, GUI performance, Graphviz/GTKWave/RTL actions, accessibility and system-mode acceptance remain `NotRun`.

## Accepted C# source projection memoization · 2026-11-24

Release analyzer findings in `SourceWorkspacePage` identified newly allocated hook dependency arrays around accepted source indexing, symbol filtering/tree projection, document identity/search, and dependency filtering. Replaced them with typed stable dependencies and memoized identities/options that retain the accepted session, revision, selected exact key, query, collapsed set and filter inputs. Changed revisions and user filters still recompute the corresponding projections; unrelated renders reuse them. No source scanning, compiler invocation, or producer contract was added.

Release x64 UIv2 build passed with **0 errors / 65 warnings**; there is no `REACTOR_HOOKS_004` warning in `SourceWorkspacePage.cs`. UIv2 pure smoke passed **1,061 checks**. Native source-page interaction, GUI timing, UIA/Narrator, keyboard/focus and system modes remain `NotRun`; no external tool was launched.
