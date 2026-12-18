# Studio · Architecture 4.0 · передача Core и HardwareBridge · 17 декабря 2026

> Предыдущий срез. Действующий consumer contract и оставшиеся блокеры описаны в [handoff от 18.12.2026](STUDIO_CORE_HB_HANDOFF_20261218.md).

## Граница результата

Изменения проверены компиляцией C# без запуска. Это не приёмка AD, DEV или R4-F. Состояние исходников сверено с локальными refs/heads/master и рабочими файлами. Studio 26a623d0c58883d49168e2bbe391a2650b3b2b7b, Core 5aec648dc5d2e0e14c9624ef875088b8b7b98e00, HB d2e9871334cf59ca9b6e1f134223b60fd28d45ac. Git CLI недоступен. Для контроля изменений C# использованы blob SHA-1 из локального индекса Studio с нормализацией переводов строк. Это не полная проверка git status.

## Изменённые production-файлы

Пути в таблице отсчитываются от `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\src`. Номера строк относятся к рабочим файлам после изменений.

| Файл | Метод или тип и результат |
|---|---|
| CircuitWeave.Studio.UIv2\Import\CSharpHlsBuildCoordinator.cs | ExploreMemoryAsync L267, RunMemoryAsync L283, RunAfterApprovalAsync L325. Подготовка RAM вне UI, передача callback, отмена после approval и освобождение позднего результата. |
| CircuitWeave.Studio.UIv2\Import\HardwareSourceExportDialog.cs | DispatchAsync L26, SelectRamResumePolicyAsync L95. UI-доставка, отмена ожидания, раздельные exact и fresh, повторная проверка перед release L1217. |
| CircuitWeave.Studio.UIv2\Application\StudioRoot.cs | ResumeRamVariantAsync L260, RenderPreferenceOwner L635, ShowHardwareImportAsync L1093. Привязка к сроку жизни операции, режиму, сохранённому runtime и HB locator. |
| CircuitWeave.Studio.UIv2\Services\SavedRamVariants.cs | RuntimeIdentity L13. Одинаковая идентичность при открытии и перед повторным запуском. |
| CircuitWeave.Studio.UIv2\Import\RamArchitecturePresentation.cs | DescribeSearch L13. Цели, причины отсутствия кандидата, ёмкости, latency, occupancy и интервал запуска из отчёта Core. |
| CircuitWeave.Studio.Integration\CSharpHlsRamAllocationReader.cs | StudioRamStagedPolicy L9. Типизированное распознавание зарегистрированных операций и портов для отказа вне подтверждённого маршрута. |
| CircuitWeave.Studio.Integration\CSharpHlsRamStructuralReport.cs | SupportFor L76, Read L190. Отдельная область HWIR, закрытые dispositions, контроль CFG, каналов, интерфейса и reservation timing. |
| CircuitWeave.Studio.Integration\CSharpHlsRunPolicyCompatibility.cs | StudioRunPolicyRouteRefusedException L23 сохраняет RequestedMode. AssessRoute L74 остаётся закрытым для P/E/Q. |
| CircuitWeave.Studio.Integration\CompiledDesignCatalog.cs | BindRamCandidate L150, RamComparisonBlocker L194. Provenance, метрики, банки и протокол транзакции. Допустимы разные физические границы длительности. |
| CircuitWeave.Studio.ToolProviders\External\CSharpHlsProducerHost.cs | PhysicalRamSelection L1098, ExecuteApprovedAsync L1156, probe L1452, InspectPublicationAsync L1899, ThrowIfCoreRefusal L2097, ValidateManagedCompilationInventoryAsync L2246. Общий exact-путь, однократное чтение manifest, защита от несовместимой semantic revision. |
| CircuitWeave.Studio.ToolProviders\External\CSharpHlsPartialRamStages.cs | ReadRamLineageAsync L79. Общая проверка SHA-256, DAG, v3 Architecture, v1 HWIR и BIR allocation для локального и HB чтения. |
| CircuitWeave.Studio.ToolProviders\External\CSharpHlsRamCatalog.cs | SaveRamVariantAsync L25, ResumeSavedPhysicalAsync L170, OpenRamVariantAsync L219. Локальный кеш трёх checkpoint, проверка receipt и восстановление physical selection. |
| CircuitWeave.Studio.ToolProviders\External\CSharpHlsBridgeWorkspace.cs | VerifySdk L94, AttachCatalog L127, CatalogSession.OpenPhysical L218. Контроль объявленных версий, trust и чтение точных Architecture/HWIR через HB. |

## Что было до изменений

