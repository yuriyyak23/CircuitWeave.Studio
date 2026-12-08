# EXT15 — offline Windows release candidate

## Build and package

**V2-CI-02:** the original packaging sources were absent from tracked history; this is a contract reimplementation, not a byte-for-byte recovery. The legacy WinUI project was removed in `a05a091196af21a69510dfdf1f1b87f15a571f12`. The default target remains WinUI and refuses if missing. UIv2 is an explicitly selected unsigned candidate only, not a D-008 release/default migration.


[Build-EXT15.ps1](../../eng/packaging/Build-EXT15.ps1) publishes the current
`CircuitWeave.Studio.WinUI` target as unpackaged, self-contained `win-x64`.
It requires an absolute path to `dotnet.exe`, SDK `11.0.100`, restored
dependencies, and a Release build of the EXT15 console project. From the
repository root, with `$dotnet` set to the selected SDK executable:

~~~powershell
& $dotnet restore src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -r win-x64 -p:Platform=x64 -p:PlatformTarget=x64 -p:SelfContained=true
& $dotnet build tests/CircuitWeave.Studio.EXT15.Release -c Release
pwsh -File eng/packaging/Build-EXT15.ps1 -DotnetPath $dotnet -Version 0.1.0 -OutputDirectory artifacts/EXT15
~~~

For the current UIv2 tree, explicitly select the candidate target (Windows x64, pinned SDK):

~~~powershell
& $dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -r win-x64 -p:Platform=x64 -p:PlatformTarget=x64 -p:SelfContained=true
& $dotnet build tests/CircuitWeave.Studio.EXT15.Release -c Release
pwsh -File eng/packaging/Build-EXT15.ps1 -DotnetPath $dotnet -Version 0.1.0 -OutputDirectory artifacts/EXT15 -Target UIv2
~~~

The script publishes with `--no-restore`, then packs and verifies the
candidate. The ZIP includes the app payload, GPLv3 license, notice, SPDX
inventory, and manifest pins for each asset. An adjacent SHA-256 sidecar
covers the entire ZIP. Ordering and timestamps are normalized for a fixed
publish tree. License fields marked `NOASSERTION` require review.

## Package policy

- The manifest requires explicit launch and reports
  `OptionalTools=UnavailableNotBundled` and `NetworkUpdatesEnabled=false`.
- Pack, Verify and installed verification require the selected root apphost
  to be a native x64 PE executable. Additional `.exe` files and other non-DLL
  PE executables are refused regardless of extension. CLR entry points in
  other PE images are also refused even if the DLL flag is set.
- For the explicit UIv2 candidate only, the root
  `app/CircuitWeave.Studio.UIv2.dll` is mandatory. The exact assembly simple
  name and static IL `CircuitWeave.Studio.UIv2.Program.Main` entry point,
  x64 PE32+, Windows GUI subsystem, IL-only CLR flags and bounded metadata
  are checked with PEReader without loading or running code. A 64 MiB image
  and 16 MiB metadata ceiling applies to this entry. No blanket extension
  exception or legacy target fallback. The ZIP verifier spools only PE
  entries one at a time to delete-on-close temporary files under the existing
  1 GiB entry/4 GiB aggregate bounds; adequate local temporary disk space
  is required. This is classification, not binary authenticity or malware
  analysis. Other libraries' provenance, dependencies and licensing remain
  separate review gates.
- Verify checks safe ZIP paths, duplicates, symlinks, size limits and hashes.
  It bounds sidecar reads at 4 KiB, the release manifest at 16 MiB, individual
  ZIP entries at 1 GiB and aggregate expanded entries at 4 GiB.
- Install verifies the archive and extracts to
  `%LOCALAPPDATA%/CircuitWeaveStudio/Versions/VERSION` without overwriting
  an existing version. Uninstall checks the installed manifest pin and
  refuses edited assets or unknown files and directories. An explicit
  `launch-smoke` command checks four seconds of WinUI process survival.
- The ZIP and sidecar are unsigned. Authenticity depends on independent
  distribution and signature verification. The PE check addresses Windows
  executable images under `app/` and does not classify arbitrary scripts.

## Validation

~~~powershell
dotnet run --project tests/CircuitWeave.Studio.EXT15.Release -c Release -- selftest
~~~

The Windows selftest exercises deterministic packaging, malformed metadata,
tampering, traversal, executable refusal with consistent manifest pins,
ordinary and extensionless DLL acceptance, and per-user installation and
uninstallation. Local Release selftest on 2026-11-17 passed. The fixture
uses Windows PE files as data and reports GUI smoke as `NotRun`.

The [Windows validation workflow](../../.github/workflows/external-tools-gates.yml)
defines the selftest and static apphost checks. SDK setup and NuGet restore
can use the network. Hosted execution is unconfirmed. Open release checks
include signing, runtime dependency closure, SBOM and license review,
clean-image first launch, ARM64 and native accessibility.

