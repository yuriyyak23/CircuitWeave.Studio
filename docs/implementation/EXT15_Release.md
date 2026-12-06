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
- Pack and Verify reject additional `.exe` files under `app/` and reject PE
  executable images without the DLL flag based on their headers, regardless
  of extension. The required Studio apphost must be an x64 PE executable.
  DLLs may pass this check. Their provenance, transitive dependencies and
  licensing require separate validation.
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
