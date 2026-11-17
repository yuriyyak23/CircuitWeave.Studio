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
| [P10](P10.md) | Packaging/release qualification | Не начат |

Статусы таблицы показывают наличие функциональности, а не текущий результат CI или квалификацию выпуска. Перед работой проверяйте сборку и актуальные исходники. Текущее состояние интеграций — в [external-tools roadmap](External_Tools_Adoption_2026-11-10.md).

## Последовательность

P0 → P1 → (P2 + P3) → P4 → P5 → P6 → P7 → P8 → P9 → P10. Раннее тестирование P4 с концептуальными графами допустимо; P5 зависит от реального CIRCT RTL. P7 зависит от independently verified Golden-vs-RTL источников; P8 охватывает CPU только при наличии достоверных probes.

## Персоналоёмкость (не календарное обещание)

Архитектура и подготовка CI 1–3 чел.-нед.; проект/graph/provenance 4–8; UI layout 4–8; providers и schematic 6–12; waveform/trace 8–16; CPU inspector 10–20; performance/security/release 8–16. Параллельность зависит от наличия compiler artifacts, Windows build agents и EDA tool licenses. Оценки — предварительные и не считаются выполненной работой.

## Definition of Done

`dotnet build` + smoke → корректная версия contracts → tests negative/security → UI evidence → независимые RTL traces (если утверждается конкретная аппаратная функция). CI BUILD PASS не означает Golden↔RTL PASS. Все интеграции имеют explicit fallback и блокирующие diagnostics при ошибках.

## External EDA tool adoption and de-duplication

- [Windows checkpoint ST-EXT-00/01](../implementation/ST_EXT00_01_Windows_Checkpoint.md) и [slang-server checkpoint](../implementation/EXT01_Lsp.md) содержат исторические наблюдения. Текущий запуск slang на исходниках заблокирован до устранения нарушения изоляции.

- [External-tools-first: keep / adopt / freeze, five workflow combinations, PoC and security gates](External_Tools_Adoption_2026-11-10.md). Этот план **дополняет** P0–P10, не меняет authority verification и не доказывает запуск внешних бинарников.
- [План рефакторинга внешних инструментов](External_Tools_Refactor_Plan.md) и [промпт для продолжения](External_Tools_Work_Prompt.md).
- Практическая интеграция external tools идёт по [итерационной очереди](External_Tools_Integration_Queue.md). Source-execution proof/evidence Slang/Yosys вынесен отдельно: [roadmap и критерии](external-tools-isolation-evidence/README.md), [специализированный prompt](external-tools-isolation-evidence/PROMPT.md).

## External compiler dependencies and UI activation

- [CircuitWeave compiler-side TODO (do not implement here)](CIRCUITWEAVE_COMPILER_TODO.md)
- [File publication and WinUI launch](../architecture/FILE_PUBLICATION_AND_LAUNCH.md)

## Execution checkpoint — Studio producer compatibility

- Current CircuitWeave producer contract: [Compiler side implementation matrix](https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/architecture/STUDIO_COMPILER_TODO_IMPLEMENTATION.md), merged in `4a9e3b388de25d3cb6e51d87c2c74772d67a16fe`.
- Studio supports stable `studio.project.json`, `snapshots/<SHA256>/`, `hwir-preview.json`, `source-map.json`, optional `systemVerilog` and `vcdWaveform` artifacts; it now reads candidate `retireTrace` JSONL. The sidecar `studio-build-state.json` is a non-attested diagnostic only.
- Full P1/P3/P6/P7 and end-to-end genuine Roslyn→CIRCT→RTL remain open; this milestone is not hardware verification.
