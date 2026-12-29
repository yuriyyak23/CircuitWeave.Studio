# Назначение и границы CircuitWeave Studio

CircuitWeave Studio — Windows-native workbench для аппаратных публикаций. UIv2 открывает принятую публикацию и показывает доступные исходники, HWIR, SystemVerilog, графы, waveform и отчёты. Рабочая область строится из ограниченного снимка, проверенного единым загрузчиком. Доступность стадии зависит от опубликованных артефактов и их связей.

| Сценарий | Поддерживаемый результат |
|---|---|
| Публикация Core | Открытие `studio.project.json` или workspace wrapper, просмотр опубликованных данных и переходы по точным связям, когда они присутствуют. |
| Локальный C# draft | Пассивный выбор и экспорт исходников, просмотр локального черновика с областью `ExplicitFilesOnly`. |
| Общий C# HLS | Явный запуск закреплённого Core capture и producer с отдельными approvals. Для поддерживаемого analyzer graph применяется изолированный generator route. Публикация открывается штатным loader. |
| Physical Design | Разбор опубликованных отчётов и отдельные локальные эксперименты ASIC/FPGA по закреплённым входам. Результат эксперимента имеет область `CompletedUnqualified`. |

Core отвечает за аппаратные семантики и выпуск публикации. HardwareBridge отвечает за compiler provenance на своём маршруте. Golden ISE предоставляет внешний эталон. Верификатор и поставщик physical signoff выдают самостоятельные evidence. TraceWeave-Studio отвечает за live debugger; Studio показывает сохранённые наблюдения.

Текущая граница consumer admission ведётся в RepairPlan Studio handoff. См. [рабочие маршруты](04_Project_Workspaces.md), [границы инструментов](13_Tool_Providers.md) и [область приёмки](18_Release_and_Test.md).
