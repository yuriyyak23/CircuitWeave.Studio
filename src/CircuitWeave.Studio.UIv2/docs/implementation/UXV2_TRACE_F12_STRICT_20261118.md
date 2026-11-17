# UXV2-TRACE / S07 — SHA-pinned Traceability and F12 source slice

**Date:** 2026-11-18. **Base:** `master` `9eb44128f424d20407b4cd28d3354aa823e598ab`.
**Delivery:** Draft PR `feat/uiv2-s07-trace-strict-f12`, not merged; native acceptance **NotRun**.

## Migration and actual wiring

| Reference (old WinUI internal) | UIv2 implementation on this branch | State |
|---|---|---|
| `TraceabilityProjection` | `TraceabilityProjector.Build/Compare`, bounded `TraceabilitySnapshot` and row states | Partial: source-map→default HWIR structural row; RTL only unqualified hint |
| `TraceabilityExplorer` | `TraceabilityExplorerPanel` inside `VerificationWorkspacePage` | Partial: 24-row pages, path/node/symbol filter, inspected SHA, explicit status and pinned UI diff |
| `TraceabilitySourceDocument` | `ExactSourceTarget` location display; **no new source-file reader** | Partial: read-only source location only; no live file opening or source editor cross-tab |
| `Ux14ExactDefinition` | `ExactSourceTargets.Resolve/IsCurrent` + `WorkspaceShortcutIndex` and `StudioRoot` | Partial: F12 from HWIR only, exact current line and inspected manifest/graph bytes required |
| `VerificationDashboard` / `VerificationProjection` | Reuse `EvidenceMatrixProjector`, `EvidenceReportReader`, `VerificationWorkspacePage` | Existing: PASS remains Unqualified, witness and first mismatch Unmapped |

**Route and state:** `WorkspaceLayout.OnPreviewKeyDown` → `WorkspaceShortcutIndex.F12` →
`StudioRoot.OpenExactDefinition` → `ExactSourceTargets.Resolve` →
existing `DocumentWorkspace.Open(Verification)` → `WorkspaceRouter` →
`VerificationWorkspacePage` Traceability mode. Edit menu exposes a disabled Exact definition
command unless HWIR selection is admitted; keyboard route reports Blocked on rejection.
`StudioRoot` owns `definitionTarget` and pinned trace baseline; success resets target on
a new accepted publication. Back/Forward remain stage history with project/revision
gate, **not** cross-artifact history. Inspector displays F12 eligibility, not a proof grant.
`ReadOnlyProjectGateway` and `StudioWorkspaceSession` are unchanged. No new picker,
profile, DI registration, project reference, parser, executable or file I/O.

**Trust:** `ExactPublished` requires one source-map artifact and one default HardwareIr
artifact, each uniquely present in manifest and inspection with matching declared/
actual SHA-256 and byte length; correct source-map schema/snapshot; unique graph node
and source location; valid source identity and relative path. F12 additionally
requires positive line, accepted revision and nonstale selection. Any other
case is Ambiguous/Unmapped/NotAvailable; RTL string remains candidate-only.
Graph artifact SHA is shown separately from map artifact SHA. These are different
byte domains and are not compared to each other as if equal.

## Test-only assertions and evidence

- **Duplicate row/location blocks F12:** added `TraceabilityF12Smoke.Run` assertion.
- **Wrong map/graph SHA, duplicate manifest or stale revision blocks F12:** added assertion.
- **Producer PASS remains Unqualified:** pre-existing `EvidenceS07Smoke.Run` assertion
  still registered; not altered.
- Tests are source assertions **NotRun** until a workflow executes steps and results
  are inspected. Windows .NET 11 build/smoke and native WinUI focus/keyboard,
  UIA/Narrator, High Contrast, DPI, 1366×768/1440×900: **NotRun**.
  No process-launch instrumentation result is claimed.

## Blocked / open acceptance

1. Independent verifier contract, accepted method/scope/toolchain/assumptions/witness
   and first-mismatch typed mapping are **Blocked upstream**; no raw PASS promotion.
2. A fully captured C# source document with byte-bound cursor and typed Source→RTL
   end-to-end navigation is **not implemented**; source origin is shown, no source
   name matching. Physical cross-probe **Blocked**.
3. Preview bound 4096 rows, 24 rows/page; a larger map is flagged Truncated, and F12
   beyond the bound stays unavailable. Large native viewport/keyboard/UIA/Narrator/
   contrast/DPI and actual accepted publisher fixture are separate follow-up gates.
4. Pinned diff compares two UI mapping projections only if same project, inspected
   map and graph SHAs and untruncated snapshots. It is not an equivalence comparison.

## GitHub Actions observed on Draft PR #45 (2026-11-18)

At head `d5052dec43c61f8a384ca5995864ba730a11eb81`:

- [UIv2 Windows build and smoke run 44202401850](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202401850), job `build` (`134459570323`): GitHub conclusion **failure**, but API returned **zero steps**, and job log download **404 BlobNotFound**. Classification **Infrastructure/Unknown**, not compiler/test FAIL; no build/smoke steps observed.
- [External tools no-EDA validation run 44202401914](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202401914), job `Windows contracts and static WinUI build` (`134459570899`): GitHub conclusion **failure**, but **zero steps** and log **404 BlobNotFound**. Classification **Infrastructure/Unknown**.
- Added test assertions: **NotRun**. Windows GUI, keyboard/F12, UIA/Narrator, contrast and DPI: **NotRun**. No root cause of workflow failure asserted without logs.

This is the observed pre-follow-up-guard commit. New head CI must be checked separately; historical statuses are not transferred to subsequent commits.

## Latest workflow observation after strict-scope fix (`2b8631bc`)

- [UIv2 Windows build and smoke #44202731763](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202731763), job `134460717640`: GitHub **failure**, steps `[]`, log **404 BlobNotFound** → **Infrastructure/Unknown**; .NET build and smoke **NotRun**.
- [External tools no-EDA validation #44202731730](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202731730), job `134460718885`: GitHub **failure**, steps `[]`, log **404 BlobNotFound** → **Infrastructure/Unknown**; no native-tool execution result inferred.
- UI component selection is now keyed on `(projectId, revision)` to avoid an old `map:0` row surviving accepted reload. New commit workflow status must be checked independently.
