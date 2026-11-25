# Проекты, snapshots и артефакты

`studio.project.json` выбирает публикацию Core с default HWIR. UIv2 читает `.cwsolution` и `.cwproject` как один `cwstudio.solution/v1` wrapper для ссылки на публикацию, списка C# input paths и состояния вкладок. [Пример wrapper](../../samples/HybridCPU/HybridCPU.cwsolution).

`StudioWorkspaceLoader` проверяет схему, пути, лимиты, заявленные raw hashes и размеры, затем создаёт ограниченный read-only snapshot. Сбой обязательной проверки оставляет новый workspace недоступным. Поддерживаемые optional previews имеют свои правила. Повторная загрузка обрабатывает stale state без вызова Core или EDA. [Lifecycle и startup precedence](../architecture/FILE_PUBLICATION_AND_LAUNCH.md).
