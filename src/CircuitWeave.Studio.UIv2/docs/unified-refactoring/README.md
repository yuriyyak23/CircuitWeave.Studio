# UIv2 · архитектурные требования

Действующие приоритеты, поддерживаемые маршруты и открытые проверки ведутся в [дорожной карте](../unified-refactoring-v2/README.md). Ниже сохраняются исходные требования и критерии этапов.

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

Работать небольшими проверяемыми срезами; статус каждого задаётся свежим evidence в v2 traceability. UIv2 preference v2 сохраняет только requested mode и передаёт его coordinator; smoke 2026-12-07 прошёл 1,446 checks, exit 0 (актуальные log/hash — в v2 traceability). Валидная v1 preference без mode остаётся LegacyStrict, структурно некорректная v1 отказывает как Invalid. Это не включает producer route: P/E/Q остаются Blocked/NotRun до одобренной Core/HB связки и атомарной привязки результата к публикации. ADR-0023 остаётся Proposed; legacy omission сохраняет strict semantics и не означает Qualification. Изменения этого документа сами по себе не утверждают wire contract или acceptance.

Старые strategy/migration, P0–P10, EXT и общие планы сохраняются; этот каталог уточняет очередность и UIv2 implementation slices. При конфликте о допуске кандидата руководствоваться принятыми решениями политики Core после их реализации; неизменные semantic/security/independent acceptance gates имеют приоритет. Не менять Golden, производственные артефакты, чужие репозитории и branch protections без отдельного согласованного PR.
