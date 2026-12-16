## CW-AUD-49 reset fixture correction · 2026-12-16

The packed v1 positive fixture uses a 16-bit shared `resetBits` value because both declared fields are 16 bits, although `packedWidth` is 32. The shared reset contract is per-register width: every packed field must match the shared reset length. `resetBits` is a required constructor parameter despite its nullable CLR type, so omission is rejected under `RespectRequiredConstructorParameters = true`. Explicit null is accepted only for v2/v3 with a complete per-register control map and rejected for v1. `registerControls` is optional: absent or null is valid for v1, while v2/v3 validation requires a non-null complete map. Refusal cases cover omitted shared reset, explicit-null v1 reset, invalid shared reset length, null/incomplete `registerControls` for v2/v3, and invalid per-register reset width. Smoke build/runtime verification is `NotRun`: Git and `dotnet.exe` fail to start because of system resource exhaustion. Historical receipts do not verify current HEAD `a1a2fca45357f18506cbb8feb1722dfb3092d21d`.

# Состояние Studio
Обновлено 16.12.2026 по разрешённому production-коду Studio.Integration. Текущий локальный HEAD требуется проверять перед работой. WinUI исключён из проверки по инструкции пользователя.

## Реализовано
- CSharpHlsRequestEnvelopeReader принимает packed v1/v2/v3, индивидуальные reset/enable, nested field paths, receiverDomain и returnPort.
- CSharpHlsTransitionResultReader проверяет clocked/packed candidate provenance, внутренний descriptor v1/v2/v3 и pins. Поле scheduleSha256 может отсутствовать или быть null для этих профилей.
- CompiledDesignCatalog строит immutable projection по manifest/index и pinned inventory.
- Core публикует design index и root identity для direct packed/RAM.
- В Core подключены typed return/state, nested object-state, ограниченные getters/setters и exact instance helper lowering.

## Открыто
- Полный Host route v3 и принятие stateful publication.
- RAM/scheduled request/result readers и admission. Ненулевой schedule требует специального reader.
- Общий versioned receipt с manifest/request/toolchain/policy/artifact pins.
- Штатное получение isolation receipt для explicit Prototype.
- Единое operation ownership, cancellation и cleanup оставшихся маршрутов.
- Свежий unchanged stateful C# project до принятой UIv2 публикации.
- Диагностика заявленного Yosys timeout и восстановление OpenROAD closure.

CanAdmitPublication в transition diagnostic reader остаётся false. Fresh stateful E2E и native GUI в данном этапе NotRun. Прежние GetLow/GetHigh/GetValue loader receipts относятся к сохранённым CandidateOnly/StructuralOnly входам.

Последняя зафиксированная сборка Studio.Integration прошла без ошибок. При этой актуализации документации сборки, тесты и tool runs не выполнялись.

[Общий TODO](../../../CircuitWeave-main/docs/TODO.md) · [Roadmap](../roadmap/README.md) · [История](../archive/2026-12-16/current/STATUS.md)

## 2026-12-16 — CW-AUD-49 / CW-AUD-51, UIv2

На HEAD 40fed7c8476861df704d0e3430db673135601e38 выполнена сборка UIv2 smoke SDK 11.0.101, Release, `-m:1 -nr:false --no-restore -p:EnableSourceLink=false` (0 ошибок, 20 предупреждений). Штатный loader на отдельной копии GetHigh r3 прошёл 19 проверок. Handoff проверил принятие, отказ и отмену, run-policy compatibility прошёл 60 проверок, workspace load coordinator — 54. Все четыре запуска завершились с кодом 0. [Логи](../evidence/studio-uiv2-checks/20261216-40fed7c/loader.txt) и [handoff](../evidence/studio-uiv2-checks/20261216-40fed7c/csharp-hls-publication-handoff.txt), [policy](../evidence/studio-uiv2-checks/20261216-40fed7c/run-policy-compatibility.txt), [coordinator](../evidence/studio-uiv2-checks/20261216-40fed7c/workspace-load-coordinator.txt).

Shared reset v1 проверяется по ширине каждого поля. Добавлены проверки v2/v3 с индивидуальным reset, отсутствующего и противоречивого resetBits. Полный межпроектный маршрут требует отдельного production receipt. UIv2 сохраняет принятую публикацию при отказе и отмене открытия.

