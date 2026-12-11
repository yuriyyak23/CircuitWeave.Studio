# UIv2 — объединённый план рефакторинга

**Актуальность:** исходный обзор и удалённые ревизии ниже являются историческим baseline от 2026-12-06, не описанием текущего дерева. Текущий порядок исполнения и статус UIv2 см. в [плане v2](../unified-refactoring-v2/README.md), его [реестре](../unified-refactoring-v2/08_EXECUTION_AND_ACCEPTANCE.md) и [матрице](../unified-refactoring-v2/09_TRACEABILITY.md). Цель: интерактивная инженерная среда C# → HWIR → RTL → моделирование → проверка → физическая реализация.

## Свежий Core U2 checkpoint · 2026-12-11 · CandidateOnly capture

Последний GetValue run [`20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f`](../../../../../CircuitWeave-main/artifacts/csharp-hls/runs/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/run-manifest.json) прошёл изолированные offline restore и Release `net11.0` AppContainer build (exit 0/0), зафиксировал 9 совпавших source rows, 176 references и 10 analyzer roots; Roslyn CandidateOnly выбрал точный `emu8080.Core.Utils.GetValue(System.Byte,System.Byte):System.UInt16`. Same-run S0 прошёл exit 0: exact capture/request bindings проверены, неправильный request SHA отказан, все 65,536 byte-pair результатов совпали с независимым C# oracle и isolated build assembly; shape/mutation/CS0266 и CandidatePayloadV1 byte reproduction/Prototype revalidation прошли ([log](../../../../../CircuitWeave-main/artifacts/csharp-hls/capture-verifications/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/getvalue-verification-r3/s0-semantic-replay.log), 1,296 B / `4e6a0df16d8b6be04c6ba2193ed013c69b7186521eaead074d0583cdd61398a8`). Это Core capture/candidate, не Studio project или publication. Caller source pin остаётся CandidateOnly, `sourceRevision=NotEstablished`, SDK closure `NotEstablished` (`sdkClosureComplete=false`), generated-output `DiagnosticOnly/NotAdmitted` (0 files; callback/accepted-zero-output `NotEstablished`), strict typed-intent/companions не установлены, canonical HWIR/RTL/publication/Studio loader `NotRun`, Source→RTL `Unmapped`. S0 `Refused(HWI0301)` относится к CandidateOnly candidate encoding, а canonical HWIR остаётся `NotRun`. Полные pins в [general import plan](../../../../docs/roadmap/general-csharp-hls-import/README.md#fresh-8080-u2-csc-capture--2026-12-11--candidateonly) и [Actual8080](../../../../samples/Actual8080/README.md).

## Historical Studio loader checkpoint · 2026-12-11 · Core b107 GetLow · CandidateOnly

Core b107 fresh 8080 `GetLow(ushort)` имеет `CandidateOnly` Prototype RTL. Новый immutable Studio project проходит обычный non-WinUI `StudioWorkspaceLoader` как `StructuralOnly`; подробные run/pins и текущий no-argument маршрут указаны в [Actual8080 README](../../../../samples/Actual8080/README.md) и [Studio STATUS](../../../../docs/current/STATUS.md). Это не закрывает U3: canonical HWIR остаётся `HWI0301 / NotRun`, `sourceRevision=NotEstablished`, Source→RTL `Unmapped`, native GUI gate `NotRun`. Physical design остаётся `Blocked / NotRun` до восстановления точных runtime Yosys/OpenROAD пакетов. Root EvidenceOnly pointer и его историческая область действия отдельно описаны в Actual8080 README.

Предыдущая GetLow loader проверка выше относится только к своему run и project; она не заменяет свежий GetValue U2 checkpoint и не переносит его результаты на Studio.

## Основания

