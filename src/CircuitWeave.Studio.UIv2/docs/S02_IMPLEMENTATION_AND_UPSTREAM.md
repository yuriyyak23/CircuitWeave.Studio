# S02 — Bindings & IP UIv2 vertical slice (Draft PR)

Status: **implemented in source; Windows build/GUI/QA NotRun until actual runner evidence**.
Scope: `src/CircuitWeave.Studio.UIv2`, with a project reference to the *existing*
`CircuitWeave.Studio.BindingsExplorer`. CircuitWeave/Core is unchanged.

## Verified master baseline (17 November 2026)

- `Views/BindingsWorkspacePage.cs` showed up to 50 accepted artifact IDs; it
  did not read binding entries, lock relations, provider or temporal intent.
- `Integration/StudioWorkspaceSession.cs` publishes accepted
  `StudioArtifactInspection` (artifact ID, kind, inspected SHA and length),
  but no independent binding resolution or IP evidence gate results.
- The existing `BindingsWorkspaceReader` and `BindingsManifestInspector`
  parse strict bounded `hwbindings/v0.2` and `hwbindings.lock/v0.1`.
  They detect duplicate IDs, structural errors, digest mismatch, lock drift
  and missing/uncheckable source pins. Its authoring `verified` is **never**
  `VerifiedEvidence`. Readers do not execute project hooks.
- CircuitWeave/Core also implements v0.3 typed port/clock/protocol authoring
  models and a separate resolution/evidence gate. That data is **not** a
  Studio-published independently qualified S02 contract through the current
  consumer reader. A UIv2 parser for arbitrary v0.3 files is not added.

## Actual implemented UI slice

1. Existing `StudioWorkspaceLoader` accepts the explicitly chosen
   `studio.project.json` and its artifact bytes before S02 inspection.
2. `AcceptedBindingsReader` selects **one exact** admitted hardwareBindings
   manifest and **zero or one** unambiguous admitted toolchainLock artifact.
   Ambiguous IDs are *Blocked*; it never chooses by filename or reads live
   C# sources. It reuses the bounded reader and checks its actual read SHA-256
   against `StudioArtifactInspection.ActualSha256`; mismatches become *Stale*
   without presenting rows. The whole call is under the existing
   cancellation/latest-request-wins load gate.
3. `BindingMatrixProjection` supplies bounded, sorted and filterable typed
   authoring rows (max 2,000 rows, 35 per page), independent
   `Unqualified` for every row, with *Proposed / Blocked / Unknown*
   **display** states. Blocked reasons are labeled either as reader-derived
   lock state or as **producer-authored text**, never an independent validator.
4. A compact Contract Matrix shows exact source signature, binding target,
   provider/version, published result width, clock/reset, latency, exact
   lock byte-digest preview, resolution and qualification. A row opens the
   shared Inspector with full artifact SHA, source and lock details,
   authoring reason, status and unqualified disclaimer.
5. Navigation to Sources, HWIR and Tool Center is **manual**; it does not
   infer source↔IP↔HWIR relations by string similarity. The existing
   read-only Tool Center remains passive. The existing shell/legacy Studio
   stays intact. Matrix search/filter state is keyed by project+revision;
   selected binding is keyed by project/revision/artifactId/digest/viewKind.
6. NoProject, NoArtifact, Unsupported, Blocked, Stale, cancellation and
   unqualified inputs have visibly distinct fallback paths. The original
   session is retained on rejected reload.

### Important limitations / honest empty states

- `hwbindings/v0.2` has `resultWidth`, but **no typed ports/interface,
  protocol, IP license or dependency graph**, and no independently admitted
  qualification status. Those cells explicitly show N/A rather than inferred
  details; all `Qualified` filter results are empty.
- The current consumer does not support typed v0.3 projection or
  independent per-binding reason codes (ambiguous overload, width/protocol/
  clock/reset/latency, unknown provider/license, cycle). Those failures
  must be published by a versioned Core/Studio producer contract; an authored
  free-text block reason is not promoted to authoritative diagnostics.
- Exact source-to-HWIR navigation needs a separately published relation
  with both-side digests; stage shortcuts are not cross-probe.
- The shared TabView remains **one tab per stage**; exact artifact-level tabs
  and same-revision two-document comparison are future shared shell work.
  This slice binds row selection to exact project/revision/artifact/digest.
- Two-lock compare requires independently accepted, explicitly selected
  lock sides. Automatic selection is currently refused for multiple locks.
  A read-only diff view is a follow-up; no implicit lock joining.
- Existing FuseSoC/Bender/Edalize/SystemRDL/PeakRDL readers are not invoked
  from UIv2 S02 in this slice. No new executable/YAML/hook/URL reader added.
- Bounded paging is implemented but native WinUI virtualization, actual
  native UIA/Narrator/high-contrast/DPI screenshots, p95 latency and
  cancellation under large real datasets have not been measured.

## Follow-up slices (separate changes)

- **S02-B consumer contract**: opt-in versioned v0.3 reader support, typed
  ports, protocol, timing and lock diff with exact pinned sides; reject schema
  downgrade, duplicate identity, stale digest, invalid reference cycles.
- **Producer dependency (CircuitWeave/Core, separate authorization/PR)**:
  publish exact resolved binding scope, port and temporal compatibility
  diagnostic code, IP provider/license pin, target, dependency graph and
  independently admitted evidence verdict. Each reason must include exact
  artifact+digest+producer code; no authority derived in Studio.
- **S02-C UI integration**: exact source/HWIR selection through published
  relation IDs only, bounded per-IP details, passive reader handoff to
  *existing* SystemRDL/FuseSoC/Bender/Edalize consumers.
- **S02-D native QA**: Windows UI layout 1366×768 and 1440×900,
  system/light/dark/high contrast, DPI 100/125/150/200%, keyboard/Ctrl+F,
  UIA/Narrator, screenshot baseline and named-host p95 metrics; verify zero
  processes launched on all passive routes, real 2,000-row budget and cancellation.

## QA and evidence

Portable smoke fixture is **synthetic / test-only**. It checks exact
manifest+lock SHA, duplicate binding ID refusal, no lock, stale lock,
uncheckable lock, an authored blocked reason, no producer-`verified`
promotion, absent ports/protocol, search and stale selection/revision.

Existing `tests/CircuitWeave.Studio.BindingsExplorer.Smoke` exercises
parser-level invalid schema/duplicates/digest/path/oversize/UTF-8 and
other refusal cases. Neither suite is hardware verification.

Environment used for this PR: Linux, no `dotnet` installed, no WinUI
runtime, no real publication artifact or native screenshot host.
**Do not mark test/build/GUI/verification PASS on source inspection alone.**

Commands to run from repo root, on Windows x64 with `global.json` SDK
11.0.100, supported Windows SDK and project pinned packages:

```powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release
```

Status after PR-triggered CI: **two GitHub Actions workflows returned FAIL at job level**:
\`UIv2 Windows build and smoke\` and \`External tools no-EDA validation\`.
The GitHub Actions jobs expose **no step list or job logs**, so this does NOT
establish that restore, compilation, smoke or external EDA actually ran;
classify **build Blocked / outcome not established**, portable smoke
**NotRun/not evidenced**, GUI **NotRun**, external tools **NotRun**, independent
hardware verification **NotRun**. See GitHub Actions run details on PR #7;
rerun on a provisioned Windows worker and attach step-by-step logs before
marking PASS. No screenshots or p95 measurements.
