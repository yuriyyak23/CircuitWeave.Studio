# EXT-05 — WaveCrux offline bus transaction handoff (2026-11-11)

> **Current reading guide (2026-11-16):** WaveCrux is a separate project; Studio provides an offline CSV candidate import, not an installed decoder or automatic process execution.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

## Windows candidate UI with pinned VCD (2026-11-12)

The waveform panel now exposes an explicit **Import candidate CSV** action
after a VCD candidate is indexed. Enter a local CSV path and its separately
selected SHA-256, a built-in protocol ID, user-supplied mapping and timing
contract digests, exact VCD anchor names and a tick interval. The adapter reads
the actual pinned VCD transitions, requires known timescale and both CSV row
endpoints to match selected signal transitions, and rechecks VCD and CSV hashes.
It refuses more than 16 anchors or 8192 captured transitions; the existing CSV
parser limits remain. The UI shows at most 100 rows, their raw error flags and
an unqualified label. A selected-file watcher and manual **Recheck CSV and VCD**
are provided; notifications and before/after hashes are not an atomic snapshot.

The supplied mapping/timing digests are identifiers only: Studio does not
authenticate their origin, interpret a protocol configuration or validate
decoder semantics. Matching transition ticks does not prove CSV provenance,
transaction correctness or RTL equivalence. The source-only WaveCrux tree is
not a launched or embedded viewer. In a Windows UI smoke, a synthetic SPI CSV
with two synthetic VCD anchors showed `WRITE` at ticks 10–20; changing the CSV
cleared the observation. The mapping/timing digests used in this UI smoke were
synthetic. EXT05 tests also exercised wrong digest, missing or duplicate signal,
cancelled import, stale VCD, stale CSV and the anchor sample budget. No real
WaveCrux-exported CSV or producer-authenticated mapping was available.
The bounded CSV parser now preserves dynamic field names and values and the
panel displays them beneath each candidate transaction. Quoted commas, doubled
quotes and empty values were tested; empty field names are refused. Fields remain
untrusted report text, truncated in the UI, not independently decoded bus data.
The final fields display has not been interactively checked.
The dynamic header is now validated even when a CSV contains zero transactions;
an empty dynamic name is refused consistently. Cancelling an in-flight import
also disposes its report watcher; this UI cleanup has not been interactively
verified. The EXT05 suite and the ROHD VCD anchor smoke passed after the change.
The UI smoke preceded the final explanatory label and early path-validation
change; those final changes were built but not separately rechecked in the window.
An additional explicit test matched a synthetic SPI row at ticks 5–10 to the
`test.clk` transitions of the installed ROHD `xz_transitions.vcd` fixture;
the CSV and mapping remained synthetic. Run it with `dotnet run --project
tests/CircuitWeave.Studio.EXT05.BusDecode -- --rohd-vcd <absolute-vcd-path>`.
The panel now also offers **Index local VCD without viewer**. It hashes and
indexes the explicitly selected local file, watches for changes and rechecks
the captured digest; the resulting index enables the CSV panel without an
executable path, viewer pin or viewer launch. The observed hash is not
publisher authentication. The capture and recheck are not atomic against a
hostile writer. The VCD smoke (including a local ROHD fixture) and WinUI build
passed. A Windows UI check used a temporary copy of the local ROHD
`xz_transitions.vcd` with no viewer path or executable hash: it reported four
signals, 50 changes and 1 ns, then showed 13 transitions for `test.bin_xz`
including X and Z. After changing the temporary VCD, Studio marked it STALE,
cleared the index/CSV panel and disabled signal reading. This is a focused
fixture check, not waveform fidelity or RTL qualification.

### Typed watcher completion and real stale-event smoke (2026-11-14)

