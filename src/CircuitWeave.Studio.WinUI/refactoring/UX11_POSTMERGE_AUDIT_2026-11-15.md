# UX11 post-merge audit and bounded completion — 2026-11-15

**Historical baseline.** This audit describes the post-merge state before the
subsequent modernized Tool Center integration. Its Graphviz-only routes and
other partial rows below are preserved as history; current route coverage and
later actual version observations are recorded in
`docs/roadmap/External_Tools_Integration_Queue.md` and the follow-up in
`UX11_IMPLEMENTATION_EVIDENCE.md`.

## Baseline and merged PR verification

- Audited repository: `yuriyyak23/CircuitWeave.Studio`, `master` at initial audit `ddbcb93bd3777a05c479cff96f1c7abbf34de625`. The branch is based on this commit before final conflict reconciliation.
- PR #9 is merged: https://github.com/yuriyyak23/CircuitWeave.Studio/pull/9, merge SHA `de9484795ab228bd32f83e1843ac8b6d939386a2`, merged 2026-11-15 00:38:09 UTC.
- Normative sources re-read at `master`: `UX11-tool-center.md` (UX-189..207 exactly once), `README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`.
- Code baseline: `ToolCenterPanel.cs`, `ToolCenterProjection.cs`, `ToolCenterSmoke.cs`, `StudioWorkbench.cs`; read-only external contracts `ApprovedCapabilityPanelSession`, `ExternalToolHostSession`, `ToolExecutionReceipt`, `GraphvizRuntimeSnapshot`, `CirctRuntimeSnapshot`, `CirctVersionProbe`, `ApprovedToolBridge` and EXT10 tests.
- The preexisting Tool Center in #9 was inventory-only: Available=0 hardcoded, disabled Run, no one-use consent/receipt history; unpinned report-declared PE bytes could misleadingly appear `InspectedBinary/Installed`, despite no trusted provider/pin. This PR addresses those gaps without modifying external ToolProviders.

## Architecture and actual capability

- New WinUI-local `ToolCenterHostSession` holds exactly one `ExternalToolHostSession` and one `ApprovedCapabilityPanelSession` for **Graphviz fixed version action only** (trusted operator profile, exact `-V`, host-owned work root). There is no generic argv editor, process runner, new registry, or provider sourced from a project/download report.
- Construction is **lazy** from a separate explicit `Inspect trusted Graphviz host` button. Neither opening the Center nor filtering/searching/expanding cards creates a host session or starts any EDA process. The created host session reuses the approved bridge, checks executable and Graphviz runtime hashes via existing APIs; version is not claimed observed until an actual approved invocation.
- `Approve once` is a separate UI gesture from `Run approved -V`. Consent summary shows the exact provider/action/argv/version/SHA, current accepted workspace scope, 60-second one-use expiry, time/output limits and isolation caveat. `ApprovedCapabilityPanelSession` binds approval to the revision, consumes it once and rechecks Graphviz runtime before run. No auto-approval on navigation or inspection.
- `Cancel` and `Revoke` delegate to the approved session; accepted workspace switch, watcher-stale warning, pending load and unmount cancel/dispose the host session. Host-created files use only an operator-local work root (never published artifacts), and are never recursively removed while a process may still be present.
- Only actual returned `ToolExecutionReceipt` values are shown in the bounded, **session-local** latest eight results. Status, exit code, stdout/stderr, diagnostic and truncation are receipt-derived and sanitized; elapsed is explicitly **unavailable** in the current public receipt contract. Previous receipts are retained across cancellation within the same accepted workspace. Nothing is persisted or converted to proof.
- Separate passive `DeclaredExecutableInspector` remains available. Its unpinned report-only PE observation is now `ObservedUnpinned`, **not** Installed, Configured, Available or Verified. Host `Available` is possible only for pinned Graphviz version inspection from the actual trusted host session, matching the exact profile identity.
- Existing specialized Yosys/Slang/Verible/GTKWave/formal panels, original catalog (`catalog-legacy`) and inventory (`inventory`) remain unchanged. Graphviz render/source execution, CIRCT generic execution, physical GUI and any arbitrary shell remain **BLOCKED** in this Center. No new visualizer, parser or evidence authority.

## UX-189–UX-207 coverage

