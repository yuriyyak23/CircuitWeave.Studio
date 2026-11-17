# S05-V · fail-closed RTL artifact selection and passive tool status

**Priority:** P1. **Source base:** `master` `9eb44128f424d20407b4cd28d3354aa823e598ab` (2026-11-18).
**Status:** Draft PR source implementation; not release accepted. No Core,
producer, Windows ToolBridge, verifier, registry or SystemVerilog parser changes.

## Wiring / class map

| Old internal WinUI reference | Current owner / changed class | Result |
|---|---|---|
| `SystemVerilogCodeView`, `CodeWorkbench` | `RtlWorkspacePage` + new `RtlArtifactSelection.Resolve` | One stage entry default; explicit artifactId/SHA/revision after selection; Stale and unbound preview blocked |
| `CodeWorkbench` diagnostics navigation | `RtlWorkspacePage`, `DiagnosticsWorkspacePage` (existing) | Project diagnostics remain unpositioned strings; no F12/source jump |
| `YosysNetlistPanel`, `YosysConnectivityView` | Existing `RtlNetlistProjection`, `RtlNetlistConnectivityIndex` | Retained explicit SHA/length/re-read and bounded numeric-bit table; structural only |
| `VeribleLintPanel`, `SlangDefinitionPanel` | `RtlWorkspacePage` inspector, existing `ToolRouteCatalog` | Passive per-tool capabilities/blocked reasons; no launch |

**Route/menu/state/picker/profile:** existing `WorkspaceRouter` maps
`WorkbenchView.Rtl` to `RtlWorkspacePage` with
`RtlPageProps(Session, Stale, Revision)`, keyed by project/revision.
Existing stage menu/palette opens the same route. In-stage RTL artifact
buttons keep `RtlUiState.Document` identity; code page/search/index cancellation
remain within that component. No new shell tabs, menu handlers, DI,
ProjectReference, picker, profile, command, external host or executor.
Shared per-artifact TabView and split belong to `UXV2-DOCS`.

**Contract:** `StudioWorkspaceSession` only via existing
`StudioWorkspaceLoader` / `ReadOnlyProjectGateway`.
`RtlWorkspaceProjection.From` still checks inspected SHA-256,
declared byteLength, path and unique admitted preview. New resolver
accepts only same project, revision, read-only Code view kind and
exact requested identity. It never changes a stale/missing requested
document into the first candidate. Stage-entry default is explicitly
opt-in and is not available for cross-stage jump. Original bytes,
compilation, RTL acceptance and verified equivalence stay upstream.

## Two targeted negative assertions

1. Wrong declared RTL SHA → `CanDisplay` false, no code display even on initial selection.
2. Absent exact target/wrong digest/stale revision → no target for navigation;
   an exact current selection still resolves. Current published diagnostics
   do not contain a typed artifact SHA and line span, hence no clickable jump.

`RtlS05Smoke` is synthetic/test-only. This change adds just two `Check`
calls to the existing smoke file; it does not create a second harness.

## Tests / CI / deferred acceptance

- Local Windows .NET 11 build: **NotRun** (environment unavailable).
- Existing UIv2 smoke: **NotRun locally**. GitHub Actions pull-request run
  [44201653566](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44201653566)
  (`UIv2 Windows build and smoke`) reported **failure** for job `build`,
  but the job steps API returned `[]` and logs returned HTTP 404
  `BlobNotFound`. **Infrastructure/Unknown; no build/smoke steps
  confirmed executed.** Do not classify this as compiler or assertion failure.
- External-tools PR run
  [44201653705](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44201653705)
  likewise ended **failure** with `[]` job steps and unavailable 404 job log;
  **Infrastructure/Unknown**, not EDA/tool-test evidence.
- Windows native keyboard, accessibility/UIA/Narrator, High Contrast,
  DPI 100/125/150/200, screenshots, actual producer bundle and zero-process
  instrumentation: **deferred / NotRun**, not a prerequisite for Draft PR.
- Proof, producer source-span admission, lint or synthesis: **NotRun / Blocked**;
  `exit 0` is never evidence of equivalence.

## Open follow-ups

Producer-owned versioned RTL target span with both identity digests;
artifact-bound positional diagnostic schema; shared shell artifact tabs/split;
pinned, explicit one-use Verible/Slang/Yosys handoff after UXV2-TOOLS isolation
gate; Windows-native acceptance for actual bundles.
