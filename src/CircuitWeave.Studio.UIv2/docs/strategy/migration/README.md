# Карта переноса старого CircuitWeave Studio WinUI → UIv2

**Исходный срез:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` · 18 ноября 2026. **Статус:** planning only, ни один функциональный PR не считается выполненным этой документацией.

Планы собраны по 8 нормативным стадиям S01–S08, двум общим фазам UXV2 и девяти критическим/смежным направлениям из старого UX00–UX19. **Все ссылки ведут на существующие файлы старого `src/CircuitWeave.Studio.WinUI`**, а перечень UIv2 точек интеграции не означает идентичной функциональности.

| ID / приоритет | Направление | План | Исполнительный промпт |
|---|---|---|---|
| S01-SOURCES · P1 | S01 · C# Sources и исходная идентичность | [PLAN](PLAN_S01-SOURCES.md) | [PROMPT](prompts/PROMPT_S01-SOURCES.md) |
| S02-BINDINGS · P1 | S02 · Bindings/IP, CSR и provenance | [PLAN](PLAN_S02-BINDINGS.md) | [PROMPT](prompts/PROMPT_S02-BINDINGS.md) |
| S03-HWIR · P1 | S03 · HWIR Graph, hierarchy и source-bound navigation | [PLAN](PLAN_S03-HWIR.md) | [PROMPT](prompts/PROMPT_S03-HWIR.md) |
| S04-OPTIMIZATION · P1 | S04 · MLIR Optimization и Pass Timeline | [PLAN](PLAN_S04-OPTIMIZATION.md) | [PROMPT](prompts/PROMPT_S04-OPTIMIZATION.md) |
| S05-RTL · P1 | S05 · SystemVerilog, netlist и диагностика | [PLAN](PLAN_S05-RTL.md) | [PROMPT](prompts/PROMPT_S05-RTL.md) |
| S06-SIMULATION · P1 | S06 · Waveforms, VCD/FST и trace visualization | [PLAN](PLAN_S06-SIMULATION.md) | [PROMPT](prompts/PROMPT_S06-SIMULATION.md) |
| S07-VERIFICATION · P1 | S07 · Verification/Evidence, diagnostics и формальные отчёты | [PLAN](PLAN_S07-VERIFICATION.md) | [PROMPT](prompts/PROMPT_S07-VERIFICATION.md) |
| S08-PHYSICAL · P2 | S08 · Physical Reports, Timing и PPA | [PLAN](PLAN_S08-PHYSICAL.md) | [PROMPT](prompts/PROMPT_S08-PHYSICAL.md) |
| UXV2-BASE · P0 | UXV2-BASE · Shell, Project Overview, explorer и appearance | [PLAN](PLAN_UXV2-BASE.md) | [PROMPT](prompts/PROMPT_UXV2-BASE.md) |
| UXV2-DOCS · P0 | UXV2-DOCS · Artifact Tabs, split, focus и keyboard UX | [PLAN](PLAN_UXV2-DOCS.md) | [PROMPT](prompts/PROMPT_UXV2-DOCS.md) |
| UXV2-COMPARE · P0 | UXV2-COMPARE · Independent Publication Comparison UX15 | [PLAN](PLAN_UXV2-COMPARE.md) | [PROMPT](prompts/PROMPT_UXV2-COMPARE.md) |
| UXV2-TRACE · P0 | UXV2-TRACE · Traceability Explorer UX06 и F12 | [PLAN](PLAN_UXV2-TRACE.md) | [PROMPT](prompts/PROMPT_UXV2-TRACE.md) |
| UXV2-CPU-RETIRE · P0 | UXV2-CPU-RETIRE · HybridCPU Inspector и Retire Timeline UX08 | [PLAN](PLAN_UXV2-CPU-RETIRE.md) | [PROMPT](prompts/PROMPT_UXV2-CPU-RETIRE.md) |
| UXV2-WELCOME · P1 | UXV2-WELCOME · Guided Tasks, Recent и контролируемый Watcher UX16 | [PLAN](PLAN_UXV2-WELCOME.md) | [PROMPT](prompts/PROMPT_UXV2-WELCOME.md) |
| UXV2-ANALYTICS · P1 | UXV2-ANALYTICS · Engineering Analytics UX17 | [PLAN](PLAN_UXV2-ANALYTICS.md) | [PROMPT](prompts/PROMPT_UXV2-ANALYTICS.md) |
| UXV2-TOOLS · P1 | UXV2-TOOLS · Safe Tool Capability Inspector UX11 | [PLAN](PLAN_UXV2-TOOLS.md) | [PROMPT](prompts/PROMPT_UXV2-TOOLS.md) |
| UXV2-IMPORT · P2 | UXV2-IMPORT · C# Template Wizard UX12 (явно авторский workflow) | [PLAN](PLAN_UXV2-IMPORT.md) | [PROMPT](prompts/PROMPT_UXV2-IMPORT.md) |
| UXV2-REVIEW · P2 | UXV2-REVIEW · Review Bookmarks и Safe Report Export UX19 | [PLAN](PLAN_UXV2-REVIEW.md) | [PROMPT](prompts/PROMPT_UXV2-REVIEW.md) |
| UXV2-QA · P0 | UXV2-QA · Native Accessibility, Perf и Visual Regression UX18 | [PLAN](PLAN_UXV2-QA.md) | [PROMPT](prompts/PROMPT_UXV2-QA.md) |

## Последовательность и ограничения

1. **P0**: UXV2-BASE / UXV2-DOCS exact artifact-tabs + native QA; параллельно UXV2-CPU-RETIRE и предварительный UI-only UXV2-COMPARE/TRACE после определения границ identity.
2. **P1**: S01–S07 реализовывать небольшими независимыми viewer PR; UXV2-WELCOME/ANALYTICS/TOOLS не дублируют уже имеющиеся UIv2 компоненты.
3. **P2 / gates**: S08 typed producer reports, явный C# template authoring UXV2-IMPORT и review/export UXV2-REVIEW.
4. **Обязательная матрица ответственности**: HWIR/Roslyn/RTL/pass/verification — CircuitWeave producer; native host, pins, runtime и approvals — existing ToolProviders; Studio UIv2 — read-only projections, explicit navigation, user-approved local UI-only preferences.

## Критерий завершения пакета

Эти документы — **планы и промпты**, не реализация, smoke PASS или native acceptance. Перед переносом каждого блока проверить актуальность old/new source, правильность snapshot identity, отрицательные сценарии, native Windows UIA/Narrator/DPI, отсутствие несанкционированного EDA/сети. Статусы обозначать `Planned`, `Partial`, `Blocked`, `NotRun`, `Tested` раздельно.

[Архитектурная стратегия](../README.md) · [Delivery Plan](../DELIVERY-PLAN.md) · [Current-to-Target](../CURRENT-TO-TARGET.md) · [Cross-stage acceptance](../ACCEPTANCE.md)