Read-only runtime audit завершился с кодом 2, BlockedOrEvidenceUnavailable, repairApplied=false, NotRequested. [Отчёт](../evidence/studio-uiv2-checks/20261216-40fed7c/runtime-audit.json) содержит 145666 байт, SHA-256 13f34d9abf56b31182fa79ee3cfbb8058bd24ee5525d36b5c22de4580f97d387. Python tree nextpnr не совпадает с pin, Yosys WSL имеет отсутствующие и несовпадающие файлы, sandbox отсутствует, nextpnr WSL имеет LockPinMismatch, OpenROAD/OpenSTA имеют EvidenceUnavailable. Ремонт требует точного archive SHA и per-file pins.
Pins логов

- csharp-hls-publication-handoff.txt — 88 B, SHA-256 1e7156d6fab34c7e02743343fff45ca071fd2f09d05a81957ec5f651d16a118d
- loader.txt — 2095 B, SHA-256 a4a175668a28171fa910cae7493ce353d9f657f00fad0b74326fb6efcd1dcb7e
- run-policy-compatibility.txt — 50 B, SHA-256 a5f0b9454b521b6a592bec89c87551bcc6dd27fbdfb796b25da7056aa63b6c00
- workspace-load-coordinator.txt — 38 B, SHA-256 c9b513ffc999b227103ac2e18c89a70b86ba3e322d615813963424fab1f26910

### Повторная проверка CW-AUD-49

На 40fed7c с локальным исправлением ContractTransitionResultSmoke старый positive case с пустым packed descriptor воспроизвёл Missing transition field. Он теперь использует общий валидный v1, пустой объект проверяется как отказ. Вложенный duplicate проверяется после перепривязки SHA. Оба reader прошли отдельно и в полном режиме --csharp-hls-run-policy-smoke, включая 390 случаев BaseRunPolicyBoundaryMatrix. [Лог](../evidence/studio-uiv2-checks/20261216-40fed7c/toolproviders-policy.txt) 82436 B, SHA-256 f0ad9fb445cfdc54b9462e936011483ba867ca8039362944f255e7596c4e825a.

После блокировки sourcelink.json и устаревшей промежуточной сборки использована отдельная пересборка тестового проекта с уже собранными зависимостями. Оба кода выхода 0.

~~~powershell
dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke -t:Rebuild -p:BuildProjectReferences=false -p:DebugType=none -p:Optimize=false -c Release -m:1 -nr:false --no-restore -p:EnableSourceLink=false -p:RunAnalyzers=false -p:UseSharedCompilation=false
dotnet tests/CircuitWeave.Studio.ToolProviders.Smoke/bin/Release/net11.0/CircuitWeave.Studio.ToolProviders.Smoke.dll --csharp-hls-run-policy-smoke
~~~

[Реальный запрос PairStep](../../../CircuitWeave-main/docs/current/PACKED-INTEROP-2026-12-16.md) проверен двумя production readers до границы CandidateOnly. Legacy host отказывает transition stdout. Полный live host остаётся Blocked до восстановления проверенного runtime и появления versioned receipt для transition с привязкой к политике и изоляции. Владельцы — Studio Runtime и Core/Studio Host.

## 2026-12-16 — packed port validation

Studio.Integration Release build passed with 0 warnings and 0 errors. Result provenance validation now rejects invalid or colliding packed ports and storage paths, including v3 return-port collisions. ToolProviders full smoke passed (exit 0), including ContractTransitionResultSmoke and ContractRequestEnvelopeSmoke. The rebuild used SDK 11.0.101, Release, -m:1 -nr:false --no-restore -t:Rebuild -p:BuildProjectReferences=false -p:DebugType=none -p:Optimize=false -p:EnableSourceLink=false -p:RunAnalyzers=false -p:UseSharedCompilation=false. Project references were built separately.

[Build](../evidence/studio-uiv2-checks/20261216-packed-ports/build.txt) — 356 B, SHA-256 663582c5cfdce05c734e845a0573fffa7eee65430173e637d29c55768fba329c.
[Full smoke](../evidence/studio-uiv2-checks/20261216-packed-ports/smoke.txt) — 107978 B, SHA-256 cbe8505297076c99fdbb683fadfa0e1c37c1e44ee956f72a05aad18354921c43. Executed the rebuilt ToolProviders.Smoke DLL without arguments.
## 2026-12-16 — producer lifetime

KeepPublication теперь атомарно удерживает временную публикацию или отклоняет уже освобождённый run с ObjectDisposedException. Повторный Keep до Dispose и повторный Dispose безопасны. Добавлены проверки обоих порядков вызова.

