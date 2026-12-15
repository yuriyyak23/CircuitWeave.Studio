# Фаза 2. Снимок C# проекта и граница MSBuild

## Зачем нужна эта фаза

Преобразователь HLS должен работать с конкретными байтами исходников и с однозначным набором файлов компиляции. Сегодня мастер Studio выгружает выбранные `.cs` в локальный source-only draft. Это не MSBuild capture: он не разрешает `Compile`, `ProjectReference`, TFM/configuration, `DefineConstants`, NuGet references, analyzers/generators и не устанавливает семантическую замкнутость. Такой draft полезен для просмотра и ручной диагностики, но передавать его Core как завершённую компиляцию нельзя.

Цель фазы — дать Core producer единый ограниченный входной snapshot API и два способа получить его: быстрый явный snapshot выбранных файлов/поддерживаемого простого проекта, затем — воспроизводимый evaluated capture для поддерживаемого MSBuild-профиля. В обоих случаях capture должен различать «байты сохранены», «проектная компиляция разрешена» и «файл принадлежит аппаратному HLS closure». Первое не подразумевает второе или третье.

## Актуальная граница и источники

Текущий Studio wizard и обычный loader — отдельные gates: M6 retained-capture route/loader replay passed, interactive project-button acceptance remains `NotRun`. M0 exact capture is still blocked on the universal HardwareBridge owner's versioned import/SDK/effects contract and Core-bound exact pins; see [Studio STATUS](../../current/STATUS.md) and [Core STATUS](../../../../CircuitWeave-main/docs/current/STATUS.md).

Core owns the canonical capture/request and producer contracts; Studio consumes a validated atomic publication. The exact supported capture schemas, byte bounds and refusals must be read from the current [Core producer contract](../../../../CircuitWeave-main/docs/csharp-hls-producer.md), [runtime handoff](../../../../CircuitWeave-main/docs/csharp-hls-runtime-bundle.md), and current source. The earlier repository inventory, old HEADs and reader limits are retained in the [fa9c8aa Git snapshot](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/fa9c8aaa02bc3b0d52ebbc2e17d24c0ed65c56a4/docs/roadmap/general-csharp-hls-import/02-project-capture.md); they are not current contracts.

## Рекомендуемый маршрут реализации

### Шаг 2.1 — общий входной byte snapshot (быстрый MVP)

Сначала в Core добавить producer-owned DTO/API над существующим Core V2 staged closure, чтобы и мастер, и будущий evaluator передавали в frontend один `ProjectCapture`:

1. В `CircuitWeave.Frontend.Roslyn` создать отдельный узкий модуль (предлагаемое имя `ProjectCapture/ProjectCaptureV1.cs`) с DTO для snapshot manifest, configuration key, projects, compile items, references, additional files, generated sources, diagnostics и per-file origin. Хранить только canonical relative path, kind, explicit project/node identity, bytes, SHA-256 и сведения о происхождении. Не класть пользовательские абсолютные пути в логические ID; их хранить лишь как изолированную host-side map.
2. Принимать входные bytes только из защищённого owned workspace и импортировать их существующим `BridgeSegmentIndexImporterV2`; не дублировать index parser и chunk reader. Сохранить связь `raw index -> staged index/transport map -> capture manifest` и внешние SHA pins. Уникальность проверять по path с Windows case folding; отказываться от traversal, device path, reparse point, hardlink policy violations, дубликатов, лишних файлов, неверного SHA/size и изменения файла при snapshot.
3. Явно описать статус покрытия: `ExplicitFilesOnly`, `ProjectEvaluated`, `GeneratedInputsObserved`; отдельно список `unresolvedInputs` и диагностик. `ExplicitFilesOnly` никогда не поднимать до полного compilation closure автоматически. Для любого перечисленного source сохранять raw byte SHA; менять исходные файлы проекта запрещено.
4. Начальный producer не обязан придумывать Csc argv. В режиме `ExplicitFilesOnly` он собирает source bytes/инвентарь в Core snapshot и маркирует отсутствие project semantics. Такой режим сразу полезен: его можно затем отдать общему HLS frontend для ограниченного синтаксического subset, когда Phase 3 готова, но UI показывает draft/partial coverage.