`YosysObservationMonitor.Completion` now returns a typed kind (`Stale`,
`MonitoringFailed`, or `Stopped`) with a separate display reason. WaveCrux CSV
invalidation uses the kind instead of comparing the localized reason string;
ordinary monitor disposal is ignored by the CSV panel, and invalidation is
scoped to the currently selected monitor rather than an unrelated panel
operation's cancellation token. The EXT05 harness now starts a real
`FileSystemWatcher` on a temporary selected CSV, changes its bytes, and verifies
the `Stale` completion; disposal is checked independently as `Stopped`, and a
canceled monitor start is refused. EXT05 passed, and the WinUI Release x64 build
passed with 0 errors and 3 existing warnings. This does not exercise the
interactive panel lifecycle; it remains to be checked in the window.

The CSV panel offers **Choose CSV file**, **Inspect CSV bytes**, and an explicit
**Use observed CSV hash** action. Inspection reads at most 1 MiB and reports
the locally observed digest and size; it neither imports nor authenticates the
report. A separately sourced expected digest may still be entered. The Windows
UI check opened the picker but did not complete file selection through it;
using a manually entered fixture path, inspection showed 68 bytes and the
expected SHA-256, and the separate use action populated the pin. The EXT05
suite checked the measured bytes and cancellation. Import rechecks the pin.

The older statement below that no UI hookup exists describes the historical
initial implementation, not this checkpoint.

**State:** scoped read-only CSV ingestion candidate, not a verified bus decoder or
approved live control integration. **Base:** Studio `main`
`0cd294196861c8ca58afab57adacd3f81d2e3956`; PR #42/#43 merged.
.NET target `net11.0` / C# 15. No changes to solution, executor, registry,
WebView2 CSP, waveform engine or verification authority.

## What works

`WaveCruxCsvFileDecoder` implements the existing
`IExternalBusTransactionDecoder` and reads a **user-selected absolute local
`.csv`** once. WaveCrux's built-in transaction-table exporter writes
`#,Decoder,Start,End,Label,Error` followed by optional dynamic field columns.
The reader supports quoted fields, commas and doubled quotes, preserves raw
`Error` as `DecoderReportedError`, and returns
`ExternalDecodedTransaction` (times, protocol, label, SHA-256 digest of
the row scoped to the complete pinned report hash, including dynamic column names). **These are untrusted observations only.**

The host must issue `WaveCruxCsvPermit` *after* the user explicitly selects
the file; no permit is read from project metadata or from the CSV itself.
The permit pins the exact CSV SHA-256, the immutable waveform SHA-256, mapping
digest, timing-contract digest, protocol ID, source femtoseconds per tick,
mapped signal IDs and active session UUID. `WaveCruxBoundWaveform` is an
independently supplied normalized reader snapshot with the same identities,
exact timescale, last tick and actual four-state transitions. Every CSV
transaction must have **both** start and end tick represented by real
transitions of the explicitly mapped signals, within the requested range
and snapshot. No conversion of raw WaveCrux ticks or guesses about clock,
baud, byte ordering, AXI/APB read/write semantics, X/Z or signal naming.
Unanchorable valid vendor rows are **refused**, not silently interpolated.
This is conservative navigation, not protocol correctness validation.

Imports are fail-closed: one-shot per **host-issued permit object** (including across decoder instances and concurrent calls); `<=1 MiB` CSV,
`<=1024` rows, `<=32` columns, `<=8192` chars per line,
`<=8192` normalized samples, `<=4 MiB` aggregate normalized four-state value characters and `<=64` mapped signal IDs.
Malformed UTF-8/CSV, partial/mixed decoders, foreign waveform/mapping/timing,
out-of-range/unsupported ticks, wrong digest, duplicate row IDs, missing
explicitly mapped signal observations, Unicode format/bidi controls and invalid
session are refused. Network URLs, UNC paths, relative paths, non-CSV paths,
reparse/symlinked files and reparse parents are refused. Existing launch
approvals do not authorize a network service via this API.

### Demonstrated source format / supported vocabulary

| Protocol ID | Exact WaveCrux display value | Upstream decoder | Offline import |
| --- | --- | --- | --- |
| `spi` | `SPI` | CPOL/CPHA, word size, bit order | Anchored CSV row only |
| `i2c` | `I²C` | 7/10-bit addressing, repeated start | Anchored CSV row only |
| `uart` | `UART` | baud/clocks-per-bit, framing | Anchored CSV row only |
| `axi4-lite` | `AXI4-Lite` | five channels, single-beat read/write | Anchored CSV row only |
| `apb` | `APB` | APB3/APB4 | Anchored CSV row only |

