# EXT04 — isolated wellen waveform reader feasibility (DRAFT)

> **Current reading guide (2026-11-16):** wellen is a Rust library, not an installed viewer or launch capability. The observations below are feasibility and fixture history; native VCD fallback remains available.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

## Local ROHD fixture comparison (2026-11-12)

The root ExTool ROHD tree contains same-named `xz_transitions.vcd` and `.fst`
fixtures, but they are **not interchangeable parity inputs**. A manually
invoked installed `fst2vcd.exe` converted the FST to a temporary VCD outside
Studio. The existing bounded VCD indexer measured four signals and last tick
190 in the original VCD, versus two signals and last tick 230 in the converted
FST. `test.bin_xz` was absent from the converted FST and `test.clk` transitions
also differed. The new `--compare-rohd-fst-conversion` smoke verified those
differences; it is not a test of wellen or signal fidelity.

Observed local SHA-256: `fst2vcd.exe` `9F92C4A88C981C4E88C78C101FCF48109103C6B29144407F81288DC94D2DFB70`,
FST `7B01FA76374BF1433A1399D1F840E6A6E22AB2DA16D1A9A34532648496BE4F2D`,
VCD `DFD5C7DD628C49D786B1265BE79C0D94E87267829EC59571F87F601290CA75E1`,
converted VCD `6B79689C0DA82B704427813ADAA21E5146E495BCFA715DF8040F01FBA8780C8D`.
These hashes identify local bytes, not source authenticity. The source files
were not changed. Rust/Cargo remain unavailable on PATH; no native bridge was
built or launched. A known-equivalent multi-format corpus, sandbox and native
parity remain open.

Status: **bounded IPC PoC, not qualified for production rollout**. Scope: this PR only; no changes to viewer, provider registry, executor, WebView2, compiler or evidence trust policy.

## Baseline and upstream audit

