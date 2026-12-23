# CircuitWeave Studio · текущее состояние

Сверка RepairPlan на 22.12.2026. Studio `df2f4ad608ede18ab05af00178b98a48b091f9d5`, Core `7e6dabf62605fd62a606d517ed08d7077ec08c4f`, HardwareBridge `23507614c5ead05ee21667b907690d5034db3792`. Точка входа — UIv2. [Изменения потребителя и условия подключения](UIV2_CONSUMER_20261219.md).

| Область | Подключённый путь |
|---|---|
| C# HLS | UIv2 передаёт закреплённый запрос через существующий Host. Scalar проверяет receipt. Managed packed, RAM, explicit clocked и scheduled сверяют manifest, inventory и provenance. |
| Structural и ranked RAM | Studio согласует `ram-structural-v3` и `ram-ranked-v1` с закреплённым producer. Читает Pareto, решение Core и checkpoint pins, учитывает reservations и структурные bounds в enabled edges. |
| Temporal | `temporal-structural-v1` работает с одним scalar root и interface schedule. Предел запроса 4–18 enabled edges. Выбранный вариант доступен для сравнения. Producer сообщает `Unsupported` для checkpoint replay. |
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
