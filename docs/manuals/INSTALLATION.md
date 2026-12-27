# Installation and setup

This guide starts from a source checkout. UIv2 is a Windows x64 desktop application; the portable Core libraries can be built separately. Opening Studio and inspecting a publication does not require installing the complete EDA catalog or starting WSL. Tool actions and C# HLS capture have additional, separate prerequisites.

## 1. Plan the machine

| Component | Requirement / purpose |
|---|---|
| Windows | Windows x64; UIv2 targets Windows SDK 10.0.22621.0 and declares minimum platform 10.0.19041.0. Use Windows 11 for the installer workflow documented below. |
| .NET SDK | Exact stable **11.0.101**; [global.json](../../global.json) disables roll-forward and prerelease. Install an SDK, not only a runtime. |
| Development tools | Git, Visual Studio with WinUI/Windows desktop build tooling and the matching Windows SDK; access to NuGet for restore. |
| Python | Python 3.12+ for the external-tools installer on each OS where it is run. Git is needed for source profiles. |
| WSL 2 | Needed for the documented WSL-based physical experiments, not for passive UI or every native provider. Virtualization and the Windows WSL components must be available. |
| Disk and network | Budget **approximately 20 GB for a broad external-tool installation** as a planning estimate, plus room for Windows, WSL virtual disk, downloads, extraction, build outputs and project artifacts. Actual usage varies by profile, platform, optional tools and retained caches; 20 GB is not a verified minimum or download size. Full installation needs internet access. |

Windows and WSL have separate filesystems, installations and tool identities. A Windows executable inventory does not automatically configure a Linux provider. See [the provider matrix](../architecture/PROVIDERS.md) for individual capability and isolation requirements.

## 2. Get the source and verify the SDK

In PowerShell:

```powershell
git clone https://github.com/yuriyyak23/CircuitWeave.Studio.git
cd CircuitWeave.Studio
dotnet --list-sdks
dotnet --version
```

