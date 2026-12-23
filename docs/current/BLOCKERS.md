# Открытые границы Studio

Сверено 22.12.2026 по текущим production-путям и обоим handoff-журналам RepairPlan. Runtime acceptance и Native/Race имеют статус NotRun.

| Владелец | Условие закрытия |
|---|---|
| Studio, Core, HB | На согласованных pins выполнить structural v3 → exact staged publication → accepted workspace → authoritative reopen. Зафиксировать отказ при stale pins, отмене и недоступной authority. |
| Core и Studio · ADR-0023 / F06 / RF6-F03 | Закрепить execution isolation, requested/applied mode, session/result, run и manifest в атомарном producer contract. Для Qualification требуется независимое решение. |
| HB и Core · Actual8080 ADC | Замкнуть SDK, imports, packages и generator inputs. Получить доверенную execution-bound attestation на свежем захвате. |
| Studio + Core · ранжирование RAM | Подтвердить на закреплённом образе opt-in ram-ranked-publication-v1, повторное открытие и exact replay с исходным ranked-report.json. Проверить отказ при несовпадении report, invocation, lineage и manifest. |
| Core · temporal exploration | Определить отдельный checkpoint contract для точного replay выбранного temporal варианта. Текущий discovery сообщает Unsupported. |
| Studio + HB · scalar resume и restart | Подключить discovery scalar-resume-v1, передавать Semantic/Bir stage keys и закреплённый schedule в общий HB workspace. Для отдельной команды reopen владелец deployment должен передать в AttachCatalog approved reuse pins, deployment pins и acquireCurrent. Сборка с SDK и reacquire после restart не подтверждены. |
| HB · повторное открытие RAM | Для `CSharpHlsBridgeWorkspace.CatalogSession.OpenPhysical` подтвердить на закреплённом SDK выдачу BIR, Architecture и HWIR в рамках одной аренды с проверкой исходного project pin и retention id. При отказе authority исключать пакет из сравнения. Если отказ относится к активному пакету, сохранять последний принятый снимок с отметкой stale. |
| Studio · S06–S08 | Подтвердить привязку simulation, waveform и functional/temporal evidence к exact design. Для target flow требуются закреплённые инструменты, входы и результат запуска. |
| Core Host / protected parent · P2 | Передать live WriterReady и authenticated исходные invocation/attempt/manifest, independent envelope digest и StudioRunPolicyRequestPins/StudioAppliedRunPinsV1. Closed inventory discovery подключено. До поставки UI показывает effectiveMode=null, explicit режимы получают typed refusal. |
| Core Export / intent owner · A3 | Передать исходные csharp-hls-sequential-intent/v1 bytes с независимо утверждённым SHA и подключить согласованный opt-in publisher. ReaderReady Studio проверяет sidecar и raw/domain-separated HWIR pins. Физический mapping и external IP digest/authority provenance требуют отдельных поставщиков. |
| Studio Publishing / Core comparison · V1 | Предоставить production variant.cw-ram, исходный BIR, ordered comparison и bounded prefix, producer/runtime pins и ожидаемые exact replay bytes того же профиля. В проверенных каталогах архив не найден. |
| EDA supplier · V2 | Поставить approved OpenROAD package/license, ELF/Tcl/library closure, runtime lock, provenance/SBOM и точный PDK collateral. В HybridCPU/physical-experiment/asic production lock/runtime отсутствуют. Отдельный Actual8080 openroad-proposed.lock.json fe1f321f… и runtime inventory статически сверены Core; profile должен быть выбран явно, supplier approval для этого tuple ещё отсутствует. |
| Независимый квалификатор · V3/G5 | Выдать решение по exact реализациям после применимых V1/V2/A2/U3/P2. До него сохраняются CandidateOnly и отдельные статусы structural, provider-reported и measured evidence. |
| Core/HB и Studio · COST1/COST2 | После R1/R2 согласовать одну операцию, correlation ID, одинаковые входы, pins и applied policy, затем собрать сопоставимую серию. Retain/Replace measurement correlation подключена, сквозной baseline ожидается. |

[Действующий план Studio](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/README.md) · [RepairPlan handoff Studio](../../../CircuitWeave-main/docs/roadmap/RepairPlan/handoff-studio.md) · [Очередь Core, HB и Studio](../../../CircuitWeave-main/docs/TODO.md)

G3 handoff/v1 и transport/v1 имеют ReaderReady для StudioG3AppliedPinSession и StudioG3TlsReceiver. Core Host/HB deployment должен предоставить approved Linux parent/caller, interpreter/dependency closure, authority callbacks и защищённый provisioning свежего key/ExpectedContext. Отзыв завершает Studio sessionLifetime и Linux lease. Pre-move bundle 57bfd939311e405eccef81106d299bc966bfa2a1714be7e8d8fcb37a4e9943d7 сверён по всем 335 файлам, но live authority отсутствует. P2 и live X2/U3/COST1 остаются зависимыми.
## Updated P2 status · 2026-12-23

The prior Core Host / protected parent P2 blocker is closed for ordinary Local Standard by the live caller and capability artifact recorded in the RepairPlan handoffs. Remaining blockers are resumed/recovery and fault/concurrency evidence, protected G3 deployment, independent qualification, channel intent and EDA supplier inputs. LegacyStrict and typed refusal remain the rollback path for those scopes.

### 2026-12-23 — Local capability publication blocked

Mandatory execution assessment provenance is missing. Historical Standard and ExtendedLocal transport receipts are retained. The live caller returns AppliedRunAuthorityUnavailable before CAS and the capability paths have been withdrawn.

### 2026-12-23 — fresh Windows Local capability restored

Standard and ExtendedLocal completed live CAS and Studio reader acceptance with assessed mandatory checks. ExtendedLocal native observations remain NotRun. Resumed and independently qualified routes remain open.
