# Viewer and format adaptation policy

**Назначение:** закрепить границы между форматами, чтобы будущие адаптеры не подменяли семантику.

| Pipeline | Вход | Выход / пользовательский результат | Ограничение |
|---|---|---|---|
| slang/slang-server | SV source set, defines, top | references, diagnostics, hierarchy | результат LSP не устанавливает proven source↔RTL identity |
| Yosys + ROHD/netlistsvg | pinned Yosys JSON | read-only schematic view | netlist graph ≠ HWIR source graph |
| wellen + ROHD/WaveCrux | VCD/FST/GHW | paginated signals, X/Z, cursors, bus transactions | clocks/timebase must be explicit |
| SBY/EQY/MCY | exact formal artifacts | properties, witness navigation, mutation coverage | raw PASS не поднимает Verified |
| FuseSoC/PeakRDL/PULP | compiler-published build/IP/CSR | read-only component tree/register map | Studio никогда не запускает IP generation при загрузке проекта |

Для каждого будущего провайдера документировать input-size/CPU/memory budgets, content hashes, vendor format-version и bidirectional selection-map evidence.
