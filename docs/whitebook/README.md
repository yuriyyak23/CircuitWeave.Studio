# CircuitWeave Studio — Whitebook v0.1

Цель: независимо от компилятора показать C# hardware structure, typed HWIR, RTL-schematics, waveform/retire traces и evidence в WinUI 3 / Microsoft.UI.Reactor на .NET 11. Whitebook фиксирует принципы и границы архитектуры. Текущее состояние работ описано в [roadmap](../roadmap/README.md).

## Принцип принадлежности семантики

**Golden ISE** владеет ожидаемой аппаратной функцией → **CircuitWeave** владеет admission, HWIR, CIRCT и proof → **Studio** только читает неизменяемые snapshots и представляет их. Reactor Component.Render — UI-перерисовка, не hardware tick. Schematic/trace — не самостоятельное доказательство эквивалентности.

## Разделы

- [00_Executive_Summary — Назначение и границы](00_Executive_Summary.md)
- [01_Principles_and_Authority — Семантические владельцы](01_Principles_and_Authority.md)
- [02_Product_Architecture — Схема подсистем](02_Product_Architecture.md)
- [03_Reactor_WinUI_UI — Reactor + WinUI](03_Reactor_WinUI_UI.md)
- [04_Project_Workspaces — Проекты и снимки](04_Project_Workspaces.md)
- [05_Graph_Contracts — Графы и иерархия](05_Graph_Contracts.md)
- [06_Provenance_and_SourceMap — Source maps](06_Provenance_and_SourceMap.md)
- [07_Hwir_Inspector — HWIR inspector](07_Hwir_Inspector.md)
- [08_Rtl_and_Schematic — SystemVerilog и схемы](08_Rtl_and_Schematic.md)
- [09_Waveforms_and_Time — VCD/FST](09_Waveforms_and_Time.md)
- [10_Golden_vs_RTL — Golden ISE и RTL: архитектурное сравнение](10_Golden_vs_RTL.md)
- [11_HybridCPU_Inspector — Панели подсистем HybridCPU-v2](11_HybridCPU_Inspector.md)
- [12_Verification_Explorer — Evidence-first verification explorer](12_Verification_Explorer.md)
- [13_Tool_Providers — Внешние визуализаторы и Provider SPI](13_Tool_Providers.md)
- [14_WebView2_and_Security — WebView2, SVG/HTML и границы доверия](14_WebView2_and_Security.md)
- [15_Performance_and_Large_Graphs — Масштабирование визуализации CPU](15_Performance_and_Large_Graphs.md)
- [16_Integration_and_Versioning — Версионирование и интеграция с CircuitWeave](16_Integration_and_Versioning.md)
- [17_Extensibility — Расширения, API и аппаратные templates](17_Extensibility.md)
- [18_Release_and_Test — CI, версии SDK и упаковка](18_Release_and_Test.md)
- [19_Threat_Model_and_Risks — Угрозы, риски и вопросы](19_Threat_Model_and_Risks.md)

## Нормативные источники

- [CircuitWeave HWIR + Bindings](https://github.com/yuriyyak23/CircuitWeave)
- [Golden HybridCPU-v2 snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL)
- [Microsoft.UI.Reactor](https://github.com/microsoft/microsoft-ui-reactor)
- [WinUI 3 / Windows App SDK](https://learn.microsoft.com/en-us/windows/apps/)
- [Yosys](https://github.com/YosysHQ/yosys) · [netlistsvg](https://github.com/nturley/netlistsvg) · [Surfer](https://surfer-project.org/)
