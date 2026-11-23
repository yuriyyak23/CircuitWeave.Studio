# EXT03 — waveform viewer scoped handoff / snapshot-bound selection

> **Current reading guide (2026-11-23):** UIv2 supports bounded embedded VCD preview and a separate prepare-only GTKWave preview followed by an explicit **Open in GTKWave…** action. The handoff is bound to the current accepted session/revision, unique admitted VCD ID/SHA and inspected executable/runtime identity, and uses the existing one-use host. Passive page open does not launch GTKWave. Native action, lifecycle and accessibility acceptance remain open; opening a viewer does not establish trace fidelity. Operator-selected local files and the bundled sample remain separately labeled.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

**Current integration recheck · 2026-11-23:** `EXT03.Viewers` passed 26 hermetic cases and the UIv2 contract smoke passed 1,048 checks. The first uses a fake runner; the second is a pure contract smoke. Neither invokes installed GTKWave or observes native keyboard/UIA/DPI behavior. Native acceptance is tracked separately in [technical debt](../technical-debt/TODO.md#uiv2-td-05--gtkwave-handoff-in-uiv2-simulation).

P00 checksum verification now disables its manifest path field while work is in
flight and binds completion to a monotonic manifest-selection revision. If the
selection changes despite the disabled control, the old result is discarded.
The UX11 GTKWave cancellation smoke covers the revision guard; native editing,
responsiveness and accessibility checks remain NotRun. The checksum list still
proves only local byte consistency, not producer origin or RTL equivalence.

Waveform preview origin disclosure (2026-11-17): the preview card distinguishes
published workspace artifacts (project/artifact identity and captured bytes),
operator-selected local files (local byte identity only), and the bundled demo
sample (explicitly “not a simulation result”). All three retain RTL verification
`NotRun`. UX11 projection assertions cover the labels and caveats. This does not
change preview eligibility or the explicit pinned GTKWave handoff gate; native
visual/Narrator acceptance of these new labels remains `NotRun`.

The Tool Center host wrapper now links explicit GTKWave handoff cancellation to
the accepted host-session lifetime. UX11 disposes the session while a synthetic
open action is pending; the fake runner observes cancellation and the handoff
returns `Cancelled`. No GTKWave executable was started by this test. Native
cancel timing, process-tree termination, staging cleanup and accessibility
remain NotRun; closing the Studio session after a viewer has already been handed
off is not claimed to close that viewer.

## Interactive project-published VCD preview (2026-11-14)

Fresh interactive WinUI review loaded the producer's
`dispatch-addiw-publication-v1/studio.project.json`, selected the published
`windows-candidate-waveform`, and displayed `Candidate preview ready · viewer
NotRun · RTL verification NotRun`. The UI's read-only candidate handoff summary
matched the artifact record: VCD, 16,632,544 bytes, SHA-256
`E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427`. The
project remains explicitly `STRUCTURAL ONLY — NOT VERIFIED` with no hardware
proof. This validates selection and preview binding for that local artifact;
it does not establish trace-to-RTL fidelity.

The first attempt to check runtime through an already-open Studio process did
not change the panel. That process was running binaries timestamped before the
current panel source; the result was not evidence about the current source.

## Fresh-source runtime and handoff (2026-11-14)

Built the active `CircuitWeave.Studio.WinUI` project into a separate temporary
output with project references enabled (Release, 0 errors; two existing
nullable warnings in `PhysicalReportProjection.cs`). Launched that build,
reselected the manifest-listed VCD, and completed **Check candidate**. The
interactive **Check GTKWave runtime** captured 329 recursive runtime DLL pins
plus the executable, set identity
`71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`, matching
the current startup profile. The explicit **Allow once and open GTKWave**
action completed its version/runtime rechecks and opened the pinned
`4.0.0-prealpha` viewer.

The GTKWave window title and process command line identified the staged
`waveform.vcd`; its 16,632,544 bytes and SHA-256
`E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427` matched
the manifest-published candidate. At the initial observation, the viewer was
left open and staging cleanup was pending. Follow-up below records normal
viewer close, exact invocation-home removal, and the eventual Studio result.
This confirms a real approved handoff of this candidate; its project still
declares `STRUCTURAL ONLY — NOT VERIFIED`, and the waveform's relation to RTL
remains unqualified.

### Handoff completion and cleanup follow-up (2026-11-14)

The actual GTKWave process was closed through its window, then checked by PID;
the exact invocation directory
`%TEMP%\\cw-gtkwave-home-olmj0w3t.lqu` no longer existed. Studio initially
still displayed its “Rechecking runtime, version and waveform…” busy state
while the viewer was open. After the viewer closed and Studio was raised, the
panel displayed `Viewer handoff started` and its controls were enabled. This
proves eventual UI completion and cleanup-on-exit for this run, but does not
establish whether the apparent delay was handoff latency or a stale refresh of
the hidden window. Responsiveness while the viewer stays open remains
unverified. Interactive indexing is recorded below. No RTL inference follows.

### Handoff return-path source audit (2026-11-14)

The earlier busy-state observation does not by itself show that current-source
handoff waits for the viewer to close. The inspected `GtkWaveApprovedHandoff`
runner returns `StartedAndRunning` after a 750 ms startup observation when the
viewer job remains active, then monitors job quiescence and performs staged-file
cleanup in the background. The panel awaits that task and clears its busy state
in `finally`. The synthetic GTKWave job lifecycle suite passed root/child,
held-pipe/file, reparse, cleanup, cancellation, timeout, process-cap and output
overflow cases. This confirms the runner lifecycle, not foreground WinUI
responsiveness; the original interactive observation may have been a stale
refresh of a hidden window, and no second UI inspection was performed.

### Runtime inventory wording correction (2026-11-14)

Static UI review found the runtime-check status called every pinned DLL
"direct", while `GtkWaveRuntimeSnapshot` includes top-level `bin` DLLs and
recursive DLLs under the selected `lib`. The status now names both scopes and
continues to report `version NotRun`; hashing a runtime set does not query or
authenticate the declared GTKWave version. Release build and ToolProviders
startup/runtime smoke were rerun after the wording correction.

### Interactive bounded VCD indexing (2026-11-14)

In the fresh WinUI runtime-check window, pressed **Index selected VCD** for the
same manifest-bound `windows-candidate-waveform`. The UI accessibility state
and rendered panel showed `VCD index · 6 signals · 427355 transitions · last
tick 284960 · timescale 1 s · UNQUALIFIED / NotRun`, with six hierarchical
signals listed under `scalar_immediate_dispatch_golden_tb.dut`. No external
viewer was required for indexing. This confirms the real published artifact
can be indexed and summarized in the UI; it does not authenticate the producer
or infer trace values, simulation fidelity, or RTL equivalence. The WinUI `Read VCD signal` action was then exercised in a fresh current-source
session: exact signal `scalar_immediate_dispatch_golden_tb.dut.opcode`, ticks
0–284960, returned `100 observed transitions · UNQUALIFIED / NotRun`. This
confirms the bounded page is rendered by the UI for the selected local artifact.
The Release `CircuitWeave.Studio.VcdIndex.Smoke` suite also passed its bounded
pagination, stale digest/cursor, exact alias, cancellation, sparse million-event
index and malformed-input controls; symlink creation was unavailable on this
account, so that fixture was skipped. A new `--inspect-signal` mode queried the
exact `opcode` signal in this same real VCD: it returned a 100-transition first
page and a 100-transition continuation page, with advancing authenticated
cursor and the expected observed SHA. The current-source WinUI **Read VCD signal** action has now also rendered its
first 100-transition page for that exact signal (see the interactive check
above).

The runtime result also exposed stale UI wording that still said nested plugins
were excluded after recursive `lib` capture had been added. Updated both the
active packaged WinUI panel and the separate WinUI2 prototype: the display now
says that pins cover the executable, top-level `bin` DLLs and recursive DLLs
under the selected `lib`, while files loaded from other paths and Windows
system DLLs remain outside the snapshot. Both Release projects compile with
zero errors; the active WinUI build has two existing nullable warnings, and
WinUI2 has those plus its existing `WorkbenchSidePanels.cs` warning. This
clarifies the observed boundary without claiming full dependency closure or
publisher authentication.

After the wording update, Release smoke reruns passed: WaveformViewers.Smoke
(30 positive/negative cases), EXT03.Viewers (26 hermetic cases), and
ToolProviders.Smoke (119 assertions). They cover preview digest binding,
approval and argv boundaries, stale bytes/profile, cancellation, timeout, DLL
identity parsing, startup profile checks and no-confinement behavior. No EDA
binary was needed for these suites. Link-creation controls were skipped where
the account/runner disallows links; those cases remain unverified here.

## Fresh local rerun (2026-11-14)

The Release GTKWave runtime harness was rerun from the active per-user profile
against the primary installation and producer-origin
`CircuitWeave ExTool\artifacts\candidate-golden-addword-2026-11-13-p00\trace.vcd`.
The captured runtime contained 244 direct DLLs with identity
`1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`.
The actual pinned `4.0.0-prealpha` GUI opened the approved staged trace and
closed normally; the staged bytes matched the source digest and cleanup removed
the staged file. Missing consent, wrong version, post-preview trace mutation,
pre-launch cancellation, and changed/added/removed or malformed/wrong-architecture
DLL controls were refused. This confirms explicit handoff and tested runtime
identity only; it does not establish waveform fidelity or RTL equivalence.

## Runtime qualification recheck (2026-11-14)

`GtkWaveRuntimeSnapshot` now checks every direct DLL as a native AMD64 PE32+
DLL, in addition to the existing executable check, byte pins and count/size
limits. A text file, executable renamed to `.dll`, wrong-architecture DLL or
managed assembly cannot become a new runtime snapshot. This is a structural
compatibility check, not a guarantee that every import resolves or a sandbox.
Nested plugins and system DLLs remain outside this snapshot.

The primary installation (not `final`) passed with 244 direct DLLs and unchanged
runtime identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`.
The actual pinned GTKWave `4.0.0-prealpha` opened the P00 AddWord candidate pack's
847,213-byte `trace.vcd` (SHA-256
`A7D3D5CF2B0496A8BDF4E21D89AA33D231E2447D17AA2639C32209E406A95D68`) through
the approved bridge. The harness observed a matching staged file and its
removal after closing GTKWave. It also refused missing consent, wrong version,
changed waveform, cancellation, changed/added/removed DLLs and the three new
invalid-DLL cases; restoring each mutation re-established the positive control.
This was a native GUI handoff harness, not a fresh interactive WinUI check or
an independent check of waveform values or C# ↔ HWIR ↔ RTL equivalence.

Commands rerun: `dotnet run --project tests/CircuitWeave.Studio.EXT03.GtkWaveRuntime
-- <canonical-gtkwave.exe> <canonical-suite-lib> <canonical-P00-trace.vcd>`;
`dotnet run --project tests/CircuitWeave.Studio.WaveformViewers.Smoke` (30 cases);
`dotnet run --project tests/CircuitWeave.Studio.EXT03.Viewers` (26 cases);
`dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke` (115
assertions). Symlink creation was unavailable in the hermetic suites; that
scenario remains unverified locally. Use canonical native Windows paths;
slash-separated aliases are refused before preview.

## Project-published waveform preview (2026-11-13)

The WinUI waveform panel now lists VCD/FST artifacts from the currently loaded
`studio.project.json`. Selecting one binds the preview request to the loaded
project ID/path and the loader-inspected artifact record, path, size and actual
SHA-256. The adapter receives that digest as an expected identity and rechecks
the bytes before preview. A project/artifact snapshot change invalidates the
preview and index; stale selections cannot be checked or opened. Opening GTKWave
still requires the separate runtime check, version pin and explicit approval.
This is data browsing only and never marks RTL verification as passed.

The binding logic has positive and negative smoke coverage (current project,
project switch, changed bytes, unlisted artifact, matching digest and stale
digest). A fresh WinUI Debug build compiled the panel. Interactive WinUI also
selected the published `windows-candidate-waveform` from the loaded captured
MultiplyWord project and completed **Check candidate** with the manifest-bound
digest; the panel showed `Candidate preview ready · viewer NotRun · RTL
verification NotRun`. No viewer launched in this check. This confirms the UI
path for this local bundle only; it does not prove that its waveform reflects
the candidate RTL. The earlier P00 candidate VCD handoff was explicit, but this
still does not qualify a producer-wide versioned bundle contract linking traces
to matching HWIR/RTL/provenance.

## Windows viewer preview checkpoint

### Real FST compatibility correction

The previous wrapped-FST signature check incorrectly treated the first 64-bit
field as reserved and required zero. A real `transaction.fst` from the root
OSS CAD Suite was therefore rejected, while an unfinished zero-length section
could pass. The check now requires the section length to equal the complete
file size minus the tag byte, checks the existing uncompressed-size bound and
gzip magic, and rejects zero or inconsistent section length. This matches the
section-length finalization in [Icarus Verilog's libfst writer](https://github.com/steveicarus/iverilog/blob/master/vpi/fstapi.c).

On Windows x64 the approved GTKWave handoff opened temporary copies of both the
suite's gzip-wrapped `transaction.fst` and native-header `des.fst` in the real
tool. The Studio UI also accepted the wrapped file and opened a GTKWave window
with that file in its title. The source samples in the installed tool directory
were not modified. The waveform smoke test additionally rejects incomplete and
length-mismatched wrapper fixtures. These checks do not decode or validate the
gzip payload, compare signal values or establish provenance or RTL correctness;
the FST signature check remains a bounded preflight, not a file parser. No GHW
or 1 GiB performance/fidelity test was performed.

### Approved GTKWave handoff

On Windows x64 the panel can now launch the selected GTKWave after **Check
candidate**, **Check GTKWave runtime**, entering the expected version, and
clicking **Allow once and open GTKWave**. That click authorizes the fixed
version probe and one fixed waveform handoff through the existing one-use
`ApprovedToolBridge`. The action identity includes the captured runtime set,
waveform digest and path. The adapter revalidates the exact preview and VCD/FST
bytes, and the runner rechecks the direct DLL set and waveform before launch.
The runner passes no shell or project-provided flags, sets an isolated temporary
working/home directory and a controlled DLL search PATH, and caps stdout and
stderr at 64 KiB each. A viewer still running after 750 ms remains open; a
separate background observer drains output and terminates it on overflow.
There is a 60-second budget for each approved action and cancellation before
handoff terminates the process. Temporary home directories are removed only if
empty and may remain after a viewer writes configuration or the application
exits abruptly.

This is a trusted local desktop application, not an AppContainer sandbox. At
this initial direct-DLL checkpoint, nested GTK plugins, installation data and
Windows system libraries were outside the identity. Later runtime pinning below
expands coverage recursively under the selected `lib`; DLLs loaded from other
roots and Windows system libraries remain outside it. The configured
installation must be trusted. Path and hash checks do not eliminate races with
a hostile writer. The local EXE/DLL hashes do not authenticate the publisher.
A launched window or matching hashes do not verify RTL. Surfer remains
preview-only.

The real installed GTKWave 4.0.0-prealpha opened the demo VCD through Studio's
button and through the dedicated harness. The harness also checked refusal
without approval, a wrong version and a waveform changed after preview, plus
changed/added/removed DLLs. The sample explicitly says it is not RTL simulation.
These observations are not a full audit of GTKWave or its dependency tree.

The panel also has **Check GTKWave runtime**: supply the suite `lib` directory
alongside `gtkwave.exe` and its expected EXE hash. Studio checks the EXE is a
native Windows x64 PE, hashes it and all direct `.dll` entries in the EXE and
selected library directories, and shows a set digest and count. The check is
read-only, cancellable, bounded to 1024 DLLs and 1 GiB total, and refuses links
and case aliases. On this local install it captured 244 direct DLLs. Tests on
copies refused modified, added and removed DLLs and pre-cancellation. This is
preparation for binding an approval to runtime bytes, not a launch permission.
Nested plugins, GTK data files, system DLLs, publisher authenticity and races
against a hostile concurrent writer are outside this identity snapshot; the UI
runtime inventory was subsequently exercised through the Studio button. The
handoff above revalidates the observed direct set; the stated boundaries remain.

WinUI exposes **Waveform viewer** for a read-only GTKWave/Surfer candidate
preview. Enter the absolute viewer executable path, an independently selected
EXE SHA-256 pin and a local VCD/FST path, then select **Check candidate**.
The existing `WaveformViewerAdapter.PreviewAsync` checks local paths, native
header, pin, bounded format signature and waveform SHA-256. The panel displays
the captured path, size and digest and has cancellation. Preview itself never
launches or authorizes a viewer. The later GTKWave handoff described above
requires its own explicit action. Neither SHA nor a viewer proves RTL behavior.

On Windows x64, this panel accepted the installed GTKWave EXE and the local
`samples/HybridCPU/scalar_addw.sample.vcd`, displaying its 310-byte size and
SHA-256. An incorrect EXE digest produced an explicit mismatch refusal. The
sample labels itself as demonstration data, not RTL simulation. Separately,
outside Studio, installed GTKWave opened that VCD in its own window with the
OSS CAD Suite `bin` and `lib` in the probe process PATH; GLib reported that a
session D-Bus binary was unavailable. This is not an integrated Studio launch.
The preview SHA-256 for the locally observed EXE was
`62CEFC045DA00075D0191A094B9623BE52925454D0645D85C6CF1350B1DFB1A6`;
it is a local observation, not a publisher authenticity assertion.

**Date:** 2026-11-11. **Base main:** 0cd294196861c8ca58afab57adacd3f81d2e3956 (merged #42, #43).
**State:** code + hermetic tests committed; Windows CI and real EDA/native GUI NOT RUN at authoring.
No global CSP, parser, WinUI shell, evidence authority, other repositories or project file was changed.

## Implementation and trust boundary

- ExternalViewerHandoff.cs: immutable five-product capability catalog; one-use host-issued
  UI gesture; mandatory waveform snapshot version and SHA-256; approved host profile
  with full native executable SHA-256/version; repeated binary and waveform hash
  preflight surrounding affirmative consent. Scripts, relative/remote paths, links,
  optional argv and missing pins fail closed. WaveCrux uses ONLY the injected
  IExternalApprovedToolHandoff: there is no second executor/registry here.
- Existing WaveformViewerAdapter is unchanged. Surfer/GTKWave VCD/FST delegate to its
  already approved file handoff, existing user consent and process runner. GHW remains
  blocked for the baseline adapter even where upstream software advertises GHW.
- Existing ApprovedToolBridge / ApprovedStudioToolExecutor is unchanged.
  EXT03's test broker exercises the real one-shot approval and exact-argument
  policy with a fake IToolProcessRunner. The production WinUI host does NOT yet
  supply a WaveCrux bridge: native WaveCrux launch is BLOCKED. NativeFileArgumentReviewed
  is true only in synthetic tests; a production host must audit an actual pinned
  upstream CLI contract before enabling it.
- SessionBoundViewerControl.cs: typed in-process transport; session only created after
  a successful explicit approved handoff, bound to waveform SHA-256/snapshot version,
  native executable hash/tool version, source-map SHA-256, fixed timebase, nonce digest
  and approved action. Every selection requires fresh UI consent and hash revalidation
  before/after; malformed signal ID, invalid time range, project switch, file replacement,
  wrong digest and closed session are rejected. No hostname, port, web origin, socket
  or network API. The nonce digest is CORRELATION ONLY, not TCP authentication.
- ViewerSessionContracts.cs preserves the #43 positional API, adding init-only
  waveform version, tool version, executable SHA-256 and timebase. No Verified state
  can be produced by the viewer or external PASS/JSON/exit code.
- Strict WebView2 connect-src 'none' policy remains unchanged. WCP/CXP default ports,
  external URL, manifest-driven launch and Flutter embedding are prohibited.

**Security caveat:** full file-byte SHA256 and path rechecks are NOT an OS-handle
binding. A privileged malicious local writer may replace a file after final hash,
before OS open. Real deployment requires protected immutable installation and
waveform directories/ACL, an audited OS broker and race tests. MZ/ELF magic is
not a cryptographic signature. No native EDA or Windows GUI was actually started.

## Objective feature comparison (upstream descriptions, NOT measured performance)

| Product | Published format support | Current Studio EXT03 | Cursor / source navigation |
|---|---|---|---|
| Surfer | VCD/FST/GHW upstream | Existing VCD/FST approved file handoff only | Native viewer UI; Studio source mapping not inferred |
| GTKWave | VCD/FST and GHW depending on build | Existing VCD/FST approved file handoff only | Markers and third-party script/editor integration, not Studio mapping |
| WaveCrux | VCD/FST/GHW, protocol decoders | Windows/Linux/macOS upstream; host one-shot broker skeleton, real native CLI BLOCKED | WCP/CXP upstream; sockets intentionally not connected |
| ROHD Wave Viewer | VCD/FST/GHW | Flutter/web/VS Code; Linux CLI documented; Windows native wrapper BLOCKED | Source navigation only if compatible ROHD source-location maps are supplied |
| VaporView | VCD/FST/GHW | VS Code extension, manual alternative; no WinUI embedding | VS Code editor links, not Studio cross-probe |

References: WaveCrux https://github.com/Ferrite-Engineering/wavecrux ;
ROHD https://github.com/intel/rohd-wave-viewer ;
VaporView https://github.com/Lramseyer/vaporview ;
Surfer https://surfer-project.org/ ;
GTKWave https://github.com/gtkwave/gtkwave .
WaveCrux documents WCP 54321 and CXP 54322. Neither port is opened by EXT03.
ROHD EmbeddedWaveViewer and SignalWaveformApi are Flutter APIs, not WinUI/.NET APIs.
ROHD hosted web viewer/VS Code and VaporView VS Code are **manual alternatives**,
not automatically launched with manifest URL or local file query parameter.

**Actual fidelity/usability PoC NOT RUN:** no real Windows viewer binary installed,
no real producer VCD/FST/GHW compared, no X/Z/alias/timescale/cursor fidelity,
1GiB+ load/peak RAM benchmark, real source click-through, Windows ARM64 test,
accessibility/packaging or hardware proof. The fake FST header/GHW opaque bytes in
the smoke project ARE NOT a waveform decode or a fidelity assertion.
For a future measured PoC record the same immutable real source SHA256,
signal set, X/Z values, timebase/cursor ticks, aliases, source-map digest, load
time, peak memory, and error/unsupported results for all candidates.

## Tool/OS readiness matrix

| Platform | Surfer/GTKWave | WaveCrux | ROHD | VaporView |
|---|---|---|---|---|
| Windows x64 | existing file-level API; physical GUI NOT RUN | fake bridge test only; real CLI BLOCKED | Windows Flutter wrapper BLOCKED | VS Code manual |
| Windows ARM64 | NOT RUN | NOT RUN | BLOCKED | NOT RUN |
| Linux | existing file-level API, hermetic runner | fake bridge test only | Linux desktop CLI upstream; not wired | VS Code manual |
| macOS | NOT RUN | NOT RUN | NOT RUN | VS Code manual |
| WebView2 | no embedding | BLOCKED | BLOCKED | BLOCKED |

## Reproduction / executed vs unexecuted

Environment when authoring: GitHub connector and local container without .NET SDK.
- Local command: dotnet --info ; exit code 127: dotnet: command not found.
- Local command: git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git HEAD ;
  exit code 128: DNS resolution error. No git checkout or native tool invocation.
- Native EDA tools, Windows GUI, ROHD Flutter wrapper, WCP and real waveform corpus:
  NOT RUN, not asserted PASS.
- Historical authoring checkpoint: `global.json` then pinned SDK 11.0.100-rc.2.26504.105 (.NET 11 RC2). Current repository pin is SDK 11.0.100 with roll-forward disabled.
- New separate GitHub Actions workflow ext-st03-viewers.yml uses
  ubuntu-latest and windows-latest (read-only checkout), then:

~~~sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT03.Viewers/CircuitWeave.Studio.EXT03.Viewers.csproj
dotnet build tests/CircuitWeave.Studio.EXT03.Viewers/CircuitWeave.Studio.EXT03.Viewers.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT03.Viewers/CircuitWeave.Studio.EXT03.Viewers.csproj -c Release --no-build
~~~

Dotnet run is the real test runner for this standalone smoke project:
any failed check throws and exits nonzero. Dotnet test is NOT RUN; this is
not an xUnit/VSTest project, so a no-tests-discovered zero exit is not PASS.
Targeted negative cases: no gesture/replay; denied consent/cancel; missing approved
binary, wrong tool digest/version, PATH/script/extra argv; wrong file hash,
format and path; same-size waveform mutation, swapped profile; wrong nonce,
source digest, signal ID and time range; switched snapshot and consent-time
file replacement. Positive synthetic test uses EXISTING ApprovedToolBridge +
one-shot ApprovedStudioToolExecutor and a fake IToolProcessRunner, with exact
literal argv. CI exact run results and exits must be read from its job logs,
not inferred from declared workflow.

## SPDX / licenses, NOTICE, SBOM, pins

Studio root LICENSE is GNU GPL version 3: new source markers are
SPDX-License-Identifier: GPL-3.0-only. No vendor source or binary copied,
installed or redistributed. No additional third-party NuGet dependencies:
the isolated tests reference existing WaveformViewers and ToolProviders
(and transitive Contracts). This is a source dependency inventory only,
not a generated CycloneDX/SPDX artifact SBOM. Real shipping must produce
transitive SBOM and redistribute licenses/NOTICE as applicable.

WaveCrux open core: Apache-2.0 and upstream NOTICES/trademark terms.
ROHD Wave Viewer: BSD-3-Clause. VaporView currently advertises GPL-3.0.
Surfer/GTKWave license and Windows binary dependency inventory must be
reverified for the EXACT chosen distribution; none are bundled here.
Pro overlays, Dart/Flutter, Rust DLLs, fonts, codecs and host embedding
license conditions require separate audit.

**No real viewer binary version or SHA-256 is pinned in this PR**, because
none was installed/inspected for real invocation. Synthetic fixture hashes
are generated dynamically for tests only. Never substitute a fake digest:
real launch stays blocked without audited upstream commit/tag, executable
binary SHA-256, Windows architecture, dependency SBOM, approved CLI argv
and immutable host-managed install/profile. Approval status is not a
cryptographic signature or a verified hardware result.

## Explicit blockers

1. Production adapter enum/project reference and WinUI host wiring are
   outside the allowlist. The host must inject a one-shot ApprovedToolBridge
   implementation, and its actual WaveCrux argv must be independently
   established; no production executable has been qualified.
2. ApprovedStudioToolExecutor models bounded completed commands with output
   bytes, not a persistent GUI. A real interactive process lifecycle needs a
   reviewed host broker and OS ownership; a fake-runner receipt proves only
   permission sequencing.
3. No verified Windows native/Flutter ROHD wrapper. Manual browser/VS Code
   alternative only; strict WebView2 CSP cannot be relaxed silently.
4. No authenticated bounded WCP/CXP IPC, web origin, end-to-end cross-probe or
   source-navigation implementation. In-process transport tests do not prove
   network authentication. No second waveform renderer is created.
5. Real WinUI click wiring, install verification, Windows x64/ARM64 manual UX,
   cross-platform format fidelity and real large-waveform benchmarks are NOT RUN.

**Trust limit:** candidate read-only file handoff and session selection only.
No Verified promotion from JSON, PASS, tool exit zero, source guess or cursor.

## First GitHub Actions attempt (2026-11-10 22:08 UTC)

- EXT03 workflow run https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911664347:
  **FAILURE** on both ubuntu-latest (job 130163587974) and windows-latest
  (job 130163587416). Workflow jobs returned no step records and logs endpoint
  returned BlobNotFound/404; therefore no dotnet restore/build/test command or
  process exit code is verified as executed. Cause cannot be determined from
  available job details; do not attribute this to code compilation.
- Existing S12 workflow https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911664122:
  **FAILURE** on both OSes, similarly zero job steps. Existing studio-net11
  workflow https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911663975:
  **FAILURE**, also no job-step details. These are check results, not proof that
  a C# compiler was reached. Debugging GitHub Actions runner/permission/billing
  availability requires repository-owner access to detailed check annotations.
- **Effective status:** EXT03 .NET 11 build/run tests NOT RUN / UNVERIFIED;
  GitHub Actions infrastructure checks FAILED. Do not merge based on the
  synthetic tests or the existence of a workflow alone.

## Post-merge security audit and fix (2026-11-11, follow-up to merged PR #56)

**Current base checked:** main `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`.
Original PR #56 merged as `e616850bcfddddddce9d26b2fa98732b0de66cc4`,
despite unavailable passing .NET/EDA verification. The follow-up changes only
`WaveformViewers/External/**`, the dedicated EXT03 smoke project, this doc and
`ext-st03-viewers.yml`. No WinUI/CSP/parser/producer/evidence files are changed.

### Verified code-level defects found in #56

1. **High — forgeable launch-to-session elevation**: public
   `ExternalViewerOpenResult(ViewerStatus.Launched, ..., Candidate)` could be
   constructed by any caller, and `SessionBoundViewerControl.TryCreate`
   relied on its public status/preview to create an enabled selection session.
   **Fix:** success from the trusted handoff path now carries an *internal*
   `ExternalViewerHandoffProof` tied by object identity to the original preview.
   It is consumed exactly once using `Interlocked.CompareExchange`. Manually
   constructed Launched results, cloned/tampered previews and replayed results
   cannot open a control session.
2. **High — signal selection not actually bound to source mapping**: #56
   checked only signal-ID *syntax* and a self-declared source-map digest. Any
   syntactically valid nonexistent signal and any out-of-waveform time index
   could flow to the injected transport. **Fix:** a mandatory
   `IExternalViewerSignalSelectionIndex` is supplied by the **trusted host
   snapshot mapping**, not project/viewer metadata. Creation requires matching
   waveform SHA-256/version, source-map SHA-256 and timebase; navigation enforces
   membership and maximum tick both before and after per-selection consent.
3. **Medium — concurrent hashing/consent dispatch**: #56 allowed overlapping
   per-navigation SHA-256 scans of up to 8 GiB waveforms and simultaneous
   consent/dispatch on the same control. **Fix:** a non-queuing single-flight
   semaphore refuses concurrent selections; closing a session cancels active
   hashing, consent and transport by a linked cancellation token. The trusted
   transport and consent implementation must honor cancellation. This does
   **not** make O(file-size) hashing per cursor navigation acceptable for
   large-file UX; a future protected handle-bound immutable snapshot broker
   and measured throughput benchmark are still required.
4. **Medium — mutable action provenance**: the #56 workflow referenced
   floating action tags `checkout@v4` and `setup-dotnet@v4`. **Fix:** aligned
   full action commit SHA pins to the already merged EXT00 `studio-net11`
   workflow; no global workflow changed.
5. **Medium — insufficient negative coverage**: added explicit forged
   `Launched`, cloned preview, receipt replay, wrong map/version/timebase,
   unknown signal, out-of-range time, changed executable, and source-map
   replacement during approval, concurrent selection refusal, and session-close
   cancellation regression checks. All tests use injected fake
   process/typed transports, never a real WaveCrux process.

### Integration and residual blockers

The attestation certifies **only** a positive result from the trusted
`IExternalApprovedToolHandoff` injection. It is NOT a cryptographic
signature and cannot independently prove that a real OS process exists.
The host implementation must use the single approved
`ApprovedToolBridge/ApprovedStudioToolExecutor` with a verified fixed CLI,
one-use action and protected installation roots. The production host/broker
binding remains **NOT IMPLEMENTED** because changing its project references
and WinUI composition would violate the original allowlist. A malicious host
implementation that forges receipts or passes attacker-controlled signal
catalogs is outside this module's trust boundary; this does not justify
enabling remote control. Injected typed `IExternalViewerBoundTransport`
can itself be implemented unsafely; no network IPC is audited or authorized.

No verified Windows ROHD wrapper, native WaveCrux binary, CLI syntax/digest,
WCP/CXP channel, source-navigation UI, 1 GiB VCD/FST/GHW RAM/fidelity
benchmark, WinUI UI click wiring or independent hardware evidence is added.
Status remains **BLOCKED/UNQUALIFIED** for these features. The hash/path
revalidation is still subject to privileged filesystem TOCTOU between the
final check and OS/open or transport send; use protected immutable snapshots
and a handle-bound broker for stronger guarantees.

### Reproduction and evidence limitations

Target framework: `net11.0` / C# 15. The current repository SDK pin is
`11.0.100` with roll-forward disabled; the RC2 value in the original authoring
record was superseded. Use the *isolated*
`ext-st03-viewers.yml` Ubuntu+Windows matrix:

~~~sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT03.Viewers/CircuitWeave.Studio.EXT03.Viewers.csproj
dotnet build tests/CircuitWeave.Studio.EXT03.Viewers/CircuitWeave.Studio.EXT03.Viewers.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT03.Viewers/CircuitWeave.Studio.EXT03.Viewers.csproj -c Release --no-build
~~~

Authoring environment check: `command -v dotnet` returned **not found**;
`git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git HEAD`
failed due to DNS. **No local dotnet build/test or EDA/native GUI invocation
executed**, and CI availability/exit codes must be checked on the corrective
PR's actual run. Original EXT03 run 42911664347 and newer main-wide
studio-net11 runs were failed/unreadable in the available GitHub metadata;
they are **not** evidence of a passing test. Smoke test console output is
only a planned assertion suite until CI actually executes it. `dotnet test`
does not discover these console checks; avoid treating an empty discovery as PASS.

SPDX remains GPL-3.0-only under Studio's GPLv3 root LICENSE.
No upstream source, binaries, vendor assets or NuGet packages were introduced.
Upstream NOTICE, redistribution and transitive binary SBOM obligations are
unchanged and must be completed before packaging.

### Corrective PR #72 first CI observation (2026-11-11)

- [EXT03 workflow 43031112473](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/43031112473):
  **FAILURE**, both Linux (job 130558089860) and Windows
  (job 130558090221). GitHub returned `steps=null` in both job summaries;
  attempted Ubuntu job log fetch returned `404 BlobNotFound`.
  **No evidence that .NET restore/build/console smoke ever executed.**
- [Existing S12 workflow 43031112525](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/43031112525):
  **FAILURE** on both platforms, also `steps=null`.
- [studio-net11 run 43031112449](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/43031112449):
  was **in progress** at initial observation; do not infer its final outcome.
- **Acceptance status remains UNVERIFIED / NOT RUN.** A repository owner
  must inspect GitHub Actions check annotations and runner availability.
  No C# compiler failure, UI readiness or passed test is inferred from a
  workflow failing before any visible steps.

### Local GTKWave staging update (2026-11-12)

After explicit approval, Studio copies the selected VCD/FST to a newly created
private temporary working directory, checks the copied bytes against the
approved SHA-256, and passes that copy to GTKWave. This prevents normal FST
unpacking from creating scratch files alongside the original artifact. The
approval and preview retain the original path and digest. The copy is bounded
by the existing 8 GiB input limit and the bridge timeout; adequate temporary
storage is required. Studio removes the known copy after the viewer exits and
attempts to remove the directory only if empty. A crash, unexpected viewer
scratch files, or an abrupt Studio exit may leave temporary data behind.
GTKWave remains a trusted native desktop process, not an OS sandbox; this
staging is not a security boundary against a malicious executable.

On Windows, the real installed GTKWave was exercised with a wrapped FST: the
window opened the staged copy, its SHA-256 matched the selected source, and
the copy disappeared after the viewer closed. Consent refusal, version
mismatch, stale source, changed DLLs and cancellation were also exercised by
`CircuitWeave.Studio.EXT03.GtkWaveRuntime`. This local result does not change
the historical CI observations below or establish RTL verification.

### GTKWave candidate from suite inventory (2026-11-12)

The installation report names Yosys as the suite executable and does not
separately declare GTKWave. The inventory offers an explicit inspection of
`gtkwave.exe` beside the declared suite `yosys.exe` as a naming-convention
candidate; the report itself does not attest its presence or identity. After
inspection, a separate click transfers the observed path and SHA-256 to the
GTKWave panel. Runtime DLL directory, expected version and waveform remain
user-selected, and the existing runtime check and one-use launch approval still
apply. The panel also notes that launching uses temporary disk space for a
waveform copy.

ToolProviders passed 60 assertions against the actual installation, including
candidate path and invalid declaration cases. The real GTKWave harness opened
a matching staged VCD and checked consent, stale waveform, version, runtime
DLL mutations and cancellation. WinUI built with three existing warnings.
The new transfer controls were not interactively checked in this update.

### Preview/runtime invalidation (2026-11-12)

Changing the waveform now clears its preview but retains the selected runtime
snapshot; changing the library path clears the runtime snapshot but retains
the waveform preview; changing the expected version retains both and will be
checked at the next approved launch. Changing viewer, executable or executable
pin still clears both. Any in-flight action is cancelled. The launch bridge
continues to recheck the executable/DLL identity, version and waveform digest,
so retained UI state is not an authorization or freshness guarantee.

WinUI built with three existing warnings. The installed GTKWave harness opened
a real staged FST and passed no-consent, wrong-version, stale waveform, changed
DLL and cancellation checks. The changed UI controls themselves were not
interactively exercised in this update. The requested representative 1 GiB+
viewer comparison and signal/cursor fidelity remain open.

### Cancellation and temporary-copy lifetime (2026-11-12)

Cancellation during the version preflight now propagates as Cancelled instead
of Blocked. On cancellation or failure after process start, Studio deletes its
known staged waveform only after observing process exit. If process termination
exceeds the three-second wait, a background observer attempts cleanup after
exit; if process state cannot be established, files are left in place. This
cannot clean up after an abrupt Studio process termination.

The real GTKWave runtime harness passed a cancelled handoff with no new viewer
process, stale waveform, consent/version refusals, and an approved FST opening
with staged-copy cleanup after normal viewer exit. The rare delayed-process-
termination branch itself was not reproduced. These checks do not qualify FST
signal fidelity.

### Synthetic >1 GiB GTKWave observation (2026-11-12)

`tests/CircuitWeave.Studio.EXT03.LargeWaveform` generates a temporary
1,081,389,071-byte VCD with 525,000 changes to a 2,048-bit vector, alternating
0/1/X/Z, one alias and a 1 ns timescale. This is a synthetic wide-vector stress
case, not a representative producer trace. On the local Windows x64 machine,
the existing bounded VCD index refused it as designed. The pinned installed
GTKWave 4.0.0-prealpha was started through the approved handoff using a staged
copy; in the second local run runtime capture plus preview took 2,326 ms,
handoff took 6,087 ms, and the window title showed the staged file at 15,462 ms.
The GTKWave main process reported peak working set 586,727,424 bytes; this does
not include other processes or system cache. The staged copy was removed after
the viewer closed. Timings depend strongly on caching and machine state.

Reproduce deliberately (requires >2 GiB free temporary space):

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT03.LargeWaveform -- <absolute-external-tools-profile.json>
```

The harness requires the local profile to contain the GTKWave executable and
runtime pins; it does not derive pins from a fresh runtime capture. The title
and resource measurements do **not** establish correct values, timescale,
alias, cursor fidelity or completeness of loading. Surfer and the
other candidate viewers were not installed/compared. The ST-EXT-03 comparison
and representative producer-trace requirements remain open.

### VCD → FST → VCD observation (2026-11-12)

On Windows x64, the installed OSS CAD Suite `vcd2fst.exe` and `fst2vcd.exe`
were invoked explicitly outside Studio on a small synthetic VCD. The fixture
contains a 10 ps timescale, scalar and vector changes including 0/1/X/Z, and
two names sharing one signal code. The bounded Studio VCD index compared the
original and round-trip VCD per exact signal: timescale, duration, widths,
alias code and transition time/value sequences matched for this fixture. The
converter reordered changes of different signals occurring at the same tick;
the check does not assume a cross-signal order. The generated FST also opened
in the real GTKWave handoff harness.

Reproduce the comparison after explicitly producing VCD files with trusted
converters:

```powershell
dotnet run --project tests/CircuitWeave.Studio.VcdIndex.Smoke -- --compare-roundtrip <original.vcd> <converted.vcd>
```

No converter launch was added to Studio. This is not GTKWave cursor/display
fidelity, independent hardware verification, FST/GHW parser qualification or
a wellen comparison. Wellen remains source-only here and its Rust toolchain
was not present on PATH.

### GTKWave GHW handoff (2026-11-12)

The explicitly approved GTKWave handoff now accepts uncompressed GHW with a
bounded 16-byte header sanity check; Surfer GHW remains blocked. The existing
hash, version, staged-copy, consent and process controls remain in force. The
installed GTKWave opened a staged copy of the local ROHD `xz_transitions.ghw`
fixture in the runtime harness; changed input, cancellation, wrong version and
missing consent were refused. A title and matching staged bytes do not prove
signal, timescale or cursor fidelity. The header check does not parse GHW,
and compressed GHW is not supported. This supersedes earlier statements above
that GHW was blocked or not tested.

The same fixture was subsequently checked in the WinUI panel: preview reported
GHW, 793 bytes and a SHA-256; runtime inspection captured 244 direct DLLs.
After the explicit launch action GTKWave displayed the staged `waveform.ghw`
and a `top` hierarchy. Signal values, cursor and timescale fidelity were not
compared. The EXT03 coordinator suite also passed 21 hermetic cases after two
redundant nullable checks in its tests were removed; its runner is fake.
The local ROHD tree also contains a same-named VCD, but its equivalence to the
GHW bytes has not been established; filenames alone are not a fidelity oracle.
Header-only, compressed, bad-signature and invalid-endianness GHW cases are
refused by the adapter smoke test before any viewer launch.

### Preview freshness monitoring (2026-11-12)

The viewer panel now installs the existing selected-file monitor before reading
the candidate waveform. A change, rename, deletion or watcher error clears the
displayed preview and requires a new check; selecting another waveform or
closing the panel stops the monitor. This is best-effort notification, not an
atomic filesystem guarantee. The already approved launch still rechecks the
waveform and runtime bytes, and an already opened viewer uses its staged copy.
A synthetic VCD test observed invalidation without launching or authorizing a
viewer. The new UI behavior has not been interactively checked.

The panel additionally offers an explicit Windows file picker for VCD, FST and
GHW. Choosing a file only fills the path and clears the old preview; the usual
format, local-path and byte checks still run on **Check candidate**, and viewer
launch still requires separate approval. GHW remains GTKWave-only. The picker
control itself has not been interactively tested.

The viewer panel also offers an explicit **Index selected VCD** action after a
candidate preview. The existing bounded VCD reader reports signal and transition
counts, final tick and observed timescale; a subsequent preview checks the
waveform SHA-256 and viewer identity against the selected candidate before the
summary is displayed. File change notifications clear it. VCD >= 1 GiB and
unsupported syntax retain the reader's refusal; FST/GHW remain external viewer
handoffs. The VCD index smoke passed, but the new panel action has not been
interactively tested. Hash checks and notifications are not an atomic filesystem
snapshot, and the summary is not waveform fidelity qualification or RTL proof.
The indexed summary now hashes the selected VCD both before and after indexing;
the VCD smoke covers matching and mismatched digests and cancellation. These
checks are not atomic against a concurrent writer, and do not establish format
fidelity beyond the bounded VCD reader.
The summary service independently refuses noncanonical or network paths and
checks path components for reparse points before hashing and indexing. The
noncanonical-path test passed locally; the symlink test was skipped because
this Windows account could not create a symbolic link. Component checks do not
eliminate races between path validation and file open.
The root ROHD Wave Viewer `xz_transitions.vcd` fixture was also indexed through
the pinned summary: four signals, 50 changes, last tick 190 and 1 ns timescale;
the selected `test.bin_xz` transition list contained X and Z. This checks that
one local fixture can be read, not equivalence with the similarly named GHW or
viewer fidelity. Reproduce with `dotnet run --project
tests/CircuitWeave.Studio.VcdIndex.Smoke -- --rohd-vcd <absolute-vcd-path>`.
The panel additionally supports a bounded exact-signal tick-range query of the
first 100 VCD changes, marking omitted changes. After explicit indexing it reuses
the captured index for subsequent queries, while hashing the file before and
after each query. Changed selection, file-monitor invalidation or a failed
query discards the index. Hashing may still be slow. **Next 100 changes**
advances through bounded pages using a cursor bound to the index, exact signal
and interval. Changing those inputs clears the cursor; each page is rehashed
before and after reading. The panel displays one page at a time. A synthetic
205-change same-tick fixture exercised three pages, mismatched interval and
changed-file refusal. In the Windows Studio window, a temporary fixture with
205 same-tick changes displayed pages of 100, 100 and 5; the next button was
then disabled. Modifying that fixture cleared the result and disabled reads
until candidate recheck. This UI check did not launch GTKWave or test its
waveform fidelity.
A real ROHD VCD query returned X/Z, and an unknown signal was
refused. The UI itself was not interactively tested, and file revalidation is
not an atomic snapshot or signal-fidelity qualification.
The reuse path was checked on the local ROHD fixture and against a synthetic
same-length change with restored modification time; the latter was refused by
the digest check.
After indexing, the panel also lists up to 100 filtered signal names and lets
the user copy an exact name into the range query. The list is cleared with the
candidate on source invalidation. The underlying real-ROHD VCD smoke passed;
the new list and selection controls have not been interactively checked.

The current GTKWave runtime harness was rerun with the GHW fixture from the
root `ExTool/sources/rohd-wave-viewer` installation. It observed the approved
viewer opening a temporary copy whose SHA-256 matched the source, then checked
cleanup on normal close. Missing consent, wrong version, a changed waveform,
cancelled launch and changed/added/removed DLLs were refused. This is a handoff
and byte-identity test, not a check of waveform values, timing or cursor fidelity.

### Current local VCD handoff recheck (2026-11-13)

The GTKWave runtime harness was rerun against the main ExTool installation's
OSS CAD Suite binary and the `rohd-wave-viewer/test/fixtures/xz_transitions.vcd`
fixture from the installed source tree. It inventoried 244 direct DLLs and
observed the viewer open a staged copy whose SHA-256 matched that fixture;
cleanup after closing the viewer passed. Changed input, cancellation, missing
consent, incorrect version, and changed/added/removed DLLs were refused. This
runs the same approved handoff service used by Studio, but is not a new WinUI
interaction or a check of values, timing, cursor fidelity, or RTL provenance.
The panel now explicitly calls its bundled sample a demonstration VCD, not an
RTL simulation result.

The later interactive WinUI check used the main installation report and
inspected GTKWave x64 executable, the suite's 244 direct DLLs, version
4.0.0-prealpha and the ROHD `xz_transitions.vcd` fixture (832 bytes). Following
candidate preview and explicit one-use approval, GTKWave opened the staged
`waveform.vcd`; selecting `clk` displayed a changing signal. This demonstrates
the UI handoff, not independently compared value/timing fidelity or RTL proof.
The bundled demonstration VCD now ships with the application and resolves from
the application directory regardless of the process working directory.
In a separate interactive check the candidate ZIP was extracted to a fresh
temporary directory and launched there. After manually reading the external
installation report and inspecting GTKWave, the demonstration button was
enabled and filled the VCD path inside the extracted app, the suite library
path and the explicit sample/not-RTL label. The report outside the package was
not auto-discovered; the viewer was not relaunched in this second check.

An additional interactive comparison used the same ROHD fixture (SHA-256
`DFD5C7DD628C49D786B1265BE79C0D94E87267829EC59571F87F601290CA75E1`,
timescale 1 ns), opened through Studio with the installed GTKWave version and
runtime pins. GTKWave marker values matched the raw VCD at these positions:

| Marker | bin5_xz (hex) | bin_xz | clk | data8 (hex) |
|---|---|---|---|---|
| 85 ns | 01 | 1 | 1 | 0F |
| 95 ns | zz | z | 1 | zz |
| 115 ns | 01 | x | 1 | xx |
| 145 ns | 01 | 1 | 1 | AA |

The source records were inspected directly, and the temporary waveform was
absent after GTKWave closed. This is a small, manual sample including X/Z, not
a complete fidelity, large-file, producer-origin or RTL verification claim.

The bounded VCD reader now expands shortened vector changes to their declared
width: known values are zero-extended, and leading X/Z is extended with that
state (IEEE 1364-1995 section 15.2.2). Previously `b1` on an eight-bit signal
was displayed as `1`, which could mislead comparison with external viewers.
Expansion occurs on page reads, not while building the index; a page is bounded
to 4 MiB of value characters and continuation retains remaining changes. Smoke
tests cover 0/X/Z extension, same-tick continuation and 65,536-bit values; this
is still a bounded VCD subset and not a general fidelity qualification.
During a filtered range query, expansion now happens only after the signal
filter and page budget checks. A stress fixture with 2,048 unrelated
65,536-bit events checks both selected events and bounds observed allocation;
it passed locally. Allocation measurements are not a universal performance SLA.

The pinned VCD summary and both native-viewer preview paths now reject Windows
alternate data stream paths before opening or asking for approval. Normal VCD
indexing and handoff remain available. Local VCD, viewer and EXT03 fake-runner
checks passed; symlink creation was unavailable. These path checks do not
eliminate concurrent filesystem replacement races.

### Startup-pinned GTKWave runtime (2026-11-13)

The machine-local profile now stores GTKWave's executable path, executable
SHA-256 and expected version alongside a `gtkWaveRuntime` map for the exact
direct DLL names/hashes in the selected `bin` and `lib` directories. The reader
validates the runtime identity digest, the executable pin, file count, allowed
relative key shapes and duplicate/unknown JSON fields. Studio loads the profile
at startup and pre-fills the waveform viewer settings. A fresh runtime check
must match the saved executable, version, library directory, every DLL name and
hash; changing a pin requires explicit profile regeneration. The script
inventoried 244 direct DLLs plus `gtkwave.exe` in the primary installation;
smoke re-read those pins and verified current file bytes without launching the
viewer. The standard fixed argv, environment, timeout and output ceiling remain
code-owned. This does not cover nested plugins, system libraries, publisher
identity, general GTKWave fidelity, or interactive UI behavior in this update.

### Interactive GTKWave handoff from an imported project artifact (2026-11-13)

Built and launched the current WinUI Debug app after the Temp cleanup, which
restored the last validated `hybridcpu-working-scalar-dispatch` project. In the
Studio waveform panel, selected its `windows-candidate-waveform` publication;
the preview showed the pinned 12,940,059-byte VCD with SHA-256
`d9d236513207cd1410a6c24368627ee41f2dfe1634e46c6c374a6af34ab61e1c`. Startup
profile verification matched the GTKWave executable and its 244 direct DLLs
(runtime identity
`1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`). Studio's
bounded VCD index reported five signals, 325,409 transitions, last tick 198,144
and the testbench timescale `1 s`. After the explicit one-use launch action,
GTKWave opened Studio's staged temporary `waveform.vcd`; expanding the source
hierarchy and adding `op1[63:0]`, `op2[63:0]` and `result[63:0]` displayed the
candidate trace. Studio reported `Viewer handoff started` and retained
`hardware verification NOT RUN`.

This publication is the captured partial scalar-dispatch lane, not the pinned
Golden AddWord project: its imported caller-supplied receipt says
`unattested-candidate`, finite candidate cases `198144`, and explicitly limits
scope to a projection of twelve `Compute` branches and seven methods. It does
not cover full `Compute`, a full CPU, formal equivalence, or qualified tools.
The `1 s` VCD timescale comes from the generated testbench and is not hardware
timing. GTKWave runs as a trusted desktop application; its nested plugins and
system libraries are not covered by the direct-DLL identity. The UI left the
viewer open during the check; the staged file is managed by the existing
handoff lifecycle and no project-supplied hooks or commands were run.

#### Follow-up: producer-origin AddWord candidate trace (2026-11-13)

The preceding sentence records the scope at the time of the pinning change.
In a later interactive Studio session, a separately generated candidate trace
was previewed and opened through the explicit GTKWave handoff. The VCD came
from the P00 Golden AddWord C# oracle testbench running against CIRCT-generated
candidate RTL and Icarus/VVP (2,148 vectors); it is not the bundled sample.
GTKWave showed `op1[63:0]`, `op2[63:0]`, and `result[63:0]`. Studio reported
`RTL verification NotRun`, as expected: the sampled comparison does not promote
the candidate to accepted RTL or establish formal equivalence. The trace and
its run logs are in the local ExTool artifact pack
`artifacts/candidate-golden-addword-2026-11-13-p00`.

#### P00 pack checksum inspection (2026-11-13)

Studio now offers an explicit local `SHA256SUMS.txt` selection and bounded
flat-pack verifier. It rejects malformed/unsafe names, traversal, aliases,
ADS, reparse ancestry, missing or unlisted files, changed bytes, and size/count
overruns. When a waveform is selected, its digest must also match a manifest
entry before GTKWave handoff is enabled. The verifier reads bytes only and
never executes pack files. The manifest is unsigned: a match shows byte
consistency with that manifest, not producer identity, trusted provenance,
Golden-to-RTL correctness, or formal proof.

EXT03 hermetic smoke passed 26 cases, including inert hook-file non-execution,
tampering, omissions, extras, traversal, case aliases, and cancellation. The
real local P00 pack verified 11 files; manifest SHA-256 was
`4334DCD006651B27622771FCB155516F418DDDEE0EDC03A79E54340571839B90`. A clean
WinUI Release x64 build passed with 0 errors and 11 warnings, plus static
apphost/Reactor identity checks. **Later interactive update (2026-11-13):**
the picker was committed through its native Open dialog in a fresh published
WinUI build, and Verify selected P00 pack reported the same 11-file match.
The UI also reported that the currently selected project's waveform was not
in that pack; RTL stayed NotRun. This confirms picker and local integrity UI,
not authenticity or hardware proof. No EDA program was launched in this check.

#### Interactive Studio handoff rerun after WSL activation (2026-11-13)

The current Release WinUI build was launched and showed the machine-local
profile at startup: 5 pins and 12 installation declarations, with no launch
permission implied. The waveform panel's GTKWave runtime check matched the
pinned executable and 244 direct DLLs (runtime set digest
`1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`). From
the loaded `hybridcpu-working-scalar-dispatch` publication, the
`windows-candidate-waveform` artifact was explicitly selected and its preview
matched the project manifest digest
`4e50b41d66214c6393c349888b7174e9c4486ae30c48ce4d2888df7b17e5e432` (10,339,898
bytes). Studio's VCD index reported 6 signals, 261,703 transitions, last tick
170,976 and timescale `1 s`. The bounded reader returned one `op1[63:0]`
transition at tick 0 with value zero. The receipt is
`unattested-candidate`; it names a finite 170,976-case partial dispatch
candidate and expressly does not attest producer execution, toolchain, RTL or
equivalence. This is known publication/file provenance, not trusted RTL proof.

After the explicit one-use Studio action, GTKWave opened the staged temporary
`waveform.vcd` under `%LOCALAPPDATA%\\Temp\\cw-gtkwave-home-...`; the window title
identified GTKWave and that staged copy. The top-level
`scalar_immediate_dispatch_golden_tb` hierarchy was expanded, and `op1[63:0]`
and `result[63:0]` were added to the trace pane and zoomed to the full range.
This confirms end-to-end preview, pinned runtime check, staged-file handoff and
interactive rendering. It remains a read-only candidate trace; hardware/RTL
verification stays NotRun. GTKWave's nested plugins and system libraries
remain outside the direct-DLL snapshot.

### Fresh GTKWave runtime and handoff (2026-11-14)

Re-ran `tests/CircuitWeave.Studio.EXT03.GtkWaveRuntime` with the primary OSS CAD Suite installation and the locally captured producer-origin P00 AddWord `trace.vcd`. The runtime snapshot accepted 244 direct DLLs with identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`. The actual preview/handoff controls passed: changed waveform refused after preview, prelaunch cancellation left no new viewer, one-use approved handoff opened a staged copy whose SHA-256 matched the selected VCD, no-consent/wrong-version refused, malformed PE/wrong architecture refused, and changed/added/removed DLL plus cancellation negatives refused. GTKWave was closed by the harness and staged file cleanup completed. This confirms runtime integrity and explicit file handoff for this selected trace; it does not validate VCD semantics, simulation fidelity or RTL. The bundled `scalar_addw.sample.vcd` continues to be labelled demonstration data, not an RTL simulation result.

#### Manifest-bound producer waveform rerun (2026-11-14)

Repeated the current pinned-runtime probe with the `windows-candidate-waveform` artifact from producer publication `dispatch-addiw-publication-v1` (`hybridcpu-working-scalar-dispatch`). The selected `candidate.vcd` is 16,632,544 bytes and its observed SHA-256 (`E3346DBC7E9CA76F12E0FCCF2F597110C55234C48E383036123533AAC14F5427`) matches the producer manifest declaration. GTKWave runtime identity remained `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954` (244 direct DLLs). Preview, stale-byte refusal, cancellation without a leaked process, wrong-version/no-consent refusal, approved staging with matching SHA, malformed/wrong-architecture DLL refusal, and changed/added/removed runtime negatives all passed. The harness closed the viewer and observed staged-file cleanup. This binds the selected bytes to the local producer manifest; the producer manifest itself is not independently authenticated and the result does not qualify the candidate trace.

An end-to-end WinUI click-through was attempted against the running Studio window, but the Windows computer-use input API returned `foreground window did not report a process id` on both input attempts. The window and accessibility tree were observable, but no UI action was taken. Therefore interactive project-selection/consent-to-viewer evidence is still open; the native harness does not substitute for it.

#### Temporary viewer-home cleanup audit (2026-11-14)

Read-only inspection found four older `%TEMP%\cw-gtkwave-home-*` directories (all timestamps 2026-11-13), no live `gtkwave.exe`, and no other waveform-viewer process. Two directories contain a staged `waveform.vcd` (847,213 and 10,339,898 bytes); all four contain GTKWave-created cache databases. These historical directories were not deleted because prefix plus process absence does not prove exact-run ownership. The prior background monitor waited for root-process exit and redirected-stream EOF, not Job Object descendant quiescence. This was an implementation risk, not evidence of an active orphan.

#### Job-bound viewer lifecycle (2026-11-14)

The viewer now starts with `CreateProcessW(CREATE_SUSPENDED)` and an atomic `PROC_THREAD_ATTRIBUTE_JOB_LIST` assignment to a private kill-on-close Job Object before its first instruction. The job caps active processes at 16 and does not permit breakaway. The monitor waits for job active-process count zero before it releases the exact invocation's staged waveform or home. The job remains owned through background GUI handoff; Studio shutdown closes it and terminates remaining job members. Redirected output is bounded and drained separately; if inherited pipes remain open after job quiescence, the read handles are closed on a fixed deadline so they cannot block resource cleanup. If root exit/job quiescence cannot be proven, the invocation home is retained.

Cleanup accepts only the captured invocation home and its exact `waveform.*` staged file; it never scans by prefix. It rejects static reparse points before deleting any contents, preserves a linked external sentinel, allows the staged file up to the existing 8 GiB limit, caps other cache cleanup at 4,096 entries / depth 32 / 64 MiB / 5 seconds, and retries briefly for transient post-quiescence handles. Held-file refusal/retry and over-depth refusal controls pass. Foreign/unmarked sibling temp directories are untouched. The four historical 2026-11-13 homes remain untouched.

The Release runtime harness passed against the pinned primary runtime (244 direct DLLs, identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`) and the producer-origin P00 VCD. It passed version and wrong-version checks, explicit GUI handoff with matching staged SHA, close and staged cleanup, prelaunch cancellation, and runtime stale/PE/DLL negatives. Its synthetic native-job controls passed root-exits-with-child, child-held stdout/file handle, exact-home cleanup with foreign sibling preserved, reparse refusal with external sentinel preserved, cancellation and timeout termination before cleanup, and 16-process active-limit overflow refusal. No source or waveform semantics are inferred from these lifecycle tests. Historical temp homes remain unchanged.

Synthetic output-quota control emitted 8 KiB from a root process while its child held the staged-file handle and inherited stdout; a 256-byte capture ceiling terminated the entire job, waited for zero active processes, then removed the exact staged/cache tree. The external sentinel and foreign sibling remained intact. A fresh rerun against the manifest-bound `dispatch-addiw-publication-v1` `candidate.vcd` passed the runtime and cleanup controls, followed by the Release `win-x64` WinUI build (0 warnings/errors) and ToolProviders smoke (119 assertions).

Residual limit: invocation cleanup is bounded and rejects static reparse points, but its preflight and deletion use path-based walks. It does not claim race resistance against a concurrent writer running as the same Windows user; a handle-relative/no-follow delete protocol would be needed for that stronger claim. This is a same-SID tampering limitation, not a demonstrated escape in the current tests.

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT03.GtkWaveRuntime\CircuitWeave.Studio.EXT03.GtkWaveRuntime.csproj -c Release --no-build --no-restore -- --cw-job-test-runner
dotnet run --project tests\CircuitWeave.Studio.EXT03.GtkWaveRuntime\CircuitWeave.Studio.EXT03.GtkWaveRuntime.csproj -c Release --no-build --no-restore -- <canonical-gtkwave.exe> <canonical-suite-lib> <canonical-P00-trace.vcd>
```

#### Recursive runtime pin and loaded-module observation (2026-11-14)

The approved real GTKWave handoff exposed an actual dependency omitted by the former direct-directory inventory: `lib/gdk-pixbuf-2.0/2.10.0/loaders/libpixbufloader-svg.dll`. Runtime capture now pins direct `bin` DLLs and recursively discovered `lib` DLLs, rejecting reparse points while walking each directory and bounding the DLL count, per-file size and total bytes. Profile keys preserve slash-separated relative paths; Windows availability checks normalize those keys before path validation. The primary startup profile was regenerated from the installed bytes: 329 runtime DLLs and identity `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61` (plus the executable).

The Release harness passed against the pinned `4.0.0-prealpha` executable and producer-origin P00 AddWord trace. While the approved window was open, it observed 41 suite modules whose loaded files matched captured SHA-256 pins and 61 Windows modules under `SystemRoot`; no other loaded module paths appeared in that observation. It also passed the explicit staged-file SHA check, normal close and cleanup, no-consent/wrong-version, stale waveform, cancellation, malformed/wrong-architecture, changed/added/removed runtime, and changed nested-DLL stale checks. The ToolProviders smoke passed 119 assertions; profile and startup validators loaded 12 installation declarations and four downloader records.

This is a point-in-time module observation for this GTKWave launch and trace, not a complete dependency proof: other formats, actions and delayed plugin loads may load different code; the Windows system modules remain OS-provided and are not pinned by this runtime profile. WinUI interactive handoff and clean-image/packaging checks remain open. `scalar_addw.sample.vcd` remains demonstration data, not an RTL simulation result.

#### FST and GHW format handoff probes (2026-11-14)

Repeated the same explicit pinned GTKWave preview/handoff against two data fixtures under the separately packaged WaveCrux source tree: `test/fixtures/fst/scalar_basics.fst` (521 bytes, SHA-256 `9DFEFC392DE8A41E2ADD895194B0E609DD478878D7FF429BDBCDC2013B604A7D`) and `test/fixtures/ghw/vhdl_types.ghw` (2,946 bytes, SHA-256 `76E5212B2BD3B2E3C102E36EC3E2944201E9E458450E03A478401A4D75635DE4`). The latter's adjacent fixture metadata identifies an in-house GHDL 6.0.0-llvm VHDL testbench and CC0-1.0 licensing; this local metadata is not an independently authenticated producer receipt. In both runs, the adapter previewed the selected bytes, the handoff staged the same extension and byte-identical content, the GTKWave window identified the staged file, and normal process close removed the staged file. The loaded-module observation again found 41 suite DLLs matching the runtime snapshot and 61 modules under Windows `SystemRoot`; no additional suite modules appeared compared with the P00 VCD run.

These FST/GHW inputs are third-party project test fixtures, not CircuitWeave-produced traces, not installed tools, and not RTL evidence. The probes show that the pinned GTKWave can accept these format handoffs and that the observed loaded-module set was unchanged for these examples. They do not establish semantic correctness, broad format compatibility, full delayed-plugin closure, or system DLL identity. The recursively pinned GTKWave install remains the primary tool integration; WaveCrux and ROHD remain separate projects and wellen remains a library.

#### Nested reparse regression and fresh VCD rerun (2026-11-14)

The Release snapshot fixture now creates a real nested NTFS junction under its synthetic `lib` tree to an exact owned outside directory containing a DLL. `GtkWaveRuntimeSnapshot.CaptureAsync` rejected it with the reparse-point diagnostic before following the target; after exact junction removal, the original runtime pins revalidated. Changed nested DLL, stale, add/remove, cancellation, malformed/non-PE and architecture cases all passed. A fresh real pinned VCD handoff then passed staging SHA, explicit consent/no-consent, cancellation, window observation, normal close, cleanup, and the lifecycle suite. It again observed 41 suite DLLs matching pins, while the number of loaded Windows `SystemRoot` modules was 58 (prior runs reported 61). Windows module count is therefore a per-run observation, not a stable identity; those modules remain unpinned.

An additional interactive WinUI attempt selected the unique Studio window, but `sky.get_window_state` returned `null` on both the initial state capture and a fresh-window retry. Following the computer-use skill, no click or stale-index action was attempted. Interactive project-to-viewer follow-through remains unverified.

#### WSL portable regression rerun (2026-11-14)

The .NET 11.0.100 Linux run of `tests/CircuitWeave.Studio.EXT03.Viewers`
initially exposed a stale test assertion that treated the typed
`YosysObservationCompletion` result as a string. The assertion now checks
`YosysObservationCompletionKind.Stale`, matching the current API. A second
boundary issue was also caught: `SessionBoundViewerControl.TryCreate` now
rejects a runtime-null timebase before consuming the one-shot handoff receipt;
the regression verifies that the same approved receipt can still create a
control with a valid timebase. The fixed EXT03 viewer smoke passed **25
hermetic cases** on WSL. ToolProviders smoke passed **119 assertions** on the
same source after the change. This is portable policy evidence only; no EDA
program or Windows GUI ran, and the viewer result remains unqualified.

### Open WinUI follow-up

- [ ] **GTKWave handoff UI refresh while the viewer remains open.** In the
  fresh-source interactive run, Studio displayed “Rechecking runtime, version
  and waveform before approved launch…” and left operation controls disabled
  for more than ten minutes after GTKWave opened. After closing GTKWave and
  raising Studio, the status changed to `Viewer handoff started` and controls
  were enabled; staged-file cleanup then completed. This does not establish
  whether the operation was still pending or the hidden window failed to
  render state updates. The native launcher has a 750 ms startup observation
  and returns a started/running receipt without waiting for viewer exit, so
  the long UI state needs a WinUI-side repro. Acceptance: after a successful
  handoff, Studio reports `Viewer handoff started` and re-enables controls
  while GTKWave stays open; the private job and staged waveform remain owned
  until GTKWave exits, then exact-run cleanup completes. Reopen the UI only
  for this targeted follow-up; portable tests cannot resolve it.

Static recheck of the current path (2026-11-14): the panel awaits the approved
handoff on a worker task and clears its busy state in `finally`; the native
bridge returns a `StartedAndRunning` receipt after a bounded 750 ms startup
observation, while a separate cleanup monitor retains the process/job and
staged file until exit. Neither path intentionally waits for GTKWave to close.
This makes the prior >10 minute UI observation inconsistent with the current
handoff contract, but does not identify whether the actual WinUI continuation
or repaint was delayed. **Do not claim fixed:** reproduce with the exact pinned
GTKWave/runtime and trace, record monotonic timestamps at click, handoff receipt,
UI message update, and control re-enable, then verify they occur before viewer
exit; separately verify staged-file retention and cleanup after exit. No source
change was justified by static evidence alone.

### Runtime traversal bounds (2026-11-14)

GTKWave runtime capture now refuses more than 16,384 total directory entries across the top-level `bin` and recursive `lib` walk, including non-DLL files and directories, and refuses `lib` nesting deeper than 32. Previously only the discovered DLL count was capped. The fixture distributes non-DLL entries between both roots and verifies refusal, then removes them and recaptures the original snapshot; a separate over-depth case also restores and recaptures. The primary local suite's `lib` contained 12,400 entries and `bin` 138 at inspection. Release `EXT03.GtkWaveRuntime` passed against the actual 329-DLL runtime after this change, including these negatives, stale DLL, malformed PE, cancellation and nested junction cases. Before the final combined budget adjustment, the same harness also passed its real P00 trace preview and GTKWave handoff, version/consent/stale controls and job lifecycle checks. Entry/depth caps are resource bounds, not an elapsed-time guarantee, a complete dependency closure, publisher authentication, or a same-user race boundary.

Final post-adjustment Release rerun with the primary pinned executable and producer-origin P00 AddWord `trace.vcd` passed the complete three-argument harness: approved staged-byte handoff, 41 pinned suite and 58 Windows modules observed, stale trace, cancellation, incorrect version and consent refusal, job lifecycle/cleanup and traversal-limit controls. This is a viewer handoff observation, not isolation, complete dependency closure, waveform-value fidelity or RTL/formal equivalence evidence. No WinUI interaction was exercised in this rerun.

### Shared host-session route (2026-11-15)

`GtkWaveApprovedHandoff.OpenAsync(ExternalToolHostSession, preview, ...)` now
uses the accepted common registry and bridge for both version and open actions.
The open action is not a general dynamic-argv exception: the registry permits
only a GTKWave `open` action shaped as `--open-token <64 uppercase hex>`. A
bounded, two-minute host-session token resolves once to the immutable selected
preview; arbitrary trace paths and SHA strings are absent from argv. The
executor hashes the actual token-bearing request arguments. The default pinned
router revalidates the full runtime identity before each action and retains the
existing trace staging, Job Object and quiescence cleanup path. Generic panel
execution refuses GTKWave actions.

The Release smoke now exercised this shared overload against the actual primary
runtime and P00 producer-origin VCD: the 329-DLL map, pinned version, approved
staged digest, loaded-module observation, explicit/no-consent and wrong-version
controls, cancellation and normal close/cleanup passed. The legacy overload
without a host session remains for source compatibility and still creates a
per-call session. At the time of this entry, WinUI had not yet switched; that
integration status is superseded by the later note below. This result is not
waveform semantic, source execution or formal evidence.

### VCD catalog encoding (2026-11-15)

The bounded declaration-only `VcdCatalogReader` now decodes UTF-8 strictly.
Malformed byte sequences fail closed instead of being replacement-decoded into
potentially ambiguous signal names; valid UTF-8 identifiers, including a
non-ASCII fixture, remain accepted. The VCD index smoke passed both controls.
This hardens the local catalog preview only; it does not validate waveform
semantics or change GTKWave handoff authority.

### GTKWave authority API follow-up (2026-11-17)

Removed `GtkWaveApprovedHandoff.OpenAsync(runtime, preview, version, ...)`:
that compatibility path converted a freshly observed runtime digest into a
profile pin and constructed its own host session. All GTKWave launches now
require the shared profile-backed host session used by Studio. The >1 GiB
benchmark harness accepts an explicit local profile and builds its preview
from the pinned executable; it no longer accepts an executable path and
runtime directory as authority. The harness project builds, and ToolProviders
smoke passes 251 assertions. The actual large-waveform GTKWave run was not
repeated. The historical 2026-11-15 note above is superseded for current API
status; it records the state at that time.

### Modernized panel profile alignment (2026-11-15)

`WaveformViewerPreviewPanel` now consumes the already supplied profile pin and
runtime declaration as read-only identity; GTKWave no longer exposes editable
executable, SHA, library or version fields. The inventory suggestion can select
the labeled demonstration VCD but cannot replace the profile pin. An explicit
runtime recheck hashes the pinned EXE/runtime map and compares every file and
set identity with the declaration. The explicit open gesture repeats that
check, then uses the accepted shared host; it still runs actual `--version`,
validates the immutable waveform preview and performs one-use tokenized launch.
The VCD/P00 readers and published-project selection are unchanged.

WinUI Release build and UX11 projection self-test pass. The native click-to-
receipt/status timing, viewer-stays-open behavior, close/cleanup timing, and
accessibility remain unverified. This change does not claim to reproduce or fix
the historical long-busy observation; no actual viewer was launched in this
iteration.

### Contextual timeline selection (2026-11-15)

The Waveforms timeline now carries only the unique inspected VCD artifact whose
filename matches the loaded VCD catalog source into `WaveformViewerPreviewPanel`
through `StudioWaveformArtifactSelection`. Missing or duplicate basename
matches open the viewer without selecting a trace. The payload retains project
and artifact identity, resolved path, actual SHA-256 and size; the viewer starts
with a candidate path only. Opening the panel does
not check file bytes, inspect the GTKWave runtime, or launch a process. Existing
current-snapshot checks remain, followed by the separate candidate check,
runtime recheck and explicit one-use approval. Release WinUI build and UX11
self-test pass. Native click-through/accessibility remain NotRun; no GTKWave
process was started.

### WaveCrux Tool Center route (2026-11-15)

The modernized Tool Center now lists WaveCrux and routes its existing workflow
to the Waveform viewer's bounded offline CSV import panel. Studio imports only
an explicitly selected local CSV against the current indexed VCD; it does not
launch WaveCrux or trust source/archive presence as an installed decoder. UX11
projection smoke confirms the route has no host capability or executable
arguments. Native click-through and provenance from a trusted producer receipt
remain open. A successful CSV/VCD alignment is not decoder validation or RTL
evidence.

### Actual pinned GTKWave staged handoff (2026-11-15)

The existing EXT03 runtime harness was run against the managed `final` GTKWave
binary and the manifest-pinned producer publication
`dispatch-addiw-publication-v1`. It captured 329 pinned runtime DLLs, rejected a
changed VCD, and confirmed a cancelled handoff left no new process. The
approved handoff opened a staged copy matching the selected VCD digest; the
live process loaded 41 pinned suite modules and 58 Windows modules. The harness
also passed no-consent/wrong-version gates, normal close and staged-home
cleanup, cleanup/reparse/held-file controls, cancellation and timeout
termination, process/output limits, malformed executable controls, and stale
runtime/DLL controls. Exit code was 0. These observations establish this
viewer handoff's runtime and lifecycle behavior only. The trace is still
truncated and unmapped to RTL or formal evidence; native Studio click-to-receipt
latency and responsiveness remain open. No proof/evidence task ran.

Historical pre-handoff checkpoint (2026-11-15; superseded below): the modern timeline's explicit handoff action was at the top of the page. Native UI inspection loaded the known producer `dispatch-addiw-publication-v1` waveform and confirmed the expected SHA-256 plus `Candidate preview ready · viewer NotRun · RTL verification NotRun`. Inspection found and fixed a first-mount effect that could falsely display “Project snapshot changed” for a current selection. The initial build attempt was blocked by recursively included generated Content; the build-glob follow-up below supersedes that status. At that time no GTKWave runtime recheck or native launch was claimed. This does not alter source-execution Blocked status or establish RTL/formal proof.

Build follow-up (2026-11-15): excluded generated `artifacts/**`, `bin/**`, and `obj/**` from default Content in modernized WinUI3v2 after confirming the SDK had recursively re-included prior build outputs. The evaluated project now retains only its explicit demo VCD Content. Release build to external output succeeded (0 errors, 128 warnings); `--ux11-self-test` passed. The rebuilt UI loaded the producer dispatch bundle and showed the top waveform handoff CTA, but no native click-through, runtime recheck or GTKWave launch was confirmed. See the queue for the exact check and limits.

Historical native retry (2026-11-15; superseded below): the exact known-origin project VCD passed candidate preview and the GTKWave runtime byte check matched the current profile declaration (330 files). The one-use open action remained disabled because the viewer had no shared Tool Center host session for the accepted workspace. No external process/version invocation occurred. Tool Center → viewer session transfer and native approval remained open at that checkpoint. No RTL/formal evidence was produced.

### Modernized Studio explicit GTKWave handoff (2026-11-15)

The modernized WinUI3v2 viewer now offers **Prepare GTKWave handoff session**
when its pinned runtime has not yet been attached to the accepted workspace
session. Session creation is explicit, parent-owned, gated on a current accepted
non-stale workspace, exact `gtkwave` pin and matching `bin/gtkwave.exe` runtime
hash; it starts no process and creates no execution receipt. Runtime bytes are
rechecked separately, and only **Allow once and open GTKWave** enters the
existing version-check and one-use opaque-token bridge.

Native verification against the actual local profile and
`dispatch-addiw-publication-v1` succeeded: session preparation kept the viewer
NotRun, candidate preview matched the manifest-pinned VCD, and current runtime
bytes matched the 330-file declaration. The explicit one-use action then opened
the pinned GTKWave with the staged VCD; Studio remained responsive and the
viewer stayed open. A graceful OS close request returned the viewer process, and
the exact staged home `cw-gtkwave-home-p0tjuraw.j5h` was absent afterward. This
native run confirms the handoff and staged-home cleanup path only. Native close
button responsiveness and precise click-to-receipt/status timestamps remain
unmeasured; waveform content remains truncated/unmapped and no RTL or formal
verification was performed.
Waveform accessibility spot-check — 2026-11-15: modernized Release build and
UX11 self-test passed after UX-253 added descriptive AutomationNames to the
waveform viewer type/artifact selection, candidate checks, runtime recheck, VCD
index/read, cancellation and explicit GTKWave handoff controls. UX14 semantic
self-test passed 40 assertions. This remains a partial code-level accessibility
improvement; UI Automation tree/Narrator and keyboard acceptance were not run.

### Declaration-only VCD fallback validation follow-up (2026-11-15)

`VcdCatalogReader`, used by the workspace's lightweight signal-catalog fallback,
now accepts only exact `$scope`, `$upscope`, `$var`, and `$enddefinitions`
terminators and bounded declarations. It checks packed vector range syntax against
the declared width and rejects trailing tokens, omitted terminators, malformed
ranges, unsupported variable kinds and excessive scope depth instead of
returning a successful partial catalog. This remains a declaration-only reader:
it does not parse value transitions, launch GTKWave or qualify waveform/RTL
semantics. The S11 VCD smoke has a valid UTF-8 positive control and seven
malformed-header negatives. Native viewer acceptance and producer waveform
correctness remain independent.

Multiline-header compatibility is preserved for valid whitespace-separated
`$date`, `$version`, `$comment`, `$timescale`, `$scope`, `$var`, `$upscope`, and
`$enddefinitions` directives; parsing stops at the exact end of definitions.
A UTF-8 multiline positive fixture and the 2 MiB header-cap negative are part
of S11. The Studio cross-platform smoke also passes through workspace and trace
catalog callers. This remains bounded declaration metadata only.

Waveform status accessibility follow-up — 2026-11-16: the dynamic preview /
handoff status and pinned GTKWave runtime status in WinUI3v2 now expose bounded,
path-safe AutomationNames through the shared status projection. UX11 covers the
initial preview, blocked status with a Windows path containing spaces, explicit
handoff cancellation, runtime-check cancellation and name-length bounds. The
WinUI3v2 Release build passed with 0 errors / 165 warnings. This does not prove
live-region updates, UIA tree semantics or Narrator announcements; no viewer
was launched for this check.

### Native no-consent/read-only follow-up (2026-11-16)

On the current relocated Studio Release window, Tool Center showed the local
profile Loaded and `Available: 0`. Opening the GTKWave workflow did not prepare
a host handoff session or launch a process. The workflow described its one-use
open action and left it disabled until the explicit preparation/approval path.
Selecting the bundled `scalar_addw.sample.vcd` produced the visible disclosure
“Demonstration sample VCD selected · not a simulation result”; bounded preview
reported `viewer NotRun · RTL verification NotRun`. The internal VCD index
reported 2 signals, 3 transitions, last tick 5, timescale 1 ns; bounded reading
of `scalar_addw.clk` returned values `0` at tick 0 and `1` at tick 5.

The separate passive pinned-runtime recheck matched all 330 declared files to
set SHA-256
`71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`. The UI
explicitly says publisher and Windows system DLLs are not authenticated. A host
process snapshot after these actions found no GTKWave, Yosys, Slang, Graphviz,
Icarus, vvp, Verilator or CIRCT process. This is current native evidence for
the no-consent internal-read path only; it does not replace approval, cancellation
or stale-runtime launch tests. Source run and viewer launch were not performed
in this pass.

### Native passive-runtime cancellation follow-up (2026-11-16)

On the active relocated WinUI window, the explicitly labeled bundled demo VCD
was selected and checked; its bounded preview remained labeled
`viewer NotRun · RTL verification NotRun`. The internal index showed 2 signals,
3 transitions and last tick 5. While the passive GTKWave runtime recheck was
actively scanning the profile-declared 330-file set, the enabled panel Cancel
action was invoked. The UI reported `Cancelled · GTKWave runtime was not freshly
rechecked; the current waveform preview remains available` and
`Runtime check cancelled · profile runtime bytes were not freshly verified`.
The one-use open action remained disabled. This confirms cancellation and
preview preservation for this passive operation; it does not prove cancellation
during viewer launch, stale-runtime behavior, publisher/system DLL identity or
runtime authentication. No GTKWave process was launched.

### Native changed-waveform invalidation follow-up (2026-11-16)

A temporary copy of the bundled demonstration VCD was selected and passed the
bounded candidate check (`viewer NotRun · RTL verification NotRun`). After the
copy was changed outside Studio, the panel cleared the candidate and reported
`STALE: a selected source or its containing directory changed. Check the
waveform candidate again · NotRun`; the one-use viewer action remained disabled.
This is one native positive observation of the best-effort file-change monitor.
It does not prove detection of every filesystem race, prevent mutation after the
observation, or qualify the waveform. The original project/publication was not
modified and no EDA process was launched.

2026-11-17 native stale-runtime check: a disposable profile changed only the
SHA for `lib/iconv.dll` in the GTKWave runtime map and recomputed its map
identity. The waveform panel's explicit runtime recheck reported
`Blocked · STALE: current GTKWave executable/runtime files differ from the
trusted profile`; the handoff stayed `NOT READY`. No viewer or EDA process
started, and neither the installed files nor the real startup profile changed.
Version inspection, one-use approval and process handoff remain untested here.

2026-11-17 fresh relocated Debug sample-preview check: the Waveforms view
opened the existing published `scalar_addw.sample.vcd` preview with its
source/RTL/witness relation unmapped and `NOT PROOF`. In the GTKWave workflow,
the explicit **Select demonstration sample VCD** action changed the source to
the bundled file and showed `Demonstration sample VCD selected · not a
simulation result`; bounded Check reported `Candidate preview ready · Bundled
demonstration sample · viewer NotRun · RTL verification NotRun`. **Index local
VCD without viewer** then reported 2 signals, 3 transitions, last tick 5,
timescale 1 ns, and the byte digest. A later refresh reported `Shared GTKWave
handoff session ready · no executable or version action has run`; no runtime
recheck, approval or viewer action was performed. A subsequent signal-query
focus action had an unknown UI outcome, so no signal query is claimed. The
post-pass process snapshot found no GTKWave/Yosys/Slang/Graphviz/Icarus/vvp/
Verilator/firtool/CIRCT process. This verifies sample disclosure and bounded
indexing on this build only; it does not verify waveform fidelity, CLI version
or handoff.

2026-11-17 fresh native bounded signal query on the published workspace VCD:
after explicit candidate check, **Index selected VCD** returned 2 signals, 3
transitions, last tick 5 and timescale 1 ns. Setting exact signal
`scalar_addw.clk` and range 0–5 produced page 1 values `0: 0` and `5: 1`.
Changing the exact name to `scalar_addw.missing` returned
`Blocked · Unknown exact hierarchical VCD signal ID` and cleared the page;
Next remained disabled. The source disclosure remained `Published workspace
artifact`; viewer and RTL verification remained `NotRun`. No runtime recheck,
approval, version command or GTKWave launch occurred. A post-check process query
found no GTKWave, Yosys, Slang, Graphviz, Icarus, vvp, Verilator, firtool or
CIRCT process. This confirms one positive and one unknown-name native query on
this build; it does not establish waveform fidelity, all keyboard/accessibility
paths, or complete filesystem race protection.

2026-11-17 relocated native GTKWave handoff check: Tool Center showed GTKWave
`Available: 0`, passive inspection `NOT RUN`, and no receipts. The explicit
Existing workflow opened the GTKWave handoff view without launching a tool.
After preparing the handoff, the view reported it bound to the current accepted
workspace revision. Selecting the bundled demonstration VCD disclosed that it
was not a simulation result and did not configure or authorize GTKWave. Bounded
Check produced a 310-byte candidate preview with SHA-256
`62123CE77E50264BDC8566787E643C2272463367CE2AFB3846B6097C740C1386`;
viewer and RTL verification both remained `NotRun`.

The explicit pinned-runtime byte recheck reported a match to the profile
(GTKWave runtime, 330 files; set SHA-256
`71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`). The UI
disclosed that this is local byte identity only: publisher and Windows system
DLLs are not authenticated. The check completed before cancellation could be
used. The subsequent “Allow once and open” action became enabled but was not
selected; no executable/version action or external tool launch occurred. The
Studio window was closed and the subsequent process snapshot found no matching
EDA process. This verifies the handoff preparation, sample labeling, bounded
candidate preview and local pinned-byte recheck on this build only; it does not
verify CLI compatibility, provenance, waveform fidelity, publisher trust,
launch behavior, or native accessibility acceptance.

2026-11-17 native GTKWave preview/runtime refresh: in the relocated Release UI, the explicit pinned-runtime recheck matched all 330 profile-declared files to set SHA-256 `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`. This is local byte identity only; publisher and Windows system DLLs remain unauthenticated. The bundled demonstration VCD was selected with its non-simulation disclosure, bounded preview completed, and the internal VCD reader indexed 2 signals / 3 transitions / last tick 5 / 1 ns. Reading exact signal `scalar_addw.clk` over ticks 0–5 returned `0: 0` and `5: 1`. Selecting the new sample invalidated the prior runtime observation; the status returned to `not rechecked` and the viewer action remained disabled. Viewer and RTL verification remain `NotRun`. No EDA executable or proof tool was launched. This confirms one current native passive scan and bounded sample read on this build; it does not prove waveform fidelity, publisher identity, launch behavior or accessibility acceptance.

Fresh native session check (2026-11-17): reopening the relocated Release app restored the selected demonstration VCD, its bounded 2-signal index and exact `scalar_addw.clk` query (`0: 0`, `5: 1`), but the GTKWave handoff session was `NOT READY` and the runtime status said it had not been rechecked in this panel. The one-use open action was disabled. This confirms that the previous runtime observation/session did not carry into this panel instance; no launch or approval was attempted. The current panel’s handoff-preparation control was not activated in this pass, so workspace-bound session recreation remains NotRun here. No EDA process was launched by this interaction.

Native GTKWave session recreation follow-up (2026-11-17): in the same relocated Release window and accepted workspace revision 2, the explicit **Prepare GTKWave handoff session** action changed the panel to `Shared handoff session is bound to the current accepted workspace revision`; status confirmed that no executable or version action had run. A subsequent passive **Recheck pinned GTKWave runtime** matched all 330 profile-declared files to set SHA-256 `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`, with the UI caveat that publisher and Windows system DLL identity are not authenticated. The one-use `Allow once and open` action became enabled and was deliberately not activated. The candidate remains the 310-byte bundled demonstration VCD (not a simulation result); viewer and RTL verification remain `NotRun`. No EDA process was observed after this interaction. This closes one native no-consent session-creation + passive-runtime-recheck path on this build only; it does not qualify approved launch, cancellation, stale runtime, process cleanup, waveform fidelity or accessibility.

Native stale-runtime negative (2026-11-17): copied the current operator profile to `C:\Users\Yuriy\AppData\Local\Temp\cw-gtkwave-stale-9a16c3b18c6545d4b2bc5c96618f8d7b\external-tools.local.json`, changed only the pinned `lib/iconv.dll` digest (actual bytes `9F4100CF0F20030BB5E7B0191A75CD27C5E0F5E8205CC358E6AEE22006D0261C`) to 64 zeroes, and recomputed the runtime-set identity in canonical ordinal order (`63FDFEF11B735307D55E4BABC274813F997419223BF393A5359843C5BA13566E`). Launched the relocated Release app with this explicit profile override, prepared a GTKWave handoff for the accepted workspace revision, then invoked **Recheck pinned GTKWave runtime**. The panel reported `Blocked · STALE: current GTKWave executable/runtime files differ from the trusted profile`; the one-use open action remained disabled. The Studio process command line confirmed the TEMP override; the actual operator profile and installed runtime were not modified. No GTKWave or other EDA/proof process appeared. This confirms one native fail-closed stale-runtime path against the operator-declared local pin; it does not make that pin an independent trust root or qualify wrong-version output, approval, cancellation, race resistance, process isolation or launch behavior.

2026-11-17 approved-handoff cancellation propagation smoke: the UX11 host-wrapper fixture now cancels GTKWave through the caller operation token after the fake runner has received the digest-bound opaque `--open-token` action. It observed `ViewerStatus.Cancelled`, runner cancellation, exactly the fixed version and open calls, and the 64-character token shape. A separate case still proves Tool Center session disposal cancellation. Release build and `--ux11-self-test` passed; no real GTKWave process ran. This proves token propagation through `ToolCenterHostSession.OpenGtkWaveAsync` and the shared bridge against an inert runner; it does not verify the native Cancel button, Narrator/UIA status, process-tree termination or staging cleanup for a real launch.

Native P00-to-waveform binding negative (2026-11-17): in the relocated WinUI Release app, entered the existing 879-byte P00 `SHA256SUMS.txt` (`4334DCD006651B27622771FCB155516F418DDDEE0EDC03A79E54340571839B90`) and explicitly ran **Verify selected P00 pack**. Studio matched the manifest's 11 listed local files, then reported that the selected 310-byte bundled demonstration VCD was not in this pack and kept **Allow once and open** disabled. The UI continued to label the sample as demonstrative rather than a simulation result, and RTL verification remained `NotRun`. No manifest content or project file was changed; no new GTKWave/version/tool action was invoked, and the post-check process snapshot contained no EDA/proof process. This confirms the current UI's local pack byte check and candidate-to-pack mismatch guard only; the unsigned manifest does not authenticate producer identity or establish trace provenance.

Native workspace-switch invalidation (2026-11-17): with the demo candidate, matching P00 checksum observation and runtime observation present for packet-owner partial-grant revision 2, opened the small local `retire-trace-interop\studio.project.json` publication (4 artifacts / 2,974 declared bytes; all files existed). Studio accepted it as `P13 Synthetic` revision 3. Tool Center still showed `Available: 0`, passive inspection `NOT RUN` and `NO RECEIPTS`. Opening GTKWave Existing workflow showed **Handoff session NOT READY**, no selected waveform, runtime `not rechecked`, and **Allow once and open** disabled; the prior demo/P00/runtime observations were not carried across workspaces. The original `packet-owner-partial-grant-studio-v4\studio.project.json` was reopened afterward and accepted as revision 4. No project files were modified and no EDA/proof process was observed. This confirms one workspace-bound session/candidate invalidation and restore path; it does not qualify concurrent workspace races, keyboard/accessibility acceptance or approved launch.

Fresh native demo-preview refresh (2026-11-17): on the relocated Release UI and accepted packet-owner revision 4, selected the explicitly labeled bundled sample (`scalar_addw.sample.vcd`) and ran **Check candidate**. The bounded preview reported VCD, 310 bytes, SHA-256 `62123CE77E50264BDC8566787E643C2272463367CE2AFB3846B6097C740C1386`; the disclosure identifies it as a demonstration sample, not a simulation result, and says it does not configure or authorize GTKWave. Viewer and RTL verification remained `NotRun`; pinned runtime had not been rechecked and **Allow once and open** remained disabled. No EDA/proof process was observed. This confirms sample selection and local bounded preview only, not waveform fidelity, provenance, runtime identity or launch.

Fresh sample-reader state check (2026-11-17): the same relocated Release UI exposed the candidate in its existing local VCD index as 2 signals, 3 transitions, last tick 5, timescale 1 ns, `UNQUALIFIED / NotRun`; exact signal choices were `scalar_addw.clk` and `scalar_addw.result`. The UI still said the pinned GTKWave runtime had not been rechecked and kept one-use open disabled. This is an index-state observation only; no signal query, viewer launch or RTL verification was performed in this check.

Current operator-profile byte validation (2026-11-17): ran the ToolProviders smoke host's read-only `--validate-profile` mode against `%LOCALAPPDATA%\CircuitWeaveStudio\external-tools.local.json`. It passed all ten executable SHA/native-x64 PE pins and the GTKWave executable plus all declared runtime-DLL pins, as well as the other configured runtime maps and startup consistency; exit code 0, with explicit `no executable launched` output. This confirms current local byte consistency for the operator-declared pins only; it is not publisher authentication, CLI version compatibility or launch permission. In the simultaneously open GTKWave panel, runtime still showed “not been rechecked in this panel” and **Allow once and open** remained disabled; native action accessibility/activation remains NotRun.

Native session-preparation refresh and UIA interaction caution (2026-11-17): reacquired the current Studio window and invoked the explicit **Prepare GTKWave handoff session** action. The view reported the session bound to accepted workspace revision 4 and stated that no executable or version action ran; preview/index were preserved and **Allow once and open** stayed disabled. A subsequent AX-index click intended for the passive runtime recheck produced a Windows “choose an app to open `circt-opt`” dialog instead of activating the visible recheck control. Pressed Escape without choosing an app. A post-dialog process snapshot contained no GTKWave, Surfer, Yosys, Slang, Icarus, Verilator or `circt-opt` process. Treat this as a failed/misdirected UI automation attempt, not a runtime check; no application was selected and no tool action was run.

Native keyboard runtime-recheck success (2026-11-17): after reconnecting to the current Studio window, keyboard focus was visibly advanced one control at a time from waveform picker → demo sample → **Check candidate** → **Recheck pinned GTKWave runtime**. Enter on the visibly focused recheck control started the passive operation; while busy, the waveform controls and one-use open were disabled. Completion reported `Current bytes match the profile declaration · 330 files · set SHA-256 71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`, with explicit caveats that publisher and Windows system DLLs are not authenticated. Viewer and RTL verification stayed `NotRun`. **Allow once and open** became enabled but was not activated. No GTKWave executable/version command was launched. This confirms one native keyboard route and positive passive byte check for the operator-declared pin only; it does not establish publisher trust, CLI compatibility, approved-launch behavior, or Narrator/UIA acceptance.

## Hermetic acceptance recheck · 2026-11-23

`dotnet run --project tests/CircuitWeave.Studio.EXT03.Viewers/CircuitWeave.Studio.EXT03.Viewers.csproj --no-restore` passed 26 hermetic cases on Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` with a dirty working tree. Covered gesture/one-use handoff, exact executable and waveform pins, changed trace/executable refusals, cancellation, stale selection, and the permanently blocked unsupported viewer routes. Exit 0. The fixture uses a fake process runner; EDA and Windows GUI were **NotRun**. This does not qualify a real GTKWave open, process-tree termination, staging cleanup after a real process, or Narrator/UIA.

The controlled Windows job lifecycle fixture also passed 7 cases with `dotnet run --project tests/CircuitWeave.Studio.EXT03.GtkWaveRuntime/CircuitWeave.Studio.EXT03.GtkWaveRuntime.csproj -c Release --no-restore -- --cw-job-test-runner`: process-tree cancellation and timeout, child-held handles, exact staging-home cleanup, refusal to clean reparse substitutions/foreign directories, process/output ceilings and overflow cleanup. This launches only the purpose-built test helper, not installed GTKWave.

## UIv2 Simulation handoff · 2026-11-23

`SimulationWorkspacePage` now offers **Prepare GTKWave preview** and a distinct **Open in GTKWave…** action. Preparation rechecks the pinned executable/runtime and exact admitted VCD digest without launching a process. The UI keeps the preview only while the same accepted session object, revision, artifact ID/SHA and profile/runtime identity remain current; open revalidates the unique association and delegates to the existing one-use host. Open/preview operations cancel on profile/publication changes and page unmount. The embedded viewer remains the default and hardware verification remains `NotRun`.

`dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false` passed 1048 pure contract checks, including current/inspected GTKWave readiness and stale/wrong-pin refusal. `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore` passed 260 fake-runner assertions, including digest-bound prepare without invoking the runner and explicit one-use token launch through the fixture. `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release -p:Platform=x64 -p:BuildProjectReferences=false -p:OutDir=<temp> --no-restore` compiled with 0 errors and 83 existing warnings. The default output build was blocked because an already running UIv2 process held its output assemblies; it was left running. Installed GTKWave, native accessibility/DPI and UI-driven cancellation remain **NotRun**.
