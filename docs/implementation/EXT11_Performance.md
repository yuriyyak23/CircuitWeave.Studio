# EXT11 — snapshot/graph/VCD performance and memory-safety gate

> **Current reading guide (2026-11-17):** The dated measurements below include a five-process repeat on one locally pinned producer publication and its VCD. This is still one host/corpus, with uncontrolled OS file cache and sampled process-only RSS; it is not independent EDA provenance, child-process memory coverage or release qualification.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

Historical status (2026-11-11): **SCOPED BENCHMARK HARNESS IMPLEMENTED; real large-corpus parity BLOCKED / NOT RUN.**
Baseline source: `main` at `0cd294196861c8ca58afab57adacd3f81d2e3956`.  
Prerequisites inspected: `SnapshotIndexReader.cs`, `GraphNavigationIndex.cs`; upstream Studio external-tools roadmap and PR #42/#43 (**merged**).  
No application/library behavior changed; neither immutable digest nor LRU nor fallback was replaced. No PR outside the listed EXT11 allowlist.

## What is implemented

- Independent `net11.0` C# 15 console runner in `tests/CircuitWeave.Studio.EXT11.Performance/`, with no new packages, runner/registry, or shared `.slnx` changes. `dotnet run ... -- --test` is the **real test command**; this repo's smoke pattern uses executable tests, not MSTest/xUnit discovery. A successful `dotnet test` on a plain console project alone is **not** a test PASS.
- Negative controls: duplicate graph node/edge IDs, missing endpoint, long node/edge label, duplicate JSON key, malformed JSON/VCD, pre- and mid-build cancellation, cancelled paging, stale state with reused `SnapshotId`, stale VCD file and post-admission artifact/manifest mutation.
- A temporary, real-on-disk producer-shaped HWIR/manifest fixture is admitted via `StudioWorkspaceLoader`, rehashed via `SnapshotIndexReader` and cached through the **existing** `SnapshotLruCache`. This is an IO/security test, **not** a representative large-EDA measurement.
- Reproducible, explicitly labelled *synthetic regression control*: 20,001 nodes / 40,000 edges, 64 same-ID incident queries comparing existing CSR navigation to the exact linear scan. Reports elapsed time, gross GC allocated bytes and process working set/peak. The linear scan is a reference algorithm, **not** an invented external backend.
- User-supplied corpus mode: an **absolute, canonical, SHA-256-pinned** `studio.project.json`; loader, immutable re-hash, cache miss, **independent second byte revalidation followed by cache hit**, CSR build and exact linear baseline; optional SHA-pinned VCD indexed by existing `VcdIndexedReader`; optional explicit `GraphvizToolApproval` routed through **existing** `PinnedGraphvizLayoutProvider` with sanitized candidate SVG and tool SHA/version pins. No implicit native execution.
- A separate Linux/Windows GitHub Actions workflow that builds and runs the negative/synthetic tests, never treating missing large fixtures or external packages as PASS.

## Workspace capture budget follow-up (2026-11-16)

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

## Baseline, budgets and definitions

| Metric | Source / methodology | Regression or safety budget | Observed |
|---|---|---|---|
| Synthetic 20,001-node / 40,000-edge CSR build | Current `GraphNavigationIndex.Create`; 64 exact linear-scanned queries | Under 30 s and 768 MiB gross managed allocations in configured CI | **NOT RUN locally** (SDK absent); pending dedicated CI |
| Real graph build | Same method on admitted, pinned graph | Provisional <= 60 s / <= 1,536 MiB **gross allocations**; not a claim about peak RSS | Five runs on one corpus: p50 79 ms, p95 80 ms for 8,911 nodes / 24,464 edges; unqualified local observation |
| Real cache miss/hit | Independently rehash/rebuild the same accepted manifest and pins, then `SnapshotLruCache.Remember` | Returned cache entry is original object; second revalidation timed separately; `Hits==1`; no evidence promotion | Five runs: miss p50 0.83 ms; post-revalidation hit p50 1.88 ms; one unqualified local corpus |
| Real snapshot | `SnapshotIndexReader.ReadAsync` hashes all accepted bytes, compares root before/after | <= 32 MiB per artifact, <= 128 MiB total; fail on stale pins | Five runs: workspace admission p50 3.285 s, p95 3.398 s over 94.7 MB declared artifacts; one unqualified local corpus |
| Real VCD (< 1 GiB) | Existing `VcdIndexedReader.BuildIndexAsync` and 256-transition first page | File strictly **less than 1 GiB**; header/event/checkpoint limits retained | Five runs on 21.5 MB / 551,091 events: index p50 963 ms, p95 1,017 ms; one unqualified local VCD |
| Exactly 1 GiB VCD | Preflight rejects as documented, *not* successful decode | **BLOCKED** in current reader; limit must not be silently changed under EXT11 | **BLOCKED BY CONTRACT** |
| Pinned Graphviz | Existing `PinnedGraphvizLayoutProvider.RenderAsync` with candidate SVG | <= 10k nodes, 30-second deadline, exact native pin, version, SVG budget | **NOT RUN** — no separate exact pin and user approval supplied |
| wellen / ELK.js | Not installed / no qualified process or ABI | No substitution or backend-parity claim | **NOT RUN / BLOCKED** — no qualified process or ABI |

