# Схема подсистем и зависимости

[Граф фактических зависимостей](../architecture/INTERFACES.md#project-references) построен по `ProjectReference`. Integration выполняет admission, Model проверяет структуру и локальные файлы, Traces читает ограниченные waveform/retire данные, Export строит DOT/layout. Presentation и доменные библиотеки готовят данные UIv2. Только desktop-проект зависит от Reactor/WinUI. Core и Golden связаны через файлы и явно выбранные оператором сценарии. [Целевые расширения](../architecture/INTERFACES.md#target-extensions) требуют независимых контрактов.
