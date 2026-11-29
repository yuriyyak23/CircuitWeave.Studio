# Схема подсистем и зависимости

`StudioWorkspaceLoader` в Integration проверяет вход, формирует current workspace session и снабжает UIv2 данными. Model читает структуры и проверяет локальные артефакты, Traces разбирает ограниченные waveform/retire наблюдения, Export строит детерминированный DOT и layout. Presentation и предметные библиотеки готовят проекции панелей. ToolProviders владеет профилями, текущими pin и approval, подготовкой данных и запуском процессов. SourceExport реализует пассивный локальный C# draft.

Desktop entry point использует WinUI/Reactor и связывает области Sources, HWIR, RTL, Simulation, Verification и Physical Design с общей сессией. Явный Core build из UIv2 идёт через `CSharpHlsBuildCoordinator` и ToolProviders. Выход producer снова проходит тот же вход Integration. Портируемые Studio проекты обмениваются с Core, HardwareBridge и Golden версионированными артефактами. [Граф фактических зависимостей](../architecture/INTERFACES.md#project-references).

Отсутствующий optional артефакт ограничивает соответствующую проекцию. Неуспешный повторный допуск, отказ и позднее завершение операции должны сохранять последнюю принятую сессию. [Lifecycle и startup precedence](../architecture/FILE_PUBLICATION_AND_LAUNCH.md).
