# HardwareBridge и CircuitWeave Studio · 2026-11-27

## HardwareBridge

- На ревизии `8749de2c` реестр владельца фиксирует реализованные capture, projection и staging, а также проверенные кодеки v1/v2. В Windows-прогоне Core сопоставил 50 строк generated source с 50 PDB-документами. Приёмка остановилась с `CandidateOnly` / `NotAdmitted`.
- В последней опубликованной проверке production Companion restore прошёл, build завершился с кодом 1. Открыты чистый парный прогон Bridge/Core, независимое воспроизведение и подтверждение полного compiler-input capture. Новый билд Bridge в рамках сверки документации не выполнялся.

## CircuitWeave Studio

- NativeE2E подтвердил пассивную загрузку примера и явные запуски Yosys, nextpnr, OpenROAD и standalone OpenSTA. Пользовательский ZIP OpenROAD проверен по SHA и воспроизведён через Magic, KLayout и Netgen. Результаты примера имеют статус `CompletedUnqualified` / `Unmapped`. [Команды и результаты](../../samples/HybridCPU/README.md)
- Подтверждённый дефект native AppContainer позволял читать внешний include с широким ACL. Native HDL-запуск заблокирован. Для эксперимента используется отдельный WSL host с проверенным отказом чтения и закрытым staging. Остались привилегированные проверки изоляции. [Матрица провайдеров](../architecture/PROVIDERS.md)
- Core `8022bce4` опубликовал `candidateOnly` с HWIR без RTL для контрольного прогона. Для полноценного Stage 8 нужны artifact IDs, SHA, endpoints, упорядоченный lineage, выбранная цель и constraints. Открыты квалификация независимого DRC/LVS и оставшиеся CI/UX-проверки. [Задачи владельцев](BLOCKERS.md)
