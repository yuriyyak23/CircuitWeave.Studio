# Roadmap CircuitWeave Studio

[Текущее состояние и проверенные ревизии](../current/STATUS.md) · [Задачи владельцев и критерии приёмки](../current/BLOCKERS.md) · [Реестр документов](../current/documents.json)

Начните с [плана рефакторинга Studio и Core](STUDIO_CORE_REFACTORING_ROADMAP.md). В нём приоритеты, зависимости, критерии приёмки и карта предложений двух внешних обзоров. Реестр задач фиксирует открытые условия приёмки владельцев. Текущие правила допуска описаны в [архитектуре публикации](../architecture/FILE_PUBLICATION_AND_LAUNCH.md), [матрице совместимости](../architecture/FORMATS_AND_EVIDENCE.md) и [матрице инструментов](../architecture/PROVIDERS.md).

- [Общий импорт C# HLS](general-csharp-hls-import/README.md) — текущая граница M0/M6, владение и acceptance criteria; live evidence находится в [Studio STATUS](../current/STATUS.md).

- [Модернизация UIv2](Studio_Refactoring_Plan.md) и [стратегия миграции](../../src/CircuitWeave.Studio.UIv2/docs/strategy/README.md) сохраняют контекст планирования.
- [Очередь внешних инструментов](External_Tools_Integration_Queue.md) и [план рефакторинга](External_Tools_Refactor_Plan.md) сохраняют порядок работ и результаты локальных прогонов.
- [Условия квалификации изоляции](external-tools-isolation-evidence/THREAT_MODEL.md) и [журнал экспериментов](external-tools-isolation-evidence/README.md) описывают целевой gate и отдельные результаты.
- [Интеграционные задачи Core](CIRCUITWEAVE_COMPILER_TODO.md) и [UIv2 technical debt](../technical-debt/TODO.md) содержат детальные design notes.

Исторические этапы поставки P0–P10 сохранены как справочник. [P0](P0.md) · [P1](P1.md) · [P2](P2.md) · [P3](P3.md) · [P4](P4.md) · [P5](P5.md) · [P6](P6.md) · [P7](P7.md) · [P8](P8.md) · [P9](P9.md) · [P10](P10.md).
