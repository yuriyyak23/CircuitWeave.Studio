# Current master → target UX: честная карта разрывов

Исторический аудит исходников и двух NoProject скриншотов на 17.11.2026
**до последующих PR**; НЕ native validation всех loaded-project views.
Ниже приведены последующие поправки по текущей реализации.
На обоих пользовательских снимках No project: видны меню/вкладки, 8 плиток,
пустой Explorer и Physical empty state.

| Stage | Сейчас в UIv2 source | Следующий UX-инкремент | Upstream blocker |
|---|---|---|---|
| S01 C# | SourceWorkspacePage выводит bounded symbols; при отсутствии SourceInventory — empty | Read-only code editor, tree/filter, exact definition | Actual captured text/qualified source mapping |
| S02 Bindings | BindingsWorkspacePage перечисляет admitted HardwareBindings artifacts | Matrix locks/ports/clock/protocol/qualifications | Typed binding resolution evidence |
| S03 HWIR | HwirWorkspacePage: bounded Graph.Nodes tabular preview, Inspector ID | Content-first interactive typed graph, hierarchy, Canvas | Graph projection/layout, canonical semantics for proofs |
| S04 Optimization | OptimizationWorkspacePage перечисляет MLIR artifact sizes | True pass chronology and immutable diff | Producer pass reports with input/output hashes |
| S05 RTL | RtlWorkspacePage показывает bounded RTL text | Syntax-aware read-only editor, module tree, diagnostics | Verified mapping upstream; source execution gates |
| S06 Simulation | SimulationWorkspacePage показывает первые точные VCD tick transitions текстом | Actual aligned ruler/rows, indexed viewport, retire views | Timescale/index and real simulator provenance |
| S07 Verification | VerificationWorkspacePage перечисляет report artifacts/UNQUALIFIED | Scoped evidence matrix, counterexamples, mismatch | Independent attestation and qualified evidence ladder |
| S08 Physical | PhysicalWorkspacePage всегда показывает no qualified report | Report prerequisites map, then actual timing/PPA views | Dedicated versioned physical report contract |

StageAvailability по-прежнему описывает только presence, но Project Overview
из слитой UXV2-BASE использует отдельный `StageOverviewProjector` с четырьмя
консервативными осями Artifact/Execution/Evidence/Tool. Physical не создаёт
signoff-метрики из наличия файлов. В UXV2-DOCS II добавлены MRU/history,
native shortcuts и project/revision-bound stage tab keys; SHA-bound артефактные
вкладки, split и Windows QA остаются незавершёнными. Число артефактов
не является процентом выполнения pipeline.

## Системные недостатки из двух скриншотов

- NoProject не сопровождается Recent/sample/task chooser — Explorer пустой.
- Все восемь tiles смотрятся как текстовые кнопки, без отдельного affordance
  "inspect artifact", state facet или краткого next action.
- Physical empty state занимает много ширины, но предлагает только текст;
  нужна структурированная prerequisites panel.
- Stage heading/NoProject repetition уменьшает полезность рабочего экрана.
- Центральная область почти не используется при отсутствии данных;
  это нормально как empty state, но не должно оставаться и при loaded artifacts.

## Приоритет исправления, без фантазии о данных

1. Unified first-run / actionable empty state + Stage Overview facets.
2. Loaded-project snapshots for real producer sample, measured viewport content.
3. Native graph and RTL code viewers.
4. Bounded indexed timing canvas / signal tree.
5. Binding matrix and verification evidence table.
6. Pass timeline only after producer reports.
7. Physical report schema first, dashboard second.

Существующий старший WinUI имеет ряд bounded readers/tool adapters;
их можно повторно использовать через существующие библиотечные контракты,
а не копированием собственного EDA execution engine.
