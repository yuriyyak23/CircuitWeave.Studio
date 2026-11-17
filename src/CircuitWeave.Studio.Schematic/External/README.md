# External netlist visualization

**Назначение:** ROHD Schematic Viewer, netlistsvg, ELK/Graphviz визуализируют actual Yosys JSON; `YosysNetlistInspector` продолжает структурную fail-closed проверку. Не считать эту схему HWIR graph или доказанной логикой.

Только объявления интерфейсов, records и типов для последующих адаптеров. Существующие безопасные readers/executors остаются владельцами фактического чтения и запуска. Нет автоматической установки/запуска инструментов, снятия CSP, доверия внешним строкам PASS или реализации rendering.
