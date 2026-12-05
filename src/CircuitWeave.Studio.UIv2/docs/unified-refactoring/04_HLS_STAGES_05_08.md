# 04 — Рабочие области S05–S08 (U3, U6–U8)

[Core semantic slices и V0–V7](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md) · [03](03_HLS_STAGES_01_04.md). Сохранять independent proof authority и distinction actual artifact / observation / verification / qualification.

## S05 SystemVerilog — UI-S05

[План](../strategy/migration/PLAN_S05-RTL.md). Точки: [RtlWorkspacePage](../../Views/RtlWorkspacePage.cs), [Navigation](../../Navigation), [Rtl](../../Rtl), [Traceability](../../Traceability).
- Нативный редактор/просмотр текста, поиск/диагностика, modules/instances, ports/signals/netlist; большие файлы paged. Producer-owned RTL Design Set: exact design/top ID, compilation units/order/includes/defines/dependency closure, variant/IP/constraints, bytes/digests. RTL lexical module name только display hint.
- Stage05→08 запросить exact current set/top, не отдельный произвольный .sv. Refuse missing dependency/wrong top/stale/mixed revision; old partial RTL remains viewable with limits. Native lint/format preview/compile-only through existing approved tools, не редактировать production artifact и не выдавать lint за proof.
- Выход: действительный RTL candidate и переход по explicit scope, exact source relation только when mapped; negative no RTL, wrong digest/top, ambiguous names, stale mapping, unsupported version. HWIR доступен при отсутствии RTL.

## S06 Simulation — UI-S06

[План](../strategy/migration/PLAN_S06-SIMULATION.md), [CPU Retire](../strategy/migration/PLAN_UXV2-CPU-RETIRE.md). Точки: [SimulationWorkspacePage](../../Views/SimulationWorkspacePage.cs), [WaveformIndexedViewport](../../Waveforms/WaveformIndexedViewport.cs), [ObservedTimelineModel](../../Waveforms/ObservedTimelineModel.cs), [RetireWorkspacePage](../../Views/RetireWorkspacePage.cs).
- Общий workspace сценариев Core/providers: Golden C#, behavioral/scheduled HWIR, structural HWIR, RTL, netlist, FPGA/device — только supported capabilities. Invoke/step/stream/memory/reset/trace, input domain, seed/budget, clocks/reset, transactions/IDs, faults/interrupts and observations. Не запускать произвольный C# внутри UI, не заменять FPGA software fallback.
- VCD/waveform actual timescale/tick, signal groups, zoom/ruler/cursors A/B, indexed windows, export bounded CSV/SVG, marker/navigation to exact artifact. Preserve existing waveform/retire features; unknown X/Z не zero. Functional/cycle/transaction comparison, retire/stutter relation, first divergence, no implicit equal cycle across models. Missing trace/clock/mapping distinct from empty real result.
- Выход: реальная трасса и сравнение только с одинаковым согласованным scenario, explicit provider identity. Negative missing timescale, malformed/truncated waveform, stale selection, different clock/domain, unsupported provider, dropped/duplicate transaction, cancelled run. Compare demonstration and production separately. No proof promotion.

## S07 Verification — UI-S07

[План](../strategy/migration/PLAN_S07-VERIFICATION.md). Точки: [VerificationWorkspacePage](../../Views/VerificationWorkspacePage.cs), [EvidenceMatrixProjector](../../Evidence/EvidenceMatrixProjector.cs), [EvidenceReportReader](../../Evidence/EvidenceReportReader.cs).
- Единая матрица независимых категорий V0 (capture/identity), V1 (IR legality), V2 (Golden↔IR behavior), V3 (HWIR↔RTL), V4 (temporal relation), V5 (formal domain), V6 (RTL↔netlist), V7 (target physical). Не требовать линейного прохождения всех для каждого profile. P optional per-run verification; E scoped tests; Q applicable existing P02/P06 and target gates.
- Show subject/variant/hash/authority, assumptions, method, coverage, depth, non-vacuity, first mismatch and evidence/log links. Timeout, out-of-domain, mutation not detected, wrong scope, missing logs/authority, producer self-report cannot be PASS. Proof != raw integrity; display exact verified bounded scope and residual gaps. Initiate explicit authorized verifier action only through existing provider contract.
- Выход: реальный typed evidence/counterexample, exact mapping when available. Negative producer exit0 only, fake signature/role, wrong digest domain or subject, insufficient depth, P→Qualified attempt, unavailable solver. Existing Evidence Matrix persists. M6-Q verification distinct from M8-Q retained replay and UI loader acceptance.

## S08 Physical Design — UI-S08

[План](../strategy/migration/PLAN_S08-PHYSICAL.md), [contract proposal](../strategy/08-PHYSICAL-CONTRACT-PROPOSAL.md). Точки: [PhysicalWorkspacePage](../../Views/PhysicalWorkspacePage.cs), [PhysicalWorkspaceProjection](../../Physical/PhysicalWorkspaceProjection.cs), [PhysicalProgressDialog](../../Physical/PhysicalProgressDialog.cs), [PhysicalExperimentSummary](../../Physical/PhysicalExperimentSummary.cs).
- Exact top/Design Set from S05, profile/target, constraints, FPGA device/PCF or ASIC PDK/libraries/corners, tool capabilities and actual receipt. Supported actions through approved providers: synthesis, placement/routing, STA and applicable DRC/LVS, power estimation only when actual data with unit/method/scope. Report previews and unqualified WSL experiments retained separately from qualified flow.
- P/E may explore actual unqualified implementation, never signoff. Q FPGA CW-INT-15 requires accepted RTL and real synth/P&R/STA; ASIC CW-INT-16 separate physical/signon gates and independent evidence. Missing PDK/constraints/tool/accepted RTL for Q blocks action not whole app. No synthetic WNS/Fmax/power or comparison across incompatible scope. Metrics estimate vs measured, method and uncertainty.
- Show progress/Cancel/CleaningUp and real logs; gate held to process tree termination and cleanup. Prior workspace preserved. No default automatic OpenROAD/nextpnr execution; explicit action/approval only.
- Выход: typed scoped physical report, exact artifact/target references, reproducible isolated run when available; negative stale/wrong top, missing deps/units/corner/PDK, incompatible target, cancellation/timeout/cleanup failure, report-only cannot promote. See [06](06_TOOLS_AND_LIFECYCLE.md).

Все стадии доступны independently as read-only views when data exists. Не открывать malformed bundle; missing optional evidence doesn't block correct candidate. Independent proof or target qualification from different revision never transferred.
