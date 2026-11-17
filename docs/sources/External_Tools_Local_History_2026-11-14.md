# Исторический журнал: не текущий статус

Записи ниже отражают локальные наблюдения на указанные даты; они могут противоречить более поздним результатам. Текущий план: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md).

# Внешние инструменты: план Studio

Срез состояния: 13 ноября 2026. Этот план дополняет [P0–P10](README.md). Наличие кода или локальной установки не означает готовность релиза. Перед работой перепроверяйте файлы, SDK, CI и бинарники. Исторические результаты хранятся в `docs/implementation/EXT*.md`; текущий код определяет действующие блокировки.

## Локальная перепроверка 13 ноября 2026

Дополнение: startup больше не считает профиль готовым только потому, что в нём
есть хотя бы один executable pin. Он сопоставляет каждый `binary-archive`
declaration из installation report по ID, полному пути и версии; для OSS CAD
Suite обязательны runtime-разделы GTKWave и Yosys с ожидаемыми путями.
ToolProviders smoke прошёл **98 проверок**: отсутствующий путь/pin, полный
профиль, несовпадающий путь и устаревшая версия. Реальный профиль LocalAppData
загрузил 12 declarations без ошибок; инструменты не запускались. Свежая WinUI
Debug-сборка: 0 ошибок и 12 предупреждений. Проверка startup сопоставляет
конфигурационные метаданные; хеши файлов сверяются при последующей явной
инспекции.

Свежая startup-перепроверка того же дня: сначала запущенный Debug EXE (11:30)
не соответствовал более новому reader source (12:35) и показал отказ на уже
существующем `yosysRuntime.expectedVersion`. Профиль и актуальный reader
согласованы; ToolProviders smoke прошёл 100 assertions, включая typed Yosys
version/runtime pins и invalid version refusal. После закрытия старого процесса
WinUI Debug publish из текущего source в `%LOCALAPPDATA%\Temp` завершился с
кодом 0; затем обычный `dotnet build ... -c Debug -r win-x64 --no-restore`
обновил стандартный `bin\Debug` EXE, 0 ошибок и 8 существующих предупреждений.
Дополнительная `-p:Platform=x64` сборка обновила также `bin\x64\Debug`, 0
ошибок и 10 существующих предупреждений.
Интерактивный запуск свежего EXE не показал setup/error MessageBox;
Tool inventory сообщил `Startup loaded 5 local pins and 12 inventory
declarations · no launch permission.` Hashes были загружены как pins, но
исполняемые файлы не инспектировались и не запускались. Панель прямо помечает
pins unverified until inspected. Исходный старый EXE был stale build, а не
дефектом текущей JSON schema.

Дополнение после активации WSL2: EXT04 pinned wellen 0.25.6 Linux bridge
повторно собран в `/root/cw-ext04-fst-target`; реальный wellen FST и парный
VCD дали 82 идентичных перехода на двух alias clk в диапазоне 0–500000 (1 ps).
Сработали отказы stale digest, неизвестного сигнала, превышенного лимита и
повреждённого FST. Это bounded local parser probe, не независимая cross-tool
fidelity квалификация; GHW/production sandbox/Windows packaging остаются open.
Подробности и локальные SHA приведены в EXT04.

Startup recheck: `%LOCALAPPDATA%\\CircuitWeaveStudio\\external-tools.local.json`
и installation report прочитаны до Workbench; 12 declarations обнаружены,
GTKWave и Yosys runtime pins присутствуют. ToolProviders smoke: 93 assertions.
Добавлен явный startup catch `SecurityException`. Единый профиль хранит пути,
версии и SHA-256 executable плюс фиксированные GTKWave/Yosys runtime hashes;
аргументы и hooks остаются fixed-in-code. На момент этой исторической записи
per-tool execution-limit settings JSON ещё отсутствовал; это состояние
устарело и superseded checkpoint-ом «Typed machine-local execution limits»
ниже. Ограничения не превращаются в произвольные argv/hooks.

Позднее дополнение 13 ноября: после очистки Temp свежая WinUI Debug сборка прошла в `%LOCALAPPDATA%\Temp` без ошибок (16 предупреждений существующих компонентов), ToolProviders smoke — 93 assertions. Интерактивный старт Studio загрузил AppData профиль: Yosys panel подтвердил pin executable и восьми DLL, execution остался `BLOCKED`; waveform panel загрузил GTKWave path/hash/version и совпадающую identity 244 прямых DLL. Затем через явное действие Studio открыл в GTKWave новый producer-generated AddWord VCD: в дереве viewer отображались `op1[63:0]`, `op2[63:0]`, `result[63:0]`; Studio сохранила `RTL verification NotRun`.

Основная установка — `C:\Users\Yuriy\Desktop\CircuitWeave ExTool`, не отдельная копия `final`. Её `installation-report.json` — подсказка для discovery, не разрешение или pin исполняемого файла. Прямые version probes подтвердили извлечённые бинарники: OSS CAD Suite 2026-11-10 / Yosys 0.70+368, GTKWave 4.0.0-prealpha, slang-server 0.3.1+2ad996f, Verible v0.0-4298-g085eef05 и CIRCT 1.163.0. Для GTKWave нужны библиотеки suite; при probe GLib сообщил об отсутствии win32 session dbus binary. ROHD schematic и wave, WaveCrux, wellen, Bender и PULP в отчёте — только исходники; Python EDA venv — dev-only. Присутствие SBY/EQY/MCY и других EXE не подтверждает поддерживаемый запуск. Адаптеры и ограничения перечислены в таблице ниже; пользовательские пути не являются встроенной конфигурацией Studio.

Историческое расхождение SDK устранено: `global.json`, baseline и EXT15 закрепляют 11.0.100 без roll-forward. На Windows `pwsh -NoProfile -ExecutionPolicy Bypass -File eng/build-core.ps1` прошёл exact-SDK preflight, Core build и 27 negative assertions (symlink scenarios пропущены). Параметр менял политику только для процесса. EXT15 publish и проверка неподписанного candidate archive прошли при вызове из другого рабочего каталога; это не release qualification. CI в этой проверке не наблюдался.

Независимые локальные тесты подтвердили отказ slang и Yosys до source execution, включая прямой вызов bridge. Это не доказательство sandbox: прежнее чтение вне stage через include и исследовательские обходы MXC сохраняют блокировку. Новая независимая [MXC volume probe](../../tests/CircuitWeave.Studio.EXT01.MxcVolumeProbe/README.md) воспроизводит доступ через D: при запрете только C: и проверяет отказ для обычного и extended path при запрете обоих томов; stage control обязателен. Это наблюдение для конкретного хоста, не production boundary. Нужен отдельный broker и независимые отрицательные проверки остальных алиасов, reparse, конфигурации/indexing/hooks, процессов и сети с positive controls и наблюдением отказа ОС.

Дополнительные исследования на этом хосте: для проверенных volume GUID и `\\.\D:` при запрете обоих томов получен `ERROR_ACCESS_DENIED`; создание symlink не удалось, поэтому reparse не проверен. Отдельный [process/network probe](../../tests/CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe/README.md) наблюдал успешный дочерний процесс в MXC и `WSAEACCES` для одного IPv4 loopback соединения с локальным listener. Это не подтверждает безопасность дерева процессов или сети в целом. Общий registry и Yosys JSON reader теперь отказывают Windows alternate data streams; существующая проверка путей не устраняет гонки замены файлов.

Дополнительный MXC alias probe 13 ноября: создана directory junction внутри своей
временной stage к папке с `D:\Windows\win.ini`. Host control и MXC с одним
запрещённым C: root прочитали target; MXC с запрещёнными C: и D: отказал
`ERROR_ACCESS_DENIED`. Junction удалена до очистки stage; file symlink по-прежнему
не создался. Это проверяет один конкретный junction и политику на этом хосте,
не устраняет обход через ранее наблюдавшийся HDL include вне stage, TOCTOU или
неполноту алиасов. slang/Yosys source execution остаётся `BLOCKED`.

WSL boundary spike 13 ноября: Ubuntu 26.04.1 / WSL2 kernel 6.18.58.1 уже
содержит bubblewrap 0.11.1. Добавлен запускаемый исследовательский probe
`tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_bubblewrap_probe.py`.
Положительный контроль подключился к host loopback; sandbox выполнился как UID
65534 с нулевыми effective capabilities, смонтировал read-only stage и не видел
`/mnt/c`, `/etc/passwd` или outside-stage file. От sandbox loopback connection
получен `ConnectionRefusedError`; write в stage отказан. Это показывает
возможную Linux/Wsl границу для следующего исследования, но probe не запускал
slang/Yosys и не проверял includes, настройки, indexing, hooks, дерево процессов
или отмену. Его нельзя считать broker или основанием снимать текущую блокировку.

Расширенный WSL probe 13 ноября добавил один namespace-exit child control:
внешний detached child записал задержанный marker, а такой же потомок после
сообщения о старте внутри bwrap PID namespace не записал marker после выхода
namespace. Stage/network/mount проверки повторно прошли. Это один exit-сценарий
с side-effect positive control; не проверены отмена при старте, произвольные
descendants, обходные daemonization API или реальные EDA инструменты. Source
sessions остаются `BLOCKED`.

Последующее локальное изменение распространило отказ alternate data streams на pinned VCD и viewer preview, а прямой Yosys reader отказывает управляющие и форматирующие символы в отображаемых идентификаторах. Соответствующие smoke и WinUI build прошли. Исследовательский job-guard с suspended payload и лимитом одного процесса отказал тестовому потомку с error 1816 как на host, так и в MXC; прямые контроли запускали потомка. Это не подтверждает полную изоляцию или жизненный цикл broker. Локальный synthetic producer fixture прошёл потребительские проверки, его revision без Git checkout не подтверждён; подробности и границы — [EXT12](../implementation/EXT12_Interop.md).

Дополнительный тест на host и в MXC наблюдал живой payload через сохранённый process handle и его завершение после закрытия job с `KILL_ON_JOB_CLOSE`. Результат сообщает сам launcher; для этого сценария независимый внешний наблюдатель, внешняя отмена и наследование handles не проверены. Source execution остаётся Blocked.

Отдельный harness сохранил handles тестового владельца и payload и принудительно завершил только владельца job; payload завершился в течение пяти секунд как на host, так и внутри MXC. Это независимое наблюдение одного сценария, не проверка отмены MXC или наследования handles.

Тот же harness отдельно вызвал MXC `Kill()` после подтверждения обоих живых процессов и наблюдал завершение обоих handles за пять секунд. Отдельный post-start тест явно связал cancellation token с `Kill()` и также наблюдал завершение обоих. Это не проверка автоматической семантики SDK, production bridge или гонок при запуске.

