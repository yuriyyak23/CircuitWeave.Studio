# Расширения и подключение инструментов

Доступные внешние действия регистрируются в ToolProviders, опираются на profile и pinned identity. Они получают типизированный текущий input и явно согласованное действие. DTO-проекции Presentation и предметных библиотек позволяют проверять данные headless, а UIv2 выбирает нужные представления по доступной capability. [Реализованные действия](../architecture/PROVIDERS.md).

Для нового provider требуются versioned capability, фиксированный scope и executable/runtime identity, правила отмены и ограничений, структурированный output и правила evidence. Out-of-process runner даёт расширение с проверяемой границей. Любая будущая схема загрузки пакетов должна отдельно определить доверенных издателей, update/rollback и проверку подписей. Пассивные authoring templates и явные hardware build actions используют разные уровни доверия.
