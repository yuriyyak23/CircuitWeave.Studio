# CircuitWeave Studio

CircuitWeave Studio is a Windows x64 workbench for authoring C# hardware source drafts, requesting a bounded hardware build from [CircuitWeave Core](https://github.com/yuriyyak23/CircuitWeave), and inspecting the resulting publications. The supported desktop entry point is UIv2. Core owns hardware admission, HWIR, RTL generation and publication. [HardwareBridge](https://github.com/yuriyyak23/HybridCPU-Compilers) supplies compiler provenance where the input route requires it. [HybridCPU-v2](https://github.com/yuriyyak23/HybridCPU-v2) provides the Golden ISE reference for specific scenarios.

UIv2 opens publications through `StudioWorkspaceLoader`. The admitted snapshot supplies the C# Sources, HWIR, SystemVerilog, waveform and report views. Source, HWIR and RTL navigation uses exact endpoints when the publisher supplies them and the loader validates them. Hardware output retains its declared scope. Independent verification, target qualification and physical signoff each require evidence specific to that claim.

## Build and launch

Install the exact stable .NET SDK **11.0.100** from [global.json](global.json). The SDK pin disables roll-forward and prerelease. UIv2 targets `net11.0-windows10.0.22621.0` with a declared minimum platform version of `10.0.19041.0`. It uses Microsoft.UI.Reactor **0.1.0-preview.18** and Windows App SDK **2.7.0** in an unpackaged `win-x64` configuration with the Windows App SDK self-contained.

From the repository root, build and exercise the portable libraries with the [Core solution](CircuitWeave.Studio.Core.slnx):

```sh
dotnet restore CircuitWeave.Studio.Core.slnx
dotnet build CircuitWeave.Studio.Core.slnx --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release
```

On Windows x64, use the [UIv2 solution](CircuitWeave.Studio.UIv2.slnx) with WinUI build tooling. In Visual Studio, select the UIv2 startup project and x64 configuration.

```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx -p:Platform=x64
dotnet build CircuitWeave.Studio.UIv2.slnx --no-restore -c Release -p:Platform=x64
```

From CMD at the repository root, use [the launcher](Run-CircuitWeave-Studio.cmd). Substitute absolute paths for the example paths.

```cmd
Run-CircuitWeave-Studio.cmd
Run-CircuitWeave-Studio.cmd --project "C:\work\publication\studio.project.json"
Run-CircuitWeave-Studio.cmd --project "C:\work\project.cwsolution" --external-tools-profile "C:\work\external-tools.local.json"
```

The launcher uses Debug/x64 and forwards arguments to UIv2. With no project argument the workbench opens without a publication. Open a publication or Studio solution from the workbench, or explicitly select a recent entry. The optional tool profile establishes local settings. External actions require their own prerequisites and approval. See [publication and launch](docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md) and [external tool setup](docs/architecture/EXTERNAL_TOOL_SETUP.md).

## Workflows

| Workflow | Entry and scope |
|---|---|
| Inspect a sample | Open [HybridCPU.cwsolution](samples/HybridCPU/HybridCPU.cwsolution) to restore the sample tabs and C# input reference, or open its [publication manifest](samples/HybridCPU/studio.project.json) directly. This is a synthetic example with a structural graph, handwritten RTL, a demonstration VCD and report fixtures. |
| Browse C# Sources | The read-only source workspace provides project and symbol views, a resizable outline, document tabs, literal search and line navigation. Published source identity and mappings stay attached to their admitted snapshot. Local inputs and draft files carry the corresponding local scope. |
| Export a local C# draft | Use **File → Import C# Solution / Project (draft)** or **Project → Export Hardware Sources (draft)** to select local inputs and export a bounded source set to a separate directory. The draft has `ExplicitFilesOnly` scope. It carries advisory dependency observations and its own manifest. |
| Request Core C# HLS | In the same wizard, **Build from Core request** accepts a versioned request and **Capture project and build Core C# HLS** evaluates a supported selected `.csproj` with configured pinned runtimes. Project capture, a required generator route and producer execution use scoped one-use approvals. The versioned context supplies semantic roots, hardware intent and companions. On successful production, UIv2 admits the publication through the ordinary loader. Prepared-capture inspection and a fresh wizard replay have separate acceptance records. |
| Inspect RTL and prepare Physical Design | The read-only SystemVerilog workspace provides a lexical marker explorer and paged preview. An eligible module marker can send an editable top hint to Physical Design. The handoff checks the active session and exact RTL artifact identity. The hint is lexical, and synthesis remains a separate explicit action. |
| Run a Physical Design experiment | Supported pinned WSL profiles expose bounded Yosys, boardless nextpnr, SKY130 HD mapping and OpenROAD/OpenSTA experiments. Active operations display indeterminate progress with artifact and top context and offer cancellation when available. Cleanup may continue after cancellation is requested. Sample output is `CompletedUnqualified` / `Unmapped`. A project-qualified physical result requires a publication-bound top and target, constraints and libraries, physical lineage and independent checks appropriate to the claim. |
| Open a source-derived Golden subset | [Pinned Golden AddWord](docs/architecture/REAL_HYBRIDCPU_STARTUP.md) invokes Core through `Run-HybridCpu-AddWord.cmd` and opens its bounded HWIR candidate. The fixed Intel 8080 ADD action in the wizard is another HWIR-only candidate route with separate acceptance. |

See the [C# HLS implementation and replay record](docs/implementation/GENERAL_CSHARP_HLS_IMPORT_2026-11-28.md), the [artifact and evidence matrix](docs/architecture/FORMATS_AND_EVIDENCE.md) and the [provider matrix](docs/architecture/PROVIDERS.md) for exact scope and prerequisites.

## Evidence and documentation

Large logs, proofs, captured inputs and tool outputs may be retained outside Git because of their size. The checked-in notes and retained fixtures record the applicable scope, revisions, input and artifact digests, commands and outcomes where available. A documented result with unavailable bytes is a recorded observation. Reproduce it or obtain the pinned artifacts before claiming independent replay. A candidate publication, a tool experiment, a Windows UI check and independent verification each cover different acceptance criteria.

- [Current status and verification](docs/current/STATUS.md) and [open owner tasks](docs/current/BLOCKERS.md)
- [Whitebook](docs/whitebook/README.md), [project interfaces](docs/architecture/INTERFACES.md) and [security model](docs/architecture/SECURITY_AND_UI.md)
- [Studio and Core refactoring roadmap](docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md), [roadmap index](docs/roadmap/README.md) and [architecture decisions](docs/adr/README.md)
- [Source and license policy](docs/sources/README.md), [contributing](CONTRIBUTING.md) and [GPL-3.0 license](LICENSE)
