# Панели подсистем HybridCPU-v2

> Ниже сохранён проект предметных панелей. Принимаемые source/HWIR/retire наблюдения и реальные доступные views перечислены в [статусе UIv2](../current/STATUS.md#uiv2). Топология из демонстрационного набора не подтверждает извлечение полного CPU.

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

CPU Inspector содержит дерево: Core/Pod → 4 SMT contexts → 8 typed slots (lanes 0–3 ALU; 4–5 LSU; 6 shared DMA/MatrixTile; 7 branch/system), scheduler, stream register file, register banks, memory/interrupt/trap/retire. HardPinned MatrixTile lane6 и per-thread scoreboard должны быть отображаемыми атрибутами, а не созданными из имени узла предположениями.

## Встраивание и реализация

Планируемые views: Slot heatmap по циклам, SMT arbitration timeline, RegFile watch, LSU queues, DMA handshake, MatrixTile streams, retire trace. Их данные поступают из versioned signal-map/architectural-tag contracts CircuitWeave. Если mapping не существует — UI показывает no mapped signals, не имитирует аппаратную активность.

## Ограничения и приёмка

Концептуальный демонстрационный graph разрешён как макет; он всегда помечен «NOT EXTRACTED / NOT VERIFIED» и не должен попадать в API evidence.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
