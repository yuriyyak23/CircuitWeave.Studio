# Документация Studio

- [Состояние интеграции](current/STATUS.md)
- [Открытые границы приёмки](current/BLOCKERS.md)
- [Очередь проверок](../../CircuitWeave-main/docs/TEST_TODO.md)
- [Архитектурные решения](adr/README.md)
- [Публикация файлов](architecture/FILE_PUBLICATION_AND_LAUNCH.md)
- [Общая стратегия 4.0](../../CircuitWeave-main/docs/roadmap/unified-refactoring/STRATEGY_V4.md)

Scheduled Host и Integration consumer используют CompilationResult/v1 с проверкой manifest, артефактов, всех roots, интерфейсов и retained schedule. Scalar сохраняет отдельную строгую проверку receipt. Type compilation ToolProviders и Integration прошла в памяти. Сквозное принятие Actual8080 ADC и runtime Studio остаются в очереди проверок.