Run the last command from the repository root so `global.json` applies. It must resolve to 11.0.101. Install the pinned SDK and reopen the terminal if it is absent; changing the pin locally does not establish a tested configuration. See [Microsoft .NET downloads](https://dotnet.microsoft.com/download).

## 3. Restore, build and start Studio

On Windows x64, from the repository root:

```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx -p:Platform=x64
dotnet build CircuitWeave.Studio.UIv2.slnx --no-restore -c Release -p:Platform=x64
.\Run-CircuitWeave-Studio.cmd
```

The launcher itself builds/runs **Debug** UIv2 for win-x64, regardless of the preceding Release build. Alternatively open `CircuitWeave.Studio.UIv2.slnx` in Visual Studio and select UIv2 and x64. On startup without arguments, Studio opens without a publication; use the workbench to open one. For a first inspection, open [the synthetic sample](../../samples/HybridCPU/HybridCPU.cwsolution). Its handwritten RTL and demonstration data are not proof of a Core-generated design.

The launcher accepts absolute paths, for example:

```powershell
.\Run-CircuitWeave-Studio.cmd --project "C:\work\publication\studio.project.json"
.\Run-CircuitWeave-Studio.cmd --project "C:\work\project.cwsolution" --external-tools-profile "C:\work\external-tools.local.json"
```

Opening a publication is passive. For portable development without WinUI, see the Core solution commands in the [root README](../../README.md).

## 4. Set up WSL 2 for Linux experiments

In an **elevated Windows PowerShell** where WSL is not already installed:

```powershell
wsl --install -d Ubuntu
```

Restart Windows if prompted, finish the Linux account setup and open a new PowerShell window. On an existing installation, inspect its state rather than creating another distro unnecessarily:

```powershell
wsl --status
wsl --list --verbose
```

The intended Ubuntu distribution must report version 2. If an existing selected distribution is version 1, back it up and use `wsl --set-version <distribution-name> 2` after reviewing [Microsoft's WSL installation guide](https://learn.microsoft.com/windows/wsl/install). WSL installation may require administrator access, virtualization in firmware and a reboot. Check free space both on the Windows drive hosting the WSL virtual disk and inside Linux:

```powershell
wsl -d Ubuntu -- df -h
wsl -d Ubuntu -- uname -m
```

Replace `Ubuntu` with the exact name shown by `wsl --list --verbose`. Hardware architecture and available binary packages affect which installer profiles are usable. Stage 8 actions additionally require a compatible pinned WSL tool/runtime closure, non-root identity, bubblewrap, cgroup v2, private staging and action-specific collateral. Merely installing Ubuntu or seeing a version response does not satisfy those gates. See [WSL experiments and prerequisites](../architecture/PROVIDERS.md#stage-8-wsl-experiments).

## 5. Install the external tools

Start with the [installer README](../../CircuitWeave_External_Tools_Install/README.md): it is the authoritative description of profiles, platform support, package pins and limitations. Review the plan before authorizing downloads. In Windows PowerShell, at the repository root:

```powershell
python --version
.\CircuitWeave_External_Tools_Install\scripts\Install-Windows.ps1 -Profile all
# Explicit download and installation of the core profile:
.\CircuitWeave_External_Tools_Install\scripts\Install-Windows.ps1 -Profile core -Install
.\CircuitWeave_External_Tools_Install\scripts\Verify-Windows.ps1
# Optional: actually run version probes
.\CircuitWeave_External_Tools_Install\scripts\Verify-Windows.ps1 -Probe
```

Use `-Profile ip -Install`, `-Profile viewers -Install`, or `-Profile all -Install` only when needed. The full profile also processes additional catalog entries; some are manual, bundled, platform-dependent or source-only. In particular, a source checkout is not an installed viewer. Optional source builds require additional Rust/Flutter and build prerequisites. The default Windows destination for a checkout is the sibling `CircuitWeave ExTool` directory; use the installer's `-Destination` for another location.

For a separate Linux/WSL installation, enter the installer directory **inside the WSL shell** and use a Linux destination with enough space:

```bash
python3 --version
./scripts/install-linux.sh all
./scripts/install-linux.sh core --dest "$HOME/circuitweave-tools" --execute
./scripts/verify-linux.sh --dest "$HOME/circuitweave-tools" --probe
```

For example, start Ubuntu and change to the checkout's installer directory first; if the checkout is on C:, it is normally accessible under `/mnt/c/`. Linux paths above are examples, not the Windows installation destination. Check the [installer README](../../CircuitWeave_External_Tools_Install/README.md) and script help for supported options and platform assets. The plan runs without downloads; `-Install` / `--execute` opts in to network and disk changes. The installer does not register providers or approve EDA actions in Studio. OpenROAD, PDK collateral and other optional components must not be assumed installed by the core profile.

## 6. Configure and verify the local profile

On Windows, from the repository root:

```powershell
.\eng\external-tools\New-ExternalToolProfile.ps1
.\eng\external-tools\Test-ExternalToolProfile.ps1
```

Follow [External-tools setup](../architecture/EXTERNAL_TOOL_SETUP.md) for explicit output locations, nonstandard roots, required Windows and WSL runtime identities, and precedence. The local profile is machine-specific. In Tool Center inspect diagnostics and the profile selection, then use a supported action with its required scoped approval. An installation report is inventory; archive SHA-256 is not an executable pin, and neither constitutes permission to execute or proof that a particular design is valid. Regenerate affected pins after changing tools or dependencies.

A Core C# project capture and build additionally needs the appropriate producer, SDK and generator-route locks, trusted key and host-budget configuration; a generic WSL installation or EDA profile does not establish them. Follow [C# project to Core publication](../architecture/FILE_PUBLICATION_AND_LAUNCH.md#c-project-to-core-publication) and [open tasks](../current/BLOCKERS.md). Failed prerequisites must remain blocked; do not disable validation to make a test appear successful.

## 7. First-use checks and troubleshooting

1. Confirm `dotnet --version` in the checkout and build the UIv2 solution on Windows x64. Read restore/build errors before launching.
2. Launch without arguments, then follow the [Whole Intel 8080 CPU guide](../../samples/Actual8080/README.md) to inspect a retained workspace or obtain the exact current bundle. The default CPU opener requires the matching reviewed workspace and source pins; a clean checkout does not contain its newest expected directory. A usable workbench verifies neither an EDA tool nor C#-to-RTL production.
3. For tool setup, inspect the installer report, profile selection and Tool Center diagnostics. Probe only when intentionally requested. Consult the provider matrix for whether an action is currently supported.
4. For WSL actions, check the selected distribution, WSL version, free disk, tool/runtime and collateral pins, and the specific boundary requirements. Do not assume the Windows profile supplies them.
5. If a C# HLS request is blocked, inspect its missing capture, route, producer or budget prerequisites; use the current status and blockers rather than treating a local draft as generated RTL.
6. A physical experiment can report `CompletedUnqualified` / `Unmapped`: this is not target qualification, independent verification or signoff.

Related documentation: [launch and publication](../architecture/FILE_PUBLICATION_AND_LAUNCH.md), [formats and evidence](../architecture/FORMATS_AND_EVIDENCE.md), [security](../architecture/SECURITY_AND_UI.md), [status](../current/STATUS.md), and [installer integration boundaries](../../CircuitWeave_External_Tools_Install/docs/INTEGRATION_BOUNDARIES.md).
