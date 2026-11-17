# Studio JSON Schemas

- `project.v1.schema.json`: cwstudio.project/v1 authoring files, paths resolved separately.
- `graph.v1.schema.json`: cwstudio.graph/v1 nodes/edges; semantic edge endpoints checked in C#.
- `tracecatalog.v1.schema.json`: read-only VCD declaration catalogs, not transition time-series.
- Upstream `hwir/v0.1` and `hwbindings/v0.2` remain owned by [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave), not by Studio.

All formats are distinct from verification evidence. JSON Schema cannot prove that an RTL circuit is equivalent to Golden C#; it only checks artifact structure.
