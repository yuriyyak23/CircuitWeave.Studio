# S02 functional stage II — admitted Bindings & IP diagnostics (17 November 2026)

**Scope:** Studio read-only UIv2 plus narrowly reused existing Studio.BindingsExplorer
contract and pure test fixtures. No CircuitWeave/Core modifications.
**Base:** `master` `ee0f999c6f9a449fb2e30d9985c6a9fd9a938757` (parent of this work);
the earlier reported `f930f05a5b777b9a62eb1b6b228f4a473823f4f1` is its parent.
**Authority:** accepted bytes are structural integrity, not qualification.
This document records *source implementation* only, not Windows acceptance.

## Agent-equivalent independent inspection ledger

Delegated subagents were **unavailable**. The following checks were performed
serially against the actual repository; they do not represent separate agent runs.

### A — Existing accepted contracts and gates

| Actual type/file | Available | Missing or non-authoritative |
|---|---|---|
| `src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs` | Project manifest `cwstudio.project/v1`, path containment/collision checks, copied immutable import, per-artifact observed SHA-256 and size, cancellation, validation of default graph | An S02 resolver/evidence publication; accepted bytes alone are not admitted source closure |
| `src/CircuitWeave.Studio.Integration/StudioWorkspaceSession.cs` | `ProjectPath`, `Project(ProjectId, Artifacts)`, `Graph`, `Artifacts`, `SourceMap`, `SourceInventory`, `CapturedSourceTexts`, `BridgeProvenance`, many non-attested producer receipts | Versioned S02 binding→source/HWIR exact relation, validated IP dependencies or independent IP evidence |
| `StudioArtifactInspection` | `Artifact(Id, Kind, RelativePath, Sha256?, ByteLength?)`, `AbsolutePath`, `ActualSha256`, `ActualSize`, `HasDeclaredDigest` | A declared hash is optional for some artifacts; compare requires *both* declared SHA and length |
| `src/CircuitWeave.Studio.BindingsExplorer/BindingsWorkspaceReader.cs` | Explicit `bindingArtifactId`/`lockArtifactId`, strict UTF-8, bounded 4 MiB path-safe read, rehash and length recheck, cancellation; no external file/process | Handle-pinned, race-proof reader of the loader's private immutable capture |
| `BindingsManifestInspector`, `BindingsModels` | Strict `hwbindings/v0.2` and `hwbindings.lock/v0.1`, canonical/lock digest checks, source pins, duplicate and invalid schema refusal | Typed v0.3 ports, clock edge/reset polarity, protocol channels, IP license/dependency/evidence claims |
| `AcceptedBindingsReader` and `BindingMatrixProjection` | One auto-unambiguous v0.2 manifest + 0/1 lock, up to 2,000 rows in the original slice (4,096 in stage II), preserved unqualified status | Previously no separately selected A/B lock diff |

The existing `StudioRoot` load gate retains the prior accepted snapshot after
refused re-open; document revision/row selection remain keyed by exact
project/revision/artifact/digest. The stage-II comparison is local to an
S02 page keyed by those same session/revision values, cancelled on disposal,
and refuses stale completion. No shared shell state was rewritten.

**Schema migration gate:** Core's `P01_BINDINGS_V03.md` specifies
`hwbindings/v0.3` with ports, channels, faults, clock and reset semantics,
and a separate **unqualified authoring** `hwbindings.lock/v0.2`.
It is not a resolver-approved replacement for v0.2/v0.1. The current
Studio reader remains strict v0.2/v0.1 and refuses v0.3 rather than dropping
mandatory fields. Versioned v0.3 admission needs a separately reviewed,
schema-exact Studio consumer adapter and published producer evidence.

### B — Legacy reuse decision

