# UIv2 — объединённый план рефакторинга

**Дата:** 2026-12-06. **Статус:** Planned; документ для исполнения, не подтверждение реализации. Цель: интерактивная инженерная среда C# → HWIR → RTL → моделирование → проверка → физическая реализация. Все три направления — Developer Experience, HLS Architecture, Qualification — составляют один рабочий процесс, а не три приложения.

## Основания

- [Общий roadmap CircuitWeave](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/README.md), [политика трёх режимов](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/01_POLICY.md), [Studio U0–U8](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/04_STUDIO.md), [пакеты исполнения](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), [семантические срезы](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [HLS Semantic Architecture](https://github.com/yuriyyak23/CircuitWeave/tree/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/hls-semantic-architecture).
- [Архитектура UIv2](../ARCHITECTURE.md), [решения](../../DECISIONS.md), [безопасность](../SECURITY.md), [стратегия восьми стадий](../strategy/README.md), [планы миграции](../strategy/migration/README.md), [критерии приёмки](../strategy/ACCEPTANCE.md).
- [Studio roadmap](../../../../docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md), [общий импорт C#](../../../../docs/roadmap/general-csharp-hls-import/README.md), [текущий STATUS](../../../../docs/current/STATUS.md), [блокеры](../../../../docs/current/BLOCKERS.md).
- [HardwareBridge](https://github.com/yuriyyak23/HybridCPU-Compilers/tree/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge).

Срез удалённых master: Studio [11a8d967](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/11a8d96772a7df53e84d81747cf1e70b5b226685), Core [8292c066](https://github.com/yuriyyak23/CircuitWeave/commit/8292c0664369d351c3c26be2097440f3ab47f00b) (PR #41 и #42 приняты), HB [c0c790b0](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/c0c790b0e35c8f17a4c54abc553f94db71ddba06). Сверка исходников и документации статическая; локальный Windows, runtime, fresh 8080 и сборки не выполнялись. STATUS описывает также другие локальные и retained revisions: не переносить их PASS на этот срез.

## Состав плана

| Документ | Область |
|---|---|
| [00_ARCHITECTURE.md](00_ARCHITECTURE.md) | U0: аудит, компоненты, границы ответственности, рефакторинг состояния |
| [01_MODES_AND_CONTRACTS.md](01_MODES_AND_CONTRACTS.md) | U1: Prototype/Engineering/Qualification, совместимость и статусы |
| [02_DEVELOPER_WORKFLOW.md](02_DEVELOPER_WORKFLOW.md) | U2–U3: от выбора проекта до штатной загрузки и повторного запуска |
| [03_HLS_STAGES_01_04.md](03_HLS_STAGES_01_04.md) | S01–S04: исходники, намерение, HWIR, расписания и оптимизация |
| [04_HLS_STAGES_05_08.md](04_HLS_STAGES_05_08.md) | S05–S08: RTL, моделирование, проверка, физическое проектирование |
| [05_UX_PERFORMANCE_DSE.md](05_UX_PERFORMANCE_DSE.md) | IDE, дизайн, доступность, большие данные, сравнение архитектур |
| [06_TOOLS_AND_LIFECYCLE.md](06_TOOLS_AND_LIFECYCLE.md) | Запуск инструментов, согласие, безопасность, отмена, диагностика |
| [07_EXECUTION_AND_ACCEPTANCE.md](07_EXECUTION_AND_ACCEPTANCE.md) | Пакеты PR, зависимости, тестовая матрица, выпуск и отчётность |
| [08_TRACEABILITY.md](08_TRACEABILITY.md) | Полнота относительно задания и действующих планов Studio/Core |

## Фазы

| Фаза Core | UIv2 результат | Условие выхода |
|---|---|---|
| U0 | Аудит и минимальный архитектурный договор | Инвентарь, baseline, список реальных блокеров; не ждать зелёного CI всей системы |
| U1 | Режимы и состояние, consumer-first | Legacy не регрессирует, новые обязательные контракты согласованы, отказ без downgrade |
| U2 | Реальные входы C# проекта | HB/Core передают фактический snapshot/request или точный отказ |
| U3 | Первый полноценный Prototype | Fresh supported 8080 → HWIR → native RTL → ordinary loader → native UI; отдельно HWIR-only partial |
| U4 | Поведение | S01–S04 потребляют согласованные CFG/SSA/эффекты; semantic slices S1/S2 Core |
| U5 | Время, память, планирование | S01–S04, S06 отображают подтверждённые state/time/memory/schedule projections; Core S3–S5 |
| U6 | Композиция и инструменты | Exact Design Set/top, hierarchy, IP, каналы, S05–S08 по доступным данным; Core S6/S7 |
| U7 | Engineering | Immutable replay, сравнение, тесты, lifecycle, измерения, DSE/cache; Core S8 |
| U8 | Qualification | Полный применимый пакет M6/M8, независимые доказательства, target gates и native acceptance для конкретной области |

Обозначения: U — фазы общего roadmap, S01–S08 — рабочие области Studio, S0–S8 Core — семантические срезы; не путать. M0 — получение входов, M6 — независимая проверка, M8 — публикация. U3 даёт M8-P, M6-P по запросу; M0-Q/M6-Q/M8-Q не являются общей предпосылкой Prototype. U4–U6 проектируются параллельно; U8 может квалифицировать готовый узкий срез до завершения остальных. U7 не является первым моментом обеспечения безопасности: она обязательна уже U2/U3.

## Принципы выполнения

Работать небольшими законченными PR: существующая реализация → обоснованное изменение → положительные/отрицательные тесты → наблюдение → актуализация STATUS. Не заменять работающие подсистемы архитектурой с нуля. Сохранять текущий WinUI 3/Reactor/.NET 11 и stable Studio по D-001–D-010. Новые поля/контракты только после согласования владельцев; неподдерживаемые возможности явно недоступны, не подменены заглушками. Изменения этого документа не утверждают ADR, wire schema или qualification. Все пункты нового плана пока Planned/NotRun; существующие исторические результаты сохраняют свою область.

Старые strategy/migration, P0–P10, EXT и общие планы сохраняются; этот каталог уточняет очередность и UIv2 implementation slices. При конфликте о допуске кандидата руководствоваться принятыми решениями политики Core после их реализации; неизменные semantic/security/independent acceptance gates имеют приоритет. Не менять Golden, производственные артефакты, чужие репозитории и branch protections без отдельного согласованного PR.

## Продолжение после PR #117–124

[План v2](../unified-refactoring-v2/README.md) предложен для исполнения оставшихся требований и приёмки. Архитектурная серия UI-STATE-01–07 и consumer-first UI-MODE-01/UI-COMPAT-01 принята; это не завершение всего U0–U8. После утверждения v2 его реестр определяет порядок оставшихся работ, этот каталог сохраняет исходные требования и историю.
