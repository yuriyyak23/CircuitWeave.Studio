# SystemVerilog и цифровая схема

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Текстовый RTL viewer показывает синтаксис, module instances, namespaces, source mapping и диагностику. Schematic layer работает с нормализованным Yosys JSON и netlistsvg SVG. Для компонентов, поддерживающих симуляцию, DigitalJS может быть внешним preview, но не proof. Graphviz отвечает за концептуальную иерархию; Schematic не должен выдавать resource/placement timing, если доступна только логическая сеть.

## API и реализация

Порядок внешних операций: pinned toolchain → разрешённый input file → isolated workspace → process with safe argv → generated JSON/SVG → verified path/size/hash → render read-only. Никакой браузерной загрузки из Internet при просмотре локального файла, обхода allowlist и arbitrary script injection.

## Граница ответственности / Gate

Provider интерфейсы уже есть как планы; реальные Yosys, slang, Graphviz, netlistsvg adapters будут реализованы позднее и потребуют toolchain lock.
