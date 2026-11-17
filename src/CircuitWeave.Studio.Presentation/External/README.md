# Optional external tool panels

**Назначение:** Панели для slang, schematic, waveform и formal reports объявляются здесь только как metadata. Настоящий WinUI/Reactors UI создаётся в отдельном implementation PR.

Только объявления интерфейсов, records и типов для последующих адаптеров. Существующие безопасные readers/executors остаются владельцами фактического чтения и запуска. Нет автоматической установки/запуска инструментов, снятия CSP, доверия внешним строкам PASS или реализации rendering.
