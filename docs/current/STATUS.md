# CircuitWeave Studio · текущее состояние

Статическая сверка Studio `dee90ccb`, Core `aea65eaf` и HardwareBridge `0eb2dc2d`. Точка входа — UIv2.

| Область | Подключённый путь |
|---|---|
| C# HLS | UIv2 передаёт закреплённый запрос через существующий Host. Scalar проверяет receipt. Managed packed, RAM, explicit clocked и scheduled сверяют manifest, inventory и provenance. |
| Structural и ranked RAM | Studio согласует `ram-structural-v3` и `ram-ranked-v1` с закреплённым producer. Читает Pareto, решение Core и checkpoint pins, учитывает reservations и структурные bounds в enabled edges. |
| Temporal | `temporal-structural-v1` работает с одним scalar root и interface schedule. Предел запроса 4–18 enabled edges. Выбранный вариант доступен для сравнения. Producer сообщает `Unsupported` для checkpoint replay. |
| Staged publication | Явное согласие запускает exact HWIR replay через штатный `ram-compilation-v2`. Host сверяет request, snapshot, producer и lineage, включая RTL. `BackendFailed` и partial HWIR сохраняются как исход попытки. |
| Workspace | Пакет с BridgePin требует authoritative closure. Loader удерживает и проверяет manifest и артефакты до смены состояния. Отказ и отмена сохраняют последнюю принятую сессию. |
| Policy | Explicit Prototype, Engineering и Qualification блокируются по ADR-0023. Принятый в Studio RTL-кандидат сохраняет статус CandidateOnly. |

Core дополнительно предоставляет `ram-ranked-publication-v1` с привязкой к digest отчёта и `scalar-resume-v1` для builds с Capture Host. Актуальные условия подключения перечислены в [открытых границах](BLOCKERS.md).

Документированная локальная сборка UIv2 завершилась успешно без подключённой HB SDK. Live WSL, shared deployment, restart, сквозной запуск, equivalence и qualification имеют статус NotRun.

[Production-вызовы и свидетельства сборки](../../src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/STUDIO_SEARCH_HANDOFF_20261219.md)
