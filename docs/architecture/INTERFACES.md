# Interface catalog and dependency rules

| Interface / type | Owner | Data direction | Status |
|---|---|---|---|
| `StudioGraphSnapshot`, `StudioProjectManifest` | Contracts | immutable serialization | Implemented DTO |
| `IStudioProjectReader` | Contracts→Model | .json → project | Implemented bounded reader |
| `IStudioGraphReader` | Contracts→Model, Integration | JSON/HWIR → graph | Implemented structural reading |
| `IStudioArtifactLocator` | Contracts→Model | workspace + relative artifact | Implemented lexical containment; symlinks remain risk |
| `IStudioGraphExporter` | Contracts→Export | graph → DOT | Implemented deterministic |
| `IStudioVisualizationPipeline` | Export | tool-backed diagrams | NotImplemented until tool qualification |
| `ICircuitWeaveArtifactBridge` | Integration | hwir/v0.1 → snapshot | Implemented data-only |
| `ICircuitWeaveCompilerSession` | Integration | approved build candidate | Interface only |
| `IVcdSignalCatalogReader` | Traces | VCD headers → catalog | Implemented, declarations only |
| `IRetireTraceReader` | Traces | retire jsonl → events | Interface only |
| `ITraceComparisonPresenter` | Traces | events → display state | Fails closed NotRun |
| `IStudioPanelPresenter` | Presentation | immutable state → view description | Basic hierarchy / verification |
| `StudioRoot : Reactor.Component` | WinUI | UI state → native WinUI elements | Minimal preview shell |

## Forbidden dependencies

- Studio.Contracts/Model/Export/Integration/Traces/Presentation must not reference WinUI, Reactor, CircuitWeave compiler concrete assemblies or Golden ISE.
- WinUI may reference other Studio projects; no reverse edges.
- Integration may read versioned hwir.json and evidence, but must never run arbitrary C# scripts or Golden ISE while parsing/painting.
- Project files must not contain executable shell commands; future tool invocation is initiated by a typed action and an approved tool profile.

## ABI/version policy

The Studio graph schema and project schema advance independently of CircuitWeave's `hwir/v0.1` and `hwbindings/v0.2`. Changing public DTO field semantics requires schema version migration tests. Unknown version → explicit refusal. Compiler artifact's schema acceptance means only that data is structurally displayable; proof status remains external.
