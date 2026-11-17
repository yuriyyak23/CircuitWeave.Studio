<!-- SPDX-License-Identifier: GPL-3.0-only -->
# Startup path discovery and inaccessible files

Startup hint selection must not use `File.Exists` as a permissions probe:
that API collapses access-denied and several I/O failures into `false`. Profile,
installation report, and optional download-report selection use attribute
lookup instead. `FileNotFoundException` and `DirectoryNotFoundException` mean
the candidate is absent; access/security/I/O failures retain the candidate so
the corresponding reader reports a blocked setup state. This prevents an
inaccessible per-user profile from silently exposing a lower-priority checkout
profile. Deterministic smoke covers the result classes. Actual Windows ACL
denial remains an environment-level acceptance item. Hint path resolution is
also inside a safe startup boundary: malformed application/profile path input
returns setup diagnostics without creating a profile or disclosing the path.

# EXT00 — .NET 11 / WinUI baseline and passive CLI/viewer inventory

> Historical implementation record. On 2026-11-13 Studio changed its SDK pin to the stable 11.0.100 with roll-forward disabled, aligning the baseline and EXT15 gates. The RC version and original allowlist below describe the earlier checkpoint, not the current pin. The producer retains its own independent SDK requirement.

Current local check (Windows, 2026-11-13): `dotnet --version` selected 11.0.100 and `dotnet run --project tests/CircuitWeave.Studio.EXT00.Baseline` passed 27 assertions; symlink creation tests were skipped by the OS. An isolated temporary `global.json` requesting unavailable 11.0.999 with roll-forward disabled caused `dotnet --version` to fail. This checks SDK resolver behavior, not the signed-script gate or CI. The system's script execution policy prevented the previous direct `eng/build-core.ps1` invocation; it was not changed.

Subsequently `pwsh -NoProfile -ExecutionPolicy Bypass -File eng/build-core.ps1` completed the exact SDK gate, Core build, Core smoke and 27 negative assertions. Bypass applied only to that process; symlink scenarios remained skipped, and CI was not observed.

