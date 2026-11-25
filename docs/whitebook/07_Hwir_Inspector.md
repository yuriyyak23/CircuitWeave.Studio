# Импорт HWIR и диагностик

> Действующий reader и границы описаны в [матрице совместимости](../architecture/FORMATS_AND_EVIDENCE.md). EXT08 ниже относится к зафиксированному историческому прогону.

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.

**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)

## Назначение и семантика

HwirGraphImport принимает только envelope `hwir/v0.1` с modules, id, ports, nodes и instances. Он отображает структурную проекцию: modules, портовые узлы, операции и hierarchy references, и всегда выставляет StructuralOnly. Он не знает все semantics signedness/X/reset и не заменяет FailClosedHardwareIrValidator. Порт/operation name из JSON нельзя интерпретировать как принятый RTL.

## API и реализация

Граф валидации обнаруживает дубли и dangling edges; более глубокие проверки (multi-driver, SSA, loops, timing, clock domains) принадлежат CircuitWeave. Новые версии HWIR подключаются отдельным schema adapter; на неизвестную версию выдаётся понятная ошибка, не silent parse.

## Граница ответственности / Gate

Проверка совместимости с реальными публикациями CircuitWeave описана в [EXT08](../implementation/EXT08_ProducerBundleProbe.md).
