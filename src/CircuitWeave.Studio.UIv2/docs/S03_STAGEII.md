# S03 functional stage II — viewport-first HWIR graph (Draft QA ledger)

Date: 2026-11-17. Scope: CircuitWeave.Studio UIv2 only. This records proposed
source changes, NOT a Windows GUI certification, compiled HybridCPU-v2 artifact
or independent hardware verification.

## Actual baseline and contracts

- Verified master at start: ee0f999c6f9a449fb2e30d9985c6a9fd9a938757
  (the supplied f930f05a5b777b9a62eb1b6b228f4a473823f4f1 was its parent).
  First S03 implementation PR #9 was merged. No open S03 PR seen at start.
- StudioWorkspaceSession holds ProjectPath, Project, Graph, Artifacts,
  SourceMap?, Signals?, RtlText?, SchedulerCallProvenance?, and other
  read-only imported previews/receipts. Exact source:
  src/CircuitWeave.Studio.Integration/StudioWorkspaceSession.cs.
- StudioWorkspaceLoader.OpenAsync accepts only studio.project.json, checks
  path containment/collisions, pins the manifest and referenced immutable
  bytes, validates declared SHA-256 and length, then uses HwirGraphImport to
  produce StructuralOnly graph nodes/edges. No direct arbitrary-file import.
- StudioGraphSnapshot (StudioContracts.cs) publishes SchemaVersion,
  SnapshotId, TopModuleId, Title, Nodes, Edges, Provenance?, Trust, Notice.
  StudioGraphNode exposes Id, DisplayName, Kind, ModuleId?, Width?, Source?,
  Properties?. StudioGraphEdge exposes Id, FromId, ToId, Kind, Label?.
  There is NO declared edge pin width, stable pin ID, parent instance path or
  exact bidirectional source/RTL mapping in this graph DTO.
- HwirGraphCapture pins project/revision/artifact/actual inspected SHA-256,
  length and Graph object. HwirGraphProjection.Index provides unique-ID
  admission, dangling/ambiguous edge quarantine and capped indexing/slices.
- WorkspaceRouter retains all S01–S08 stage routes and project/revision key.
  StudioRoot, WorkspaceRouter, SessionPageProps and legacy WinUI executable
  were intentionally NOT modified.

## Implemented source architecture

- UIv2-only Graph/HwirDirectedLayout.cs transforms only the existing bounded
  shared HwirGraphProjection.Slice, without creating another graph index.
  Deterministic input→operation→output columns, separate module/instance
  structural lane, sorted actual directed-edge routing, capped eight-column
  relaxation for cycles/backedges, orthogonal paths, self-loops and arrows.
  Every published node/edge ID, direction, kind and truncation flag is
  preserved; no inferred wire, net, new junction, module or pin.
- Arrange runs on the same cancellable worker as Index.Project, never inside
  Render. Fit and ZoomAt are pure bounded geometry. Live Canvas SizeChanged
  feeds the measured editor width/height; fit keeps small diagrams centered
  without stretching past 125%. Zoom uses a preserved anchor, drag pan and
  keyboard arrows follow placed coordinates.
- HwirWorkspacePage uses a star-sized Canvas row rather than an Auto-row
  930×510 ScrollView; compact default toolbar with on-demand filters; an
  optional right native Inspector. Each published edge has an accessible hit
  control. Selected node/edge details expose exact ID/kind, nullable width,
  graph/module references, incident preview, snapshot, inspected SHA and
  ambiguous edge count. Unknown widths and absent exact cross-probes stay
  visibly unqualified.
- Hierarchy navigates indexed module/kind/instance scopes (24 per page) and
  currently projected members (24). Table offers node pages (20), edge pages
  (12), and exact-ID return to Canvas. These bounded views do NOT invent a
  full producer hierarchy.
- Synthetic smoke tests: test-only six-node/five-edge example with duplicate
  display names; layout/route/determinism/fit/anchor/self-loop/dangling and
  cancellation checks. The existing 10k-node smoke now measures the layout
  as part of its 2-hop index/project path ONLY when executed; it cannot
  establish a native WinUI p95 from source alone.

## Legacy reuse matrix