SDK 11.0.101, Release, single-node, no-restore, SourceLink/analyzers/shared compilation disabled. Сборка ToolProviders, rebuild smoke и --csharp-hls-run-policy-smoke завершились с кодом 0. [Host build](../evidence/studio-uiv2-checks/20261216-producer-lifetime/host-build.txt) — 336 B, SHA-256 fc780765dfe14b2109ad1a37de7883e66c55d4e2b4654e71d4a18adebaca0545. [Smoke build](../evidence/studio-uiv2-checks/20261216-producer-lifetime/smoke-build.txt) — 356 B, SHA-256 241758344b176a63dcba24ef71c7a312c9a1f478435be19b7b551696155123f9. [Smoke](../evidence/studio-uiv2-checks/20261216-producer-lifetime/smoke.txt) — 82436 B, SHA-256 f0ad9fb445cfdc54b9462e936011483ba867ca8039362944f255e7596c4e825a.
## 2026-12-16 — producer response JSON

Production host теперь отклоняет дублирующиеся JSON-поля во всём ответе Core, включая вложенный receipt. Добавлены отказы для дубликатов status и receipt.schema. Допуск transition к scalar publication остаётся закрытым.

ToolProviders Release build, smoke rebuild и --self-test-csharp-hls-producer-response прошли с кодом 0. SDK 11.0.101, -m:1 -nr:false --no-restore, SourceLink/analyzers/shared compilation disabled. [Host build](../evidence/studio-uiv2-checks/20261216-producer-json/host-build.txt) — 336 B, SHA-256 fb0ef5cb5dbcf10b7ce7071f6ed644440739c86f008033434249f1be0df80002. [Smoke build](../evidence/studio-uiv2-checks/20261216-producer-json/smoke-build.txt) — 356 B, SHA-256 ee873fb1f73297053746c4b39fcf3cc3cdad69dd93dbfd8d40d693be11f0e75c. [Smoke](../evidence/studio-uiv2-checks/20261216-producer-json/smoke.txt) — 104 B, SHA-256 591775fd57da0e1abe961b73d6de1e5c898485e6f9343d5c4715975b8a927963.
## 2026-12-16 — runtime archive recovery availability

Штатный read-only audit проверил архивы под CircuitWeave ExTool/packages и Studio/TempEnv по именам и SHA-256. Из 11 assets точен только slang-server linux-x64 (5162701e675e5b2cc8b43eab1b98a2af8bc2081667fc80d07aa971866bc9b867). Он не восстанавливает заблокированные WSL runtimes. CIRCT linux-x64 найден в каталоге firtool-1.160.0, SHA-256 1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823, ожидается 2a3b8a19a8884e7adf9508555346bb9107feb6aaced9ad7fdf247dbf7048a945 для firtool-1.163.0. Остальные девять архивов отсутствуют в проверенных корнях.

Полный проверенный источник для Yosys/nextpnr WSL и OpenROAD/OpenSTA с per-file pins не установлен. Штатный Verify-And-RepairRuntimeTools.ps1 реализует только read-only preflight для -Repair и сообщает EvidenceUnavailable. Ремонт не выполнялся. Ответственный — HybridCPU external-toolchain custodian (Yuriy). Повторная проверка требует точных архивов, полного per-file map и утверждённого атомарного restore с backup. [Audit](../evidence/studio-uiv2-checks/20261216-40fed7c/runtime-audit.json).
## 2026-12-16 — host profile schema gate

Исправлено принятие generator-route полей в host profile v2/v3 и преждевременное чтение указанного route profile. Группы полей теперь проверяются по версии до обращения к связанным файлам. Smoke проверяет v2/v3 с лишними route pins и v4 с неполной группой. Проверка включена в штатный ToolProviders smoke для CI.

SDK 11.0.101, Release, single-node, no-restore, SourceLink/analyzers/shared compilation disabled. Host build, smoke rebuild и полный smoke завершились с кодом 0. [Host build](../evidence/studio-uiv2-checks/20261216-host-profile/host-build.txt) — 336 B, SHA-256 932c55903eeae3547b492c4a7797028b4532f3402e8bf5df722feacfb4a99fa9. [Smoke build](../evidence/studio-uiv2-checks/20261216-host-profile/smoke-build.txt) — 356 B, SHA-256 260268c68238a55b01b0db078185d32b7d1b6d75b110c46316fe63067e309007. [Full smoke](../evidence/studio-uiv2-checks/20261216-host-profile/smoke.txt) — 108063 B, SHA-256 57d2a298bef849b6cb907fd6b9a0119429e2efa4ce1255508287b0c6a6b5faf4.
## 2026-12-16 — UIv2 producer receipt freeze

ReadOnlyProjectGateway копирует bounded producer receipt bytes синхронно до первого await. Мутация backing array во время загрузки больше не меняет байты, которые receipt reader проверяет и связывает с наблюдаемой публикацией. Сверхлимитный вход отвергается после обычной загрузки, сохраняя наблюдение для freshness logic. Добавлен deterministic gateway smoke через injected loader callback.

