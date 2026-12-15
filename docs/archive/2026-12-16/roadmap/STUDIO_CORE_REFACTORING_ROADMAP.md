# Roadmap рефакторинга CircuitWeave и CircuitWeave.Studio

Срез на 29 ноября 2026 года. План фиксирует приоритеты, зависимости и критерии приёмки. Текущее поведение описано в [Whitebook](../whitebook/README.md), [архитектуре публикации](../architecture/FILE_PUBLICATION_AND_LAUNCH.md) и [статусе Studio](../current/STATUS.md). Работы Core, HardwareBridge и Golden адресованы их владельцам. Задачи Studio развивают существующий UIv2 и восемь стадий.

Входные обзоры: **A** — «Архитектурный аудит CircuitWeave и CircuitWeave.Studio» от 28.11.2026, **B** — «Архитектурное сравнение CircuitWeave с Kiwi/KiwiC, Quokka и Hastlayer» от 29.11.2026. Ниже их предложения привязаны к задачам. Условные имена ADR, схем и профилей в этом плане требуют решения владельца соответствующего контракта.

## Проверенная отправная точка

| Область | Уже есть в проверенном срезе | Открытая работа |
|---|---|---|
| Studio | [`150dc2b`](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/150dc2bb6bb83fb06805f20acbbf91db1b264ba0). UIv2 открывает подготовленную publication штатным loader. Доступны захваченные Sources, структурный HWIR и candidate RTL, выбор допущенного root и переходы по опубликованным точным координатам. Пассивный экспорт остаётся черновиком `ExplicitFilesOnly`. | Полный повтор из кнопки импорта проекта в нативном UIv2 с установленным runtime и отрицательным сценарием. |
| Общий Core и capture | [`db75bd3`](https://github.com/yuriyyak23/CircuitWeave/commit/db75bd383d49b40db9400fb2c1dbf12271893929). Существуют ограниченный SDK capture, Roslyn admission, companions, request factory, канонический HWIR, Design Index и CIRCT scalar candidate emitter. Датированный отчёт описывает прогоны с Core `8c7fcdb` и Studio `49b0e3c` с локальными изменениями. Зафиксированы подписанный zero-output, child-first обработка дочернего и корневого проектов с analyzer и точный capture HardwareBridge до producer и обычного loader. | Воспроизводимая установка runtime и матрица совместимости. `CWHLS1017` применяется к входу без требуемого наблюдения. Ранние `CWHLS4001` и статус root-only относятся к прежней конфигурации. Прогоны ограничены указанными входами и версиями. [Отчёт Core](https://github.com/yuriyyak23/CircuitWeave/blob/db75bd383d49b40db9400fb2c1dbf12271893929/docs/implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md) |
| Семантика | Core валидирует ограниченные scalar, combinational и clocked HWIR-профили. Есть специализированные lowering и детерминированные passes. В проверенном Core `Scheduler` и `StreamRegisterFile` явно отказывают в elaboration, а production `CirctBackend.EmitAsync` сохраняет `HWC0709`. Intel 8080 ADD sum9 остаётся отдельным HWIR-кандидатом. | Общие CFG, state, memory, scheduling, resource binding и независимое соответствие Golden. Несколько допущенных профилей HWIR сами по себе не квалифицируют общий C# frontend или production RTL. [Intel 8080](../implementation/INTEL8080_BRIDGE_ADD_2026-11-27.md) |
| RTL и Physical Design | Stage 05 убирает хвост комментария из отображаемой подписи и может передать выбранный lexical `module` как редактируемую подсказку top. Handoff проверяет активную сессию, ревизию и SHA единственного допустимого RTL-артефакта до 1 MiB. Stage 08 запускается отдельным действием. Модальный диалог показывает неопределённый прогресс и выбранные входы. | Манифест многофайлового дизайна, структурный ID top, подтверждение cleanup после Cancel. Показанные имена описывают выбранный ввод, фактический обрабатываемый файл пока неизвестен. [PR #111](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/111) · [PR #112](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/112) |
| Квалификация | Есть описанные локальные Yosys, boardless nextpnr, SKY130 HD/OpenROAD и standalone OpenSTA эксперименты. Прогоны дают ограниченные результаты `CompletedUnqualified` / `Unmapped`. В рассмотренном HLS route RTL остаётся кандидатом, независимая проверка `NotRun`. | Повтор на выбранных точных ревизиях, target/constraints/IP/PDK, независимая проверка и технологический signoff в заявленной области. [Матрица providers](../architecture/PROVIDERS.md) |

### Хранение отчётов и доказательств

Объёмные логи, трассы, proof, VCD и физические артефакты могут храниться отдельно от Git. Для каждого принятого прогона публиковать компактную запись с ID, точными SHA репозиториев и признаком dirty, профилем и SHA tool/runtime lock, входными и выходными SHA-256, способом запуска и exit code, областью вывода, статусом независимой проверки и способом получить пакет, когда он известен. Для отсутствующих байтов помечать доступность отдельно от результата прогона. Ссылка без доступного пакета позволяет атрибутировать сообщённый результат и оставляет независимый повтор открытым. Сырые логи и ключи машины в PR не нужны. [Форматы и evidence](../architecture/FORMATS_AND_EVIDENCE.md)

## P0. Закрыть действующий маршрут и определить семантику

| Задача | Владелец и зависимость | Работа и критерий приёмки |
|---|---|---|
| **P0-01. Импорт и воспроизводимость** | Studio Orchestration, ToolProviders и Core CLI, HardwareBridge для точной Csc provenance по необходимости. | Пассивное чтение `.sln` / `.csproj`, выбор проекта, TFM, configuration и точных roots. Фиксировать identity assembly/symbol, span и digest, compiler options/defines, ProjectReference/PackageReference closure, generated и authored inputs. Core даёт типизированный отказ для неподдерживаемых MSBuild imports, conditions, items и зависимостей. Для расширенного случая исследовать контролируемый Csc capture. Компонуемый runtime снабдить источниками компонентов, installer/profile generation, fingerprint и проверяемым обновлением/откатом. Ключ и exclusive cgroup provisioned независимо. **Приёмка:** чистая установка на поддерживаемом Windows/WSL, свежий запуск кнопкой UIv2 для обычного проекта и графа с генератором, capture → request → manifest → один loader snapshot с Sources/HWIR/RTL. При cancel, stale identity, неоднозначном root или отказе прежняя сессия сохраняется. Неподписанный zero-result, неподтверждённый host budget, broken receipt chain и unsupported inputs дают отказ. |
| **P0-02. Lifecycle EDA** | Studio UIv2 и ToolProviders. Независимо от P0-01 и семантических ADR. | Владелец операции хранит session/revision и lease через `Starting`, `Running`, `Cancelling`, `CleaningUp` до `Completed`, `Cancelled`, `Failed`. Завершение отмены требует остановки процесса, drain и подтверждённой очистки staging/cgroup. Ошибка очистки сохраняет блокировку до подтверждённого восстановления. **Приёмка:** NativeE2E для cancel/retry, double start, timeout, смены selection/session, unmount, сбоя cleanup и фокуса диалога. Indeterminate до достоверной телеметрии, фактическая фаза или файл только из событий провайдера. |
| **P0-03. Семантические ADR** | Core Contracts, Frontend.Roslyn, HWIR, Components и Orchestration. | Принять решения из таблицы ниже, зафиксировать accepted/refused subset, диагностические коды и миграцию. **Приёмка:** одна малая вертикаль от неизменённого C# через поведенческое и запланированное представления до structural HWIR с сериализацией, lineage и независимыми положительными и отрицательными тестами. |
| **P0-04. Архитектурные инварианты в CI** | Core и Studio, параллельно P0-01/02. | Вести матрицу INV ниже с исполняемыми или review gates. **Приёмка:** одинаковые окружения воспроизводят identity, результат и отказы, контрактные fixtures проверяют переходы между producer/consumer. Новая версия схемы включает миграцию и отрицательные проверки. Различать portable tests, Windows UI compile, native Windows interaction и hardware qualification. |

| Предлагаемый ADR Core | Решение для реализации и проверяемая граница |
|---|---|
| `Behavioral_IR` | Типизированные CFG/SSA, выражения и control flow, вызовы, эффекты, fixed-width и signedness, checked/unchecked, агрегаты, bounded generic/static specialization. Сохранить логику и зависимости до выбора реализации. Для `ref`/`out`, instance/object модели и faults требуется доказанный ограниченный профиль. |
| `Hardware_Execution_Models` | Определить combinational, cycle-exact, fixed-latency, auto-scheduled, pipelined и elastic режимы и их observable boundaries. Behavioral HLS, cycle-exact modeling, structural composition и опциональный accelerator authoring сходятся в общей типизации, каноническом HWIR и verification pipeline. |
| `Temporal_Semantics` | Clock/reset, state/next-state и граница commit, enable/stall/flush/replay, latency и initiation interval (II). Тест на последовательные присваивания C# и одновременный commit регистров. Эквивалентность определяется observable contract. |
| `Memory_and_Alias_Model` | Регионы, ownership и lifetime, aliasing/effects, ordering, порты и коллизии, banking/partition. Register array, ROM, BRAM, SRAM macro, FIFO и внешняя память имеют явные контракты. HWIR хранит семантику, target/IP выбирает реализацию. |
| `Concurrency_and_Channels` | Типизированные процессы, ready/valid, backpressure, арбитраж, синхронизация и CDC. Отказы при неподдерживаемом thread/lock semantics или недоказанной конечности. |
| `Scheduling_and_Allocation` | Hard/soft scheduling с границами времени и зависимостей. Scheduler определяет шаги и ресурсные потребности, resource binding распределяет конкретные IP/ресурсы. Сравнить parallel/shared/pipelined варианты одной Golden-функции. Оценить CIRCT Scheduling, Calyx и Handshake для статического и динамического исполнения. |
| `Hardware_Component_Profiles` | Развить существующую конечную детерминированную elaboration, типизированные bit-vectors, explicit State/NextState, иерархию и pipeline DSL. Описать combinational, sequential, pipeline, memory, channel, imported и IP capabilities. Для IP фиксировать функцию, ширины, latency/II, clock/reset, протокол, ресурсы и evidence. |
| `Intent_Inference` | Развести semantic requirement (wrap/trap/ordering), hard constraint, objective, preference, inferred decision и explicit override. Версионировать правила вывода, показывать происхождение и конфликт и подтверждать изменение намерения явно. |

Порядок расширения Core после ADR: scalar operators и general CFG → агрегаты и статическая специализация → ограниченное состояние и память → многотактовые циклы и планирование → pipeline/elastic channels и композиция. Семантика compile-time, unrolled, iterative, pipelined и data-dependent loops определяется отдельно. Этапы behavioral → scheduled → structural могут быть внутренними представлениями, сохраняющими действующий publication contract. Для каждого специализированного lowering требуется общий семантический pass или зарегистрированное IP-исключение с областью действия. Admission и lowering проверяются несколькими независимыми реализациями алгоритма с разными именами, структурами и расположением кода. Intel 8080 ADD и HybridCPU применяются как интеграционные нагрузки. Перевод 8080 на общий producer требует parity существующего ADD sum9 и подтверждённой области semantics.

## P1. Публикуемый дизайн, независимая проверка и наблюдаемость

| Задача | Владелец и зависимость | Работа и критерий приёмки |
|---|---|---|
| **P1-01. RTL Design Set** | Core Publishing и Studio Integration после согласования identity. Проектирование контракта параллельно P0-03. | Версионируемый producer-owned set с design/top ID, порядком HDL units, includes/defines, зависимостями, SHA-256, clock/I/O/timing constraints и lineage до HWIR. Stage 05, Simulation, Verification и Physical Design используют тот же set. **Приёмка:** многофайловый fixture с include/dependency, выбор точного top, отказ stale/missing/mixed SHA, сохранение действующего single-file preview и статуса candidate. Production emit остаётся gated до отдельно принятой квалификации. |
| **P1-02. Unified Execution Providers и verification** | Core Verification и Studio Stages 06–07 после temporal contract. | Общие pinned inputs/stimuli и outputs для Golden C#, behavioral/scheduled HWIR, RTL, при наличии netlist и FPGA. Capabilities публикуют cycle, transaction, retire и signal scope. Для HybridCPU сопоставлять state/events, stall/replay, out-of-order, SMT и typed lanes по контракту, не по равенству номеров тактов. C# component simulator может публиковать snapshots/VCD и определённую delta-cycle или cycle semantics. **Приёмка:** воспроизводимый differential case и намеренный counterexample. Каждый уровень V0–V7 проверяется в своей области. Добавить композиционные и инкрементальные доказательства после стабилизации identity. |
| **P1-03. Semantic Benchmark Suite** | Core Verification. Состав и oracle fixtures можно вести параллельно ADR. | ALU с flags, CRC32, barrel shifter, integer divider, FIR/fixed-point, matrix multiplication, popcount, synchronous FIFO, register file, round-robin arbiter, UART, AXI-stream, direct-mapped cache, small RISC, Intel 8080 и подсистема HybridCPU. **Приёмка:** exact Golden на входе каждого варианта, независимые oracles, генеративные и эквивалентные варианты исходников, граничные значения, исключения, mutation и refusal tests. |
| **P1-04. Оптимизация и Schedule Explorer** | Core Orchestration/HWIR и Studio Stages 03–04 после publication графов. | Развитие deterministic passes и journal: semantic (constants/DCE/specialization), hardware (width/mux/memory), temporal (pipeline/scheduling/retiming), technology (DSP/BRAM/cells). **Приёмка:** предпосылки и сохранение семантики проверяются на уровне pass, журнал объясняет такт, зависимости, conflicts, allocation и изменения между вариантами. UI читает producer data и показывает точные переходы между IR-уровнями. |
| **P1-05. Cost models, DSE и PPA** | Core target models и Studio Stages 04/08 после P1-01/04. | Оценки latency, II/throughput, critical path, register/ALU/DSP, memory ports, MUX, area и contention. Hard constraints и objectives передаются обратно в Core явной компиляцией вариантов. **Приёмка:** Pareto-сравнение при одинаковых scope и constraints, оценки отделены от измерений, Yosys/nextpnr/OpenROAD/OpenSTA измерения калибруют target model по точному set и toolchain. ASIC и FPGA показывают свои атрибуты и scope. |
| **P1-06. Incremental Hardware Compilation** | Core Orchestration/artifact store после P0-03 и P1-01. | Иерархические границы, детерминированные кэши и частичная перекомпиляция. **Приёмка:** cache key включает source/closure, semantics/profile, context/intent, toolchain/provider и target constraints. Мутация любого значимого входа инвалидирует нужный scope, replay сверяет digest и lineage. Квалификация возвращается только для точного доказанного scope. |
| **P1-07. Провайдеры и физическая квалификация** | Studio ToolProviders и владельцы Core verification/targets, зависит от P0-02 и P1-01/02. | Windows native UI, переносимый Core и изолированный закреплённый Linux runtime/PDK. WSL сам по себе не обеспечивает изоляцию. Проверять staging, bubblewrap и cgroups по эффективному профилю, one-use approval, pin/attestation, отказ и cleanup. **Приёмка:** повторимые FPGA target/package/constraints и ASIC target/Liberty/LEF/SDC, связь RTL → netlist → route → timing/power, диагностические DRC/LVS и отдельно signoff с независимой оценкой. |

| Уровень | Область evidence |
|---|---|
| V0 | Целостность исходников и всех compiler inputs. |
| V1 | Admission HWIR и соблюдение заявленного профиля. |
| V2 | Поведенческое соответствие Golden C# и HWIR. |
| V3 | Соответствие HWIR и RTL. |
| V4 | Cycle/transaction/retire correspondence. |
| V5 | Формальное доказательство с явными assumptions и scope. |
| V6 | RTL ↔ synthesized netlist equivalence. |
| V7 | Target constraints, physical checks и signoff в заявленной области. |

### Воздействие на восемь стадий Studio

| Стадия | Потребляемая информация и действие |
|---|---|
| 01 C# Sources | Capture scope, точные roots/spans, CFG/call graph и inferred intent с объяснением отказа. |
| 02 Bindings & IP | Семантические требования, timing/II, memory/port/clock contracts и ресурсные ограничения. |
| 03 HWIR | Behavioral/scheduled/structural projections, exact cross-probe к исходникам и lineage. |
| 04 Optimization | Schedule Explorer, distribution ресурсов, журнал и diff passes. |
| 05 SystemVerilog | Иерархия и альтернативы producer-owned Design Set. Точный top для следующих действий. |
| 06 Simulation | Общий workspace и выбор Golden/HWIR/RTL/FPGA по capability, общий стимул и сопоставимые трассы. |
| 07 Verification | Независимые результаты и контрпримеры с точной областью V0–V7. |
| 08 Physical Design | Закреплённые target flows, состояние операции, DSE, measured/estimated PPA и lineage. |

### Порядок интеграции EDA

Улучшать покрытие действующих закреплённых операций одновременно с Core semantics. Приоритет дальнейших инструментов определяется незакрытыми критериями P1-02/07, а доступность каждой операции — [матрицей providers](../architecture/PROVIDERS.md).

| Назначение | Кандидаты и порядок |
|---|---|
| Frontend/backend | Roslyn, CIRCT/MLIR и `firtool` остаются основой. Сохранять production refusal до подтверждённой квалификации. |
| HDL и simulation | Icarus для small/smoke, Verilator для быстрых differential runs. Slang/Surelog/Verible для scoped frontend и diagnostics. |
| Verification | SBY/EQY для formal/equivalence, MCY для mutation coverage. |
| Physical | Yosys для synthesis, nextpnr для FPGA, OpenROAD/OpenSTA для ASIC implementation/timing, Magic/KLayout/Netgen для диагностических и независимых физических проверок. OpenRAM изучить как возможную реализацию явного memory contract. |
| Инженерный просмотр и IP | Оценить FuseSoC/Edalize для IP и orchestration, Surfer/GTKWave/Wellen для waveform и Graphviz для layout. По каждому расширению требуются полезный сценарий, pin и совместимый контракт. |

## P2. Ограниченные исследования и очистка build entry points

- **Studio solution cleanup** — в корневом и WinUI-only `.slnx` удалить ссылки на отсутствующий проект после проверки потребителей этих решений. Перепроверить launch profile и Windows x64 команды. Критерий — каждый публикуемый build entry собирается на зафиксированном SDK и ведёт в поддерживаемый UIv2 или portable build. [Открытые задачи](../current/BLOCKERS.md)
- **Accelerator Integration ABI** — Core ToolBridge/IP/target provider. Оценить software fallback, общий CPU/FPGA интерфейс, versioned wrappers и device execution с AXI4-Lite/Stream, CSR, DMA, PCIe, shared memory и queues. Приёмка исследования — один ограниченный ABI с измеримым результатом и независимым differential test. Автономные CPU/SoC сохраняют собственную модель исполнения.
- **Alternative CIL Frontend** — Core/HB. Сначала provenance PE/PDB/CIL через контролируемый HardwareBridge. Дополнительный bounded frontend для случая без исходников требует ADR, эквивалентного HWIR, точных symbol/mapping гарантий и той же матрицы проверок.
- **Исследования архитектур** — KiwiC: hard/soft scheduling, alias analysis, allocation и prediction. Quokka: finite elaboration, bit-vectors, state, hierarchy и simulation. Hastlayer: differential execution, cache и accelerator ABI. Дополнительно SME (синхронные процессы), Calyx (control/datapath), Bluespec (guarded atomic actions), Chisel (elaboration), Vitis HLS (pipeline/partition/constraints), Kanagawa (concurrency), PipelineC (конвейеризация), Catapult (verification/DSE). Цель — прототип требуемой семантики или измеримый критерий ADR.

### Решения об ограничении области

Сохраняем Roslyn основным frontend, CIRCT backend и единую модель HWIR. Golden остаётся неизменяемым и независимым от RTL inheritance, обязательных `Pause()` и конкретного target. Произвольные CLR heap, dynamic allocation, recursion, автоматический перенос Thread/lock и silently ignored exceptions исключены из общего маршрута. Ограниченные формы требуют явно принятой модели и проверки либо типизированного отказа. SimpleMemory и invocation proxy допустимы в ограниченном accelerator ABI. Генерация HDL, admission, scheduling и hardware verification сохраняются за соответствующими производителями. Отдельные компиляторы по профилям и дублирующий полный RTL backend отклонены.

## Инварианты для Whitebook и CI

| ID обзора A | Обязательство при принятии изменений | Где проверять |
|---|---|---|
| INV-01, INV-02 | Golden неизменяем, intent внешним версионируемым контрактом. | Fixture source SHA, companion binding. |
| INV-03, INV-04, INV-05 | Типизированный отказ, Roslyn semantic model, общий lowering без имён известных Golden-методов. | Negative suite и независимые реализации одного алгоритма. |
| INV-06, INV-07, INV-08 | Отдельные behavior/time/resources, явный memory contract, сохранение семантики passes. | ADR, IR invariants, differential tests и pass journal. |
| INV-09, INV-10, INV-11 | HDL generation, synthesis и place-and-route имеют разные evidence и области выводов. | State-transition tests, V3/V6/V7. |
| INV-12, INV-13, INV-14 | Studio сохраняет authority производителя, exact provenance и явный запуск. | Loader negative tests, resolved identity и approved tool runner. |
| INV-15, INV-16, INV-17, INV-18 | Golden остаётся переносимым. Версионированный subset, positive/negative тесты каждого профиля, обобщение lowering или принятое IP-исключение. | Profile gates, reproducibility и review ограничений. |
| INV-19, INV-20 | Source, behavioral, temporal и physical evidence имеют разные scope. Релиз квалифицирует точные producer/consumer/toolchain. | Compatibility matrix, Windows/portable/native gates, evidence inventory. |

## Покрытие внешних обзоров

| Предложения | Решение |
|---|---|
| A §§3–6, 9–10 и B §§3–4, 6–9, 13 — общая семантика, уровни IR, time/memory/schedule, DSL и intent | P0-03 и последовательность semantic profiles. Расширять существующие Core контракты по ADR. |
| A §§7.1, 8.1–8.3 и B §§7, 10 — импорт, exact capture/roots, общая публикация и 8080 | P0-01, P0-03 и Stage 01. Старые блокеры пересмотрены по новому прогону. |
| A §§7.2–7.5, 8.4 и B §§8–10 — IP, passes, RTL handoff, scheduling/DSE и incremental | P0-03, P1-01 и P1-04–06. Многофайловый Design Set и расписание зависят от принятого Core-контракта. |
| A §§7.6–7.8, 8.5, 11, корпус тестов и B §§5, 10 — simulation, qualification, progress, EDA | P0-02, P1-02/03/07, V0–V7 и порядок интеграции EDA. |
| A §§9, 15–16 и B §§11–15 — архитектурные ограничения, CI и заимствования | P0-04, таблица INV и исследования P2. Accelerator ABI/CIL отложены до устойчивой общей семантики. |

Для ближайшей итерации независимые потоки — NativeE2E и runtime с P0-01, lifecycle P0-02, Core ADR P0-03 и тестовый корпус P1-03. Контракт Design Set можно согласовывать параллельно. Его реализация и расширения UI зависят от принятой producer schema. Общее завершение маршрута требует единой publication от выбранного C# root, её независимой проверки и подтверждённой передачи точного top в квалифицируемый target flow.
