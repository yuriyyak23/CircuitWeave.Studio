# Проекты, snapshots и артефакты

`studio.project.json` выбирает публикацию Core с default HWIR. UIv2 читает `.cwsolution` и `.cwproject` как один `cwstudio.solution/v1` wrapper для ссылки на публикацию, списка C# input paths и состояния вкладок. [Пример wrapper](../../samples/HybridCPU/HybridCPU.cwsolution).

`StudioWorkspaceLoader` проверяет схему, пути, лимиты, заявленные raw hashes и размеры, затем создаёт ограниченный read-only snapshot. Сбой обязательной проверки оставляет новый workspace недоступным. Поддерживаемые optional previews имеют свои правила. Повторная загрузка обрабатывает stale state без вызова Core или EDA. [Lifecycle и startup precedence](../architecture/FILE_PUBLICATION_AND_LAUNCH.md).

## Импорт общего C# HLS producer

UIv2 содержит явный проектный маршрут: Core capture выполняется на закреплённом SDK, после чего согласованные analyzer-bearing проекты направляются через Core generator-route coordinator; другие поддерживаемые capture-ы идут по прямой фабрике request. Маршрут использует одноразовое подтверждение, закреплённые runtime/profile, ограниченные receipts и штатный loader. Пассивный **Export draft** остаётся инвентаризацией с `ExplicitFilesOnly`; он не представляет evaluated project closure.

Подтверждённый результат на текущем этапе: сохранённая подготовленная публикация открывалась в одном snapshot с C# Sources, HWIR и SystemVerilog, а mapping endpoints открывали соответствующие исходник, HWIR node и RTL location. Новый live-проход проекта с путём, содержащим пробелы, успешно выполнил capture, но затем остановился с `CWHLS4001`: установленный route runtime v2 содержит устаревшую проверку вложенности runtime путей. Параллельная Core рабочая копия содержит исправление; после сборки и SHA-перепривязки route runtime нужен повторный end-to-end прогон. Поэтому результат подготовленной публикации не следует описывать как завершённый свежий wizard run. Состояние, ограничения и следующий шаг описаны в [сводке реализации](../implementation/GENERAL_CSHARP_HLS_IMPORT_2026-11-28.md).
