# 00 — Исходное состояние и блокеры

[README](README.md) · [F0](01_FOUNDATION.md)

## Закреплённая база

Повторная проверка GitHub master 2026-12-07:

| Репозиторий | HEAD (UTC) | Назначение |
|---|---|---|
| Studio | [f7da9cbcca4cdeb61a275f092233aed675ca6620](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/f7da9cbcca4cdeb61a275f092233aed675ca6620), 14:52:54 | Целевая база документации |
| Core | [32033a4402ea55b394beb5354cca34648953a339](https://github.com/yuriyyak23/CircuitWeave/commit/32033a4402ea55b394beb5354cca34648953a339), 14:52:42 | Семантика, policy, canonical HWIR/RTL, publisher |
| HB | [7dbae8a4f4798d31eff3224038de9abe684b58da](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/7dbae8a4f4798d31eff3224038de9abe684b58da), 2026-12-06 22:23:34 | Capture, compiler inputs |

Studio open PR list empty at read; no local workspace inspected. All three master refs reported unprotected; branch state is not a qualification decision. Recheck HEAD/open PR/issues before each implementation PR; pins here are historical anchors, not floating acceptance.

## Реальные точки изменения

| Компонент | Состояние на базе |
|---|---|
| [UiPreferenceStore](../../Settings/UiPreferenceStore.cs), [RunPolicyPresentation](../../Safety/RunPolicyPresentation.cs) | v2 requested-mode preference уже реализован; валидный v1 без mode = LegacyStrict; invalid отдельно. Effective mode не установлен |
| [StudioRoot](../../Application/StudioRoot.cs), [HardwareSourceExportDialog](../../Import/HardwareSourceExportDialog.cs), [CSharpHlsBuildCoordinator](../../Import/CSharpHlsBuildCoordinator.cs) | Передача запроса уже существует; все три coordinator entry points проверяют RequireAvailableRoute до host/approval |
| [CSharpHlsRunPolicyCompatibility](../../../CircuitWeave.Studio.Integration/CSharpHlsRunPolicyCompatibility.cs), [Reader](../../../CircuitWeave.Studio.Integration/CSharpHlsRunPolicyReader.cs) | Typed refusal и bounded reader; AssessRoute допускает только legacy omission, явный P/E/Q = PolicyPublicationUnavailable |
| [CSharpHlsProducerHost](../../../CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs), [CaptureHost](../../../CircuitWeave.Studio.ToolProviders/External/CSharpHlsProjectCaptureHost.cs) | Существующие host boundaries; не заменять |
| [Handoff](../../Import/CSharpHlsPublicationHandoff.cs), [Gateway](../../Services/ReadOnlyProjectGateway.cs), [Loader](../../../CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs), [Coordinator](../../Services/WorkspaceLoadCoordinator.cs), [AcceptedWorkspaceState](../../State/AcceptedWorkspaceState.cs) | Штатный путь существует; raw candidate handoff не publication; last-good retention проверяется отрицательными тестами |
| [Core CLI L200–213](https://github.com/yuriyyak23/CircuitWeave/blob/32033a4402ea55b394beb5354cca34648953a339/src/CircuitWeave.Cli/CSharpHlsProduceCommand.cs#L200-L213) | CWHLS2010: даже корректный explicit P отказывается без run-bound isolation receipt; E/Q NotRun |
| [ADR-0023](https://github.com/yuriyyak23/CircuitWeave/blob/32033a4402ea55b394beb5354cca34648953a339/docs/adr/ADR-0023-validation-modes.md) | Proposed, P-01–06 Pending; никакой UI не вправе объявить Accepted |
| [HB compatibility](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/7dbae8a4f4798d31eff3224038de9abe684b58da/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/compatibility.json) | Не доказана актуальная paired transport activation |

## CI — факты последнего аудита

| Gate | Наблюдение / retry |
|---|---|
| [Studio Windows](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47847294670/job/146726366076) | Release x64, native harness build, lifecycle/reload/security/integration/consumer PASS; run-policy и pure contract FAIL: shared Engineering fixture bytes are exact. GUI NotRun |
| [Studio EXT](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47847294654/job/146726365936) | fake-runner/EXT11/EXT15 selftest PASS; pure contract FAIL; [actual package](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47847294654/job/146726365912) FAIL: app/createdump.exe |
| [Core scaffold](https://github.com/yuriyyak23/CircuitWeave/actions/runs/47847222224/job/146726099707) | architecture build/smokes PASS; atomic publication AssertionError, downstream schema/consumer skipped. [Workflow](https://github.com/yuriyyak23/CircuitWeave/blob/32033a4402ea55b394beb5354cca34648953a339/.github/workflows/net11-scaffold.yml#L94-L141) references old hyphenated Studio repo and old pin; old repo returned 404 to audit connection, may be inaccessible rather than absent |
| [Core P15](https://github.com/yuriyyak23/CircuitWeave/actions/runs/47847222407/job/146726100062) | 15 tests PASS; live audit P15E_STALE_IMPLEMENTATION G1-V03-002 HardwareManifestCodec.cs |
| Core other | CW-INT-01/P04/P06/P14 passed scoped tests; EXT-CW03/10 failed with zero jobs. No transfer to RTL qualification. Full new CWINT06 exact-head execution not independently established |
| HB (previous audit, unchanged SHA) | [HB-INT-05](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/47709835420) source-size drift; [HB-INT-06](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/47709835441) Companion missing IR.Artifacts symbols; paired preflight UnprotectedMasterRef. Recheck whether Companion is actually required for chosen generic capture; no artificial dependency |

Engineering fixture Git LF hashes match expected constants (session 298 bytes, result 501 bytes); CRLF changes SHA. Windows checkout/copy normalization is a hypothesis, actual CI output bytes not obtained. Atomic publication candidateOnly vs blocked status mismatch is likewise a hypothesis until actual build-state JSON retained. Do not relax tests to obtain PASS.

## Реальный Intel 8080

[Core STATUS](https://github.com/yuriyyak23/CircuitWeave/blob/32033a4402ea55b394beb5354cca34648953a339/docs/current/STATUS.md#L3-L15), [Studio STATUS](../../../../docs/current/STATUS.md), [evidence index](../../../../samples/HybridCPU/Intel8080-current-evidence-v1.json).

Documented latest diagnostic run 20261207T103735363Z-ec2ba5d8c053464fb4f501bc2b1fa153: 9 sources, 176 refs, 10 analyzers, 19 defines; GetLow selected. Manifest pin b29ecc19f86c14f955ebcbad9c2616b9f835dbe97ca293398305283e4c7647ff. Local restore/build reported pass; GetHigh/GetValue independently compared in local harness by report. Raw fresh manifest/crosswalk and logs returned 404 in GitHub-only audit, so EvidenceUnavailable to independent reviewer. Historical 2026-12-02 publication is separate; never reuse as fresh proof.

Ten raw analyzer images reportedly present; only two diagnostic analyzers in evaluated GeneratorInputs; seven generators + one support dependency missing from evaluated record; four AssemblyRef dependency images unbound. Crosswalk diagnostic Refused/Incomplete, accepted=false, DependencyClosure=NotEvaluated. Csc launch != consumption; consumption NotRun. SDK closure false, sourceRevision NotEstablished, zero-output unsigned; CWHLS1017 remains. CWHLS2010 / CWHLS2105 / HWC0709 remain applicable. Fresh canonical HWIR, MLIR, RTL, publication, loader, native GUI NotRun; Source→RTL Unmapped. No fresh studio.project.json.

## Неизменные boundaries

HB observes facts; Core owns policy and semantics; Studio Integration validates compatibility, binding and loader input; ToolProviders owns execution/approval/isolation; UIv2 owns intent, orchestration, state and projections; independent verification/deployment/target owners own acceptance. No fake production success, no second loader, no UI inference of effective mode, no policy downgrade.
