# S03 · HWIR — стратегия

**Цель.** Превратить опубликованный HWIR из списка имён в инженерно
полезную структурную модель с графом, иерархией, портами, типами и связями.
Семантика графа должна следовать существующим HWIR contracts, а не
дорисовываться интерфейсом.

## Источники

UIv2: StudioWorkspaceSession.Graph.Nodes/Edges, Graph.SnapshotId,
TopModuleId, source map, read-only graph projection.
CircuitWeave owns canonical HWIR serializer, typed validation, elaboration,
module/instance identities, port/clock/reset semantics.
Graphviz — только внешняя layout-операция, не компилятор/верификатор.

## Главный экран

Центр (основная площадь): zoom/pan/fit/selection interactive graph. Слева
TreeView Modules / Instances / Ports / Clocks / Registers / Operations.
Справа Object Inspector: kind, width/type, module/instance path, edge
direction, source relation, original SHA and precise trust level. Нижняя
панель Problems/Graph Diagnostics. Переключаемые представления Graph |
Hierarchy | Table без дублирования пяти других toolbar-строк.
Minimap — только если граф действительно большой.

Контент структурирован двумя уровнями:
1) module hierarchy (defined module ≠ each instance);
2) selected bounded slice — узлы и edges внутри модуля или вокруг
selected object. Линии строго следуют опубликованным typed edge references.
Unknown/unresolved refs обозначаются, не создавая несуществующие связи.

## Сценарии

- Open top module → Fit → expand child module → select operation/register.
- Filter by kind/ports/clocks, search exact node ID and navigate upstream source
  только при admitted exact mapping.
- Click RTL cross-probe лишь при independently qualified or explicit
  candidate mapping scope; candidate remains distinct/unqualified.
- Compare immutable snapshots by exact node identities and digests, not names.
- Export SVG/PNG graph as **visualization**, никогда as evidence.
- External pinned Graphviz layout from current accepted graph only, with
  explicit one-use approval, fixed argv and bounded output.

## Performance & security

Use indexing, virtualization, visible subset and cancellable background
projection. Target 10k+ published nodes without constructing every
native visual simultaneously (actual budget measured). Source data
stale during projection → discard result, preserve prior capture.
No arbitrary Graphviz DOT injection into shell; provider isolation and
SVG/WebView strict CSP unchanged. Native WinUI graph first, advanced netlist
rendering may be external; no second universal schematic engine.

## States and acceptance

No project, graph present/unknown schema, invalid edge, missing node,
large graph truncated, layout unavailable, source unmapped, stale, selected
object from previous revision. No phantom wires and no hardware PASS label.
**S03-A** typed projection/index, **S03-B** canvas/navigation,
**S03-C** Graphviz handoff + exact links, **S03-D** scale/UIA QA.
DoD: graph dominates viewport at 1440×900, supports keyboard selection,
bounded 10k-node benchmark and correct empty-state fallback.
Core P03/P04, Studio P4, UX graph projection security are dependencies.