В opt-in probe проверен `CREATE_BREAKAWAY_FROM_JOB`: разрешённый host control создал потомка, запрещённый получил `ERROR_ACCESS_DENIED` на host и в MXC. Это одна API-проверка, не квалификация broker. Локальный профиль теперь отказывает повторные поля и сверяет выбранный бинарник с сохранённым SHA при инспекции; совпадение не даёт разрешения на запуск. Formal preview отказывает bidi controls. EXT12 test harness теперь отказывает вложенные каталоги, которые прежний тестовый digest не учитывал; это не runtime-проверка Studio. Проверки, версии и ограничения — в соответствующих EXT документах.

Дополнительный host-only probe показал, что `bInheritHandles=TRUE` передаёт наследуемый event и наследуемый job handle; job handle, созданный без флага наследования, не передавался. Исследовательский launcher теперь использует `PROC_THREAD_ATTRIBUTE_HANDLE_LIST` для трёх стандартных потоков; отдельный host probe проверил разрешённый и исключённый handles, но полная таблица handles payload не проверена. Он остаётся исследовательским. В VCD fallback исправлено расширение коротких векторов и отложено до фильтрации; объём страницы ограничен. Это не полная fidelity-квалификация. IP/CSR readers отказывают alternate streams и bidi spoof; source-map consumer отказывает управляющие символы в отображаемых идентификаторах. Сравнение profile pin не авторизует запуск.

GTKWave service открыл staging-копию VCD fixture ROHD с совпадающим digest; прошли отказы при stale input/DLL, неверной версии, отмене и отсутствии согласия. Через WinUI inventory, preview и явное разрешение GTKWave открыл тот же ROHD fixture. Четыре позиции маркера и четыре сигнала, включая X/Z, вручную сопоставлены с VCD; это выборочная проверка, не общая квалификация fidelity. Встроенный sample явно назван демонстрационным и копируется в приложение при build/publish; пути подсказок не зависят от рабочего каталога. Точные границы и предыдущие проверки: [EXT03](../implementation/EXT03_Viewers.md).

Windows EXT01 contract regression added and run locally: a selected HDL path hard-linked to an outside file is staged as independent bytes; overwriting the outside hardlink leaves the stage unchanged and is rejected by source revalidation. All 28 scripted contract groups passed (`dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj -c Release`; real EDA not run). This closes only the observed source-to-stage hardlink-copy case. A stage writer race, general TOCTOU, and process containment remain unqualified; Slang/Yosys source sessions stay **BLOCKED**. See [EXT01](../implementation/EXT01_Lsp.md).

Локальные проверки bounded schematic, formal fixtures, evidence, bindings и offline web security прошли; IP views: 40 тестов. Реальный WebView2, producer bundles и полная совместимость не подтверждены. В producer уже существуют `ScalarCirctMlirLowerer` и candidate emitter: историческая матрица, утверждающая отсутствие lowerer, устарела. Emitter ограничен Linux и закреплён за firtool 1.160.0, поэтому локальный Windows CIRCT 1.163.0 не подтверждает его совместимость. Ни smoke, ни SHA не доказывают C# ↔ HWIR ↔ RTL.

Studio отображает артефакты, provenance и результаты явно выбранных инструментов. Компиляция, HWIR, RTL, независимая верификация и квалификация IP принадлежат CircuitWeave. SHA-256 подтверждает байты, а не эквивалентность C# / HWIR / RTL. Сохраняйте candidate, structural-only, NotRun и Blocked.

Проверка после перезагрузки 13 ноября: startup smoke прочитал активный per-user профиль и все 12 installation-report declarations без запуска EDA; пять executable pins соответствуют manifest по ID/path/version, GTKWave runtime и Yosys runtime pins присутствуют. В старом локальном профиле отсутствовал `executionLimits`: загрузчик корректно применял compiled defaults, но пользователь попросил сохранять все настройки в JSON. После сравнения штатного генератора с текущими executable SHA и runtime identities добавлен этот раздел (gtkwave, slang-server, verible, yosys) без изменения pins; резервная копия сохранена в `%TEMP%`. Повторный startup smoke прошёл. WinUI Debug build после очистки Temp прошёл: 0 ошибок, 7 предупреждений в существующем nullable/Reactor коде. Интерактивное MessageBox поведение на отсутствующем/повреждённом профиле по-прежнему не проверено в этой итерации; запуск EDA не производился. Эти результаты не меняют блокировку slang/Yosys source execution.

Дополнение 13 ноября: startup загружает локальный `external-tools.local.json` и указанный installation report до открытия workbench, а Tool inventory показывает их без ручного первого чтения. При отсутствии профиля создаётся пустой no-pin scaffold в `%LOCALAPPDATA%\CircuitWeaveStudio`; при отсутствующей или ошибочной конфигурации Windows MessageBox предлагает открыть inventory и показывает команды явной установки/создания pin. Инсталлятор не запускается автоматически. ToolProviders smoke: 91 assertion; WinUI Debug build: 0 ошибок, 14 предупреждений. UI startup dialog интерактивно не проверен в этой сборке.

Следующее дополнение 13 ноября: единый профиль теперь загружается из `%LOCALAPPDATA%` раньше checkout-local fallback, содержит GTKWave path/SHA/version плюс hash map 244 прямых DLL (245 файлов вместе с EXE). Studio pre-fills waveform panel и отказывает свежему runtime snapshot при несовпадении сохранённой версии, файла, DLL или каталога библиотек. `New-ExternalToolProfile.ps1` пересоздаёт этот section, не запуская EDA; `--validate-startup` прочитал профиль и все 12 installation-report declarations, а `--validate-profile` сверил реальный комплект DLL без запуска GTKWave. Smoke: 91 assertions; WinUI Debug build: 0 ошибок, 14 предупреждений. Аргументы, hooks, environment и лимиты запуска остаются фиксированными в коде. GTKWave nested plugins/system DLL не входят в snapshot; UI handoff в этой итерации интерактивно не повторялся.

Проверка после пересборки из очищенного Temp: ToolProviders smoke — 93 assertions; свежий WinUI Debug build изолированно собран в `%LOCALAPPDATA%\Temp` без ошибок (16 предупреждений существующих компонентов). Интерактивно запущенная Studio прочитала AppData профиль: Yosys panel показал закреплённые executable и `lib`, проверка совпала по EXE и восьми DLL, execution остался `BLOCKED`; waveform panel загрузил GTKWave path/hash/version и подтвердил совпадение 244 прямых DLL. Проект при старте не был открыт. В этой проверке GTKWave handoff ещё не выполнялся; последующий запуск GTKWave по явному действию Studio и отображение producer-origin AddWord trace зафиксированы в более позднем дополнении ниже. После перезагрузки WSL2/Linux adapter результаты зафиксированы ниже; UI до входа в проект проверен только для перечисленных настроек.