- В Host уже была публичная ValidateCaptureSemanticContext L955 и вызов из координатора L242. Проверка сохранена. Старый CS0117 не воспроизведён при компиляции.
- В Integration уже были CSharpHlsRequestEnvelopeReader.cs L74 для v2–v17, CSharpHlsIncomingContextReaderV1.cs L26, structural v1/v2, typed rejections, Core Pareto и разбор loop/allocation. Не введены другой wire version, планировщик или расчёт Pareto.
- Host уже проверял ram-capabilities на арендованном образе и возобновлял выбранный в текущем поиске HWIR. В сохранённом варианте ранее был доступен BIR с повторной аллокацией. Этот маршрут теперь требует явного выбора.
- До работы существовали проверка build/runtime SHA SDK, AttachCatalog, запрос retain при сохранении, попытка reacquire, явный release и rollback уникального pin. Установка доверенного authority отсутствует в обычной конфигурации.
- Уже действовал отказ PolicyPublicationUnavailable. Проверка отдельных session/result из CSharpHlsRunPolicyCompatibility.TryReadRequestBoundPair L92 оставлена диагностической.

## Рабочие цепочки и ограничения

1. HardwareSourceExportDialog или StudioRoot → CSharpHlsBuildCoordinator → PrepareAsync → одноразовое согласование → ExecuteApprovedAsync → ram-capabilities на том же runtime → structural report. При остановке на HWIR публикация и верификация остаются NotRun. Нет вывода о физической невозможности из SearchExhausted.
2. Выбор строки → проверка трёх связанных манифестов → отдельный preview с digest отчёта или ранее принятой публикации, request, snapshot, BIR, политикой, runtime и корнями → отдельный approval → --resume-stage с HWIR checkpoint → compilation-v1 → сопоставление allocation, loop, метрик, границ и RTL → проверка inventory и provenance → загрузчик → BindRamCandidate. Capture и семантические входы закреплены исходным request и его digest. Подмена или несовместимость не запускает fresh автоматически. Старому пакету с одним BIR нужен явный выбор новой аллокации или поиска.
3. При backend failure доступны только проверенные partial artifacts. При отказе выбранного плана Host сохраняет одобренные входные checkpoint в исключении, отдельно от результата отказавшего запуска. Диалог импорта показывает их постранично. В StudioRoot доступно сообщение отказа, исходный пакет остаётся на месте. Отдельного долговременного хранилища отказов нет.
4. Локальные .cw-stage не подтверждают HB retention. Для пакета с BridgePin отказ HB не разрешает локальный fallback. Продолжение от такого пакета запрашивает сохранение новых корней в HB, это указано при согласовании. Если новые корни отсутствуют у authority, сохранение отказывается без замены принятой публикации. Освобождение подтверждается отдельно и сравнивается HB с текущим владельцем.

## Передача Core

База путей `C:\Users\Yuriy\Desktop\CircuitWeave-main\src`. Ниже описаны необходимые данные и операции будущего контракта. Имена и версии новых wire-полей не назначены.

- **Реализовано.** CircuitWeave.Cli\Program.cs L16–39 объявляет ram-structural-v1/v2, stopAfter=hwir, maximumBytes, maximumPairs и budgetPublication=false. CircuitWeave.Orchestration\RamExploration.cs L14–39 задаёт StructuralRows, Objectives, Pareto и scope. Для Studio этот ответ подтверждает поиск до HWIR. Самостоятельных флагов resume, RTL и publication в нём нет. Существующий отдельный маршрут проверяется по фактическому результату compilation-v1 и точным pin.
- **Условно доступно в Core, в Studio заблокировано.** CircuitWeave.Frontend.Abstractions\RamMemorySchedule.cs L16–53, CircuitWeave.Orchestration\HardwareCompiler.cs L63–72, CircuitWeave.Cli\CSharpHlsCompileService.cs ExecuteAsync L336–339, L525–550. Поддержаны v1-r1w1…v1-r1w4, суффиксы +reg-add, +reg-sub, +reg-mul, +reg-add,mul и варианты v1-reg-* без port constraint. Только pinned cyclic RAM с --architecture temporal, --architecture-unit, --stage-store и --stop-after architecture либо hwir. Ответ circuitweave.memory-stage-result/v1 содержит invocation, requestSha256, snapshotSha256, producerImageSha256, producerSourceSnapshotSha256, companionSha256, checkpointSha256, birCheckpointSha256, architectureCheckpointSha256, channelPools, hwirCanonicalDigest и stages. Нужна декларация в pinned discovery поддержанных сочетаний policy × stage × resume и явных границ RTL/publication. Текущий discovery их не объявляет. Не включать эти варианты в structural v1/v2 или RTL по одному имени.
- **Требуется расширение.** Для общего architecture intent нужны producer-defined execution model, root/hierarchy и storage/observable identity, FU implementation/capacity и latency/occupancy/II с единицами, layout банков и портов, ограничения, бюджеты, цели, версии и область сравнения. Для target-aware поиска нужны target/toolchain, backend artifact digest, метод и единицы измерений, привязка к тому же плану и проверенная сопоставимость. Нет основания показывать LUT/DSP/BRAM/area/Fmax/power или новые счётчики по одним HWIR counts. Нужны отдельные capabilities для multi-root, hierarchy, Pipelined, Elastic и target-aware DSE.
- **Восстановление.** CircuitWeave.Orchestration\PersistentHardwareMemoryStages.cs L192, L424–448 закрепляет semantic revision, memory-architecture-checkpoint/v3 и memory-hwir-checkpoint/v1. Нужен стабильный код несовместимости вместо зависимости от текста исключения. Studio распознаёт обе обнаруженные формулировки и требует нового согласования.
- **Заблокировано.** CircuitWeave.Cli\CSharpHlsCompileService.cs L254–259 отказывает CWHLS2010. Для circuitweave.csharp-hls-run-policy/v1 нужны поддержанные режимы, execution-bound isolation receipt, обязательность и фактический исход проверок и стадий, атомарно связанная пара session/result с runId, requested/effective mode, request, snapshot, producer, semantic profile и manifest/inventory digest. Требуется проверяемая связь с загрузчиком и независимые evidence. В текущих checks есть id/reason/outcome, выводить обязательность из reason нельзя. LegacyStrict не заменяет запрошенный режим.
- **Доверие.** Там же L116, L311–316 проверяются подпись, внешний public key/key id и свежесть. Новый Actual8080 не выполнялся, состояние конкретного capture неизвестно. CWHLS1017 не обходится.

