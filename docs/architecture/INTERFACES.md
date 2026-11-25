# Interface catalog and dependency rules

## Current entry points

| Surface | Code owner and behavior |
|---|---|
| Publication admission | Integration `StudioWorkspaceLoader` uses Model `JsonStudioProjectReader`, artifact location/verified reads, `HwirGraphImport` and Traces. `StudioWorkspaceReloadCoordinator` and the watcher handle refresh. |
| Standalone graph | Contracts `IStudioGraphReader` and Model `JsonStudioGraphReader` validate graph JSON. Integration `CircuitWeaveArtifactBridge` imports HWIR. Export writes deterministic DOT and supplies built-in layout. |
| Source and provenance | Integration's source-map/inventory/capture readers supply data to UIv2 Source and Traceability projections. Exact external mappings require a separately supported typed relation. |
| Waveforms and traces | Traces `VcdCatalogReader`, `VcdTimelineReader`, `VcdIndexedReader` and the retire JSONL readers supply bounded observations. |
| Rendering | UIv2 `Program` → Reactor `StudioRoot` → `WorkspaceRouter`. Presentation and domain inspection libraries supply bounded state and view models. |
| Tool actions | ToolProviders owns profile/approval/runtime logic, Export provides graph output, RtlSource and WaveformViewers provide bounded typed inputs. See [provider capabilities](PROVIDERS.md). |

## Project references

The following arrows run from the referencing project to its dependencies. Names omit the `CircuitWeave.Studio.` prefix.

```mermaid
flowchart TD
  UIv2 --> Integration & Presentation & ToolProviders
  Integration --> Model & Traces
  Presentation --> Model & Traces
  ToolProviders --> Export & Model
  Export --> Model
  Model & Traces --> Contracts
```

[Core solution](../../CircuitWeave.Studio.Core.slnx) owns portable builds. GraphNavigation, HybridCpuInspector and RtlSource also depend on Contracts. WaveformViewers has no project references. SourceNavigation depends on Contracts and Integration, and SnapshotIndex on Contracts, Model and Integration. UIv2 also directly references Contracts, Traces, BindingsExplorer, EvidenceExplorer and Schematic. The last three depend on Contracts. Integration, Presentation, ToolProviders and Export also reference Contracts directly. ToolProviders additionally references RtlSource and WaveformViewers. No portable Studio project reference targets WinUI/Reactor, Core implementation or Golden ISE. Core, HB and Golden are external producers or authorities connected through versioned files or explicit operator workflows. See [the compatibility matrix](FORMATS_AND_EVIDENCE.md) for DTO/schema boundaries.

## Target extensions

```mermaid
flowchart TD
  Capture["HB compiler-input provenance"] --> Producer["Core versioned lineage and physical publication"]
  Producer --> Adapter["Studio compatibility and exact mapping"]
  Guest["Qualified disposable EDA guest"] --> Adapter
  Verifier["Independent verifier"] --> Receipt["Bound verifier receipt"]
  Receipt --> Adapter
```

These extensions require the [open owner tasks](../current/BLOCKERS.md). Interface names and proposed stage views are design evidence only.
