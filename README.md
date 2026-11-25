# CircuitWeave Studio

**Declarative Hardware Visualization · .NET 11 / WinUI 3 / Microsoft.UI.Reactor**

CircuitWeave Studio is a **separate, Windows-native, read-only-first visualization application** for graph, HDL, waveform and verification artifacts created by [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave), including intended HybridCPU-v2 composition.

> **Current status: active UIv2 publication workbench, not a hardware compiler, RTL simulator, or signoff authority.** It admits immutable Core publications through `StudioWorkspaceLoader`, exposes bounded read-only stage views, and has explicit pinned Graphviz, Verible, Icarus compile-only, and GTKWave actions behind their per-tool host gates. RTL/physical evidence remains unqualified unless a separate producer and verifier contract establishes it; Stage 8 physical execution is not connected.

## Architecture

```mermaid
flowchart LR
  G[Golden HybridCPU-v2] --> C[CircuitWeave frontend / HWIR / CIRCT / verification]
  C --> A[Versioned immutable artifacts: HWIR / RTL / source map / VCD / evidence]
  A --> I[Studio.Integration]
  I --> M[Studio.Model / Contracts]
  M --> P[Studio.Presentation]
  P --> W[WinUI 3 + Microsoft.UI.Reactor]
  M --> E[Studio.Export: DOT / optional pinned Graphviz layout]
  A --> T[Studio.Traces: VCD catalog]
  T --> P
  E --> X[Explicit pinned Graphviz layout / future netlistsvg and external viewers]
```

**Semantics owners:** Hardware Attributes communicate intent; Hardware Bindings establish precise matching; HwComponent builds hardware structure (CircuitWeave); Studio's Reactor Component.Render builds UI only. Studio is **not** an authority to promote proposed/blocked hardware to verified.

## Solution structure

| Project | Description | Runtime |
|---|---|---|
| `CircuitWeave.Studio.Contracts` | Versioned project/graph/source/evidence DTOs, interfaces | net11.0 |
| `CircuitWeave.Studio.Model` | Structural validation, read-only readers, workspace locator, conceptual demo | net11.0 |
| `CircuitWeave.Studio.Export` | Implemented deterministic DOT export; future process providers | net11.0 |
| `CircuitWeave.Studio.Integration` | Read-only `hwir/v0.1` projection and versioned compiler bridge | net11.0 |
| `CircuitWeave.Studio.Traces` | VCD signal declaration catalog; retire trace contracts | net11.0 |
| `CircuitWeave.Studio.Presentation` | UI-independent workspace/panel state | net11.0 |
| `CircuitWeave.Studio.UIv2` | Current Microsoft.UI.Reactor WinUI 3 workbench | net11.0-windows |
| `CircuitWeave.Studio.Smoke` | Cross-platform model/export/import/trace tests | net11.0 |

## Toolchain and build

`global.json` pins .NET SDK `11.0.100` exactly with roll-forward disabled, matching the Studio release candidate gate. The producer has its own SDK requirements. Reactor and Windows App SDK versions are pinned in the WinUI csproj; validate package updates in Windows CI.

**Linux/macOS (core only):**
```bash
dotnet restore CircuitWeave.Studio.Core.slnx
dotnet build CircuitWeave.Studio.Core.slnx --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release
```

**Windows x64 (complete solution):**
```powershell
dotnet restore CircuitWeave.Studio.Core.slnx
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -p:Platform=x64
dotnet build CircuitWeave.Studio.Core.slnx --no-restore -c Release
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj --no-restore -c Release -p:Platform=x64
dotnet run --project src/CircuitWeave.Studio.UIv2 -p:Platform=x64
```

**Supported Windows launcher (from the repository root):**
```cmd
Run-CircuitWeave-Studio.cmd
Run-CircuitWeave-Studio.cmd --project "C:\path with spaces\studio.project.json"
```

The launcher starts UIv2 and forwards arguments unchanged. `--project` accepts an absolute publication path; quote paths containing spaces. The project is unpackaged and configured as `WindowsAppSDKSelfContained=true` for `win-x64`; installer validation remains pending. A clean-source snapshot launch is recorded in the [UIv2 launch checkpoint](docs/implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md). CI compile remains distinct from real UI launch testing.

The tracked `CircuitWeave.Studio.slnLaunch` profile starts UIv2 with an empty workspace. Project launch profiles in `src/CircuitWeave.Studio.UIv2/Properties/launchSettings.json` provide the same default and a `HybridCPU Studio examples` profile that opens the tracked sample through an absolute `$(ProjectDir)` path. Use the root CMD `--project` form for a Core publication.

## Documentation

- [Whitebook — 20 chapters](docs/whitebook/README.md)
- [Roadmap P0–P10](docs/roadmap/README.md)
- [Architecture Decision Records](docs/adr/README.md)
- [Subsystems and interface matrix](docs/architecture/INTERFACES.md)
- [Formats and trust policy](docs/architecture/FORMATS_AND_EVIDENCE.md)
- [Visualization tool/provider integration](docs/architecture/PROVIDERS.md)
- [UI architecture and threat model](docs/architecture/SECURITY_AND_UI.md)
- [HybridCPU conceptual data](samples/HybridCPU/README.md)
- [Sources and license policy](docs/sources/README.md)

