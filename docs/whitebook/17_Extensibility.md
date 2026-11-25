# Расширения, API и аппаратные templates

> Реализованные действия перечислены в [матрице инструментов](../architecture/PROVIDERS.md). Ниже сохранён проект Provider SPI.

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Сторонние визуализаторы реализуют IStudioGraphExporter/IStudioVisualizationPipeline/IStudioPanelPresenter. Подключение расширений осуществляется через явный реестр capabilities и доверенных пакетов. Поддержка live plugin DLL с произвольной загрузкой запрещена по умолчанию; предпочтительны out-of-process подписанные providers и IPC boundaries.

## Встраивание и реализация

Reactor позволяет UI panels как чистые функции состояния и действий; модельный API остаётся DTO-first, чтобы расширение можно было запустить в headless CLI/CI. UI toolbar commands не должны напрямую менять/генерировать проверочный evidence. Выводить обогащённые hints: AST/hardware semantics/provenance diagnostics без гарантий полноценной hardware correctness.

## Ограничения и приёмка

Gate: API versioning, provider capability negotiations, no side effects from rendering and reproducible graph export.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
