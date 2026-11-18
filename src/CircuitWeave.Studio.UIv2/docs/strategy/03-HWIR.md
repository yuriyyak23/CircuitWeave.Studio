# S03 · HWIR — стратегия

> **Срез реализации (17.11.2026):** последовательные S03 PR #16 и #19
> слиты; запуск приложения на предыдущем merged состоянии подтверждён пользователем.
> Stage IV — поиск по опубликованным ID с навигацией совпадений —
> реализован в отдельном Draft PR, но native Windows QA этой новой итерации
> **NotRun**. Работа viewer не означает Hardware Verified.
> Отчёты: [Stage II](migration/PLAN_S03-HWIR.md),
> [Stage III](migration/PLAN_S03-HWIR.md), [Stage IV](migration/PLAN_S03-HWIR.md).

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


## Реализация S03 — актуальные факты

| Подэтап | Source status | Проверка/незакрытое |
| --- | --- | --- |
| S03-A admission/index | Shared Index.Create: уникальные IDs, quarantine duplicate/dangling edges, bounded incident and group index | Native wrong SHA, stale reload and end-to-end QA NotRun |
| S03-B native Graph | Детерминированный directional layout, published edges, selection, inspector, fit/zoom/pan, локальный fan-in/out | 1366×768, 1440×900, реальный HybridCPU, UIA/DPI NotRun |
| S03-B hierarchy/table | Scope/kind/instance outline и таблица видимых записей, предел 56 узлов/96 рёбер | Нет настоящего parent instance path, typed pin IDs |
| S03-B large graph | Merged #19: exact count и bounded window pager, PageUp/PageDown | 10k fixture authored; native p95/memory NotRun |
| S03-B search/navigation | Stage IV source: Find/Next/Previous, F3/Shift+F3, stable ID positions and wrap, background cancellation, capture guards, high-fan-in selected-ID pin | Synthetic negative smoke authored, native Windows key/UIA QA NotRun |
| S03-C exact cross-probe | Blocked: нет admitted unique digest-bound HWIR↔Source↔RTL relation | Требуется producer-owned precise scope/mapping |
| S03-C Graphviz/export | Blocked: UIv2 one-use consent-bound pinned host отсутствует | Внешние инструменты остаются отдельными, never implicit |
| S03-D quality | Пользователь подтвердил запуск предыдущего merged приложения | Реальные скриншоты, process audit, UIA/Narrator/HC/DPI, x64 build, p95 для Stage IV NotRun |

**Implemented in source**, **merged**, **user-reported launch**, **build
verified** и **native QA accepted** — разные состояния. Не считать S03
полностью выпущенным до проверки реальной принятой публикации.

### Правила поиска и навигации (Stage IV)

- Поиск работает только с уникальными опубликованными node IDs уже принятого
  immutable snapshot. Exact case-sensitive ID имеет приоритет, остальные
  совпадения ID fragment / display name / kind упорядочены по ID и показывают
  position / total, Next / Previous и explicit wrap.
- Равные DisplayName не объединяют сущности. Duplicate IDs исключены из
  admitted Index. Search выбирает **точный опубликованный node ID** и
  сбрасывает скрывающие его scope/type/collapse фильтры. При fan-in >56
  выбранный ID остаётся в первой видимой странице. Приоритет отображения
  не создаёт новых аппаратных рёбер.
- Поиск выполняется в cancellable worker. Публикация результата привязана
  к capture identity (project, revision, artifact ID, inspected SHA, Index);
  stale/new-project callbacks отклоняются. Новый ввод отменяет старый
  запрос. Изменение capture очищает search/navigation state; **постоянная
  per-artifact history ещё не реализована**.
- F12/source/RTL переходы не строятся из похожих строк: при отсутствии
  independent exact map показывается Unmapped/Blocked, не вымышленный link.

### Следующая очередь

1. Реальные Windows build/smoke, native UIA/Narrator/keyboard на принятом
   HybridCPU, DPI 100/125/150/200%, Light/Dark/HC, p95/memory, screenshots.
2. Per-artifact viewport/document state с полным immutable identity и
   bounded cache; без переноса selection/search/consent между revision/SHA.
3. Typed definition/instance hierarchy после producer contracts, не
   угадывать parent instance по имени.
4. Typed pin/width и exact Source/RTL probe, Graphviz handoff только после
   отдельной producer/host qualification и согласия на один вызов.
