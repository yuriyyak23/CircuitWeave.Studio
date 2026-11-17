# Source-to-HWIR-to-RTL навигация

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Каждый отображаемый сигнал должен иметь цепочку происхождения: C# source location → Roslyn symbol identity → HWIR node ID → MLIR operation → RTL module/net/signal → verification signal. Ссылки обязаны использовать source commit, source digest, bindings.lock, HWIR digest, toolchain digest. Studio может отображать частичную цепочку как partial provenance, но не придумывать недостающие соответствия.

## API и реализация

Клик по HWIR node подсвечивает source и downstream RTL mapping. Ручные подсветки/UI selection не являются proof; если mapping отсутствует или hash не совпал — показывать Unmapped / Stale, не переходить к другому одноимённому сигналу.

## Граница ответственности / Gate

Нужен отдельный versioned cwstudio.sourcemap/v1 и contract тесты на overloaded methods и повторные instances.
