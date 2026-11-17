# EXT15 — WinUI offline release candidate (2026-11-11)

> **Current reading guide (2026-11-16):** The records below describe local candidate packaging runs. Current CI, clean-image and release qualification require fresh verification; a local package is not an attestation.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

> Historical authoring record. On 2026-11-13 Studio's `global.json` was aligned to the stable 11.0.100 exact SDK required by this release candidate. The original statement below about an absent or unchanged global configuration describes the earlier checkout. Release qualification and CI must still be demonstrated by actual runs.

Local recheck on 2026-11-13: after explicit restore and building the EXT15 CLI,
`Build-EXT15.ps1` was invoked from a different working directory using a
process-only execution-policy override. The real win-x64 publish and archive
verification passed (566 files); the published demonstration VCD matched the
repository sample by SHA-256. The archive remains an unsigned candidate; this
does not establish CI, installation, accessibility or release qualification.

Post-review hardening, 2026-11-13: install now stores the exact release-manifest
SHA-256 in a sibling pin under `%LOCALAPPDATA%\CircuitWeaveStudio\Versions`;
uninstall requires that pin to match before trusting manifest paths. This
prevents an edited in-tree manifest from expanding the deletion list when the
external pin is unchanged. The pin is local same-user state, not a signature
or protection against an attacker who can alter both files. Uninstall also
derives the permitted directory set from manifest file paths and refuses
unknown directories before deleting the payload. The previous implementation
refused unknown files but could delete an empty user-created directory. The
EXT15 `selftest` verifies refusal and preservation when an edited manifest
claims an extra user file, for a modified installed asset, an unknown file and
directory; it then confirms normal uninstall. Installation holds one read-only
archive handle across digest verification and extraction, rechecks entry paths
while extracting, and compares the staged manifest to its install-time pin.
These commands passed:

```powershell
dotnet build tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release --no-build --no-restore -- selftest
```

A fresh 0.1.2 win-x64 candidate was published and verified:
566 files, SHA-256
`ccb4a0493b722d3f4451a93a50dd166eb1a3b77d24acd44c31c0b6b8f814365a`.
It remains unsigned and GUI/installation qualification was not run.

After the independent manifest-tampering regression was added, the complete
`Build-EXT15.ps1` path was rerun using the rebuilt CLI. Version 0.1.3 verified
566 files, archive SHA-256
`4110cbf0bc613bef5da73395cd31b4f50b576be8027035ed13cf43a65a9694d8`.
The archive is a fresh unsigned candidate; no install or GUI launch was done.

Current recheck after archive-handle pinning and installed-asset preservation
checks: the complete `Build-EXT15.ps1` path passed again. Version 0.1.4
verified 566 files, archive SHA-256
`004e5072df4b9099b82a82c68dca19412906918704e00ecf328bb54df01a1cd9`.
This remains unsigned; candidate installation and GUI launch were not run.

The packaging script resolves its SDK and runs publish/pack from the Studio repository root, independent of the caller's working directory; a relative output directory remains relative to the caller. On 2026-11-13 the PowerShell parser accepted the changed script and `dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -- selftest` passed the offline security fixtures, including refusal of an unpinned SDK. This is not a real package, a test of the script execution path, or a GUI/release qualification.

**Status at the 2026-11-13 checkpoint:** source implemented; Windows build/archive/selftest executed; unsigned and not a qualified release. This is an unpackaged per-user ZIP deployment, not MSIX, a Store package, or a publisher-attested release. The later 2026-11-14 install/launch/uninstall run is recorded below.

### Fresh release-target run and per-user round trip (2026-11-14)

The authoritative packaging path was rerun after confirming that the solution, `eng/run-winui.ps1`, CI, and `Build-EXT15.ps1` target `src/CircuitWeave.Studio.WinUI` (not the parallel `src/Studio.WinUI2` project). The two missing-key Reactor diagnostics in the release target's retire-trace and verification lists were fixed with composite stable keys; duplicate sequence/stage rows remain distinct via index.

`dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release --no-restore -p:Platform=x64` passed with zero errors and no Reactor warnings; five nullable warnings remain in waveform-viewer, physical-report and side-panel code. The EXT15 CLI Release build passed with zero warnings/errors, and its `selftest` passed all 22 assertions (tampered sidecar/assets, zip-slip, EDA bundling refusal, unpinned SDK, edited manifest and preservation of unknown files/directories, install/uninstall round-trip).