| Existing source | Decision | Why |
|---|---|---|
| `CircuitWeave.Studio.BindingsExplorer/BindingsWorkspaceReader.cs` | **reuse unchanged** | Only existing strict bounded reader may open admitted artifacts, no hooks |
| `BindingsManifestInspector.cs` and `BindingsModels.cs` | **small DTO extraction** | Expose already parsed `BindingsLockDocument` from `BindingsInspection`; no extra parser |
| `WinUI/Components/TraceabilityProjection.cs` | **adapt pattern only** | Exact node identity, ambiguity refusal, bounded table; not a bindings→HWIR join |
| `WinUI/Components/TraceabilityExplorer.cs` | **adapt UX only** | Table/paging/focus patterns; existing authority scope differs |
| `WinUI/Components/ExternalTools/IpBindingExamplePanel.cs` | **reject auto-import** | Own picker/watcher and standalone JSON; not an accepted publication |
| `.../SystemRdlSourcePanel.cs` | **reject auto-import** | Explicit raw source picker, no exact admitted IP relation |
| `.../FuseSocCorePanel.cs` | **reject auto-import** | CAPI=2 raw text only, no safe dependency execution |
| Other FuseSoC/Bender/Edalize consumers | **defer** | No published exact scoped dependency graph; never run package hooks, HTTP or scripts |

### C — Native layout / execution paths

Contract Matrix and Compare Locks are modes in the **same** S02 TabView route,
not a second shell. Matrix uses compact width, independent provider and status
filters, sortable headers (source, target, provider, numeric width, clock,
numeric latency, lock, resolution), selectable 35-row pages, density toggle,
and full SHA/reason/provenance in the existing Inspector. Qualified is empty
without independent admitted evidence. Compare has explicit Manifest A/Lock A/
Manifest B/Lock B selectors using the accepted artifact inventory; an intentional
button starts two separately SHA/length-pinned reads. A request ID,
cancellation token, current session identity and revision guard prevent stale
completions. Pure diff work is bounded to 8,192 changed IDs; UI shows 35/page,
a selected full pin comparison, and global manifest/toolchain/target/source
closure incompatibility warnings. No tools execute from S02.

**Before:** one horizontally broad matrix, single implicit lock, 420-DIP
scroll viewport, buttons for every status/sort, no comparison.
**After:** dense 475-DIP matrix, typed sort/filter + separate compare mode,
visible A/B change counts and selected pin values, no hidden merge. These are
source-layout descriptions; actual pixels and interaction are **NotRun** on
Windows, not measured screenshot outcomes.

### D — Security, negative QA and performance

Static code inspection and synthetic smoke scenarios cover: 2,000 rows;
deterministic page/sort/filter; Qualified empty; duplicate/2001 row refusal;
manifest and lock re-read drift; stale selection revision/artifact SHA;
explicit distinct lock IDs; changed/added/removed exact-ID diff; missing
lock DTO; stale canonical digest; cross-project and malformed SHA refusal;
independent scope warnings. Existing BindingsExplorer tests cover malformed
schemas, duplicate manifest/lock IDs, oversized/path/UTF-8 cases. The new
DTO assertion ensures no fabricated lock on missing input.

**NotRun locally:** `dotnet restore`, `dotnet build`, both smoke executions,
Windows 11 x64 native screenshot/UIA/Narrator/high-contrast/DPI, real HybridCPU
accepted-publication walkthrough, p95 latency, UI responsiveness, RSS,
real process-creation instrumentation, 2,000-row native scrolling. This
environment has no `dotnet`, WinUI runtime or Windows GUI. No artificial
fixtures count as qualified hardware, and no source-only review counts as PASS.
Measure and attach results in PR before making an acceptance claim.

### E — Integration audit

Modified consumer library only to expose an **already parsed** immutable lock
DTO; no new decoder, import path, resolver, registry, process spawn or arbitrary
source hook. Shared `StudioRoot`, `WorkspaceRouter`, `SessionPageProps` and
smoke `Program.cs` remain untouched. S01/S03–S08 routes, source-map projections,
legacy WinUI executable and CircuitWeave/Core are not modified. PR is Draft
and must not be merged without Windows/revision/performance QA.

## Task-by-task outcome (source state)

