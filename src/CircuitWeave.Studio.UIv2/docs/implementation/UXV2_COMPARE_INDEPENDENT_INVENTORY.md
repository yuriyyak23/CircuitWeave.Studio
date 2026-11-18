# UXV2-COMPARE Phase I · independently admitted inventory workspace

Date: 2026-11-18. Target: master; one small Draft PR.
Status: **source implemented / Actions Infrastructure/Unknown / build-smoke NotRun / native UX NotRun**.
This document describes an additive UI slice, not semantic equivalence,
verification, complete UX15 or a finished Review Session.

## Functional references and source → target map

| Old WinUI source | UIv2 target | Scope |
|---|---|---|
| Components/Comparison/ComparisonProjection.cs | Comparison/ComparisonProjection.cs | Bounded inventory, graph counts, delta counts; no cross-node matching |
| Components/Comparison/ComparisonPanel.cs | Views/ComparisonWorkspacePage.cs | Independent side cards, Pin/Browse/Cancel/Swap/Reset, privacy preview |
| Components/WorkbenchLayoutStore.cs | Comparison/ComparisonScope.cs and root in-memory pins | UI-only session/revision identity; no persisted layout/notes |
| Components/EngineeringAnalyticsPanel.cs | Comparison/ComparisonProjection.cs | Side-level arithmetic counts only, no verified trend/PPA |
| Components/TraceabilityProjection.cs | No import in this PR | Complete unique cross-snapshot mapping unavailable; paired navigation blocked |

The old WinUI classes were examined as functional references and are not
linked, copied or used through internal cross-assembly APIs. No new schema,
parser, tool host, resolver, verifier or registry is introduced.

## Exact shell → route → data wiring

- Existing Project menu in Shell/MainMenuBar.cs → WorkbenchView.Comparison
  in Navigation/StageId.cs → StageCatalog.Label → DocumentWorkspace/
  DocumentTabHost → Pages/WorkspaceRouter.Render → ComparisonWorkspacePage.
  Existing Quick Open automatically discovers the allowed route. No second shell.
- StudioRoot owns UI-only ComparisonPair pins, ComparisonInventory, status,
  preview opt-in, and distinct ProjectLoadGate for secondary. Its primary
  remains the already accepted root StudioWorkspaceSession at the root UI
  accepted revision. Re-pin is explicit; a newly loaded root makes older
  primary pin historical and retains the old immutable bytes.
- Secondary Browse uses the existing ProjectPicker.PickAsync (native owner
  window, studio.project.json filename) and ReadOnlyProjectGateway.OpenAsync,
  which alone calls StudioWorkspaceLoader. A separate latest-wins ticket
  admits the immutable secondary only on Success. After admission, bounded
  ComparisonProjection.Build runs off Render. Cancel/refusal/replacement
  preserves the earlier accepted pair and summary.
- Pin replaces pair with a current root and clears preview; Swap reverses
  both pinned sessions and the immutable summary, Reset clears pins only.
  No project reads, EDA launches or disk writes occur in Render.
- Preview Markdown is bounded (24 artifact rows/side, only counts when
  either side exceeds 12k graph elements/artifacts), excludes all paths,
  raw text, notes, excerpts and tool logs, and labels UNQUALIFIED /
  UI REVIEW ONLY / NOT PROOF/SIGNOFF. Copy is disabled until explicit
  preview; only Windows clipboard receives that reviewed summary.
  Project IDs and digests are visible to the user before copying.

## Trust, defects and deferred scope

Artifact digest-bound labels require declared SHA-256 and exact byteLength
matching inspected bytes. Graph byte coincidence requires same project,
artifact ID, SHA and size; it never grants node/edge pairing. Unrelated
projects display independent inventories, with arithmetic count deltas only.
Missing/ambiguous relations stay Unmapped; SourceMap and PPA tuple have no
independent admission here. No Reviewed/Qualified/Verified promotion.

Not implemented: cross-snapshot Changed/Added/Removed pagination/selection,
source-map strict paired navigation, physical comparable target/corner/units,
decoded SV/MLIR diff, local versioned review notes/bookmarks, orphaned SHA
invalidation, redacted selected excerpts, explicit Save Picker new-file-only
Markdown/JSON export. UXV2-REVIEW stays an independent P2 phase.

## Minimal acceptance and CI ledger

1. **TEST-ONLY:** unrelated captures with the same node ID and display name
   must not be paired (graph source/provenance differs).
2. **TEST-ONLY:** a cancelled separate secondary ticket cannot replace a
   pinned current primary or preexisting accepted pair.
3. **TEST-ONLY:** reviewed clipboard summary explicitly says UNQUALIFIED /
   NOT PROOF/SIGNOFF and excludes private manifest/absolute paths. The
   pure projection does not contain a writer.

Three scenarios are in the existing CircuitWeave.Studio.UIv2.Smoke only.
Actual GitHub Actions evidence for initial Draft PR head 260eaff: UIv2 Windows
workflow run 44202598874 and external-tools workflow run 44202598962
both concluded failure, but both job-step lists were empty; attempts to
fetch both job logs returned 404 BlobNotFound. **Infrastructure/Unknown**, not
a compiler/test FAIL; restore/build/contract-smoke were **NotRun**. Any
new commits may trigger additional runs and require separate observation. Local Windows/.NET 11 unavailable. Native WinUI keyboard/focus,
UIA/Narrator, High Contrast, DPI, picker-owner integration, larger project
paging/performance and zero-child-process observation are deferred gates
for a real Windows runner; not a prerequisite for creating this Draft PR.