`Build-EXT15.ps1 -Version 0.1.6` then published and verified a real `win-x64` candidate with 566 files. ZIP SHA-256: `7E1AD825179779EA21F0D53B84F188A26956057C6E7E993E9B5AEA7FE33F6B03`. The archive was installed into `%LOCALAPPDATA%\CircuitWeaveStudio\Versions\0.1.6`, its WinUI apphost was opened interactively and showed the loaded project as Read-only / `STRUCTURAL ONLY — NOT VERIFIED`, Proof `NOT RUN`, and `NO HARDWARE PROOF`; no EDA action was invoked. The exact version was uninstalled through the EXT15 CLI and its directory was confirmed absent. This is local launch/cleanup evidence, not accessibility, signing/authenticity, clean-image, first-run, or CI qualification. The candidate is unsigned and remains unqualified.

Fresh CI lookup on 2026-11-14: Studio working copy has no `.git` metadata, `gh` CLI is unavailable, and opening the public workflow URL [`ext-st15-release.yml`](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/workflows/ext-st15-release.yml) returned HTTP 404. No current Actions run/log/exit code could be independently verified; the successful local build is not CI evidence. Keep CI/clean-image release qualification open.

### Downloader inventory state fix and follow-up candidate (2026-11-14)

Interactive Tool inventory inspection of candidate 0.1.6 showed a blank optional downloader-report path while the startup banner reported `0 untrusted download records`, incorrectly making an absent report look like a loaded empty report. Added explicit `NotFound` / `Loaded` / `Blocked` startup state and corresponding UI wording; smoke covers each state, including a valid empty report and malformed metadata which does not block profile startup.

The fresh 0.1.7 `win-x64` package verified 566 files, SHA-256 `F53418584CAC5F6AAAB3E57C0E7D406D387B3A1BFF76C69E304EB82F7EE7405B`; `launch-smoke` passed the 4-second process-survival check. It was installed and opened, then uninstalled with its AppData version directory absent afterward. The packaged project window appeared, but the follow-up CUA attempt to reach Tool inventory failed; corrected status text was not visually verified in 0.1.7. This does not establish accessibility or UI qualification. The candidate is unsigned and remains unqualified.

The first-run and inventory copy was then clarified: setup guidance now says “download and install selected tools,” and the inventory panel describes a machine-local profile without exposing a developer script path. Provider smoke passed 117 assertions, including report `NotFound`/`Loaded`/`Blocked` distinctions; startup and profile validators passed against the real local profile (5 pins, 12 declarations, 4 adjacent download metadata records, GTKWave runtime and Yosys eight-DLL identity). The 0.1.8 `win-x64` archive verified 566 files, SHA-256 `F1FE78AEE1AF5841992CDEE8830BD55CA337D316A38324F2C03FC04814D69752`; per-user install, 4-second process-only launch smoke and uninstall all passed, and the version directory was absent. No EDA binary was launched. The new Tool inventory copy was not visually verified because the CUA target-control action failed. This remains unsigned and unqualified.

## Baseline and dependencies

