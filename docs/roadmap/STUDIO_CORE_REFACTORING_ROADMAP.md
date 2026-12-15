# План рефакторинга и интеграции Studio
Актуализировано 16.12.2026. Общие ID ведутся в [TODO](../../../CircuitWeave-main/docs/TODO.md).

## P0
- CW-AUD-51. Закончить ordinary Host route packed v3 с receiverDomain и returnPort. Сохранить v1/v2.
- CW-AUD-40/41/42. Полные clocked/packed/RAM/scheduled request/result profiles и admission.
- F06. Общий versioned receipt, точные pins manifest, request, toolchain, policy и artifacts.
- RF6-F03. Штатный isolation receipt для explicit Prototype.
- CW-AUD-32/33. Свежая stateful компиляция до принятой UIv2 publication.

## P1
- F11. Принять direct packed/RAM design index в immutable Catalog.
- F12. Декомпозиция StudioRoot, operation ownership, cancellation и cleanup.
- CW-AUD-52. Установить причину Yosys timeout по actual operation.
- S08. Pinned OpenROAD runtime closure и physical flow synthetic ALU8080.
- S06–S07. Simulation, waveform и независимое подтверждение functional/temporal semantics.

## Существующая основа
Request/result readers packed v1/v2/v3, immutable Catalog, pinned inventory и last-good workspace механизмы уже существуют. Core имеет typed SSA, смешанные return/state outputs, clocked/multistage materialization и ROM/RAM primitives.

Изменения должны проходить через существующие entry points. При отказе или отмене сохраняется последний корректный результат. Чтение candidate provenance сохраняет действующие qualification gates.

[STATUS](../current/STATUS.md) · [Общий план](../../../CircuitWeave-main/docs/roadmap/unified-refactoring/README.md)
