# CircuitWeave Studio

CircuitWeave Studio is a Windows-native, read-only-first workbench for inspecting hardware publications from [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave). It opens graph, source, HDL, waveform and report artifacts through `StudioWorkspaceLoader`. Hardware compilation and publication belong to Core. Software provenance belongs to [HardwareBridge](https://github.com/yuriyyak23/HybridCPU-Compilers). Golden ISE is an external reference. Independent verification and physical signoff require their own evidence and authority.

Start with [current status and verification](docs/current/STATUS.md), [publication compatibility](docs/architecture/FORMATS_AND_EVIDENCE.md) and [provider capabilities](docs/architecture/PROVIDERS.md). TraceWeave-Studio is a separate debugger workbench. Studio's traces are published observations.

## Build and launch

Install the exact stable .NET SDK **11.0.100** from [global.json](global.json). Roll-forward and prerelease are disabled. The portable solution contains the .NET 11 libraries and smoke projects. UIv2 targets Windows x64 and uses Microsoft.UI.Reactor **0.1.0-preview.18** and Windows App SDK **2.7.0**. The [desktop project](src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj) targets Windows SDK 22621, declares supported OS platform 19041, and configures unpackaged `win-x64` with Windows App SDK self-contained. The project declares ARM64 as a platform label. The checked configuration uses x64 for both the target and runtime.

From the repository root, for portable smoke:

```sh
dotnet restore CircuitWeave.Studio.Core.slnx
dotnet build CircuitWeave.Studio.Core.slnx --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release
```

On Windows x64 with compatible WinUI build tooling:

```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx --no-restore -c Release -p:Platform=x64
```

From CMD at the repository root, replace the placeholders with your selected directories:

```cmd
Run-CircuitWeave-Studio.cmd
Run-CircuitWeave-Studio.cmd --project "<absolute publication path>\studio.project.json" --external-tools-profile "<absolute profile path>\external-tools.local.json"
```

The launcher uses Debug/x64 and forwards arguments to `CircuitWeave.Studio.UIv2.Program`. It checks `dotnet` on PATH and falls back to Program Files. In Visual Studio, open [the UIv2 solution](CircuitWeave.Studio.UIv2.slnx) and select UIv2. The tracked [shared launch profile](CircuitWeave.Studio.slnLaunch) names UIv2. The same-name main solution and legacy WinUI-only solution still contain a stale project reference. See [solution checks](docs/current/STATUS.md#verification). The project profile `HybridCPU Studio examples` targets the checked-in sample. The default starts without an open publication. Recent publications are selectable in the UI. See [selection and admission](docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md) for supported file formats and profile precedence. See [verification](docs/current/STATUS.md#verification) for build, native launch and installer evidence.

## Open a sample or a producer publication

- [HybridCPU examples](samples/HybridCPU/README.md) use a tracked structural graph, handwritten RTL, a demonstration waveform and report fixtures. Open [the sample workspace](samples/HybridCPU/HybridCPU.cwsolution) or its [publication](samples/HybridCPU/studio.project.json).
- [Pinned Golden AddWord](docs/architecture/REAL_HYBRIDCPU_STARTUP.md) uses `Run-HybridCpu-AddWord.cmd` for an explicit Core publication before opening UIv2. That bounded source-derived candidate has its own scope.
- Available actions depend on an admitted input, the installed and pinned tool profile, and per-tool approval. Built-in graph layout and bounded VCD reading work without these actions. Stage 8 reads published report previews and has explicit, unqualified WSL experiments for Yosys, boardless nextpnr, SKY130 HD mapping, OpenROAD routing/export and standalone OpenSTA. See [the provider matrix](docs/architecture/PROVIDERS.md) for the exact scope.

## Documentation

- [Краткий отчёт HardwareBridge и Studio](docs/current/HARDWAREBRIDGE_STUDIO_PROGRESS.md)

- [Whitebook](docs/whitebook/README.md) and [implementation dependencies](docs/architecture/INTERFACES.md)
- [Roadmap and history](docs/roadmap/README.md), [open owner tasks](docs/current/BLOCKERS.md) and [architecture decisions](docs/adr/README.md)
- [External tool setup](docs/architecture/EXTERNAL_TOOL_SETUP.md), [security model](docs/architecture/SECURITY_AND_UI.md) and [source/license policy](docs/sources/README.md)
- [Contributing](CONTRIBUTING.md) and [GPL-3.0 license](LICENSE)

### Local C# hardware source draft export

See [Hardware Source Export draft](docs/implementation/HARDWARE_SOURCE_EXPORT_DRAFT.md). This passive local authoring workflow is not compiler admission or producer evidence.
