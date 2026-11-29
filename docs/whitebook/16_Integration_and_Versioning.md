# Версионирование и интеграция с CircuitWeave

Действующий интеграционный контракт состоит из версионированных файлов и явно разрешённого CLI workflow. Core и HardwareBridge поставляют frozen inputs и аппаратную публикацию. Studio связывает их с текущей сессией через один loader. Портируемые Studio libraries зависят от своих DTO и адаптеров. [Каталог интерфейсов](../architecture/INTERFACES.md).

`schemaVersion`, artifact IDs, raw SHA, canonical digest, source snapshot и producer/toolchain identities используются в своих доменах. Capture, request, route receipt и publication обновляются с отдельными версиями. Переход на новую schema требует явного adapter/reader, отрицательных fixtures, проверки совместимости с существующими публикациями и согласованных rollout/pinning правил. [Матрица форматов](../architecture/FORMATS_AND_EVIDENCE.md).

IPC и streaming относятся к возможным расширениям. Их собственные протоколы потребуют bounds, проверки идентичности, cancellation/recovery и тестов границы доверия. Возможности импорта snapshot и статических traces сохраняются независимо.