- Base Studio main: `0cd294196861c8ca58afab57adacd3f81d2e3956`; Studio [#42](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/42) and [#43](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/43) merged.
- Existing contracts: `Traces/External/WaveformQueryContracts.cs`; `VcdIndex/VcdIndexedReader.cs` is retained **unaltered** (fail-closed structural fallback, <1GiB by design).
- Upstream **wellen = 0.25.6**, Rust edition 2024, MSRV 1.90.0, [tag](https://github.com/ekiwi/wellen/tree/v0.25.6), [Cargo.toml](https://github.com/ekiwi/wellen/blob/v0.25.6/Cargo.toml), [simple.rs](https://github.com/ekiwi/wellen/blob/v0.25.6/wellen/src/simple.rs), [Signal iter_changes](https://github.com/ekiwi/wellen/blob/v0.25.6/wellen/src/signal/mod.rs), [value.rs](https://github.com/ekiwi/wellen/blob/v0.25.6/wellen/src/signal/value.rs), [LICENSE](https://github.com/ekiwi/wellen/blob/v0.25.6/LICENSE).
- API verified by reading tag source: `simple::read_with_options`, `Waveform::load_signals`, `Hierarchy::all_vars`, `Var::signal_ref`, `Signal::iter_changes`, `SignalValueRef::BitVec`, `Timescale`. FileFormat Vcd/Fst/Ghw. **No advertised stable C ABI, C header or Windows DLL/ABI ownership contract** in the upstream Rust library; therefore **no P/Invoke or Rust opaque handles cross managed boundary**.
- Rust native bridge is built as a self-contained **separate CLI process**, not a DLL; no OS-independent binary SHA may be claimed before building that exact artifact. Never fetch or run on project-open.

## Supported bounded workflow

1. An existing Studio-approved tool executor **outside this PR** must check trusted executable path, its measured SHA-256, user launch consent, architecture and approved snapshot, then start a confined child with exclusive stdin/stdout. The bridge **does not auto-start**, and `WellenIpcQueryBackend` only accepts already-authorized streams.
2. Adapter instance pins absolute artifact path and expected lower-case SHA-256, optional exact trusted catalog SHA-256; a query must match the pin. IPC v1 uses **little-endian u32 length + UTF-8 JSON**, one request and one response per frame, no pipe multiplexing, per-request 128-bit nonce. Input max 32KiB; output max 1MiB. Each process handles requests serially.
3. Request `{protocol_version,request_id,path,waveform_sha256,signal_ids,start_tick,end_tick,maximum_transitions}`. Signal IDs are *exact full hierarchy names* (not suffix/regex). At most 16 names / 256 chars each, 4096 transitions per query and 4096 bits per value. Tick range is inclusive `ulong`, no float or implicit timescale.
4. Bridge rejects observed symlink/reparse path components, opens the leaf without following a reparse point, validates regular-file metadata and caps it at **256MiB**, then hashes and parses through duplicates of the same open file handle. On Windows the handle allows only read sharing, blocking newly opened writers/deleters until parsing and the final same-handle hash finish. Rust requests only selected `SignalRef` from wellen's lazy signal API. This does *not* mean the upstream header/body scan is O(selected transitions): wellen initially reads metadata/body and can use additional memory.
5. Rust returns sorted events with explicit `0/1/X/Z` bit strings, exact tick, exact signal ID, timebase factor and named unit, bound nonce/digest/version. Aliases sharing a source signal are returned under each requested full name. Any event/real/string/nine-state value, unknown timescale, budget overflow, changed file or malformed frame must be **refused**, not silently converted/truncated. `ContinuationToken` is always null; caller must narrow tick window if a page does not fit. No same-tick cursor is claimed.
6. `VcdIndexedReader` remains the supported bounded VCD structural alternative; this PR does not implement an FST/GHW parser, viewer engine, waveform editor, proof evaluator or independent process registry.

## Trust, abuse cases and ownership

- **Source of truth:** caller-supplied immutable snapshot digest is the key. Neither a native response, an EDA PASS/status, a signal list nor a waveform file grants `Verified`; response is **untrusted, read-only presentation data**. No source↔RTL↔HWIR identity invented.
- **Host risk:** malformed file is parsed *out-of-process*, preventing Rust memory panic/abort from directly killing .NET host. IPC malformed lengths, fields, nonce mismatch, unknown protocol, unexpected version/digest, value alphabet and response count fail closed. A response failure/cancellation poisons that pipe session. No kernel sandbox is supplied in this repository path.
- **Permissions:** approved executor (already in Studio) must enforce one-time explicit user consent, known hash/version/arch, fixed local file, inherited low-privilege identity, read-only workspace, denied network, killed child tree on cancellation/timeout, Windows Job Object memory/CPU and runtime deadline; these last OS enforcement points are **integration blockers** until demonstrated on Windows. Adapter owns neither process nor streams and never shells out.
- **File identity/TOCTOU:** wellen now uses `read_from_reader` on a duplicate of the already-open handle; it no longer reopens the pathname after digest validation. Windows opens the final object with `FILE_FLAG_OPEN_REPARSE_POINT` and `FILE_SHARE_READ`, and a native Windows test verifies that a new write handle and deletion are refused while the pin is open. The path-component scan is still a pathname check, not a handle walk; the opened object digest binds bytes, not the user's intended filesystem location. On Linux, `O_NOFOLLOW` protects the leaf, but no mandatory write/delete lock is applied: an already-open or host-side writer can mutate the same file object during parsing, detected only by the post-parse hash. A private immutable snapshot and OS process limits are still required for production; do not treat digest-after as containment.
- **FFI ownership:** none. All `SignalRef`, waveform allocations and Rust borrowed slices are process-local and dropped per request. No pointers, `SafeHandle`, `DllImport` or allocator contracts cross IPC. A native abort produces broken pipe, not trusted success.
- **Resource hazards:** decompression bombs, parser CPU loops, very large changelists inside compressed signal, repeated full parse per request, and input mutation still need process-level quotas and forensic testing. Refusal above 256MiB is intentional, *not* 1GiB performance support. No continuation or multi-process caching in this feasibility package.

## Reproducibility / packaging / licensing

- Pinned direct Cargo requirements: `wellen = =0.25.6`, `serde = =1.0.228`, `serde_json = =1.0.145`, `sha2 = =0.10.9`, and `unicode-general-category = =1.1.0`; Rust/Cargo 1.90.0. The exact Studio `global.json` SDK is .NET `11.0.100` with roll-forward disabled (the earlier `11.0.100-rc.2.26504.105` note was stale and is corrected here).
- **Historical blocker (2026-11-11):** `Cargo.lock` was absent and CI generated it transiently. A local WSL2 Rust 1.90.0 replay later generated and verified a persistent lockfile; see the 2026-11-13 record below. It pins dependency resolution but is not a complete reviewed SPDX/CycloneDX SBOM, and crate archive checksums and license texts still require release packaging review.
- Native digest: workflow prints `Get-FileHash -Algorithm SHA256` for each actual win-x64/linux-x64 CI executable; SHA must be independently approved and pinned in the existing Studio tool registry/profile before any user execution. Workflow does not publish a runnable release binary. **No Windows ARM64 build or installer/redistribution qualification yet**.
- Studio repository LICENSE: GPL-3.0; new source is marked `SPDX-License-Identifier: GPL-3.0-only`. Upstream wellen is **BSD-3-Clause** with UC Regents/Cornell notices; redistributions must retain its complete copyright/licence text and disclaimer, and must not imply endorsement. The crate's transitive licences and executable redistribution must be cleared independently. This document is NOTICE inventory, not a legal opinion or an assertion that binary notices are already shipped.

## Matrix and exact checks

| Scenario | Linux CI | Windows CI | Status / limit |
|---|---|---|---|
| Rust 1.90 cargo tests, malformed IPC/VCD, 4-state/alias/timebase | Workflow targeted | Workflow targeted | NOT RUN locally; CI required |
| .NET 11 adapter validation, nonce/replay, wrong SHA, truncation, 1MiB guard, cancellation | Workflow targeted | Workflow targeted | NOT RUN locally; CI required |
| Real bridge with test-only explicit opt-in, VCD parity | Workflow targeted | Workflow targeted | NOT RUN locally; CI required |
| Actual FST and GHW fixtures | One bundled FST/VCD pair and one GHDL-generated GHW/VCD pair run locally under WSL; no Windows/CI parity corpus | Not run | **Bounded local probes only; not a fidelity qualification** |
| Representative waveform >=1GiB, RAM/CPU/latency measurements | 1GiB sparse size-gate negative added (not measured) | Unavailable | **NOT RUN**; actual >=1GiB performance unsupported, bridge refuses >256MiB |
| Windows x64 approved executor + confined process + UI | No GUI | Not integrated | **BLOCKED** |
| Windows ARM64, DLL ABI, no-crash under fuzzed hostile GHW/FST | Not tested | Not tested | **BLOCKED** |

When toolchains are installed, exact commands (run from Studio checkout):

```sh
rustc --version
cargo --version
dotnet --info
cargo generate-lockfile --manifest-path src/CircuitWeave.Studio.Traces/External/Wellen/bridge/Cargo.toml
cargo metadata --locked --format-version 1 --manifest-path src/CircuitWeave.Studio.Traces/External/Wellen/bridge/Cargo.toml
cargo test --locked --all-targets --manifest-path src/CircuitWeave.Studio.Traces/External/Wellen/bridge/Cargo.toml
cargo build --locked --release --manifest-path src/CircuitWeave.Studio.Traces/External/Wellen/bridge/Cargo.toml
dotnet restore tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj
dotnet build tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj --configuration Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj --configuration Release --no-build
# Optional explicit native test only after compiling and personally approving the test binary:
dotnet run --project tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj --configuration Release --no-build -- /absolute/path/to/cwstudio-ext04-wellen-bridge
```

Historical baseline when this draft was first recorded: `dotnet`, `cargo`, and `rustc` were unavailable, so no local native run was claimed. This status is superseded by the 2026-11-13 local Windows/WSL2 run below. The isolated CI workflow still uses build-time crates.io downloads, not Studio runtime/network permission.

## Explicit release gates

**Not implemented**: executable resolver/launch approval hookup, memory-restricted Windows job, validated Windows packaging and checksum allowlist, persistent stable page cursors, large/fuzz measurement, real FST/GHW parity corpus, complete reviewed transitive SBOM/license package and bundled notices, verified ARM64. A persistent transitive `Cargo.lock` now exists; it does not itself satisfy the SBOM or redistribution gates. This PR must remain **draft** until those gates are addressed; a successful standalone CI only validates the bounded PoC, never production verification authority.

## Actual CI execution record (2026-11-11)

- First isolated workflow: [run 42911302491](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911302491) **FAILURE**. Linux job `130162353087` and Windows job `130162352568` both have **zero job steps** and `runner_id: 0` / empty runner name in GitHub REST job data. No `cargo` or `dotnet` command was executed.
- Follow-up isolated workflow: [run 42911860065](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911860065) **FAILURE** with no reported executable steps; companion [studio-net11 run 42911860098](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911860098) likewise **FAILURE** before any confirmed test results.
- This is a **CI execution/infrastructure blocker** (precise cause unverified), not a Rust or C# test failure. No PASS or code compilation claimed. Native Rust and .NET tests require a usable runner/SDK and rerun at the PR head SHA. `rustc`, `cargo`, `dotnet` absent in current local environment; shell returns 127. The 1GiB sparse guard is a test **written**, not a performance number.

## Post-merge correctness audit — follow-up to merged PR #52 (2026-11-11)

- **Current baseline at audit start:** Studio main `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`; PR [#52](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/52) actually **merged** at `2026-11-10T22:58:20Z` as commit `ab95a917694703f5e4c02fc7d65734a3262a136f`. Historic text above describes the original draft and should not be interpreted as the current PR state.
- **P0 — duplicate JSON fields:** .NET previously used `JsonDocument.TryGetProperty` plus allowlists, which silently accepted duplicate valid field names. It now verifies the **exact complete set of distinct keys** for the response, timebase and every transition. Unknown, missing or repeated keys fail closed at IPC boundary. This does not authorize unknown newer protocol versions.
- **P0 — mutable selection list:** `ExternalWaveformQuery.SignalIds` has an `IReadOnlyList<string>` contract but callers can pass `List<string>`. Previously an in-flight mutation could change serialized requests or response checks. The backend now copies to a read-only array once before validation, and uses that captured selection throughout request/response.
- **P0 — missing positive IPC test:** Original fake response used a constant zero nonce, so it could only assert failures. Added `PositiveIpcSmoke`, which parses the real request frame, returns a matching fresh nonce, validates a complete four-state+alias+timescale page, and asserts exact refusal for duplicate root/timebase/transition fields, wrong version/hash/nonce, forbidden continuation and nine-state. Added in-flight cancellation and poisoned-session reuse regression tests.
- **P1 — Windows junctions/reparse points:** Native path precheck now considers Windows `FILE_ATTRIBUTE_REPARSE_POINT` for every ancestor and the leaf, in addition to symlink detection; Linux test refuses both symlink leaves and ancestor directories. **Still not race-free** between precheck and open. Win32 directory junction/hardlink/open-handle race qualification remains a BLOCKER. The .NET caller does not promote a path check into a secure workspace grant.
- **P1 — panic mode:** Rust manifest switched release `panic` to `unwind`, making the existing `catch_unwind` actually usable for Rust panics within the process (but not OOM, process abort or undefined behavior). A child crash still must be isolated by the existing approved executor; `catch_unwind` is not a native sandbox.
- **SPDX/NOTICE:** Added `Wellen/NOTICE.wellen.txt` retaining the full upstream BSD-3-Clause licence, copyright and disclaimer from `v0.25.6`. There is still **no complete reviewed transitive SBOM**, redistribution installer, approved executable digest, or verified Windows ARM64 binary.
- **Historical Cargo lock blocker (2026-11-11):** No compatible local compiler was then available, so no lockfile was generated in that audit. This is superseded by the dated WSL2 record below; production distribution remains gated on full dependency/license review and platform-specific packaging.

### Revalidation and evidence — historical audit snapshot (2026-11-11; superseded by dated local records below)

| Scope | Result as of this audit |
|---|---|
| Merged PR #52 state, actual parent and current Studio contracts | CONFIRMED through live GitHub metadata and file review |
| Source changes inside EXT04-only write allowlist | CONFIRMED by main comparison (perform again at PR submission) |
| Rust 1.90.0 `cargo test --locked` / `cargo build --release` | **NOT RUN at audit date** — later passed locally; see 2026-11-13 record |
| .NET 11 `dotnet build` and scoped executable smoke | **NOT RUN at audit date** — later passed locally; see 2026-11-13 record |
| Native VCD integration, mock IPC positives, negative paths | **NOT RUN at audit date** — later passed locally; see 2026-11-13 record |
| Real FST/GHW producer fixtures, 1GiB memory/latency, Windows reparse race | **NOT RUN / UNQUALIFIED** |
| Sandbox (restricted Windows Job, RAM/CPU wallclock limits, no network) | **BLOCKED** — requires external approved executor evidence; not implemented in this PR |

Original GitHub Actions EXT04 [run #42911302491](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911302491) had Ubuntu and Windows jobs with `steps: []`, no bound runner, and conclusion **failure**; there is no proof any dotnet or cargo command executed. Follow-up EXT04 [#42911860065](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911860065) also failed. Latest original-main studio-net11 [#42921895749](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42921895749) ended **failure**; no test success inferred from this status. Inspect the new fix PR's workflow checks for its own head SHA separately.

Scoped commands once a usable runner exists:

```text
rustc --version
cargo --version
dotnet --info
cargo test --all-targets --manifest-path src/CircuitWeave.Studio.Traces/External/Wellen/bridge/Cargo.toml
cargo build --release --manifest-path src/CircuitWeave.Studio.Traces/External/Wellen/bridge/Cargo.toml
dotnet restore tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj
dotnet build tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj -c Release --no-build
# Optional native parity only with the explicitly supplied approved local executable:
dotnet run --project tests/CircuitWeave.Studio.EXT04.Wellen/CircuitWeave.Studio.EXT04.Wellen.csproj -c Release --no-build -- /pinned/absolute/path/to/cwstudio-ext04-wellen-bridge
```

**Release trust boundary unchanged:** native results are untrusted visualization only; no PASS, Verified, accepted RTL/HWIR identity, automatic process start or new registry. These fixes make the bounded IPC **more conservative**, but **do not qualify** Rust parsing, the distribution, or the native process sandbox for production.

### Local .NET recheck (2026-11-12)

The current Windows environment ran `dotnet run --project
tests/CircuitWeave.Studio.EXT04.Wellen -p:UseSharedCompilation=false`.
Nonce-bound positive and strict negative IPC tests passed with an in-memory
peer; the client now also rejects a contradictory `ok` response containing an
error. WinUI built with one warning. No native bridge was started: Cargo and
rustc were not found on PATH or in the user's standard Cargo bin directory.
This supersedes the earlier historical local .NET NOT RUN entry only; native
build, sandbox, actual format parity and distribution remain unqualified.

### Unicode ordering at the IPC boundary (2026-11-12)

The Rust prototype sorts equal-tick signal names by Rust string order (UTF-8
byte order). The .NET client now validates the same order rather than UTF-16
ordinal order, which differs for some BMP and supplementary code points. It
also rejects unpaired UTF-16 surrogates in requested names before writing the
frame. A nonce-bound in-memory response with U+E000 and U+10000 passed in the
Rust-compatible order; the reverse order and an invalid requested name were
refused. The scoped .NET IPC suite passed; neither a native Rust bridge nor
actual waveform parsing was run. Rust/Cargo remain unavailable on PATH.

### Display-control rejection at the host IPC boundary (2026-11-13)

The .NET adapter now rejects requested signal IDs containing Unicode
`Control`, `Format`, `LineSeparator` or `ParagraphSeparator` characters. This
covers bidi overrides/isolation marks and invisible line separators before a
request is serialized; response IDs must exactly match this already-validated
request list. Four negative cases (U+202E, U+2066, U+2028 and U+2029) verify
that no bytes reach the child pipe. The scoped .NET test passed. At this
historical checkpoint the Rust prototype still checked only
`char::is_control`; this native-side gap was later closed using Unicode
general categories and explicit negative cases. The 2026-11-13 local WSL2
record below confirms that follow-up. These checks do not qualify the UI,
file-handle race behavior or process confinement.

## Local WSL2 build and native VCD parity (2026-11-13)

This dated result supersedes the earlier local `rustc`/`cargo` NOT RUN entries,
the transient-lockfile blocker, and the statement that the native VCD parity
had not run. It does **not** supersede the production release gates above.

- Ubuntu 26.04.1 WSL2 used Rust/Cargo 1.90.0. Rustup was installed in the WSL
  distro; `build-essential` came from Ubuntu packages. `cargo generate-lockfile`
  resolved 52 registry crates plus this package (53 metadata packages total),
  including the exact `unicode-general-category` 1.1.0 dependency.
  `cargo metadata --locked`, `cargo test --locked --all-targets`, and
  `cargo build --locked --release` completed. `Cargo.lock` SHA-256:
  `6a30aea244afd982580948d82ff474279d54cf161297ca490fc22f0f5a47ecef`.
- Rust unit suite: **7 passed** (strict requests, Unicode display-control
  rejection, oversized frames, malformed
  VCD, four-state/alias/timebase, symlink path rejection, and sparse 1GiB size
  refusal). Release Linux x64 bridge SHA-256:
  `b7313fd0faf33199ee4815a0e9f79a722f3b2d82458267ccd924b3232fda51f9`.
- Windows .NET 11 Release build of `tests/CircuitWeave.Studio.EXT04.Wellen`
  passed with zero errors and zero warnings after nullable-safe digest
  validation. Its in-memory
  positive/negative IPC tests passed without starting a native tool.
- A self-contained Linux x64 .NET harness explicitly launched the WSL native
  bridge. The real VCD parity test passed for aliases, X/Z/four-state values
  and 10 ps timescale; the bridge rejected a hard transition-budget overflow,
  a changed VCD digest, and a corrupt VCD. Additional direct IPC query parsed
  the P00 candidate waveform: 847,213 bytes, SHA-256
  `a7d3d5cf2b0496a8bdf4e21d89aa33d231e2447d17aa2639c32209e406a95d68`,
  `tb.op1`, `tb.op2`, `tb.result`, and 19 transitions across ticks 0–8 at
  timescale 1 second. This is a parser/read-only presentation check of that
  candidate trace, not RTL verification.

The WSL executable was started only by the explicit test harness/manual query;
Studio and project loading do not start it. No Windows native bridge was built,
registered, packaged, or launched, and no process memory/CPU/network confinement
was verified. Actual FST/GHW parity, Windows reparse races, parser fuzzing,
large-file performance, full transitive SBOM/license review, redistribution,
ARM64, and production approval integration remain open. The VCD indexed reader
remains available and unchanged.

### Local real-FST reader probe (2026-11-13)

After WSL2 activation, the pinned bridge was rebuilt with Rust/Cargo 1.90.0 into
`/root/cw-ext04-fst-target` (outside the Studio checkout); the Linux x64 binary
SHA-256 remained `b7313fd0faf33199ee4815a0e9f79a722f3b2d82458267ccd924b3232fda51f9`.
An explicit one-request IPC probe read the real `surfer_issue_201.fst` fixture
from the bundled wellen source corpus and its adjacent `surfer_issue_201.vcd`.
For exact names `TOP.clk` and `TOP.top.clk`, inclusive ticks 0–500000 and the
same bridge implementation, both yielded 82 identical transitions at 1 ps.
FST SHA-256: `b738f287ed334decd0fae19b4ab576f160c035f2ccfe8797a596ca96221d2ed3`
(22,544 bytes); adjacent VCD SHA-256:
`4206446363a93a2cbe477c110563ff9e9c9d22eec747fc12e4c709b9ac44b4e9`
(560,024 bytes). The full-range request was refused at the hard transition
budget. Additional negatives refused stale digest, unknown hierarchy name,
explicit budget overflow, and corrupt FST bytes.

This proves bounded parsing of this real FST fixture only. Since both files were
read by the same wellen build, this is not independent parser parity or a
fidelity qualification. No Studio provider or UI path invokes this Linux
binary. The later GHDL pair probe below supersedes only the earlier statement
that no GHW fixture had been read. Independent cross-tool comparison,
sandboxing, performance, and packaging remain open; the existing VCD
reader/fallback is unchanged.

### WSL reactivation rebuild (2026-11-13)

After the host reboot, Ubuntu remained registered as WSL2 and Rust/Cargo 1.90.0
were available inside the distro. A clean Linux rebuild/test of this checkout
passed all 7 Rust unit tests and reproduced the release binary hash above.
Cargo's temporary in-checkout `bridge/target` directory was removed after the
run; the release executable remains under `/root/cw-ext04-fst-target`. Windows
does not have `rustc` or `cargo` on PATH, which does not affect the WSL build.

### Real GHDL GHW/VCD pair probe (2026-11-13)

WSL Ubuntu 26.04 installed distro `ghdl` package `5.0.1+dfsg-1ubuntu1`
(`ghdl-common` + `ghdl-mcode`, from the configured Ubuntu archive). A new
reproducible script, `tests/CircuitWeave.Studio.EXT04.Wellen/ghw_vcd_parity_probe.py`,
creates a tiny VHDL testbench with a clock, a separately named clock alias and
a four-bit X/Z bus, runs the same GHDL simulation to GHW and VCD, then submits
both exact paths and SHA-256 identities to the pinned wellen 0.25.6 bridge.

Observed on this host: both formats returned the same **12** transitions for
`tb.clk`, `tb.clk_alias`, and `tb.bus_value`, with explicit timebase
`1 FemtoSeconds`; initial `X0Z1` and later `ZZZZ` values were preserved. For
the recorded run, GHW SHA-256 was
`d77a8ebedef1531838ca3edca59dda967b91783bc854b37d7445a76565f7b006` and VCD
SHA-256 was `b55f62eae1381023bcd94e4d6a14a5330790b69e0e1b4a89ead191be204a781f`.
Stale GHW digest, unknown exact signal and an 11-transition result budget were
each refused. The first attempt used `tb.bus_value[3:0]` and was rejected by
both formats; the corrected exact hierarchical name is `tb.bus_value`.

Reproduction in WSL after building the locked bridge to the documented release
target:

```sh
apt-get install -y --no-install-recommends ghdl
cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Traces/External/Wellen/bridge
CARGO_TARGET_DIR=/root/cw-ext04-fst-target /root/.cargo/bin/cargo build --locked --release
python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT04.Wellen/ghw_vcd_parity_probe.py
```

This is same-design cross-format reader parity using the same wellen
implementation, not independent-parser fidelity qualification, Windows
packaging, Studio provider integration, sandbox qualification, or RTL/HWIR
verification. The WSL Cargo test suite was also rerun in the same checkout:
**7 passed**, and locked no-deps metadata completed. No Studio-launched native
bridge or EDA process was involved.

The Windows .NET 11 EXT04 managed IPC harness was rebuilt from a fresh Temp
artifacts directory and passed its nonce-bound positive response plus strict
JSON, alias, four-state, digest, malformed-frame, budget, cancellation and
Unicode display-control negatives. It explicitly reported **native tool NOT
RUN**; the native Linux binary was exercised only by the opt-in Python probe
above. The full `eng/build-winui.ps1` gate also completed after the related
Studio test changes: x64 Release compile and static PE/Reactor identity passed,
zero errors and seven warnings. Interactive GUI and EDA launch were not part
of that build gate.

### Windows x64 cross-build and native-host IPC check (2026-11-13; initial path-based build)

The locked Rust bridge was cross-compiled in Ubuntu WSL2 for
`x86_64-pc-windows-gnu` with Rust 1.90.0 and the Ubuntu MinGW-w64 POSIX x64
toolchain. The output was copied to disposable Windows Temp, not registered in
Studio or the external-tools profile. `dumpbin` identified an x64 PE32+ Windows
console executable. Its imports were limited to Windows-provided
`KERNEL32.dll`, `ntdll.dll`, `msvcrt.dll`, `bcryptprimitives.dll`, and
`api-ms-win-core-synch-l1-2-0.dll`; no MinGW runtime DLL appeared in the import
table. Initial path-based executable SHA-256:
`81CF2C140D5A88A2008BD93D45B6C688D4DEEC86768E43DD7B579A07130F0ED3`.

The Windows .NET 11 EXT04 harness explicitly launched this PE and passed the
real VCD alias/four-state/timebase query plus transition-budget, changed-digest
and corrupt-file negatives. A Windows positive control created an actual
directory junction with `mklink /J`; the bridge refused the VCD path through
that junction. The harness and its tests built with zero warnings/errors, and
the VCD structural fallback remained available. This is a local GNU-target
x64 portability/runtime check, not Windows MSVC qualification, Studio
registration/approval, resource confinement, or release packaging. The
the path-based implementation described above was superseded by the follow-up.

### Same-handle parsing and Windows share-lock follow-up (2026-11-13)

The pinned wellen 0.25.6 source exposes `simple::read_from_reader`, so the
bridge now opens the artifact once, hashes that handle, seeks to the beginning,
and parses through a duplicate handle to the same file object. It then hashes
the still-open original handle again. On Windows the open uses
`FILE_FLAG_OPEN_REPARSE_POINT` and `FILE_SHARE_READ`; no new writer or deleter
can open the artifact while the parser owns the handle. Linux uses `O_NOFOLLOW`
for the final component and the same-handle parser, but a Linux/WSL host writer
is not mandatory-locked, so same-user immutability still requires a private
snapshot owner.

Added a Windows-only Rust test. The test executable was cross-compiled for
`x86_64-pc-windows-gnu` and run natively on Windows: **6 tests passed**, including
the actual read-handle positive and write/delete denial checks. The Windows
.NET integration harness also passed with the rebuilt bridge, including the
actual junction refusal and VCD alias/four-state/timebase plus stale-digest,
corrupt-file and transition-budget negatives. The Linux suite remained **7/7**;
the updated bridge also passed the GHDL-generated GHW/VCD 12-transition parity
probe with stale-digest, unknown-name and budget negatives.

The rebuilt Windows GNU x64 executable SHA-256 is
`6C4D7980C8F4A2FBE30E14BB6C682FB1E8D62C221E9DFD9A8FE8E8014FEC3511`.
It remains a Temp-only research artifact. Same-handle parsing closes the
pathname reopen race for this Windows reader implementation, but does not
provide CPU/memory/deadline limits, a Studio approval registration, complete
handle-based ancestry validation, Windows MSVC qualification, SBOM/legal
clearance, or release packaging. Do not launch it from project data.

### Shared Windows Job Object ceiling follow-up (2026-11-13)

The shared AppContainer one-shot runner now assigns its suspended child to a
Job Object before resume, with a compiled 2 GiB process/job memory ceiling,
one-active-process limit, and kill-on-job-close. The same path serves the
experimental Yosys action; the memory limit is enforced by the host OS rather
than a Wellen-specific policy. A native allocation fixture passed a 128 MiB
host control and was refused at 128 MiB under a test-only 64 MiB job ceiling.
Caller cancellation after 500 ms also terminated a 30-second AppContainer
wait in under five seconds. These checks do not qualify a Studio Wellen
provider, the Linux binary's process confinement, CPU/deadline behavior,
descendant handling, or release packaging. The Wellen bridge remains
unregistered and project files cannot start it.


### Fresh offline Linux and Windows GNU rerun (2026-11-14)

With WSL Ubuntu Rust/Cargo 1.90.0 and GHDL 5.0.1 available, the locked bridge rebuilt offline into `/tmp/cw-ext04-fresh-20261114`; its Rust suite passed **7/7**. The same-design GHDL probe again returned the same 12 transitions for `tb.clk`, `tb.clk_alias`, and `tb.bus_value`, exact `1 FemtoSeconds`, and preserved `X0Z1`/`ZZZZ`; stale digest, unknown exact signal and 11-transition budget were refused. This compares GHW/VCD from one generated design through the same wellen implementation and is not independent fidelity proof.

The bridge cross-compiled offline for `x86_64-pc-windows-gnu`, was copied to Windows Temp, and passed the explicit `tests/CircuitWeave.Studio.EXT04.Wellen` real-native harness. SHA-256: `D7254F645BA8712F6D18D7916D5C6AAED8F860B0BF16CFFDDA4C961FFD3EBCD7`. `dumpbin` identified x64 PE32+ CUI and only Windows system imports: `KERNEL32.dll`, `ntdll.dll`, `msvcrt.dll`, `bcryptprimitives.dll`, `api-ms-win-core-synch-l1-2-0.dll`. The harness passed VCD alias/four-state/timescale, Windows junction refusal, hard transition budget, post-pin modified bytes and corrupt-file negatives; the managed fake IPC matrix and existing VCD structural fallback also passed. This direct test runner does not use the approved executor, AppContainer or Windows Job Object. The artifact was not registered and the cross-build is not MSVC provenance or release packaging. Linux `/tmp` and Windows Temp test outputs were removed.

`Get-WindowsOptionalFeature -Online` for `Containers-DisposableClientVM`, `Microsoft-Hyper-V-All` and `Containers` returned elevation-required; `WindowsSandbox.exe`, Docker and Podman were not found in the checked command paths. Thus a Windows Sandbox/Hyper-V production experiment is not established by this run. Wellen remains **research-only** pending process confinement and resource/cancellation enforcement, Windows release qualification, licenses/SPDX/SBOM and explicit approval-bridge integration.