**Scope:** CircuitWeave-Studio only. **Base revision:** 0cd294196861c8ca58afab57adacd3f81d2e3956 (2026-11-11). Studio PRs [#42](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/42) and [#43](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/43) were merged before the branch. Their external provider contracts are declaration-only.

**Observed before this change:** main's studio-net11 workflow run 42899049230 failed in BOTH Core and Windows jobs. GitHub Actions job logs returned BlobNotFound, so precise original errors are **UNKNOWN**, not guessed. Green CI must be demonstrated by actual new runs. The headless authoring environment has no dotnet, pwsh or Windows UI: local build/test/GUI/EDA calls **NOT RUN**.

## Implemented gates

1. **Required Core:** eng/build-core.ps1 requires dotnet --version to match global.json.sdk.version exactly (including prerelease suffix; latestPatch does not count), runs dotnet --info, restores and builds existing CircuitWeave.Studio.Core.slnx in Release, executes the existing Core console smoke by dotnet run, then restores, compiles and executes the separate EXT00 negative-test project. A nonzero external CLI exit throws and must fail CI.
2. **Required Windows:** eng/build-winui.ps1 runs those same Core/EXT00 gates, validates evaluated project properties, restores/builds existing CircuitWeave.Studio.WinUI.slnx with Platform=x64 and RuntimeIdentifier=win-x64, checks one Release win-x64 PE x64 native apphost and copied `Reactor.dll` (CLR identity `Reactor` from NuGet package `Microsoft.UI.Reactor`), and reports SHA-256 hashes. This is a **compile and static package smoke** only; no GUI is opened and no interactive UX is claimed.
3. **Optional inventory:** eng/toolcheck is a standalone net11 console checker, NOT a tool provider registry, executor or script adapter. It enumerates a fixed read-only reporting catalog: dot/Graphviz, Yosys, slang, slang-server, Verible, Surfer, GTKWave, WaveCrux, SBY, EQY, MCY, OpenROAD, KLayout, FuseSoC and PeakRDL. It never performs process launch, shell, network, PATH lookup, EDA script, project read, UI session or evidence conversion.
4. **Independent EXT00 regression:** tests/CircuitWeave.Studio.EXT00.Baseline runs assertions for missing pins, missing binaries, exact SHA-256 mismatch, forged native header/script, relative path, unknown tool, malformed/duplicate JSON, foreign OS pin and symlink rejection when OS permits symlink creation. CI invokes the actual console entry point, not a misleading dotnet test run with zero discovered framework tests.
5. **Workflows:** studio-net11 retains mandatory Linux Core and Windows WinUI jobs; ext-st00-baseline adds separate Linux and Windows negative-test jobs. Both mark EDA calls and manual GUI smoke NOT RUN. GitHub checkout/setup-dotnet actions are pinned to the exact v4 tag commit resolved on 2026-11-11; SDK comes from the unchanged global.json.

## Historical toolchain at EXT00 authoring

| Component | Pin or constraint |
|---|---|
| SDK | 11.0.100-rc.2.26504.105, exact; no accepted automatic roll forward |
| C# / .NET | 15.0 / net11.0 |
| Windows target | net11.0-windows10.0.22621.0 |
| Windows runtime architecture | win-x64, PlatformTarget=x64 |
| Windows App SDK | Microsoft.WindowsAppSDK 2.6.6-experimental (existing project) |
| Reactor | Microsoft.UI.Reactor 0.1.0-preview.17 (existing project) |
| checkout action | SHA 11d5960a326750d5838078e36cf38b85af677262 |
| setup-dotnet action | SHA 67a3573c9a986a3f9c594539f4ab511d57bb3ce9 |
| EDA binaries and viewers | None installed, downloaded, invoked or qualified by EXT00 |

Note: NuGet transitive dependency graph is NOT independently locked by this package. Modifying global.json, Directory.Build.props or NuGet lock files would violate the allowlist. Reproducibility beyond exact SDK, project package declarations, action SHAs and emitted apphost digests requires a separate scoped follow-up.

## Passive pin format and results

Only a trusted operator may pass an **absolute** JSON manifest path with --pins. The file is limited to 64 KiB, strict schemaVersion=1 and explicit tools entries. OS must be windows or linux; architecture x64 or arm64; executable must be a canonical absolute non-symlinked native PE/ELF file (no CMD, PS1, SH, PY, JS or PATH wrapper), length <= 512 MiB and SHA-256 must equal the operator-declared 64-hex pin. Windows PE or Linux ELF machine must match the pin's architecture. A selected, configured but missing/wrong binary is BLOCKED (exit 2). Unknown/duplicate JSON fields or malformed pins fail the whole command (exit 2).

Example is deliberately NONFUNCTIONAL; values must be replaced using trusted installation verification:

~~~json
{
  "schemaVersion": 1,
  "tools": [
    {
      "id": "yosys",
      "os": "windows",
      "architecture": "x64",
      "absolutePath": "C:\\TrustedEDA\\yosys.exe",
      "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
      "version": "OPERATOR-MUST-VERIFY"
    }
  ]
}
~~~

| Output status | Precise meaning | Effect |
|---|---|---|
| SKIPPED / NOT RUN | No host pin for this OS/architecture; PATH and installation **not assessed** | Does not fail mandatory builds and never means tool PASS |
| PIN_MATCH / NOT RUN | Host provided path matched native header, architecture and SHA-256 | Presence and byte identity only, declared version **not executed/verified** |
| BLOCKED / NOT RUN | Configured executable missing, linked, malformed or wrong digest/architecture | Nonzero exit; fail the inventory step and do not launch |
| GUI smoke NOT RUN | Interactive startup, inputs and accessibility not attempted | Cannot be promoted to GUI PASS |
| EDA NOT RUN | No tool invocation, artifact generation, proof or report parsing | Never becomes Verified evidence |

The manifest's version string is an **operator declaration**, not a --version observation. PIN_MATCH does not attest tool semantics, dynamic libraries or licenses. No output from toolcheck may update the Studio Candidate / NotRun / Unqualified states, and third-party JSON/PASS/status cannot make Verified evidence.

## Tool / OS matrix

| Required or optional activity | Ubuntu x64 | Windows x64 | ARM64 / other |
|---|---|---|---|
| SDK exact pin + Core solution build + existing console smoke | REQUIRED CI | REQUIRED CI | NOT RUN in current CI |
| EXT00 standalone negative tests | REQUIRED CI | REQUIRED CI | NOT RUN in current CI |
| WinUI/Reactor compile + x64 PE/static assembly smoke | NOT RUN | REQUIRED CI | NOT RUN (win-x64 only) |
| Manual Windows GUI startup / interaction / accessibility | NOT RUN | NOT RUN (headless CI) | NOT RUN |
| CLI/viewer native pin inventory | Optional; SKIPPED without operator pins | Optional; SKIPPED without operator pins | Conditional only; not in CI |
| Real EDA/viewer launch / proof / simulation | NOT RUN | NOT RUN | NOT RUN |

## Threat model, permission boundary and license obligations

**Untrusted**: imported project/workspace files, SystemVerilog/RTL, VCD/FST, Yosys JSON, external output/PASS strings, artifact paths and provider metadata. **Trusted**: operator-supplied absolute pin manifest outside project files, exact host SDK and manually approved actions. This package does not consult project files to configure binaries; it never runs an executable. Hashing uses a bounded, single-read FileStream, but does NOT guarantee race-free future launch, dependency integrity, codesigning or kernel-level isolation. No launch authorization survives inventory; the existing S17 ApprovedStudioToolExecutor must separately require a user-confirmed one-time action, absolute pins, safe arguments, cancellation and bounded output. Do not relax the existing WebView2 CSP, enable localhost transport or inherit PATH for EDA tools.

**SPDX / NOTICE / SBOM:** EXT00 vendors no external executable or asset; the *shipped third-party tool SBOM* is empty, while the reporting catalog is NOT a deployed dependency list. A deliberately partial source-scope SPDX 2.3 document and NOTICE are in eng/toolcheck; neither substitutes for a full dependency SBOM. EXT00 source files carry GPL-3.0-only SPDX markers in line with the repository's GPL v3 LICENSE; this does not relicense third-party binaries. Before an external tool may be distributed or invoked, a separate owner must collect its exact release/commit/digest, SPDX license identifier(s), original LICENSE and NOTICE text, transitive software bill of materials, native dependency/license constraints, and Windows redistributable/commercial-use rights. In this PR, third-party license qualification is **NOT RUN / UNQUALIFIED**. No legal rights are inferred from a discovered filename.

## Reproducible commands and execution record

~~~powershell
./eng/build-core.ps1
./eng/build-winui.ps1
dotnet restore tests/CircuitWeave.Studio.EXT00.Baseline/CircuitWeave.Studio.EXT00.Baseline.csproj
dotnet build tests/CircuitWeave.Studio.EXT00.Baseline/CircuitWeave.Studio.EXT00.Baseline.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT00.Baseline -c Release --no-build --no-restore
dotnet run --project eng/toolcheck/CircuitWeave.Studio.EXT00.ToolCheck.csproj -c Release -- --format markdown
dotnet run --project eng/toolcheck/CircuitWeave.Studio.EXT00.ToolCheck.csproj -c Release -- --pins C:\Trusted\ext00-pins.json --format json
~~~

The final command is a template only and requires an operator-created host manifest; it is NOT run by CI. No EDA --version/--help or real CLI invocation is made. dotnet test on the console smoke projects is intentionally not used to report a false green from zero tests. The CI workflows must record their own observed exit codes and the SHA-256 of any emitted WinUI apphost and Reactor DLL.

**Observed new PR workflows (2026-11-10 22:00 UTC; tracked in [blocker #46](https://github.com/yuriyyak23/CircuitWeave-Studio/issues/46)):** studio-net11 run 42910363199 and ext-st00-baseline run 42910363987 both failed **before any job steps ran**. All four jobs report empty steps, runner_id=0 and runner_name empty; main's baseline run 42899049230 has the same pattern. Exact host/queue/billing cause is not exposed, so the gate remains **BLOCKED (runner not allocated)**, not a C# or WinUI compile failure. Local build, tests and GUI/EDA remain NOT RUN. **Open blockers:** restore available GitHub Actions runner allocation and execute both jobs; review any subsequent package/compiler errors separately and do not expand this allowlist. If WinUI package/compiler source requires a change outside this allowlist, retain the failing check and file a separate blocker rather than suppressing errors.

## Upstream read-only references

- [Studio external-tools roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md)
- [Studio provider architecture](../architecture/PROVIDERS.md)
- [Producer plan](../roadmap/CIRCUITWEAVE_COMPILER_TODO.md) and upstream [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave) (read-only).
- [Existing S17 executor security](../../src/CircuitWeave.Studio.ToolProviders/SECURITY.md)
- [Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/) · [SPDX](https://spdx.org/licenses/) · [GitHub setup-dotnet](https://github.com/actions/setup-dotnet)

## PR #58 post-merge conflict resolution and scope audit (2026-11-11)

The previously separate draft PR #58 had diverged after multiple other EXT branches merged. A two-parent merge commit incorporates the current `main` baseline **without overwriting** the already-merged EXT00 implementation. This resolves the conflicts reported for workflow, baseline, build scripts, toolcheck entry point and test project. The duplicate `CircuitWeave.Studio.Toolcheck.csproj` and alternate `Program.cs` from the old PR branch were deliberately **not** retained; the canonical implementation remains `CircuitWeave.Studio.EXT00.ToolCheck.csproj` + `NativeToolInventory` with the standalone EXT00 test harness and existing source-only NOTICE/SBOM.

The remaining changes relative to merged `main` are limited to the allowed EXT00 paths: host SDK executable SHA-256 measurement/optional operator pin, exact SDK CLI selection, clean WinUI Release x64 build and output-property-bound apphost check, PE executable/DLL/architecture/hash refusal tests, canonical local pinned-tool/manifest path refusal, and workflow negative guards. No .slnx, WinUI csproj, provider executor, CSP, verification evidence or compiler producer code changed.

### Distinct gates and explicitly unproven claims

| Check | Gate | Meaning |
|---|---|---|
| Exact `global.json` version + resolved dotnet host hash | Required SDK gate | Bad version/hash: BLOCKED. A measured hash without a trusted external reference is **not** supply-chain attestation |
| Core solution and pre-existing console smoke | Required CI | Real process exit 0 only after executing on a functioning .NET 11 runner |
| Isolated EXT00 test harness | Required Linux and Windows CI | Includes malformed manifests, missing/forged binaries, noncanonical paths, SHA/OS/arch refusals. Console test, **not zero-test dotnet test** |
| WinUI x64 and Reactor compile + exact PE header and DLL beside apphost | Required Windows CI | Static build artifact check, **not** attended Windows GUI startup |
| Manual Windows GUI, real EDA tools, formal/RTL evidence | Independent release gates | **NOT RUN** here; never inferred from tool availability or a PASS string |

Commands to reproduce the additional guards on the appropriate host (with exact SDK installed):
```powershell
./eng/toolcheck/Assert-StudioSdk.ps1
./eng/toolcheck/Assert-StudioSdk.ps1 -ExpectedDotnetSha256 ('0' * 64) # expected BLOCKED
./eng/toolcheck/Test-HostGuards.ps1  # Windows-only synthetic PE negative tests
./eng/build-core.ps1
./eng/build-winui.ps1                # actual Windows x64 runner only
```

No local .NET SDK, PowerShell or attended Windows desktop was available in the authoring environment; these calls remain **NOT RUN locally**. Actions runs that fail with no assigned runner/steps cannot establish the build/test gate. Failure to obtain a running CI host remains a **blocker**, not a PASS and not evidence of a source compilation error. The project is not release-qualified merely because PR #58 merged. Release acceptance still requires executed builds and separately recorded attended GUI smoke.


## Post-merge EXT00 correctness audit — 2026-11-11

**Reviewed:** main at bfdee9cb56144db1c0d786f54dcd88991a8eaf49; merged [PR #44](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/44), merged [PR #58](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/58) and current canonical EXT00 files. This follow-up remains within the existing EXT00 allowlist. CircuitWeave producer is read-only; no shared .slnx, package manifest, WinUI app, provider executor, CSP or verification authority changes.

### Confirmed defects fixed

1. **Potential blocking special-file open / false availability.** The original inventory opened the candidate FileStream before checking length. A configured Linux FIFO or special file could block on open, preventing a bounded BLOCKED outcome; the manifest reader similarly opened an empty device path. New stat/preflight checks refuse zero-length, device and oversized files before open, then recheck stream length. These are best-effort filesystem checks, not atomic launch permissions.
2. **Malformed native image could still be PIN_MATCH.** Prior PE/ELF checks accepted weak metadata including absent native entry points. SHA-256 of a deliberately malformed image could equal a host-supplied digest. New Linux ELF64 checks require correct class/data/version, entry point, bounded program headers and loadable segments, plus PT_INTERP for ET_DYN (PIE). Legitimate BSS-only zero-file-size PT_LOAD segments remain allowed. New Windows PE32+ checks require sections, 64-bit optional-header magic, native entry point and GUI/console subsystem. Invalid files are BLOCKED / NOT RUN even when their SHA matches.
3. **Meaningless version pin.** Whitespace-only version declarations were accepted. Pins now require 1–128 printable non-whitespace ASCII characters. The string remains host-declared: no tool --version command is ever executed.
4. **WinUI static smoke overly permissive.** The old PE inspector checked mainly MZ, machine and executable flags and did not refuse alias/reparse paths. It now requires canonical local nonlinked path ancestors, valid PE32+ optional header and entry point, and specifically Windows GUI subsystem for WinExe. SHA-256 is computed on the SAME open read handle as header validation. The build script reuses this digest and verifies adjacent `Reactor.dll` managed assembly metadata and `Reactor` CLR identity rather than file existence alone.
5. **Missing security negatives.** The standalone EXT00 console harness now tests corrupt native entry points with matching hashes, blank/whitespace versions, zero-length image/manifest, and Linux /dev/null refusal before opening a special file. Windows Test-HostGuards exercises wrong machine, invalid PE32+ magic, missing entry, console-vs-GUI, truncated optional header, DLL flag, hash mismatch and noncanonical/reparse path. The passing synthetic fixture represents header metadata ONLY, not a launchable WinUI program.

### Actual test / environment matrix

| Gate | Status | Evidence |
|---|---|---|
| Static allowlist and source-contract review | REVIEWED | No shared .slnx or WinUI/ToolProviders/producer source delta |
| Synthetic independent PE header layout (Python struct offsets) | PASS (static fixture only) | x64, PE32+, entry, GUI and optional-header offsets consistent; no PowerShell or app launch |
| .NET 11 restore/build, console tests, dotnet test | NOT RUN locally | No installed dotnet or pwsh; no green build or test count claimed |
| Windows PE inspector and Reactor metadata identity check | NOT RUN locally | Windows runner required |
| GUI manual attended startup and accessibility | NOT RUN | Must have separate human-recorded evidence |
| EDA CLI/viewer invocation, --version, license qualification | NOT RUN | Passive EXT00 never launches EDA |

Latest observed [main studio-net11 run 42921895749](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42921895749) is failure for both Linux and Windows, with runner_id=0 and steps=[]; NO SDK setup, compile, tests or executable starts were observed. No verified cause of runner non-allocation is available through GitHub API. Existing [blocker #46](https://github.com/yuriyyak23/CircuitWeave-Studio/issues/46) is open. A merged PR or static source review cannot qualify the release.

Commands to run on real Windows/Linux .NET 11 hosts, reporting actual exits:

~~~powershell
./eng/build-core.ps1
dotnet run --project tests/CircuitWeave.Studio.EXT00.Baseline/CircuitWeave.Studio.EXT00.Baseline.csproj -c Release
./eng/toolcheck/Test-HostGuards.ps1  # Windows only
./eng/build-winui.ps1                 # Windows x64 only
dotnet run --project eng/toolcheck/CircuitWeave.Studio.EXT00.ToolCheck.csproj -c Release -- --format markdown
~~~

**Trust / licensing:** All checks remain passive, operator-pinned and read-only. No PATH-based EDA discovery, network fetch, project-triggered shell/launch or verification promotion was added. PIN_MATCH means byte identity and conservative native structure, NOT actual tool availability or semantic correctness, proof, --version, native dependency integrity, license acceptance or GUI smoke. Existing GPL-3.0-only SPDX/NOTICE/source-limited SBOM remain unchanged; transitive dependencies and release artifact digests must be established on a real builder.

## PR #63 conflict resolution against current main (2026-11-11)

PR #63 originally branched from the #58 merge commit `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`. By the time of review, `main` advanced to `6aff5410cc4c39d8795f1e9e0817884bd26dc0b8` (144 additional commits) and already contained an independent EXT00 hardening pass. This conflict resolution uses **current main as its full tree**, retaining its newer native inventory checks, symlink/path protection, same-handle SHA-256 computation, PE entry-point validation, Reactor managed metadata identity and all other merged changes. Obsolete alternative versions of `Test-WinUIApphost.ps1` and `Test-HostGuards.ps1` from the old branch were **not** substituted for main.

Distinct remaining PR #63 corrections: (1) an upper bound on WinUI PE section count and a complete bounded PE32+ optional-header/section-table check, with synthetic refusal tests; (2) restrict the evaluated WinUI apphost target to this project's Release, exact TFM, win-x64 bin output without replacing main's Reactor identity or same-handle digest; (3) extend the current .NET regression harness to refuse a host-pinned executable with a correct hash but wrong machine, an oversized manifest and a linked manifest (symlink test SKIPPED only if unsupported); (4) run the independent EXT00 negative CI on path-filtered main pushes as well as PR/manual dispatch. No EDA binary was executed or sourced from the producer. No SDK, provider, CSP, executable launcher, packaging manifest or licensing assertions changed.

**Validation:** merge conflict resolution is a source-level Git reconciliation only. Ubuntu/Windows Core and WinUI commands must execute on actual runners before any build/test PASS; manual Windows GUI smoke, optional EDA invocations and external licensing remain **NOT RUN / UNQUALIFIED**. Refer to [runner blocker #46](https://github.com/yuriyyak23/CircuitWeave-Studio/issues/46); a failing Actions job with zero steps is not test execution.

## Adjacent downloader report in Studio inventory (2026-11-14)

Startup optionally discovers and parses the merged v1 downloader
`download-report.json` beside `installation-report.json` as a separate
untrusted artifact inventory. This is the installation-side merged copy; it is
not the downloader's source `downloaded/` directory. The panel's optional path
field can also load an explicitly selected local copy.
The reader bounds the report to 1 MiB / 128 entries and projects only
id/group/platform/kind/status/version/filename/local path/digest/size and the
report's upstream-verification boolean. It discards signed URLs and free-form
errors. It never follows the listed artifact path, verifies those current file
bytes, installs, creates pins, or adds an entry to the approved registry. A
malformed optional report is shown in Tool inventory and does not block the
primary per-user profile or installation report.

On the current host, startup loaded 12 installation declarations plus four
downloader report records without launching EDA. ToolProviders smoke passed
111 assertions, including URL/error redaction, bidi-control refusal and
malformed-report fallback. The normal WinUI output was locked by a running
Studio process; an isolated Release build to `%TEMP%` had zero errors and 11
total warnings. The rebuilt inventory briefly appeared in accessibility output with the artifact
records, but the paired screenshot still showed Architecture and the next state
capture had returned to the project. Two Studio instances were open, so this is
**inconclusive interactive layout evidence**; repeat with one unambiguous
window before claiming UI verification.

WSL2 follow-up (2026-11-14): from the mounted checkout,
`python3 -m py_compile eda_download.py` and
`python3 -m unittest discover -s tests -v` passed (14 tests); the WSL-targeted
`--list` command also completed without network access. The recursive downloader
directory currently holds 433 files (293 EXEs and 16 archives, approximately
5.37 GB), while its report has four entries. Bundle members and historical/test
files are not separate installation declarations. Startup smoke independently
loaded the per-user profile, 12 install declarations and four report entries;
no EDA executable was launched. At this point the GUI was unverified; a later
single-window check follows.

Follow-up later on 2026-11-14: the rebuilt Release inventory was inspected in
one selected window. Screenshot and accessibility tree showed all four report
rows, including Verible's error, and scrolling revealed the local pins with no
launch permission. This supersedes the preceding **INCONCLUSIVE** GUI capture.

### Blank-path and denied-read UX guard (2026-11-14)

Static recheck found that the current inventory panel called `.Trim()` on the
installation-report and local-profile path state without first rejecting an
empty value; unlike the downloader-report reader, those handlers also omitted
`SecurityException` from their blocked-read cases. Updated the panel to show a
file-specific setup instruction before starting work for blank paths and to
render denied reads as `Blocked` rather than allowing an unhandled async UI
exception. A separate Release `win-x64` WinUI build to
`%TEMP%\cw-inventory-panel-guards-20261114` passed with 0 errors; three
existing warnings remain in `PhysicalReportProjection.cs` and
`WorkbenchContent.cs`. This confirms compile integration only. The component
was not reopened, and a real Windows ACL-denial/UI interaction test remains
unverified; startup and profile reader console smoke tests do not exercise the
component's event handlers.

### Downloader report path wording correction (2026-11-14)

Static review found the optional path field described
`downloaded/download-report.json`, but startup discovery actually looks for
`download-report.json` beside the conventional `installation-report.json`.
The current primary installation has this sibling report, while no
`downloaded/download-report.json` exists beside it. Corrected the panel hint
and empty-path message, and aligned the report description above with the code.
The report remains optional untrusted metadata; no install or run action is
inferred from its contents. ToolProviders.Smoke's 119 assertions and a fresh
Release WinUI build passed; neither performs an interactive click-through of
the changed text.

### Clear stale startup downloader error after a manual selection (2026-11-14)

Static UX review found that `DownloadReportProblem` from the immutable startup
snapshot remained rendered beside the download-report button after the user
changed the path or successfully retried the read. That stale startup error
could contradict the current selection/result. The panel now clears only that
startup-specific notice when the user edits the optional path or explicitly
starts a read; the current read then supplies its own loaded/Blocked status.
No profile, report contents, install declaration, executable pin, or approval
state is changed. Release `win-x64` WinUI build passed with **0 warnings and 0
errors**. `ToolProviders.Smoke` passed **119 assertions** (two symbolic-link
cases skipped because this runner cannot create links); this tests the
underlying startup/profile/report contracts, not this WinUI event handler.
GUI and ACL-denial click-through remain unverified.

### Python EDA package declaration comparison (2026-11-15)

`PythonRuntimeSnapshot.CaptureVenvAsync` now supports the self-contained dev venv
layout without inventing a separate base interpreter tree.
`PythonEdaPackageInspector` rechecks the selected venv snapshot, then compares
only the captured `.dist-info/METADATA` and interpreter digest with the
untrusted `python-eda` installation declaration. On the primary local install,
the observed metadata matched the declared FuseSoC 2.4.7, Edalize 0.6.8 and
PeakRDL 1.5.0; the report interpreter digest also matched captured bytes.
`ToolProviders.Smoke` passed 164 fixture assertions; its explicit
`--python-eda-report <report> <venv>` mode passed the real local comparison
(165 total assertions) without executing Python or EDA. A match means only
“observed metadata matches this declaration”; report values remain untrusted,
and this API does not qualify package origins or grant launch capability. The
symlink fixtures remain skipped where this runner cannot create links.
