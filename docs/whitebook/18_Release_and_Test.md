# CI и упаковка

На проверенном SHA оба Windows workflow имеют failure без доступных шагов. Интерактивный запуск и поставка на этом SHA требуют отдельного подтверждения. [Результаты и команды](../current/STATUS.md#verification).

Точный SDK pin хранится в [global.json](../../global.json). Шаги Windows CI определяет [workflow External Tools](../../.github/workflows/external-tools-gates.yml). Результаты сборки и smoke проверок имеют собственную область приёмки. Проверки нативного запуска, доступности и квалификации поставки выполняются отдельно.

Контракт ZIP, проверка apphost, правила установки и удаления, подпись, лицензии и SBOM описаны в [EXT15](../implementation/EXT15_Release.md).

[Whitebook](README.md) · [Roadmap](../roadmap/README.md)
