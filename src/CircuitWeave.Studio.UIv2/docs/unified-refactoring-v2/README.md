# UIv2 — объединённый план рефакторинга v2: стабилизация и функциональная приёмка

**Обновлено:** 2026-12-07. **Статус:** активный план исполнения; это не ADR и не утверждение о приёмке. UI-STATE-01–07 и consumer-first policy reader остаются реализованными на своих точных ревизиях. UIv2 сохраняет requested-mode preference v2 и передаёт запрос в coordinator; focused smoke passed 1,446 checks, exit 0 (7,790 bytes; SHA-256 `ec1e76872add37292a8753c92a9419cb44dab7ef25dca15949fd8e848e9924f2`). Валидная v1 preference без mode означает LegacyStrict, структурно некорректная v1 остаётся Invalid. Это только локальный запрос режима: producer route для Prototype/Engineering/Qualification остаётся Blocked/NotRun до одобренной Core/HB связки и атомарной привязки результата к публикации. См. [03](03_POLICY_AND_PROTOTYPE.md), [08](08_EXECUTION_AND_ACCEPTANCE.md), [09](09_TRACEABILITY.md). Старые CI/audit baselines ниже ограничены указанными SHA.

## Основания и область действия

- [Первоначальный план](../unified-refactoring/README.md), [его реестр](../unified-refactoring/07_EXECUTION_AND_ACCEPTANCE.md), [traceability](../unified-refactoring/08_TRACEABILITY.md), [D-001–D-010](../../DECISIONS.md), [Security](../SECURITY.md), [native acceptance](../strategy/ACCEPTANCE.md).
- [Core unified roadmap](https://github.com/yuriyyak23/CircuitWeave/blob/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf/docs/roadmap/unified-refactoring/README.md), [Core packages](https://github.com/yuriyyak23/CircuitWeave/blob/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), [semantic slices](https://github.com/yuriyyak23/CircuitWeave/blob/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [ADR-0023](https://github.com/yuriyyak23/CircuitWeave/blob/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf/docs/adr/ADR-0023-validation-modes.md), [Core STATUS](https://github.com/yuriyyak23/CircuitWeave/blob/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf/docs/current/STATUS.md), [HB STATUS](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), [HB compatibility](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/compatibility.json).
- [Baseline и выводы аудита](00_BASELINE_AND_FINDINGS.md), [Studio STATUS](../../../../docs/current/STATUS.md), [BLOCKERS](../../../../docs/current/BLOCKERS.md).

Текущая очередь — только [08_EXECUTION_AND_ACCEPTANCE](08_EXECUTION_AND_ACCEPTANCE.md), [09_TRACEABILITY](09_TRACEABILITY.md) — её evidence map. v1 сохраняет исходные требования; не дублировать её пакеты и исторические CI receipts в активных статусных абзацах. Для свежего состояния использовать репозиторные STATUS/BLOCKERS; ссылки на аудит и baseline фиксируют только их исходные revisions. Существующие strategy/migration, P0–P10, EXT и общий Core roadmap остаются нормативными для своих областей.

## Целевые результаты

| Поток | Результат | Выход |
|---|---|---|
| R0 / U0–U1 | Здоровая база | Восстановлены CI и происхождение sample/release, инвентарь завершён |
| R1 / U1–U3 | Безопасное состояние и lifecycle | Реальная приёмка отказа, отмены, закрытия, изоляции и cleanup |
| R2 / U1–U3 | Production Prototype | Согласованный policy contract, fresh 8080 → HWIR → RTL → штатный loader → Windows UI |
| R3 / U4–U6 | Семантика и восемь стадий | Реальные typed projections, intent и точная навигация |
| R4 / U1–U7 | IDE и производительность | Проверяемые UX, доступность, bounds и измерения |
| R5 / U7 | Engineering / DSE | Frozen replay, сопоставимые варианты, actual schedule/metrics |
| R6 / U8 | Qualification | Независимые доказательства конкретной области и FPGA/ASIC target gates |

R — локальные потоки исполнения, не новые фазы Core. R0 и R1 идут параллельно с R2 по владельцам. R3/R4 развиваются на уже допущенных данных, не ждут всех R2/R5/R6. Нельзя задерживать первый P до полного Q, DSE или всех шести моделей исполнения. Нельзя запускать новый маршрут без применимых security/semantic/lifecycle gates. R6 может квалифицировать узкий поддержанный срез независимо от других. Blocked не равно Accepted и не является основанием закрывать весь план.

## Документы

| Файл | Содержание |
|---|---|
| [00_BASELINE_AND_FINDINGS](00_BASELINE_AND_FINDINGS.md) | Проверенный baseline и AUD-01–07 |
| [01_STABILIZATION](01_STABILIZATION.md) | CI, sample, packaging и полный аудит |
| [02_STATE_AND_LIFECYCLE](02_STATE_AND_LIFECYCLE.md) | Остаток UI-STATE/UI-TOOL/UI-LIFE, native shutdown |
| [03_POLICY_AND_PROTOTYPE](03_POLICY_AND_PROTOTYPE.md) | P/E/Q, paired contract, fresh 8080 |
| [04_HLS_STAGES_01_04](04_HLS_STAGES_01_04.md) | Sources, intent, HWIR, schedule |
| [05_HLS_STAGES_05_08](05_HLS_STAGES_05_08.md) | RTL, simulation, verification, physical |
| [06_UX_PERFORMANCE](06_UX_PERFORMANCE.md) | Native IDE и измерения |
| [07_ENGINEERING_DSE_QUALIFICATION](07_ENGINEERING_DSE_QUALIFICATION.md) | Replay, DSE и qualification |
| [08_EXECUTION_AND_ACCEPTANCE](08_EXECUTION_AND_ACCEPTANCE.md) | Пакеты, DAG, критерии, исполнение |
| [09_TRACEABILITY](09_TRACEABILITY.md) | Все 22 исходных UI-ID, AUD и receipts |
| [10_EXTERNAL_AUDIT_REVIEW](10_EXTERNAL_AUDIT_REVIEW.md) | Проверенный внешний аудит A-01–16, обновлённые CI facts, crosswalk существующих задач |

## Инварианты

Сохранять WinUI 3 / Reactor / .NET 11, DesignSystem и D-001–D-010. HardwareBridge получает факты; Core владеет семантикой, policy resolver, scheduling, HWIR/RTL; независимые владельцы — доказательствами; Integration/ToolProviders — допуском и изоляцией; UI — draft, requests, orchestration, presentation. StudioWorkspaceLoader остаётся единственной точкой допуска публикаций. Не создавать альтернативный compiler/loader/runner/verifier/registry. Не менять Golden или принятые bytes, не переподписывать артефакты ради PASS, не ослаблять проверку, не включать unbound routes, не запускать инструменты при просмотре. Legacy strict не называть Qualification. Не переносить PASS между SHA/host/scope. Прямой commit в master, merge без разрешения, изменения чужих репозиториев и защиты веток не входят в этот план.
