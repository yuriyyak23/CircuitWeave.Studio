# S02 stage III — actionable binding triage and exact lock-side context

Status: **source implemented / native Windows acceptance NotRun**.
Repo: `yuriyyak23/CircuitWeave.Studio`, branch
`feat/uiv2-s02-diagnostics-triage-iii`, base
`e0833c4a69992cad8b5f925e6ab4df22dbbfaace` (17 Nov 2026).
This is an additive follow-up to merged S02 [PR #14](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/14).
CircuitWeave/Core and legacy WinUI remain untouched.

## Contract inventory and engineering judgment

- `StudioWorkspaceLoader` admits `cwstudio.project/v1` and immutable
  artifact-byte identities into `StudioWorkspaceSession`.
- `AcceptedBindingsReader` and the existing strict `BindingsWorkspaceReader`
  admit only `hwbindings/v0.2` + `hwbindings.lock/v0.1`. The typed
  `BindingInspectorEntry` exposes exact `bindingId`, declared source/hardware
  intent, provider ID/version, width, clock/reset and latency, but **not**
  independent IP qualification or typed v0.3 ports and protocols.
- `BindingMatrixProjection` preserves `ManifestArtifactId`,
  `ManifestSha256`, revision-bound row selection and `Unqualified` status.
  A producer-authored `blockReason` is not a semantic validation verdict.
- `BindingLockComparisonProjection` validates both independently inspected
  manifest/lock pairs by byte SHA and lock scope before computing exact-ID diff.
  This increment only projects existing admitted manifest-side data for an
  exact bindingId. It does **not** assert same symbol/provider ownership
  across sides, and never guesses Source/HWIR/RTL links.

Existing consumer library is reused unchanged. No second JSON parser,
IP resolver, filesystem picker, scripts, HTTP fetch, tool host or EDA launch.

## Operator workflows implemented in source

### 1. Diagnostic triage (read-only S02 mode)

The three S02 representations are switched by one accessible native ComboBox
instead of a second full-width row of similarly weighted command buttons.
This keeps the shared MenuBar/TabView/Explorer/Inspector shell intact.

- A new S02 mode displays two compact counted tables: **exact reason codes**
  with reader-vs-author origin, and **declared provider ID/version groups**.
- Blocked/Unknown/Proposed counts and reader lock issues are derived from
  the already-accepted bounded v0.2 `BindingMatrixSnapshot`. No inferred
  IP compatibility, missing port, protocol reason or qualification.
- Clicking a reason opens Contract Matrix on that **exact code**; clicking
  a provider uses **ordinal exact ID and exact declared version**, rather than a prefix/similar-name match.
  A provider-less row gets the dedicated `Provider missing` filter.
- Exact group filters have a one-click clear operation. Free-text provider
  search remains substring matching, explicitly distinct from the exact ID/version group jump.
- The grouping projection is bounded by the existing 4,096-row table limit,
  memoized by snapshot, deterministic, and shows at most 16 groups per pane.
  Overflow is disclosed, not silently categorized or treated as proof.

### 2. Side-by-side lock impact context

- Added/Removed/Changed lock diff rows now include **A target** and
  **B target** only when each side's own accepted manifest has one exact
  bindingId. A missing manifest-side entry stays `Not in manifest`.
- Selecting a diff reveals side-specific authored source, target, width,
  provider, clock/reset, latency, and both manifest SHA-256s alongside lock
  pins. These are **separate side observations**, not a validated
  compatibility result.
- A new `TryExactIndex` gate rejects duplicate binding IDs, mismatched
  manifest row IDs/digests, inconsistent row/report counts and projection
  budget violations before exposing any context. The source/evidence
  authority and historical lock-diff guardrails remain unchanged.

### 3. Smoke defect repaired

The prior test had `large.Rows.Count == BindingMatrixProjection.MaxRows`
for a 2,000-row fixture even though `MaxRows` was raised to 4,096.
It now asserts exactly 2,000 rows and independently tests the 4,097-row
limit. Additional synthetic tests cover grouping totals/order, exact
reason/provider drill-down, prefix-collision and version-collision, missing provider, blocked
publication, duplicate binding ID, stale manifest SHA, missing side
context and no elevation to `Qualified`.

## Explicit task outcomes

| Workstream | Status | Evidence / gate |
|---|---|---|
| Accepted schema/reader inventory | **Completed** | Reuses pinned v0.2/v0.1 |
| Dense matrix, diagnostic triage and click-through | **Partial** | Coded; native UIA/p95 not measured |
| Two admitted lock comparison with side context | **Partial** | Exact IDs, pinned scope, no cross-project compare |
| Security/trust, zero new executor and source resolver | **Partial** | Code boundary reviewed; native process tracing NotRun |
| Native Windows performance/accessibility | **NotRun** | No WinUI runtime/Windows GUI in execution environment |
| v0.3 typed ports, independently qualified IP, dependency edges | **Blocked** | Producer-owned contracts not published into Studio |
| Exact Source↔Bindings↔HWIR cross-probe | **Blocked** | Requires two-sided versioned relation and digest scope |

## Negative QA and reproducibility

Synthetic fixtures are **TEST ONLY / NOT VERIFIED**. A successful DTO
projection is never evidence of correct RTL, clock compatibility, IP license,
tool execution or independent verification. No build/smoke/test is represented
as PASS based only on source inspection.

Environment for this edit: Linux container with `git`, **no dotnet SDK**,
no Windows Runtime, no native screenshot host. Thus locally:
`restore/build/portable smoke` **NotRun**, Windows GUI/UIA/Narrator/High
Contrast/DPI/p95/RSS **NotRun**, zero-process security instrumentation
**NotRun**. If Actions return a job-level failure without steps/logs,
classify cause **Unknown**, not a compiler diagnostic.

Windows 11 x64 required commands:

```powershell
dotnet --version
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release
```

Native acceptance: real SHA-pinned HybridCPU publication, 2,000-row project,
1366×768 and 1440×900 screenshots at DPI 100/125/150/200,
light/dark/high-contrast, UIA and keyboard traversal
(Contract Matrix → Diagnostic triage → reason/provider → row Inspector →
Compare Locks → exact side selection → changed row), measured p50/p95/RSS,
cancel/reopen/stale digest, and process-create telemetry proving passive routes
launch zero tools. Attach actual logs/screenshots before calling this Done.

## Follow-up upstream interface

Separate producer/contract work remains necessary for
`hwbindings/v0.3` + `hwbindings.lock/v0.2` strict admission and independently
scoped `cwstudio.binding-resolution/v1`: project/revision/artifact SHA,
binding IDs, exact source and HWIR endpoint digests, typed ports and timing,
structured reason codes, provider/license qualification, exact dependency
edges and independent verifier claim. Studio must fail closed until that
contract exists. No Studio-authored `Verified` or guessed cross-probe.
