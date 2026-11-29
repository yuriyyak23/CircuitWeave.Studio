# Interface catalog and dependency rules

## Current entry points

| Surface | Code owner and behavior |
|---|---|
| Publication admission | Integration `StudioWorkspaceLoader` uses Model `JsonStudioProjectReader`, artifact location/verified reads, `HwirGraphImport` and Traces. `StudioWorkspaceReloadCoordinator` and the watcher handle refresh. |
| Standalone graph | Contracts `IStudioGraphReader` and Model `JsonStudioGraphReader` validate graph JSON. Integration `CircuitWeaveArtifactBridge` imports HWIR. Export writes deterministic DOT and supplies built-in layout. |
| Source and provenance | Integration's source-map/inventory/capture readers supply data to UIv2 Source and Traceability projections. The supported C# HLS design index and location map can bind exact source, HWIR and candidate RTL endpoints; unsupported or absent mappings remain unmapped. |
| Passive C# inventory and export | UIv2 `HardwareSourceExportDialog` uses portable SourceExport to inventory configured read roots and write an explicit-files draft. Stage 01 can show the draft with syntax-only navigation independently of publication joins. |
| C# HLS import | UIv2 `CSharpHlsBuildCoordinator` uses ToolProviders capture, generator-route and producer hosts under distinct one-use approvals. Core owns project evaluation, request formation, hardware admission, HWIR/RTL and publication. Studio validates the bounded receipts and admits the publication through the standard loader. See [the active route](FILE_PUBLICATION_AND_LAUNCH.md#c-project-to-core-publication). |
| RTL → Physical Design | UIv2 `RtlPhysicalHandoff` binds the session, revision and eligible admitted RTL document to a simple module-name hint. The view pre-fills the editable experiment top; the provider independently checks tool, artifact and action prerequisites. |
| Waveforms and traces | Traces `VcdCatalogReader`, `VcdTimelineReader`, `VcdIndexedReader` and the retire JSONL readers supply bounded observations. |
| Rendering | UIv2 `Program` → Reactor `StudioRoot` → `WorkspaceRouter`. Presentation and domain inspection libraries supply bounded state and view models. |
| Tool actions | ToolProviders owns profile/approval/runtime logic, Export provides graph output, RtlSource and WaveformViewers provide bounded typed inputs. See [provider capabilities](PROVIDERS.md). |

## Project references

The following arrows run from the referencing project to its dependencies. Names omit the `CircuitWeave.Studio.` prefix.

```mermaid
flowchart TD
  UIv2 --> Integration & Presentation & ToolProviders & SourceExport
  Integration --> Model & Traces
  Presentation --> Model & Traces
  ToolProviders --> Export & Model
  Export --> Model
  Model & Traces --> Contracts
```

[Core solution](../../CircuitWeave.Studio.Core.slnx) owns portable builds. GraphNavigation, HybridCpuInspector and RtlSource also depend on Contracts. SourceExport, WaveformViewers and WebContentSecurity have no project references. SourceNavigation depends on Contracts and Integration, and SnapshotIndex on Contracts, Model and Integration. UIv2 also directly references Contracts, Traces, BindingsExplorer, EvidenceExplorer and Schematic. The last three depend on Contracts. Integration, Presentation, ToolProviders and Export also reference Contracts directly. ToolProviders additionally references RtlSource and WaveformViewers. No portable Studio project reference targets WinUI/Reactor, Core implementation or Golden ISE. Core, HB and Golden are external producers or authorities connected through versioned files or explicit operator workflows. See [the compatibility matrix](FORMATS_AND_EVIDENCE.md) for DTO/schema boundaries.

## Cross-repository ownership

| Owner | Boundary |
|---|---|
| CircuitWeave Core | Evaluated compiler input, typed hardware semantics, root admission, HWIR/RTL, artifact IDs and publication lineage. |
| HardwareBridge | Compiler-input provenance for the supported external compiler capture routes. The general Core SDK capture can supply a supported project snapshot directly. |
| Studio | Project and publication selection, user approval, pinned provider orchestration, bounded read-only admission and navigation. Local experiments retain separate result identities. |
| Golden ISE and independent verifiers | Golden is a reference input to explicit workflows. A qualified verifier binds its result to exact inputs, outputs and the claimed scope. |

The [open owner tasks](../current/BLOCKERS.md) describe remaining qualified target, physical lineage and deployment work. See [evidence retention](FORMATS_AND_EVIDENCE.md#run-evidence-and-retention) when an acceptance record refers to large files outside Git.