## Non-claims

- No SystemVerilog is generated by Studio.
- SVG, VCD or an exit code never proves Golden↔RTL equivalence.
- `hwir/v0.1` inspector is structural and always returns `StructuralOnly`.
- VCD reader now extracts a **bounded scalar/vector transition subset** (timestamps, 0/1/X/Z). FST, large-scale waveform indexing and RTL verification are not implemented.
- Graphviz has an explicit pinned layout action on the admitted HWIR snapshot; its SVG is visualization only, never evidence. The deterministic built-in layout remains available without Graphviz.
- Verible lint/format on admitted RTL and Icarus compile-only are separate explicit pinned actions. Icarus does not invoke `vvp`; these actions do not establish RTL correctness or equivalence.
- GTKWave is a separate one-use VCD viewer handoff; the embedded bounded VCD reader remains available.
- Slang/Yosys source actions remain blocked pending the isolation gate. Yosys version inspection does not admit source execution.
- OpenROAD/OpenSTA/nextpnr/Magic/Netgen remain published-report-only; Studio has no Stage 8 execution or physical signoff route. `netlistsvg`, Surfer and WebView2 providers remain planned.
- No arbitrary uploaded .NET assembly or source code is executed by Studio.

## Design constraints

No Golden ISE modifications; no direct UI dependency in portable HWIR; no WinUI dependencies in portable Studio packages; no shell invocation from user-provided project metadata; evidence provenance must remain explicit. License: GPL-3.0, see [LICENSE](LICENSE).

## Open actual source-derived HybridCPU-v2 hardware (bounded AddWord)

The start screen no longer paints synthetic HybridCPU lanes as if they were compiled.
Once an existing `studio.project.json` is opened successfully, Studio remembers its
path for the next launch. CLI path `--project <path>` or positional path overrides
`CIRCUITWEAVE_STUDIO_PROJECT`, which overrides the most recent validated project.
No project guessing or filesystem search is performed.

To **compile the real pinned Golden AddWord AST subset into HWIR**, publish it through
CircuitWeave's existing Studio publisher, and immediately launch WinUI with the real
immutable snapshot, run the root Windows launcher:

```cmd
Run-HybridCpu-AddWord.cmd
Run-HybridCpu-AddWord.cmd "D:\\src\\CircuitWeave" "D:\\src\\HybridCPU-v2" "D:\\artifacts\\studio-addword"
```

The default assumes sibling local Git checkouts and a pinned Golden commit object.
The producer must include the `studio publish-addword` command from
[CircuitWeave PR #87](https://github.com/yuriyyak23/CircuitWeave/pull/87).
The launcher does **not** download unknown code, run Golden assemblies, execute EDA tools
or silently substitute demo files. A missing Golden checkout/commit, wrong source hash,
SDK or producer command fails explicitly. Details:
[real AddWord launch instructions](docs/architecture/REAL_HYBRIDCPU_STARTUP.md).

**Scope:** the resulting graph is actual source-derived **scalar AddWord candidate HWIR**,
not a complete synthesized HybridCPU-v2. Binding authorization, RTL/CIRCT emission,
clocked CPU execution, waveforms and independent verification remain **NOT RUN**.
Studio displays only published source/graph facts and does not manufacture SV or CPU state.

## Run the actual Windows application

The current desktop project is **`CircuitWeave.Studio.UIv2`**. Use Visual Studio 2026 with .NET 11 tooling, open `CircuitWeave.Studio.slnx` and choose the shared `CircuitWeave.Studio.slnLaunch` profile, or open `CircuitWeave.Studio.UIv2.slnx` and select UIv2 as startup project.

```cmd
Run-CircuitWeave-Studio.cmd
Run-CircuitWeave-Studio.cmd --project "C:\work with spaces\studio.project.json"
```

Pass an absolute publication, `.cwsolution` or `.cwproject` path. A quoted positional path is also accepted. To select a tools profile, add `--external-tools-profile "C:\absolute path\external-tools.local.json"`. The launcher forwards arguments to UIv2 and does not change PowerShell execution policy. Opening a publication validates it through the existing loader; inspecting artifacts does not run the compiler or external tools.

### Troubleshooting local launch

The launcher does not require a PowerShell execution policy change. The repository's `global.json` requests SDK `11.0.100` exactly. Check `dotnet --list-sdks` and use a Visual Studio 2026 version compatible with .NET 11. The launcher first uses `dotnet` on PATH and falls back to the standard Program Files installation.

## Producer snapshot and candidate trace integration

The restored Reactor UI can open immutable producer snapshots (read-only) from [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave). It displays validated *file integrity* and unqualified producer status, plus limited VCD timestamp/value transitions and source-tagged retire JSONL. `studio-build-state.json` is **not a signed or manifest-hashed evidence report**. No JSON, matching traces, candidate backend or displayed value upgrades the UI to `VerifiedEvidence`.

[Milestone details and acceptance limits](docs/architecture/PUBLISHER_CONSUMER_MILESTONE.md).
