# EXT10 — external tool capability panels

## Current host/action regression recheck · 2026-11-24

On dirty Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12`, ToolProviders smoke passed **307 assertions** (the Icarus symlink-negative fixture was skipped because this host lacks link-creation privilege). EXT10 passed **91 fake-host assertions**, including no implicit invocation, one-use approval/replay refusal, exact captured RTL bytes, cancellation, stale workspace refusal, output bounds and staged-input cleanup. No EDA/compiler/viewer process was launched. `gh` is not installed; the web Actions page returned 404, so CI for this exact SHA is `NotRun`, not a reported failure. These checks do not provide native UI/approved-action execution evidence.

The direct unauthenticated GitHub REST run lookup also returned HTTP 404, and a local repository search found no `.trx`, test-result or build-log artifacts. CI remains unavailable evidence; do not infer a result from the lookup status.

## Native publication-bound RTL action readiness · 2026-11-24

Opened Core `assist-reservation-v1` in current UIv2 from the published manifest SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC`. The RTL inspector displayed `assist-reservation-rtl`, revision 1, 63,811 bytes, SHA-256 `d0320d2f56102dc11b2a1ffd94e0a1c7f9cf85a060c6c9c25a1d5b789ce7b9ec`; Source span and mapping remained `Unmapped`. With the selected local 11-pin profile (SHA-256 `0DE956DD7F9A354066E33B78ACB02FE76EFF2C73780F0B7CBB8B54480104239E`), passive `Inspect SHA` of the exact `verible`, `verible-format`, and `iverilog` pins changed their status to inspected and exposed the existing Verible lint, Verible formatting, and Icarus compile-only actions in RTL UI. This verifies native action readiness against publication bytes and selected pins; no action was activated and no EDA process ran. It does not establish lint/compile output, source lineage, verification, or Physical readiness. UIA/Narrator, High Contrast, DPI, and live cancellation acceptance remain `NotRun`.

## Focused regression pass · 2026-11-24

On dirty Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12`, this iteration reran EXT10 (**91 assertions**), ToolProviders/S17 (**261 assertions**) and UIv2 pure contract smoke (**1,059 checks**); all exited 0. Verible lint and format remain explicit, one-use actions over exact admitted `.sv` bytes. Icarus remains compile-only (`-g2012 -tnull`) and never invokes `vvp`. These are mocked/contract checks; native tool actions and EDA remain `NotRun`. The Icarus host action must still be retried only by explicit user action to capture the now-preserved stdout/stderr for its unresolved prior `-1`.

## Preserve failed-process stdout · 2026-11-24

`ApprovedStudioToolExecutor` previously kept only `stderr` when a pinned process returned a nonzero exit code. That lost diagnostics from tools which report errors on `stdout`, including the stream needed to investigate the unresolved native Icarus `ProcessFailed/-1` result. The executor now includes both already-bounded captured streams in `ToolExecutionReceipt`; Icarus joins them into its bounded diagnostic output. EXT10 uses a fake runner emitting distinct text to both streams and verifies both survive the `ProcessFailed` path. `dotnet run --project tests/CircuitWeave.Studio.EXT10.ToolPanels/CircuitWeave.Studio.EXT10.ToolPanels.csproj --no-restore` passed **91 assertions**. No native EDA tool ran; the prior empty Icarus diagnostic does not prove that the underlying process stdout was empty. A fresh native action is required to obtain it.

## UIv2 Icarus readiness gate correction · 2026-11-24

Native UI observation showed the Icarus compile-only action still disabled after its executable SHA inspection. The cause was a UI policy comparison between two distinct version fields: the Icarus package release (`2026-11-10`) and the runtime's expected CLI banner (`Icarus Verilog version 14.0 …`). The profile reader and shared host model these separately; equating them rejected the current valid local profile. `IverilogActionPolicy` now checks the exact `iverilog.exe` pin against its pinned runtime SHA, the matching `oss-cad-suite` package release, and the suite root, while leaving exact file-tree revalidation to the approved host before invocation. It does not execute or approve a tool.

UIv2 pure contract smoke passed **1,059 checks**, including a positive fixture where package and CLI versions differ and negative cases for package-release mismatch and wrong runtime root. ToolProviders smoke passed **261 assertions**; passive per-user profile validation matched **10 executable pins** and the **43-file Icarus support tree**, with no executable launched. Release x64 UIv2 built to an isolated temporary output directory with **0 errors and 87 warnings**; project references were built with the change. The native app used for the observation predates this fix; rebuild/reopen, inspect current Verible/Icarus pins, and verify explicit one-use actions before claiming native action acceptance. Actual Icarus compilation, UIA/Narrator, keyboard-only operation and cancellation through native UI remain `NotRun`.

## Current scope (2026-11-17)

The active client is `src/CircuitWeave.Studio.WinUI`. Its Tool Center uses a trusted local
profile, a shared registry and approval bridge for fixed capabilities. Project
and download metadata do not supply executables, arguments or permissions.
Inspection is explicit; execution requires a user action, pinned identity,
bounded time and output, and cancellation. Results remain unqualified.
GTKWave uses a separate explicit preview and handoff. Slang and Yosys source
execution remains Blocked pending the separate isolation evidence work.

Approved panel cancellation follow-up (2026-11-17): explicit cancellation now
returns `Cancelled` when the accepted workspace revision is still current,
preserving tool/action identity while suppressing late stdout, stderr and artifact
hashes. Revocation, disposal and workspace changes still return `Blocked` for a
stale result. ToolProviders smoke passed 252 assertions, including the CIRCT
panel cancellation path; EXT10 passed 76 assertions with mocked runners. This
does not qualify any tool or relax the explicit approval boundary.

Graphviz version and candidate rendering are routed through the host when its
executable and runtime are pinned. UX11 exercises the wrapper with a fake runner;
no installed Graphviz render was established. Native interaction, accessibility
and cancellation acceptance remain open. For current scope and pending work see
[adoption roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and
[refactor plan](../roadmap/External_Tools_Refactor_Plan.md). Historical checks
below describe their own dates and do not establish current installation or CI.

Relocation check (2026-11-16): the user moved the unchanged WinUIv2 source tree
to `src/CircuitWeave.Studio.WinUI`; solution, launch scripts and current build
commands now use that path. `dotnet run --project
src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r
win-x64 -- --ux11-self-test` passed, including Tool Center projections and
GTKWave/WaveCrux cancellation smokes. The build emitted existing nullable/XAML
warnings. This headless self-test does not establish native GUI or accessibility
acceptance. The full `eng/build-winui.ps1` PE/package preflight was `NotRun`:
the current PowerShell execution policy refused to load the unsigned
`eng/toolcheck/Assert-StudioSdk.ps1`; no policy bypass was used.

Tool Center advanced details now show the downloader's reported version as
“Download version (metadata only; not installed runtime or executable pin)”.
The projection smoke confirms this field does not promote download-only entries
past `DownloadMetadata`; it is not wired to approval, host inspection or launch.

The Tool Center wrapper now links the GTKWave handoff token to its accepted
session lifetime. UX11 disposes the host while a synthetic GTKWave open request
is pending; the fake process runner observes cancellation and no native process
is started. This covers cancellation propagation to the runner boundary only;
real GTKWave launch, process-tree cleanup and native UI cancellation remain
separate acceptance items.

### Operator-selected profile startup (2026-11-17)

WinUI accepts `--external-tools-profile <absolute-local-path>`, combined with
the existing positional or `--project` manifest form. Startup parsing rejects
duplicate, missing, relative, control-containing, oversized, and noncanonical
profile paths before loading any settings; malformed startup arguments skip the
default profile loader rather than creating a profile as a side effect. The
loader validates the explicit path before filesystem access and creates an empty
profile scaffold only in an existing, link-free parent directory. It does not
grant capability approval. `eng/run-winui.ps1` accepts
`-ExternalToolsProfile`; the CMD launcher accepts the optional second argument.

Studio startup smoke covers parser ordering and rejected inputs; ToolProviders
smoke covers missing-parent, `..` path and directory-as-file refusal, plus the
existing clean scaffold and stale/missing-pin fixtures. The current WinUI was
started with a unique temp profile override; the native first-run dialog showed
that exact profile path, exposed installation inventory separately and stated
that neither reports nor project metadata grant launch permission. The app
process was stopped while the first-run prompt remained open. This did not inspect the inventory panel or
perform ACL/UIA acceptance. The override isolates the external-tools profile
file only; user preferences and AppContainer run recovery still use the current
Windows user state.

UX review caught that invalid startup arguments previously flowed into generic
setup guidance with an empty profile path. `Program.Main` now shows a separate
usage/error dialog and skips settings loading entirely. Native launch with a
relative profile argument displayed the bounded usage text and stated that no
profile was loaded and no tools were inspected or launched. The dialog was
closed by stopping the test process; no default profile was created by this
path. Studio startup smoke covers the documented usage and invalid option/path
cases.

## Trust boundary, threat model, permission lifecycle

| Boundary | Policy |
|---|---|
| Workspace -> Studio | Accepted immutable snapshot can only **restrict** visible capability, artifact role and format; never manufacture approved bindings, consent, argv or path |
| Trusted host -> registry | Host config specifies canonical absolute native path, immutable version pin, full SHA-256, trusted install/working roots, exact argv, permission, duration and output limits. Sole typed argument exception: `gtkwave/open` accepts only `--open-token` plus a 256-bit uppercase-hex one-use token resolved by the host session; the path/hash remain out of argv. |
| UI -> session | Actions keyed by host capability ID + monotonic workspace revision. Stale tab clicks and old project results are denied |
| Session -> approval bridge | Local approval (60s, one use) is consumed *before* awaiting. Existing `ITrustedToolApprovalGate` is invoked only on subsequent Run gesture. Existing executor re-hashes binary before running |
| Filesystem -> process | Native PE/ELF/Mach-O magic, symlink/reparse checks, no interpreted scripts; current executor has known TOCTOU limits under privileged filesystem writers |
| Tool -> read-only display | Execution receipt is diagnostic / `UNQUALIFIED`. Output bytes SHA-256 do not attest semantics, evidence, RTL provenance or proof |
| WebView2 / network | No network endpoint, no downloads, no new bridge, no CSP change. Current `connect-src 'none'` remains authoritative |

Potential attacks checked in scoped tests: stale revision, revoked approval,
replay, binary replacement after inspection, wrong OS, missing capability, format
mismatch, missing executable, cancellation and project switch. Filesystem TOCTOU,
OS process containment and privileged writers remain the existing executor and
host hardening responsibility. `SetDisabled` is process-session state, **not**
a persistent admin policy; host profile persistence is outside scope. The trusted
host must use a single registry instance for its session and bridge.

## Tool / OS and outcome matrix

| Capability / platform | Linux | Windows | Notes |
|---|---|---|---|
| EXT10 selector/session (net11) | CI targeted; result pending | CI targeted; result pending | Only fake native headers + mocked `IToolProcessRunner` |
| Standalone Microsoft.UI.Reactor panel | Not applicable | WinUI x64 **compile-only targeted**, result pending | No interactive mount or navigation test |
| EDA tools (slang, Yosys, SBY/EQY/MCY, Surfer, GTKWave, etc.) | **NOT RUN** | Local profile pins and some binaries exist, but **no EDA invocation in this test scope** | Version/runtime and native acceptance vary by tool; Slang/Yosys source execution remains Blocked |
| External viewer embedding / WebView2 | **NOT RUN** | **NOT RUN** | Not implemented; CSP unchanged |
| ARM64 Windows packaging | Not applicable | **NOT RUN** | Current Studio CI only targets x64 |

No literal vendor binary hash is fabricated. A trusted administrator must supply
the actual version and SHA-256 of each installed vendor tool in `ApprovedToolProvider`
before the `Available` state is reachable. UI displays that full pin and checks
bytes; `ToolVersion` in the host capability declaration must exactly match
`VersionPin`. No `PATH` fallback, workspace shell, remote fetch, `--version`
auto-execution or artifact-driven process launch.

## Verification commands and evidence

Expected CI jobs are isolated under `.github/workflows/ext-st10-panels.yml`:

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT10.ToolPanels/CircuitWeave.Studio.EXT10.ToolPanels.csproj
dotnet build tests/CircuitWeave.Studio.EXT10.ToolPanels/CircuitWeave.Studio.EXT10.ToolPanels.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT10.ToolPanels -c Release --no-build
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release
dotnet restore src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -p:Platform=x64
dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release --no-restore -p:Platform=x64
```

