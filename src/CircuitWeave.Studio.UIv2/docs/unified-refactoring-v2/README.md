# UIv2 — объединённый план рефакторинга v2: стабилизация и функциональная приёмка

**Обновлено:** 2026-12-11. **Статус:** активный план исполнения; это не ADR и не утверждение о приёмке. UI-STATE-01–07 и consumer-first policy reader относятся только к своим закреплённым ревизиям. UIv2 сохраняет requested-mode preference v2; smoke `1,446 checks` (exit 0; SHA `eea3660c…e6b4aa`) и v1 LegacyStrict/Invalid behavior — исторические implementation receipts, не доказательства текущего producer route. Порядок исполнения задают [08](08_EXECUTION_AND_ACCEPTANCE.md) и [09](09_TRACEABILITY.md); этот README — обзор, не второй backlog. Старые CI/audit baselines ниже ограничены их исходными SHA.

## Текущая очередь и параллельная работа

Текущая проверенная база: Studio `53a31f8`, Core `2c47da7`, HardwareBridge `30a23058`; рабочие деревья содержат локальные изменения, поэтому commit anchors не заменяют проверку checkout. Свежий run `20261211T025937615Z-8becdbf641654bb79180ffa9bec26827` выбрал точный owned symbol `emu8080.Core.Utils.GetHigh(System.UInt16):System.Byte`; изолированные restore/build/Csc capture и S0 full-domain replay прошли. Отдельный CandidateOnly graph-only проект открылся штатным non-WinUI loader: 18/18 checks, exit 0, `StructuralOnly`, без RTL artifacts. Он содержит только pinned candidate graph и Core materialization receipt; это positive read-only consumer smoke, не Core producer publication и не доказательство Studio-owned transaction/last-good commit/rollback. Полный scope и pins — в [Actual8080 README](../../../../samples/Actual8080/README.md), [Studio STATUS](../../../../docs/current/STATUS.md), [Core STATUS](../../../../../CircuitWeave-main/docs/current/STATUS.md) и [BLOCKERS](../../../../docs/current/BLOCKERS.md). Canonical HWIR validation отказал `HWI0301`; две свежие `request-from-capture`/`bind-companion` probes вернули `CWHLS1017` на same-run ProjectEvaluated SDK capture schema v7 до actual Csc capture binding и Core-normalized companion snapshot check: request не создан, companion binding `NotEstablished`. Это не устанавливает Csc-bound refusal. Core владеет atomic producer publication (sources/inventory, HWIR, RTL candidate, manifest, bounded receipt); Studio-owned workspace transaction — отдельная consumer-session граница. `sourceRevision=NotEstablished`, Source→RTL `Unmapped`, RTL `NotRun`, Core atomic publication и producer admission отсутствуют; SDK/dependency closure не установлена (`sdkClosureComplete=false`). Отдельный targeted non-WinUI workspace-state smoke прошёл 19 checks: отказ повреждённой graph copy и cancellation на binding barrier до commit сохранили in-memory last-good session, documents, bindings, revision и freshness; log [pinned separately](../../../../TempEnv/gethigh-r3-lastgood-smoke-20261211-r4/run.log) 9,261 B / SHA-256 `a6b14e7b40d513dcf82bc94ff44a5947a90a1f4635fa87dad668e3d1ff9da07c`. Это проверяет `WorkspaceLoadCoordinator`/`AcceptedWorkspaceState`, не disk/pointer transaction. Native GUI gate `NotRun`. Physical design остаётся `Blocked / NotRun` до появления точных закреплённых Yosys/OpenROAD runtime пакетов. Реестр [08](08_EXECUTION_AND_ACCEPTANCE.md) — единственный backlog; file ownership и пакетные зависимости — [11_PARALLEL_EXECUTION](11_PARALLEL_EXECUTION.md).

## Основания и область действия

