# Импорт HWIR и диагностик

Integration `HwirGraphImport` принимает `hwir/v0.1` и строит read-only структурную проекцию модулей, портов, операций, драйверов, связей и доступной иерархии экземпляров. Модуль top образует корень снимка. Неизвестная версия отклоняется. Графовый валидатор проверяет идентичности и концы рёбер. [Реализация](../../src/CircuitWeave.Studio.Integration/HwirGraphImport.cs).

Каждый импорт имеет доверие `StructuralOnly`. Семантики signedness, X/Z, clock/reset, SSA, multi-driver и допустимость циклов определяются аппаратным профилем и проверками Core. Имя порта, label операции или наличие пригодного к просмотру графа сами по себе не устанавливают RTL admission.

Точный переход к source/HWIR/RTL работает при наличии принятых идентичностей и привязок. Для новой версии HWIR требуется явный адаптер, проверка детерминированности ID и positive/negative consumer fixtures. [Совместимость](../architecture/FORMATS_AND_EVIDENCE.md#compatibility-matrix) · [Source maps](06_Provenance_and_SourceMap.md).