| Source | Decision | Reason |
| --- | --- | --- |
| WinUI HwirGraphProjection | Reuse unchanged | Sole accepted Index, unique IDs, quarantine, groups, 56/96 budgets |
| WinUI HwirGraphCanvasPanel | Adapt selected patterns | Gesture / selection / Inspector concepts, not duplicated engine |
| WinUI HwirGraphPanel | Adapt table ideas | Exact bounded rows instead of unbounded UI scanning |
| UIv2 HwirGraphCapture / HwirViewportModel | Reuse unchanged | Immutable accepted capture / compatible data fallback |
| WinUI ToolCenterHostSession | Blocked for UIv2 execution | Trusted profile, one-use approval and accepted-identity binding not wired to UIv2 |
| WinUI TraceabilityProjection | Metadata only, no navigation | Candidate/hint cannot substitute qualified digest-bound unique mapping |

## Upstream contracts required, no Core modification here

- Hierarchy: ModuleDefinitionId, InstancePathId, ParentInstancePathId,
  TargetModuleDefinitionId, explicit scope IDs and bounded page cursors.
  ModuleId and instance Properties hints cannot prove parent path.
- Connectivity: explicit FromPinId, ToPinId, net ID, directions, type/bit
  widths and optional per-edge provenance digest. Unknown is displayed
  when unprovided.
- Cross-probe: admitted unique source/HWIR/RTL tuple
  (ProjectId, Revision, ArtifactId, SHA-256, Scope, ExactId), inspected
  mapping SHA, uniqueness both directions and explicit qualification state.
- Optional Graphviz: existing approved host only, with trusted pinned tool,
  fixed argv, one-use user approval, immutable capture, staging, bound
  output/cancellation and stale guards. No pseudo-Run or export in this PR.

## Task-by-task stage II status

| Task | Result |
| --- | --- |
| 1. Actual HybridCPU accepted screenshot and before/after metrics | NotRun — no publication bytes or Windows GUI here |
| 2. Directional layout and orthogonal edge routing | Completed in source, build NotRun |
| 3. Fit/Resize/Zoom/Pan/keyboard | Completed in source, Windows GUI NotRun |
| 4. Hierarchy definitions/instances/ports/ops | Partial — grouped published members, no full instance path |
| 5. Node/edge Inspector / chain warnings | Partial — exact basics and bounded incidents, pin IDs unavailable |
| 6. Graph/Table/Hierarchy parity and search-next | Partial — transitions, no persisted per-artifact viewport or search-next |
| 7. 10k index/large graph/native p95 | Partial — bounded 56/96, smoke authored, native p95 NotRun |
| 8. Approved Graphviz and visualization export | Blocked — no consent-bound UIv2 host |
| 9. Compact content-first viewport | Completed in source; screenshot acceptance NotRun |
| 10. Exact source/RTL cross-probe and adversarial QA | Partial/Blocked — tests authored, relation unavailable |

## QA evidence status (never turn NotRun into PASS)

- Code/contract/legacy review: inspected at the master SHA listed above.
- SDK/build: NotRun; dotnet executable absent in authoring environment.
- Pure smoke: NotRun; tests authored but unexecuted.
- Real accepted HybridCPU six-node graph: NotRun; no on-host publication.
- Screenshot at 1440×900 and 1366×768, measured viewport, overlap count:
  NotRun. Save actual captures and native p95/memory only on Windows.
- DPI 100/125/150/200%, Light/Dark/High Contrast, keyboard, UIA/Narrator:
  NotRun. Inspect hit target size and keyboard focus in native app.
- Wrong SHA/size, duplicate IDs, invalid enum, self-edge, dangling edge,
  A→B stale worker, failed re-open rollback: source fixtures authored /
  NotRun; project-switch native GUI still needed.
- Passive open/view process audit: NotRun; no new process launch call in diff.
- Graphviz: Blocked/NotRun. Independent verification: Unqualified/NotRun.

Windows 11 x64 commands from repository root:

~~~powershell
dotnet --info
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2 -- --project C:\publication\studio.project.json
~~~

Manual operator steps: open an actual accepted HybridCPU publication; select
Top scope, Fit, all six nodes and five edges; follow input→operations→output;
open Hierarchy member and Table edge on Canvas; cancel A→B indexing; reject a
wrong-SHA re-open while retaining the accepted snapshot; audit process starts;
capture screenshots, render bounds, p95, UIA tree and visible focus at each DPI.

There is no subagent-delegation capability in this execution runtime.
Contracts, legacy reuse, native UX, security QA and integration were reviewed
sequentially. The Draft PR MUST NOT be merged until Windows QA is executed.
