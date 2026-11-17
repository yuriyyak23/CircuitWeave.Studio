# Внешние визуализаторы и Provider SPI

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Предусмотреть IStudioVisualizationPipeline, IStudioToolExecutor и ToolBridge adapter. Graphviz DOT→SVG, Yosys→JSON, netlistsvg→SVG, DigitalJS для небольших netlists, WaveDrom→SVG, Surfer/GTKWave для VCD/FST, OpenROAD placement viewer при наличии ASIC physical DB. Инструменты должны иметь точные версии, разрешённые пути, лицензии, timeout, лимиты входов/выходов и reproducible artifact digest.

## Встраивание и реализация

Нельзя запускать произвольную команду из project manifest. Только именованный provider из allowlist с зафиксированным tool identity, разрешённым workspace, argv без shell и отдельным процессом. Нативные FPGA/ASIC инструменты не встраивать в Core; использовать ToolBridge и IPC. Вся визуализация предоставляет исходный байтовый artifact и semantic classification.

## Ограничения и приёмка

Первые провайдеры — DOT exporter без процесса, далее Graphviz. Yosys/netlistsvg интегрировать только когда возникнут реальные generated RTL assets.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
