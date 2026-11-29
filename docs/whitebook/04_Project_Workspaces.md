# Проекты, snapshots и артефакты

`studio.project.json` выбирает публикацию Core с default HWIR. UIv2 читает `.cwsolution` и `.cwproject` как `cwstudio.solution/v1` wrapper для ссылки на публикацию, списка C# input paths и состояния вкладок. [Пример wrapper](../../samples/HybridCPU/HybridCPU.cwsolution).

`StudioWorkspaceLoader` проверяет схему, пути, лимиты и заявленные raw SHA-256/размеры, затем создаёт ограниченный read-only snapshot. Сбой обязательной проверки оставляет новую публикацию недоступной. Повторная загрузка обрабатывает stale state без вызова Core или EDA. [Lifecycle и startup precedence](../architecture/FILE_PUBLICATION_AND_LAUNCH.md).

## Локальный черновик и Core build

| Маршрут | Что принимает Studio | Результат |
|---|---|---|
| **Export draft** | Явно выбранные локальные файлы или инвентарь C# проекта/решения | Черновик `ExplicitFilesOnly` для просмотра и экспорта. Полнота MSBuild closure и аппаратный admission остаются открытыми. |
| **Core build** | Поддерживаемый `.csproj`, TFM/configuration и typed semantic context либо готовый версионированный request/capture | Закреплённые Core capture и producer, границы запуска и отдельные one-use approvals, проверенная loader публикация. |

Проектный путь использует закреплённый SDK. До запуска consumer проверяет наличие профиля и scope выбранного входа. Для поддерживаемых analyzer-bearing capture применяется согласованный Core generator route. Route v2 выполняет подходящие узлы ProjectReference в порядке «зависимость перед потребителем» и связывает их frozen requests, входные и выходные capture SHA, output/zero-output observation и аттестации. Direct request factory обслуживает допустимый capture без требуемой generator observation. Отсутствие обязательной observation отклоняется Core с `CWHLS1017`.

Producer проверяет semantic context и ограничения профиля, формирует атомарную публикацию. Studio проверяет ограниченные receipts, связывая capture, request, producer image/source snapshot, manifest и workspace snapshot. Overview показывает принятые корни и недопуски, а переходы Source → HWIR → RTL доступны для однозначных привязок design index/location map. RTL остаётся candidate, HWIR и generator output имеют структурную область, независимая проверка — `NotRun`.

## Подтверждённая область

Отчёт от 29 ноября фиксирует live ToolProviders → Core → обычный loader для root-analyzer capture, двух analyzer-bearing узлов ProjectReference и конкретного HardwareBridge capture. Двухузловой прогон достиг request v10 и принятой публикации. Отдельные prepared/multi-root публикации подтверждают отображение Sources, HWIR, RTL и точных переходов в UIv2. Следующие gates — полный нативный сценарий кнопки проекта с approval/отказом/отменой и воспроизводимый выпуск runtime/профиля. [Сводка Studio](../technical-debt/TODO.md) · [Отчёт Core и SHA принятого прогона](https://github.com/yuriyyak23/CircuitWeave/blob/db75bd383d49b40db9400fb2c1dbf12271893929/docs/implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md).
