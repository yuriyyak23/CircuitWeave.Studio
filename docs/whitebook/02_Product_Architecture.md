# Схема подсистем и зависимости

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Contracts определяет общие версии и DTO; Model владеет чтением и структурной валидацией; Export строит DOT без запуска внешних процессов; Integration адаптирует CircuitWeave hwir/v0.1 и формирует будущую границу CLI; Traces читает только VCD catalog и заключения независимой проверки; Presentation хранит immutable UI state; WinUI разворачивает Reactor shell. Допустимы зависимости только внутрь от UI и адаптеров к contracts. React hooks не должны просачиваться в contracts.

## API и реализация

Состав solution разделён на Studio.Core.slnx (кроссплатформенный, Linux CI) и Studio.slnx (включает WinUI 3, Windows CI). Расширения netlistsvg, Surfer, FPGA/ASIC viewer становятся адаптерами к договорным артефактам, без форка HWIR и без добавления зависимости в Golden ISE.

## Граница ответственности / Gate

Go/No-Go: CI изолирован от готовности CIRCT; UI compile не должен зависеть от загруженной Golden сборки.