| S02 stage-II task | Status | Actual result / remaining gate |
|---|---|---|
| 1. Contract inventory and migration gate | **Completed** | v0.2/v0.1 pinned, v0.3 reject-by-default |
| 2. Typed v0.3 port/protocol/capability model | **Blocked** | No Studio accepted typed v0.3 consumer + qualified resolver publication; preserve N/A |
| 3. Dense matrix | **Partial** | Header sort, provider/status/search, density, 35-row paging; native UIA/p95 unmeasured |
| 4. Reason-code diagnostics | **Partial** | Exact reader lock missing/stale/uncheckable and authoring reason origin; no invented semantic mismatch code |
| 5. Compare accepted locks | **Partial** | Strict A/B in one accepted session, complete v0.1 lock entry diff, independent rehash and scope warnings; cross-project dual-session compare not supported |
| 6. IP dependency browser | **Blocked** | No producer-admitted exact dependency DTO; explicit NoData and Tool Center manual route |
| 7. Exact Source/HWIR cross-navigation | **Blocked** | No versioned two-ended digest relation; manual routes only |
| 8. Legacy reuse | **Completed** | Strict bounded reader reused, raw/picker/hook panels deliberately not embedded |
| 9. QA/performance/Windows | **Partial / NotRun** | Synthetic negative tests authored; runnable results, native measurements and screenshots NotRun |

## Producer-owned interface proposal (separate Core/contract change only)

A proposed `cwstudio.binding-resolution/v1` accepted publication must declare
`projectId`, immutable `revision`/`epoch`, `manifestArtifactId`,
`manifestByteSha256`, `lockArtifactId`, `lockByteSha256`,
`manifestSchemaVersion`, `lockSchemaVersion`, `toolchainDigest`,
`sourceClosureDigest`, `targetDigest` and bounded `bindings[]`.
Each binding needs exact `bindingId`/revision; source
(repository, commit, assembly, file digest, symbol digest, full signature);
hardware target (artifact ID, SHA-256, node/module/port ID); provider
(ID/version/package/hash and license capability); typed ports with direction,
width, signedness/four-state, clock/reset edge/polarity, latency/II,
protocol/channels, required capability; resolver-authored `diagnostics[]`
(code, severity, source property, expected/observed values, provenance)
and separately scoped `dependencies[]` edges by exact IDs. Independent
qualification belongs to a separate admitted attestation with verifier ID,
trust domain, claims/scope and bound digest; an author-provided status or
sidecar receipt must never grant it.

**Negative validation contract:** unknown schema; missing/ambiguous IDs;
duplicate provider/port/edge IDs; a changed source pin; absent/wrong
project/revision/artifact/digest; orphan target; dangling/cyclic dependencies;
conflicting width/clock/reset/protocol/latency; stale tool/provider pin;
unsupported isolation/qualification must produce explicit
Unknown/Blocked/Unqualified/Unsupported and disable cross-probe. Do not
guess an endpoint from an equal filename, symbol or module label.

## Windows validation commands and expected evidence

```powershell
dotnet --version
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release
```

Capture SDK pin, Windows host, full stdout/stderr and exit codes; screenshots
before/after (1366×768 and 1440×900, DPI 100/125/150/200), UIA/Narrator,
keyboard navigation to compare/dropdowns/sort/row/Inspector and cross-tab
stale-selection refusal; p50/p95 per action and RSS for 2,000 rows; process
start audit for all passive S02 routes; real accepted HybridCPU artifact SHA
and manifest version. If a CI workflow fails with no step log, root cause
remains **Unknown**, not a compiler diagnostic.

## PR #14 Actions observed after opening Draft

- [UIv2 Windows build and smoke — run 44144646869](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44144646869):
  **job failure**, job 134256351607. The API returned `steps=[]`; job logs
  returned HTTP 404 `BlobNotFound`.
- [External tools no-EDA validation — run 44144646539](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44144646539):
  **job failure**, job 134256350638. The API returned `steps=[]`; job logs
  returned HTTP 404 `BlobNotFound`.

These job-level failures do **not** prove compilation, smoke or EDA actually
ran. Build cause: **Unknown / blocked by unavailable step diagnostics**.
Portable smoke: **NotRun / not evidenced**. Windows GUI: **NotRun**.
External process instrumentation: **NotRun**. Re-run with a provisioned runner
and attach actual steps/logs; do not label this a compiler error without one.

- Following functional negative-test commits, latest observed head
  `f3f03caa6a2676062a7c63ec322eea35cbf8eaad` also has
  [UIv2 Windows build and smoke run 44145027628](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44145027628)
  and [External tools no-EDA run 44145027407](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44145027407)
  at job-level **failure**; both have empty API step lists, so no
  compiler/test failure diagnosis is warranted from these signals alone.
