# External HDL language services

**Назначение:** Контракты для slang/slang-server и Verible. `RtlSyntaxLexer` остаётся ограниченным локальным fallback; не расширять его до полного SystemVerilog parser/LSP.

Только объявления интерфейсов, records и типов для последующих адаптеров. Существующие безопасные readers/executors остаются владельцами фактического чтения и запуска. Нет автоматической установки/запуска инструментов, снятия CSP, доверия внешним строкам PASS или реализации rendering.