## Передача HardwareBridge

База путей `C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge`.

- **Реализовано в SDK.** CSharpCapture\CoreHlsCaptureEngineV1.cs L16–33, L56, L85–117, L149–177. Captures v1–v11, requests v2–v17 до 384 MiB, hardwarebridge/compiler-graph/v1, hardwarebridge/csc-request-binding-receipt/v1 и ETW observation/v2 с NotAdmitted. ReopenTransfersCscEvidence=false. SourceSnapshot\CoreCSharpHlsRequestV2.cs L87–104 и SourceSnapshot\CoreHlsSdkProjectCaptureAdapterV1.cs L31–47, L1578 содержат точные константы.
- **Условно доступно.** Нужны поставленная HardwareBridge.CSharpCapture.dll и доверенный SHA-256 через BridgeCaptureAssembly и BridgeCaptureAssemblySha256. Владелец развёртывания создаёт долговременный CoreHlsCaptureEngineV1 и вызывает AttachCatalog(sourceProjectId, resolveContext, approvedObservations) один раз. resolveContext получает исходные captureSha256 и requestSha256. Нужны одобренные root/reference observations, исходный контекст и доступ к той же authority после перезапуска. Studio не ищет DLL и не получает ключи authority.
- **Разрыв развёртывания.** Core и HB должны обеспечить поступление трёх проверенных checkpoint в тот же workspace до RetainPhysicalVariant. Для каждого требуются Stage, StageKeySha256, ArtifactSha256 и WorkspaceOwned. Локальный каталог не импортирует свои файлы как доверенные roots. ReacquirePhysicalVariant и ReleasePhysicalVariant используют source/variant project IDs, RetentionId, capture, HB snapshot, compiler graph и точные roots. Сравнение и освобождение при ABA остаются у HB. Нет оснований заявлять проверенное восстановление после перезапуска или доверенную свежую подпись.

## Проверка

Windows отказала в запуске дочерних git.exe и dotnet.exe с кодом 8. Попытка dotnet build ToolProviders --no-restore с отключёнными project references не дошла до MSBuild. Локальный Roslyn 5.9 в PowerShell, .NET 11.0.1 reference assemblies, имеющиеся Debug зависимости Studio и global usings. Последовательно выполнен Emit в память, свежие Integration и ToolProviders переданы как metadata references следующему компоненту. Без restore, анализаторов, упаковки и запуска. Это проверка исходников C#, она не доказывает штатную сборку приложения или загрузку runtime.

| Компонент | Деревья C# | Ошибки | Предупреждения |
|---|---:|---:|---|
| Integration | 84 | 0 | 0 |
| ToolProviders без внешнего SDK | 107 | 0 | 0 |
| UIv2 | 185 | 0 | 27 022 CS1701 о сопоставлении версий сборок, 36 CS8604 и 17 CS8620 в неизменённых файлах |

Для STUDIO_BRIDGE_CAPTURE проверен только синтаксис CSharpHlsBridgeWorkspace.cs, диагностик нет. Полная SDK-компиляция и runtime-проверки не подтверждены. Тесты, smoke, запуск UI, RTL simulation, qualification, fresh capture и end-to-end producer run — NotRun.
