# Угрозы, риски и вопросы

> Текущие [границы допуска и исполнения](../architecture/SECURITY_AND_UI.md) и [задачи квалификации](../current/BLOCKERS.md) уточняют целевую threat model ниже.

**Статус:** Whitebook v0.1 / design contract, не подтверждение готовой реализации.

## Назначение

Недоверенные проекты могут включать HTML/SVG, path traversal, zip archives, огромные graphs, ложные verified bits, чужие source repos, внешние tool invocations и malicious VCD. Полноценная Studio должна работать в принципе «data-only unless user explicitly starts trusted tool». Производственные секреты/учётные данные не должны попадать в проектные artifacts или логи.

## Встраивание и реализация

Границы запуска инструментов, допуска артефактов и работы с чужими результатами описаны в [контракте публикации и запуска](../architecture/FILE_PUBLICATION_AND_LAUNCH.md) и [требованиях к изоляции](../architecture/external-tools/SECURITY_GATES.md). Для привязки сигналов после synthesis требуется подтверждённая карта. Для больших входов применяются [лимиты графов и артефактов](../implementation/EXT11_Performance.md).

## Ограничения и приёмка

Открытые вопросы: точный SignalMap v1, семантические CPU probes, trace timestamps/contexts, безопасный WebView2 origin, поддержка FST random access, plugin package signing.

[Общий Whitebook](README.md) · [Roadmap](../roadmap/README.md)