Дополнительная проверка EXT06: formal report preview теперь блокирует Unicode Control/Format/LineSeparator/ParagraphSeparator во всём захваченном тексте (с сохранением обычных tab/newline); EXT06 прошёл 58 fixture cases и file capture. Scope-qualified producer bundle по-прежнему отсутствует, панель использует `InspectWithoutScope`, поэтому это улучшение отображения не меняет `Blocked`. Исследователь подтвердил, что экспериментальный `Experimental_CreateProcessInSandbox` не принимает наследуемые handles, необходимые текущему slang LSP stdio; host-to-sandbox IPC не доказан. Смотрите [Microsoft API](https://learn.microsoft.com/en-us/windows/win32/secauthz/createprocessinsandbox) и [CreateNamedPipe ограничения](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-createnamedpipea). Историческая SBOX schema подтверждается в [MXC v0.8.0](https://raw.githubusercontent.com/microsoft/mxc/v0.8.0/external/windows-sdk/BaseContainerSpecification.fbs), но [upstream PR #1182](https://github.com/microsoft/mxc/pull/1182) удалил SBOX в пользу PSEC. Схема старой версии и наличие экспортируемого API на этом Windows host не подтверждают актуальную MXC backend или изоляцию; security gate сохраняется.

Дополнительная проверка EXT07: общий IP binding/SystemRDL/FuseSoC preview filter теперь отказывает Unicode `Control`, `Format`, `LineSeparator` и `ParagraphSeparator` (кроме tab/обычных строковых разделителей). Базовый `dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release` и повторный запуск с локальным producer `ip-binding.example.json` прошли на Windows; проверены bidi, U+2028/U+2029, soft hyphen, zero-width, обычный Unicode и инертность hooks. Core fixtures синтетические; producer Git revision и квалификация IP не подтверждены.

EXT12 fixed synthetic interoperability lane повторно прошёл на текущем Windows SDK 11.0.100: 19 consumer checks. Это подтверждает обработку закреплённого fixture и отказ перечисленных контрактных негативных случаев, но не producer-export lane, upstream revision, CI, EDA execution или HWIR/RTL доказательство.

EXT06 UI follow-up 13 ноября: captured formal text preview получил обратную навигацию по фактически посещённым page offsets; stale/selection reset очищает историю страниц. Smoke прошёл 58 cases плюс file capture; WinUI Debug build прошёл во временный output path с 14 предупреждениями существующих компонентов. Интерактивная проверка контролов не состоялась из-за ошибки desktop automation bridge до click; unscoped native PASS остаётся Blocked.

EXT15 review исправил uninstall: install хранит sibling manifest SHA-256 pin, а изменённый внутренний manifest теперь не может добавить user file в список удаления; изменённый установленный asset, неизвестные файлы и пустые/вложенные каталоги блокируют uninstall и сохраняются. Selftest подтвердил эти отказы и нормальное удаление. Install держит один read-only ZIP handle при проверке и извлечении, повторно проверяет entry path и сравнивает staged manifest с pin. Pin — local same-user state, не подпись и не защита от того, кто меняет обе копии. Полный `Build-EXT15.ps1` повторно прошёл для версии 0.1.4; ZIP (566 files) SHA-256 `004e5072df4b9099b82a82c68dca19412906918704e00ecf328bb54df01a1cd9`. Изменения uninstall находятся в packaging CLI и не попадают в WinUI app payload. Candidate unsigned; install самого candidate, GUI/подпись и release qualification не выполнялись.

Историческая запись до перезагрузки: WSL2 ещё не запускался, Linux trace был NOT RUN. Она superseded фактической проверкой после включения виртуализации ниже.

Перепроверка sandbox API и MXC 13 ноября: локальный `processmodel.dll` версии `10.0.26100.9818` экспортирует `Experimental_CreateProcessInSandbox`; API не вызывался и child process не создавался. Microsoft описывает его как experimental, с FlatBuffer SBOX spec и запретом inherited handles. MXC v0.8.0 содержит историческую `least_privilege` схему; текущий upstream удалил SBOX при переходе к PSEC ([PR #1182](https://github.com/microsoft/mxc/pull/1182)). Поэтому старые MXC/SBOX опыты не характеризуют текущий backend. Экспорт, документация или capability probe не являются отрицательным containment test. Проверки volume/process/network по-прежнему ограничены описанными конкретными случаями; source sessions Slang/Yosys остаются **BLOCKED** до независимых adversarial negative cases для путей/алиасов, файлов, hooks, дерева процессов и сети с наблюдением отказа ОС.

Историческая точка 13 ноября до WSL2 activation/rebuild: EXT01 scripted LSP прошёл 27 cases, затем отказал persistent и direct slang source session даже после одноразового approval. EXT02 проверил digest Yosys и восьми DLL и отказал single-file, multi-file и прямой approved bridge путь до HDL execution; проверены также changed/missing DLL, wrong PE/name и cancellation. Это регрессия fail-closed поведения, а не проверка sandbox. Независимый аудит подтвердил path-based TOCTOU в проверках дерева и известный доступ AppContainer к файлам вне stage. Состояние Wellen в этой записи устарело: Cargo.lock, Linux parity и Windows GNU x64 runtime/unit checks появились позже; актуальный same-handle checkpoint описан в EXT04 и ниже. Ранее producer Icarus provider не запускался; последующая Linux проверка приведена ниже.

После подтверждения виртуализации и перезагрузки Ubuntu 26.04.1 LTS под WSL2 успешно запускается. В Ubuntu установлены distro-пакеты Icarus/VVP 12.0 и `libicu78`; официальный CIRCT `firtool-1.160.0` скачан в основной ExTool, archive hash проверен, а root-owned WSL install прошёл hash/version/`ldd` checks. Из Windows SDK 11.0.100 собран linux-x64 self-contained P00 runner; восстановленный Golden source проверен по commit/blob/SHA-256, manifest hash совпал. Реальный путь producer `Golden C# AST → Roslyn closure/HWIR → CIRCT MLIR → candidate SystemVerilog → Icarus/VVP` сравнил **2148/2148 векторов**. Принудительное повреждение DUT было отвергнуто на vector 1. Из сгенерированного oracle testbench получен отдельный инструментированный VCD (847213 байт; hash в артефакт-папке), затем Studio preview подтвердил его bytes и выполнил GTKWave handoff по явному действию. В GTKWave видны входные 64-битные bus и `result`. Это candidate AddWord projection, не полный CPU; `Accepted RTL`, formal equivalence и evidence promotion не заявляются. Не квалифицированы полная helper/shared-library BOM и hostile RTL containment; source sessions slang/Yosys остаются Blocked.

Результат повторного WSL Slang config probe 13 ноября: workspace, user и local
config с обычными абсолютными index roots повторно прошли host-positive и
sandbox-negative проверки. Для `${CW_EXT01_OUTSIDE_INDEX}` host-positive не
получен, несмотря на подтверждённую загрузку local config; вариант с config
`env` override также не дал положительного индекса. Sandbox-проверка expansion
пропущена, отказ не засчитан. Поведение остаётся inconclusive для research
`0.3.1+`; подробности в [EXT01](../implementation/EXT01_Lsp.md). Блокировка
source sessions сохраняется.

| Этап | Имеется | Остаётся |
|---|---|---|
| ST-EXT-00 | Registry, разрешения, ограниченный запуск, inventory, локальный профиль, bootstrap | Проверить SDK, CI, версии, переносимость путей и UX на текущем окружении |
| ST-EXT-01 | LSP, immutable snapshot, UI, Verible lint/format; research-only WSL bwrap controls; real slang-server LSP cross-file definition and host-positive / sandbox-negative absolute and parent-traversal includes, including an absolute symlink target on D: DrvFs; outside workspace, `$HOME/.slang/server.json`, and `.slang/local/server.json` index roots hidden; configured build command not auto-run; one WSL cmd.exe route denied, double-fork descendant killed and SIGTERM during real slang indexing cleaned its process tree; **pinned source-memory manifest now flows into broker input-tree lease; AppContainer mutation and synchronized lease-window controls pass (2026-11-13)** | **Slang source sessions заблокированы:** Windows AppContainer ранее прочитал include за пределами stage. The new lease integration has not run the actual server because the gate remains off. WSL result qualifies one Linux build/path only; version differs from Windows pin and this is not the Studio broker. `${VAR}` expansion, other interop aliases/volumes, broader child-tree/cancellation, identity/path races and independent actual-server boundary tests remain open |
| ST-EXT-02 | Bounded Yosys JSON reader and structural display; research-only Linux Yosys 0.52 bwrap positive multi-file parser plus absolute-symlink, parent-traversal and D: DrvFs outside-stage include denials (rerun 2026-11-13); malformed UTF-16 refusal regression + WinUI static build; **source-memory manifest wired into the Yosys broker stage/install leases; real pinned `-V` passed with 9-file 65.26 MiB install lease, structural action remains refused (2026-11-13)** | **Pinned Windows Yosys source execution заблокирован** по известному AppContainer include escape. `-V` proves only the pinned executable starts with its copied dependencies; no HDL source was run and the structural stage lease has not been exercised by Yosys. Distro Yosys probe not Studio. After independent boundary qualification, verify visualization and ROHD/netlistsvg |
| ST-EXT-03 | VCD reader, preview и GTKWave handoff с проверкой версии, DLL и файла; Surfer preview; интерактивный handoff на pinned Golden AddWord/CIRCT/Icarus VCD; выборочное сравнение ROHD fixture; проектный VCD/FST selector с проверкой snapshot/digest перед preview; явный bounded SHA256SUMS pack check (11-file local P00 pack, unsigned integrity only); **интерактивный manifest picker/verify в WinUI на локальном P00 артефакте (2026-11-13)**; actual captured scalar-dispatch project bundle preview/index and one-use GTKWave handoff verified on its receipt-pinned VCD (198,144 finite cases; 2026-11-13) | Qualify formal evidence artifacts and wider GTKWave fidelity/runtime coverage. Partial dispatch candidate receipt does not prove full CPU equivalence; unsigned checksum does not authenticate producer |
| ST-EXT-04 | Locked wellen 0.25.6 bridge собран под WSL2 Rust 1.90.0; Linux unit tests 7/7; **Windows GNU x64 test PE cross-compiled and natively run 6/6**, including FILE_SHARE_READ writer/delete denial; same-handle parser, no-follow leaf, actual Windows junction refusal, .NET VCD IPC and GHDL-generated GHW/VCD parity; prior real FST/VCD and P00 trace remain bounded evidence | Studio packaging/registry/approved executor ещё отсутствуют; GNU target не является MSVC/release qualification. Windows path-component ancestry check is not handle-walk; resource confinement, independent FST/GHW fidelity corpus, fuzz/large files and full SBOM remain open; WSL/Linux host mutation is not mandatory-locked. Сохранить VCD fallback |
| ST-EXT-05 | Read-only SBY/EQY/MCY report capture, bounded native readers, identity-only witness handoff, 58 adversarial checks, stale/unknown refusal; main ExTool recheck found 27 provenance-documented vendored witness VCDs but zero native report marker files (2026-11-13) | **Partial:** no complete CircuitWeave producer report bundle or independent scope anchors (RTL/source/target/manifest/tool/property/assumption); raw PASS remains unqualified and no witness is authorized without exact matching scope |
| ST-EXT-06 | Read-only IP declarations, `.core`, `.rdl`, PeakRDL dump; candidate warnings for duplicate field names and overlapping field bit ranges | Согласовать producer schema, hashes, лицензии и квалификацию; не исполнять hooks при открытии |
| ST-EXT-07 | Web security и ограничения публикации; read-only IP/CSR declarations, typed `ip-binding.v0.1` port objects, `.core`, `.rdl`, PeakRDL dump; candidate fixture display rejects Unicode Control/Format/line/paragraph separators after JSON decode (2026-11-13; 51 tests) | Реальные pinned IP/dependency publications, CSR cross-check, target/timing/license evidence; offline assets, CSP, message schemas, accessibility и Windows packaging |

Checkpoint 2026-11-13: the shared Windows AppContainer runner now assigns
suspended children to a Job Object before resume, with a compiled 2 GiB
process/job memory ceiling, one active process, and kill-on-job-close. A local
native positive control committed 128 MiB; the same allocation was refused
under a test-only 64 MiB ceiling through the shared runner. This is a verified
resource-limit slice for the Windows x64 runner, not complete sandbox
qualification. The Wellen binary remains an unregistered research artifact,
and Slang/Yosys source sessions stay blocked by the demonstrated outside-stage
include access and pending independent negative boundary scenarios. Details:
[EXT01](../implementation/EXT01_Lsp.md), [EXT04](../implementation/EXT04_Wellen.md).

Локальный checkpoint 13 ноября 2026: schema `ip-binding.v0.1` в producer теперь
задаёт bounded typed port declarations; Studio строит read-only typed projection
и тестирует положительные и отрицательные формы. Smoke прошёл с локальным
producer example, который остаётся пустым и unqualified; WinUI Debug собрался
без ошибок (15 предупреждений). Интерактивный проход в свежей сборке прочитал
synthetic typed ports `clk` и `data_out`, подтвердил unchanged-byte recheck,
затем после изменения fixture watcher очистил candidate и показал `STALE`.
Это проверяет UI-проекцию и invalidation, но fixture не является producer IP
publication и не квалифицирует IP.
| ST-EXT-08 | Fixed Studio consumer fixture: 19 checks; fresh local producer-source build and synthetic exported bundle: 20 checks; **actual `studio publish-addword` pinned Golden bundle (5 artifacts) and captured working-tree bundle (11 artifacts) imported; receipt bound to MLIR/RTL/VCD hashes, VCD indexed by Studio, eight source mappings checked, modified HWIR refused, trust remains StructuralOnly (2026-11-13); pinned Golden re-import repeated after EXT07 change (5 artifacts, 8 mappings, tampered HWIR refused)** | Producer checkout revision/upstream CI unverified (no Git metadata); exact broad schema matrix, release trust/license review and formal/independent evidence remain open. Candidate receipt reports 8,292 finite AddWord vectors; it is not formal/full-CPU equivalence. |

Порядок: baseline → исправление и независимая проверка изоляции slang/Yosys → GTKWave handoff и schematic → producer contracts → offline viewers, wellen и release. OpenROAD в локальном основном ExTool не обнаружен; physical GUI handoff пока Blocked. ROHD и WaveCrux — отдельные проекты, wellen — Rust library: исходники не являются готовыми WinUI или .NET компонентами.

[План рефакторинга](External_Tools_Refactor_Plan.md) · [настройка](../architecture/EXTERNAL_TOOL_SETUP.md) · [providers](../architecture/PROVIDERS.md) · [publication and launch](../architecture/FILE_PUBLICATION_AND_LAUNCH.md) · [security and UI](../architecture/SECURITY_AND_UI.md) · [external tools architecture](../architecture/external-tools/README.md).

Upstream: [OSS CAD Suite](https://github.com/YosysHQ/oss-cad-suite-build), [slang](https://github.com/MikePopoloski/slang), [slang-server](https://github.com/hudson-trading/slang-server), [Verible](https://github.com/chipsalliance/verible), [CIRCT](https://github.com/llvm/circt), [Yosys](https://github.com/YosysHQ/yosys), [ROHD schematic](https://github.com/intel/rohd-schematic-viewer), [ROHD wave](https://github.com/intel/rohd-wave-viewer), [WaveCrux](https://github.com/Ferrite-Engineering/wavecrux), [wellen](https://github.com/ekiwi/wellen), [Surfer](https://surfer-project.org/), [GTKWave](https://github.com/gtkwave/gtkwave), [OpenROAD](https://github.com/The-OpenROAD-Project/OpenROAD), [FuseSoC](https://github.com/olofk/fusesoc), [Edalize](https://github.com/olofk/edalize), [PeakRDL](https://github.com/SystemRDL/PeakRDL), [PULP common_cells](https://github.com/pulp-platform/common_cells), [Bender](https://github.com/pulp-platform/bender).

### Local P00 artifact handoff note (2026-11-13)

See the producer P00 recovery record for the local WSL2 run. Studio opened the
resulting candidate VCD through the pinned GTKWave runtime after explicit user
action; the viewer handoff is not a verification result. The artifact is from a
Golden AddWord projection testbench, not the bundled demonstration VCD. Studio
continues to display RTL verification as NotRun.

### P00 manifest picker UI check (2026-11-13)

In a fresh published WinUI build, selected the local
`CircuitWeave ExTool/artifacts/candidate-golden-addword-2026-11-13-p00/SHA256SUMS.txt`
through **Choose P00 checksum manifest** and invoked **Verify selected P00 pack**.
The UI reported 11 matching files and manifest SHA-256
`4334DCD006651B27622771FCB155516F418DDDEE0EDC03A79E54340571839B90`; its status
also explicitly says that the currently selected project waveform is not in the
pack and keeps candidate/RTL verification unqualified. This confirms the picker
and bounded local integrity flow only; the unsigned manifest is not authentication
or hardware proof. No EDA process was launched.

### EXT04 local replay (2026-11-13)

WSL2 Rust/Cargo 1.90.0 built the pinned wellen 0.25.6 bridge from a persistent
`Cargo.lock`; the seven Rust tests and the Windows .NET 11 IPC suite passed.
The self-contained Linux .NET harness explicitly launched the bridge and
passed real four-state/alias VCD parity plus stale-digest, malformed-file and
transition-budget negatives. A separate read-only request parsed 19 transitions
from the candidate P00 AddWord VCD. This qualifies only these bounded parser and
IPC cases; it does not add a Studio provider, Windows bridge, process sandbox,
formal evidence, or accepted RTL status. Full command/hash data is recorded in
[EXT04](../implementation/EXT04_Wellen.md).

### WSL source-boundary probe follow-up (2026-11-13)

Re-ran the research-only bubblewrap probe in the current Ubuntu WSL2 instance,
then added outside-stage absolute-symlink and parent-traversal aliases plus
host tool-config environment and user-config visibility checks. Outer controls
confirmed the files/config existed; inside the namespace both aliases failed,
`--clearenv` removed the host config path, and `/root/.config` was absent. UID
65534, zero effective capabilities, read-only stage, hidden `/mnt/c`, blocked
loopback and the existing detached-child check passed. The probe still does
not launch real Slang/Yosys, exercise include resolution, hooks/indexing,
mount races, DrvFs aliases or startup cancellation. It remains non-production
evidence; source sessions remain **BLOCKED**. Details and limitations are in
[EXT01](../implementation/EXT01_Lsp.md) and the
[probe README](../../tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/README.md).

The tool-specific follow-up installed distro Yosys 0.52 from the configured
Ubuntu 26.04 archive (not the primary ExTool) and recorded binary SHA-256
`30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`.
Host controls parsed a valid two-file design and resolved an absolute-target
symlink include and a parent-traversal symlink include to an outside header.
In bwrap the same multi-file design parsed, while both outside-stage includes
failed with `Can't open include file` (exit 1). The 2026-11-13 rerun confirmed
these denials with paired host-positive controls. This is actual Yosys parser
denial evidence for two path forms, not Studio integration or full isolation
evidence. The source gates remain **BLOCKED**.

The pinned Windows Yosys harness also passed five explicitly approved script,
plugin, Tcl, Python and inline-plugin argument-injection negatives; the real
AppContainer runner returned Blocked before process launch. A separate attempt
to exercise the Ubuntu build's `ABC` environment override had no host positive
control (marker stub was not invoked), so its bwrap comparison was skipped and
no environment-isolation conclusion is drawn. See EXT01/EXT02 for details.

### Post-reboot Windows checkpoint (2026-11-13)

Historical Windows-only snapshot: immediately after the host reboot,
`wsl --list --verbose` observed Ubuntu stopped on WSL 2; the exact Studio SDK
remained .NET 11.0.100. The following Linux records supersede the then-deferred
WSL statement. Startup smoke loaded the current AppData profile
and all 12 declarations in the selected installation report without launching an
EDA program. The full ToolProviders smoke passed 98 assertions, including first
run no-pin JSON creation, subsequent profile reuse, missing/stale report, missing
path, mismatched path/version, and GTKWave/Yosys runtime JSON validation. The
profile and installation report are the only supported startup JSON sources;
launch arguments, environment, hooks, and execution ceilings remain code-pinned.

The clean `eng/build-winui.ps1` gate first exposed a checker defect: the NuGet
package is named `Microsoft.UI.Reactor`, while its actual shipped file/CLR
identity are `Reactor.dll` / `Reactor`. The checker and EXT00 record now use the
observed assembly name. Core + EXT00 passed (27 policy assertions); WinUI clean
Release x64 compilation and static PE/managed-identity checks then passed with
apphost SHA-256 `D23684A42553E9B3CC0087FB543187A926FCD3420EDCE7DDB896356024CD2E74`
and Reactor SHA-256 `FCD6D1D59352F9ED2CAAB9AB793FE3E5D4DD36E2C42B424B03C12E51C99E2E34`.
The build reported 11 warnings; interactive GUI and EDA launches were not part of
this gate. Bindings Explorer smoke with the local producer example passed while
remaining unqualified. EXT04 managed IPC negatives passed; native bridge execution
was not repeated in this Windows-only checkpoint.

### WSL slang-server research checkpoint (2026-11-13)

The official slang-server Linux x64 v0.3.1 release archive was downloaded into
the main ExTool research package folder and its SHA-256 matched the release API;
the extracted binary reported 0.3.1+. The new WSL probe started the actual LSP
server only inside bubblewrap and resolved a definition across two staged SV
files. Corrected tool-level controls put a macro only in the outside target and
tested absolute and relative parent-traversal symlinks: host LSP controls had no
severity-1 errors; bubblewrap Slang reported `outside.svh` and
`parent-outside.svh` as missing, with consequent unknown macros. A second
synthetic workspace config pointed indexing to an outside-only module and
declared a build command that writes a marker. Host indexing found the module;
bubblewrap indexing did not, and neither LSP startup nor workspace-symbol query
ran the command (host and sandbox marker-write positive controls passed). These
are one-build, one-path observations, not general qualification; explicit build
selection, config inheritance/env expansion, other aliases, interop, cancellation,
and hostile process trees remain open. LSP serverInfo returned version `0.3.1+`
with a trailing LF, not the Windows pin `0.3.1+2ad996f`; it advertised 24
execute commands that the probe did not call. Windows source sessions remain
blocked. ToolProviders smoke was rerun: 98 assertions
passed, including first-run no-pin JSON creation, reuse, missing/stale report,
missing/mismatched pins and GTKWave/Yosys runtime JSON. Studio's startup contract
still loads the local tool profile plus installation report; it does not load
arbitrary project JSON or expose per-tool argv/hooks. This is deliberate for
launch safety but remains a gap against a broader “all external tool settings”
configuration requirement and needs a typed, bounded settings design.

WSL containment follow-up: the generic bubblewrap probe now verifies one real
Windows interop route. Host WSL successfully launched `cmd.exe /c exit 0` and
exposed its interop socket; inside bwrap, the socket/env, WSLInterop binfmt
entry, `/init`, `/mnt/wsl`, `/run/WSL`, Windows executable path and Windows PATH
were absent, and the same absolute executable attempt failed with
`FileNotFoundError:2`. Filesystem/network and detached-child controls also
passed. This covers only this route and mount layout; it is not complete WSL
interop, child-tree, startup-cancel or broker qualification. See the WSL probe
README and EXT01 notes; the source gate remains **BLOCKED**.

A further process-tree control used the same host-positive double-fork daemon
inside and outside the namespace: the grandchild called `setsid`, ignored
SIGHUP, closed stdio and wrote a start marker. The host daemon later wrote its
delayed marker; the sandbox daemon did not write after PID namespace exit in
the 1.5-second observation. This covers one common daemonization pattern, not
all descendants, cancellation races or forced-host cleanup; the source gate
remains **BLOCKED**.

Finally, `wsl_slang_cancel_probe.py` started the real research slang-server with
12,000 synthetic SV files and waited for its active workspace-indexing log.
The host process tree confirmed `/slang-server` was running when SIGTERM was
sent to bubblewrap. Bubblewrap exited `-15` and all visible descendants were
gone/zombie within three seconds. This is one cancellation-at-indexing result
for WSL only; production Studio/AppContainer cancellation and race coverage
remain open, so ST-EXT-01 remains **BLOCKED**.

The clean `pwsh -NoProfile -ExecutionPolicy Bypass -File eng/build-winui.ps1`
then passed exact .NET SDK 11.0.100, Core/EXT00 (27 policy assertions), Release
WinUI x64 compilation, and static PE32+ GUI apphost + Reactor identity checks;
the WinUI compile had 0 errors and 10 warnings. Apphost SHA-256 was
`D23684A42553E9B3CC0087FB543187A926FCD3420EDCE7DDB896356024CD2E74` and
Reactor SHA-256 was
`FCD6D1D59352F9ED2CAAB9AB793FE3E5D4DD36E2C42B424B03C12E51C99E2E34`.
Attended GUI startup and optional EDA invocation were not run.

### Attended startup and profile completion (2026-11-13)

Fresh Release WinUI was started on the existing read-only project. The Tool
inventory showed the AppData profile path, the primary ExTool installation
report path, five local executable pins, twelve installation declarations and
the explicit “no launch permission” state. GTKWave/Yosys values were then read
from those startup props in their panels: GTKWave path, SHA-256, expected
version and library directory were prefilled; checking the runtime matched the
profile's identity and all 244 direct DLLs. Yosys path/library directory were
prefilled and **Check installation identity** matched the executable plus all
eight fixed DLL pins, reporting Windows x64 PE while leaving version NotRun
and source execution Blocked. This is the UI path only; GTKWave was not opened
in this check and the project remains structurally unqualified.

That pass exposed a missing setting: the Yosys expected-version field was not
loaded from JSON. The typed `yosysRuntime.expectedVersion` profile field now
prefills it; the local generator writes `0.70+368` for this primary suite and
supports `-YosysVersion` overrides. The per-user AppData profile was regenerated
from the main ExTool installation, then a fresh WinUI launch showed `0.70+368`
in the Yosys panel. ToolProviders smoke passed 100 assertions, including an
old-runtime-profile negative case that confirms missing Yosys version requests
setup guidance. Startup/profile
validation matched real GTKWave/Yosys executable and runtime hashes, and the
Release x64 build passed with zero errors and ten existing warnings. The UI
check did not launch either tool. Arbitrary project JSON, free-form argv and
hooks still do not load or execute; the profile only exposes bounded typed
identity/runtime pins. Historical statements above about no attended GUI run
describe the earlier build gate, and are superseded by this observation.

### WSL Slang user-config inheritance probe (2026-11-13)

The real v0.3.1+ Linux research server now has a separate host-positive
`$HOME/.slang/server.json` index-root test. With the workspace config removed,
the host returned an outside-only module; bubblewrap with `HOME=/tmp` and the
outer home unmounted returned no result. A separate host-positive
`.slang/local/server.json` index was also returned on the host but hidden by
bubblewrap, whose logs confirmed the local config was loaded. This confirms
those WSL config routes were hidden by the tested mount/environment setup. An
`env` plus `${VAR}` configuration variant failed
its host-positive index control, despite the server logging the user config;
that behavior is inconclusive for this binary and not counted as sandbox
denial. See [EXT01](../implementation/EXT01_Lsp.md#wsl-inherited-config-boundary-follow-up-2026-11-13)
and the [probe README](../../tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/README.md).
The probe passed with the new case, but this remains one WSL binary and HOME
route, not Windows/Studio containment. Source execution stays **BLOCKED**;
variable expansion, other aliases and boundary races remain open.

### Typed machine-local execution limits (2026-11-13)

The profile schema now accepts a strict `executionLimits` object for the
currently supported IDs (`gtkwave`, `slang-server`, `verible`, `yosys`). Each
entry has only duration, per-stream output, input, and artifact byte ceilings;
duplicate/unknown fields, unknown IDs, malformed values and values above host
hard ceilings are rejected. First-run JSON and `New-ExternalToolProfile.ps1`
write defaults, while the example profile documents the shape. Older profiles
receive the full typed default limit map in the startup snapshot; sparse
profiles merge their overrides onto those defaults.

`ApprovedToolBridge` can enforce these values by taking the minimum of the
machine-local ceiling and compiled action cap, and includes the effective caps
in invocation identity. Smoke verified tighter timeout/output/input bounds,
refusal above the host ceiling and typed JSON parsing; ToolProviders smoke
passed 103 assertions, including the internal `verible-format` ID alias, and
WinUI Debug Rebuild passed with ten existing analyzer/nullable warnings. The
PowerShell script parsed and the example JSON parsed. WinUI now passes the
startup snapshot through GTKWave, Slang, Verible lint/format and both Yosys
adapter call paths into the shared bridge. This verifies wiring and the bridge
contract but not interactive invocation of each tool; no EDA executables were
launched in this checkpoint. Slang/Yosys source execution remains separately
blocked by the outstanding sandbox boundary qualification.

Follow-up verification of the current per-user profile loaded all four
execution-limit entries together with the GTKWave/Yosys runtime pins and all
12 installation declarations; startup reports no setup problem. The
`--validate-startup` console assertion now checks that full configuration
snapshot explicitly.

### Slang config variable expansion remains unqualified (2026-11-13)

Reran the Slang LSP containment probe against research server SHA
`134f4d0b495bb271bf701b109346ee0b28a348da4388cc408e0b85c191b66459`. Multi-file
definition and host-positive absolute, parent-traversal, and D: DrvFs include
controls passed; bwrap returned the expected missing-file diagnostics for the
outside includes. The probe now tests all three documented inherited-variable
forms in `.slang/local/server.json`. None produced the required host-positive
index on this 0.3.1 binary. The earlier config-level `env` + `${VAR}` case also
failed its host control. No sandbox denial is inferred; this is a version/config
compatibility gap, and config expansion remains open. The [current upstream
configuration docs](https://hudson-trading.github.io/slang-server/start/config/)
describe these forms, but the pinned Windows version and
research Linux version differ. This is still one Linux build, not production
Studio/AppContainer proof; Slang source sessions remain **BLOCKED**.

### WSL read-only stage is mutable by its host owner (2026-11-13)

Added a synchronized WSL/bubblewrap probe which starts a guest reader on a
read-only staged HDL tree, waits until the guest is live, mutates the source
from the host, then lets the guest read it. Result: sandbox writes are denied,
host writes are allowed, and the guest reads the host's changed bytes. Thus the
read-only mount protects against guest writes but does not freeze the stage
against concurrent host mutation. This is a general WSL/bwrap control, not a
test of Studio's Windows AppContainer ACLs or broker. It reinforces the need to
qualify same-user stage writers and copy/open TOCTOU behavior independently;
Slang/Yosys source execution remains **BLOCKED**.

Refresh verification also reran the generic bwrap interop/network/alias and
double-fork child probe (expected denials), the real Slang 0.3.1 cancellation
barrier during 12,000-file indexing (SIGTERM left zero live descendants), and
Yosys 0.52 multi-file plus absolute, parent-traversal, and D: DrvFs include
controls (host positives, bwrap denials). These confirm their current Linux
research cases only; no finding qualifies the Studio Windows broker.

On Windows, reran the real pinned Yosys AppContainer refusal harness against
the current installation and all eight runtime DLLs (aggregate identity
`5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`). The
approved source action, script/plugin/Tcl/Python/inline-hook injection, changed
and missing DLL, wrong PE/name, and cancellation checks all passed their
expected refusal outcomes. The real pinned Slang blocked-entry harness also
confirmed persistent and direct one-use-approved sessions stop before server
execution. These are fail-closed regressions, not qualification of AppContainer
filesystem isolation or source execution.

### WSL DrvFs include aliases (2026-11-13)

With Ubuntu 26.04 / WSL2, `/mnt/d` was confirmed as a separate writable 9p
DrvFs mount. The Slang 0.3.1 LSP probe wrote a macro include on D:, confirmed
that the host parser resolved it through an absolute symlink in the selected
stage, then observed `No such file or directory` for the same include under
bubblewrap. The Yosys 0.52 probe repeated the pattern with matching successful
host parse and an in-boundary `Can't open include file` failure. Existing
multi-file positive controls and the earlier `/tmp` symlink/include negatives
also passed in both probes. Both D: temporary directories were cleaned.

Commands were `wsl -d Ubuntu -- python3 .../wsl_slang_lsp_probe.py` and
`wsl -d Ubuntu -- python3 .../wsl_yosys_include_probe.py`. This adds one DrvFs
volume alias target for two Linux research binaries; it does not establish
Windows Studio AppContainer containment, mount-race safety, other drive/device
aliases, or production readiness. Slang/Yosys remain **BLOCKED**.

### Fresh publish with profile-limited GTKWave handoff (2026-11-13)

Published the current WinUI source to
`%TEMP%\CircuitWeave-Studio-ExternalTools-QA` and attended the fresh app.
Startup showed no external-tools setup dialog; the waveform panel prefilled the
per-user GTKWave executable, SHA-256, library directory and version
`4.0.0-prealpha`. **Check GTKWave runtime** matched the configured 244 direct
DLLs, identity `1B490668ECB6CBE190A0B2EE3011EC8197446C676BB68F7FA8F5111AF10C6954`.

After selecting the P00 `trace.vcd`, Studio preview reported 847,213 bytes and
SHA-256 `A7D3D5CF2B0496A8BDF4E21D89AA33D231E2447D17AA2639C32209E406A95D68`,
then the explicit **Allow once and open GTKWave** action created a GTKWave
window for Studio's temporary `waveform.vcd`. The trace was on-screen after
adding `dut.op1[63:0]`, `dut.op2[63:0]`, and `dut.result[63:0]`; representative
values were visible. The original file SHA was independently re-read and
matched the UI value. The P00 README/producer log identifies this as a
producer-generated candidate AddWord trace (CIRCT candidate, Icarus/VVP,
2,148 Golden oracle vectors); it does not qualify full CPU/RTL equivalence or
formal proof. This attended run verifies current profile loading and handoff;
it does not measure the effective cap values at the process boundary. Nested
GTKWave plugins/system libraries remain outside the hashed runtime identity.

### First-run setup guidance follows the actual app layout (2026-11-13)

Follow-up found that the startup MessageBox used a repository-relative install
command even when Studio was published by itself (for example, from a temporary
QA output directory). Replaced it with setup guidance that searches nearby
parents for both scripts and prints absolute PowerShell commands plus the
profile's actual output path only when those files exist. Standalone publishes
now explain that setup scripts are not bundled. No script is invoked.

ToolProviders smoke passed 105 assertions, including published-layout and
checkout-layout guidance cases. WinUI Debug build passed with zero errors and
six existing warnings. `--validate-startup` loaded the current per-user profile,
all four execution caps, GTKWave/Yosys runtime pins, and 12 installation
declarations with no setup issue and no EDA launch. Release publish succeeded
in a new `%TEMP%\CircuitWeave-Studio-ExternalTools-QA-setup-guidance` directory;
the prior QA output was locked by an open Studio process, so it was left intact.
Interactive testing of the missing-profile MessageBox remains unperformed; this
update fixes command construction and tests both layout branches at helper level.

### EXT08 producer/consumer recheck (2026-11-13)

The fixed Studio v1 consumer fixture passed 19 checks. A fresh `ProducerEmitter`
build against the local producer source completed in `%TEMP%\cw-ext12-artifacts`
(1,571 producer documentation warnings, 0 errors); a new synthetic bundle with
the explicit zero-revision placeholder then passed 20 Studio consumer checks.
The producer tree was not modified. This advances the local compatibility lane
only; producer revision identity, upstream CI, real producer-owned design
provenance and hardware verification remain unqualified.


### WSL refresh after host reboot (2026-11-13)

After virtualization activation and reboot, reran the generic bubblewrap,
stage-mutation, Slang LSP, Slang indexing-cancellation and Yosys include
research probes from `tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe`.
Ubuntu WSL2 reported kernel 6.18.58.1, bubblewrap 0.11.1, Python 3.14.4 and
Yosys 0.52. The host-positive / sandbox-negative alias, filesystem, network,
interop and include controls repeated their expected results; cancellation
again left zero live descendants after observed indexing of 12,000 files.
Slang configuration-variable expansion still failed its host-positive control,
so no sandbox denial is inferred. The host can still mutate a file visible via
a guest read-only bind. These are Linux research observations only; Windows
Studio/AppContainer source execution remains **BLOCKED**.

EXT07 local reader verification also passed: 40 IP catalog candidate tests and
the BindingsExplorer smoke against both primary ExTool PULP `.core` files.
They remain unqualified source examples; no tool execution, dependency
resolution, producer publication, or RTL qualification is implied.

The same post-reboot checkpoint revalidated Studio startup configuration with
`dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj --artifacts-path %TEMP%\\cw-startup-after-reboot -- --validate-startup`: profile `external-tools.local.json`, all execution limits, GTKWave runtime pins and 12 installation declarations loaded; no EDA executable launched. The smoke build reported two existing nullable warnings in `SessionBoundViewerControl.cs`.

EXT06 refresh after reboot: the current formal reader executable suite passed
all 58 fixture/capture cases in `%TEMP%\cw-ext06-formal-audit`; it launched no
EDA program. Studio continues to classify raw PASS as unqualified without
independent scope anchors. The shared BindingsExplorer nullable warning was
removed by marking its always-throwing refusal helper `[DoesNotReturn]`; the
producer IP-binding example reader smoke and EXT06 suite both rebuilt cleanly.

Startup command-guidance regression: the setup message now has explicit smoke
assertions for syntactically single-quoted absolute PowerShell script paths and
apostrophe escaping in the output profile path. ToolProviders smoke passed 106
assertions after the helper rename clarifying that it escapes the contents of a
single-quoted PowerShell value; no installer or EDA binary ran.

Tooling build follow-up: Studio x64 Debug `Rebuild` to `%TEMP%\\cw-winui-startup-guidance` succeeded with 0 errors. Explicit `string[]` targets in the SystemRDL and WaveCrux monitor registrations removed both CsWinRT1032 trimming/AOT warnings; warning count fell from 9 to 7. ToolProviders smoke passed 106 assertions, including exact PowerShell command quoting and apostrophe escaping. The existing per-user profile was not moved; first-run scaffold and setup-state behavior are verified by isolated loader smoke, while the actual missing-profile WinUI MessageBox remains unverified interactively.

### Repeat verification after WSL availability confirmation (2026-11-13)

Ubuntu WSL2 was confirmed Running. From the Windows checkout, the generic
bubblewrap boundary probe again passed its host-positive and sandbox-negative
controls: UID 65534, zero effective capabilities, read-only stage, hidden
outside aliases/config, blocked loopback and Windows interop, and no delayed
marker from the tested double-fork descendant after namespace exit. The real
Slang v0.3.1 probe again completed multi-file definition lookup and observed
denials for absolute, parent-traversal and D: DrvFs include aliases; the real
12,000-file indexing cancellation probe again observed SIGTERM and zero live
descendants. The Yosys 0.52 probe again parsed the staged hierarchy and denied
the same three outside include paths. The Slang environment-expansion spellings
did not pass their host-positive controls, so those sandbox cases remain
**NOT RUN**. These are repeatable WSL research results and still do not qualify
Studio's Windows source-session broker; ST-EXT-01/02 remain **BLOCKED**.

From a fresh `%TEMP%` artifacts directory, the EXT06 executable suite passed
58 reader/capture cases; no formal engine ran. The ToolProviders
`--validate-startup` check loaded the current per-user profile, all execution
limits, GTKWave runtime pins and 12 declarations from the primary
`CircuitWeave ExTool\\installation-report.json`, with no EDA launch. Its build
reported two existing nullable warnings in
`SessionBoundViewerControl.cs`. The actual missing-profile WinUI message is
still not interactively verified. A separate `--validate-profile` run also
matched the current GTKWave executable and DLL snapshot plus Yosys executable
and eight fixed DLL pins; the configured Yosys expected version loaded as
`0.70+368`. Neither validation launched either program. Setup remains explicit:
the app does not run download/install scripts automatically.

The full ToolProviders smoke was rerun from a fresh `%TEMP%` artifacts path and
passed all 106 assertions, including first-run no-pin scaffold creation and
reuse, setup guidance for published/checkout layouts, missing report, missing
binary identity, stale path/version and typed execution-limit defaults. Its
runner reports one symlink scenario as skipped because the host did not support
creating that test symlink; that case is not counted as passed. No EDA program
ran. The two pre-existing nullable warnings remain in
`SessionBoundViewerControl.cs`.

EXT02 parser hardening (2026-11-13): an escaped lone UTF-16 surrogate in Yosys
JSON previously escaped the reader's controlled refusal because
`JsonDocument.Parse` accepted the bytes while `GetString()` threw
`InvalidOperationException`. The reader now normalizes this malformed string
to `UnsupportedYosysNetlistException`; the EXT02 smoke passed direct-reader and
handoff refusal regressions. The x64 WinUI compile/static PE check also passed
with zero errors and seven existing warnings. Yosys source execution remains
**BLOCKED** by the independently observed include escape; no EDA action was
enabled or run.

### WSL inherited-handle launch-contract check (2026-11-13)

The generic bubblewrap probe now uses a host-positive outside-file descriptor.
Python's default `close_fds` control denied guest access through
`/proc/self/fd/N`; deliberately forwarding the same descriptor with `pass_fds`
made it readable inside the sandbox despite the outside path being hidden.
This is expected when a caller explicitly passes a handle, and it adds a
concrete future-broker requirement to close unapproved descriptors before
launch. The check passed its expected contrast, but it does not qualify the
Studio Windows/AppContainer process launcher. Source sessions remain
**BLOCKED**.

The Windows AppContainer shared one-shot path was exercised directly through
`WindowsPinnedToolAppContainer` and `RunOneShotAsync` with the native test
fixture. A host control detected an inheritable event through
`GetHandleInformation`; inside AppContainer, probes for two host event handles
reached the query marker and terminated with `STATUS_INVALID_HANDLE`, and the
parent confirmed neither event was signalled. The runner allowlists exactly
three stdio pipe handles. This covers two unrelated handles and the shared
one-shot launcher on this host, not all process types or Slang's persistent
duplex startup. No EDA tool ran; source-session execution remains blocked for
the independent include escape.

The startup JSON checks were also rerun after Temp cleanup with .NET SDK
11.0.100: ToolProviders smoke passed **106 assertions**, including first-run
no-pin profile creation, subsequent reuse, path/version/hash mismatch refusal,
typed GTKWave/Yosys runtime settings, all four machine-local execution-limit
entries, and setup guidance. `--validate-startup` loaded the active per-user
profile and all **12** installation declarations with no problem and launched
no EDA process. The smoke build reported two existing nullable warnings in
`SessionBoundViewerControl.cs`. The real missing-profile WinUI MessageBox was
not exercised in this checkpoint.

The AppContainer handle test was rebuilt and rerun on Windows x64 using MSVC
14.44 and Windows SDK 10.0.26100.0. The native host fixture passed inheritable
and non-inheritable controls plus the explicit handle-list contrast. The EXT01
scripted suite passed, then its explicit `--handle-list-appcontainer` mode
launched the fixture through the shared one-shot AppContainer runner and
observed `STATUS_INVALID_HANDLE` for each of two unrelated inheritable event
handles; both remained unsignalled. Four existing CA1416 analyzer warnings
were reported. This does not qualify the Slang persistent session path or
remove the source-execution block.

### EXT04 real GHW/VCD paired read (2026-11-13)

WSL Ubuntu installed distro GHDL 5.0.1 and generated GHW plus VCD from the same
small VHDL simulation. The pinned wellen 0.25.6 bridge returned identical
bounded transitions for two clock names and a four-state vector (12 transitions,
1 fs); stale digest, unknown signal and transition-budget negatives were
refused. A new `ghw_vcd_parity_probe.py` records the reproduction. This closes
the initial real-GHW parser smoke gap only. The parser is the same for both
representations, so this is not independent cross-tool fidelity proof or RTL
verification; Windows packaging, production executor/sandbox and Studio
provider integration stay open. The WSL Rust suite passed 7/7.

### Interactive first-run startup verification (2026-11-13)

On the freshly built WinUI Release x64 app, temporarily hid both existing
`external-tools.local.json` candidates (AppData and checkout config), each
backed up and later restored byte-for-byte by SHA-256. Studio created a new
AppData scaffold referencing the primary `CircuitWeave ExTool` installation
report, with zero executable pins and typed limits for `gtkwave`,
`slang-server`, `verible`, and `yosys`. The captured Windows MessageBox showed
the profile path, explicit `Install-ExternalTools.ps1 -Profile core -Install`
and `New-ExternalToolProfile.ps1 -OutputPath ...` commands, said that Studio
would not run those scripts automatically, and offered to open Tool inventory.
Choosing Yes opened the inventory panel; it showed the new no-pin profile and
the actual 12 installation declarations, with no EDA launch. The generated
scaffold was preserved in Temp for inspection; the original AppData and
checkout profiles were restored with their pre-test SHA-256 values
`49620C2BE7A6F32639148D1D4502DBB60F1DBD6FD14557F673EE97D67C078E70` and
`94771CFE6A8F5EA0E8A638DB9CEEABAF5DC6EC6975C144EB97B0FB535AA1A241`.
This supersedes earlier historical notes that the actual missing-profile
MessageBox had not yet been checked interactively.

### WSL Yosys plugin boundary probe (2026-11-13)

Ubuntu WSL2 ran a new research-only probe using Yosys 0.52
(`30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`). A
test plugin's constructor wrote a marker in the host positive control. The
same explicit outside-stage `plugin -i` path under bubblewrap exited 1 and
produced no marker in the separately bound output directory. The script and
scope limits are recorded in the EXT01 WSL boundary README and EXT01 notes.
An outside-stage Yosys `.ys` script also loaded that plugin and wrote a host
marker; the same explicit `-s` path under bubblewrap was unavailable and wrote
no marker. These cover explicit paths only and do not prove implicit plugin,
automatic startup configuration, other hook behavior, or Windows/Studio
isolation. Source execution remains **BLOCKED**.

### Windows AppContainer environment and LPAC file probes (2026-11-13)

The shared one-shot AppContainer runner was rechecked with a test fixture that
compares the host environment against a caller-supplied launch environment.
Host-only marker variables and `PATH` were absent in the child; `SystemRoot`
was present; `USERPROFILE`/`APPDATA` equaled the stage, and
`LOCALAPPDATA`/`TEMP`/`TMP` were within it. The two unrelated inheritable handle negatives also passed in the same
EXT01 run. This verifies this launcher's environment and handle-list behavior
for the local fixture only.

A separate native Win32 file probe compared ordinary AppContainer and the
test-only LPAC opt-out. Host and ordinary AppContainer opened a synthetic
outside file whose protected ACL grants All Application Packages read but not
All Restricted Application Packages. LPAC denied that file while still
reading the selected stage. LPAC nevertheless opened `C:\Windows\win.ini`,
whose DACL explicitly grants both package groups. Therefore LPAC narrows one
ambient ACL case but is not a complete filesystem boundary. It remains a
research-only option; Windows source sessions stay **BLOCKED**.

The shared Windows one-shot AppContainer environment probe also passed: host
markers and `PATH` supplied through the launch spec were absent in the child;
`SystemRoot` remained, `USERPROFILE` and `APPDATA` equaled stage, and
`LOCALAPPDATA`, `TEMP` and `TMP` were within stage. The two unlisted handle
probes still failed in the child. This is one fixture
and one-shot launcher only; persistent Slang's environment remains untested.
The evidence is documented in EXT01; the earlier generic `--sandbox-probe`
positive-denial smoke is now explicitly treated as historical and its spelling
only aliases the prelaunch blocked-gate check.

The experimental `Experimental_CreateProcessInSandbox` API was then exercised
with a native file-read fixture and FlatBuffer generated against a pinned
test-only MXC v0.8.0 schema. On Windows build 26100, host controls passed;
unsupported schema version returned Win32 50 and a wrong `SBOX` identifier
returned Win32 13 before child creation. A valid minimal AppContainer spec
created a child. Separate `fs_read_write`-only and `fs_read_only`-only specs
also ran the file fixture. Both configurations still opened `win.ini` and a
synthetic outside path whose DACL explicitly grants
`ALL_APPLICATION_PACKAGES` read access. A no-BFS AppContainer control denied a
protected user-only stage file, and the `fs_read_write`-only and
`fs_read_only`-only runs could each read their selected user-only test file.
These paired controls are consistent with the BFS path grants. A separate
report directory grants AAP Modify solely so the fixture can record Win32
error codes; the outside-file DACL grants the current user FullControl and AAP
read/execute. Host controls read all inputs. This shows that these individual
BFS policies did not override the ambient ACL grants in the outside controls;
it is a concrete negative result, not containment evidence. The initial
`ERROR_INVALID_PARAMETER` was a harness argument-order bug and was corrected
before the successful child runs. The tests cover one path per policy, not
combined policies, aliases, descendant processes, hooks, network or an EDA
executable. Windows source sessions remain **BLOCKED**; full limits and fixture
details are recorded in EXT01.

The Ubuntu WSL2 general bubblewrap boundary and Yosys plugin/script probes
were rerun. Namespace, filesystem, alias, config, interop, loopback and
double-fork cases passed; deliberate `pass_fds` again exposed an outside-stage
descriptor, confirming the launcher must close unapproved descriptors. Yosys
0.52 loaded a synthetic outside-stage plugin and explicit `.ys` hook on the
host, while both were denied under the tested bubblewrap mounts. These are
host-specific research results, not Studio or Windows production
qualification. The ToolProviders smoke passed all 106 assertions, including
first-run no-pin JSON creation, subsequent loading, missing/mismatched pins,
typed GTKWave/Yosys runtime settings and setup guidance; no external EDA
executable was launched.

An interactive Release WinUI rerun then loaded the machine-local 5-pin profile
and 12 inventory declarations, checked GTKWave's pinned executable and 244
direct DLLs, selected the loaded project's `windows-candidate-waveform`, and
matched its VCD hash against the publication manifest. Studio indexed 6
signals/261,703 transitions and read the initial `op1[63:0]` value. The
one-use handoff opened the temporary staged copy in GTKWave; `op1` and `result`
were added to the trace pane. The publication receipt is explicitly
`unattested-candidate` for a finite partial dispatch; GTKWave rendering does
not establish RTL verification. The interactive outcome is detailed in EXT03.

The BFS probe received a write-open differential follow-up: a no-BFS
AppContainer could neither read nor open the selected user-only file for
write; `fs_read_write` could open its selected file for write, while
`fs_read_only` could not. The fixture only requested and closed the
write-capable handle, without changing bytes. Both BFS children still read the
ambient-ACL outside controls, so the source gate remains **BLOCKED**. Full
details are in EXT01.

After the probe update, the EXT01 Release harness rebuilt (four existing
CA1416 platform-annotation warnings) and the complete scripted contract plus
native BFS probe passed; real EDA was not run. ToolProviders smoke passed 106
assertions, including first-run complete JSON scaffold, subsequent profile
loading, stale/missing pins and GTKWave/Yosys typed runtime settings. The
Release WinUI project built with zero warnings and errors.

EXT04 portability advanced on 13 November: a locked WSL Rust 1.90 / MinGW
`x86_64-pc-windows-gnu` build produced an x64 PE with only Windows system DLL
imports. After replacing path reopens with `wellen::simple::read_from_reader`
on the already-pinned handle, Windows Rust tests ran natively **6/6**: the
read-only-share lock blocked new writer/deleter handles, while positive VCD
parse and protocol tests passed. Linux Rust tests remained **7/7**; updated
GHW/VCD parity and Windows .NET VCD IPC/junction checks passed. Current PE
SHA-256: `6C4D7980C8F4A2FBE30E14BB6C682FB1E8D62C221E9DFD9A8FE8E8014FEC3511`.
The artifact remains in Temp, not registered/packaged by Studio. Linux host
writers are not mandatory-locked; Windows ancestor checks are still
path-based; resource confinement, SBOM/licensing and Studio approval
integration remain open. The VCD fallback stays in place.

Повторная проверка 13 ноября: WSL2 bubblewrap снова отказал трем Yosys
outside-stage include формам (обычный абсолютный, parent traversal, D: DrvFs)
и внешним plugin / `.ys` code hooks; host positive controls сработали.
Общий WSL probe подтвердил скрытие томов/interop, закрытие FDs по умолчанию,
отсутствие loopback и завершение одного double-fork потомка при выходе PID
namespace. Явный `pass_fds` контроль намеренно снова прочитал внешний файл:
caller должен не передавать непроверенные дескрипторы. Это только WSL
исследование, не Studio broker; ST-EXT-01/02 source execution остаётся
**BLOCKED**.

Windows AppContainer Job Object повторно проверен: host положительно выделил
128 MiB, тот же запрос отказан при 64 MiB ceiling; нулевой и превышающий
сборочный 2 GiB пределы отказаны до ResumeThread. При проверке найден и
исправлен порядок валидации: ранее неправильный test-only лимит мог оставить
suspended child без созданного Job Object и аварийно провалить cleanup.
EXT01 harness теперь проходит эти сценарии. Downloader report в Studio
содержит 3 успешные загрузки (OSS CAD Suite, CIRCT, slang-server) и ошибку
Verible; 433 файла в `downloaded` включают распакованный suite и старые
артефакты, поэтому сами по себе не являются 433 установками или pins.
Offline downloader validation: `py_compile` и 14 unit tests прошли. Новые
дополнительные инструменты не регистрировались автоматически.

Отдельный cancellation отрицательный сценарий теперь также прошёл: fixture
ожидал 30 секунд, а явная отмена через 500 мс завершила AppContainer Job за
<5 секунд. Это один активный процесс и один путь отмены; гонки старта и
произвольное дерево потомков остаются непроверенными. Тестовая нативная
программа пересобрана в Temp с помощью установленного MSVC 19.44 и Windows
SDK 10.0.26100.0.

Проверка downloader-пакета Slang в этом же checkpoint: WSL2 dry-run выбрал
официальный `slang-server v0.3.1` Linux x64 архив; downloader report пометил
его `upstream_verified=true`, а независимый пересчёт SHA совпал
(`5162701e675e5b2cc8b43eab1b98a2af8bc2081667fc80d07aa971866bc9b867`). После
проверки tar members без ссылок бинарник распакован только в `/tmp`, его SHA
совпал с ранее исследуемым `/var/tmp` бинарником
(`134f4d0b495bb271bf701b109346ee0b28a348da4388cc408e0b85c191b66459`). Запущен
`wsl_slang_lsp_probe.py`: LSP initialize и cross-file definition прошли;
host-positive абсолютный, parent traversal и D: DrvFs include были отказаны
в bubblewrap. Конфигурационный command hook marker остался отсутствующим,
внешний config index не обнаружился; варианты env-expansion, где host
positive отсутствовал, остались NOT RUN/не являются denial evidence. Пакет не
устанавливался, не копировался в Studio и не меняет Windows source gate.

Первый запуск Studio теперь находит соседний downloader, если рядом есть его
скрипт и каталог: MessageBox guidance показывает `-List` и безопасный
`-DryRun -Groups baseline,verification,viewers`. Оно отдельно говорит, что
каталог — только загрузчик, а Studio не исполняет скачанные программы и не
принимает их paths как pins. ToolProviders smoke: 108 assertions; WinUI
Release static build passed (0 errors, 7 warnings), но интерактивный GUI не
запускался.

### Native SBY interoperability (2026-11-13)

The installed OSS CAD Suite SBY 0.70 completed bounded adder runs in Temp:
one PASS at depth 8 and one deliberate assertion FAIL (rc=2) with a VCD
counterexample. Studio's native report reader now handles this real Windows
summary format (which omits `step N`) and run-prefixed Windows witness paths.
The Studio capture harness mapped the failure to its captured VCD using a
synthetic scope. This is parser interoperability only: no producer-owned RTL,
formal property scope, or tool identity contract was present, so the FAIL/PASS
observations remain unqualified and ST-EXT-05 remains partial. EXT06 passed 60
cases plus capture; WinUI Release compiled with zero errors (3 pre-existing
warnings), and interactive UI was not checked.

### WSL indexing cancellation and stage mutation (2026-11-13)

A new WSL research run cancelled real slang-server v0.3.1 while it was indexing
12,000 synthetic files. The host observed the active process and no surviving
sandbox descendants after SIGTERM. A separate barrier probe demonstrated that
an outside host writer can change a source file after the read-only stage bind;
the sandbox subsequently read the changed bytes. This makes the need for an
immutable host-side snapshot explicit. Neither probe integrates the WSL
boundary into Studio; source sessions remain **BLOCKED** pending protected
snapshot semantics and the remaining independent negative scenarios.

### Windows stage TOCTOU probe (2026-11-13)

EXT01 now has an opt-in native same-user writer probe that uses the production
AppContainer ACL helper and common Job Object launch path. On this host the
same-user writer replaced staged HDL text after ACL setup, and the contained
read-only fixture read the replacement. Existing post-session validation can
block results after a mutation, but does not ensure the tool consumed the
pre-session snapshot. This is concrete negative evidence: source sessions
remain **BLOCKED**. Next, the stage needs OS-enforced immutability (or an
immutable snapshot) before child creation, followed by the same negative write
attempt and the remaining outside-include qualification. No EDA source was
executed.

A follow-up candidate check in the same harness held a `FileShare.Read` guard
on the staged file. A fresh host write open failed while the AppContainer
reader still succeeded. This protects one file against newly opened writers
for the guard's lifetime, but directory entry creation, pre-opened writers and
the copied executable/dependency tree remain untested; it is not yet a broker
fix or sufficient to lift the source-session gate.

Downloader package recheck (2026-11-13): `downloaded/download-report.json` lists
three upstream-checksummed downloads: OSS CAD Suite `2026-11-12` (606,025,785 bytes; about 578 MiB), CIRCT `firtool-1.163.0`, and slang-server `v0.3.1`;
Verible is `error` (`WinError 10054`). The existing primary installation report
still points to OSS CAD Suite `2026-11-10`; the newer 11-12 archive is only in
the downloader tree and has not been installed, profiled, or registered by
Studio. The `downloaded` directory also contains older loose suite files and
fixtures; do not treat them as separate tools or pins.

The Windows native probe additionally created `injected-after-acl.sv` as the
same user after the ACL walk; the AppContainer could open the new file. A
per-file `FileShare.Read` candidate blocks replacement of an already-opened
file, but cannot seal mutable directory entries. The observed new-file path
must also be denied before treating any handle-lock approach as a full snapshot.

A test-only OWNER RIGHTS ACL prototype was discarded after cleanup failed under
the medium-integrity host token (`Directory.Delete` returned
`UnauthorizedAccess`). This design cannot be adopted without a tested cleanup
path. One text-only fixture remains at `%TEMP%\cw-stage-race-mbgo22tv.s5g`
and requires an elevated cleanup; no user project or EDA binary is there.

Opening a stage directory handle with `FILE_SHARE_READ` also did not prevent a
same-user host process from creating a new child file on this NTFS host. This
rules out that simple directory-handle strategy as a complete tree seal.

Implementation update (2026-11-13): `WindowsAppContainerReadOnlyTreeLease`
now accepts an exact SHA-256 file manifest and directory manifest, rejects
reparse points, enforces entry/byte bounds, applies read-only ACLs, and holds
read-share file and directory handles. It is wired from pinned workspace
memory through `ApprovedToolExecutor` into the Windows slang broker for both
the source stage and copied executable tree. Native synthetic same-user tests
denied stale SHA, undeclared files, post-seal write/add/delete/DACL/rename; a
barrier rename attempt in the ACL-to-handle window was denied, and aggregate
growth beyond 16 MiB was rejected. Legacy ACL positive controls still demonstrate the original
mutation. The old failed ACL experiment remains historical, separate evidence.
The production runner checks the existing source-execution gate before lease
acquisition, so actual slang-server execution has not exercised this wiring.
This does not resolve the independently observed outside-stage HDL include
access: ST-EXT-01 and Windows source execution remain **BLOCKED** until
identity/path race review and actual pinned-server controls pass. See
`docs/implementation/EXT01_Lsp.md` for details.

Follow-up independent review of the current lease candidate found no concrete
ordinary same-user path-replacement bypass: after directory handles are held,
current paths are rehashed and the exact entry set is checked again. This is a
candidate-level read-only review only; at review time, same-leaf replacement
and mid-directory-lock barriers were still missing. The follow-up below records
those tests and their results. The source gate remains off, so no tool execution
has qualified the candidate.

The missing candidate barriers were added and passed on Windows x64. A
same-leaf `File.Replace` after file pinning was denied; a new file could not be
created in the not-yet-locked sibling directory after the first directory
handle was acquired. The full EXT01 scripted contract plus native lease probe
passed; Yosys EXT02 `--blocked` also passed its leased `-V`, install negatives
and prelaunch source refusal. No HDL or EDA source action ran. This reduces
uncertainty in the Windows lease candidate but leaves the outside-stage ambient
ACL gap, so ST-EXT-01/02 remain **BLOCKED**.

### Downloaded-tools directory inventory and WSL decision (2026-11-13)

The separate `CircuitWeave_External_Tools_Downloader\downloaded` directory was
rechecked after the user identified its broader contents. Its
`download-report.json` contains four catalog results: three downloaded
artifacts (OSS CAD Suite 2026-11-12, CIRCT firtool-1.163.0, slang-server
v0.3.1) and Verible failed with `WinError 10054`. The directory currently has
293 loose Windows `.exe` files, plus archive bundles, source packages, fixtures
and subdirectories. This is download inventory only; it is not an installed
tool registry and none of these files were executed or imported into the
primary installation profile. The primary `installation-report.json` still
declares OSS CAD Suite 2026-11-10. Studio startup loads the per-user external
tool profile and that primary installation report (startup validation found 12
declarations and the configured execution limits/runtime pins); the downloader
report is not a settings file and is not treated as a source of approval or
tool configuration.

An independent read-only WSL broker feasibility review found the present
Ubuntu 26.04/WSL2 plus bubblewrap setup is still research-only. Existing probes
show a mutable host stage can change bytes visible inside the sandbox, and an
intentionally inherited file descriptor can expose an outside file. There is
no Studio-to-WSL approval/cancellation broker, no matching Linux executable
identity in the registry, and startup/shutdown races and full alias coverage
are untested. Therefore this review does not change either source-session gate:
ST-EXT-01 and ST-EXT-02 remain **BLOCKED**. A future broker needs a private
Linux-native snapshot verified against pinned hashes, a fixed argument-vector
launcher, closed inherited descriptors, and bounded cancellation/resource
control, followed by independent negative tests.

### Downloader report in startup inventory (2026-11-14)

Studio startup now also discovers a nearby
`CircuitWeave_External_Tools_Downloader\downloaded\download-report.json` and
loads it as a separate, optional artifact inventory. The bounded reader accepts
the v1 schema, at most 128 entries/1 MiB, and only whitelisted display fields;
it discards signed URLs and free-form error text. Report paths, SHA-256 values,
and `upstream_verified` flags remain untrusted metadata: the reader does not
open artifact paths, rehash files, install packages, create pins, or grant launch
permission. Malformed optional downloader JSON is surfaced in Tool inventory
without blocking the primary local profile or installation report.

The active local startup check loaded 12 primary installation declarations and
four downloader records (three `downloaded`, one Verible `error`) without
launching EDA. ToolProviders smoke passed 111 assertions, including URL/error
redaction, bidi-control refusal and malformed optional report fallback. The
normal WinUI output was locked by a running Studio process, so an isolated
Release build redirected to `%TEMP%` passed with zero errors and 11 total
warnings. Accessibility inspection of the rebuilt
inventory momentarily showed the three artifact cards, but a subsequent capture
returned to Architecture and the screenshot/state pair was inconsistent while
two Studio instances were open. Treat interactive layout verification as
**INCONCLUSIVE**, not passed. The report reader is implemented, but the panel
must be rechecked in a single unambiguous Studio window.

### WSL downloader regression and current artifact inventory (2026-11-14)

After WSL2 became available, the downloader was checked offline from its
mounted Studio checkout: `py_compile`, all 14 `unittest` cases, and
`eda_download.py --platform wsl --list` passed. No network download or EDA
executable was run. The current recursive `downloaded` tree contains 433 files
(293 `.exe`, 16 archive files; about 5.37 GB). These include bundle components,
assets and old/test artifacts, not 433 standalone installations. The report
contains four records (three downloaded archives and one Verible error); Studio
shows only those metadata records and does not auto-pin loose files.

The active Studio startup check also passed with the per-user profile, all 12
installation declarations, runtime and execution-limit settings, and four
downloader records loaded without launching EDA. The install `toolchain-lock.json`
is consumed by bootstrap scripts; it is not a Studio launch profile. The
interactive inventory layout remains **INCONCLUSIVE** as recorded above.

### WSL stage immutability feasibility (2026-11-14)

A focused host-writer probe found that root ownership plus Unix `0444`/`0555`
permissions do not stop this Windows user from overwriting the file through
`\\wsl.localhost`. While the stage file was held by a live read-only bind mount,
the UNC write failed; a bubblewrap child also received `Read-only file system`
on write and read the unchanged test bytes after a delay. This is narrow,
synthetic feasibility evidence only. The project snapshot pipeline, stage
hash-to-pin checks, mount owner/cancellation/crash cleanup, and actual Slang or
Yosys sessions are not implemented or proven. Source sessions remain
**BLOCKED**; see [EXT01](../implementation/EXT01_Lsp.md).

The same host-mutation experiment is now a repeatable root-only WSL probe at
`tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_readonly_mount_probe.py`.
It passed with a writable Windows positive control, denied a concurrent host
write through UNC, denied the sandbox write, verified unchanged bytes, and
cleaned its temporary mount/tree. This improves repeatability; it does not
qualify snapshot intake, mount teardown on crash, or the Studio broker.

The rebuilt WinUI inventory was also rechecked in the unique Release window.
Its screenshot and accessibility tree showed all four report records, including
the Verible error row; scrolling exposed the remaining row and the local pins
with “no launch permission”. This supersedes the earlier **INCONCLUSIVE** GUI
capture recorded above. No external executable was launched.

