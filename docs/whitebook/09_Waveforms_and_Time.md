# VCD/FST и временное поведение

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Для небольших схем WaveDrom показывает документированные handshake timing diagrams. Реальные симуляционные трассы исходят из независимых Verilator/cocotb/других RTL tools и сериализуются в VCD/FST. Surfer/GTKWave используются как внешние viewers либо протоколируются в UI. VcdCatalogReader сейчас разбирает только signal declarations из VCD header с ограничением размеров.

## API и реализация

Полноценное дерево waveform требует timescale, event index, signal code aliases, value 0/1/X/Z, signedness и bus slices. Данные отображаются по времени/тактам отдельно от update UI. Сопоставление C# time ↔ RTL cycle возможно только через утверждённый timing contract; timestamp совпадения не доказывают RTL equivalence.

## Граница ответственности / Gate

Проверка: корректный VCD catalog, отказ на незакрытый scope, поддержка больших traces без загрузки всего файла в память (будущий этап).