- Studio main 0cd294196861c8ca58afab57adacd3f81d2e3956; [PR #42](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/42) and [PR #43](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/43) were merged.
- Read before changes: eng/build-winui.ps1, CircuitWeave.Studio.WinUI.slnx, WinUI csproj and docs/roadmap/External_Tools_Adoption_2026-11-10.md.
- WinUI: net11.0-windows10.0.22621.0, WinExe, WindowsPackageType=None, PlatformTarget=x64, RuntimeIdentifier=win-x64, WindowsAppSDKSelfContained=true. Direct NuGet pins: Microsoft.UI.Reactor 0.1.0-preview.17; Microsoft.WindowsAppSDK 2.6.6-experimental; C# 15.
- SDK: **11.0.100 exactly**, released 2026-11-10. No global configuration file is edited. The existing studio-net11 workflow references an absent global.json; EXT15 does not alter it.
- No unmerged Wave C adapters imported; EXT15 packages only what actually publishes from merged Studio. No CircuitWeave producer repository writes.

## Actual release candidate design

### Metadata resource bounds (2026-11-15)

The archive verifier now caps the adjacent SHA-256 sidecar at 4 KiB before
reading it and caps `release-manifest.json` at 16 MiB before JSON
deserialization. These inputs are local package metadata and are not trusted
because they carry a matching unsigned archive digest. EXT15 selftest covers
oversized sidecar and manifest rejection. Existing per-entry (1 GiB), aggregate
expanded payload (4 GiB), and ZIP-entry-count caps remain in force; this does
not qualify release authenticity or defend against every filesystem race.

Build-EXT15.ps1 requires Windows, an absolute dotnet.exe path, SDK 11.0.100, and pre-restored packages. It uses dotnet publish --no-restore for win-x64 and refuses arm64. CI restore is an explicitly permitted **build-time** network step, not an application update mechanism.

On successful Windows build, these files are generated:

- CircuitWeave-Studio-VERSION-win-x64.zip: sorted entries, no compression and normalized ZIP timestamps; includes actually published WinUI executable and runtime files under app/.
- ZIP.sha256 sidecar: SHA-256 hash of the entire archive.
- release-manifest.json: exact SDK/RID, SHA-256/length/kind of **each** distributed asset, RequiresUserLaunch=true, NetworkUpdatesEnabled=false, OptionalTools=UnavailableNotBundled.
- SBOM.spdx.json: SPDX-2.3 file SHA-256 inventory, package identities/versions from the published .deps.json; licenses NOASSERTION pending verified third-party terms.
- LICENSE.txt: byte-copy of Studio GPLv3 root LICENSE; NOTICE.txt: explicit third-party licensing disclaimers.

Binary DLL/EXE/WINMD, JS/WASM/CSS/HTML, native/Rust candidates, Flutter-related resources and other published assets are pinned byte-for-byte; extension labels **do not prove** their origin. No third-party EDA executables are bundled. No auto-update, network permission grant, external viewer session or tool execution is introduced.

Install: verified ZIP and per-file pins are extracted into %LOCALAPPDATA%/CircuitWeaveStudio/Versions/VERSION without overwriting. Uninstall rejects unknown user files. Neither executes the application. Only an explicit launch-smoke command starts the installed WinUI executable, observes its process for 4 seconds and terminates it. **Process lifetime is not a UI or accessibility PASS.** No admin rights, shell registration, startup entry, registry or PATH changes.

**Integrity != authenticity:** a malicious party replacing both ZIP and its unsigned SHA sidecar can forge contents. This is an unsigned *candidate*. Signed-release qualification requires validated signing certificate and Authenticode chain on the actual built executable, plus independent package verification. Reproducibility of a fixed publish tree does not guarantee cross-run byte identity without a transitive NuGet lockfile (outside EXT15 allowlist).

## Exact Windows CI commands and inputs

Windows x64, Visual Studio Windows App SDK prerequisites, .NET 11 SDK 11.0.100, explicitly approved build-time restore:

~~~powershell
$dotnet = "$env:DOTNET_ROOT\dotnet.exe"
& $dotnet --info
& $dotnet restore src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -r win-x64 -p:Platform=x64 -p:PlatformTarget=x64 -p:SelfContained=true
& $dotnet restore tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj
& $dotnet build tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj --no-restore -c Release
& $dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release --no-build --no-restore -- selftest
./eng/packaging/Build-EXT15.ps1 -DotnetPath $dotnet -Version 0.1.0 -OutputDirectory "$env:RUNNER_TEMP\EXT15"
$zip = "$env:RUNNER_TEMP\EXT15\CircuitWeave-Studio-0.1.0-win-x64.zip"
& $dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release --no-build --no-restore -- verify $zip
& $dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release --no-build --no-restore -- install $zip
& $dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release --no-build --no-restore -- launch-smoke 0.1.0
& $dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release --no-build --no-restore -- uninstall 0.1.0
~~~

CI checks LASTEXITCODE after each step. The independent selftest is a **console assertion runner**, not xUnit; dotnet test would not execute these assertions. It covers deterministic ZIP, inventory coverage, missing optional provider, disabled implicit launch/update, tampered SHA sidecar, changed asset with recomputed outer archive hash, traversal ZIP entry, EDA executable blocked, SDK mismatch, per-user install/uninstall and unknown user file protection.

An interactive Windows desktop is separately needed to check keyboard focus and tab order, accessible labels of Browse/Open/Refresh/Cancel, Inspector/Explorer navigation, refused viewer permission, safe optional-provider absence, and read-only workspace navigation. Capture OS build, DPI, screenshots, process exit codes and assistive technology evidence. Source-level labels and process survival are not equivalent to these UI tests.

## Execution record at authoring

| Check | Inputs / command | Outcome |
|---|---|---|
| Baseline inventory | GitHub main 0cd2941; PR 42/43 | PASS: source and metadata inspected |
| Local host | Linux x86_64; command -v dotnet (exit 1), dotnet --info (exit 127), command -v pwsh (exit 1) | UNAVAILABLE: neither executable exists |
| .NET 11 core/WinUI build | dotnet build -c Release; dotnet publish win-x64 | NOT RUN: Windows/.NET prerequisites absent |
| Isolated EXT15 compile and tests | dotnet build; selftest | NOT RUN: SDK absent |
| Real archive, hashes and version | Build-EXT15.ps1 | NOT RUN: actual WinUI publish unavailable |
| Install/launch/uninstall | EXT15 commands | NOT RUN: real Windows apphost unavailable |
| GUI navigation, a11y, viewer denial | Interactive Windows | NOT RUN: no desktop/provider |
| Authenticode signature | actual WinUI executable | UNAVAILABLE: no signing certificate |
| EDA tools | no bundled or installed tool invoked | NOT RUN / NOT REQUIRED |

The latest observed PR workflow was [EXT15 Actions run 42912452854](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42912452854): **FAILURE before any job step** (job 130166320265, runner_id=0, empty runner name, zero steps). No Windows build/test/publish executed. The first draft-PR attempt was [EXT15 Actions run 42911918475](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911918475): **FAILURE before execution** (job 130164479899, runner_id=0, no runner name and zero job steps). The existing [studio-net11 run 42911918285](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911918285) also failed with no provisioned steps. This is a **CI runner availability/provisioning blocker**, not a failing compile/test assertion. No Windows SDK, executable, SHA256, signature or launch result was generated.

The GitHub workflow must be evaluated by **actual run ID/logs/exit codes**, never inferred from YAML existence. If Windows SDK, experimental WindowsAppSDK or NuGet restore fails, publish nothing and explicitly report BLOCKED.

## Fresh local candidate (2026-11-14)

The checked-in `Build-EXT15.ps1` was not executable under this account's PowerShell policy because it is unsigned; no execution-policy change or bypass was used. Its documented dotnet build/publish/pack steps were run directly with the script's pinned flags and already-restored dependencies. SDK `11.0.100` was present. EXT15 Release build and the independent selftest passed (22 assertions); WinUI `win-x64` self-contained publish for version `0.1.9` completed with existing nullable warnings in `SessionBoundViewerControl.cs` and `PhysicalReportProjection.cs`. The archive verifier accepted 566 files and `win-x64`.

Candidate retained for review at `artifacts/EXT15-0.1.9-local/CircuitWeave-Studio-0.1.9-win-x64.zip`: 267,379,706 bytes, SHA-256 `5527514EC0FA0E54E08467ACAAB4F6856421497F01EC4C5064BBB026BB6AF7E8`. Per-user install, four-second `PROCESS_ONLY` apphost smoke and CLI uninstall passed; `%LOCALAPPDATA%\\CircuitWeaveStudio\\Versions\\0.1.9` is absent after uninstall. This smoke did not exercise navigation, accessibility, inventory UI or EDA launch. The local `publish` tree is also retained beside the ZIP. The candidate is unsigned; no CI result, clean-image first-run, signature/authenticity or release qualification is established.

### Read-only candidate revalidation (2026-11-14)

Rechecked the retained archive without installing or launching it. SHA-256
remains `5527514EC0FA0E54E08467ACAAB4F6856421497F01EC4C5064BBB026BB6AF7E8`.
The EXT15 independent selftest passed all 27 assertions, including tampered
sidecar/payload, zip-slip, SDK pin and per-user uninstall preservation cases;
`verify` accepted the pinned archive as 566 files for `win-x64`. No EDA
executable was started. This confirms the retained bytes and verifier behavior
on this host only; it does not close CI, clean-image, signature/authenticity,
ARM64, GUI accessibility or first-run qualification.

Authenticated GitHub recheck (2026-11-14) confirmed the latest available EXT15
release-candidate run is [42912452854](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42912452854)
on commit `3543c9ce57e71e5e937c53d6e5171041dce093c7`; it concluded failure.
Its job API returned no step records and job-log download returned
`404 BlobNotFound`, so no build/test/publish execution can be inferred. The
retained local 0.1.9 candidate is not tied to that upstream commit and has no
CI attestation.

## Qualification matrix

| OS/tool | Status | Reason |
|---|---|---|
| Windows x64 + SDK 11.0.100 | local unsigned candidate built and process-smoked | 0.1.9 archive verified, installed and uninstalled; no GUI, clean-image or CI qualification |
| Windows arm64 | BLOCKED | actual Studio project targets win-x64/x64 |
| Linux and macOS | BLOCKED | WinUI Windows-only |
| Missing optional EDA provider | UnavailableNotBundled | no install/run attempt |
| Corrupt asset / ZIP traversal / unknown uninstall data | rejection implemented and selftest exercised on Windows x64 | integrity and deletion boundary |
| Viewer permission denied | UI NOT RUN | consent remains owned by existing provider gate |

## Threat model / legal review

- Treat workspace JSON, external PASS/status, native libraries and unsigned ZIP as untrusted. EXT15 has no verification authority: no candidate/NotRun/Unqualified may be promoted to Verified.
- No implicit PATH, network updater, workspace shell, open-project launch, viewer registry or WCP local server. Existing strict WebView2 CSP is unchanged.
- ZIP verification checks paths, duplicates, symlinks, file sizes and SHA hashes; larger archive resource limits and malicious local filesystem races need separate security review.
- Repository GPLv3 text included; NuGet/WindowsAppSDK/Reactor, native, Rust, JS, Flutter, transitive, fonts and resource licensing still require authoritative SPDX/NOTICE checks. NOASSERTION is **not** license clearance.
- Signing, software bill of materials origin audit, lockfile, ARM64 apphost and accessibility sign-off are **release blockers**.

Files only: eng/packaging/ReleasePackage.cs; eng/packaging/Build-EXT15.ps1; tests/CircuitWeave.Studio.EXT15.Release/Program.cs; tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj; .github/workflows/ext-st15-release.yml; docs/implementation/EXT15_Release.md. No general solution, props, source modules, unrelated workflows or producer repository modifications.

## 2026-11-15 packaging deny-list follow-up

The current adopted inventory includes executables beyond the old EXT15
deny-list, and a name deny-list could be bypassed by renaming a tool. Packing
and archive verification now reject every `.exe` under `app/` except the exact
required Studio apphost. The Windows x64 selftest checks packing refusal for
Yosys, CIRCT, slang-server, firtool, Verible formatter and a renamed worker;
it also rejects independently modified ZIPs containing CIRCT, slang-server
and the renamed worker even after the outer SHA sidecar is recomputed.
At that checkpoint, `dotnet run --project
tests/CircuitWeave.Studio.EXT15.Release -c Release -- selftest` passed 31
assertions; the current metadata-bound additions are recorded below. A first invocation without the `selftest` argument only printed the
CLI usage and was not counted as a test run. No actual EDA executable was
started and no release archive was rebuilt; this closes the Windows `.exe`
bundling path, not native DLL provenance/loading, renamed extensionless payloads,
general archive resource-race review or release qualification. Independent
review found the policy and archive-path coverage consistent with the stated
`.exe` guarantee; it does not establish that no runnable code of any kind is
bundled.

## 2026-11-15 bounded metadata reads

Package verification caps `.sha256` sidecars at 4 KiB during strict-UTF8
streaming reads and release manifests at 16 MiB during bounded decompression
before JSON parsing, in addition to the central-directory length check. This
avoids relying only on a prior replaceable sidecar `Length` check or a ZIP
central-directory size. EXT15 selftest covers oversized files and a growing
bounded input stream. This limits metadata allocation/parse pressure; archive
authenticity, signing, provenance and general ZIP expansion/race qualification
remain separate release gates.

Current workspace packaging refresh (2026-11-17):
`dotnet run --project tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj -c Release --no-restore -- selftest`
passed the offline archive, deny-list and install/uninstall security selftests.
It includes explicit Yosys/CIRCT/slang-server/firtool/Verible and renamed-worker
bundle refusals, ZIP/path/hash negatives, and preservation of unknown installed
user data. The test reports GUI smoke `NOT RUN`; no EDA process was started and
no release archive was published. Current `Test-Path .github` is false and a
hidden repository scan found no workflow YAML, so CI is `NotRun` in this
checkout. `eng/build-winui.ps1` static Release/apphost gate was not run in this
refresh; the prior policy refusal of the unsigned SDK preflight remains the
recorded host limitation. This local EXT15 test is not release qualification,
package signing, clean-image validation, SBOM/license review or CI evidence.

Fresh local EXT15 rerun (2026-11-17): `dotnet run --project tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj -c Release --no-restore -- selftest` exited 0 with 34 PASS assertions covering deterministic ZIP output, metadata/asset corruption and size bounds, ZIP traversal, denied silent executable bundling, SDK refusal and install/uninstall preservation boundaries. GUI smoke remained explicitly `NOT RUN`; this is not release qualification, signing, CI, clean-image or ARM64 evidence.
