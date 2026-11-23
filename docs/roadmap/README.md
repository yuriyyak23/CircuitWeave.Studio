# CircuitWeave Studio — Roadmap P0–P10

**Дата базового плана:** 2026-11-10. Модель: .NET 11 / WinUI 3 + Microsoft.UI.Reactor, Linux/Windows build lanes. Цель — самостоятельный визуальный инструмент поверх существующего CircuitWeave, не второй компилятор.

| Этап | Смысл | Текущий статус |
|---|---|---|
| [P0](P0.md) | Architecture baseline & toolchain | Частично: CI, SDK, GUI WinExe; interactive desktop UI smoke открыт |
| [P1](P1.md) | Contracts, project and graph I/O | Частично: file importer, SHA256/size, immutable snapshot, symlink checks; full hardening pending |
| [P2](P2.md) | Source explorer and symbol provenance | Частично: source-map display, only explicit origins; verified RTL mapping blocked |
| [P3](P3.md) | Production Reactor workspace | Частично: working Reactors panels/file picker/startup, F5 desktop UI qualification pending |
| [P4](P4.md) | HWIR graph & layouts | Частично: graph navigation/index и pinned Graphviz provider; расширение layout — через external tools |
| [P5](P5.md) | SystemVerilog schematic viewer | Частично: bounded Yosys JSON inspector и RTL preview; full viewer — через ROHD/netlistsvg PoC |
| [P6](P6.md) | Waveforms & timing | Частично: VCD sparse indexing/pagination + Surfer/GTKWave handoff; FST/GHW и advanced viewer — external PoC |
| [P7](P7.md) | Golden-vs-RTL visual debugger | Частично: candidate retire JSONL viewer/local first mismatch; no independent proof |
| [P8](P8.md) | HybridCPU CPU Inspector | Частично: read-only CPU probe reader/queries; genuine RTL CPU provenance не подтверждено |
| [P9](P9.md) | Scale, incremental updates, plugin security | Частично: snapshot diff/LRU, graph navigation, bounded tool registry and security; реальный большой workload ещё требует измерений |
| [P10](P10.md) | Packaging/release qualification | Частично: unpackaged win-x64 кандидат и проверки архива. Квалификация выпуска открыта |

Статусы таблицы показывают наличие функциональности, а не текущий результат CI или квалификацию выпуска. Перед работой проверяйте сборку и актуальные исходники. Текущее состояние интеграций — в [external-tools roadmap](External_Tools_Adoption_2026-11-10.md).

## Последовательность

Текущие приоритеты основного UIv2 и интеграции с Core/HWBridge ведутся в [плане модернизации Studio](Studio_Refactoring_Plan.md). Первыми идут Windows QA, реальный producer-consumer E2E, нагрузка и смена публикаций, затем точные связи и provenance. Матрица P0–P10 описывает исходные этапы поставки, включая сценарии прежнего WinUI.

P0 → P1 → (P2 + P3) → P4 → P5 → P6 → P7 → P8 → P9 → P10. Раннее тестирование P4 с концептуальными графами допустимо; P5 зависит от реального CIRCT RTL. P7 зависит от independently verified Golden-vs-RTL источников; P8 охватывает CPU только при наличии достоверных probes.

## Definition of Done

`dotnet build` + smoke → корректная версия contracts → tests negative/security → UI evidence → независимые RTL traces (если утверждается конкретная аппаратная функция). CI BUILD PASS не означает Golden↔RTL PASS. Все интеграции имеют explicit fallback и блокирующие diagnostics при ошибках.

## Интеграция

- [Возможности внешних инструментов](External_Tools_Adoption_2026-11-10.md) и [очередь проверок](External_Tools_Integration_Queue.md).
- [План UI и native acceptance](External_Tools_Refactor_Plan.md).
- [Изоляция запуска Slang/Yosys на исходниках](external-tools-isolation-evidence/README.md).
- [Зависимости от CircuitWeave](CIRCUITWEAVE_COMPILER_TODO.md) и [контракт публикации](../architecture/FILE_PUBLICATION_AND_LAUNCH.md).
