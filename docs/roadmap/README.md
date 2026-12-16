# Studio roadmap · Стратегия 4.0

Текущая очередь интеграции следует решениям AD-01–07 из [Стратегии 4.0](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/STRATEGY_V4.md) и общему плану [CircuitWeave](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/README.md).

## Активная очередь

Scalar opt-in маршрут `--result-format compilation-v1` включён в `CSharpHlsProducerHost`. Producer Host и Core используют совместимые указатели `atomicReceipt` v5 и `publicationEvidence` v3: исходники содержат разбор `producerReceipt`/`atomicReceipt`, проверку toolchain receipt и сверку байтов артефакта с указателем. Это подтверждает source-level совместимость форматов и включённый consumer path, но не живой запуск и не приём результата.

1. Завершить строгую проверку CompilationResult: schema, request/snapshot, toolchain/policy identity и все manifest/artifact pins; подключить Catalog admission.
2. Выполнить live end-to-end проверку scalar маршрута с точными входами, ревизией и receipts. До этого и до успешного admission ветка остаётся непроверенной.
3. Расширить admission на packed, clocked, RAM и scheduled результаты через общий versioned receipt. Schedule должен сохранять effective latency, II, resources, input/output bindings и сертификат.
4. Согласовать multi-root scheduling с разными входными наборами и общей семантикой готовности результата.
5. Встроить candidate graph и artifact pins в Design Catalog и operation lifecycle, включая cancellation, cleanup и сохранение последней корректной публикации.
6. Подключить host constraints к автоматическому scheduling. Admission остаётся закрытым при неполном сертификате или отсутствии нужных pins.
7. Сквозная цель — неизменённый Actual8080 ADC через подписанное наблюдение генераторов, общий pipeline, RTL и принятую публикацию UIv2.

## Сверенная граница

Совместимость указателей Core/UIv2 подтверждена исходниками. Live запуск scalar consumer, строгий CompilationResult reader до конца, Catalog admission, RAM/scheduled admission и ADC-to-RTL publication не подтверждены. Transition diagnostic reader по-прежнему выставляет `CanAdmitPublication = false`.
## Проверки и история

Текущие проверки вести в [TEST_TODO](../TEST_TODO.md), статусы — в [STATUS](../current/STATUS.md), ограничения — в [BLOCKERS](../current/BLOCKERS.md). Прежние планы P0–P10, ноябрьские external-tools задачи и receipt fixtures хранить в архиве. Их исторические результаты не подтверждают текущую ревизию.