The initial 'baseline' is the **unchanged originally merged implementation**. The post-merge audit below strengthens the measurement harness, not the production index. CI controls are repeatable but synthetic, and are not product performance evidence; do not infer win/loss against native tools. In the JSON log `AllocatedBytes` means gross GC allocation during a stage (including sampler overhead), `WorkingSetBytes` is process resident memory sampled at stage completion, `SampledStagePeakWorkingSetBytes` is the maximum **20 ms sampled process** working set between stage start and end (short spikes may be missed), and `ProcessPeakWorkingSetBytes` is the **process peak since launch**, not an isolated stage peak. Native child-process RSS is excluded. The same pinned corpus was repeated five times in fresh processes and p50/p95 are recorded below, but OS file cache was not controlled and child-process peak RSS was not measured. More corpora, controlled warm/cold cache conditions and independent provenance are still required for representative budgets. EDA backends must operate on equivalent input and output semantics. No 1 GiB or many-node representative run has been fabricated.

## Local environment evidence (not CI results)

Execution environment: Linux x86_64, kernel 6.18.57, 5 logical CPUs reported by `nproc`, 5.8 GiB reported RAM, 32 GiB filesystem with about 30 GiB free. The following outcomes were **actually** obtained:

| Command / inspected input | Result |
|---|---|
| `dotnet --info` | Exit **127**, `dotnet: command not found` |
| `dotnet build tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj --no-restore -c Release` | Exit **127**, executable missing; build **NOT RUN** |
| `dotnet test tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj --no-restore -c Release` | Exit **127**, executable missing; test discovery **NOT RUN** |
| `dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj -c Release --no-build -- --test` | Exit **127**, executable missing; negative tests **NOT RUN** |
| `git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git HEAD` | Exit **128**, local DNS for github.com unavailable; the GitHub connector supplied code and write access |
| `/usr/bin/dot -V` | Exit **0**, `dot - graphviz version 2.42.4 (0)` |
| `sha256sum /usr/bin/dot` | Exit **0**, SHA-256 `ce7aacafe81c76281b4ba22020b09fd1906b5b286d89f8acd5cc9d3725ece2ba` for the resolved binary |
| `ls -l /usr/bin/dot` | `/usr/bin/dot -> ../sbin/libgvc6-config-update` (symlink); the existing pinned provider must reject this path |
| `/usr/sbin/libgvc6-config-update -V` | Exit **0**, `libgvc6-config-update - graphviz version 2.42.4 (0)` |
| Pipe the fixed `digraph G { a -> b; }` into `/usr/sbin/libgvc6-config-update -Tsvg` | Exit **1**, `There is no layout engine support for "libgvc6-config-update"`; **not** a usable substitute for `dot` |
| `command -v wellen` | Exit **1**, absent |
| Node v22.16.0 `require.resolve('elkjs')` | Absent; no ELK invocation |

These are executable-presence and security-gate checks **only**; no Graphviz/ELK/wellen throughput or image parity numbers. SHA-256 above pins the available resolved Graphviz executable only **in this observed container**, not a distributable Windows or Linux build. Graphviz's exact version and digest must be remeasured on every target.

## Trust boundary and threat model

Input: untrusted, potentially oversized/malformed, concurrently edited manifest, graph, waveform or source artifact; malicious labels, duplicate identifiers, stale selection, compromised tool paths, binary replacement, output containing active SVG/script/URI content, local socket/FFI abuse and resource exhaustion. Controls: existing bounded ingress and schema admission; canonical absolute paths; explicit per-file SHA-256; rejection of input ancestor symlinks; revalidation before/after; no shell or metadata-provided executable; no implicit PATH; existing provider gate/version/SVG sanitizer; no WebView2 CSP relaxation; no network/FFI/wellen/ELK launch. Read-only/candidate data is never verified evidence, even when a tool exits zero or JSON claims PASS. No universal waveform parser, graph layout engine or second executor added.

Limitations: filesystem hashes and path checks are cooperative (not an atomic multi-file transaction), a hostile local writer can exploit races; sampled managed allocations are not true system-wide peak; graph labels may consume memory before preflight when the caller constructed a DTO; the current tool provider has a path-to-launch race documented upstream. Do not use EXT11 as a sandbox, compiler, verification authority or proof generator. A future benchmark needs a truly large licensable corpus (with source format provenance), wellen Windows ABI/ownership/cancel/hostile-file qualification, and an isolated pinned ELK.js worker to claim parity.

