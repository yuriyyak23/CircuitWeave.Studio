# S01 — C# Sources: bounded read-only workspace slice

> **Historical S01 Stage I record.** The scope and "next slices" below
> describe the first bounded reader, not the current UIv2 implementation after
> merged S01-II/III. Refer to [S01 Stage II](S01_STAGE_II_EVIDENCE.md),
> [S01 Stage III](S01_STAGE_III_EVIDENCE.md) and the
> [S01 Stage IV implementation/QA ledger](S01_STAGE_IV_EVIDENCE.md).
> The [authoritative phase checkpoint](strategy/01-SOURCES.md) tracks current
> UI-only completion, blocked producer contracts and outstanding native QA.
> None of these reports claims qualified hardware verification.

Status: **implementation submitted for review; Windows build and native GUI QA not yet executed**.
This document describes observable contracts and deliberately does not claim admitted hardware
lowering, independent verification or qualification.

## Actual accepted inputs (master StudioWorkspaceSession / StudioWorkspaceLoader)

| Consumer property | Producer/artifact and admitted fields | Optional, identity and absence |
|---|---|---|
| `SourceInventory` | `SourceInventory` artifact, `circuitweave.source-coverage-index/v1`; `Symbols` contain `Assembly`, `Symbol`, `Kind`, `Declarations` (`File`, `Line`, `Column`), optional `Members` with complete `Id` and `Locations`, `BlockingReason`, `ProducerStageStatus` and `Coverage` | Optional. Must have manifest digest and length. Loader may omit a malformed/legacy inventory while retaining the admitted graph; this is **not** an admitted source document. `SemanticReportSha256` is observation provenance, not qualified proof. |
| `CapturedSourceTexts` | `CapturedSources` artifact, `circuitweave.captured-sources/v1`; dictionary keyed by exact inventory `CapturedSourceFile.Path`. Files have `Sha256` and `Length` | Optional independently of the inventory; loader verifies source file bytes, lengths, raw SHA-256, `inventorySha256` and total count. Invalid UTF-8 in non-generated files can yield no decoded text despite byte integrity. BOM may be stripped during decode; never rehash displayed text and confuse it with original bytes. |
| `SourceDependencies` | Optional `SourceDependencies` artifact or accepted compact/sharded semantic replay; each member key is `assembly|type|memberId`; observations have Kind/Target/Assembly/File/Line/Column | Optional. `observedDependencyCount` and dependency rows are source-only facts, not Roslyn admission or behavioral equivalence. |
| `BridgeProvenance` | `BridgeProvenance` artifact `circuitweave.bridge-hwir-provenance/v1`, `candidateUnqualified`, bridge snapshot SHA, original source SHA, metadata SHA, HWIR SHA, source kind/path, optional base commit and source-capture SHA | Optional. Bridge identity is **publication-wide**, not member-specific and not independent proof. |
| `SourceMap` | `SourceMap` artifact `cwstudio.sourcemap/v1` with SnapshotId, Completeness, GraphNodeId, Source Repository/Commit/RelativePath/Line/Column/Symbol, Assembly, SourceIdentityDigest, Role, optional HwirNodeId/RtlSignal | Optional. Loader checks accepted snapshot ID, shape and duplicate GraphNodeId; `Source.Symbol` is not the Roslyn `Member.Id` contract and `SourceIdentityDigest` is not defined as `CapturedSourceFile.Sha256`. An inverse member→HWIR relation must not be guessed. |
| `Artifacts`, `Project`, `Graph` | Inspected `StudioArtifactReference` with artifact ID, kind, manifest SHA/size and actual bytes; ProjectId and Graph snapshot | Accepted by `StudioWorkspaceLoader`. Each view selection binds to ProjectId + UI document revision + published identity. No second importer or filesystem fallback. |

`SourceInventory` can be present without `CapturedSourceTexts`, and neither implies that
Roslyn produced valid HWIR. All labels here represent observations, not an Evidence-qualified result.

## Delivered S01-A / partial S01-B

- Read-only source outline indexed by **assembly + full type symbol + full member ID +
  file + line/column**, including overloads and same-named types in different assemblies.
  Assembly/namespace/type grouping is a display projection, never a join key.
- Search by assembly, full type/method identity, or source file. Index projection capped at
  25,000 entries, with a visible limit marker; list uses Reactor `VirtualList` instead of
  an unbounded StackPanel and is memoized for the current accepted session/revision.