The dedicated test is an executable assertion smoke (the repository's established
style), **not** an xUnit/MSTest project. `dotnet test` alone would not run its
assertions; do not report such an invocation as test PASS. The workflow runs the
above assertions on Ubuntu and Windows and builds WinUI only on Windows. It hashes
the resulting WinExe via `Get-FileHash -Algorithm SHA256` when an artifact exists.
The test fixture uses synthetic PE/ELF headers and a mocked runner. No real EDA
commands or external binary proof are obtained from those tests.

**At authoring time:** this execution environment is Linux x86_64, with no
`dotnet` CLI (shell: `command -v dotnet` exit **1**, `dotnet --info`
exit **127**). `command -v` for `yosys`, `sby`, `eqy`, `mcy`,
`slang`, `slang-server`, `verible-verilog-lint`, `surfer`,
`gtkwave`, `wavecrux` each exited **1**. Accordingly local SDK
build/tests, real EDA invocations and Windows UI acceptance were **NOT RUN at
that authoring checkpoint**; no PASS was claimed there. See dated follow-ups
for later local results; no fresh CI result is inferred here. The original
checkpoint's SDK was `11.0.100-rc.2.26504.105`; current `global.json` pins
`11.0.100` with roll-forward disabled, and WinUI currently pins
`Microsoft.UI.Reactor 0.1.0-preview.17` /
`Microsoft.WindowsAppSDK 2.6.6-experimental`; EXT10 introduces no packages.


### Observed GitHub Actions results after draft PR #53

- [EXT10 CI run 42911344433](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911344433):
  **failure** (three jobs, Linux, Windows, WinUI). The job-steps endpoint returned
  **0 steps**, and job log download returned **404 BlobNotFound**; there is **no
  compiler output, test count, command exit code or executable SHA-256** to quote.
  This is a CI execution/observability blocker, **not** a confirmed C# test failure
  and not a PASS.
- Independent triggered existing workflows also ended **failure**:
  [studio-net11 42911344238](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911344238),
  [workbench 42911344393](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911344393),
  [provider S17 42911344515](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911344515).
  Their sampled jobs likewise reported no steps/logs. Existing
  [main studio-net11 42899049230](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42899049230)
  was already reported failed before this PR; shared CI health cannot be assumed.
- These check conclusions do **not** replace actual `dotnet build`,
  `dotnet run` or manual Windows UI execution. All acceptance outcomes that
  require actual runner steps remain **NOT RUN / unconfirmed**.

## Licensing, NOTICE, SPDX / SBOM

Studio root `LICENSE` is **GPL-3.0**. EXT10 introduces only project source
and test fixtures, no redistributed vendor tools, datasets, scripts or assets.
SPDX working inventory for this delta: `GPL-3.0-only` (Studio code, subject
to existing repository grant; verify whether the upstream copyright holder
uses `GPL-3.0-or-later` before machine-readable redistribution claims);
`NOASSERTION` for any *future* vendor binary until its exact release is
approved. No new external binary belongs in this PR, so there is no
vendor LICENSE/NOTICE copied or vendor SBOM to publish. A complete transitive
NuGet / Windows App SDK SBOM and signed installer are **NOT PRODUCED** here.
Before shipping a selected tool, obtain its pinned release commit/version,
SHA-256, SPDX expression, LICENSE + NOTICE, transitive SBOM and platform/redistribution
review. Never infer license compatibility from a README badge or this document.

