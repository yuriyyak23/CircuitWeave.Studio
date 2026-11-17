# S02 stage IV — explicit accepted artifact selection and revision-safe Contract Matrix

**Date:** 2026-11-17. **Repository:** `yuriyyak23/CircuitWeave.Studio`.
**Base:** `master` at `7bcc4c2c6a28d7d10971577e55ea5398980f77c9`;
previous S02 [PR #23](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/23)
is confirmed merged and the application reportedly launches.

**Status:** Stage IV implementation committed in the PR branch, but **native
Windows build/smoke/UIA, visual and security instrumentation are NotRun / not
verified by this author**. Do not mark S02-B/C/D complete or claim hardware
acceptance. This report accompanies the in-place
[phase strategy update](strategy/02-BINDINGS.md).

## Actual problem and scope

A `StudioWorkspaceSession` could legitimately contain several
`hardwareBindings` manifests and/or `toolchainLock` artifacts.
`AcceptedBindingsReader.ReadAsync` correctly refused ambiguous automatic
selection, but Contract Matrix previously offered no way to proceed. Its
disabled matrix also prevented the shared binding Inspector and reason triage
despite the manifest/lock files being loader-accepted.

Stage IV provides an **explicit user action** to select an exact manifest/lock
artifact ID pair from one accepted session. The previously unambiguous
single-manifest/zero-or-one-lock auto-inspection path remains unchanged.
No discovery of files outside accepted `StudioWorkspaceSession.Artifacts`,
no implicit joins, no fallback to the first lock, and no v0.3 parser.

## Code change ledger and design

| Files | Implementation | Trust boundary |
|---|---|---|
| `Bindings/BindingArtifactSelection.cs` (new) | Bounded inventory: up to 16 manifests and 16 locks. Exact case-sensitive ID admission, SHA-256 hex + declared length + observed SHA/size, unique loader IDs, original project references | A loader-accepted artifact without producer SHA/length is **not** admitted as a pinned explicit choice; a present lock must be expressly selected |
| `Bindings/AcceptedBindingsReader.cs` | `ReadSelectedAsync(session, manifestId, lockId, token)`; delegates to original strict `BindingsWorkspaceReader.OpenAsync` and `BindingMatrixProjection.FromInspection` | Independent re-read, bounded strict UTF-8, path checks and SHA/length revalidation, typed v0.2/v0.1 only; still not handle-pinned atomic capture |
| `Application/StudioRoot.cs` | Owns `ProjectLoadGate` for choice requests independently from publication load; passes callback to S02, clears stale Inspector before reading, checks same session *reference* and revision after await, rejects stale results and cancels on reopen/Cancel | No old revision or project can overwrite current binding selection; no tool process |
| `Pages/WorkspaceRouter.cs`, `Pages/SessionPageProps.cs` | Extends only S02 props with `SelectArtifacts` and `ArtifactChoiceBusy` | Other routes and their callback semantics unchanged |
| `Views/BindingsWorkspacePage.cs` | Native `ComboBox` manifest and lock picker when ambiguous, displayed short observed digest, explicit `Inspect pair` action, persistent active matrix identity, useful refusal text | Choices never imply resolver success or IP qualification; normal pagination/triage/Inspector remains |
| `Views/BindingsLockComparePanel.cs` | Reset compare busy state and CTS pointer upon A/B selection change, cancel previous request and permit immediate subsequent user action | Old comparison never writes a result after invalidation |
| `tests/CircuitWeave.Studio.UIv2.Smoke/BindingArtifactChoiceChecks.cs` (new); `BindingMatrixChecks.cs` | Pure TEST-ONLY fixtures for two manifests + two locks, explicit ID, absent lock, malformed SHA/length, unpinned source, duplicated ID, wrong-case, missing project ownership and >16 items | Tests do not attest real hardware, source mapping or tool availability |

### Operator journey

1. Load a real `cwstudio.project/v1` through the existing loader.
2. On **Bindings & IP → Contract Matrix** (or Diagnostic triage), if
   multiple manifests/locks are present, use the native **Manifest ID / SHA**
   and **Lock ID / SHA** controls. IDs in the menus are *loader-accepted*,
   not discovered from the filesystem. Absent locks are displayed explicitly
   as `none published · unqualified`, never synthesized.
3. Click **Inspect pair** to request bounded re-read. Current Inspector
   selection clears immediately. On a failed digest, invalid path, unsupported
   schema or stale revision, display a refusal instead of retaining a falsely
   selected binding from another artifact.
4. On a successful structural inspection, the 35-row matrix and triage are
   driven by the selected `BindingMatrixSnapshot`. Clicking a row opens the
   *same shared Inspector* with exact project, revision, manifest artifact ID
   and full SHA pins. The matrix does **not** acquire an independent
   resolver/evidence authority.
5. While the explicit read is in progress, **Cancel read** invalidates the
   request epoch, clears the old matrix and Inspector binding, and displays
   `S02_CHOICE_CANCELED`. A late completion cannot repaint the canceled
   selection. The cancel control is disabled when idle.
6. **Compare admitted locks** remains separate: two explicitly chosen A/B
   sides are compared within the accepted project, without interpreting
   similar names or equal hashes as semantic equivalence. Changing A/B
   selection during a read cancels and clears stale busy state.

### Explicit negative tests expected

- 2 manifests + 2 locks never auto-choose: user may choose any pair, but
  no pair is judged compatible solely by selection.
- A selected manifest that is unpinned or has wrong observed SHA fails.
- Selected lock with changed byte length or absent project declaration fails.
- `lockId == null` accepted only when **no locks** were published.
- Duplicate loader artifact IDs and over-16 selection lists fail closed.
- Names with different case are distinct; no implicit lock based on filename.
- Switching project/revision, canceling or superseding a read cannot restore
  old rows or Inspector evidence.
- Qualifier remains `Unqualified`; `Verified` is never synthesized.

### Verification status, reproducibility and risk

Local environment in this operation has `git` but **no `dotnet` SDK** and
no Windows/WinUI test host. Source inspection and Github diff/scope checks are
not a compiler or accessibility test.

| Gate | Actual state in this authoring environment |
|---|---|
| Source edits, PR diff and old/updated reader review | **Completed (source-level)** |
| Synthetic smoke negative cases | **Written / execution NotRun locally** |
| Windows x64 restore/build + smoke | **NotRun locally; check PR Actions separately** |
| Real published two-lock HybridCPU manual walkthrough | **NotRun** |
| WinUI keyboard focus/UIA/Narrator/High Contrast/DPI | **NotRun** |
| 1366×768 / 1440×900 screenshots, 2k/4k rows p95/RSS | **NotRun** |
| Passive-route process-creation telemetry (zero external EDA) | **NotRun** |
| Independent RTL/IP qualification | **NotRun / not available in source contracts** |

Verified repository path for the solution:
`src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx`.

Windows 11 x64 acceptance commands:

```powershell
dotnet --info
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release
```

Attach exact Windows build + smoke logs and native screenshots with UIA,
DPI 100%, 125%, 150%, 200%, keyboard/High Contrast, p50/p95/RSS,
read-cancel/reopen tests and passive process telemetry. Do not infer a compiler
error from a job-level Github Actions `failure` with no steps/logs.

## Deferred tasks (next scoped producer/integration PR)

- Core P01/P02/P11 must supply strict admitted typed v0.3 bindings,
  v0.2 locks, resolver/evidence reason codes, port/clock/reset/latency/protocol,
  IP license and provider qualification, and bounded dependency edge IDs.
- A versioned exact relation must bind `bindingId` to both source
  and HWIR endpoint IDs + digests; Studio will then enable cross-probe.
- An immutable handle-pinned (not just hash-rechecking) reader integration
  is the remaining hostile-TOCTOU security gate.
- Full WinUI S02-D native acceptance and accessibility are **not complete**.

**No changes to CircuitWeave/Core, external tool execution, legacy WinUI,
or S01/S03–S08 feature implementations.**

## Observed GitHub Actions limitation (initial PR head)

At initial PR head `0fee8d684f9bcdf77a990137551f885fe7db5155`,
[External tools no-EDA validation #44159412156](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159412156)
and [UIv2 Windows build and smoke #44159412108](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159412108)
both reported job-level **failure**. Job steps returned `[]`; job log
downloads returned **404 BlobNotFound**. No compiler diagnostic, smoke
result, runner process trace or executed test step is evidenced by
these endpoints; the root cause is **Unknown**. New head CI results must
be checked independently after final commits.
