# Golden ISE и RTL: архитектурное сравнение

> В UIv2 доступно сравнение принятых снимков и отдельных candidate observations. Целевая независимая Golden↔RTL проверка ниже требует общего контракта и oracle. [Статус UIv2](../current/STATUS.md#uiv2).

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Studio показывает независимые C# Golden traces и RTL retire/memory traces, группируя события по SMT context, cycle, instruction/PC, slot class, register writes, memory effects и faults. Источник доказательства — только CircuitWeave.Verification; Studio не оценивает эквивалентность по визуальному сходству двух полосок.

## Встраивание и реализация

Контракт StudioRetireEvent и StudioTraceComparison фиксирует данные для будущего pane. Первый несовпадающий retire event может быть подсвечен при наличии evidence и аутентичных traces. Поддерживать nullable cycle и допускаемое stuttering только в форме подписанного архитектурного timing contract. Всегда показывать provenance, режим сравнения (combinational/cycle/retire), bounds и coverage.

## Ограничения и приёмка

Нет источника independent oracle → статус NotRun. Незавершённая реализация не должна генерировать sample PASS.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
