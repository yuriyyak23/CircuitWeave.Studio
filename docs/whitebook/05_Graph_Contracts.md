# Графы, идентификаторы, иерархия

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

Формат `cwstudio.graph/v1` содержит SnapshotId, TopModuleId, Nodes, Edges, SourceLocation, Provenance и Trust. NodeId должен быть глобально уникален внутри snapshot, edge endpoints разрешимы, список имен и разрядностей представляется текстом без догадок. Иерархия модулей не тождественна логическому netlist; Studio хранит Kind: Module, Instance, Port, Operation, Register, Memory, Channel, IpBlock.

## API и реализация

Для больших CPU графов требуется lazy expansion, hierarchical clustering, фильтр по lanes/contexts, virtualized rendering и индекс стабильных идентификаторов. Graphviz/ELK layout создаётся из immutable snapshot, результаты кэшируются по hash(graph/layout/options); layout не меняет семантический origin. Структурные циклы во взаимных module instances должны выявляться компилятором, а не UI.

## Граница ответственности / Gate

Текущий DotGraphExporter реализует воспроизводимый DOT. Требования к будущему layout: одинаковый вход/настройки должны давать стабильный экспорт; 100k+ узлов должны не блокировать UI.
