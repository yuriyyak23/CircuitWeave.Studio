# 03 — Рабочие области S01–S04 (U4–U6)

[Core semantic slices](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md) · [стратегия UIv2](../strategy/README.md). Рабочие области S01–S08 Studio не равны семантическим срезам S0–S8 Core. Все новые действия с семантикой формируют запрос Core; read-only projection может развиваться раньше при наличии реальных артефактов. Для каждой стадии: inventory → validated versioned projection → content-first UI → tests → native QA. Нет данных — объяснение, не демонстрационные фиктивные значения.

## S01 C# Sources — UI-S01

[Существующий план](../strategy/migration/PLAN_S01-SOURCES.md), [IDE UX](../strategy/migration/PLAN_S01-SOURCES-UX-MODERNIZATION.md). Точки: [SourceWorkspacePage](../../Views/SourceWorkspacePage.cs), [SourceWorkspaceIndex](../../Source/SourceWorkspaceIndex.cs), [SourceDocumentIdentity](../../Source/SourceDocumentIdentity.cs), [SolutionOutline](../../Source/SolutionOutline.cs).
- Развить explorer и source editor/viewer: captured vs working source, exact root/overload, project graph, configuration/TFM, dependency and generated-source inventory, search/diagnostics, typed scope и supported/refused C# operations. Read-only captured file; редактирование внешнего файла и rebuild отдельно.
- По Core S1/S2: CFG basic blocks/branches/SSA, call graph, effects, source spans/lineage, unreachable/refusal reason. Не строить независимый Roslyn compiler или семантический вывод UI. Навигация к исходнику только по typed exact identity; synthetic/optimized-away/unmapped различать.
- Выход: real captured project и typed source projection, exact navigation и diagnostics. Negative same-name overload, missing source, wrong digest, stale snapshot, unsupported branch, huge inventory. Сохранить file tabs/partial-declaration navigation и legacy views.

## S02 Bindings & IP — UI-S02

[Существующий план](../strategy/migration/PLAN_S02-BINDINGS.md). Точки: [BindingsWorkspacePage](../../Views/BindingsWorkspacePage.cs), [BindingsLockComparePanel](../../Views/BindingsLockComparePanel.cs), [BindingsPassiveCapturePanel](../../Views/BindingsPassiveCapturePanel.cs).
- Разделить режим проверки и hardware execution intent. Показывать доступные Core profile/capability, значения, единицы, происхождение, scope и причину выбора.
- Шесть intent modes (не шесть компиляторов): Combinational — чистая логика; CycleExact — sample/commit, reset/stall; FixedLatency — acceptance/availability/transfer; AutoScheduled — допустимый интервал и цели; Pipelined — latency, II, capacity, hazards; Elastic — ready/valid, finite buffers, ordering/progress. Несовместимые сочетания блокирует Core, UI объясняет.
- Редактор внешнего intent: semantic requirements (не ослаблять), hard constraints (не менять оптимизацией), objectives (priority/units), preferences (отклонение), inference (rationale/scope), override (только законный). Часы/сброс, latency/II/throughput, resources, memory region/ports/banks, protocol, topology, IP function/width/clock/reset/license/evidence. Показывать конфликт и unsupported fields, отправлять новый request, не менять lock текущего снимка.
- Использовать существующие IP/CSR/FuseSoC/Bender/PeakRDL read-only integration по capability и реальным contracts; не вводить конкурирующий каталог/authority. Выход: typed manifest/lock inspection + supported intent authoring; negative stale lock/port/clock conflict/infeasible hard constraint/unknown profile. No invented qualified IP.

## S03 HWIR — UI-S03

[Существующий план](../strategy/migration/PLAN_S03-HWIR.md). Точки: [HwirWorkspacePage](../../Views/HwirWorkspacePage.cs), [HwirGraphProjection](../../Graph/HwirGraphProjection.cs), [HwirViewportModel](../../Graph/HwirViewportModel.cs), [HwirGraphWindowNavigation](../../Graph/HwirGraphWindowNavigation.cs).
- Три distinct projections: behavioral (CFG/SSA/effects), scheduled (operations, time, binding, storage), structural (canonical HWIR modules/instances/ports/nodes/signals, registers/enable/reset, memory, mux/control). Optional versioned producer data; старый hwir/v0.1 не reinterpret, новые mandatory profiles/schema только после paired reader. Combinational/DSL может не иметь schedule — NotApplicable только из установленного контракта, не выдумывать stage.
- Иерархия, zoom/pan, filter, search, selected node inspector, typed widths/signedness/clock domain, logical region/address/alias/port/RDW only when reported. Cross-probe many-to-many; no name matching; distinct canonical vs preview digest. Source/table ROM intent и complete closure Core-owned (ADR-0021).
- Выход: real structural graph и optional behavioral/scheduled view when provided; negative dangling edge, duplicate IDs, wrong version/digest, stale selection, unsupported memory, large graph paging and cancellation. Table fallback accessible.

## S04 Optimization — UI-S04

[Существующий план](../strategy/migration/PLAN_S04-OPTIMIZATION.md), [запрос producer journal](../S04_PRODUCER_JOURNAL_REQUEST.md). Точки: [OptimizationWorkspacePage](../../Views/OptimizationWorkspacePage.cs), [OptimizationWorkbenchProjector](../../Optimization/OptimizationWorkbenchProjector.cs), [OptimizationPreviewProjector](../../Optimization/OptimizationPreviewProjector.cs).
- Развести semantic/hardware/temporal/technology passes, compiler-pass chronology vs hardware operation schedule. Показывать pre/post identities, before/after diff, lineage, assumptions, refusal/validation, exact pass version, optional duration только из actual journal. No fictitious history if absent.
- Schedule Explorer: time assignments, dependency edges incl separation/loop distance, latency vs occupancy vs issue interval, recurrence/II, units/ports/banks, storage lifetimes, pipeline valid/stall/flush; resource occupancy per cycle по проверенным producer fields. Infeasible reason/hard constraints/feasibility certificate vs optimality Unknown; не реализовывать scheduler в UI.
- DSE request: change legal intent → Core rebuild → immutable alternative, compare same semantic contract/scope. See [05](05_UX_PERFORMANCE_DSE.md).
- Выход: real journal/schedule projections, stable graph/timeline/table selection, independent alternatives; negative missing journal, mismatched digest, stale/illegal schedule, unsupported mandatory projection, incomparable metrics. Нет Core schedule — показывать существующие MLIR preview/compare, а не пустую имитацию расписания.