The **supported input format is the exporter at pinned source revision**,
not every past/future WaveCrux CSV or all AXI/APB bus versions. The upstream
UI permits customizable decoder-instance labels; those labels, mixed decoder
tables, optional embedded newlines and arbitrary plugin decoders are rejected
by this deliberately narrow adapter. No individual byte decoding is
performed by Studio. Known transaction fixtures in the isolated smoke
project are synthetic records matching the actual export header and
normalized event anchors; they are **not EDA-generated proof traces**.
`cocotbext-axi` patterns inform AXI-Lite/APB scenarios, not execution claims.

## Upstream version and supply chain ledger

| Artifact | Source pin / supported version | License / status |
| --- | --- | --- |
| WaveCrux open core | `Ferrite-Engineering/wavecrux@43a8f1a5481804e70dd84f1abbd6e72a1db26dbf` | Apache-2.0; source consulted, no binary bundled |
| WaveCrux CSV exporter | `lib/features/decoders/widgets/transaction_table_panel.dart` blob `0b8a5921651ea19e12e6b266576d3bca341ddff8` | Header and quoting inspected; not a versioned export ABI |
| cocotbext-axi | `alexforencich/cocotbext-axi@v0.1.28` = `1c0365e261dc5563f7eabb7fd327f2b9dee895de` | MIT; test-pattern reference only |
| WCP | Wire greeting version **`"0"`**; JSON + NUL delimiter; legacy id and spec envelopes | **NOT CONNECTED**; TCP control not approved |
| CXP | Public working-draft line **1.2 / 1.3** (docs/revisions differ); JSON-line, discovery, token/proof requirements | **NOT CONNECTED**; no stable approved IPC contract |
| Studio host | Current `global.json`: SDK `11.0.100`, roll-forward disabled | Uses existing Studio project references; no added NuGet package |
| Native/EDA binary | **None used or bundled** | SHA-256 binary digest **N/A**, invocation **NOT RUN** |

Sources:
- https://github.com/Ferrite-Engineering/wavecrux/tree/43a8f1a5481804e70dd84f1abbd6e72a1db26dbf
- https://docs.wavecrux.app/protocol-decoders
- https://docs.wavecrux.app/automation-and-collaboration
- https://edacrux.app/cxp
- https://github.com/alexforencich/cocotbext-axi/tree/1c0365e261dc5563f7eabb7fd327f2b9dee895de
- https://github.com/Ferrite-Engineering/wavecrux/blob/43a8f1a5481804e70dd84f1abbd6e72a1db26dbf/NOTICES

**SPDX / NOTICE / SBOM:** new Studio source files carry `GPL-3.0-only`,
consistent with the repository's GPL v3 `LICENSE` (no later-version grant
assumed). No copied or statically linked WaveCrux/cocotbext-axi code.
Dependency inventory of this EXT05 change: Studio.Traces → existing
Studio.Contracts; .NET 11 standard library; **zero new NuGet/native/runtime
dependencies**. WaveCrux full binary SBOM, Flutter/Dart/Rust bundled NOTICE,
native Windows hashes and commercial Pro/Enterprise feature permissions
remain unqualified and must be reviewed if a native distribution is ever
added. The source-side WaveCrux `NOTICES` is not a substitute for inspecting
the actual binary.

## Threat model and deliberately disabled capabilities

**Threat actors:** malicious project/workspace files, tampered CSV after
selection, forged decoder text (`PASS`/`Verified`), process/port impersonation
on localhost, replayed session context, oversized records, malicious symlinks
and wrong timebase/mapping. The CSV is not signed or self-describing:
the supplied immutable snapshot/permit are host trust inputs, not claims
verified from CSV. The shared, immutable `WaveCruxCsvPermit` object is the one-use **in-process guard**, not
cryptographic proof of provenance, uniqueness of a newly issued permit
with the same UUID, session revocation, or cross-process replay protection. An
attacker who controls the trusted host inputs can forge an observation;
this adapter cannot establish authenticity or protocol semantics.