- [Первоначальный план](../unified-refactoring/README.md), [его реестр](../unified-refactoring/07_EXECUTION_AND_ACCEPTANCE.md), [traceability](../unified-refactoring/08_TRACEABILITY.md), [D-001–D-010](../../DECISIONS.md), [Security](../SECURITY.md), [native acceptance](../strategy/ACCEPTANCE.md).
- [Core unified roadmap](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/roadmap/unified-refactoring/README.md), [Core packages](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), [semantic slices](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [ADR-0023](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/adr/ADR-0023-validation-modes.md), [Core STATUS](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/current/STATUS.md), [HB STATUS](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/7dbae8a4f4798d31eff3224038de9abe684b58da/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), [HB compatibility](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/7dbae8a4f4798d31eff3224038de9abe684b58da/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/compatibility.json).
- [Baseline и выводы аудита](00_BASELINE_AND_FINDINGS.md), [Studio STATUS](../../../../docs/current/STATUS.md), [BLOCKERS](../../../../docs/current/BLOCKERS.md).

Текущая очередь — только [08_EXECUTION_AND_ACCEPTANCE](08_EXECUTION_AND_ACCEPTANCE.md), [09_TRACEABILITY](09_TRACEABILITY.md) — её evidence map. v1 сохраняет исходные требования; не дублировать её пакеты и исторические CI receipts в активных статусных абзацах. Ссылки на Core/HB выше — commit anchors на HEAD, сверенные 2026-12-07; в обоих деревьях есть незакоммиченные изменения, поэтому anchors не включают весь локальный evidence. Для статуса использовать локальные [Core STATUS](../../../../../CircuitWeave-main/docs/current/STATUS.md), [HB STATUS](../../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), этот репозиторный [Studio STATUS](../../../../docs/current/STATUS.md) и [BLOCKERS](../../../../docs/current/BLOCKERS.md). Ссылки на аудит и baseline фиксируют только их исходные revisions. Существующие strategy/migration, P0–P10, EXT и общий Core roadmap остаются нормативными для своих областей.

## Historical 8080 checkpoint · 2026-12-07 · superseded

Run `20261207T103735363Z-ec2ba5d8c053464fb4f501bc2b1fa153` was captured on Core `e3958ca8` and reported incomplete generator crosswalk plus strict `CWHLS1017`. It is not the current 8080 run; exact prior scope and pins remain in [09_TRACEABILITY](09_TRACEABILITY.md#current-8080-handoff-and-artifact-status--2026-12-07) and [Core STATUS](../../../../../CircuitWeave-main/docs/current/STATUS.md#latest-isolated-8080-diagnostic-run-with-sdk-declaration-observation--2026-12-07). Use the 2026-12-11 current checkpoint above for current state.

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
| [11_PARALLEL_EXECUTION](11_PARALLEL_EXECUTION.md) | Актуальный checkpoint, ownership, параллельные slices, gates и handoffs |
| [10_EXTERNAL_AUDIT_REVIEW](10_EXTERNAL_AUDIT_REVIEW.md) | Проверенный внешний аудит A-01–16, обновлённые CI facts, crosswalk существующих задач |

## Инварианты

Сохранять WinUI 3 / Reactor / .NET 11, DesignSystem и D-001–D-010. HardwareBridge получает факты; Core владеет семантикой, policy resolver, scheduling, HWIR/RTL; независимые владельцы — доказательствами; Integration/ToolProviders — допуском и изоляцией; UI — draft, requests, orchestration, presentation. StudioWorkspaceLoader остаётся единственной точкой допуска публикаций. Не создавать альтернативный compiler/loader/runner/verifier/registry. Не менять Golden или принятые bytes, не переподписывать артефакты ради PASS, не ослаблять проверку, не включать unbound routes, не запускать инструменты при просмотре. Legacy strict не называть Qualification. Не переносить PASS между SHA/host/scope. Прямой commit в master, merge без разрешения, изменения чужих репозиториев и защиты веток не входят в этот план.

## Влияние внешнего архитектурного обзора · рекомендация, не ADR

Обзор предлагает развивать семантическую композиционность через общий typed Behavioral IR, CFG/SSA, effects/fault semantics и общие backend primitives, а обобщаемость измерять закреплёнными source-shape, composition, refusal/mutation и независимыми benchmark проверками. Это Core-owned roadmap work; UIv2 не становится вторым frontend, compiler или admission authority. Не выводить compiler capability из наличия страницы/preview и не трактовать один benchmark RTL как завершение semantic profile.

Для будущего чтения таких evidence UIv2 должен показывать отдельными полями точную декларацию и pinned run, semantic domain, mode, canonical HWIR digest, validator/preview/RTL digests, independent-verification scope и source-to-endpoint lineage. Эквивалентные исходные формы связываются с собственными pins/run; одинаковый сырой graph hash не требуется без принятого normal form. Неизвестная обязательная версия, несовпадение requested/effective mode, неверный размер/SHA, typed refusal или отмена не должны заменять last accepted workspace. Это предлагаемые acceptance criteria, а не утверждение о наличии реализации или approval владельцев; подробный Studio crosswalk находится в [general C# HLS import plan](../../../../docs/roadmap/general-csharp-hls-import/README.md).