- Select a member/declared location to display its **published captured text**. Bounded
  decoded preview has monospace font, line numbers, literal find-next, goto line,
  zoom and previous/next 120-line pages. All code and symbol display is read-only.
  No syntax/semantic highlighting is invented.
- Explicit NoProject, NoInventory, InventoryOnly, NoText, Unsupported, truncated preview,
  stale revision and missing mapping states. No automatic source reads from a local path.
- The shell Inspector shows the exact member/assembly, captured file identity/digest,
  observed dependency count and rows, producer-reported statuses, blocking reason,
  and separate publication-wide BridgeProvenance. No method-specific repository/commit
  is claimed without an accepted exact property.
- Project/revision-aware selection is cleared on a new accepted publication.
  A failed/cancelled open retains the old accepted snapshot and labels it stale.
  Passive navigation does not invoke tools or verification.

## Deliberate fail-closed cases

- `Open HWIR` remains disabled. Current accepted inventory lacks the deterministic,
  versioned source-member-to-source-map digest relationship needed for inverse cross-probe;
  even one candidate mapping is **not** an exact member-level relation.
- Wrong raw file SHA or byte length, duplicate/unsafe captured file identities, unsupported
  schema and oversized source bytes are rejected by the existing `StudioWorkspaceLoader`.
  The view does not silently bypass the loader. An invalid digest in its own projection
  also yields Unsupported.
- Source text cannot be read solely because `SourceInventory` exists. No files are read
  via `SourceInventory.Declaration.File` or `SourceLocation.RelativePath`.
- No Roslyn CFG/effect admission or member-specific independent proof contract exists here.
  `ProducerStageStatus` and SHA are observational text only.

## Planned next slices at Stage I (historical; see Stage IV for current status)

1. **S01-B producer/consumer**: upstream versioned, bounded per-member Roslyn admission facts
   (explicit accepted/rejected constructs, attributes/effects, diagnostics, source span and
   typed dependencies). Studio should consume only validated fields; add true Inspector
   admission facets only after the producer publishes them.
2. **S01-C upstream producer TODO**: deterministic exact relation carrying project snapshot,
   assembly identity, full Roslyn member ID including overload signature, repository,
   commit, captured file SHA, source span, specified `SourceIdentityDigest` algorithm,
   target canonical HWIR digest, graph node ID, relation status and unambiguous multiplicity.
   Add strict negative validation in existing Studio contracts/loader before UIv2
   enables navigation. This is **not** permission to modify CircuitWeave/Core in this PR.
3. **S01-D UI**: two separately accepted/pinned snapshot sides and bounded line diff,
   with explicit revision/digest checks and display-only diff; never label semantic equivalence.
4. **Accessibility/shell**: native declarative Ctrl+F/F12 accelerators, stable source-document
   tabs, keyboard focus restoration, pane resizing and Narrator/UIA live checks. The
   current UI has automation names but is **not** keyboard/Narrator certified.
5. **Scale**: off-dispatcher searchable indexing for the 100k-symbol producer ceiling,
   cancellable asynchronous projection and virtualization for very long source files.
   The current projection caps at 25,000 entries; larger inventories advertise truncation.
6. **Native QA**: 1366×768 and 1440×900 screenshots, Light/Dark/System/High Contrast,
   DPI 100/125/150/200%, focus/UIA/Narrator and p95 benchmark on a named Windows host.
   No screenshot, native event trace or p95 data is asserted in this PR.

## Reproduce / execution evidence

The root solution and existing CI workflow are `CircuitWeave.Studio.UIv2.slnx`
and `.github/workflows/ui-v2-windows.yml` (`windows-2025`, .NET 11).
In a suitable Windows x64 environment:

```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2 -c Release -- --project C:\\work\\publication\\studio.project.json
```

The smoke project links the **production** projection and document models and uses
explicit **TEST-ONLY** data for missing inventory, missing captured text, same-named
overloads across assemblies, search, invalid digest representation, stale revision,
cancellation and candidate source-map denial. Synthetic source text is **not** an
accepted publication and cannot establish hardware behavior.

At authoring time no .NET 11 SDK, Windows runner, real published fixture or UIA
host was available in the execution environment. Local build, smoke, native GUI,
benchmark and independent verification are therefore **NotRun**, not PASS.
External tools are **NotRun** by design: none are needed or launched by S01.