**Denied by design:** no Socket/HttpClient/TCP listener, localhost fallback,
WCP control, CXP peer discovery, implicit PATH, binary downloads, scripts,
workspace shell, automatic start on project open, UI/CSP changes, flexible
vendor JSON/PASS parser, byte-order/clock inference, or candidate → Verified
promotion. WCP's loopback binding and CXP's manifest/token alone are
insufficient to establish Studio's reviewed session, scope and permission
policy; browser scripts and other local users/processes can reach loopback
surfaces. Review token origin, nonce/replay, endpoint/process identity,
bounded frames, user opt-in, session revocation on project switch,
OS ACLs, and actual Windows transport before enabling **any** WCP/CXP code.
Current CSP `connect-src 'none'` remains unchanged.

**Trust boundary:** WaveCrux CSV → bounded, SHA-pinned untrusted observations;
Studio's own source/reader snapshot → immutable identity/timebase anchor;
the compiler's verification/evidence authority is independent and untouched.

## Reproduce / execution evidence

Local environment used for authoring: Linux container;
`dotnet --info` → **exit 127 / command not found**;
`command -v wavecrux` → **exit 1 / absent**.
No simulator, waveform decoder, native EDA binary or WCP/CXP command executed.
No network download performed. `dotnet build` / `dotnet test` locally:
**NOT RUN** (no .NET SDK); no claim of test PASS from static source inspection.
The repository uses standalone no-NuGet executable smoke suites; EXT05
follows that convention and does **not** call `dotnet test` without a test
framework just to produce a misleading green exit status.

**Observed GitHub Actions result for PR #50, commit
`7d94fbfb8c9f7b88967d2a52955671b1124756e5` (2026-11-10 22:05 UTC):**
[EXT05 run 42911273652](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911273652)
**FAILURE** and [studio-net11 run 42911273182](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911273182)
**FAILURE**. GitHub reports empty `steps: []`, `runner_id: 0` and a
2–3-second job lifetime for all jobs. None of the commands below reached
a runner; job-log download returned 404 `BlobNotFound`. Precise
infrastructure/permission cause is **UNKNOWN**; no build/test PASS, and
no source/test failure can be inferred from a pre-job failure.
Inspect runner eligibility/billing/Actions restrictions in GitHub before
retesting; this is a **release blocker**, not a skipped green check.

