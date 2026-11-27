# Промпт для CircuitWeave Studio

## Роль

Ты ведущий разработчик .NET/WinUI. Подключи общий Core producer к штатному мастеру C# и открой одну публикацию с исходниками, HWIR и RTL.

## Вводные

Рабочие копии: [Core](<C:/Users/Yuriy/Desktop/CircuitWeave-main>), [Studio](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main>), [HardwareBridge](<C:/Users/Yuriy/Desktop/HybridCPU Compilers>). Перед редактированием проверь локальные инструкции, текущий HEAD, последние коммиты и `git status --short`. Сохрани локальные изменения. Ревизии в плане описывают срез аудита. Открывай фактический код по указанным путям и сверяй сигнатуры с текущим деревом.

Фазы плана: [оглавление](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/README.md>) · [фаза 1](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/01-profile-and-companions.md>) · [фаза 2](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/02-project-capture.md>) · [фаза 3](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/03-frontend.md>) · [фаза 4](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/04-publication.md>) · [фаза 5](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/05-host-wizard.md>) · [фаза 6](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/06-acceptance.md>) · [фаза 7](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/07-hardwarebridge.md>).

Выполняй изменения в назначенном репозитории. В соседних репозиториях сверяй контракты и указывай точные точки передачи результата. Начинай с минимального прохода, затем расширяй покрытие. Если зависимость блокирует следующий шаг, зафиксируй точный недостающий контракт или артефакт и возьми доступную работу. Для каждого изменённого сценария достаточно целевой сборки, одного положительного прохода и одного отказа для основного риска. В отчёте укажи ревизии, файлы, команды, результат и следующий блокер.

Основные фазы 4–6, поставки B, C и E. Пассивный draft создаёт inventory и captured source. Существующий Intel 8080 ADD sum9 открывается отдельно как candidate HWIR. Общий маршрут принимает публикацию Core через действующий loader.

- [HardwareSourceExportDialog.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Import/HardwareSourceExportDialog.cs>), [PassiveSourceExport.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.SourceExport/PassiveSourceExport.cs>), [StudioRoot.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs>).
- [ReadOnlyProjectGateway.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Services/ReadOnlyProjectGateway.cs>) и [StudioWorkspaceLoader.cs](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs>).
- [ToolProviders/External](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External>) с `Intel8080BridgeStagedRuntime.cs`, `PinnedRuntimeLease.cs`, `PrivateWindowsToolStage.cs` и `ExternalToolHostSession.cs`.
- [HybridCPU profiles](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/HybridCPU>), [текущий 8080 маршрут](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/implementation/INTEL8080_BRIDGE_ADD_2026-11-27.md>) и [пример 8080](<C:/Users/Yuriy/Desktop/8080-emulator-net-master>).

## Задачи

1. Открой первый готовый bundle Core стандартным loader и проверь Sources, HWIR, SystemVerilog в одном snapshot. Согласуй только недостающие versioned DTO/readers. Сохрани черновой экспорт. Показывай, поддержан ли полный проект или доступен только `ExplicitFilesOnly`.
2. Вынеси общий запуск из диалога в сервис мастера. Принимай Core profile, snapshot, roots и companion настройки. Запускай по явному действию через одноразовое подтверждение запроса. Используй проверенные примитивы host, полный pin bundle и системных зависимостей, leases, отмену, ограничения и очистку. Фиксированную команду 8080 оставь отдельной совместимой веткой.
3. Проверь bounded receipt, связь с запросом и publication ID/SHA. Открывай результат через `StudioRoot` и штатный gateway. Ошибка, отмена или stale input сохраняют последнюю принятую сессию. Покажи scope, отсутствующие артефакты, причины отказов по корням и Candidate статус.
4. По мере готовности Core добавь переключение корней внутри публикации и переход по точным mapping endpoints. Для Stage 8 подключи существующее явное действие только при наличии exact RTL artifact/top, target, constraints и библиотеки. Оставь косметические UI задачи в техдолге.
5. Проверь через мастер путь с пробелами, успешное открытие и одну существенную ошибку или отмену. Зафиксируй доступный пользователю маршрут и локальную настройку runtime.
