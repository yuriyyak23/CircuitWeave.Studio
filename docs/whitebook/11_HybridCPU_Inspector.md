# Панели подсистем HybridCPU-v2

UIv2 показывает только принятую структуру, HWIR, исходники, mappings и сохранённые retire observations, доступные для текущего снимка. [Контракты наблюдений](../architecture/FORMATS_AND_EVIDENCE.md). Текущий публичный процессорный пример — [Whole Intel 8080 CPU](../../samples/Actual8080/README.md), отдельный от HybridCPU-v2. Его RTL и физический артефакт не доказывают синтез всего HybridCPU-v2.

Углублённые CPU представления требуют версии architectural tag и signal-map с привязкой к конкретным источникам и публикации. Интерес представляют SMT arbitration, typed slot activity, scheduler, register bank, LSU, DMA/MatrixTile, interrupts, traps и retire. Назначение lane, hard-pinned ресурсы и per-context state должны приходить из опубликованных типизированных данных. При отсутствии контракта или карты UI показывает отсутствие соответствующего наблюдения.

Демонстрационная топология хранится как fixture. Живая сессия отладчика, runtime breakpoint и live replay относятся к отдельному проекту TraceWeave-Studio.