Commands configured in dedicated `ext-st05-bus.yml` (CI results must be
reported from the actual Actions run, never inferred):

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj
dotnet build tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj -c Release --no-build --no-restore
```

Smoke covers five exact built-in display names, true decoder error marker,
quoted CSV and four-state source anchors, same-permit cross-decoder replay and
concurrent consumption, mutable caller-supplied mapping snapshots, field-name
scoped transaction digests, missing mapped signal and Unicode spoofing; adversarial tests: corrupt CSV
header, malformed UTF-8, changed hash, wrong timebase, missing anchor,
reverse tick interval, reused decoder session, foreign session, foreign
waveform, unknown protocol, loopback/network and UNC path attempts,
relative and non-CSV paths, 1 MiB limit, cancellation, and POSIX symlink.
A production Windows x64/ARM64 run, official exported WaveCrux captures,
CXP/WCP conformance/real EDA invocations, cross-process replay defense
and full bus-transaction decoding are **NOT RUN / NOT IMPLEMENTED**.

## Changed-file allowlist

- `src/CircuitWeave.Studio.Traces/External/BusDecoderContracts.cs`
- `src/CircuitWeave.Studio.Traces/External/WaveCrux/WaveCruxCsvFileDecoder.cs`
- `src/CircuitWeave.Studio.Traces/External/WaveCrux/WaveCruxCsvReader.cs`
- `tests/CircuitWeave.Studio.EXT05.BusDecode/{Program.cs,CircuitWeave.Studio.EXT05.BusDecode.csproj}`
- `.github/workflows/ext-st05-bus.yml`
- `docs/implementation/EXT05_BusDecode.md`

No changes outside this list; any optional UI hookup, session token service,
network transport, binary packaging or producer changes require separate
reviewed scope rather than implicit expansion.

## Post-merge correctness review — PR #50

**Review target:** [merged PR #50](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/50),
merge commit `7ab837bfdcb9740ef350859779701474817bd103`.
**Current Studio main at branch creation:** `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`.
This isolated corrective draft changes only `WaveCrux/**`, the EXT05 standalone
tests, the EXT05 workflow and this document. No producer repository writes.

### Confirmed issues / corrections

1. **High — session-permit replay across independent adapters.** The merged
   decoder used a private `_used` field. Reusing one host-issued `WaveCruxCsvPermit`
   reference in two new decoders allowed two imports, contradicting one-use
   authorization. The permit is now a sealed **non-record class** with readonly
   properties and atomic `TryConsume()`; its mapped signal array is copied at
   construction. Both concurrent and sequential second consumption fail.
   **Compatibility:** the positional constructor remains supported; former
   record `with` clones are intentionally disallowed. No other internal
   consumers were found using GitHub code search on current `main`.
2. **Medium — payload digest did not include schema/header.** Hashing only
   `row.RawLine` assigned the same `PayloadDigest` when dynamic header names
   changed with identical cell bytes. It now hashes the lowercase *approved
   full-report SHA-256* followed by a separator and the CSV row string. The
   immutable report digest pins the entire header/values/line endings;
   the row digest remains a navigation ID, **not a cryptographic authority
   over the WaveCrux producer**.
3. **Medium — incomplete claimed mapped signal set was accepted.** Previously
   one observed signal was enough to create start/end anchors even when another
   explicitly required `AnchorSignalIds` member had no normalized observations.
   All explicitly bound IDs must now appear in `WaveCruxBoundWaveform`'s bounded
   sample set; otherwise refuse (conservative false negatives possible).
4. **Low/defense in depth — untrusted invisible format controls.** Strict UTF-8
   alone did not exclude bidi override/isolate characters from displayed
   labels and fields. Reject Unicode category `Format` as well as control chars.
   Windows NTFS `filename.csv:alternate.csv` paths are also rejected
   *before* path normalization. Empty CSV inputs are now refused before open,
   and normalized four-state sample content has its own 4 MiB aggregate
   processing budget, independent of the sample-count limit.
5. **Coverage / supply chain.** Prior smoke only exercised replay of the
   identical decoder instance. It now includes new-decoder shared-grant
   replay, concurrent imports, list mutation, header-column collisions,
   missing mapped IDs, duplicate rows/header, wrong bus display label, bidi
   controls, empty files, wide four-state payload exhaustion and Windows
   alternate streams. Dedicated EXT05 GitHub Actions
   now has **Linux + Windows** jobs, `pull_request`, `push/main` and manual
   triggers, with pinned checkout SHA
   `11d5960a326750d5838078e36cf38b85af677262` and setup-dotnet SHA
   `67a3573c9a986a3f9c594539f4ab511d57bb3ce9`
   (GitHub public `v4` refs checked 2026-11-11).
   Path allowlist enforcement runs only on PR diffs, not unrelated main pushes.

### Security limitations remain

The host remains responsible for creating a genuine, explicitly user-approved
permit once and handing **the same object** to importers. A different object
constructed with an identical UUID cannot be distinguished without a trusted
issuer/revocation service; this package does **not** create a global session
registry or provide WCP/CXP authorization, signed producer identity, or
cross-process replay prevention. No actual WaveCrux binary is bundled or
executed, so CSV origin and timebase still depend on the immutable host
context. Matching tick anchors do not prove bus/clock/byte semantics or
permission to promote verification. A complete UI consent path or tool
execution flow requires a separate reviewed scope; this change stays an
isolated file-handoff backend. **Residual file-system race:** preflight
`FileInfo`/reparse checks are not an atomic OS-level `O_NOFOLLOW` or regular-
file guarantee. A hostile actor who can replace files between approval and
open may still force a failure or blocking special-file open; mapped network
drives also cannot be classified reliably by this path-only API. The
preflight rejects known symlinks/UNC/ADS and zero-length special files,
and the SHA pin detects wrong bytes, but an opened picker-owned verified
file handle / per-platform no-follow open policy is a separate security gate
before using this with hostile concurrent writers.

### Review execution evidence (2026-11-11)

| Command / target | Result |
| --- | --- |
| `command -v dotnet` (local Linux) | Exit **1**, absent |
| `dotnet --info` (local Linux) | Exit **127**, `command not found` |
| `command -v wavecrux` | Exit **1**, absent; EDA invocations **NOT RUN** |
| `git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git HEAD` (container) | Exit **128**, DNS `Could not resolve host`; private repo inspected via authorized GitHub connector |
| `dotnet restore`, `dotnet build`, `dotnet run`, `dotnet test` (local) | **NOT RUN**; no SDK, no fake PASS |
| New Linux/Windows GitHub Actions lanes | **NOT RUN at authoring**; report actual CI result after draft creation |

The current SDK pin is `11.0.100` with roll-forward disabled in `global.json`;
the RC2 value in the original authoring record was superseded. The test executable is a standalone repo-standard smoke
suite; `dotnet test` without a test framework would be misleading. On a
host with that SDK:

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj
dotnet build tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj -c Release --no-build --no-restore
```

**Blockers for a green/production qualification:** an actual .NET 11 Linux CI
result (historical runner failures were before executed steps), real upstream
WaveCrux-exported CSV fixtures with pinned source waveform
timebase, click-through verification of the Windows picker/import flow, and reviewed
auth/session policy before any WCP/CXP implementation. No silent PASS,
no Verified promotion, no native binary/CXP/WCP launch.

### Current Windows execution (2026-11-14)

The pinned .NET 11.0.100 Windows host ran the standalone suite successfully:

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT05.BusDecode\CircuitWeave.Studio.EXT05.BusDecode.csproj -c Release
```

All five built-in protocol fixtures passed. Negative cases rejected stale or
changed CSV/VCD, missing or duplicate anchors, same-object and cross-decoder
permit replay, missing mapped signals, Unicode format controls, malformed or
oversized input, unsupported AXI4 full, non-local/network paths and ADS. Watcher
stale notification/disposal, concurrent replay and four-state memory-budget
controls also passed. A local ROHD VCD fixture was used only as a synthetic
anchor; no WaveCrux producer/exporter or EDA executable ran. This closes the
local Windows execution-evidence gap, not real-export provenance, picker click-through,
the outstanding final-field/cancellation UI review, Linux CI or auth/session
qualification.

The prior blocker wording said Windows picker/consent integration was absent.
That was stale: the current panel already calls the owner-bound
`StudioFilePicker.PickWaveCruxCsvAsync`, validates the returned local CSV path,
clears prior observations, and requires a separate explicit import action.
Static inspection confirms this path is implemented, but the picker itself and
the final dynamic-field display have not been interactively exercised in the
updated WinUI; those remain UI verification TODOs. Project data still cannot
launch a tool or grant permission.

### WSL Linux execution (2026-11-14)

After installing the pinned .NET SDK `11.0.100` in the WSL user's local
directory, the repo-standard console suite also passed on Ubuntu 26.04:

```sh
dotnet run --project tests/CircuitWeave.Studio.EXT05.BusDecode/CircuitWeave.Studio.EXT05.BusDecode.csproj -c Release --artifacts-path /tmp/cw-ext05-linux-artifacts
```

All five built-in protocol fixtures and their negative cases passed. Linux
also exercised rejection of a symlinked report. No WaveCrux exporter or EDA
executable ran. This is local Linux evidence only; GitHub CI still has no
retrievable execution logs and remains unqualified.

### Nullable input handling in the WinUI panel (2026-11-14)

Static review found that clearing CSV path, digest, or required import fields
could previously reach `.Trim()` / `.Split()` before validation. The panel now
guards these inputs before entering its busy state, explains missing values,
disables Inspect/Import/Recheck until their required fields are present, and
maps `SecurityException` to the existing Blocked state. Import still requires
the explicit user action and accepts one to sixteen anchor IDs. These event
handlers have not had interactive WinUI click-through coverage; the standalone
EXT05 suite does not exercise them.

### WaveCrux CSV picker/cancel UX review (2026-11-14)

Static UI review found that the cancel affordance was enabled while the native
file picker was open even though that picker cannot be cancelled through the
panel token; the same status text also implied no observations were imported
for Inspect/Recheck operations. Updated the panel to disable Cancel during the
picker, use an action-neutral cancellation-request message for cancellable
operations, and explain that closing the picker without a selection preserves
the existing CSV selection. The WinUI Release build passed with **0 warnings
and 0 errors**. No GUI was opened and no WaveCrux/EDA executable ran.

At the time of this review, malformed nonempty digest/protocol/tick-interval
values still enabled Import; the follow-up below corrects that behavior.
Interactively verify picker cancel/selection, focus/accessibility, and final
dynamic-field display on WinUI. Portable EXT05 smoke does not cover these
event handlers.

### Inline field validation follow-up (2026-11-14)

The WaveCrux CSV panel now shows bounded deterministic field hints and disables
Import until the current form values pass the existing UI-to-import contract:

- CSV, mapping, and timing digests must be exactly 64 ASCII hexadecimal
  characters after the same `Trim()` already applied by the click handler.
- A nonempty typed path is passed through the existing bounded
  syntax check before it is considered ready. It rejects URL/UNC, relative,
  ADS/device, noncanonical and non-CSV spellings using string/path APIs, with
  a 32,767-character cap. Render performs no filesystem metadata check and
  never reads file contents. A mapped network drive, inaccessible directory,
  missing file or reparse path can only be diagnosed by the existing full
  `ValidateLocalPath` at explicit Inspect/Import time; the Import button is
  therefore not an attestation that these action-time checks will pass.
- Protocol is limited to the five decoder IDs already accepted by
  `WaveCruxVcdImport` (`spi`, `i2c`, `uart`, `axi4-lite`, `apb`).
- Start/end keep the existing default `ulong.TryParse` semantics, must be
  ordered, require an indexed VCD timescale, and may not exceed the indexed
  last timestamp.
- Anchor input keeps per-segment trimming but no longer silently drops empty
  segments. It must contain 1–16 distinct ordinal names, each at most 512
  characters, and every name must exactly occur in the selected VCD catalog.
  Catalog names are cached by index identity, avoiding a full catalog rebuild
  on each keystroke.

Blank required fields show their existing placeholders/guidance without an
error hint on first render, while separate readiness checks keep Import
disabled. Nonempty invalid values show field-specific errors. `ImportAsync`
runs the same field validation again before entering busy state;
the `WaveCruxVcdImport`, VCD readers, permit, digest trust, and evidence
semantics are unchanged and remain the final enforcement. This is UI
prevalidation only; the existing portable suite does not execute WinUI event
handlers.

Verification on Windows with .NET SDK `11.0.100`:

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT05.BusDecode\CircuitWeave.Studio.EXT05.BusDecode.csproj -c Release --no-restore
dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 --artifacts-path "$env:TEMP\cw-wavecrux-path-validation-20261114" --nologo -v minimal
```

EXT05 exited **0** with all five built-in protocol controls and the existing
stale/digest/duplicate-anchor/missing-map/path/budget/cancellation negatives
passing. WinUI Release `win-x64` build exited **0**, **0 warnings, 0 errors**.
No GUI or EDA process ran; no event-handler test is claimed.
The suite's existing path negatives cover remote/non-local inputs and
alternate-data streams at the reader boundary; they do not directly assert
WinUI button state or inline hint rendering. Syntax-only helper behavior has
no direct unit test; interactive rendering also remains unverified.
