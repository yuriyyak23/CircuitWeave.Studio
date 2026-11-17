# External references, versions and provenance (2026-11-10)

## Source architecture

- [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave) — separate owner of portable HWIR, Bindings Manifest, backend and verification.
- [HybridCPU-v2 Golden CloseToHSL](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL) — initial frozen semantic reference; not copied or modified.
- [Microsoft.UI.Reactor](https://github.com/microsoft/microsoft-ui-reactor) — experimental WinUI C# UI framework, pinned `0.1.0-preview.16` based on [NuGet release](https://www.nuget.org/packages/Microsoft.UI.Reactor/0.1.0-preview.16). Its APIs are preview and may change.
- [Reactor Getting Started](https://microsoft.github.io/microsoft-ui-reactor/0.1.0-preview.16/getting-started/) — verified `ReactorApp.Run`, `Component.Render`, `UseState`, `VStack`, `HStack`.
- [Windows App SDK WinUI templates](https://github.com/microsoft/WindowsAppSDK/blob/main/dev/Templates/Dotnet/README.md) — .NET 11 Windows project option; SDK target and supported runtime are distinct.
- [.NET 11 downloads](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) — at time of documentation, RC3 was publicly available; repo intentionally uses existing Golden RC2 pin until compatibility testing.

## Visualization ecosystem

- [Graphviz](https://graphviz.org/)
- [Yosys](https://github.com/YosysHQ/yosys)
- [netlistsvg](https://github.com/nturley/netlistsvg)
- [DigitalJS](https://github.com/tilk/digitaljs)
- [WaveDrom](https://github.com/wavedrom/wavedrom)
- [Surfer](https://surfer-project.org/)
- [GTKWave](https://github.com/gtkwave/gtkwave)
- [OpenROAD](https://openroad.readthedocs.io/)

No external tool code or proprietary IP is vendored in this scaffold. Before distribution, qualify executable provenance, dependency licenses, Windows App SDK runtime packaging, expected input formats and CLI behaviour. Repo license is GPL-3.0. Microsoft.UI.Reactor's own license and transitive license obligations must be included in production NOTICE; a package reference does not change the repo license.

## What has not been verified

No CircuitWeave RTL codegen, actual Golden CPU equivalence, simulation/FST, Graphviz invocation or Windows installer certification is claimed here. UI compile CI and cross-platform smoke are separate from runtime UI launch.

- [Windows App SDK 2.2.0](https://www.nuget.org/packages/Microsoft.WindowsAppSDK/2.2.0) — full metapackage pinned for the initial unpackaged self-contained WinUI host (runtime dependency paired with WinUI subpackage 2.2.1).