| ID | Status | Implementation evidence / remaining blocker |
|---|---|---|
| UX-189 | **partial** | Read-only stage grouping and actual host-inspected Graphviz Available; no universal registry/receipt aggregation for other providers. Smoke: empty, pin, host mismatch. |
| UX-190 | **implemented** | Search title/ID/capability/operation. Smoke search. |
| UX-191 | **implemented** | HDL/Verification/Physical/Viewers/IP/CSR and unsupported filters. Smoke area separation. |
| UX-192 | **implemented** | Download-only, source-only, report-only, configured, inspected pinned PE, observed unpinned PE and host-available distinguished. Smoke rejects unpinned promotion. |
| UX-193 | **implemented** | Capability cards with purpose, permitted operation, limitations, dependency and existing-panel route. GUI NotRun. |
| UX-194 | **implemented** | Raw paths/versions/hashes in Advanced; exact hash visible again only for explicit consent. No pin algorithm changes. |
| UX-195 | **partial** | Existing GTKWave/Yosys/CIRCT/Graphviz profile runtime pin views and actual Graphviz host runtime check; other runtimes not freshly inspected by this Center. |
| UX-196 | **implemented** | Expandable, deterministic, 16-row-page pinned DLL inventory. Smoke ordering. |
| UX-197 | **partial** | Configure failure and host-inspect diagnostics separated in UI; durable diagnostic history is not supplied by bound API. |
| UX-198 | **partial** | File Inspect vs host Inspect vs one-use Run fully separated for Graphviz version only; other panels retain preexisting flows. |
| UX-199 | **partial** | Graphviz -V consent summary + explicit one-use approval bound to exact version pin, workspace revision and 60-second window; unavailable for other capabilities. |
| UX-200 | **partial** | Graphviz fixed -V uses trusted host-defined action, no user-supplied shell or argv. CIRCT/other actions only described, blocked here. |
| UX-201 | **partial** | Actual Graphviz ToolExecutionReceipt status/output/diagnostic/exit; elapsed unavailable from current receipt API (shown as such). |
| UX-202 | **partial** | Passive and Graphviz approved-run cancel/revoke, prior receipts retained; other tool-specific lifecycles unchanged. |
| UX-203 | **implemented** | Blocked prerequisites shown textually; no unsafe enablement from download/source/missing pins. |
| UX-204 | **partial** | Relative documentation and local profile help are displayed; clickable documentation routing not added. |
| UX-205 | **implemented** | Read-only no-provider state remains usable, even with null startup. |
| UX-206 | **partial** | Up to eight actual in-memory Graphviz host receipts scoped to the accepted session; no global historical receipt API. |
| UX-207 | **implemented** | Explicit CompletedUnqualified/exit-0/digest/version != HDL equivalence, independent proof, or signoff. |

**The phase is still partial**. Runtime host integration for other provider families cannot be inferred from download/catalog files, and the new native UI flow requires Windows validation before claiming completion.

## Negative tests and exact commands

WinUI-local `ToolCenterSmoke` adds projection cases: absence, stale/mismatched/wrong-PE, source-only with unrelated observed PE, failed report, unpinned report, trusted host exact pin, blocked host, stale accepted workspace, download metadata cannot become Available, runtime pin ordering, malicious native stdout controls/bidi and bounded preview. It also rejects host initialization with no project/profile. This is source-level test coverage, **not a report that the test executable ran**.

| Gate | Result in authoring environment | Command / environment |
|---|---|---|
| GitHub merged PR audit and changed-path scope | **PASS (metadata/static)** | GitHub PR #9 merged and diff checked |
| New source bracket/control and dangerous API review | **PASS (static subset)** | Delimiter balance and search for `Process.Start` in changed WinUI components; no native compilation |
| .NET 11 WinUI Release | **NotRun** | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` |
| UX11 semantic self-test | **NotRun** | `dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux11-self-test` |
| Existing Workbench.Smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke -c Release` |
| ToolProviders/EXT10 contract smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.EXT10.ToolPanels -c Release` (read-only dependency tests, no changes) |
| Actual Windows GUI, click-through, keyboard, Narrator, High Contrast, 100/150/200% DPI, large inventories/perf | **NotRun** | Requires Windows 11, .NET 11, compatible Reactor/WindowsAppSDK and actual native UI |
| Real Graphviz executable/profile and AppContainer/security behavior | **NotRun** | No pinned EDA installation or native Windows broker was used |

No build/GUI/performance/test PASS is asserted without executing it. The branch is draft until that evidence exists.

## Security invariants, limitations, rollback

- No edits outside `src/CircuitWeave.Studio.WinUI/**`; no changes to ToolProviders, underlying registry/approval gate, compiler, HardwareBridge, native sandbox/AppContainer, source execution, physical GUI, contracts, pins, schema, other tests or workflows.
- The host version action uses the existing **approved native tool bridge** only; it is *not* an AppContainer or independently qualified confinement guarantee. Slang/Yosys and physical actions remain subject to their own gates. The version-only path must not be generalized without upstream host policy.
- No I/O/Process.Start in Reactor `Render`; local host workroot initialization and file inspections occur only after explicit UI action, with cancellation and bounded files/outputs.
- Workspace update/watcher warning revokes/cancels pending intent; old tool output is never related to a new HWIR/RTL/physical artifact by name/digest guess.
- Raw hash/paths in Advanced and consent summary are diagnostics. Graphviz -V output and `CompletedUnqualified` are never source acceptance, formal proof or signoff.
- For rollback, revert only the new UX11 post-merge commit(s) or route Tools back to the unchanged `catalog-legacy`. No published HDL/HWIR/RTL/evidence, user profiles or cross-project state must be migrated.
