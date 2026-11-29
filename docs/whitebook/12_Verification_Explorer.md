# Verification Explorer и доказательства

Текущие Verification и Traceability показывают опубликованные candidate receipts, статус producer и точные связи при наличии. Typed readers допускают только поддерживаемые роли и проверяют нужные ID и digest joins. [Матрица форматов](../architecture/FORMATS_AND_EVIDENCE.md).

| Область | Что фиксировать |
|---|---|
| Compiler/producer | Версию и scope capture, аппаратный admission, root, request, HWIR и emitted RTL identity. |
| Simulation, formal, Golden↔RTL | Oracle и сравниваемые inputs, toolchain и invocation, mode, bounds/coverage, статус и witness/report. |
| Synthesis, placement, route, timing/PPA | Точный RTL/top, target/PDK/library/constraints, ordered stage receipts и область метрик. |

Этапы независимы: successful lint относится к синтаксическому/стилевому анализу, bounded formal — к своему bound, локальные эксперименты — к закреплённым входам. Текст `verified` вне независимого workflow или локальный `CompletedUnqualified` сам по себе не создаёт `VerifiedEvidence`.

Сырые логи, traces и proof packs могут храниться отдельно. В репозитории остаются вывод, область, версии, ссылки/идентификаторы и известные SHA. Viewer показывает недоступность внешнего материала, если его bytes нельзя предъявить или проверить. Недоступный файл сам по себе не устанавливает ни успех, ни отказ прогона. [Область приёмки](18_Release_and_Test.md).
