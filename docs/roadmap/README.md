# Studio roadmap · Стратегия 4.0

Текущая очередь интеграции следует решениям AD-01–07 из [Стратегии 4.0](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/STRATEGY_V4.md) и общему плану [CircuitWeave](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/README.md).

1. Подключить reader Unified CompilationResult к обычному Host маршруту. Сверять request, snapshot, toolchain, policy, stable manifest и хеши всех артефактов. Сохранить строгий допуск и текущую публикацию при отказе.
2. Перевести Profile readers в совместимые адаптеры на границе producer. Удалять их из основного потока после подтверждённого покрытия всех профилей единым loader.
3. Расширить admission на packed, clocked, RAM и scheduled результаты через один versioned receipt. Schedule должен передавать effective latency, II, resources, input/output bindings и сертификат.
4. Согласовать multi-root scheduling с разными входными наборами и общей семантикой готовности результата. Core уже поддерживает эти формы. UIv2 reader пока не покрывает их.
5. Встроить candidate graph и artifact pins в Design Catalog и operation lifecycle, включая cancellation, cleanup и сохранение последней корректной публикации.
6. Подключить host constraints к автоматическому scheduling. Admission остаётся закрытым при неполном сертификате или отсутствии нужных pins.
7. Сквозная цель — неизменённый Actual8080 ADC через подписанное наблюдение генераторов, общий pipeline, RTL и принятую публикацию UIv2.

## Текущее подтверждённое состояние

Core producer формирует `circuitweave.csharp-hls-compilation-result/v1`. Core издатель проверяет связи design index, root и artifact hashes до замены stable manifest. UIv2 producer Host пока читает специализированные receipts. Transition diagnostic reader выставляет `CanAdmitPublication = false`. Поэтому единый result ещё не подключён к Studio admission.

Packed request reader поддерживает v1/v2/v3 и проверяет поля reset/control и return. Catalog строит immutable projection по manifest/index. Это подтверждает поддержку чтения и проекции. Полное принятие compilation result остаётся отдельным открытым шагом.

## Проверки и история

Текущие проверки вести в [TEST_TODO](../TEST_TODO.md), статусы — в [STATUS](../current/STATUS.md), ограничения — в [BLOCKERS](../current/BLOCKERS.md). Прежние планы P0–P10, ноябрьские external-tools задачи и receipt fixtures хранить в архиве. Их исторические результаты не подтверждают текущую ревизию.
