# Границы доверия и открытые требования

Публикации, локальные проекты и tool outputs являются данными на границе доверия. Studio ограничивает чтение, проверяет versioned shape, path confinement, raw SHA и size там, где они требуются, и сохраняет scoped evidence. Открытие публикации и локального draft пассивны. Core/EDA запуск требуют экрана явного действия, соответствующих pins, approval scope и policy используемого host. [Допуск публикации](../architecture/FILE_PUBLICATION_AND_LAUNCH.md) · [Tool security gates](../architecture/external-tools/SECURITY_GATES.md).

Область проверки включает path traversal и подмену файлов/путей, malformed/oversized JSON и VCD, ложные claims о доказательствах, вредоносный HDL/include и SVG external resources. Локальные ключи подписи, секреты и credential не попадают в publication, profile examples или публичные протоколы. Результаты cancellation и stale execution не подменяют текущую сессию или evidence.

Следующие отдельные требования — воспроизводимый Core runtime и host bootstrap, production isolation для программ и EDA, versioned synthesis signal map и согласованный independent verification contract. Поддержка WebView2, FST random access и package extensions зависит от соответствующих адаптеров и приемочных проверок. [Открытые задачи владельцев](../current/BLOCKERS.md) · [Web-адаптер](14_WebView2_and_Security.md).
