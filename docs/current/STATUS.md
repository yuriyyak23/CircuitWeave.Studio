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