# Внешние инструменты и границы исполнения

[Матрица providers](../architecture/PROVIDERS.md) определяет текущие операции, ограничения, profile pins и правила согласия. Установка двоичного файла и capability запуска являются отдельными условиями.

- Встроенный layout не создаёт внешнего процесса. Graphviz получает ограниченный DOT в явном действии и возвращает sanitized SVG.
- Verible предоставляет lint/format preview для точного admitted RTL. Icarus native проверяет compile-only. GTKWave получает явный, одноразово разрешённый handoff конкретного VCD.
- Slang и native Yosys допускают утверждённые version probes. Source execution на этих маршрутах закрыт.
- Stage 8 содержит явные WSL эксперименты Yosys generic/HX, boardless nextpnr-ice40, SKY130 HD mapping/OpenROAD, standalone OpenSTA и отдельный pinned sample simulation/power маршрут. Выходы остаются локальными и `CompletedUnqualified`; требуемые зависимости и collateral проверяются каждым provider.
- Общий C# HLS build проходит через закреплённые capture, generator route и Core producer hosts. Отдельные approval scope, cgroup/host pins и receipts определяют область каждого перехода.

В Stage 8 состояние запуска и отмены показывается модальным progress dialog. Процент либо список фактически обработанных файлов требует отдельной телеметрии host/tool. [UI и приёмка](03_Reactor_WinUI_UI.md).
