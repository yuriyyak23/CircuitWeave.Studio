# External waveform and bus decoding

**Назначение:** wellen для lazy VCD/FST/GHW чтения, WaveCrux для transaction decoding. Сохранять существующий `VcdIndexedReader` для ограниченного локального fallback и проверки hostile inputs.

Только объявления интерфейсов, records и типов для последующих адаптеров. Существующие безопасные readers/executors остаются владельцами фактического чтения и запуска. Нет автоматической установки/запуска инструментов, снятия CSP, доверия внешним строкам PASS или реализации rendering.
