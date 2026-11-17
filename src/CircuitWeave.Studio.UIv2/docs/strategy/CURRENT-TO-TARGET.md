# Current master → target UX: честная карта разрывов

S06 строка актуализирована по master `7bcc4c2c` после слияния PR #18/#24; остальные строки отражают исходный архитектурный аудит, а не повторную современную проверку этих этапов. Подробности: [S06 implementation IV](../implementation/S06_STAGE_IV_EDGE_NAVIGATION.md).\n\nСостояние по исходникам Studio UIv2 и предоставленным двум скриншотам
(17 ноября 2026). Это НЕ native validation всех loaded-project views.
На обоих пользовательских снимках No project: видны меню/вкладки, 8 плиток,
пустой Explorer и Physical empty state.

| Stage | Сейчас в UIv2 source | Следующий UX-инкремент | Upstream blocker |
|---|---|---|---|
| S01 C# | SourceWorkspacePage выводит bounded symbols; при отсутствии SourceInventory — empty | Read-only code editor, tree/filter, exact definition | Actual captured text/qualified source mapping |
| S02 Bindings | BindingsWorkspacePage перечисляет admitted HardwareBindings artifacts | Matrix locks/ports/clock/protocol/qualifications | Typed binding resolution evidence |
| S03 HWIR | HwirWorkspacePage: bounded Graph.Nodes tabular preview, Inspector ID | Content-first interactive typed graph, hierarchy, Canvas | Graph projection/layout, canonical semantics for proofs |
| S04 Optimization | OptimizationWorkspacePage перечисляет MLIR artifact sizes | True pass chronology and immutable diff | Producer pass reports with input/output hashes |
| S05 RTL | RtlWorkspacePage показывает bounded RTL text | Syntax-aware read-only editor, module tree, diagnostics | Verified mapping upstream; source execution gates |
| S06 Simulation | В master после PR #18/#24: синхронные 8-row canvas/ruler, SHA-bound multirow index, carry-in, cursor probe, scope tree, 100k worker signal search, pin/page, A/B ticks; без симулятора/verification claim | Stage IV [Draft #27](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/27): exact indexed Prev/Next через 100-event page; затем native keyboard/UIA/perf, dense pagination, условный retire viewer | Отдельно: digest-bound simulator run, VCD/RTL/Golden/retire clock mapping, approved external viewer host; Windows native QA NotRun |
| S07 Verification | VerificationWorkspacePage перечисляет report artifacts/UNQUALIFIED | Scoped evidence matrix, counterexamples, mismatch | Independent attestation and qualified evidence ladder |
| S08 Physical | PhysicalWorkspacePage всегда показывает no qualified report | Report prerequisites map, then actual timing/PPA views | Dedicated versioned physical report contract |

Текущая StageAvailability имеет лишь NoProject, NoArtifact, AvailableUnqualified;
нет явных execution/evidence/tool axes. StageId.Physical currently returns 0 by
design. Не добавлять в UI имитацию прогресса "8/8" на основе art count.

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
