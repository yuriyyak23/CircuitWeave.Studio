# CircuitWeave Studio UIv2 — стратегия восьми инженерных рабочих областей

**Статус:** стратегия является целевым документом, а фактический merged-source срез 18.11.2026 (PR #39–#48) документирован в [PHASE_PROGRESS](PHASE_PROGRESS.md) и [реестре независимых задач](migration/OPEN_ITERATION_REGISTER_2026-11-18.md). **Исходный текст ниже — исторический контекст от 17 ноября**, не актуальная пометка implementation/QA. [Универсальный промпт продолжения](migration/prompts/PROMPT_CONTINUE_INDEPENDENT_ITERATIONS.md).
Срез источников: master Studio и CircuitWeave на 17 ноября 2026 года, пользовательские скриншоты UIv2 без загруженной публикации.

## Продуктовая модель

Studio — desktop engineering workbench над опубликованными артефактами CircuitWeave.
Цель — инженерная работа с кодом, HWIR, RTL, сигналами, evidence и physical reports,
а не восьмистраничный текстовый отчёт. Сохраняем .NET 11 + WinUI 3 + Microsoft.UI.Reactor,
классический MenuBar, TabView, read-only immutable snapshots и external-tools-first.

### Этапы, независимые от того, какие инструменты установлены

| # | Рабочая область | Главная сущность/визуализация | Главная зависимость |
|---|---|---|---|
| 01 | [C# Sources](01-SOURCES.md) | Code editor + symbol/closure tree | Captured C# / Roslyn admission |
| 02 | [Bindings & IP](02-BINDINGS.md) | Contract & IP dependency matrix | Manifest + lock + resolver evidence |
| 03 | [HWIR](03-HWIR.md) | Interactive typed graph + module hierarchy | Canonical validated HWIR |
| 04 | [Optimization](04-OPTIMIZATION.md) | Pass timeline + immutable before/after diff | Producer pass execution observations |
| 05 | [SystemVerilog](05-RTL.md) | Read-only RTL editor + diagnostics/netlist | Candidate RTL + traceability |
| 06 | [Simulation](06-SIMULATION.md) | Signal waveform timeline + retire traces | Published VCD/trace, actual time basis |
| 07 | [Verification](07-VERIFICATION.md) | Evidence matrix + first mismatch | Independent verification ladder |
| 08 | [Physical Design](08-PHYSICAL.md) | STA/PPA dashboard + physical artifacts | Qualified physical-report contracts |

**Этап — это рабочее место, не результат выполнения и не одноцветная отметка PASS.**
Pipeline — ориентир для пользователя. Из него не выводится, что компиляция целиком существует,
все переходы возможны или verification уже проведена.

**Состояние source code на 17.11.2026:** [актуальный прогресс и открытые задачи фазы](PHASE_PROGRESS.md). Ранее приведённые макеты и приоритеты — целевые; PR #20 объединён, UXV2-DOCS предлагается к ревью отдельно. Нативная QA и независимое evidence не следуют из слияния.

## Общие документы

- [IDE shell and user journeys](SHARED-UX.md) — layout, вкладки, навигация, первый запуск, виды.
- [Publication and trust semantics](DATA-AND-TRUST.md) — контракт данных, статусы, блокировки, инструменты.
- [Delivery sequence and dependencies](DELIVERY-PLAN.md) — PR-пакеты, границы и порядок.
- [Acceptance and negative QA matrix](ACCEPTANCE.md) — измеримые критерии.
- [S06 Stage IV](../implementation/S06_STAGE_IV_EDGE_NAVIGATION.md) — индексированный Prev/Next, source slice; Windows native QA NotRun.

## Основание

- Существующие UIv2 StageCatalog, WorkspaceRouter, ProjectOverviewPage, StageAvailability,
  Views, UIv2 ARCHITECTURE/SECURITY/IMPLEMENTATION_ROADMAP.
- Studio P0–P10, External_Tools_Adoption, External_Tools_Refactor_Plan,
  FILE_PUBLICATION_AND_LAUNCH; Core architecture, ToolBridge, Studio compiler implementation matrix.
- Присланные снимки UIv2: есть MenuBar, TabView, 8 плиток; экран Physical только empty state;
  в обоих случаях No project. Они НЕ доказывают поведение после загрузки публикации.

## Принцип scope

Это новый **документационный** инкремент. Не менять в этом PR C# исходники, существующий
WinUI, Core/compilation/verification ownership, реестр исполняемых программ, CI или автозапуск.
Реализация — только отдельными маленькими PR после согласования контрактов и Windows QA.

## Definition of success

Инженер за 30 секунд видит текущий проект, фактически опубликованные этапы, причину
недоступности остальных и допустимое следующее действие. Содержимое каждой вкладки —
граф, код, таблица либо waveform — занимает основную площадь. Полные SHA, ограничения,
политика запуска и provenance доступны по запросу, но не вытесняют данные.
Статусы артефактов, процесса и evidence независимы.


## Перенос функциональности исторического WinUI

[**Миграционная карта: 19 планов фаз и исполнительные промпты**](migration/README.md) — инвентаризация действительно недостающих возможностей из `src/CircuitWeave.Studio.WinUI`, точные ссылки на old code, безопасные точки расширения UIv2, приоритеты, блокеры producer/EDA, негативные QA gates. Это **планы / NotRun**, не реализация новых экранов и не аппаратная верификация.
