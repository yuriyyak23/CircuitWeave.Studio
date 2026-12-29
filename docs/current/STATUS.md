> **CURRENT STATUS (2026-12-30).** Current Studio status is governed by RepairPlan handoffs and CWFunctionalGapPlan. Studio Integration `0376e142a9f7635104bd4014ded0eb942082192e` remains CandidateOnly pending Host custody and approved same-attempt inputs. Historical hashes and statuses do not establish current WriterReady, Integrated, runtime or qualification.`n`n# CircuitWeave Studio · текущее состояние

Сверка RepairPlan на 22.12.2026 (базовый срез); ниже дополнения от 23–26.12.2026. Studio `df2f4ad608ede18ab05af00178b98a48b091f9d5`, Core `7e6dabf62605fd62a606d517ed08d7077ec08c4f`, HardwareBridge `23507614c5ead05ee21667b907690d5034db3792`. Точка входа — UIv2. [Изменения потребителя и условия подключения](UIV2_CONSUMER_20261219.md).

| Область | Подключённый путь |
|---|---|
| C# HLS | UIv2 передаёт закреплённый запрос через существующий Host. Managed packed, RAM, explicit clocked и scheduled сверяют manifest, inventory и provenance; отдельные профили проверяют соответствующий receipt. |
| Structural и ranked RAM | Studio согласует `ram-structural-v3` и `ram-ranked-v1` с закреплённым producer. Читает Pareto, решение Core и checkpoint pins, учитывает reservations и структурные bounds в enabled edges. |
| Temporal | `temporal-structural-v1` работает с одним корнем и interface schedule. Предел запроса 4–18 enabled edges. Выбранный вариант доступен для сравнения. Producer сообщает `Unsupported` для checkpoint replay. |
| Staged publication | Явное согласие запускает exact HWIR replay через штатный `ram-compilation-v2`. Host сверяет request, snapshot, producer и lineage, включая RTL. `BackendFailed` и partial HWIR сохраняются как исход попытки. |
| Workspace | Пакет с BridgePin требует authoritative closure. Loader удерживает и проверяет manifest и артефакты до смены состояния. Отказ и отмена сохраняют последнюю принятую сессию. |
| Policy | Explicit Prototype, Engineering и Qualification блокируются по ADR-0023. Принятый в Studio RTL-кандидат сохраняет статус CandidateOnly. |
| Applied-run | Loader захватывает полный bounded комплект session/result/envelope из pinned inventory. UI показывает effectiveMode=null до независимых execution pins и authenticated parent handoff. Live WriterReady ожидается от Core Host. |
| G3 handoff/v1 | StudioG3AppliedPinSession имеет ReaderReady для bounded authenticated frame, исходного ExpectedContext, одного Consume и проверки admitted applied-run. Approved caller и защищённый provisioning session key/context с отзывом через sessionLifetime ожидаются от Core Host/HB deployment. |
| Channel intent | Optional sidecar/v1 reader сверяет exact source intent, каналы, clock/reset и raw/domain-separated HWIR pins. UI показывает EvidenceUnavailable до независимого source intent pin. Core opt-in publisher подготовлен, производственный источник intent ожидается. |
| Target review | Single review и comparison помечают числовые значения как provider-reported с недоступной классификацией estimate/measurement. Контекст сравнения и pins проверяются отдельно. Approved EDA runtime, provenance/SBOM и независимое G5 ожидаются. |

Studio запрашивает `ram-ranked-publication-v1` только по отдельному выбору для staged winner. При сохранении сохраняются исходный отчёт и внешний ответ. Повторное открытие проверяет их вместе с lineage. Для `scalar-resume-v1` ещё нет подключения к общему stage store через Capture Host. Актуальные условия перечислены в [открытых границах](BLOCKERS.md).

Подтверждена MSBuild-сборка UIv2 с SDK 11.0.101, Release x64, win-x64, --no-restore без bridge flags. Последнее свидетельство V2/V3 — 154 предупреждения и 0 ошибок на `6e1c3e6f2c3a8126d17e80b8c0339a677f7a98f2` с локальными A3 guard и тремя presentation-файлами. Свидетельство сохраняет этот срез и флаги. Live WSL, shared deployment, restart, сквозной запуск, equivalence и qualification имеют статус NotRun. Архив V1 exact replay и поставки G3/P1, независимого A3 intent и V2 EDA остаются открытыми.

[Актуальные результаты и внешние входы RepairPlan](../../../CircuitWeave-main/docs/roadmap/RepairPlan/handoff-studio.md).