Поддерживаемый простой project profile — следующий локальный уровень MVP: только SDK-style `.csproj`, один явно выбранный TFM, одна конфигурация, явные локальные `Compile` items без wildcard/import-generated items, отсутствие `ProjectReference`, custom targets, analyzers/source generators, linked files и условных неоднозначных ветвей. Нужные framework/reference assemblies должны быть явно закреплены и доступны. Любая нераспознанная директива/import/condition прекращает semantic mode с диагностикой; source-only snapshot при этом остаётся допустимым для чтения. Если такой набор ограничений получается слишком хрупким на первой итерации, сначала реализовать только API `ExplicitFilesOnly`, но не называть это проектной компиляцией.

### Шаг 2.2 — переход от простой модели к настоящей MSBuild оценке

После MVP Core получает отдельный evaluator, запускаемый из уже согласованного ограниченного host:

1. Producer принимает проект/solution и явный набор `Configuration`, `TargetFramework`, `RuntimeIdentifier` (если профиль его использует), `global properties`, разрешённый source root и режим restore. Ноль или несколько допустимых значений приводят к явному выбору/диагностике, не к выбору «первого» TFM.
2. Пассивное исследование дерева остаётся без запуска процессов и с честной пометкой `Incomplete`. MSBuild evaluation/restore/build не запускаются из UI или текущего процесса Studio. Core host задаёт pinned dotnet/MSBuild/SDK, рабочую копию snapshot, read-only исходный mount, отдельный writable obj/temp/output, network=off по умолчанию, ограничение CPU/RAM/time/output, process-tree cancellation и очистку. Restore по сети — отдельный явный режим host с allowlist/approval; путь не ослабляет WebView policy.
3. Через MSBuild evaluation API собирать evaluated `Compile`, `ProjectReference`, `ReferencePath`, `Analyzer`, `AdditionalFiles`, `EditorConfig` и основные properties с точной provenance condition/import. Записать все применившиеся `.props/.targets`, `Directory.Build.*`, SDK/resolver, assets/lock file и global properties в inventory с SHA. Не интерпретировать `-getItem`/evaluation как фактический Csc command или как доказательство того, что compiler прочёл файлы.
4. Для project references вычислять каждый узел в стабильном порядке с точным набором global properties; выявлять циклы/вариантные узлы. Для linked Compile path сохранять один байтовый blob, но отдельные логические ссылки и origins, не терять alias. Multi-TFM graph нельзя схлопывать в один namespace без сохранения TFM.
5. Фактические generated sources получить можно только после разрешённого isolated build/Csc observer: хранить generator/analyzer identity+SHA, configs/additional files, output directory mapping, generator sequence/diagnostics и exact output bytes/SHA. Evaluation-only и generator output directory scan не дают доказательства полного набора outputs; маркировать capture как incomplete, пока task observer contract не даст полный crosswalk.
6. Исходники могут меняться во время оценки. Host строит собственную frozen staging copy с file identity, pre/post rehash, затем отдаёт Core byte reader. Если исходная working tree изменилась относительно прочитанного состояния, возвратить stale/changed input result и не публиковать capture. Для сильной границы предпочитать immutable копию и descriptor/handle-relative чтение; path recheck сам по себе не защита от всех Windows reparse races.

### Шаг 2.3 — связка с Bridge capture и версиями

Первичная реализация использует Core-owned DTO, но может импортировать имеющийся HardwareBridge `hybridcpu.hardwarebridge.csc-closure-index/v2` через `HardwareBridgeCscCaptureImporterV2` и `HardwareBridgeRawCaptureStagerV2`, когда поставлен настоящий capture. Никакого запуска Python producer из Studio для этого плана не требуется: его текущий ввод — уже собранные graph/observation, а не solution path. Формат raw capture остаётся transport-only и не становится HLS input semantics.

Дальнейшее согласование с Bridge должно определить версионированный provider ABI и Core producer ownership. Raw и Core manifest версии, limits, byte encoding, canonicalization, TFM/project node identity, reference categories, generated inputs и diagnostics должны быть проверены до записи. Любое несовпадение версии/лимита — диагностируемый отказ, не partial silent import. Не разбирать в Studio argv, response files, task logs или Python-specific index для установления project truth.

## Выход capture для Phase 3/4

Core выпускает один immutable capture package, включающий:

