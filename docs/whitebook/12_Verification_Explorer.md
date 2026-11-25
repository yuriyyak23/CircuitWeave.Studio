# Evidence-first verification explorer

> Текущие Verification и Traceability показывают опубликованные candidate receipts и точные связи, когда они доступны. [Матрица](../architecture/FORMATS_AND_EVIDENCE.md) определяет границы приёма. Ниже сохранены требования к независимому evidence.

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Представлять в независимой таблице: source closure, bindings status, HWIR admission, golden vectors, RTL simulation, formal, cycle, retire, synthesis, timing/PPA. Каждый элемент содержит Pass/Fail/Blocked/NotRun, хэш, исходный путь, инструмент, version, invocation, test count, bounds. Соотношение доказательств не транзитивно: passing lint ≠ passing functional; formal bound ≠ unbounded proof.

## Встраивание и реализация

Данные принимаются только из immutable verification evidence object; если существует лишь string verified в manifest, статус Trust остаётся StructuralOnly. Внешние tool outputs и лог-файлы должны быть escaping/sanitized before UI. Попытка клика на отсутствующее evidence порождает объяснение, но не создаёт доказательство.

## Ограничения и приёмка

UI не выполняет verification pass, пока не реализованы оркестратор и путь к независимому backend. Тесты: stale hash, wrong toolchain, partial failures, missing stage.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