## Tool/OS and provenance matrix

| Tool | Linux local | Windows local | EXT11 workflow | Data/proof use |
|---|---|---|---|---|
| Existing snapshot/CSR/LRU | code inspected; SDK unavailable | NOT RUN | Linux/Windows gates pending | structural/digest only |
| Existing VCD sparse fallback | code inspected; SDK unavailable | NOT RUN | malformed/stale small fixture | read-only unverified |
| Graphviz 2.42.4 | version/hash observed; safe adapter BLOCKED by symlink | NOT RUN | no native tools auto-installed | candidate static SVG only |
| wellen (Rust) | NOT INSTALLED | NOT RUN | NOT RUN | no ABI, no FST/GHW parity claim |
| ELK.js | NOT INSTALLED | NOT RUN | NOT RUN | no audited isolated renderer/worker |

Upstream: [wellen](https://github.com/ekiwi/wellen), [Graphviz](https://graphviz.org/), [ELK.js](https://github.com/kieler/elkjs); [Studio roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md). No runtime third-party EDA packages are introduced, included or downloaded by EXT11. The source-only SPDX inventory lives in `tests/CircuitWeave.Studio.EXT11.Performance/sbom.spdx.json`, with notices beside it. **A binary/transitive NuGet SBOM is NOT GENERATED** until an actual .NET restore/build produces a resolved dependency graph, and no shipping license is cleared by this source-level report. Repo license: GPLv3; wellen: BSD-3-Clause; Graphviz: EPL-2.0; ELK.js: EPL-2.0 OR GPL-3.0-or-later. If any external components are distributed later, retain their full upstream license/NOTICE/source obligations and confirm compatibility, including Graphviz/ELK EPL reciprocal licensing. External license investigation is not legal advice.

## CI execution attempt (2026-11-11)

The draft PR triggered [EXT11 workflow run 42911988626](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911988626). Both `ubuntu-latest` (job `130164714153`) and `windows-latest` (job `130164713666`) were reported **completed/failure**, but the GitHub API returned **no steps and no logs URL** for either job. Therefore **none of the .NET build/negative-test commands is evidenced as executed**, and the outcome is **BLOCKED / CI INFRASTRUCTURE OR CONFIGURATION UNKNOWN**, *not* a test PASS, nor an attributed C# compilation failure. The existing [studio-net11 run 42911988603](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911988603) also concluded failure for this head. Investigate GitHub Actions account/runner/workflow restrictions and rerun; do not assume a particular billing or permissions cause without a diagnostic.

## Work remaining / acceptance blockers

1. **Build/execute** standalone `net11.0` EXT11 project and its negative/synthetic suite on actual Windows and Linux .NET 11 installations; collect exact CI job links and exit codes. Local .NET absent.
2. Supply permitted **real, large pinned producer snapshot/graph/VCD** fixtures and host budgets; record repeated RSS/latency and stale cancellation/selection behavior on same fixtures. Do not convert synthetic controls into large-file claims.
3. Qualify a non-symlink pinned Graphviz installation via existing provider, then compare candidate SVG throughput and memory without changing the input graph or sanitization policy; current local symlink is explicitly blocked.
4. Supply qualified wellen (Rust ABI) and ELK.js (isolated offline worker) builds, hashes, NOTICE and true output-parity or refuse their use. EXT11 does not implement either backend or remove fallback.

**Readiness:** scoped test/benchmark code, safety boundaries and CI definition proposed; **not feature-qualified** until PR build/test and real-corpus/external measurements are independently green.


## Post-merge audit and remediation (2026-11-11)

Original [EXT11 PR #57](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/57) was **merged** at `f3997bf22f7e58b92b8d172155aa362d8d1bea73`. Subsequent `main` audited at `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`. The index reader, index builder, LRU and graph CSR code inspected in this audit are **unchanged** relative to the original PR baseline; the defects found below belong to EXT11's **measurement/test harness**, not demonstrated defects of the production indexes.

| Finding in merged #57 | Why it mattered | Corrective action in independent follow-up |
|---|---|---|
| Cache benchmark called `Remember(snapshot)` twice on the exact same object | This benchmark never measured lookup on an independently revalidated object, making the hit path misleading | Re-read all declared artifact pins through `SnapshotIndexReader.ReadAsync` into a distinct index, assert matching SHA-based digest and a reference-identical cached return; time byte revalidation separately from cache lookup |
| CSR-vs-linear checked only `TotalCount` | A missing/substituted edge could pass while counts matched | Compare **every ID in every 128-edge page** against an independent ordinal-sorted exact-edge scan, including terminal empty page; add deliberate same-count edge substitution to prove the oracle rejects corruption |
| Only a lifetime process peak was recorded | Not a per-stage memory estimate | Report 20 ms **sampled stage process RSS**, starting and final working-set samples and lifetime peak as distinct fields, explicitly exclude child process and missed spikes; record output throughput nodes/s and hashed/indexed bytes/s |
| `--bench` labelled any accepted user file `USER_PINNED_REAL_CORPUS` | Pinning bytes says nothing about producer provenance or scenario representativeness | Output `USER_SUPPLIED_SHA256_PINNED_CORPUS_UNQUALIFIED`; never call input representative without independent provenance |
| Real corpus mode had no cancellation exercise | Can't compare index cancellation responsiveness even on supplied graph | For admitted graphs with >1024 nodes, inject deterministic cancellation on indexed read at node 1024; report latency **as injected only**, NOT an OS/user interruption benchmark |
| Workflow triggered on PR, not merges | Merged changes to `main` could bypass the package's own regression suite | Enable `push` to `main` with the same path filter; keep `workflow_dispatch` and the separate Linux/Windows matrix |

**Safety boundaries unchanged:** no VCD parser/layout engine/second executor, no native/JS auto-execution, no evidence qualification, no API/schema or shared solution changes. Negative malformed/oversized/cancel/stale tests are part of `--test`, not `dotnet test` discovery. Regression controls remain synthetic and explicitly non-EDA.

**Validation status at audit:** local `dotnet --info`, `dotnet build`, `dotnet test`, and `dotnet run -- --test`: **exit 127 / NOT RUN**, because `dotnet` is unavailable; local GitHub clone: **exit 128**, DNS inaccessible. Prior PR Actions jobs reported `failure` with no available job steps/logs, so they are **NOT PROVEN TO HAVE EXECUTED**. New follow-up PR CI jobs must be investigated independently; do not assign an unsupported root cause or report `PASS`. The fixes above are code-reviewed/static changes, not dynamically verified until a supported .NET 11 runner actually executes the exact commands.

**Updated performance acceptance:** representative EDA provenance, pinned artifact hashes/versions and identical host/process conditions are still required for p50/p95/RSS parity. A caller can supply a pinned accepted manifest and VCD via `--bench`, but this remains **unqualified** without independently recorded origin. Exactly 1 GiB VCD is still rejected by the upstream VCD reader. Well(en), Graphviz and ELK.js external parity remains **BLOCKED / NOT RUN** unless binaries and explicit approvals are available; no fallback removal is authorized.


## Windows local large-publication observation (2026-11-16)

Ran the exact `--bench` corpus path on `CircuitWeave-main/artifacts/processor-20261114/dispatch-signedrem-publication-v1/studio.project.json`. Manifest SHA-256 was recorded before the run as `968da08b4a80b1450c426c7bcb32165fc7a46c8645772ff4fed9348c7c6ebbc7`; declared size sum 94,736,277 bytes (11 artifacts), bytes hashed 94,744,517, graph 8,911 nodes / 24,464 edges. Windows 10.0.26300, x64, .NET 11.0.0, 16 CPUs. One run observed workspace admission 4,727 ms / 682,222,664 gross allocated bytes; snapshot revalidation/hash 347 ms / 24,852,048 bytes; second revalidation before cache hit 342 ms / 24,848,640 bytes; cache miss lookup 0.87 ms, cache-hit lookup after revalidation 2.68 ms. CSR build 96.5 ms; exact 64-query linear baseline 83.8 ms; compared counts matched. Injected cancellation at node index 1,024 was observed in 22.6 ms. Process sampled working set peaked at about 468 MB; 20 ms sampling can miss spikes and excludes child process RSS.

This is one unqualified local producer publication, not an independently authenticated EDA corpus, repeated p50/p95 run, release budget, or evidence promotion. `StructuralOnly` / `Evidence NotRun`; VCD omitted and Graphviz not invoked because no separate approval/pin was supplied.


Second Windows publication observation (2026-11-16): `CircuitWeave-main/artifacts/processor-20261114/dispatch-widedivrem-publication-v1/studio.project.json`, pre-run manifest SHA-256 `b4ceb25b2dc65988decee972be33124af8d9761ad61e12af955375293598f75c`, declared size sum 91,998,383 bytes (11 artifacts). Same Windows 10.0.26300 / x64 / .NET 11.0.0 / 16 CPU host; single run. Workspace admission: 3,815 ms / 657,725,528 gross allocated bytes; snapshot revalidation 368.1 ms; graph: 8,090 nodes; CSR build 84.3 ms; injected cancellation at node 1,024: 22.3 ms. The CLI reported benchmark `PASS_FOR_MEASURED_STAGES_ONLY`; VCD and Graphviz were `NOT_RUN`, evidence remained `NotRun`, graph trust `StructuralOnly`. This is a second distinct local publication observation, not a repeated run of the same corpus, p50/p95, or qualification.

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
