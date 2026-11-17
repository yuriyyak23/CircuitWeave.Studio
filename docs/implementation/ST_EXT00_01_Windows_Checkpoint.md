# ST-EXT-00/01 — локальная проверка Windows, 12 ноября 2026

> **Historical checkpoint:** the session availability claims below describe an
> earlier implementation. Slang and Yosys source execution are now **Blocked**
> after a pinned-tool outside-read counterexample. See the [current checkpoint](ST_EXT_Current_Checkpoint_2026-11-14.md)
> and [independent review](ST_EXT01_02_Independent_Review_2026-11-14.md).

**MLIR artifact preview:** the SystemVerilog workspace tab now also displays up
to eight explicitly published `Mlir` artifacts from the loader's private,
integrity-checked copies. Each shows its path, observed SHA-256, size and
whether the manifest declared a digest. Text above 1,000,000 bytes or invalid
UTF-8 is not displayed; the existing workspace remains available. Output is
candidate text only, with no CIRCT invocation, inferred transformation mapping
or verification authority. The S03 smoke passed a synthetic MLIR fixture,
invalid UTF-8 and a modified-artifact hash refusal; WinUI built. No producer-
published CIRCT MLIR was available for this test. A later explicit test ran the installed Windows `circt-verilog`
`--import-only` outside Studio and AppContainer on a temporary two-input AND
fixture; its Moore MLIR was copied into a synthetic published bundle and the
S03 loader returned its exact UTF-8 bytes and SHA-256
`C7272AF5CFAB6DEA649611D58B87CA5367B2A3156A116C8A0F56078753DFC4C4`.
This is a local import smoke, not a producer publication, Studio-launched CIRCT
or RTL equivalence test. Reproduce the loader check with `dotnet run --project
tests/CircuitWeave.Studio.WorkspaceReload.Smoke -- --mlir-file <local-file>`.
In a Windows UI check, a temporary copy of a Studio project explicitly listed
that CIRCT output; the SystemVerilog tab showed the Moore text, artifact hash
and candidate/integrity labels. After modifying the temporary MLIR, Refresh
reported `Artifact SHA-256 mismatch` and retained the previously captured
view. The temporary project is not a producer publication, and the retained
view is not a current-file guarantee.
The workbench now places a previous-snapshot warning above workspace content
while a reload is pending and after refusal or cancellation. A successful load
clears that warning; an unavailable watcher has a separate warning. In a
Windows UI check, changing the temporary MLIR and pressing Refresh displayed
the warning and SHA mismatch; restoring its bytes and refreshing removed the
warning. Cancellation and watcher-failure warning paths were not exercised
interactively. File monitoring remains best effort.
One earlier S03 run encountered Windows access denied during its
existing burst of manifest replacements; a subsequent run passed.

Панели Yosys и GTKWave предлагают явное действие для подстановки соседнего
`lib` по выбранному `bin/yosys.exe` или `bin/gtkwave.exe`. Это только подсказка
по структуре каталогов: она не читает файлы, не подтверждает совместимость и
не разрешает запуск; последующая проверка состава runtime остаётся обязательной.
Тесты path-only подсказки и чтение реального installation report прошли;
кнопки интерактивно не проверялись.

Проверена локальная копия Studio без каталога Git. Исторические идентификаторы CI относятся к прежним ревизиям. Для этой копии подтверждены локальные сборки и проверки ниже.