[Production-вызовы и свидетельства сборки](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/STUDIO_SEARCH_HANDOFF_20261219.md)

G3 reader BuildConfirmed отдельно для Integration Release net11.0, SDK 11.0.101, --no-restore — 0 warnings/0 errors, 7.25 s на Studio 93bf2dccd9e841ba425334e1c50950369e63e03b + StudioG3AppliedPinSession.cs. Pre-move runtime lock 57bfd939311e405eccef81106d299bc966bfa2a1714be7e8d8fcb37a4e9943d7 и 335 файлов сверены статически, 0 расхождений. ProductionConnected/CrossProjectIntegrated для нового handoff Blocked, Native/Race NotRun.
G3 transport/v1 также имеет ReaderReady для StudioG3TlsReceiver.ReceiveAsync. TLS1.3/mTLS, исходный ExpectedContext, Consume/ACK и bounded TLS shutdown реализованы. Сборочные свидетельства относятся к историческим HEAD в handoff. На текущем срезе новая сборка и live acceptance не выполнялись.

## Current live status · 2026-12-23

Applied-run/v2 draft 1 ordinary Local Standard is `WriterReady` and `Integrated`. One live attempt passed Core CompilePipeline, Local store admission, CAS and `StudioTrustedPublicationAdapter` reader admission. Capability `circuitweave.csharp-hls-applied-run-capability/v1` was published from the accepted context with exact document, ledger and workspace pins. ExtendedLocal, resumed/recovery, protected G3, Native/Race and strict qualification remain separate open scopes.

### 2026-12-23 — Local capability publication blocked

Mandatory execution assessment provenance is missing. Historical Standard and ExtendedLocal transport receipts are retained. The live caller returns AppliedRunAuthorityUnavailable before CAS and the capability paths have been withdrawn.

### 2026-12-23 — fresh Windows Local capability restored

Standard and ExtendedLocal completed live CAS and Studio reader acceptance with assessed mandatory checks. ExtendedLocal native observations remain NotRun. Resumed and independently qualified routes remain open.

## Whole Intel 8080 CPU · 2026-12-26

[Актуальный демонстрационный проект](../../samples/Actual8080/README.md) · [RTL и физический артефакт SKY130 HD](../../whole8080-sky130-rtl.zip).

| Область | Свидетельство / граница |
|---|---|
| C# → HWIR → SystemVerilog | SDK export 25.12: 12 источников, выбранный `ClockedCpuExecute.Tick`, один top `actual8080_clocked_execute`; `ExplicitFilesOnly / CandidateOnly`. Yosys check и reader acceptance зафиксированы. |
| UIv2 | Зафиксирован локальный запуск Release с manifest `af308191c1caa660631a6d53b3cefbeb8f58810307da8dc14c94174e005bd222`. Целевой каталог opener отсутствует в Git на срезе `bb201a5664b85577d22f480aef53e046fdf8ba58`; нужен проверенный комплект или новый export. |
| RTL | ZIP содержит `rtl/transition.sv` (329 275 B), SHA-256 `cf706eef82cb7c150c68c455f5890290eccfbdc64f3f301a3211077745fe5336`, совпадающий с SDK export. |
| External physical experiment | SKY130 HD / OpenROAD: 3 374 mapped instances, 21 705.818 µm² cell area, die 330 × 330 µm, `DetailedRouteComplete`, 0 reported final routing violations; DEF и PNG в ZIP. |
| Timing | 20 ns target, worst slack +5.13 ns, critical path 14.75 ns; estimated global-routing parasitics, ideal clock, pre-CTS. Не signoff. |
| Simulation / verification | Исторические четырёхсторонние сравнения: 81/256 opcode bytes, 3 110 retire observations; не новая проверка RTL из ZIP. Полная equivalence и qualification не установлены. |
| Host / S08 | Свежий Host capture отказал на `/sourcelink` до Core; SDK не предоставляет Local authority. Встроенный OpenROAD provider блокирует packed root и использует недостаточный floorplan; внешний результат не является admitted S08 report. |

Точные pins, состав архива, условия запуска и границы доказательств — в [руководстве Whole CPU](../../samples/Actual8080/README.md). Эта запись уточняет датированный handoff: отдельный внешний route завершён, но Studio admission физического отчёта, полный semantic replay, trusted producer provenance и ASIC signoff остаются открытыми. Сборка или повторный EDA run при обновлении документации не выполнялись.
