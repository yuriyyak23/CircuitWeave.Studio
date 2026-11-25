# Масштабирование визуализации CPU

> Текущие численные границы [admission](../architecture/FILE_PUBLICATION_AND_LAUNCH.md#admission-and-session-lifetime) и [VCD](09_Waveforms_and_Time.md) описаны отдельно от целевых benchmark tiers ниже.

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Граф HybridCPU может содержать десятки и сотни тысяч узлов, а waveform — миллионы временных событий. Запрещено отрисовывать каждую leaf cell WinUI tree и читать весь VCD/FST в память. Нужны hierarchical aggregation, lazy node expansion, paging, indexed signal catalog, immutable snapshots, кеш по artifact digest, cancellation и фоновый decode.

## Встраивание и реализация

Renderer tiers: TreeChart/ForceGraph для небольших деревьев, SVG/Canvas/WebView2 для среднего масштаба, Win2D с canvas-level tiling для больших графов. Параллельное преобразование структуры не должно нарушать deterministic IDs. Label/viewport/state кеш отдельно от source/hardware data.

## Ограничения и приёмка

Ввести benchmark набор 100/10k/100k nodes, 1/10/100M waveform events, UX latency budgets и memory instrumentation только после измерения на реальном CPU.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
