# Windows CI and publication consumer recheck — 2026-11-23

Studio HEAD: `6dc41b37c8da8bd64cc55be836bc911a641af86a`; working tree dirty. These are local tests against that dirty tree, not a clean checkout or hosted CI run. Core HEAD: `23c01bf5baeb1377a1317e2523a25f96713a1c75` (dirty, read-only). HardwareBridge HEAD: `2be1784125193911ea635cbf4ce0661b0b4a4bda` (dirty, read-only). Environment: Windows 10.0.26300 x64, .NET SDK `11.0.100`.

## Local workflow commands

- `dotnet restore CircuitWeave.Studio.UIv2.slnx` — PASS.
- `dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore` — PASS, 0 errors and 83 warnings.
- `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release` — PASS, 1,044 checks.
- `dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke -c Release` — PASS; includes last-good retention, manifest/artifact races and latest-generation handling.
- `dotnet run --project tests/CircuitWeave.Studio.WorkspaceSecurity.Smoke -c Release` — PASS; symbolic-link privilege fixture skipped, junction/hard-link and pinned-handle race cases passed.
- `dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release` — PASS.
- `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release` — PASS, 259 assertions; one symlink privilege case skipped, no EDA binary required.
- `dotnet run --project tests/CircuitWeave.Studio.EXT11.Performance/CircuitWeave.Studio.EXT11.Performance.csproj -c Release -- --test` — PASS, 24 synthetic/control groups plus temporary file I/O; not a representative EDA corpus.
- `dotnet run --project tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj -c Release -- selftest` — PASS; packaging/security negative tests, GUI not run.

Updated `.github/workflows/external-tools-gates.yml` so its Windows job restores/builds UIv2 and runs UIv2 contract + ConsumerE2E smoke. Its complete test command set was run locally as recorded above. No YAML linter is installed; `git diff --check` passes. No local `.trx`, binlog, or build/smoke log files were found. `gh` is not installed. An unauthenticated Actions API request against the configured origin returned HTTP 404; no hosted CI result can be attributed to this exact SHA. Do not treat these local command results as hosted CI.

## ConsumerE2E

The latest available Core artifact manifest is `artifacts/processor-20261114/integration-20261123/multiplyword-clean-baseline-e0fdfde/studio.project.json`, project ID `hybridcpu-multiplyword`, SHA-256 `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`. This is a clean-baseline publication, not output from current dirty Core HEAD.

- Repository sample, default ConsumerE2E mode — PASS, 9 checks.
- `--producer-candidate <manifest>` — PASS, 15 checks: HWIR remains StructuralOnly; RTL/formal are absent and execution/evidence remain Unknown.
- `--publication <manifest> hybridcpu-multiplyword` — PASS, 17 checks: exact inventory IDs/size/SHA; RTL/formal/waveform status follows artifact presence; physical is NotAssessed; no execution/tool/Verified evidence claims.
- `--reject-publication <receipt>` using current-Core receipt `artifacts/processor-20261114/csc-v4-current-core-stage-20261124/receipt.json`, SHA-256 `1c440bffaec9d3a1e4c4d981f5e8ab711fe34c4a4452ae87b24181078ad9be7` — PASS, 3 checks: nonempty receipt is rejected by `StudioWorkspaceLoader`, no session is created, and Overview remains NoProject/Unknown/NotInspected.

Follow-up against current Core dirty artifacts: `--publication <latest clean-baseline manifest> hybridcpu-multiplyword` passed 17 checks again. `--reject-publication C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\processor-root-source-capture-join-20261124\receipt.json` passed 3 checks. The Core receipt SHA-256 is `04bc1b1e9c8dbb2c4da07058de94035c319c55a3812b1c286c8d405fab819ab0`; schema `circuitweave.processor-root-source-capture-join/v1`, status `MismatchRequiresReview`, admission `NotAdmitted`. The claimed `ScalarAluOps.cs` hash (`f1726c29…`) differs from the raw captured row (`b104f577…`), though the row is included in the staged Csc closure. Studio rejects the receipt and returns no session. This records a current source-identity mismatch, not a current-Core Studio publication.

The current Core receipt is `CandidateOnly`, `Admission: NotAdmitted`, `Execution: NotEstablished`, and `Provenance: NotEstablished`; it is not a Studio publication. A scan of 478 Core manifests found no publication naming the current dirty Core SHA or the Sky130HD physical stage-chain. Therefore no same-current-Core publication was available to open in UIv2. The latest clean-baseline publication was opened natively in this recheck as recorded below; it is not current-Core output. No EDA process was launched.

## Native UIv2 publication and focus acceptance

Launched the Release x64 apphost with `--project` pointing to the latest clean-baseline manifest above. The window title was `CircuitWeave Studio — HybridCPU Golden MultiplyWord (STRUCTURAL ONLY — NOT VERIFIED) — UIv2`. Overview showed 14 HWIR nodes, no RTL/formal/waveform artifact, and Unknown execution/evidence. Physical Design showed no admitted report, `Execution: Unknown`, `Evidence: Unknown`, synthesis netlist Absent, SDC/libraries Unknown, reports/signoff NotSupported, and no pinned OpenROAD/OpenSTA. The HWIR `Graphviz unavailable` button was disabled because the active profile had no Graphviz pin. No launch occurred from opening the project, navigating stages, or opening these views. A post-check process snapshot found the UIv2 process and no matching Graphviz/Yosys/OpenROAD/OpenSTA/Magic/Netgen/Verilator/Slang executable process.

The accessibility provider returned a tree for the full window. Keyboard Tab showed a visible-focus/`focused_element` summary mismatch: on Overview, the visible outline moved from File to Hide Project Explorer while the summary kept the root pane; on HWIR, the outline moved to `04 Optimization` while the summary kept the HWIR search field. Prior QA noted possible CUA adapter divergence from Windows native focus; this is not enough to attribute a product defect or change tab order. Physical Design also clipped long inspector text at the right edge in the captured 1426×746-pixel window. These findings are in [technical debt](../technical-debt/TODO.md) as UIV2-TD-02 (attribution unresolved) and UIV2-TD-04. Narrator speech, High Contrast, display DPI, GUI last-good recovery, and further responsive sizing remain `NotRun`.

## Remaining gates

Hosted CI for this exact commit, a producer publication from the current Core SHA, and native opening/UI acceptance of that publication remain unavailable. S08 physical execution remains blocked on the owner contract and reviewed input broker described in the [External Tools queue](../roadmap/External_Tools_Integration_Queue.md). UIA/Narrator, High Contrast, DPI and GUI performance remain `NotRun` in [technical debt](../technical-debt/TODO.md).
