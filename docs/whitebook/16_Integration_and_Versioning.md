# Версионирование и интеграция с CircuitWeave

> Действующая интеграция — [версионированные файлы](../architecture/FORMATS_AND_EVIDENCE.md) через один [loader](../architecture/FILE_PUBLICATION_AND_LAUNCH.md). IPC и streaming ниже — проектные расширения.

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Studio работает как отдельный consumer. ICircuitWeaveArtifactBridge читает JSON/HWIR/lock/evidence и не ссылается на Golden runtime DLL или concrete Roslyn/CIRCT types. Поля `schemaVersion`, commit, semantic profile, artifact digests и backend toolchain определяют допустимое преобразование. Для новых форматов предусмотрена таблица миграций; несовместимая версия не читается как v1 молча.

## Встраивание и реализация

Режим обмена: file snapshots (первым), bounded local IPC/CLI (позже), streaming structured trace protocol (после принятия security model). Studio не выполняет compilation во время Render, не имеет authority повышать bindings proposed→verified. Golden model хранится вне проекта Studio.

## Ограничения и приёмка

Gate: чтение реального hwir/v0.1 и правильная provenance; новым contract capabilities соответствуют новые adapters + backward/negative tests.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