- capture schema/version, coverage status, selected configuration/TFM, producer and pinned SDK identity;
- project graph nodes/edges с exact logical project identity и global properties;
- file inventory: canonical virtual path, kind, origin, owning node, Compile ordinal (если установлен), byte length, SHA-256 и package-relative blob locator;
- явную классификацию обычных источников, linked files, generated sources, project/import/config/assets, compiler references, analyzer binaries/configs/additional inputs;
- bounded diagnostics и `unresolvedInputs` с кодом, путём внутри виртуального root и конкретным следующим действием;
- raw→staged crosswalk/receipt и capture-root SHA, чтобы следующие Core стадии могли проверить связь без повторной интерпретации Studio данных.

На этой фазе запись inventory **не** утверждает, что Csc исполнился, что compiler реально прочёл каждый file, что source syntax семантически разрешена, что тип является hardware root, что companion metadata достаточна или что `Verified` hardware evidence имеется. Статусы исполнения, admission и аппаратной проверки независимы от целостности capture.

## Изменения по репозиториям

**Core (`CircuitWeave-main`) — основной объём:** новые `ProjectCapture` DTO/producer; расширение имеющегося raw→Core transport только при необходимости; MSBuild evaluator и observer contract отдельными частями; immutable capture writer/receipt; CLI/producer entry point для host. Основные текущие точки интеграции — `src/CircuitWeave.Frontend.Roslyn/Bridge/HardwareBridgeCscCaptureImporterV2.cs`, `HardwareBridgeRawCaptureStagerV2.cs`, `CscClosureProfileV1.cs`, Core project/CLI dispatcher и новые минимальные smoke fixtures.

**Bridge (`HybridCPU Compilers`):** на первой итерации существующий HardwareBridge v2 reader/producer может использоваться как формат и источник bounded capture fixtures; существующий `HardwareBridge_intel8080` остаётся специализированным. Изменять общий Bridge только для согласования новой версии observation/profile и условий completeness. Не менять файлы за пределами `Compilers/HybridCPU_Compiler/HardwareBridge` без обоснованной необходимости; папка `HardwareBridge_intel8080` не является общим producer.

**Studio:** оставить `PassiveSourceExport` и текущий локальный draft для source-only просмотра. На фазе host/wizard подключить Core output contract через уже существующий consumer `StudioWorkspaceLoader`; не реализовывать MSBuild parsing, package resolution или compiler graph в `HardwareSourceExportDialog.cs`. Wizard передаёт явные настройки host, показывает coverage/diagnostics и открывает только фактически сформированную publication.

## Минимальные проверки, дающие быстрый результат

Для MVP не строить большой доказательный стенд. Нужны короткие проверки на уже существующих readers и producer API:

1. Положительная: явный список C# файлов из 8080 draft (и маленький независимый HLS sample) становится одним Core capture с точными байтами/SHA; Core reader принимает staged index, Studio loader открывает публикацию с read-only C# Sources. Статус остаётся `ExplicitFilesOnly`/incomplete до семантической стадии.
2. Положительная: поддерживаемый SDK-style project profile возвращает выбранный TFM/config, точные Compile items и framework refs; результат воспроизводим на одном и том же frozen input.
3. Существенные отказы: alter-byte при сохранённом SHA; отсутствующий или extra blob; traversal/reparse input; условные Compile item или несколько TFM без выбора; неразрешённый ProjectReference/NuGet; изменившийся вход; превышение row/byte cap; cancellation в copy/evaluation. Каждый отказ не публикует новую destination и не меняет last-good publication.
4. Если MSBuild host/evaluator ещё не собран, не блокировать работу над Phase 3 на этой зависимости: зафиксировать, что `ProjectEvaluated` остаётся недоступен, выполнить только явный file snapshot и продолжить frontend для разрешённого subset.

## Готовность фазы

MVP готов, когда Core принимает/создаёт bounded immutable snapshot из явных файлов, Core reader перепроверяет его SHA и версию схемы, snapshot можно передать дальше без повторной выгрузки исходников, а незамкнутый проект заметно остаётся `ExplicitFilesOnly` с неполнотой. Проектный профиль готов отдельно, когда один однозначный MSBuild project configuration даёт повторяемую evaluated closure без запуска процесса из Studio. Автоматический compiler/generated-source capture готов только после отдельного host и task observer, который покрывает все compiler commands/inputs/outputs, включая точные diagnostics и generated bytes. Никакой предыдущий порог не подразумевает аппаратную семантику или Verified статус.