**Дополнение:** после исходной инвентаризации реализован однократный многофайловый сеанс slang-server в Windows AppContainer. Актуальные настройка, границы и результаты реальной проверки приведены в [EXT01_Lsp.md](EXT01_Lsp.md#ext01--bounded-slang-server-lsp-projection); упоминания ниже о будущем duplex относятся к состоянию до этого дополнения. Постоянный сеанс редактирования и полная доставка диагностики остаются открытыми.

**CIRCT follow-up:** locally installed Windows `circt-verilog.exe` reports
`CIRCT firtool-1.163.0`, slang `11.0.0+0` and has SHA-256
`3F424850D1B5B752C2C5A16AB66A84EFBDF4F05E809760DC342CC48334020EEB`.
Outside Studio and AppContainer, an explicit temporary `--parse-only` test
accepted a trivial valid file and reported a syntax error for an invalid file.
In an experimental AppContainer setup, the version invocation instead exited
nonzero with a permission-denied message naming the private executable copy.
Its cause was not determined; the experimental adapter was removed and no
CIRCT action was registered in Studio. This is not a CIRCT backend run or a
proof of RTL. The local producer's scalar candidate emitter has a different
Linux-only release/hash requirement; see [producer-side notes](../roadmap/CIRCUITWEAVE_COMPILER_TODO.md).

**FuseSoC runtime follow-up:** the primary development venv reports Python
3.15.2, installed `fusesoc` 2.4.7 and `simplesat` 0.9.2 via package metadata,
but an explicit `fusesoc.exe --version` invocation failed before the CLI
started: `simplesat.constraints.parser` raised `ValueError: Cannot use
capturing groups in re.Scanner`. Package installation metadata is therefore
not evidence that the CLI works. The separately installed OSS CAD Suite Python
3.11.6 was tested read-only with the venv site-packages and bytecode writing
disabled; it failed to import `pydantic_core`, so it is not a compatible
drop-in for that venv. Neither interpreter, venv nor installed package was
modified. An independently provisioned, reviewed compatible environment and
dependency lock are needed before any producer-side tool workflow is claimed.

## Установка и состояние адаптеров

Пути в таблице относительны к основной папке **CircuitWeave ExTool**. `suite/bin` означает `packages/oss-cad-suite-2026-11-10/oss-cad-suite/bin`. Для четырёх архивов SHA-256 совпал с отчётом установки и Windows x64 pins из `toolchain-lock.json`. Git HEAD всех семи исходных деревьев совпал с отчётом. В `final` есть второй комплект с отдельным отчётом. Пробы выполнены для корневой установки.

| Инструмент и версия | Путь и состояние | Studio, roadmap и следующий шаг |
|---|---|---|
| OSS CAD Suite 2026-11-10, Yosys 0.70+368 (7cf88aca6) | `suite/bin/yosys.exe`, бинарник. Без suite DLL запуск завершился `0xC0000135`; с каталогами `bin` и `lib` в окружении отдельной локальной пробы версия получена | `YosysNetlistInspector`, `BoundedYosysSchematicHandoff`, ST-EXT-02/P5. Проверить контролируемое разрешение DLL и минимальный JSON netlist |
| slang 12.1.0+42710c788 | `suite/bin/slang.exe`, бинарник. Для версии потребовалось то же окружение | ST-EXT-01/P5, отдельный CLI-кандидат для семантической диагностики |
| slang-server 0.3.1+2ad996f | `packages/slang-server-v0.3.1/slang-server.exe`, бинарник, версия получена | Однократные многофайловые definition/reference и наблюдавшаяся во время запроса диагностика доступны через одобренный изолированный duplex. ST-EXT-01 остаётся открыт для постоянных сеансов и полной диагностики |
| Verible v0.0-4298-g085eef05 | `packages/verible-v0.0-4298-g085eef05/verible-v0.0-4298-g085eef05-win64/verible-verilog-lint.exe`, бинарник, версия и lint проверены | `VeribleLint` → `ApprovedToolBridge` → `VeribleImportedDiagnostics` → WinUI. Однофайловая часть ST-EXT-01/P5 |
| CIRCT firtool-1.163.0, LLVM 24.0.0git | `packages/circt-firtool-1.163.0/firtool-1.163.0/bin/circt-opt.exe`, бинарник, версия получена | P5/ST-EXT-08. Производство RTL и provenance принадлежат CircuitWeave |
| GTKWave 4.0.0-prealpha (e40ba79) | `suite/bin/gtkwave.exe`, бинарник с suite DLL. Версия получена, GLib предупредил об отсутствии session D-Bus | Handoff в `WaveformViewers`, ST-EXT-03/P6. Проверить отдельный запуск на реальном VCD/FST |
| Surfer, Graphviz, netlistsvg | Готовые бинарники/CLI в проверенном комплекте отсутствуют | Surfer handoff и `PinnedGraphvizLayoutProvider` уже есть. ST-EXT-02/03, отдельные установки и pins |
| SBY, EQY, MCY | `suite/bin/{sby,eqy,mcy}.exe` и Python launcher scripts. Версии не получены, wrappers напечатали `failed to create process.` даже с `bin/lib` и вернули 0 | `NativeFormalReportReader` в EvidenceExplorer, ST-EXT-05/P7. Проверить Python wrappers и формат реальных producer proof bundles |
| Icarus Verilog 14.0 devel (bd5af2914), Verilator 5.055 devel (9040f8666) | `suite/bin/iverilog.exe`, `suite/bin/verilator_bin.exe`, бинарники. Получены версии, для Verilator потребовались suite DLL | P7/ST-EXT-05/08. Симуляция и квалификация trace принадлежат producer |
| FuseSoC 2.4.7, Edalize 0.6.8, PeakRDL 1.5.0 | Python 3.15.2 x64, `python/eda-venv/Scripts/python.exe`. Версии пакетов прочитаны через `importlib.metadata` | ST-EXT-06. Использовать producer-exported CSR/IP, для выполнения FuseSoC/Edalize нужна отдельная изоляция дочерних процессов |
| PULP common_cells e73baaec, axi d436bd49 | `sources/pulp-common-cells`, `sources/pulp-axi`, исходники | ST-EXT-06. Нужны квалификация IP, lock и контракт producer |
| Bender e8002091 | `sources/bender`, исходники | ST-EXT-06. Отдельная сборка Rust CLI и политика dependency resolution |
| ROHD Schematic a55cd712 | `sources/rohd-schematic-viewer`, исходники Flutter | ST-EXT-02/07. Bounded Yosys JSON уже читается. Для viewer нужны отдельно собранные и проверенные offline assets |
| ROHD Wave 3951b937, WaveCrux 43a8f1a5 | `sources/rohd-wave-viewer`, `sources/wavecrux`, исходники Flutter и Flutter/Rust | ST-EXT-03/07. VCD index и внешний handoff уже работают как отдельные пути. Сравнить на одинаковых traces после установки готовых viewers |
| wellen 2ce18a4e | `sources/wellen`, Rust-исходники | `WellenIpcQueryBackend` и bounded VCD fallback, ST-EXT-04. Нужен совместимый native helper/ABI и parity VCD/FST/GHW |

Workbench уже читает проверенные по SHA/размеру immutable snapshots, строит навигацию графа, показывает RTL с лексическим выделением, индексирует VCD и проецирует candidate evidence. `OfflineWebView2Host` и `SvgSanitizer` существуют отдельно. HybridCPU Compilers владеет компиляцией ПО для ISA, HybridCPU ISE — Golden источником. Текущая локальная публикация AddWord загрузилась как **STRUCTURAL ONLY**. В коде CircuitWeave есть отдельный Golden AddWord candidate workflow, а текущий `CirctBackend` содержит `NotImplementedException` для native integration. Полный C#→HWIR→RTL, transform provenance, независимо подтверждённые traces/proofs и квалифицированный IP export остаются зависимостями ST-EXT-05/06/08 и P2/P5/P7/P8.

## Запуск диагностики

1. Запустите `Run-CircuitWeave-Studio.cmd` и откройте **HDL diagnostics** в верхней панели.
2. Введите абсолютный путь к доверенному `verible-verilog-lint.exe`, ожидаемую версию и SHA-256 **исполняемого файла**. Отчёт установки подсказывает путь. Для проверенной установки версия `v0.0-4298-g085eef05`, SHA-256 EXE `ECC0944BF9E16D5037C8B4A26CC025685092BDB724A8846F35E392B19C874586`. Значение SHA-256 архива используется отдельно при проверке скачанного архива.
3. **Check pin** проверяет наличие файла, локальный путь без reparse points, Windows x64 PE и SHA-256. Версия получает статус NotRun до явного запуска.
4. Введите абсолютный путь к локальному UTF-8 `.sv` (до 1 МиБ) и нажмите **Allow once and run**. Studio проверит версию и выдаст строки, колонки и сообщения Verible, а также SHA-256 проверенных байтов. Для нового запуска требуется новый клик. **Cancel** отменяет активную операцию. Поля хранятся в открытой панели.

Временная копия имеет фиксированное имя `input.sv`. Включён штатный ruleset Verible. Правило имени модуля по имени файла, поиск конфигурации, autofix и fatal exit для обычных lint/syntax findings отключены. Синтаксические сообщения из stdout и замечания по стилю из stderr проходят один строгий парсер. Непредусмотренный формат и превышение лимита блокируют показ. Дедлайн 10 секунд на каждую из двух однократных команд, stdout/stderr до 256 КиБ на поток для lint, итоговый отчёт до 256 КиБ и 500 сообщений. Координаты Verible преобразуются в UTF-16. Из однострочного диапазона показывается его начало. Исходник сверяется с зафиксированными байтами до lint и после него. Показ привязан к SHA результата, автоматической слежки за выбранным отдельно файлом после запуска нет.

Verible выполняет однофайловый syntax/style lint. Проектная препроцессорная конфигурация, многофайловая elaboration и навигация определений остаются частью будущего LSP. Существующий runner закрывает stdin. Для slang-server нужен одобренный duplex в том же tool bridge и изоляция от inherited config, workspace indexing и командных hooks. У WinUI-адаптера Verible граница доверия включает выбранный EXE, его нативные зависимости и локальную установку. Временная папка и ограниченный процесс не обеспечивают OS sandbox. Никакие наблюдения не изменяют статусы candidate/structural-only/NotRun у проекта.

## Проверки

- Windows x64 10.0.26300, .NET SDK 11.0.100, Windows App SDK 2.6.6-experimental, Reactor 0.1.0-preview.17. Core, WinUI и полное решение `CircuitWeave.Studio.slnx` собраны последовательно через `dotnet build`. Три предупреждения Reactor в `WorkbenchContent.cs` были и до правок. Первый параллельный запуск двух сборок столкнулся с общими `deps.json`. Повтор Core отдельно прошёл.
- Историческое наблюдение на момент этого checkpoint: `global.json` задавал `11.0.100-rc.2.26504.105` с `latestPatch`, CLI выбрал установленный 11.0.100, а строгий PowerShell gate сравнивал версии буквально. Это состояние superseded: текущий `global.json` задаёт стабильный SDK `11.0.100` с `rollForward: disable` (проверено 2026-11-14). Исторический `RemoteSigned` отказ относится к скачанному сценарию и не описывает текущую локальную сборку.
- У Windows-решения отсутствовала конфигурация x64 (MSB4126), а `eng/build-winui.ps1` передавал RID на уровне решения (NETSDK1134). Добавлено сопоставление x64, RID берётся из WinExe-проекта. Команды `dotnet restore`, `dotnet clean -c Release` и `dotnet build --no-restore -c Release` для `CircuitWeave.Studio.WinUI.slnx` с `-p:Platform=x64` прошли отдельно от строгого gate. Чистый Release показал три прежних предупреждения Reactor и три предупреждения nullable в Traces/Presentation.
- До исправления EXT00 checker не компилировался из-за `CS1009` в Markdown-строке. После исправления EXT00 прошёл 27 проверок; создание symlink пропущено из-за прав. В прежнем scripted LSP тесте поиск сырого backtick в JSON давал ложный отказ. Тест теперь декодирует фреймы и сравнивает точный текст каждого `didOpen`.
- `dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- <exe> <version> <exe-sha256>` прошёл. Реальный Verible вернул синтаксическую ошибку в позиции `1:34` после Unicode-комментария, замечание по стилю в позиции `1:22` и пустой отчёт для чистого файла. Проверены отказ согласия, отсутствие EXE, относительный путь, неверные SHA/версия, расширение и UTF-8. Таймаут, отмена активного запуска и изменение исходника во время выполнения проверены через подставной runner. Без аргументов тест выполняет только scripted LSP и import fixtures.
- Интерактивно на Windows открыта панель, введены значения, проверен pin и получено сообщение `1:34 Error syntax error at token ";"` с SHA-256 исходника. При смене pin предыдущие сообщения и SHA скрываются. Проверен отказ с неверным SHA.
- Пройдены Core Smoke, ToolProviders, RtlSource, EXT10, GraphLayout, Schematic, VcdIndex, WaveformViewers, EvidenceExplorer, WebContentSecurity и WorkspaceReload. У этих проверок собственные fixture/mock границы. `dotnet run --project tests/CircuitWeave.Studio.EXT12.Interop -- eng/interop-fixtures/fixed-v1` прошёл 15 проверок после замены невалидного hex-значения в исходном тесте. CI, live EXT12 producer lane, Linux/ARM64, release packaging, реальные formal/simulation flows и независимая RTL-верификация в этой проверке не выполнялись.

Следующий приоритет ST-EXT-01 — постоянный многофайловый сеанс с корректной инвалидацией результатов и полной обработкой диагностики; реализация и ограничения однократного duplex описаны в EXT01.

## Installation report in Studio (2026-11-12)

The **Tool inventory** panel accepts an explicitly entered absolute local path
to `installation-report.json`. It displays bounded declared entries, paths,
versions, installation kinds and Python requirements. The file is read without
following links; paths inside the report are displayed only. It does not check
that declared components exist, execute a version command, add providers,
pin executables, or grant permission. Archive hashes in the report are not
executable hashes. Choose and validate each executable separately in the
corresponding tool panel. A report changed after capture requires explicit
re-reading. The reader has file/entry/string bounds and cancellation; duplicate
entries and oversized files are rejected.

The ToolProviders smoke suite passed 54 assertions, including the real root
installation report, source-only Bender, a declared slang-server path, invalid
duplicates, oversized input and cancellation. The inventory panel was built but
not interactively checked in this update.

### Explicit local executable observation (2026-11-12)

The inventory panel offers **Inspect declared program** for a selected report
entry. This explicit read-only operation checks a canonical local path without
links, bounds file size to 512 MiB, reports SHA-256 and whether the file has a
Windows x64 PE header, and supports cancellation. It does not start the program,
check its version, authenticate its publisher, inspect its dependencies or
approve execution. The digest is only a file observation at inspection time;
the provider must repeat its own identity and version checks at launch.

ToolProviders smoke passed 58 assertions with the real slang-server binary,
a malformed PE, a missing file and cancellation. WinUI built with three
existing WorkbenchContent warnings. The new button has not been interactively
verified in this update.

### From inventory to slang configuration (2026-11-12)

After explicitly inspecting the declared `slang-server.exe`, **Use inspected
file for slang-server setup** opens HDL definitions and pre-fills its path and
observed file SHA-256. The expected version remains blank: the user must enter
an independently trusted exact version. Neither transfer nor hashing approves
or launches the server; the existing bridge rechecks the pin and version after
an explicit launch action. SHA-256 only identifies observed bytes and is not
publisher authentication.

This path was checked interactively in Windows against the root installation
report: inventory displayed 12 declared entries, inspection showed the real
x64 PE and digest, and the setup panel received the path and digest while
version stayed empty and state remained NotRun. WinUI built with three existing
WorkbenchContent warnings.

### From inventory to Verible configuration (2026-11-12)

After explicit inspection of the `verible` report entry, **Use inspected file
for Verible setup** transfers the executable path and observed SHA-256 to HDL
diagnostics. It does not transfer the report's claimed version: enter the
trusted exact version separately. The transfer neither grants approval nor
runs the executable; Verible's existing pin, version and one-use execution
checks remain in force. The WinUI project built successfully after closing the
earlier test instance that had locked its apphost. Real installed Verible smoke
covered diagnostics, no consent, missing file, pin/version mismatch, bad input,
cancellation, timeout and stale source. The new transfer button itself was
not interactively checked in this update.