Upstream references (candidates, not installed dependencies):
[Microsoft.UI.Reactor](https://github.com/microsoft/microsoft-ui-reactor),
[slang](https://github.com/MikePopoloski/slang),
[Yosys](https://github.com/YosysHQ/yosys),
[ROHD Schematic Viewer](https://github.com/intel/rohd-schematic-viewer),
[WaveCrux](https://github.com/Ferrite-Engineering/wavecrux),
[Surfer](https://surfer-project.org/).

### Current host readiness follow-up (2026-11-15)

`ApprovedCapabilityPanelSession.CreateFromHostSession` binds readiness to both trusted Graphviz and CIRCT runtime profiles. For CIRCT, `InspectAsync` re-captures the executable + direct `bin` DLL map before reporting `Available`; missing or changed maps block. The panel's Run gesture rechecks after its one-shot approval and before dispatch, then routes `circt/version` through `CirctVersionProbe`, which enforces fixed `--version`, exact pinned output and a post-run runtime-map check. The generic raw executor is not used for CIRCT capability output. EXT10 passes 42 assertions for current/missing/stale/stale-after-approval maps, wrong version, in-run runtime mutation, and explicit/no-process controls. Tests use inert fixture binaries and a fake runner; no EDA process ran. This check is not a source execution boundary, complete loader closure, CIRCT compilation or hardware verification.

### CIRCT exact-version capability route (2026-11-15)

The host-session-backed capability panel now requires the trusted `CirctRuntimeProfile` map during inspection, rechecks it after approval, and routes `circt/version` through `CirctVersionProbe` rather than accepting generic raw completion. The probe uses only fixed `--version`, requires the exact `CIRCT <pin>` line, and rechecks EXE/direct DLL identity after a successful process. Cancellation remains a `Cancelled` receipt without a post-run file scan. Malformed direct profile maps fail closed as `Blocked` instead of leaking `FormatException`. EXT10 passed 44 assertions with an inert apphost and mocked runner; ToolProviders smoke passed 154 assertions, including cancellation; full Release solution build passed 0 warnings/errors. A reviewer found no direct gate bypass; path-based TOCTOU and incomplete loader closure remain outside what these checks establish.

### Pinned CIRCT host probe (2026-11-15)

The current per-user profile was revalidated against its live CIRCT executable and
direct-DLL map, then the standalone ToolProviders smoke's explicit
`--probe-circt` route launched only the configured binary with fixed `--version`
through `ExternalToolHostSession`/`CirctVersionProbe`. The output contained the
exact pinned line `CIRCT firtool-1.163.0`; the command returned an
`Observed expected CIRCT version` receipt. This is a real pinned binary/version
observation, still **UNQUALIFIED**: no HDL, project inputs, compilation, or
verification was run. The harness sets its one-shot approval explicitly; this
does not verify the missing interactive WinUI consent surface.

### Pinned Yosys version route (2026-11-15)

`ExternalToolHostSession` registers Yosys only when the trusted executable pin,
the fixed nine-file runtime map and `ExpectedVersion` are all present. The only
registered action is fixed `-V` with a 10-second deadline and 16 KiB per-stream
output cap. `YosysVersionProbe` checks the complete EXE + eight DLL map before
and after launch, compares the strict `Yosys <ExpectedVersion>` line, and reports
only `CompletedUnqualified`. The shared panel routes Yosys version through that
probe; a custom Yosys action or a panel without the shared host session is
refused. The default process router uses the existing fixed-action Yosys
AppContainer runner for this action, copying only the pinned nine files to its
private install stage and an empty input stage; the runner itself rejects a
non-empty input manifest or launch environment for `-V`. This specific version action is
not evidence that source execution is isolated; `YosysExecutionPolicy` keeps
source execution **Blocked** pending the independent evidence plan.

ToolProviders smoke passed 183 assertions, including Yosys explicit-consent,
exact-argv/bounds, wrong runtime identity, wrong version output and incomplete
runtime map controls. The actual per-user pinned binary was then invoked through
`--probe-yosys` with only `-V` and returned
`Yosys 0.70+368 (git sha1 7cf88aca6, Release, GNU /usr/bin/x86_64-w64-mingw32-g++ 15.2.1)`;
it matches the trusted `ExpectedVersion` and remains **UNQUALIFIED**. This is
not a compiler, RTL, formal, loader-closure or source-isolation result, and does
not prove the interactive WinUI consent surface.

### GTKWave shared host bridge (2026-11-15)

The trusted host session now registers GTKWave only when the executable and
typed runtime map are both present. It exposes fixed `--version` and a closed
GTKWave-only `--open-token <64 uppercase hex>` action. The token is random,
one-use, expires after two minutes, is capped at 32 live entries under a
serialized capacity check, and maps inside the host session to the selected
digest-bound preview. Project paths and waveform hashes never appear in argv.
The approved executor now sends and hashes the actual approved arguments for
this one narrowly typed action policy; all existing exact-argv actions retain
exact matching. The production router resolves the token, checks the pinned
runtime, stages and re-hashes the waveform, then preserves the existing Job
Object lifetime and cleanup. The generic capability panel refuses GTKWave so
the viewer can only run through `GtkWaveApprovedHandoff`.

ToolProviders smoke passed 184 assertions, including disallowed token shapes,
wrong-provider assignment, token replay/expiry/concurrent-cap, no-consent,
missing/stale runtime, version mismatch and shared-bridge token handoff. The
actual EXT03 harness was rerun against the pinned 4.0.0-prealpha package and
producer-origin P00 AddWord trace: 329 runtime DLLs, expected version, staged
digest match, 41 pinned suite modules plus 58 Windows modules observed, viewer
close/cleanup, cancellation and job lifecycle controls passed. This is a
point-in-time viewer handoff observation; it does not qualify trace semantics,
source execution, full loader closure or an interactive WinUI consent UI.

Historical note (superseded 2026-11-17): the compatibility overload
`OpenAsync(runtime, preview, version, ...)` was removed because it synthesized
an executable pin from a newly observed runtime snapshot. All handoffs now
require the accepted profile-backed `ExternalToolHostSession`. The large-VCD
benchmark harness also loads an operator-pinned profile and creates that shared
session; it no longer accepts raw executable/runtime paths as authority.
Native open/close timing and cleanup remain separate QA items.

### Verible shared-host integration (2026-11-15)

`ExternalToolHostSession` now registers profile-pinned `verible` and
`verible-format` providers with their existing exact version/lint/preview
actions. The production default runner dispatches only the exact profile-pinned
Verible executable paths to their dedicated Windows x64 AppContainer runners;
Graphviz/CIRCT and other registered host paths keep the bounded runner. A
Verible-looking executable name without its exact host pin fails closed. The
capability adapters can be created for the trusted host session and then reuse its
registry, bridge, one-use approval gate and profile execution limits; the
standalone constructors remain available for legacy call sites, and factory
methods preserve those existing constructor signatures.

The shared `VeribleVersionProbe` uses a fresh bounded temp stage, exact
`--version`, explicit approval and exact `Version<TAB><pin>` output matching.
The AppContainer runner independently enforces its own fixed actions, copies
the executable and immutable input tree into its journal-owned private stage,
and retains cancellation/cleanup behavior. EXT10 passes 53 assertions with
fake binaries/runners, including no-consent, exact and wrong-version output,
cancellation/stage cleanup, shared lint/formatter actions, source preservation,
orphan formatter and mismatched sibling-version refusal.

On the actual pinned Windows installation, both lint and formatter returned
`Version v0.0-4298-g085eef05` through the shared bridge. The actual pinned lint
then completed against a generated one-file SystemVerilog smoke input using
its immutable AppContainer stage. The formatter returned a candidate preview
and left the original source bytes unchanged. Both actions required explicit
approval in the smoke harness and remain **UNQUALIFIED**; they do not establish
source isolation beyond the existing AppContainer contract or formal/RTL
correctness. Current profile validation also matched both native x64 PE hashes,
the sibling directory and shared version pin. The interactive WinUI panel and
user consent wiring are still open.

### Slang version-only host route (2026-11-15)

The trusted host session now registers `slang-server` only for fixed `--version`
inspection. It reuses the one-use approval bridge and copied-image Windows x64
AppContainer runner with an empty stage; no LSP/source session is exposed
through this capability. The package pin `v0.3.1` is matched against the exact
release core while validated SemVer build metadata remains visible as the actual
observation (`0.3.1+2ad996f` on the current pinned executable). ToolProviders
ToolProviders smoke passes 191 assertions overall and covers explicit consent,
exact action surface, wrong release core, bounded timeout, cancellation, missing
pin and catalog routing. The actual pinned version probe completed through the
AppContainer runner and returned `0.3.1+2ad996f`. This remains UNQUALIFIED
version metadata, not source or isolation evidence; source execution stays
Blocked.

### Separate CIRCT firtool identity and version-only route (2026-11-15)

The setup report now records a `circt-firtool` sibling observation only when the
CIRCT archive identity matches the Windows lock. Its archive SHA remains package
metadata; `executableSha256` is an independent observed hash. The generated
operator profile then rehashes `firtool.exe` and direct bin DLLs into a separate
`circtFirtoolRuntime` identity. `circt-opt.exe` and `firtool.exe` are never aliases
in the host registry. The report/inventory alone does not authorize execution.

The host profile parser, startup readiness, shared capability panel and
`CirctFirtoolVersionProbe` accept only the separate `circt-firtool` pin with the
locked release `firtool-1.163.0`, fixed `--version`, explicit one-use approval
and bounded output/time. Runtime bytes are checked before and after the probe;
the strongest result is `CompletedUnqualified`. No source, HDL, build or formal
action is exposed. EXT10 fake-runner tests pass absent runtime, malformed pin map,
stale before/after execution, wrong version, missing consent, timeout,
cancellation, and both wrong executable aliases without launching EDA tools.
ToolProviders smoke additionally verifies strict JSON profile loading and rejects
the `circt-opt.exe` alias and a stale aggregate runtime identity (194 assertions
in the complete suite).

Profile generation from the local primary installation completed into a temporary
file and observed the expected executable hash plus 11 direct-bin files; the
temporary profile was removed. No `firtool.exe` invocation was made. Installer
fixture tests and PowerShell generation fixtures passed. The installer suite's
local catalog checks now run independently of the sibling downloader checkout;
the cross-repository equality case is skipped when that checkout is absent (17
tests, 1 skip). This snapshot is deliberately only the executable and direct DLLs; it
does not prove config/index/hooks or loader closure safe and is not a source
execution boundary. The modernized WinUI catalog and its explicit
consent/accessibility surface remain open per the refactor TODO.

### Local inventory/profile activation (2026-11-15)

Added `install.py --refresh-inventory`, a Windows-only, no-launch command that
updates only the derived `circt-firtool` declaration in an existing report after
rechecking the locked CIRCT package and sibling path. Its fixture confirms other
report entries and tool bytes remain unchanged. The command refreshed both the
primary and `final` local installation reports; installer `--verify` and
installation-report validators recognized the separate entry in both.
The active AppData profile was regenerated after comparing all previous pins,
runtime identities and limits against the candidate; none changed. The local
profile validator rechecked the firtool runtime and confirmed the host registry
exposes only fixed `--version`. No external executable was launched. Current
startup loads 14 declarations and 64 downloader metadata rows.
Independent review of the refresh path found no launch/permission bypass. Exact
Windows x64 and report-schema checks now reject unsupported architectures and
malformed reports before writing; targeted byte-preservation controls pass. The
path/hash observation is still point-in-time inventory, not race-proof isolation.

An explicit local version observation, when requested by the operator, can use
the smoke host route:

```powershell
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -c Release -- --probe-circt-firtool "$env:LOCALAPPDATA\CircuitWeaveStudio\external-tools.local.json"
```

That command is an explicit user action and invokes only the pinned, bounded
`firtool.exe --version` bridge route. It prints an UNQUALIFIED version
observation; it has not been run as part of this integration turn.

### Icarus inventory and vvp version discovery (2026-11-15)

The refreshed installation reports now include a separate `iverilog` executable
observation for the exact locked OSS CAD Suite package. Profile generation
requires that declaration and emits `iverilog` as inventory-only; Studio has no
provider or launch route for the compiler. A separate `vvp` profile pin and a
seven-file runtime identity are derived from the same package, with bounded
fixed `-V` discovery routed through the shared approval bridge and the existing
Windows AppContainer one-shot runner. The profile generator's fixtures cover
missing/stale/hash-mismatched entries, linked or out-of-package paths, and bad
runtime files. Candidate version text comes from inert executable bytes and is
not observed CLI output. No Icarus executable was launched, and simulation,
source compilation, and RTL correctness remain unverified.

Verification: installer tests passed (18, one downloader-checkout skip), profile
generator fixture passed, local profile candidate validation passed, full Release
solution build passed with zero warnings/errors, and ToolProviders smoke passed
211 assertions. Inventory refresh and `--verify` succeeded for both the primary
installation and `final`. The real version probe and modernized WinUI handoff
were still open at that checkpoint; source execution remains Blocked pending
separate isolation proof.

### Icarus passive executable inspection (2026-11-15)

The modernized Tool Center smoke verifies that an exact report-declared
`iverilog.exe` with native x64 PE bytes reaches only `ObservedUnpinned`. An
unrelated path, non-PE bytes, or missing declaration cannot be promoted, and
`iverilog` remains absent from the host capability map with no executable
action. The actual primary and separate `final` installation reports each
passed the 223-assertion ToolProviders report smoke; both selected executable
SHA values match `D6FCB17A2FD25B045FF2F65437C162F57A7BF675C51E9A859C28BAA4338B3F87`.
Only file bytes were inspected. No Icarus command was run. This does not
establish the `-V` dependency/child-process closure: the suite contains
`ivl.exe`, `ivlpp.exe`, target and configuration files. Keep compiler and
simulation actions unavailable until a dedicated version-only runtime contract
is reviewed and explicitly pinned; source execution remains Blocked.

### Modernized Tool Center host routes (2026-11-15)

The active Tool Center now uses one `ToolCenterHostSession` and the
shared `ApprovedCapabilityPanelSession` for fixed version actions of Graphviz,
CIRCT, firtool, Yosys, Slang, Verible lint/formatter, and vvp. Each passive host
inspection is scoped to the selected capability. Approve, Run, and Revoke carry
that exact capability ID and the accepted workspace revision; selecting another
tool revokes pending one-use consent. Captured output is bounded and sanitized
for display as unqualified text. GTKWave continues through its dedicated
host-session preview-token handoff. Icarus `iverilog` has only an inventory row;
Python metadata remains read-only. No project file, download row, compiler,
simulation, or source action can register itself in the bridge.

The local operator profile was atomically refreshed after verifying all seven
previous executable pins, four runtime identities, and existing limits were
preserved exactly; only Icarus inventory, vvp pin/runtime, and the vvp
execution limit were added. A timestamped backup was kept beside the user-local
profile. Startup validation loads 15 installation declarations and 64 download
metadata rows without launching tools. UX11 projection smoke passed; ToolProviders
smoke passed 212 assertions; the Release solution build passed with 0 warnings
or errors. The modernized WinUI Release command path also built and its
`--ux11-self-test` passed; existing nullable/WinRT analyzer warnings remain in
that broader project. No real EDA executable or GUI consent action was run.
Interactive keyboard/accessibility and native consent click-through remain open.

### Graphviz candidate handoff (2026-11-15)

The Tool Center now has a separate Graphviz card action bound to the accepted
`StudioGraphSnapshot`. A single explicit render gesture authorizes only the
fixed Graphviz `-V` and `-Tsvg` operations through `GraphvizApprovedHost`; it
does not route render through generic completion. The backend continues to
recheck executable/runtime identity, bound the run and require static SVG
sanitization. Candidate results remain UNQUALIFIED and the UI surfaces DOT/SVG
digests. The operator may save the sanitized markup to a new `.svg` outside the
published project directory; the save picker is explicit and uses `CreateNew`
to preserve existing files. SVG is not loaded in WebView2 and no inline preview
is implemented. Cancellation and result publication follow the current host
session and accepted workspace identity. Build and UX11 projection self-test
pass. There is no trusted Graphviz profile/runtime in the current installation,
so positive render and native save flows remain unverified; no renderer was
launched for this integration.

UX11 downloader projection regression: case-colliding downloader IDs are
omitted instead of attaching whichever metadata row occurs first. A known row
accepts metadata only with its exact canonical ID spelling. Synthetic GTKWave
and unknown-ID collision controls pass; fixed host routes remain declared by
code, independently of downloader metadata. This protects display provenance,
not renderer execution or loader isolation.

### Pinned fixed-version observation refresh (2026-11-15)

The profile-backed opt-in probes subsequently ran only fixed version actions and
matched the current local identity pins: CIRCT and firtool each reported
`CIRCT firtool-1.163.0`; Yosys reported `0.70+368`; slang-server reported
`0.3.1+2ad996f` against package pin `v0.3.1`; Verible lint and formatter both
reported `v0.0-4298-g085eef05`; vvp reported
`14.0 (devel) (s20260301-948-gbd5af2914-dirty)`. All receipts remain
UNQUALIFIED; no source, project, RTL compile or simulation action was invoked.

The first vvp fixed-version attempt found two runner/journal contract defects:
the vvp runner declared its private tree as journal kind `stage` instead of
`private-stage`, and the journal validator did not allow its exact
`CircuitWeave.Vvp.<run-id>` AppContainer profile name. Both were corrected. The
approved action also permits empty stdout while the probe still demands the
exact version line from bounded stdout/stderr. A subsequent actual vvp `-V`
probe passed through the shared bridge; recovery removed the incomplete prior
journal and the run root had zero retained run directories afterward. The
`--probe-vvp <profile>` opt-in smoke command records this fixed-version-only
check; it cannot compile or simulate a design.

### Native Yosys one-use version route (2026-11-15)

On the running modernized Workbench, the Tool Center loaded the local profile
and current accepted workspace. Passive file inspection matched the pinned
Yosys executable (`D97C400B77E048B1EC4578FAFFED4C6D40C33BEFB2AAE30AD82AF85F635ADF41`);
the separate host inspection matched its declared executable/runtime map and
showed `Available`, with no receipt yet. The operator then explicitly approved
once and ran the fixed version action. The UI captured `Yosys 0.70+368`, exit
code 0, status `CompletedUnqualified`; the approval was consumed and the
availability returned to zero pending re-inspection. Before approval, Run was
disabled and there were no receipts. No source or project input, compilation,
formal run or proof was performed. This confirms only the positive native
Inspect → Approve → Run path; native denial, stale, timeout/cancel,
repeat/revoke, accessibility and project-switch no-launch cases remain open.
The receipt’s elapsed-time field is unavailable in the current
`ToolExecutionReceipt` and was not inferred.

### Producer receipt summary projection (2026-11-15)

The modernized Verification dashboard now includes a data-only expander for
already imported exact-project summaries: immediate dispatch, scheduler
run-evidence, current VectorPod CSR, the separate legacy VectorPod profile, and
SMT rank-tail. It accepts only the captured `StudioWorkspaceSession` DTOs;
opening the expander performs no file access or tool launch. It displays bounded
status/count fields and validated receipt or linked artifact digests, omits
absolute paths, preserves the compile-log/canonical-HWIR digest caveats, and
keeps every producer result `UNQUALIFIED / StructuralOnly / Formal NotRun`.
The UX11 smoke covers each summary family, exact-project routing, stale
suppression, path omission and explicit equivalence limits. Native verification
of actual bundle variants, absent/tampered receipt fallbacks, project-switch
reset and keyboard/accessibility remains open. No proof/evidence or EDA command
was run for this display-only change.

### Formal report root folder handoff (2026-11-15)

`FormalReportPanel` now uses an owner-bound folder picker for its local report
root and keeps the root display read-only with control/format/bidi characters
filtered. Cancelling or a picker/ACL error preserves the prior root and capture;
success clears any prior report snapshot and file selection remains an explicit
separate action (the relative file list resets to reader-specific suggestions).
`NativeFormalFileCapture.ValidateRoot/LoadAsync` still owns
path and byte validation; selecting a folder does not read files or run SBY,
EQY, MCY, or another tool. WinUI Release build passes (113 warnings, 0 errors)
and UX11 self-test passes, including the unsafe path-display control. Native
folder-picker cancel/denial/accessibility remains open; no proof/evidence task
or external tool was run.

The suggested report filenames now follow the selected reader: SBY starts with
`status;logfile.txt`, EQY with its root `PASS` marker, and MCY with the reader's
exact `mcy-status.txt;mcy-list.txt` exports. These remain editable suggestions;
EQY strategy status files and any FAIL marker must be explicitly added/selected
by the user. Changing the reader or root invalidates the old capture, and no
directory scan or proof execution is introduced. The full modernized WinUI
Release build completed (0 errors, 115 warnings) and UX11 projection self-test
passed. Native interaction remains unverified.

### Verible source picker (2026-11-15)

The modernized Verible panel now offers an owner-bound `.sv` file picker while
retaining manual path entry. Cancel preserves the current path and lint/format
observations; a successful selection invalidates both observations and their
monitors. Selection alone performs no file read or process launch. Lint and
format remain separate explicit actions through the existing shared host
session and bounded adapter. Release build and UX11 projection self-test pass;
native picker cancel/ACL/focus/accessibility and an actual pinned UI run remain
open. The 2026-11-15 native UI pass opened the modernized Tool Center/workflow,
confirmed cancel preserved the empty path and NotRun state, and selected the
producer-origin `scalar_addw.sv`, which populated the source path while staying
NotRun. The profile was loaded, but host runtime was not inspected, so lint and
format buttons correctly remained disabled and no tool process started. The
native file dialog displayed “All files” in a folder containing only `.sv`
files; that earlier observation was inconclusive about filtering. The later
mixed-extension check is recorded below. No
proof/evidence or source execution work was done. The latest Release build
completed with 0 errors and 117 warnings; UX11 projection self-test passed.

An independent code review found that the panel Cancel button could signal the
picker operation token while the OS dialog itself remained open. The button is
now disabled for that modal interval; the dialog's own Cancel/close controls
remain available. This avoids a no-op cancellation affordance and does not
change process cancellation for active lint/format operations.

Mixed-extension filter check — 2026-11-15: in the `docs/roadmap` directory,
the `.sv` picker showed its two subdirectories and omitted Markdown files. The
shell type combobox still said “All files”, so the visible contents rather than
that label are the evidence for filtering. Cancelling preserved the selected
`scalar_addw.sv` path and `NotRun` observations; no lint/format action ran. This
closes the mixed-extension filter check only; ACL, focus and accessibility are
still open.
# Tool Center inventory routing update — 2026-11-15

Modernized Tool Center now has explicit rows for Bender and Edalize raw declaration previews, CircuitWeave IP-binding JSON, and the `python-eda` development environment metadata comparison. Each row opens the already existing IP/Bindings workflow or Python metadata workflow. These entries have no `HostCapability` mapping and declare `No executable action`; the Bender/Edalize entries share the general IP/Bindings screen, so the operator navigates to the named bounded preview there. UX11 projection smoke asserts these routes and no-capability state, and models `python-eda` as `ReportedInstallation`, not a pinned executable. No resolver, hook, Python script, or EDA process is invoked by these additions. Native keyboard/focus/accessibility and panel-navigation usability remain unverified.

Repeated native startup check — 2026-11-15: opened Tool Center from an
accepted producer workspace. The current operator profile loaded; the UI showed
“pins not runtime proof”, `Available: 0` and `Host runtime NOT INSPECTED`. No
inspection, approval or Run gesture was made. A read-only process snapshot
contained no matching EDA executable processes (Slang, Yosys, CIRCT/firtool,
Verible, Icarus/vvp, GTKWave or Graphviz). This confirms only no auto-start on
this loaded-profile navigation path; first-run/missing/stale profile and
workspace-switch cases remain open.

### Formal report picker cancellation affordance (2026-11-15)

`FormalReportPanel` now disables its background-operation `Cancel` button while
the native root-folder or report-file picker is open. The picker owns its own
Cancel/close interaction; the button becomes available again for bounded report
capture/recheck operations. This corrects the UI affordance only and does not
add a way to interrupt a native picker. Build verification is pending: the
first Release build could not write the active `obj/Release/.../intermediatexaml`
assembly because another process had it open; a retry with a separate
intermediate path failed restore with `NETSDK1005` (missing Windows target in
the generated assets). No formal tool or proof/evidence task ran.

Build verification follow-up (2026-11-15): the modernized WinUI Release build
was rerun with an isolated output directory while preserving the normal
intermediate assets; it completed with 0 errors and 125 warnings. Invoking the
resulting assembly through `dotnet exec ... --ux11-self-test` passed the full
Tool Center projection smoke. This confirms compilation and projection logic,
not native picker behavior. Formal tools and proof/evidence were not run.

### PULP source checkout discovery (2026-11-15)

The Tool Center now gives the installed `pulp-axi` and `pulp-common-cells`
source declarations explicit IP rows that navigate to the existing Bender
bounded reader. The reader still requires explicit file selection and Read;
opening the row does not preselect or scan the reported source root. The rows
remain `SourceCheckout`, have no host capability and advertise no executable
action. Projection smoke covers both source-only declarations and their route.
This closes discovery/navigation only; it does not parse/resolve the PULP IP
cores, execute Bender, approve RTL, or validate source provenance. Native
selection/cancel/ACL/accessibility behavior remains open.

PULP source cards also expose a separate **FuseSoC core** route because these
checkouts contain `axi.core` and `common_cells.core` in addition to Bender
metadata. Both buttons lead to existing bounded readers and require explicit
file selection followed by Read; they do not select report-declared paths or
scan source trees. The Release WinUI3v2 build succeeded with 0 errors (139
warnings), and the fresh binary's `--ux11-self-test` passed both route and
no-capability assertions. UX11 projection smoke verifies both routes remain inert.

Historical Native PULP/Bender checkpoint (superseded by follow-ups below) — 2026-11-15: on the accepted
`hybridcpu-csr-storage-event` workspace, the `pulp-axi` source-only card showed
both Bender and FuseSoC actions. The file picker was navigated to the
installation-report-declared `sources/pulp-axi` checkout and the operator
explicitly selected `Bender.yml`. Read displayed a bounded candidate preview
and SHA-256 `CE56332F48DFB4EC720CBEFBB4DF278F08A295D1DF3A03B4383E7C829669EC78`;
Recheck reported `Captured bytes match · CANDIDATE / UNQUALIFIED`. The panel
states dependency resolution, hooks, downloads and builds are never triggered.
The preceding picker Escape check preserved the empty selection. At that
checkpoint Bender.lock and FuseSoC positive reads remained open. No resolver,
hook, download, build or external process ran. This remains
metadata inspection and does not prove source provenance or execution safety.

Native FuseSoC follow-up — 2026-11-15: from the FuseSoC Tool Center card, the
explicit `Open FuseSoC core` route opened the raw candidate panel. The Windows
picker showed the installed `sources/pulp-axi/axi.core`; after explicit file
selection and Read, the panel showed `CANDIDATE / UNQUALIFIED`, header
`CAPI=2:`, bounded raw preview and SHA-256
`841364DC1669265ACE96A11A925B6F4A8FD5846A2AC32EBCA3888DA53F3C93DE`. Recheck
reported `Captured bytes match · CANDIDATE / UNQUALIFIED`. The visible panel
states that YAML, files, generators, scripts and dependencies are not
evaluated. No FuseSoC process or hook ran. This closes the positive picker/read/
recheck path for one real core only; `common_cells.core`, ACL denial, keyboard,
focus and accessibility remain open.

Native FuseSoC second-core follow-up — 2026-11-15: repeated the picker → Read →
Recheck path on the installation-report-declared
`sources/pulp-common-cells/common_cells.core`. The panel showed `CAPI=2:`,
`pulp-platform.org::common_cells:2.0.0`, SHA-256
`1341FD5568C8AE88BEB85EED065086008D49842166597CA85469B7B957D6CCC8`, and
`Captured bytes match · CANDIDATE / UNQUALIFIED`. Both currently declared PULP
cores now have a native positive bounded-reader observation. This is not YAML
parsing, dependency/generator/hook evaluation, source qualification or proof;
no FuseSoC process ran. ACL denial, keyboard/focus and accessibility remain
open.

Native Bender.lock follow-up — 2026-11-15: entered the actual installed
`sources/pulp-axi/Bender.lock` path in the Bender raw-reader panel and explicitly
used Read then Recheck. Studio displayed a bounded raw preview and SHA-256
`B4BCFFEC84D236B52AEDA0915F81AA833EB3EC7C475B4800378D9EA98F88174C`; Recheck
reported `Captured bytes match · CANDIDATE / UNQUALIFIED`. This closes the
positive native read/recheck path for the real lock file. The lock was not
resolved or otherwise interpreted; no Bender process ran. Native picker
selection specifically for `.lock`, ACL denial, keyboard/focus and
accessibility remain open.

### Tool Center workflow-list identity (2026-11-15)

The additional workflow buttons nested in catalog cards now use the host-owned
workflow ID as their stable Reactor key. This covers the PULP cards that expose
both Bender and FuseSoC actions and preserves element identity as filtered or
paged catalog content changes. The modernized Release build warning count fell
from 141 to 140; `REACTOR_DSL_001` for the unkeyed nested `ForEach` is absent.
The rebuilt binary's full UX11 projection self-test passed. This does not claim
native keyboard/focus acceptance; that remains open.

### Current installation catalog reconciliation (2026-11-15)

The primary `installation-report.json` has 19 keys: 18 tool/source declarations
plus the `downloader-catalog` metadata key. A local comparison against
`ToolCenterProjection.Known` found an explicit catalog row for every one of the
18 tool/source IDs. Dynamic downloaded IDs remain searchable metadata-only
entries; a row does not imply installation, pin, runtime identity or capability.
The BindingExplorer smoke passed (including the Edalize inert raw-reader
positive and stale/size/UTF-8/display/cancel negatives); symlink creation was
unavailable and skipped. WinUI3v2 Release built with 0 errors / 140 warnings,
and the rebuilt binary's full UX11 projection self-test passed. No EDA binary or
provider action ran. Verilator now has a profile-generated distinct executable
pin, direct suite `bin`/`lib` DLL map, fixed `--version` route and dedicated
AppContainer runner. Tool Center requires explicit one-use approval; its UI
projection keeps compile/simulation Blocked. Inert ToolProviders smoke passed
(213 assertions), including no-consent, wrong-version, stale-map, mutation,
cancellation and tightened-timeout controls; the generator fixture, WinUI3v2
Release build and UX11 self-test also passed. After comparing generated and
active settings and verifying that the only delta was Verilator plus its limit,
the per-user profile was regenerated with a verified timestamped backup. The
active profile passed `--validate-profile` and startup validation with 245
current Verilator files; no EDA binary was launched.
The version receipt is
unqualified, and the DLL map is not complete loader closure or source-isolation
evidence; compile and simulation remain Blocked pending the separate
independent evidence plan. Native picker, keyboard, accessibility and remaining
viewer handoff lifecycle acceptance remain open; see the dated
[integration queue](../roadmap/External_Tools_Integration_Queue.md).

Native Verilator passive inspection — 2026-11-15: in the modernized Tool Center,
the current accepted workspace and loaded operator profile were visible. The
explicit `Inspect selected pinned host runtime without running executable`
action changed the Verilator row from configured/uninspected to host-inspected
available and reported that the pinned suite DLL inventory matches. The page
continued to require approval and showed no execution receipt. This was a
passive pinned-file observation; no executable or fixed `--version` action ran.
It does not qualify loader closure, compilation, simulation or isolation.

Formal report panel accessibility — 2026-11-15: the modernized bounded SBY/EQY/
MCY report panel now exposes descriptive UI Automation names for choosing the
report root, selecting files, reading the explicit candidate set, rechecking
captured bytes and cancelling an active read. The WinUI3v2 Release build
succeeded with 0 errors and 140 existing warnings; its rebuilt apphost returned
0 for `--ux11-self-test`. That self-test does not exercise native screen-reader
output. No formal executable, proof run or EDA tool was launched. Picker
cancellation, ACL denial, keyboard focus and accessibility acceptance remain
open.

Local verification refresh, 2026-11-15: the ToolProviders Release smoke harness
now uses its sibling apphost for the concurrent output-before-input child
fixture when available; this avoids treating `dotnet <dll>` as the fixture
executable when the bounded runner clears child environment variables. Both
invocation forms now pass the 213-assertion smoke, including cancellation and
timeout child cleanup. This changes test harness behavior only. The same
refresh verified the primary and `final` install reports, loaded the 10-pin
local profile and its current runtime maps, and observed 19 declarations / 64
download metadata records without launching EDA. The full solution build passed
0/0; WinUI3v2 Release passed with 140 warnings and its UX11 self-test passed.

### Icarus fixed version-only capability (2026-11-15)

`iverilog` now has a profile-backed 43-file package snapshot and one shared
registry/approval-bridge action with exact `-V` arguments. The approved runner
stages and rehashes the pinned package in the shared one-shot AppContainer
path; compile and simulation arguments remain refused. The candidate output
line is checked exactly, and a matching observation remains
`CompletedUnqualified`. Synthetic Release smoke passed 16 assertions across
consent, output, stale/mutation, startup, cancellation and timeout. The
profile-generator fixture and actual generated-profile reader/startup checks
passed without launching Icarus. The host symlink negative was skipped because
symlink creation was unavailable. No native Tool Center launch was performed;
actual `-V` helper/DLL behavior and native approve/cancel UX remain open. Do not
infer source isolation from this route; see the separate proof/evidence task.

Icarus lifecycle regression coverage — 2026-11-15: the shared approval-bridge
fixture now checks one-use replay denial, workspace-switch invalidation before
the runner, fresh Inspect on the new revision, and explicit Revoke. Targeted
Icarus smoke passed 20 assertions with the host symlink test skipped. The fixture
is synthetic and does not establish native WinUI behavior or source isolation.

### Example profile schema sync (2026-11-15)

The committed example profile now reflects the current supported IDs and typed
runtime maps, including CIRCT and Icarus, and carries every compiled execution
limit. ToolProviders smoke validates the example shape against
`ExternalToolExecutionLimitDefaults.Create()` so future routes cannot silently
fall out of setup guidance. Placeholder paths/hashes keep the file a template;
it is not loadable setup or launch approval.

Tool Center exit lifecycle — 2026-11-15: because the parent Workbench retains
`ToolCenterHostSession` while navigating between panels, unmount now calls its
`Cancel()` to clear pending one-use consent and stop an active fixed action.
The session itself stays parent-owned and can be explicitly inspected again.
EXT10 passes a fake-runner approval → cancel/exit → reinspect → denied Run case;
no runner call occurs after exit. WinUI3v2 Release build and UX11 self-test
passed. Native navigation/accessibility remains separate UI acceptance work.

Integration recheck — 2026-11-15: ToolProviders Release smoke passed 238
assertions, EXT10 passed 76 assertions, WinUI3v2 Release build passed with 0
warnings/0 errors in an isolated output directory, and `--ux11-self-test`
passed. The first solution build exposed a stale `CircuitWeave.Studio.WinUI`
project reference after that legacy project was removed from the checkout while
`src/CircuitWeave.Studio.WinUI` is the active app. The solution now references the modernized
project; full `dotnet build CircuitWeave.Studio.slnx -c Release` passed with
140 warnings and 0 errors. No legacy WinUI source was edited. The full solution
build confirms compilation only; native accessibility/navigation QA remains
open and no EDA executable was launched.

Lifecycle security correction — 2026-11-15: independent review found the first
unmount fix still closed over `Props.HostSession`, which could be null when the
one-time effect was created. A late-bound cleanup holder is now updated during
render and immediately when InspectHostAsync creates the parent-owned host
session. UX11 smoke covers the cleanup holder's null → late callback → cancel
sequence; it is a helper-level check, not a native mounted-component test.
EXT10 separately confirms that cancelling the approved
session clears the one-use grant and prevents fake-runner invocation. After this
correction, full solution Release build passed (140 warnings, 0 errors), UX11
self-test passed, and EXT10 passed 76 assertions. No EDA tool was launched.

2026-11-16 status accessibility follow-up: host inspection and passive file
inspection messages now expose bounded, single-line AutomationNames with
Windows/UNC/POSIX absolute-path redaction. Since paths may contain spaces, the
name omits the rest of a diagnostic after an absolute-path marker rather than
guessing where the path ends. Control/bidi-format characters are sanitized.
UX11 verifies initial, completed, blocked and passive inspection states and
their path/length/character bounds, including Windows/POSIX paths with spaces.
Release build passed (165 warnings, 0 errors); native UIA/Narrator live
announcements remain unverified. No workflow or trust decision changed.

Native Tool Center smoke — 2026-11-15: app inspection showed the
capability-first Tools view, loaded local profile explicitly labelled “pins not
runtime proof”, zero Available capabilities before trusted host inspection,
and NOT RUN. Searching `yosys` narrowed the catalog and clearing the query
restored the default list; no inspect, consent, or process action was invoked.
This does not close keyboard/UIA/Narrator, denial/cancel/revoke, DPI or stale
runtime acceptance.

2026-11-16 passive host inspection guidance: Tool Center now explains why the
explicit host-inspect action is disabled: no selected supported capability,
no accepted current workspace, busy operation, or unavailable/problematic local
profile/settings. UX11 covers each reason and an eligible pin. The previous
native observation did not expose the button's enabled state; it only showed
`NOT INSPECTED`, so the historic cause remains unknown. Release solution build
passed (165 existing warnings, 0 errors), and UX11 passed. Native UIA/Narrator
verification remains open; this change does not inspect or launch tools.

2026-11-16 Graphviz Tool Center wrapper smoke: UX11 now exercises the actual
`ToolCenterHostSession.RenderGraphvizCandidateAsync` path using a synthetic
trusted profile whose pinned `dot.exe` bytes are the WinUI test apphost and a
fake process runner. It checks no launch during host construction, direct bridge
refusal without a one-use grant, fixed `-V`/`-Tsvg` arguments, pinned
`GVBINDIR`, bounded DOT input, safe SVG output, unsafe SVG refusal, stale
workspace/runtime refusal, timeout, and cancellation. This is synthetic wrapper
coverage, not an installed Graphviz render. The current installation report has
no Graphviz executable entry, so real render remains NotRun until a local pinned
executable and runtime map are declared. The test-only internal host factory
does not change production `Create()` behavior. WinUI3v2 Release build passed
(177 warnings, 0 errors), UX11 passed, ToolProviders smoke passed (245
assertions), and GraphLayout smoke passed. No external Graphviz binary ran.

## Approval request snapshot (2026-11-16)

Approval, revocation and execution now copy request arguments and stdin before validation or digest calculation, so subsequent caller mutation cannot alter the checked launch. ToolProviders smoke passed 247 main assertions and its fixture suites, including snapshot independence and changed-request refusal; the symlink case was skipped because the host lacks the required privilege. The test does not schedule a concurrent mutation inside preflight. This does not establish isolation of an untrusted process or permit source execution.

## Startup profile refresh (2026-11-16)

The full ToolProviders smoke was rerun from the relocated Studio checkout:
`dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release` passed 247 main assertions plus its fixture suites. Its profile/startup fixtures cover first-run scaffold creation, missing/stale executable and report, runtime-map removal/mutation, no-consent and safe failure guidance. The runner cases are injected fakes; the suite reports that no EDA binary is required. Two symlink negatives were skipped because this host lacks the required privilege.

The targeted `--validate-startup` mode now calls
`ExternalToolStartupSettingsLoader.LoadForInspectionAsync`: it skips both
AppContainer recovery and first-run profile scaffold creation. It first checks
that an absent profile under a nonexistent temporary parent is reported
without creating either, then passed against the actual current user startup
snapshot: 19 installation declarations and 64 optional downloader metadata
records loaded with the configured GTKWave/Yosys/CIRCT/Icarus/vvp/Verilator
pins. It explicitly reports no recovery, profile creation or EDA executable
launch. This is passive current-profile validation, not a CLI-version probe or
permission to launch.

Native clean/missing/stale startup remains `NotRun`. `Program.Main` resolves
the profile under Windows `LocalApplicationData` first and may create an empty
scaffold there through `LoadAsync()`. Normal startup performs stale AppContainer
run recovery in `Program.Main` before loading settings; the loader itself does
not recover runs. `LoadForInspectionAsync` is read-only and does neither
recovery nor scaffold creation. No isolated Windows account or VM is available
in this pass, so native ACL and broader clean-profile acceptance remain open.

2026-11-17 diagnostic side-effect correction: AppContainer recovery was moved
out of the settings loader into the normal `Program.Main` startup path. This
keeps recovery on ordinary valid startup while allowing `--validate-startup`
and loader inspection to run without deleting stale private run trees or
creating profile directories. The absent-profile control and actual LocalAppData
profile check passed; full ToolProviders smoke passed 253 assertions, relocated
WinUI Debug build passed with 179 warnings and 0 errors, and the WinUI
`--ux11-self-test` passed 211 assertions. Native UI/accessibility acceptance
remains `NotRun`; no external EDA executable was launched.

2026-11-17 native inventory follow-up: with an isolated empty operator profile,
Tool Center reported `Available: 0`, `NOT INSPECTED`, and missing Verible
format sibling/version pin plus GTKWave runtime. Inventory copy identifies the
installation report as untrusted declarations; the download report and
oss-cad-suite row are explicitly metadata only and not executable pins. Opening
the view/read controls does not itself launch tools. No pin, inspection,
approval, or launch was performed in this pass. The installation-report read
click had an ambiguous automation result, so completion is unconfirmed. Native
missing/stale pin interaction, ACL denial, keyboard/UIA, DPI, and cancellation
acceptance remain NotRun.

2026-11-17 native stale-pin state: a disposable profile copy supplied a valid
but incorrect GTKWave SHA (also reflected in a recomputed runtime-map digest).
The Tool Center loaded the local profile; its explicit **Inspect file
(passive)** action reported `BLOCKED passive inspection: Executable SHA-256
differs from the local profile pin` and said the previous observation was not
current. No process was launched. This confirms only the stale executable-pin
message and fail-closed passive state; version output and runtime-DLL stale
interactions remain NotRun.

Native wrong declared-version startup check (2026-11-17): a disposable profile
changed the `circt` version string to valid-but-mismatched `firtool-9.999.0`.
Studio showed its setup dialog for incomplete settings and said installation or
download reports do not grant launch permission. The UI automation could not
target the ownerless modal to inspect its inventory detail. No EDA process or
tool was launched; the real profile and installation tree were unchanged.
This is a profile/report mismatch check, not an actual CLI version-output test.

2026-11-17 stale-profile setup guidance: native wrong-version startup now tells
operators that the local profile already contains pins, one or more may be
missing/stale/mismatched, and to review those entries rather than reinstall or
overwrite from report metadata. It reiterates that reports grant no launch
permission. Provider smoke covers this guidance; no tool was launched.

2026-11-17 keyboard-entry improvement: Tool Center requests initial focus on its accessible search field at mount; Release UX11 passed. The subsequent native route check reproduced that focus does not transfer: Explorer retains focus until the search field is clicked. Full traversal and Narrator acceptance remain open.

2026-11-17 asynchronous status announcement: Tool Center host/file inspection and Graphviz result TextBlocks, plus GTKWave preview/handoff and pinned-runtime statuses, now use ReactoR's `LiveRegion(Polite)` modifier while retaining bounded/path-redacted AutomationNames. UX11 verifies the declared polite setting and passes after the integration. Native Narrator announcement timing/content, interruption behavior and duplicate announcements remain `NotRun`; no external process was launched.

2026-11-17 fresh UIA snapshot: while the Waveforms workbench was visible, UIA
reported keyboard focus on `Filter Explorer` (element 109). This is an observed
focus target only; keyboard traversal and Narrator output were not exercised in
this snapshot. It reinforces that native focus placement and accessibility
acceptance remain open despite the Tool Center mount-focus code and UX11 model
smoke.

An immediate CUA `Tab` attempt left the UIA-reported target unchanged. Input
delivery/focus acquisition was not independently established, so this does not
qualify tab order; native keyboard and Narrator acceptance remain `NotRun`.

2026-11-17 command-palette entry: the UX02 palette now offers `Open Tools · Tool
Center · no automatic launch` and dispatches through the same snapshot-revision
guard as the Tools navigation button. UX02 now tests query discovery, one-shot
dispatch and refusal of an unknown command. The first UX02 run exposed stale
smoke expectations (11 views and an unpinned state after pinning) against the
current 13-view model; these expectations were corrected. Release UX02 and UX11
smokes pass. A fresh `bin\\Release` app exposed the palette and Tool Center
command in its native UIA tree. A subsequent native activation opened Tool
Center; search accepted text after a direct click, but initial focus remained on
Explorer. Route dispatch is confirmed, focus transfer fails, and full keyboard
and Narrator acceptance remain open.
The search placeholder and AutomationName mention tools and are localized in
English and Russian. Release UX02 and UX11 passed after this follow-up. No EDA
action was taken.

2026-11-17 native route/focus result: Tools navigation in a fresh Release
process opened Tool Center with a loaded profile and `Available: 0`; no
inspection or launch occurred. Typing immediately after route entry did not
populate search. A coordinate click on the search field followed by typing
populated the query and filtered the catalog. UIA continued to report Explorer
as focused, so automatic focus transfer and UIA focus reporting remain
unresolved. Search works after explicit mouse focus; full keyboard traversal and
Narrator acceptance remain open.

Final relocated-project check (2026-11-17): WinUI Release build succeeded
(179 existing warnings, 0 errors); UX02 and UX11 self-tests passed. Native
initial focus remains as described above; no external tool was launched.

2026-11-17 Tool Center focus correction: the fixed-delay effect was replaced
with a `Loaded`-event focus request on the actual search `TextBox`, subscribed
at mount and removed at unmount. Keyboard or pointer activity in the panel
cancels a still-pending request. A fresh native Release process reported
`TryFocusAsync` success; typing then populated the Tool Center search and
filtered the catalog without clicking the field. UIA's separate focused-element
label still reported Explorer, so UIA focus reporting, full keyboard traversal
and Narrator acceptance remain open. A temporary mount-time diagnostic exposed
that Reactor `OnMount` runs before `XamlRoot` exists; that diagnostic was
removed, and the final code performs WinUI focus only after `Loaded`. UX02 and
UX11 passed; no tool inspection or launch occurred.

2026-11-17 focus race hardening: `OnSearchLoaded` now calls synchronous
`TextBox.Focus(FocusState.Keyboard)` once `Loaded` confirms the control has a
`XamlRoot`; the asynchronous focus request is removed so it cannot complete
after and override new user input. The event handler contains focus exceptions
that can occur during teardown. Relocated Release build completed with 0
warnings and 0 errors; UX02 and UX11 passed, including their GTKWave/WaveCrux
cancellation coverage. Native verification of this synchronous implementation
did not establish focus transfer: UIA continued to identify Explorer and the
search field did not show confirmed keyboard input. Full keyboard/Narrator
acceptance remains `NotRun`.

Native keyboard-entry confirmation (2026-11-17): the relocated Release app now
visibly accepts Tool Center search input immediately after Tools navigation,
without clicking the field (`gtkwave` → one GTKWave match). Tab advanced focus
through Clear, All capability area and HDL. `Available: 0`, `NOT RUN`, and no
receipts remained; no EDA tool ran. UIA's focused-element field continued to
identify Explorer despite the search caret, typed query and visible Tab focus
rings. Full keyboard traversal, UIA/Narrator, DPI, missing/ACL/version/cancel
acceptance remain open.

2026-11-17 native keyboard traversal: continuing from the Tool Center HDL
filter, Tab moved across the capability/trust controls and reached GTKWave's
passive Inspect file, Details and Existing workflow actions. Visible focus
rings confirmed the path; no action was invoked. This covers one filtered card,
not paging or the complete multi-card order. UIA's focused-element report still
says Explorer; Narrator and full accessibility acceptance remain `NotRun`.

Windows UIA harness refresh (2026-11-17): the harness now reads pinned package
versions from project XML nodes and all four UX18 QA scripts pass the
PowerShell 5.1 parse-only check. A no-screenshot run against the current
Release window observed 100% DPI and eight top-level keyboard focus names, but
could not identify the declared `NoProject` status or invoke native view
navigation. These are failed harness observations, not product acceptance.
This does not supersede the separate visible Tool Center Tab traversal above;
structured focus consistency, multi-result traversal, Narrator and full
accessibility acceptance remain open. No capability inspection, approval or
external tool launch occurred.

2026-11-17 UIA correction: the earlier no-project run was misdeclared; the
window contained an already loaded sample workspace. A `Loaded` rerun observed
100% DPI and reached Architecture, Source Map and Verification with native
command-palette UIA, then intermittently failed HWIR Graph lookup. A separate
bounded UIA activation reached HWIR Graph and its active-document status. Focus
sampling covered only eight controls; full route/focus/accessibility acceptance
remains open.

Native Tool Center paging (2026-11-17): in the loaded sample workspace, UIA
cleared the filter and observed `75 matches · page 1 of 7 · 12 cards maximum`.
Invoking Next changed the UI to page 2 of 7; Previous returned to page 1. The
`gtkwave` filter was restored to one GTKWave card. Throughout, the local profile
remained loaded, `Available: 0`, passive inspection `NOT RUN`, and no receipts;
no tool was inspected or launched. This validates native button paging only,
not keyboard traversal across multiple cards or Narrator/accessibility.

UX18 QA hardening (2026-11-17): the Windows harness now verifies the target
image basename, reports caller-selected PID rather than claiming it was
user-started, marks non-NoProject scenario labels as operator-declared, and
bounds/redacts UIA focus names. Screenshot comparison validates report and PNG
sizes before hashing and requires both apphost and managed assembly SHA-256;
the capture matrix caps report count and PNG size. Parser and fixture-contract
checks pass. These are QA harness safeguards, not engineering evidence.

Native Tool Center keyboard sampling (2026-11-17): with the filter cleared on
the 75-result catalog, PowerShell UIA focused the search field and sampled 42
Tab transitions. UIA returned 42 distinct focus names across capability and
trust filters and several card actions, reaching GTKWave's passive Inspect
file action. No action was activated; the sample does not cover all rendered
cards, all pages, or Narrator. The query was restored to `gtkwave`; profile
status remained Available: 0 / NOT RUN with no receipts.

2026-11-17 fresh relocated Debug launch: the rebuilt WinUI app opened the
saved sample workspace and navigated to Tool Center. The native view showed
`Local operator profile: LOADED`, `Available: 0`, and `NOT RUN`; opening the
workspace and catalog produced no inspection receipt or external process.
The native accessibility snapshot exposed the Tool Center and search field,
but continued to report `Filter Explorer` as focused after the pointer was
placed over the Tool Center search. Search focus and entry are therefore not
confirmed in this run; no capability was inspected or approved. Full
keyboard/UIA/Narrator acceptance remains open.

Native Tool Center firtool inspection (2026-11-17): in that same visible
session, keyboard navigation reached the search field and entered
`circt-firtool`; the catalog narrowed to one `CIRCT firtool` card. UIA's
focused-element property still reported `Filter Explorer`, despite the visible
search value and focus ring, so that property remains inconsistent with the
native interaction. The selected card identified the pinned version action,
expected `firtool-1.163.0`, and `CLI output NOT OBSERVED`. The explicit passive
host-runtime inspection then reported `Available: 1` and a match for the pinned
firtool executable and separate runtime map. The details still said approval
required; Approve and Run were not invoked. The view retained `NOT RUN` and no
receipt, and a process snapshot found no GTKWave/Yosys/Slang/Graphviz/Icarus/
vvp/Verilator/firtool/CIRCT process. This is current host byte-identity
inspection only, not publisher, full loader-closure, CLI-version, compiler, or
formal qualification. Native approval/no-consent/revoke/cancel/version-output
acceptance remains open.

Downloader metadata discovery correction (2026-11-17): a fresh temporary
Debug-output launch showed the LocalAppData profile loaded while Tool Center
incorrectly claimed that no optional download report existed. The profile's
installation-report path pointed to the actual ExTool tree, but downloader
discovery was anchored only to the temporary app output. Startup now re-anchors
optional metadata lookup beside the installation report selected by the loaded
profile; first-run discovery still uses the app tree. Regression coverage
confirms metadata can be found from an isolated output directory and that a
truly absent adjacent report remains `NotFound`. ToolProviders smoke passed 256
assertions; `--validate-startup` loaded 19 declarations and 64 download records
without recovery or executable launch; the relocated WinUI Debug build passed
with 0 warnings/errors and UX11 passed. Native Advanced Inventory then showed
the actual profile-selected installation/download report paths and labeled the
OSS CAD Suite row `download metadata only`; it did not treat it as installed or
pinned. No EDA process ran. UIA focus reporting, CLI version and native consent
remain open.

Fresh passive profile and installation-copy audit (2026-11-17): the relocated
WinUI project was not needed for these read-only checks. The current LocalAppData
profile passed
`dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj --no-restore -- --validate-profile <profile>`:
all 10 pinned executable files are current native x64 PE bytes; Verible lint and
format pins are sibling files sharing the profile version; GTKWave (330), Yosys
(9), CIRCT (11), firtool (11), Icarus (43), vvp (7), and Verilator (245)
runtime-map files and aggregate identities match. The startup-validation mode
also passed its absent-profile/no-scaffold control and loaded the current profile,
19 installation declarations and 64 download metadata records without recovery,
profile creation or EDA launch. A direct comparison found all 10 configured
execution-limit entries exactly equal the current code defaults. The two live
installation reports (the ExTool root and its separate `final` copy) each have
11 executable declarations whose files exist and match their declared hashes;
`verified-install/installation-report.json` currently has an empty `entries`
object and is not an installation inventory. These observations establish local
byte consistency only. They do not authenticate publishers, validate every
report version, prove complete loader closure or qualify CLI output/launch.

Fresh relocated Debug native consent precondition check (2026-11-17): Tool
Center search selected the configured `Yosys / OSS CAD Suite` profile pin and
details showed provider `yosys`, fixed action `version`, profile pin
`2026-11-10`, expected CLI version `0.70+368`, and the pinned executable
SHA-256. Host runtime was still `NOT INSPECTED`; **Approve once (no launch)**,
Run, and Revoke were disabled until explicit host inspection. No host inspection
was invoked in that native pass, so native consent issue/revoke remains
`NotRun`; Tool Center reported `NO RECEIPTS`, and Studio was closed with no EDA
process started. A follow-up source audit confirmed that `InspectHostAsync` calls
`InspectCapabilityAsync` whose documented implementation reads pinned native
bytes and runtime maps only; it does not execute `--version` or a tool. That
passive inspection is safe to exercise next, but CLI version and native
consent/cancellation acceptance remain open.

Fresh relocated Debug native passive host inspection (2026-11-17): after
selecting the configured Yosys pin in Tool Center, **Inspect selected host
runtime (passive)** reported `Available: 1` and “Pinned bytes and Yosys runtime
map match; approval still required”. Details continued to show action `version`,
expected version `0.70+368`, and CLI output `NOT OBSERVED`; consent was `None`,
Run was disabled, and Tool Center showed `NO RECEIPTS`. A post-inspection
process snapshot found no Yosys, Slang, GTKWave, Icarus, vvp, Verilator,
firtool, or Graphviz process. This is native pinned-byte/runtime-map validation,
not CLI version or publisher verification. Approval issue/revoke acceptance is
pending separate user authorization; no approval or EDA launch occurred.

Disposable Yosys runtime-map negative (2026-11-17): created a temporary copy
of the operator profile, changed only the declared SHA-256 for
`libgcc_s_seh-1.dll` to a different syntactically valid digest, and recomputed
the map aggregate identity. `--validate-profile` passed the pinned executable
PE/SHA checks and GTKWave runtime checks, then rejected the Yosys fixed DLL
inventory with `configured Yosys EXE and eight fixed dependency pins match
current local files` (exit 1). The real profile and installed runtime were not
modified and no EDA process ran. An initial `dotnet run` attempt did not make
profile provenance clear and is not counted as UI evidence. A subsequent
direct launch of the built Debug EXE with `--external-tools-profile <fixture>`
was confirmed from the process command line. In that native session passive
inspection reported `HOST INSPECTION: Blocked · Yosys runtime identity differs
from trusted host pins`, `Available: 0`, host consent `None`, disabled Approve
and Run, and `NO RECEIPTS`. Revoke remained enabled in that build, but no approval
was pending and it was not activated. This UI finding is superseded by the
correction and native recheck below. No CLI version action or EDA process ran.
This confirms the stale-map fail-closed UI path for this controlled digest
mismatch; it does not qualify a native process boundary or CLI version.

Yosys revoke-state correction (2026-11-17): the stale-runtime native negative
revealed that the detail card advertised an enabled “Revoke pending” action
while consent was `None`. The Tool Center now enables that control only for a
current pending one-use approval, and the revoke operation atomically refuses
missing, expired, stale or already-consumed grants. ToolProviders smoke covers
`None`, a single successful revoke, replay refusal, expiry and the approved
fixed-version route. Full ToolProviders smoke passed 259 assertions; relocated
Debug build passed with 179 nullable/CsWinRT warnings and no errors;
`--ux11-self-test` passed. Native Narrator/accessibility acceptance remains
open.

Yosys missing-runtime startup negative (2026-11-17): a disposable profile copy
pointed `yosysRuntime.libraryDirectory` at a new empty TEMP directory while
preserving the trusted executable pin and fixed dependency map. Direct Debug
EXE launch with the explicit profile override showed the native “missing or
incomplete external-tools settings” dialog, identified the existing pins as
missing/stale/mismatched and stated that no tool was launched. The real
LocalAppData profile, installed package and runtime were untouched; no EDA
process appeared. This verifies setup guidance for absent runtime files, not
the post-launch Tool Center passive-inspection diagnostic or CLI behavior.

Native local setup inventory follow-up (2026-11-17): from the already-running
relocated Release UI, Tool Center opened **Setup / advanced inventory** and
displayed the current profile path, ExTool-root installation report and adjacent
download report. The panel explicitly labels installation declarations
untrusted and download rows metadata-only. It showed stale former-Downloader
paths for the report's downloaded artifacts; this is consistent with the fresh
local audit: ExTool-root report 64 records / 12 `downloaded` payloads, 0/12
payload files present; the separate `downloads` report has 34 records and its
one downloaded payload exists with matching declared size and SHA-256. Current
installation reports were checked separately: the ExTool root has 19
declarations and 11/11 existing executable hashes match; its separate `final`
copy has 18 declarations and 11/11 executable hashes match. Current profile has
10 pins and points at the ExTool-root report. These are byte-presence and
declaration checks, not publisher authentication, runtime closure, CLI version
or launch authorization. Native Tool Center reported `NO RECEIPTS`; a
post-interaction process snapshot found no EDA process. This verifies the
inventory screen and current local metadata state, not the startup-dialog
button handoff, file-picker/access-denial paths or startup profile override
negative in that same window.

Revoke correction native recheck (2026-11-17): on the stale Yosys runtime
fixture after the fix, the detail card reported host inspection Blocked,
`Available: 0`, consent `None`; Approve, Run and Revoke were all disabled and
Tool Center reported `NO RECEIPTS`. No EDA process ran. This supersedes the
earlier observation above that Revoke was enabled in the pre-fix build.

Fresh first-run setup route native check (2026-11-17): after moving the WinUI
project to `src/CircuitWeave.Studio.WinUI`, Debug startup with an isolated empty
profile opened directly on `Tools / inventory`. The guidance text was visible
and wrapped within the panel; UIA exposed it as `External-tool first-run setup
guidance` and exposed `Return from external-tool setup inventory to workspace`.
It named the profile/report paths and explicitly said reports do not grant
launch permission and download/install scripts will not run automatically.
Activating Return restored Architecture workspace; no EDA process or receipt
was created. This verifies the in-app handoff and dismissal, not full keyboard,
Narrator, ACL-denial or file-picker acceptance.
# Verible UIv2 lint path · 2026-11-24

## One-use approval binds input-tree digest · 2026-11-24

`AppContainerInputTreeManifest` computes a deterministic SHA-256 over a version tag, explicit file/directory counts, sorted relative file names and their declared SHA-256 values, plus sorted staged directory names. `StudioToolRequest.InputTreeSha256` carries that identity; `ToolInvocationDigest.ForRequest` binds the approval key and `ForInvocation` records it in the invocation hash. Both regular and duplex input-tree executor paths consume the one-use approval, then refuse if the request digest is missing, malformed or differs from the manifest, before executable preflight or runner entry. `AppContainerInputTreeManifest.Bind(request)` creates the exact approved request used by the fixed host actions.

The EXT10 fake-runner regression changes one file digest after approval, confirms `Blocked` with zero runner calls, then requires a fresh approval for the original exact tree. EXT01 scripted LSP smoke passes all 30 scenarios after source-tree binding migration. This cryptographically binds the manifest description to the grant; the OS broker still owns actual filesystem isolation and must enforce the manifest while staging/launching.

UIv2 exposes `Run pinned Verible lint once` only when the admitted session is current and contains one unique, digest/size-matched SystemVerilog artifact, and Tool Center has inspected one Verible pin. `VeribleActionPolicy` captures the displayed loader-owned bytes and verifies UTF-8 encoding, byte length and SHA against both the document identity and admission inspection. `VeribleLint.RunCapturedAsync` copies and rehashes those bytes before private staging. The explicit click passes through the existing host session, fixed lint argv, executable/version pin checks, cancellation and Windows AppContainer runner. Findings remain unqualified diagnostics; no finding count conveys correctness.

EXT10 regression coverage now includes immutable source copying, expected digest match, changed digest refusal and missing explicit approval. The fake runner does not execute Verible. See [UIv2-TD-06](../technical-debt/TODO.md#uiv2-td-06--verible-lint-action-acceptance) for native acceptance still marked `NotRun`.

### Icarus compile-only action for admitted RTL · 2026-11-24

The RTL workspace now offers a separate explicit `Compile admitted RTL with pinned Icarus (no simulation)` action. Eligibility requires one inspected `iverilog.exe` pin plus its exact package support-tree identity and a unique current `.sv` artifact admitted by `StudioWorkspaceLoader`. The adapter copies the already displayed bytes, verifies their SHA-256 against the publication, stages exactly `input.sv`, and binds that input-tree digest to a one-use approval. The only compile argv is `-g2012 -tnull input.sv`; Icarus runs in the existing Windows x64 AppContainer with a read-only pinned runtime and read-only staged input. No generated VVP output is produced and `vvp` is never invoked. Nonzero exit is a compile diagnostic failure; exit zero is `CompletedUnqualified`, not a simulation receipt, semantic equivalence or proof.

UIv2 smoke covers uninspected/missing runtime pins, wrong artifact bytes, stale revisions, and exact RTL capture. EXT10 fake-runner tests cover missing approval, wrong SHA, fixed argv/input manifest, successful compile status and nonzero diagnostic status. Windows ToolProviders smoke still verifies that version inspection remains a separate one-use action. No real Icarus process, native button, keyboard/UIA/Narrator, High Contrast or DPI acceptance was run; these native checks are tracked in [UIV2-TD-11](../technical-debt/TODO.md#uiv2-td-11--icarus-compile-only-action-acceptance). `vvp` execution remains unavailable, and this does not advance physical design or promote RTL correctness.

## Verible formatter preview · 2026-11-23

UIv2 exposes a separate explicit preview action for a unique admitted SystemVerilog artifact. Eligibility requires inspected, unique `verible-format` and `verible` pins with matching version and sibling directory. `VeribleActionPolicy` captures the loader-owned bytes and binds the action to session, revision, and profile identity; `VeribleFormat.RunCapturedAsync` verifies the accepted SHA, copies bytes into bounded private staging, and uses the existing host session with fixed formatter arguments. The bounded result is displayed as preview only and never overwrites the source or publication. A changed session/revision/profile cancels the action and clears its preview.

EXT10 completed 86 assertions and UIv2 pure contract smoke completed 1,055 checks; Release x64 UIv2 build completed with 0 warnings/errors. Coverage uses a mocked runner and verifies captured-byte identity, unchanged source, mismatched expected SHA, missing approval, and over-limit output returning no partial preview. No real Verible process or native UI interaction ran. Keyboard/focus, UIA/Narrator, High Contrast, DPI, real cancellation and cleanup acceptance remain `NotRun`; see [UIv2-TD-07](../technical-debt/TODO.md#uiv2-td-07--verible-format-preview-acceptance).

## AppContainer private temporary workspace · 2026-11-24

The native Icarus compile-only attempt failed before parsing RTL because its internal `ivrlg*` temp file was directed to the read-only staged input tree. The shared one-shot host now creates a journaled per-run scratch root, grants the current user FullControl and the exact AppContainer Modify only there, pre-creates Windows' resolved `Packages/<profile>/AC/Temp` path, and supplies the scratch environment to one-shot EDA/version runners. Install and staged input remain read-only. A 50ms monitor bounds scratch to 64 MiB, 4,096 entries and depth 16; overflow terminates the existing Job Object. Recovery validates a bounded non-linked journal-owned tree before deletion.

The EXT01 AppContainer fixture verified a positive 128 KiB temp write and termination above a 1 MiB test quota. The full `--job-memory-appcontainer` path also passed memory limit, wait/cancellation, output cap, injected child failure, cleanup and abrupt-owner recovery controls. Release EXT01 build passed with 0 errors. Actual Icarus retest through rebuilt UI remains `NotRun`; this host test does not claim a successful compile or physical-design readiness.

Follow-up: Release x64 UIv2 rebuilt with project references into a unique temporary output (87 warnings, 0 errors) and opened the same `stage-aware-fault-winner-studio-v4` publication by `--project`. After passive pin inspection, the explicit compile-only action ran against artifact `winner-systemverilog`, revision 1, SHA-256 `dbfff7cacbb87abe9c15f388d3a4b2f8511c417e43387b01a2d5196b1fcf22ba`. Result: `ProcessFailed`, OS exit code `-1`, empty displayed diagnostic; no simulation ran. The adapter at that revision discarded stdout for nonzero exits, so the underlying stdout is unknown; stderr was retained. No active Icarus/vvp process or AppContainer run directory remained after completion. ToolProviders smoke passed 261 assertions, UIv2 smoke 1,059 checks and EXT13 Physical 45 fail-closed assertions. The sandbox fixture proves scratch write/quota behavior; it does not explain this Icarus exit, which remains unresolved. Stage 08 remains `Not assessed`.

## HWIR worker / Graphviz effect lifetime fix · 2026-11-24

`HwirWorkspacePage` passed fresh dependency arrays into `UseMemo`/`UseEffect`, including the cleanup effect that cancels its pending Graphviz `CancellationTokenSource`. The Reactor analyzer reported `REACTOR_HOOKS_004`; toggling `graphvizRunning` also rerenders the component, so cleanup could cancel the user-started render during its own lifecycle. Replaced those arrays with typed dependency overloads, a value-equal projection memo key, and a value-equal viewport key; the initial collapsed-node set is now one immutable-by-convention shared empty set. The graph index and projection workers now retain their memoized identity across unrelated state renders, while capture/readiness changes still trigger cleanup.

Release x64 UIv2 build passed with **0 errors / 78 warnings** (down from the immediately preceding 87-warning build); build-log scan found **no `REACTOR_HOOKS_004` in `HwirWorkspacePage.cs`**. UIv2 pure contract smoke passed **1,059 checks**. This is compile/analyzer and pure-smoke evidence; native Graphviz execution, rerender-during-render behavior, cancellation, UIA/Narrator, High Contrast and DPI remain `NotRun`. No EDA process was launched.

## Icarus action identity now includes package runtime · 2026-11-24

The RTL page's compile result identity previously included only `iverilog.exe` path/version/SHA. A package DLL/support-tree change behind an unchanged executable pin therefore did not invalidate a displayed prior result or enter the UI's cancellation key. `IverilogActionPolicy` now binds its profile/result identity to the exact `IverilogRuntimeProfile` suite root, aggregate identity and expected CLI label as well as the executable pin. The identity stored in each captured result uses the same function, so changed runtime identity clears the prior result and cancels an in-flight action through the existing effect guard.

Added a UIv2 smoke regression with an unchanged executable pin and changed support-tree digest: identity must change; captured action identity must equal current profile identity. Pure smoke passed **1,060 checks**. Release x64 UIv2 build passed **0 errors / 75 warnings**. No Icarus process was launched; native runtime-change/cancel acceptance remains `NotRun`.

## Icarus UI runtime-map consistency gate · 2026-11-24

A second pass verified that the existing Windows host already recaptures the package closure before launch, verifies every copied file, and leases the staged runtime read-only. The remaining defect was in UI policy: it trusted a possibly inconsistent in-memory `FileSha256` map as long as the profile still carried an older aggregate digest. `IverilogActionPolicy` now recomputes the map identity before exposing/capturing an action. Regression distinguishes a changed map with a recomputed identity (new tool identity) from a changed map with the stale digest (action and identity refused). UIv2 pure smoke: **1,061 checks passed**; Release x64 build: **0 errors / 75 warnings**. No Icarus process ran. This closes the UI stale-readiness gap, not native mutation/cancellation acceptance.

## External action host regression · 2026-11-24

On the same dirty Studio HEAD, ToolProviders/S17 passed **299 assertions** and EXT10 passed **91 fake-runner assertions**. Coverage includes Icarus compile-only and Verible lint/format fixed actions, one-use approval/replay, stale workspace/runtime refusal, runtime mutation, cancellation/stage cleanup, and bounded output/formatter overflow. No EDA binary was required or launched. The Icarus snapshot symlink negative was skipped because the host lacks link-creation privilege; other reported cases passed. These host tests do not establish native AppContainer/UI acceptance or physical design execution.

## Icarus native readiness replay · 2026-11-24

On source-rich assist-reservation manifest SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC`, passive Tool Center inspection of the pinned Icarus executable enabled RTL's compile-only action for exact artifact/revision/SHA. No approval/run gesture occurred; no Icarus process was launched. Verible remained disabled until its separate pin inspection. This confirms the readiness-policy fix in the native build; execution/cancellation/output capture remain pending an explicit user one-use action. Physical Stage 8 remains independently unavailable for lack of published input lineage and isolated broker.

## Verible native action readiness · 2026-11-24

In the same native UIv2 session and exact assist-reservation publication, Tool Center passively inspected the separately pinned `verible` and `verible-format` executable SHAs. RTL Inspector then exposed both fixed actions for the selected admitted RTL bytes: one explicit Verible lint and one formatting preview. Neither action was clicked; no approval was issued and no tool process ran. Findings remain unqualified diagnostics, never RTL proof or physical evidence. Keyboard/focus, UIA/Narrator, High Contrast, DPI and native execution/cancellation remain `NotRun`; Stage 8 remains unavailable pending exact producer lineage and the reviewed isolated physical host.

## Source-rich publication and host regression replay · 2026-11-24

The assist-reservation publication (`studio.project.json`, SHA-256 `2B59475BFB7F9E1699741EC6D5A0A6F327CA0EC7E354FB6AD1E20CFFA55D8CCC`) passed ConsumerE2E **20/20** through `StudioWorkspaceLoader`; captured source admission remained incomplete/unqualified, RTL remained candidate, and physical reports remained `NotAssessed`. EXT10 ToolPanels passed **91 assertions** with fake native headers and a mocked runner, including one-use approval/replay, exact captured RTL bytes, Icarus compile-only, Verible lint/format preview, cancellation and bounded output. No EDA binary was launched. This verifies the host contract, not native tool execution. Stage 8 has no admitted netlist/target/constraints lineage or physical broker.
## Icarus source include closure gate · 2026-11-24

The compile-only Icarus host stages one exact admitted `.sv` artifact and applies AppContainer ACLs to the copied input/runtime trees. The shared AppContainer boundary is known to permit reads from some external files whose ACL grants `ALL APPLICATION PACKAGES`; Icarus active SystemVerilog `` `include`` directives could therefore escape the single-file stage. `IverilogSyntaxCheck` now lexically rejects active include directives before staging/runner invocation. It ignores comments and quoted string literals to avoid simple false positives. Closed single-file sources remain on the existing explicit, pinned, bounded compile-only path; include closures are unavailable until all include bytes are admitted and the isolated host proves no outside read.

EXT10 fake-runner smoke passed **92 assertions**, including an absolute outside-include refusal before the runner and comment/string non-trigger cases. UIv2 now also disables the action and shows the closure reason before user approval; its policy test covers an exact manifest-bound source with an active include. UIv2 pure smoke passed **1,102 checks**. This is a conservative source policy regression, not a live Icarus filesystem-boundary probe: no EDA binary ran. Real compile/native UI remain `NotRun`. The [Icarus usage guide](https://steveicarus.github.io/iverilog/usage/simulation.html) documents `include` as textual preprocessing and notes that the current working directory is normally searched; the [IVLPP flags reference](https://steveicarus.github.io/iverilog/usage/ivlpp_flags.html) describes include expansion/search behavior. See the [tool integration queue](../roadmap/External_Tools_Integration_Queue.md#icarus-include-closure-gate--2026-11-24).

## Exact Core RTL Icarus source-policy replay · 2026-11-24

Extended UIv2's live-publication smoke to inspect the selected RTL through `StudioWorkspaceLoader`, resolve its path to exactly one `SystemVerilog` artifact, and require the declared size/SHA to match the loader observation before applying the same public `IverilogSourcePolicy` used by the action. Assist-reservation-v2 manifest SHA-256 `1EE5A059D1476F9DB23798044F31E88726A1A5CADB33AD321ADB3A5E464AE44C` selected artifact `assist-reservation-rtl` at 63,811 bytes / SHA-256 `ad7d948062f73ba6fd7b904176b1a1661f10cafbe15130a2131e2068ebe429ee`. The source-policy result was `ClosedSingleFile` (no active include directive). The real-publication traceability smoke passed **1,111** checks; the ordinary UIv2 pure suite passed **1,102**. This clears only the include-closure source gate for that exact single-file candidate. No Icarus runner was invoked, no approval consumed, and no syntax result or RTL qualification was produced. Native UI/profile pin readiness for this updated manifest remains `NotRun`.

**Passive profile recheck:** `ToolProviders.Smoke --validate-profile` against `%LOCALAPPDATA%\CircuitWeaveStudio\profiles\nextpnr\external-tools.local.json` matched all **11/11** executable SHA/x64-PE pins and their typed runtime maps. The Icarus pin and its **43-file** support tree matched identity `19C7038EBC596D79B94284CFB661A17966DC7A9A03DCC21C1E218D57FFF2CFD4`. Deferred Tool Center load was **1,266.3 ms**, full startup validation **3,464.9 ms**; these are local profile timings, not GUI latency. No executable, version probe or EDA action ran. UI one-use approval and native execution remain `NotRun`.
