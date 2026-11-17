# CircuitWeave Studio UIv2 — стратегия восьми инженерных рабочих областей

**Статус: целевая архитектура и обновляемая карта реализаций; Windows/native
приёмка не считается выполненной по наличию исходников.**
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

## Статус текущих P0-срезов

- UXV2-BASE: слит PR #20 с четырёхосевой матрицей и проверкой HWIR SHA/size.
- UXV2-DOCS II: в отдельном инкременте исходников реализованы MRU,
  история вкладок, native shortcuts и reset на accepted publication.
  [Журнал фазы](../implementation/UXV2_DOCS_PHASE_II.md).
- Открыто: отдельные артефактные вкладки (project/revision/artifact SHA),
  split/docking, фокус, полнофункциональная палитра, Ctrl+F/F12,
  Windows UIA/Narrator/DPI и инструментированная безопасность.

## Общие документы

- [IDE shell and user journeys](SHARED-UX.md) — layout, вкладки, навигация, первый запуск, виды.
- [Publication and trust semantics](DATA-AND-TRUST.md) — контракт данных, статусы, блокировки, инструменты.
- [Delivery sequence and dependencies](DELIVERY-PLAN.md) — PR-пакеты, границы и порядок.
- [Acceptance and negative QA matrix](ACCEPTANCE.md) — измеримые критерии.

## Основание

- Существующие UIv2 StageCatalog, WorkspaceRouter, ProjectOverviewPage, StageAvailability,
  Views, UIv2 ARCHITECTURE/SECURITY/IMPLEMENTATION_ROADMAP.
- Studio P0–P10, External_Tools_Adoption, External_Tools_Refactor_Plan,
  FILE_PUBLICATION_AND_LAUNCH; Core architecture, ToolBridge, Studio compiler implementation matrix.
- Присланные снимки UIv2: есть MenuBar, TabView, 8 плиток; экран Physical только empty state;
  в обоих случаях No project. Они НЕ доказывают поведение после загрузки публикации.

## Принцип scope

Документы стратегии теперь сопровождают итеративные исходные PR и их
implementation ledger. UIv2 не расширяет владение Core, компиляцией,
верификацией, реестром/запуском EDA и импортом публикаций.
Указание реализации в исходниках не заменяет нативную приёмку или proof.

## Definition of success

Инженер за 30 секунд видит текущий проект, фактически опубликованные этапы, причину
недоступности остальных и допустимое следующее действие. Содержимое каждой вкладки —
граф, код, таблица либо waveform — занимает основную площадь. Полные SHA, ограничения,
политика запуска и provenance доступны по запросу, но не вытесняют данные.
Статусы артефактов, процесса и evidence независимы.