## Restored contract and limitations

The ZIP uses `app/`, `LICENSE`, `NOTICE.txt`, `sbom.spdx.json`, and `release-manifest.json` (`cwstudio.release/v1`). Every non-manifest asset is pinned by exact size and SHA-256; the SPDX file inventory covers the other payloads (not itself or the manifest), with `NOASSERTION` license fields. The adjacent archive sidecar covers the full ZIP; install records a separate `release-manifest.sha256`. Neither pin authenticates the publisher. Existing legacy archives have not been compared for wire compatibility because no original ZIP or source was recovered; do not silently repin them. Installation and packaging stage in new sibling directories, refuse pre-existing output and verify before committing. Uninstall validates exact file/directory sets and pins before removing only named payloads; on an I/O failure, remaining material is retained and failure is reported. The design assumes a trusted local parent directory and no hostile same-user concurrent modifications; path/reparse checks do not prove OS isolation or race-free deletion. Install/uninstall and launch remain explicit actions; no GUI is launched by CI. A real package publish job validates only an unsigned UIv2 candidate; complete licensing, dependency provenance, signing, native clean-host installation and D-008 remain owner gates.

## Managed entry regression (V2-CI-02 / A-05)

The observed [master candidate job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47591690061/job/145899312595) refused `app/CircuitWeave.Studio.UIv2.dll` as an EDA executable. The repaired classifier distinguishes the native apphost from its exact managed entry assembly. Selftest builds a minimal x64 WinExe PE fixture with the expected assembly/entry identity (never executes it), checks mandatory presence, pack/verify/install/uninstall and refusal of native substitution, other managed executables, DLL-bit mutation, wrong assembly identity, missing entry, corrupt metadata, truncated/non-PE input and repinned hostile archives/installed files. The real publish job separately prints observed entry PE/CLR facts and exact SHA/size, plus verified archive SHA/size. Fixture acceptance is not evidence of actual publish success. No changes to archive schema, D-008, legacy release availability, signing or native QA. Changed-head results NotRun at commit.

## Explicit candidate payload selection (V2-CI-03 / CI-02 dependency)

The first #130 [candidate job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47593934252/job/145906437294) passed actual managed entry classification and refused `RestartAgent.exe`. Upstream [AppInstance::Restart](https://github.com/microsoft/WindowsAppSDK/blob/e65504d2e1f85b23cbd157a2090a7013de2f1631/dev/AppLifecycle/AppInstance.cpp#L372-L419) uses this helper; [Foundation runtime copy](https://github.com/microsoft/WindowsAppSDK/blob/e65504d2e1f85b23cbd157a2090a7013de2f1631/BuildAll.ps1#L570-L584) identifies the package path. These source references do not authenticate the restored 2.7.0 bytes. The explicit UIv2 unsigned candidate does not claim AppInstance.Restart support. `Build-EXT15.ps1` invokes `Select-EXT15UiV2Payload.ps1` only for UIv2 staging: the optional root helper is removed only after matching length/SHA to a listed allowed asset in exactly one resolved SDK package identity for the pinned win-x64 target. Refuse missing/ambiguous/mismatched provenance; record exact observed package/version/asset/hash/size. No other file or restored cache is removed. Direct Pack still refuses any extra executable including RestartAgent.exe. Selector tests use synthetic inventory/bytes to verify refusal/no removal and exact positive selection, not runtime authenticity. Real candidate publish and clean-host native runtime closure are separate; no claim that removing the helper is safe for an application using the restart API. No change to legacy WinUI default or archive schema.

## Optional runtime crash-dump helper (V2-CI-02 / CW-A08)

The actual [combined-master candidate job](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47958578523/job/147114879048) omitted the restored WindowsAppSDK restart helper, then refused `app/createdump.exe`. The unsigned UIv2 candidate does not claim runtime crash-dump collection. The selector now attempts to omit only the root optional `createdump.exe` after joining the single restored .NET 11 Windows win-x64 target's exact `Microsoft.NETCore.App.Runtime.win-x64` download dependency (closed exact version range), the runtime pack's native `RuntimeList.xml` asset and one restored cache file to the staged SHA-256 and length. Missing, mismatched, ambiguous or unsupported inventory fails closed; do not fall back to arbitrary cache/SDK versions or delete by filename alone. The real SDK inventory shape and actual publish success must be confirmed by the existing candidate job. Selector fixtures exercise the declared restore shape and negative cases; they do not prove package authenticity, runtime closure or successful installation. Direct Pack/Verify/Install executable denial remains unchanged, including additional or nested createdump files. No archive-schema, release-default, signing, crash-dump support or clean-host native acceptance claim. This is a separate F0 packaging task, not D2 failure or P/E/Q activation.
