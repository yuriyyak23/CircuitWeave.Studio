# Импорт HWIR и диагностик

**Статус:** архитектурный контракт v0.1 для Studio; не утверждает готовность FPGA/RTL.\n\n**Связь:** [Whitebook index](README.md) · [Roadmap](../roadmap/README.md) · [ADRs](../adr/README.md)\n\n## Назначение и семантика

HwirGraphImport принимает только envelope `hwir/v0.1` с modules, id, ports, nodes и instances. Он отображает структурную проекцию: modules, портовые узлы, операции и hierarchy references, и всегда выставляет StructuralOnly. Он не знает все semantics signedness/X/reset и не заменяет FailClosedHardwareIrValidator. Порт/operation name из JSON нельзя интерпретировать как принятый RTL.

## API и реализация

Граф валидации обнаруживает дубли и dangling edges; более глубокие проверки (multi-driver, SSA, loops, timing, clock domains) принадлежат CircuitWeave. Новые версии HWIR подключаются отдельным schema adapter; на неизвестную версию выдаётся понятная ошибка, не silent parse.

## Граница ответственности / Gate

Первый интеграционный gate: импорт реального кандидата AddWord из CircuitWeave и просмотр origin, когда frontend станет работоспособным.
