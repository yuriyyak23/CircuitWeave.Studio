> **CURRENT STATUS (2026-12-30).** Whitebook chapters describe Studio architecture and intended contracts. Current consumer status is governed by the RepairPlan Studio handoff and CWFunctionalGapPlan. Studio Integration `0376e142` remains CandidateOnly pending same-attempt Host inputs. Historical hashes and chapter claims require current handoff verification.`n`n# CircuitWeave Studio — Whitebook

Whitebook описывает поддерживаемый UIv2, архитектуру продукта и границы доказательств. Срез для этой редакции — Studio `150dc2bb6bb83fb06805f20acbbf91db1b264ba0` и Core `db75bd383d49b40db9400fb2c1dbf12271893929`, проверенные 29 ноября 2026 года.

- [Маршруты workspace и C# HLS](04_Project_Workspaces.md) описывают допущенные данные, явный Core build и подтверждённую область.
- [Контракты публикации](../architecture/FORMATS_AND_EVIDENCE.md) и [инструменты](../architecture/PROVIDERS.md) определяют форматы, версии и исполняемые возможности.
- [Проверки и evidence](18_Release_and_Test.md) отделяют текущий исходный код, датированные live прогоны, нативную приёмку и qualification. Крупные логи, proof packs и отдельные артефакты прогонов могут храниться вне Git.
- [Текущее состояние](../current/STATUS.md) содержит следующие пакеты работ. [Текущее состояние](../current/STATUS.md) ведёт к планам и датированным материалам. [Реестр](../current/documents.json) помогает найти статус остальных документов.

Golden ISE задаёт внешний эталон, HardwareBridge владеет происхождением compiler inputs на своём маршруте, Core — аппаратной семантикой и публикацией, Studio — оркестрацией согласованных действий, допуском и представлением. Независимая проверка подтверждается отдельными связанными evidence.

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
- [13_Tool_Providers — Внешние инструменты](13_Tool_Providers.md)
- [14_WebView2_and_Security — Нативное отображение, SVG и web-адаптер](14_WebView2_and_Security.md)
- [15_Performance_and_Large_Graphs — Масштабирование визуализации CPU](15_Performance_and_Large_Graphs.md)
- [16_Integration_and_Versioning — Версионирование и интеграция с CircuitWeave](16_Integration_and_Versioning.md)
- [17_Extensibility — Расширения и подключение инструментов](17_Extensibility.md)
- [18_Release_and_Test — CI, версии SDK и упаковка](18_Release_and_Test.md)
- [19_Threat_Model_and_Risks — Угрозы, риски и вопросы](19_Threat_Model_and_Risks.md)

## Нормативные источники

- [CircuitWeave HWIR + Bindings](https://github.com/yuriyyak23/CircuitWeave)
- [Golden HybridCPU-v2 snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL)
- [Microsoft.UI.Reactor](https://github.com/microsoft/microsoft-ui-reactor)
- [WinUI 3 / Windows App SDK](https://learn.microsoft.com/en-us/windows/apps/)
- [Yosys](https://github.com/YosysHQ/yosys) · [netlistsvg](https://github.com/nturley/netlistsvg) · [Surfer](https://surfer-project.org/)
