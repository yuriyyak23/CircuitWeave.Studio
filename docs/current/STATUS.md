# CircuitWeave Studio · текущее состояние

Срез 18.12.2026. Studio `5adecaf` с локальной реализацией RAM v3/v2, Core `dfb6ea5`, HardwareBridge `d700cb3` с локальным изменением SDK closure.

| Область | Реализация |
|---|---|
| C# HLS | UIv2 передаёт закреплённый запрос через существующий Host. Scalar использует отдельную проверку receipt. Managed packed, RAM, explicit clocked и scheduled проверяют manifest, inventory и provenance. Для scheduled предусмотрено повторное открытие с retained schedule. |
| RAM structural v3 | Явный выбор v3, capability probe на закреплённом образе, проверка отчёта и Pareto, структурные счётчики и bounds в enabled edges. Публикация и target measurements на этой стадии имеют статус NotRun. |
| RAM staged publication | Выбранный HWIR checkpoint, отдельное согласие и `ram-compilation-v2`. Host сверяет request, snapshot, producer, BIR, Architecture/HWIR, RTL, allocation и lineage. Свежая аллокация требует явного выбора. |
| Workspace | Существующий loader проверяет manifest и design index. Сохранённый RAM-вариант повторно открывается с теми же physical pins. При наличии BridgePin требуется доступ к authoritative closure. При ошибке или отмене сохраняется ранее принятый workspace. |
| Политика и host | Явные Prototype, Engineering и Qualification заблокированы по ADR-0023. C# HLS staging поддерживает Windows x64 → WSL x64. Если остановка процесса не подтверждена, staging сохраняется. |

## Verification

Сборки Integration, ToolProviders и UIv2 x64 с `--no-restore` завершились с кодом 0. При перекомпиляции UIv2 было 135 предупреждений. Сквозной запуск, Linux smoke, сборка с закреплённой HB SDK, equivalence и target flow — NotRun для этого среза. Статус кандидата — CandidateOnly.

[Обязательные поля и production-вызовы](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/STUDIO_CORE_HB_HANDOFF_20261218.md) · [Открытые границы](BLOCKERS.md)
