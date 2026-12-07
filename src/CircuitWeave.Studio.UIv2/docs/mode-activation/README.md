# UIv2 — пофазная активация Prototype / Engineering / Qualification

**Дата:** 2026-12-07. **Статус:** Proposed execution plan; ни один режим не активируется этим PR. Владелец плана — UIv2/Integration; владельцы межпроектных контрактов принимают решения самостоятельно.

Цель: превратить существующий consumer-first policy reader и сохранённый requested-mode preference в три реально исполняемых, проверяемых и независимо включаемых маршрута, используя один существующий capture/producer/loader/lifecycle pipeline. Первый вертикальный срез — свежий Intel 8080 GetLow(ushort), затем Engineering replay и scoped Qualification. Не строить второй компилятор, runner, loader или verifier внутри UIv2.

## Навигация

| Документ | Результат |
|---|---|
| [00_BASELINE](00_BASELINE.md) | Точные исходные SHA, фактическое состояние и blockers |
| [01_FOUNDATION](01_FOUNDATION.md) | Фаза F0: CI, contracts, regression baseline |
| [02_SHARED_MODE_PIPELINE](02_SHARED_MODE_PIPELINE.md) | Фаза F1: общий negotiated route, immutable run context, lifecycle и presentation |
| [03_PROTOTYPE](03_PROTOTYPE.md) | Фаза F2: реальный capture → HWIR → RTL → штатный loader |
| [04_ENGINEERING](04_ENGINEERING.md) | Фаза F3: frozen lock, replay, сравнение и scoped DSE |
| [05_QUALIFICATION](05_QUALIFICATION.md) | Фаза F4: независимые доказательства, authority и target gates |
| [06_NATIVE_ROLLOUT](06_NATIVE_ROLLOUT.md) | Фаза F5: native acceptance, поэтапное включение, rollback |
| [07_EXECUTION_AND_TRACEABILITY](07_EXECUTION_AND_TRACEABILITY.md) | DAG, PR slices, owners, acceptance matrix, receipt template |

## Место в существующем плане

Это детализация активации режимов, а не новый конкурирующий roadmap. Активный реестр задач остаётся [unified-refactoring-v2/08_EXECUTION_AND_ACCEPTANCE](../unified-refactoring-v2/08_EXECUTION_AND_ACCEPTANCE.md), evidence map — [09_TRACEABILITY](../unified-refactoring-v2/09_TRACEABILITY.md). Предыдущие [01_MODES_AND_CONTRACTS](../unified-refactoring/01_MODES_AND_CONTRACTS.md), [03_POLICY_AND_PROTOTYPE](../unified-refactoring-v2/03_POLICY_AND_PROTOTYPE.md), [07_ENGINEERING_DSE_QUALIFICATION](../unified-refactoring-v2/07_ENGINEERING_DSE_QUALIFICATION.md), [SECURITY](../SECURITY.md), [DECISIONS](../../DECISIONS.md) сохраняют силу. F0–F5 — локальная последовательность исполнения существующих IDs; подзадачи в этом каталоге не заменяют их и не закрывают автоматически.

## Целевые режимы

| Режим | Целевой результат | Не является |
|---|---|---|
| LegacyStrict | Существующий маршрут без параметров policy | Q, P по умолчанию или fallback |
| Prototype | Явный P; реальные семантически допустимые входы; CandidateOnly; частичный HWIR или полный RTL с честным статусом | Ослаблением required-input/integrity/isolation; квалификацией |
| Engineering | Явный E; lock фактических входов/инструментов до выполнения; replay согласованного scope | Автоматическим повышением доверия, обязательным DSE или Q |
| Qualification | Явный Q; утверждённые входы, provenance, execution и независимая authority конкретного scope | Бейджем из успешной сборки, sim или P&R; универсальным доказательством |

Validation mode не определяет Combinational, CycleExact, FixedLatency, AutoScheduled, Pipelined или Elastic. Поддержка каждой execution model устанавливается Core отдельно, для конкретного semantic profile/target, и отображается по фактам.

## Порядок включения

F0 и независимые UI/lifecycle slices F1 идут параллельно с согласованием Core/HB. F2 зависит от применимых F0/F1 и внешних capture/publisher/tool gates. F3 и F4 требуют собственных approved capabilities, не просто успешного P; узкий Q может развиваться независимо от DSE и полного E при наличии всех применимых Q gates. F5 выполняется по каждому режиму по мере готовности (не откладывать native P до полного Q). Не задерживать P из-за нерелевантной ему release packaging, DSE или полного набора V0–V7; не пропускать обязательную безопасность и семантику ради раннего UI demo.

Каждый этап завершает отдельно ревьюируемый PR с положительными и отрицательными тестами, exact SHA/receipt, blocked/NotRun и условиями повтора. Документ не даёт разрешения менять Core/HB, master, веточную защиту или подписывать/квалифицировать результат.

## Параллельное исполнение (уточнение ревью)

F0–F5 — **функциональные области и gates**, не waterfall. Семь потоков: BASE (CI), CONTRACT (общая Integration/host граница), SHELL (общий UI/lifecycle), P (capture и source/RTL), E (replay/compare), Q (evidence/authority/physical), QA (native acceptance). Координатор интеграции закрепляет ownership и handoff. Разработка при закрытой capability разрешена; реальное исполнение — только с одобренными входами, изоляцией и контрактом; release — после scoped native gate. Ни один поток не выдаёт себе production approval.

На первом проходе E/Q строят независимые read-only projections, fixture/mutation tests и описания требуемых внешних контрактов, QA готовит сценарии и измерения, P — capture diagnostics; CONTRACT/SHELL реализуют общий шов, BASE чинит applicable CI. Нельзя объявлять эти slices реальным P/E/Q. Подробный ownership, DAG, точки синхронизации, GitHub-only и PR правила: [07](07_EXECUTION_AND_TRACEABILITY.md#parallel-workstreams-and-file-ownership).
