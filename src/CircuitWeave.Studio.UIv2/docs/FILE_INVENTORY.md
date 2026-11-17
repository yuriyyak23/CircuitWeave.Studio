# Complete initial UIv2 file inventory and ownership

This inventory is the **complete v0 scaffold**, not a claim that the entire future
engineering IDE is finished. All future modules are listed in IMPLEMENTATION_ROADMAP.

| Area | Files | Responsibility |
| --- | --- | --- |
| Launch | Program.cs, CircuitWeave.Studio.UIv2.csproj | WinExe bootstrap |
| Application | StudioRoot.cs | Load-gated main controller |
| Shell | MainMenuBar, MainToolbar, DocumentTabHost, WorkspaceLayout, StatusBar | Native classic desktop shell |
| Navigation | StageId, StageCatalog, DocumentWorkspace, StageAvailability | Pipeline taxonomy, tabs, UI-only data availability |
| Pages | ProjectOverviewPage, WorkspaceRouter, SessionPageProps | Dashboard and route composition |
| Panels | ProjectExplorerPanel, ObjectInspectorPanel, OutputPanel | Context and diagnostics |
| Views | WorkspaceChrome, Source, Bindings, Hwir, Optimization, Rtl, Simulation, Verification, Physical, ToolCenter, Diagnostics WorkspacePage | Read-only stage views |
| Services | ReadOnlyProjectGateway, ProjectPicker, ProjectLoadGate | Accepted project acquisition and cancellation |
| Safety | TrustPresentation, UiSafetyPolicy | No false claims or implicit executor |
| Integrations | ToolRouteCatalog, CompilerBoundary, ExternalViewerContract | Producer/tool separation |
| State | SelectionIdentity, ArtifactDocumentIdentity, UiLayoutState | Snapshot-bound UI identities |
| DesignSystem | UiTokens, VisualDensity | Design constraints, Windows theme ownership |
| Accessibility | KeyboardReference | Planned keyboard contract (acceptance pending) |
| Tests | tests/CircuitWeave.Studio.UIv2.Smoke | Pure logic smoke, not native GUI |
| Docs | ARCHITECTURE, UX_REQUIREMENTS, SECURITY, STAGE_MATRIX, ACCEPTANCE, IMPLEMENTATION_ROADMAP, FILE_INVENTORY | Implementation ownership and qualification |

Additional initial data-contract folders: Graph/HwirViewportModel, Waveforms/ObservedTimelineModel,
Source/SourceDocumentModel, Rtl/RtlDocumentIdentity,
Traceability/ExactSourceTarget, Evidence/EvidenceDisplayModel,
Physical/PhysicalReportState, Comparison/ComparisonScope, Review/ReviewBookmark,
Performance/ViewportBudget, Localization/UiStrings, Qa/ScenarioCatalog,
Tooling/ToolReadiness, Commands/CommandPaletteIndex and Accessibility/AccessibleLabels.
These types do not implement native features or grant new authority.

New solution: CircuitWeave.Studio.UIv2.slnx (deliberately does not change
CircuitWeave.Studio.WinUI.slnx or existing launchers).

## Unimplemented but planned distinct modules

- Shell: DockedSplitHost, ContextualToolbar, FocusMode, NativeMenuAccelerators.
- Navigation: MRU/history, artifact-specific keyed multi-document tabs, CommandPalette.
- Views: HwirGraphCanvas, CodeDocumentEditor, IndexedWaveformCanvas,
  NetlistSchematic, RetireTraceTimeline, CpuInspector, FormalEvidenceExplorer,
  PhysicalTimingDashboard, SourceMapCrossProbe, ComparisonWorkbench.
- Panels: advanced artifact PropertyGrid, Tasks/Problems, ReviewBookmarks.
- Integrations: approved external handoff adapter (existing host only),
  watch/reload adapter, bounded report readers; no parallel process execution.
- Accessibility: UI Automation and Narrator smoke, DPI/High Contrast screenshots.
- Packaging: Windows apphost/publish/installer qualification.

Create these modules only when the corresponding real source data and security
gates are available. Do not populate placeholder code with synthetic proof.

