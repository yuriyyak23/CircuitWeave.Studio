# External cross-probing and compiler artifacts

**Назначение:** Только snapshot-bound mapping для чужих HDL/viewer/proof representations и отображение readonly FuseSoC/PeakRDL/PULP artifacts. Studio не строит IP и не присваивает квалификацию.

Только объявления интерфейсов, records и типов для последующих адаптеров. Существующие безопасные readers/executors остаются владельцами фактического чтения и запуска. Нет автоматической установки/запуска инструментов, снятия CSP, доверия внешним строкам PASS или реализации rendering.
