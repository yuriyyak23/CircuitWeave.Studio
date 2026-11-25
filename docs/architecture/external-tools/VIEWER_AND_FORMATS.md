# Viewer and format adaptation policy

> Текущие регистрации и операции перечислены в [матрице providers](../PROVIDERS.md). Ниже приведены требования к расширениям, форматы или порядок внедрения. Результаты version probes и лабораторных границ имеют ограниченную область.

Таблица фиксирует границы форматов для действующих и планируемых адаптеров. ROHD и WaveCrux — отдельные проекты, wellen — Rust-библиотека. Статусы см. в [roadmap](../../roadmap/External_Tools_Adoption_2026-11-10.md).

| Pipeline | Вход | Выход / пользовательский результат | Ограничение |
|---|---|---|---|
| slang/slang-server | SV source set, defines, top | references, diagnostics, hierarchy | результат LSP не устанавливает proven source↔RTL identity |
| Yosys JSON / optional schematic adapters | pinned Yosys JSON | read-only schematic view | netlist graph ≠ HWIR source graph |
| wellen or WaveCrux adapters | VCD/FST/GHW | paginated signals, X/Z, cursors, bus transactions | clocks/timebase must be explicit |
| SBY/EQY/MCY | exact formal artifacts | properties, witness navigation, mutation coverage | raw PASS не поднимает Verified |
| FuseSoC/PeakRDL/PULP | compiler-published build/IP/CSR | read-only component tree/register map | Studio никогда не запускает IP generation при загрузке проекта |

Для каждого будущего провайдера документировать input-size/CPU/memory budgets, content hashes, vendor format-version и bidirectional selection-map evidence.