SDK 11.0.101, Release UIv2.Smoke build passed (0 errors, 20 existing nullable warnings). Focused --workspace-load-coordinator passed 55 checks, exit 0. [Build](../evidence/studio-uiv2-checks/20261216-receipt-freeze/build.txt) 20377 B, SHA-256 54e2428dcc56ac94d79374e2bfe763a23f70497bc76c3ff5960e0647fc044afd. [Smoke](../evidence/studio-uiv2-checks/20261216-receipt-freeze/smoke.txt) 38 B, SHA-256 4ad7f203f6975c91e945aeecbf02385a2908d3e37bde2baec3aaf66ad4344d2f.

## 2026-12-16 — UIv2 loader retention replay at f15dce2

On Studio reference f15dce22471e79fb0408439d752353adfdc7f87e, SDK 11.0.101, the complete UIv2 smoke build and runner exited 0 with 0 build warnings/errors and 3,023 checks. WorkspaceLoadCoordinatorSmoke loads a disposable copy of the ordinary sample, commits A, refuses a corrupt B, and cancels while a candidate waits at the actual binding-read barrier. It verifies A's exact session, documents, bindings, freshness and path remain retained. Further cases check same-publication receipt refusal and observed mutation. This is UIv2 ordinary-loader lifecycle evidence. Native GUI, current HybridCPU acceptance, and the fresh stateful C# HLS publication route remain NotRun. Windows skipped the temporary symlink check because link creation was denied. The combined build and runner log is [uiv2-smoke.log](../evidence/studio-uiv2-checks/f15dce22471e79fb0408439d752353adfdc7f87e/uiv2-smoke.log), 3,800 B, SHA-256 4ff2b3bf6430424a9ce3831bbce4308a2e710f18733405502527b5201e7f1946.

## 2026-12-16 — packed v3 cross-project reader recheck

On the current Studio tree, `CircuitWeave.Studio.Integration` Release build passed on SDK 11.0.101 with `-m:1 -nr:false --no-restore -p:RunAnalyzers=false` (0 warnings, 0 errors). The Core `CircuitWeave.PackedInterop` runner passed the same packed request through the Core/HB production request serializer/readers and Studio `CSharpHlsRequestEnvelopeReader`; valid v1/v2/v3 fixtures and missing, explicit-null, wrong-length, and contradictory shared-reset refusals passed. The v3 request SHA-256 was `a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb`. Result remained `CandidateOnly` and publication `Blocked`; production UI host/admission is not established, and RTL was not emitted. This reader interoperability run does not establish a fresh accepted UIv2 publication.

## 2026-12-16 — current direct UIv2 lifecycle runner

On Studio HEAD `f15dce22471e79fb0408439d752353adfdc7f87e`, direct execution of `dotnet tests/CircuitWeave.Studio.UIv2.Smoke/bin/Release/net11.0/CircuitWeave.Studio.UIv2.Smoke.dll --workspace-load-coordinator` reported `UI-STATE-04 smoke passed: 55 checks.` The full direct DLL run reported `UIv2 pure contract smoke: 3023 checks passed (no Windows GUI tested).` WorkspaceLoadCoordinatorSmoke commits publication A, refuses corrupt B, and cancels while another candidate is paused at the real binding-read barrier; A's accepted session/documents/bindings/freshness/path are retained. The complete run skipped two symlink checks because this Windows account cannot create links. This verifies the ordinary UIv2 loader lifecycle only; production fresh stateful C# HLS publication through the UIv2 host remains `NotRun`.

## Current UIv2 lifecycle replay · 2026-12-16

At Studio HEAD `f15dce22471e79fb0408439d752353adfdc7f87e`, SDK `11.0.101`, Release build of `tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj` with `-m:1 -nr:false --no-restore -p:RunAnalyzers=false -p:EnableSourceLink=false` exited 0 with 0 warnings/errors. The rebuilt runner passed `--workspace-load-coordinator` (55 checks) and the full managed smoke (3,023 checks). Accepted publication A remained retained when candidate B was refused or cancelled at the binding-read barrier. Windows symlink checks were skipped because this account cannot create links; native GUI and fresh stateful HLS publication remain NotRun. Existing same-HEAD runtime audit remains Blocked by mismatched/missing pinned EDA runtime files; no runtime repair or EDA workload was attempted. See the [runtime audit](../evidence/studio-uiv2-checks/20261216-40fed7c/runtime-audit.json) and [CW-AUD-52 receipt](CW-AUD-52-YOSYS-TIMEOUT-RECHECK-2026-12-16.md).

