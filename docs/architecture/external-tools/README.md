# Границы интеграции внешних инструментов

> Текущие регистрации и операции перечислены в [матрице providers](../PROVIDERS.md). Ниже приведены требования к расширениям, форматы или порядок внедрения. Результаты version probes и лабораторных границ имеют ограниченную область.

Актуальные статусы — в [roadmap](../../roadmap/External_Tools_Adoption_2026-11-10.md), последовательность — в [плане рефакторинга](../../roadmap/External_Tools_Refactor_Plan.md). Наличие описания не означает установленный инструмент.

CircuitWeave Studio is a Windows application; native Linux launch, UI porting, and standalone Linux packaging are not currently planned. Linux-specific functionality is in scope only where required for Windows-hosted external tools through WSL and an approved host workflow. WSL is not, by itself, a production isolation boundary; tool execution remains subject to pinned identity, approval, bounded resources, cancellation, and the separate evidence gates.

`ToolProviders/External`, `RtlSource/External`, `Schematic/External`, `Traces/External`, `WaveformViewers/External`, `EvidenceExplorer/External`, `Integration/External` и UIv2 panels содержат контракты и реализации разной степени готовности. Используйте единый registry и approval bridge; сохраняйте bounded readers и fail-closed политики. Неподдержанный инструмент возвращает NotRun/Blocked. Старые WinUI panels — только справочный архив и не модернизируются.

Открытие проекта не разрешает запуск команд, scripts или hooks. Результаты инструментов не повышают уровень доверия к аппаратной эквивалентности. См. [security gates](SECURITY_GATES.md), [viewer formats](VIEWER_AND_FORMATS.md), [providers](../PROVIDERS.md).