- [Общий roadmap CircuitWeave](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/README.md), [политика трёх режимов](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/01_POLICY.md), [Studio U0–U8](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/04_STUDIO.md), [пакеты исполнения](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), [семантические срезы](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [HLS Semantic Architecture](https://github.com/yuriyyak23/CircuitWeave/tree/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/hls-semantic-architecture).
- [Архитектура UIv2](../ARCHITECTURE.md), [решения](../../DECISIONS.md), [безопасность](../SECURITY.md), [стратегия восьми стадий](../strategy/README.md), [планы миграции](../strategy/migration/README.md), [критерии приёмки](../strategy/ACCEPTANCE.md).
- [Studio roadmap](../../../../docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md), [общий импорт C#](../../../../docs/roadmap/general-csharp-hls-import/README.md), [текущий STATUS](../../../../docs/current/STATUS.md), [блокеры](../../../../docs/current/BLOCKERS.md).
- [HardwareBridge](https://github.com/yuriyyak23/HybridCPU-Compilers/tree/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge).

Исторический удалённый срез: Studio [11a8d967](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/11a8d96772a7df53e84d81747cf1e70b5b226685), Core [8292c066](https://github.com/yuriyyak23/CircuitWeave/commit/8292c0664369d351c3c26be2097440f3ab47f00b), HB [c0c790b0](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/c0c790b0e35c8f17a4c54abc553f94db71ddba06). Его статический аудит и отсутствие локального запуска относятся только к этим входам.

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

## Historical U2–U3 checkpoint · 2026-12-07 · superseded

Это историческое наблюдение Core `HEAD e3958ca8` о диагностическом crosswalk; оно не является текущим входом или blocker record. Его точные pins и область действия сохранены в [Core STATUS](../../../../../CircuitWeave-main/docs/current/STATUS.md#latest-isolated-8080-diagnostic-run-with-sdk-declaration-observation--2026-12-07) и [v2 traceability](../unified-refactoring-v2/09_TRACEABILITY.md#current-8080-handoff-and-artifact-status--2026-12-07). Для текущих blockers и повторной проверки используйте вышеуказанный Actual8080 README и локальные STATUS.

## Историческая точка продолжения после PR #117–124

[План v2](../unified-refactoring-v2/README.md) теперь ведёт текущую очередь и evidence map. Архитектурная серия UI-STATE-01–07 и consumer-first policy reader остаются историческими реализациями на своих ревизиях; текущие продолжения и ограничения указаны в v2, этот каталог сохраняет исходные требования.

## Fresh GetValue r3 workspace retention checkpoint · 2026-12-11

Текущий non-WinUI UIv2 consumer-state smoke прошёл 48 checks на SDK `11.0.101` (exit 0): positive load, refusal мутированной копии graph и отмена у binding barrier сохранили accepted session/documents/bindings/revision/freshness. [Bounded receipt](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/GetValue-r3-workspace-retention-20261211-r1/receipt.json>) — 1,501 B / SHA-256 `B16548E7FB3D189BD9C5A19FE1B4812177E3C364E7D536E02AAC8A82FEB1AC8E`.

Это только in-memory consumer retention: Core atomic publication, Studio disk/pointer last-good transaction и native GUI остаются `NotRun`. Статусы сохраняются как `CandidateOnly` / `StructuralOnly`, strict `Refused(HWI0301)`, canonical HWIR `NotRun`, Source→RTL `Unmapped`. Core отвечает за source-shape/composition/generalization семантические gates из внешнего обзора; UIv2 импортирует и показывает закреплённые версии и evidence, не реализуя вторую семантическую admission систему.

Путь `StudioWorkspaceLoader.OpenAsync` [создаёт временный `cwstudio-readonly-*` root](../../../CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs#L57) и [удаляет его при завершении](../../../CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs#L1503); `AcceptedWorkspaceState` содержит [in-memory `TryAccept`](../../State/AcceptedWorkspaceState.cs#L32) и [`TryRetainAfterUnprepared`](../../State/AcceptedWorkspaceState.cs#L90). В проверенном r3 consumer route нет подключённой durable pointer/commit операции. Это отсутствующий API данного маршрута, а не неуспешный тест durable-транзакции. Владелец: Studio UIv2 workspace-persistence owner. Повторить r3 отказ/отмену с проверкой прежнего pointer и published bytes после появления durable API и контракта обычного loader. Это отдельный Studio gap; Core atomic publication остаётся заблокирована собственным provenance gate.


Текущие strict probes r3 завершились отказом: `request-from-capture` против capture SHA-256 `5bf0611945e290d12cb63179ba2be313f896f38e1166d5d3397b71718e2a19ae` — exit 2 `CWHLS1017`, request не записан (analyzer inputs требуют generated sources или signed zero-output attestation); [receipt](../../../../../CircuitWeave-main/artifacts/csharp-hls/capture-verifications/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/getvalue-verification-r3/strict-request-r1/observation.json), SHA-256 `57407008dbda0c247a01c1a72abdf9255b0c241ebb419f403df7d768ba85e70f`. Отдельный `bind-companion` завершился exit 2 `CWHLS1017`, output не записан, normalized companion digest `NotEstablished`; [receipt](../../../../../CircuitWeave-main/artifacts/csharp-hls/capture-verifications/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/getvalue-verification-r3/bind-companion-r1/observation.json), 1,521 B / SHA-256 `25d5cd727febe0e2d4804f8a6619594e337c3a021d07a81fea320b793120d43b`. Оба текущих strict probe — `Refused(CWHLS1017)`, а не `NotRun`; typed-intent/companions acceptance остаётся `NotEstablished`. Canonical HWIR, RTL, publication и fresh loader остаются `NotRun`; Source→RTL — `Unmapped`.