## Current producer-host run-policy replay · 2026-12-16

At Studio HEAD `f15dce22471e79fb0408439d752353adfdc7f87e`, SDK `11.0.101`, `CircuitWeave.Studio.ToolProviders.Smoke` Release rebuilt with exit 0 and zero warnings/errors. The rebuilt `--csharp-hls-run-policy-smoke` runner exited 0. Output covered exact argv/handshake, positive requested/effective mode resolution, shared session/result refusals, substitution and no-write policy refusals, and the 390-case `BaseRunPolicyBoundaryMatrix`. The contract receipt ancestor-symlink case was NotRun because Windows link creation was unavailable. This is the deterministic policy/host boundary suite; it does not execute the external pinned producer runtime or establish a fresh accepted stateful HLS publication. No raw stdout file was retained; the exit code and summary above were observed directly.
## Current official runtime pin audit · 2026-12-16

At Studio HEAD `f15dce22471e79fb0408439d752353adfdc7f87e`, ran the штатный read-only command `pwsh -NoProfile -File samples/HybridCPU/Verify-And-RepairRuntimeTools.ps1 -ReportPath docs/evidence/studio-uiv2-checks/20261216-host-profile/runtime-audit-current.json`. Exit 1; report 145,666 bytes, SHA-256 `7890b874d4c151dbb9b298cf5ef120020a31d154306e6a6f73a74c7d08858024`; `repairApplied=false`, `repairStatus=NotRequested`. GTKWave/Yosys/CIRCT/Icarus/VVP/Verilator/nextpnr Windows profile pins were Exact. The nextpnr Python tree had 10,535 pins and 1 SHA mismatch. WSL Yosys config map: 26/300 exact, 15 missing, 259 SHA mismatches; WSL lock: 27/304 exact, 18 length-and-SHA mismatches; pinned `bwrap` missing. OpenROAD/OpenSTA runtime trees were EvidenceUnavailable and nextpnr WSL was LockPinMismatch. Overall `BlockedOrEvidenceUnavailable`; no EDA workload was launched and no runtime/config/pin bytes were repaired.
UIv2 accepted-workspace lifecycle recheck passed 53 state, 55 coordinator and accepted/refused/cancelled HLS handoff checks; full production stateful HLS host acceptance remains open. See [UI lifecycle receipt](STATUS-recheck-2026-12-16-ui-lifecycle.md).

Earlier on Studio HEAD f15dce22471e79fb0408439d752353adfdc7f87e, `--traceability-publication` exposed a real producer/reader contract regression: direct packed production wrote design-index v3 without the required RTL location-map artifact. This was not an RTL-lineage admission decision. Core `PublishTransition` now emits the canonical map with `Unmapped` status; the current real packed v3 publication loads through UIv2 and its traceability projector, while a no-map mutation is refused. See [cross-project packed v3 receipt](../../../CircuitWeave-main/docs/current/PACKED-V3-PUBLICATION-RECHECK-2026-12-16.md) and external [positive loader log](../../../HybridCPU%20Compilers/HWEnv/TempEnv/HardwareBridge/20261216/cross-project-v3/studio-traceability-loader-final.log). Native GUI and accepted stateful HLS publication remain NotRun.

### CW-AUD-51 · packed v3 producer map contract · 2026-12-16

The real packed v3 Core publication now passes the UIv2 StudioWorkspaceLoader and traceability projection after Core added the canonical snapshot/companion-bound RTL location map with Unmapped status. UIv2 Release smoke rebuilt on SDK 11.0.101 (20 existing nullable warnings, 0 errors). --traceability-publication exited 0 with 2,125 checks; no RTL candidate endpoints or source-to-RTL lineage were claimed. A disposable manifest with the location-map reference removed passed the new --expect-traceability-refusal check (exit 0; exact v3 missing-map refusal). Evidence: [Core receipt](../../../CircuitWeave-main/docs/current/PACKED-V3-PUBLICATION-RECHECK-2026-12-16.md), [UIv2 build log](../../../HybridCPU%20Compilers/HWEnv/TempEnv/HardwareBridge/20261216/cross-project-v3/studio-ui-v2-smoke-build.log), [positive loader log](../../../HybridCPU%20Compilers/HWEnv/TempEnv/HardwareBridge/20261216/cross-project-v3/studio-traceability-loader-final.log), [strict refusal log](../../../HybridCPU%20Compilers/HWEnv/TempEnv/HardwareBridge/20261216/cross-project-v3/studio-location-map-omitted-refusal-final.log). Native GUI and accepted stateful HLS publication remain NotRun.

