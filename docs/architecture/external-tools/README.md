# Границы интеграции внешних инструментов

Актуальные статусы — в [roadmap](../../roadmap/External_Tools_Adoption_2026-11-10.md), последовательность — в [плане рефакторинга](../../roadmap/External_Tools_Refactor_Plan.md). Наличие описания не означает установленный инструмент.

`ToolProviders/External`, `RtlSource/External`, `Schematic/External`, `Traces/External`, `WaveformViewers/External`, `EvidenceExplorer/External`, `Integration/External` и WinUI panels содержат контракты и реализации разной степени готовности. Используйте единый registry и approval bridge; сохраняйте bounded readers и fail-closed политики. Неподдержанный инструмент возвращает NotRun/Blocked.

Открытие проекта не разрешает запуск команд, scripts или hooks. Результаты инструментов не повышают уровень доверия к аппаратной эквивалентности. См. [security gates](SECURITY_GATES.md), [viewer formats](VIEWER_AND_FORMATS.md), [providers](../PROVIDERS.md).
