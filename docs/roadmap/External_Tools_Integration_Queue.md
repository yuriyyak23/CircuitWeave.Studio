# Внешние инструменты — очередь интеграции

[Поддерживаемые сценарии](External_Tools_Adoption_2026-11-10.md) · [План UI и native acceptance](External_Tools_Refactor_Plan.md)

1. **Профиль и runtime.** Сверять активный профиль, capability, версии, хеши и runtime с фактической установкой. Проверять чистый профиль, отсутствующие и stale pins, runtime DLL, неверную версию и запрет доступа. Installation/download reports использовать как декларации. Отдельную копию установки проверять отдельно.
2. **Graphviz.** Подтвердить реальный ограниченный render с закреплёнными executable и runtime. Mock runner покрывает host wrapper, фиксированные аргументы, разрешение, ограничение вывода и ошибки. [EXT10](../implementation/EXT10_ToolPanels.md).
3. **GTKWave.** Подтвердить запуск с одноразовым разрешением для trace известного происхождения, отказ, timeout, отмену после запуска и очистку staging. Пассивная проверка runtime и отмена этой проверки относятся только к проверке файлов. [EXT03](../implementation/EXT03_Viewers.md).
4. **Публикации producer.** Сохранять ограниченный импорт, отказы при отсутствии или stale данных и исходные метки доверия. Для нового профиля проверять фактические manifest, receipt и связанные артефакты через loader. [EXT08](../implementation/EXT08_ProducerBundleProbe.md).
5. **Большие публикации.** Измерять admission, staging и повторное хеширование на репрезентативной выборке с описанными условиями cache и измерения памяти. [EXT11](../implementation/EXT11_Performance.md).
6. **Выпуск.** Подтвердить Windows CI для проверяемой ревизии, отдельно проверить provenance и подпись, runtime closure, SBOM и лицензии, установку на чистой системе и ARM64. Workflow может использовать сеть для SDK и NuGet. [EXT15](../implementation/EXT15_Release.md) · [P10](P10.md).

Открытие проекта не запускает внешние команды. Запуск Slang/Yosys на исходниках остаётся **Blocked**. Критерии и проверка изоляции ведутся в [отдельном плане](external-tools-isolation-evidence/README.md).
