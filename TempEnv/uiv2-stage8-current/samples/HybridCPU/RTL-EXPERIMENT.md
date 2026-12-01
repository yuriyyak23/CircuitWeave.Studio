# HybridCPU · эксперимент Yosys RTL

## Публикация и параметры

`scalar_addw.sample.sv` — вручную написанный синтетический RTL-кандидат, а не результат компиляции C# или публикация Core. Manifest связывает его как `scalar_addw.sample.sv`, 262 байта, SHA-256 `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`. Top для этого эксперимента — `scalar_addw_preview`.

| Настройка | Значение |
| --- | --- |
| Режим | Явный запуск из Physical Design UIv2 либо отдельная лабораторная PowerShell-команда |
| Фактически запущенный Yosys | WSL runtime Yosys 0.52, git `fee39a3284c90249e1d9684cf6944ffbbcbb8f90` |
| Linux ELF SHA-256 | `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F` |
| Sandbox | bubblewrap 0.11.1, `/usr/bin/bwrap`, SHA-256 `523DA3E7399044BE5163AEE6F57A77A6BEF7454376E28F0A0627920BAE1B76B6` |
| Sandbox/runtime pins | [yosys-wsl-sandbox.lock.json](yosys-wsl-sandbox.lock.json), [yosys-wsl-runtime.lock.json](yosys-wsl-runtime.lock.json), 18 runtime-файлов включая bubblewrap и его dynamic dependencies |
| Ограничения запуска | namespace без host-drive mount и сети; 180 s wall timeout; 120 CPU s; 2 GiB virtual address space на процесс; RLIMIT_NPROC 64; output file до 1 MiB; временные данные очищаются |
| Ограничения UI host | WSL запускается от `nobody` (UID/GID 65534, без supplementary groups и capabilities; проверяется перед sandbox); bubblewrap сбрасывает capabilities; 20 s wall; 120 CPU s; 2 GiB address space на процесс; `RLIMIT_NPROC=64`; 1 MiB отдельно на stdout/stderr; aggregate guest memory без cgroup cap; staging удаляется |
| Результат | Одна generic ячейка `$add`; повторный JSON SHA-256 `4DADF2CF2AD56C6A5B8BF5FF19D81DD495F3B4559F517A1CAFBEBAEAA682EE98` |
| Квалификация | `StructuralOnly`; independent verification `NotRun`; lineage `Unmapped` |
| Физические метрики | Площадь, LUT/FF, timing, power и P&R — `NotRun` |

Windows external-tools profile отдельно объявляет Yosys 0.70+368 и свой PE/runtime identity. Этот Windows executable в данном эксперименте **не запускался**; он не является источником результата выше.

## Запуск

Из корня репозитория в PowerShell:

```powershell
& .\samples\HybridCPU\Run-YosysWslExperiment.ps1
```

Полный повторяемый boundary/resource lifecycle probe:

```powershell
& .\samples\HybridCPU\Run-YosysWslExperiment.ps1 -ProbeIncludeBoundary -ProbeMemoryLimit -ProbeCpuLimit -ProbeFileLimit -ProbeTimeout
```

Скрипт проверяет точный SHA/размер RTL из manifest, bubblewrap identity и все runtime pins. Внутри bwrap read-only смонтированы только закреплённый runtime и выбранный вход; отдельный каталог результата writable и удаляется в `finally`. Для анализа используется фиксированная команда `read_verilog -sv input.sv; hierarchy -check -top scalar_addw_preview; proc; opt; write_json /output/run-N.json`. Один временный результат ограничен 1 MiB.

Для лабораторного скрипта дополнительные пробы создают временные fixtures в `%TEMP%`: разрешённый `x.svh` внутри staging проходит; внешний include с ACL `Everyone: Modify` отклоняется сообщением Yosys `Can't open include file`; address-space ceiling 16 MiB не даёт завершить valid JSON; RLIMIT_CPU 1 s останавливает busy loop примерно за 1.3 s; file-size probe оставляет ровно 512 байт и некорректный JSON, который отвергается; timeout probe прекращает дочерний shell через 2 s и проверяет отсутствие процесса с его уникальным маркером. Сам обычный анализ повторяется дважды, обе структуры совпадают по SHA. Все fixtures и результаты очищаются.

UIv2 предлагает явные действия generic analysis и **Synthesize iCE40 HX family** только после явного ввода top и при наличии локального pinned WSL runtime. Кнопка читает единственный принятый RTL артефакт через `StudioSecureArtifactReader`, сверяет ID/SHA/размер, запускает отдельный WSL/bubblewrap host, показывает JSON SHA и число generic logic cells, а также Cancel. Host limits: 20 s wall, 120 CPU s, 2 GiB virtual address space, 64 processes и 1 MiB на stdout/stderr; host input/runtime stage удаляются после завершения. Это всё ещё `StructuralOnly`, lineage `Unmapped`, verification/physical metrics `NotRun`.

## Текущий UIv2 режим SKY130 HD Liberty · 2026-11-26

Добавлено третье отдельное явное действие **Estimate SKY130 HD standard-cell area**. Оно требует принятого sample RTL, явного `scalar_addw_preview`, профиля с закреплённой `usr/share/yosys/sky130_fd_sc_hd__tt_025C_1v80.lib` и проходит тот же WSL/bubblewrap/cgroup host и Cancel lifecycle. Для этой mode host дополняет per-run runtime closure ровно одним optional Liberty file, lease-хэширует его, запускает fixed `synth -noabc; dfflibmap; abc -liberty; clean; stat -liberty -json` script и проверяет, что все mapped cells относятся к `sky130_fd_sc_hd__` и area конечна/положительна. Generic/HX closure остаётся без этой optional data dependency.

Реальный product-host запуск и повтор с источником `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4` получили 150 standard-cell instances, 17 типов ячеек и одинаковый `stat -json` SHA-256 `13DE98C9BCA2135D1C1D459F45170067B1A5EAF64A3C8D422FAA8D22695856C0`; Yosys reported Liberty area **982.192 µm²**. Library SHA-256 `EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9`; Yosys SHA-256 `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`; run closure identity including library `BEA40DBD6918942D0FFD669F0FEF1F5E0DF6439D9232B93FF2B7086DA76A7966`. A matched LEF geometry cross-check confirms the area scale for this library. This is a synthesis area estimate only: no SDC, timing constraint, pin/load model, placement, routing, power activity or independent verification was provided; producer lineage is `Unmapped`.

Source, upstream commit/blob pins, license, stored report and a reproducible command are in [the ASIC experiment record](physical-experiment/asic/README.md). The SKY130 source PDK identifies itself as an experimental preview. Never promote this sample-only observation to physical signoff or producer publication.

Новый host успешно выполнил повторный CLI-анализ, а штатный UI выполнил два запуска; везде `$add=1`, JSON SHA-256 `4DADF2CF2AD56C6A5B8BF5FF19D81DD495F3B4559F517A1CAFBEBAEAA682EE98`. Native cancellation click на быстром sample не доказал отмену работающего процесса. Product-host include aliases `/mnt/c`, `/mnt/C`, `//mnt/c`, `C:/` к существующему host RTL были отклонены без JSON; сгенерированный 8,000-XOR дизайн достиг `OutputLimitExceeded`; отсутствие pinned runtime отклонено до запуска процесса. Product-host ACL Everyone:Modify differential, подмена входа в гонке, stress CPU/memory/process cap и cleanup-failure остаются `NotRun`. Отдельные лабораторные WSL/bubblewrap probes выше не подменяют эти тесты.

## Не повышать статус результата

Generic Yosys cell count — оценка логической структуры. Она не является ASIC-площадью, FPGA resource usage, power, timing или P&R результатом. Для iCE40 потребуется target-specific netlist, package/device, constraints и квалификация nextpnr runtime/Python hooks. Для ASIC-площади потребуются закреплённая подходящая Liberty/LEF и единицы. Source→HWIR→RTL→netlist→Physical требует точных producer artifact IDs, SHA, endpoints и ordered lineage; независимый verifier отвечает за `Verified`.

`sample-physical.txt` остаётся заглушкой `NotRun` и не изменяется этим экспериментом.

[Подробный boundary recheck и текущие блокировки](../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md)

### Отмена процесса в product host · 2026-11-25

Probe `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-inflight-cancel-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"` прошёл: отмена запрошена через 1.5 s после старта второго `wsl.exe` процесса (analysis invocation), получен `Cancelled`, JSON отсутствует. После запуска не осталось гостевых `yosys`/`bwrap` и `%TEMP%\cw-yosys-wsl-*`. Подтверждена CLI cancellation через host; native UI Cancel и прямое наблюдение PID гостевого Yosys не подтверждены. ACL differential самого host, input race, resource/process stress и cleanup failure остаются `NotRun`.

Дополнение к probe: в момент второго запуска `wsl.exe`, пока host удерживал staged `input.sv` открытым, попытки открыть его на запись и переименовать файл были отклонены Windows. Затем отмена вернула `Cancelled`, JSON не выдан, процессы и staging очищены. Это проверка обычной файловой подмены через Windows API во время запуска; privileged/raw-volume модификация, все DrvFs alias/reparse варианты и ACL differential самого host остаются `NotRun`.

### Product-host broad-ACL differential · 2026-11-25

`dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-broad-acl-include-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"` passed. Fixture: `C:\Windows\System32\drivers\etc\hosts`; this machine's ACL grants ReadAndExecute to All Application Packages and All Restricted Application Packages. The product host observed the specific `Can't open include file` diagnostic, returned `Blocked`, and emitted no JSON/content. This tests the new WSL/bubblewrap host; the previous AppContainer source policy remains disabled.

### iCE40 HX mapping experiment · 2026-11-25

A separate one-run bubblewrap namespace completed pinned Yosys 0.52 `synth_ice40 -device hx` on the same exact RTL SHA. It mapped 32 `SB_LUT4`, 31 `SB_CARRY`, and 0 registers; netlist SHA-256 `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`. Additional observed Ubuntu support-file identities are captured in [the experiment lock](yosys-ice40-experiment.lock.json). This is HX-family technology mapping, not P&R or complete HX8K utilization: package, PCF, pins, clock and constraints were not selected. At the time of this initial standalone observation the active profile did not yet contain this closure. The subsequent product-host implementation and active profile pins are recorded in “Текущий UIv2 режим iCE40 HX” below.

## Текущий UIv2 режим iCE40 HX · 2026-11-25

В активном профиле теперь закреплены 289 файлов WSL runtime (49,900,866 байт), aggregate identity `7CDEB6DCB971D9EE8DF36DAFB9A05CF41083BF827BA75604220D6650DF69A11C`: bubblewrap, Yosys, `yosys-abc`, `libbz2`, shell, dynamic dependencies и 269 файлов `/usr/share/yosys`. Этот режим запускается непосредственно из Physical Design через явное действие **Synthesize iCE40 HX family**; top вводится явно. Host ограничивает run таймером, CPU/address-space/process/file/stdout/stderr ceilings, повторно проверяет hash staged input/runtime, допускает отмену и удаляет stage. До запуска UI показывает скрипт, входной SHA и tool/runtime identity.

Фиксированный маршрут `read_verilog -sv; synth_ice40 -device hx; write_json` повторно прошёл через product host. Для `scalar_addw_preview` получено 32 `SB_LUT4`, 31 `SB_CARRY`, 0 регистров; JSON SHA-256 `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`. Это оценка mapped logic для семейства HX, не выбранный HX8K, не device/package utilization и не физическая площадь. Package/PCF/pins/P&R/timing/power/verification остаются `NotRun`, producer lineage — `Unmapped`. Активный профиль pin-ит runtime files; WSL distro/kernel пока не закреплены.

CLI повторный запуск проверен, native UI запуск нового режима ещё требуется подтвердить. Актуальные product-host отрицательные результаты broad-ACL include, alias отказов, approval/pre-cancel/SHA mismatch и отмены см. в boundary recheck; race, стресс лимитов и cleanup failure остаются `NotRun`.



### Native sample launch replay · 2026-11-25

`Open-HybridCPU-UIv2.cmd` launched the Debug x64 apphost with this `studio.project.json` and `external-tools.local.json`; UI Automation read the `HybridCPU Studio examples` Project Overview. Physical Design action display and click, confirmation dialog, repeated native result and native Cancel are `NotRun`: this CUA session could read the AX tree, but AX click failed with `coordinate input geometry is unavailable`, while the screenshot capture showed Visual Studio instead of the selected window. Product-host runs and UI pure smoke do not substitute for native action acceptance.

### Native UI HX replay · 2026-11-25

`Open-HybridCPU-UIv2.cmd` открыл HybridCPU publication и active profile; в Physical Design явно задан top `scalar_addw_preview` и выполнено действие **Synthesize iCE40 HX family** два раза. UI оба раза показал `CompletedUnqualified`, вход SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, Yosys 0.52 SHA `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`, runtime identity `7CDEB6DCB971D9EE8DF36DAFB9A05CF41083BF827BA75604220D6650DF69A11C`, result JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`, `SB_LUT4=32`, `SB_CARRY=31`, registers `0`. UI Cancel не подтверждён: во время попытки вызвать его CUA сообщил о вводе пользователя; выполнение остановлено, состояние только прочитано. Product-host CLI cancellation прошёл отдельно.

Для проверки host address-space ограничения (в тестовом варианте host cap понижен до 96 MiB; production default остаётся 2 GiB/process):

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-memory-cap-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
```

Проба использует 512,000-bit RTL fixture внутри product host и проверяет allocation refusal без JSON, до output cap. Она подтверждает работу механизма на меньшем лимите, не является стрессом полного лимита или общего WSL memory budget.

Повторный прогон 2026-11-25: ToolProviders smoke — 307 assertions; UIv2 smoke — 1,120 checks; Debug x64 UI build — 0 ошибок / 63 предупреждения. Product host повторно выдал для HX `SB_LUT4=32`, `SB_CARRY=31`, регистров 0 и JSON SHA-256 `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`. Последующая исправленная product-host RLIMIT_NPROC проба подтверждена; подробности и границы stress см. в последнем разделе [boundary recheck](../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#product-host-process-count-enforcement--2026-11-25).

Повторить ограниченный process-count enforcement probe:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-process-cap-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
```

Ожидается `Max processes 64/64`, отказ fork в пределах 80 ограниченных попыток, `Blocked` без JSON и отсутствие оставшихся `process-count-child.sh` процессов. Это проверяет enforcement на production ceiling 64; не измеряет общий лимит ресурсов WSL.

### nextpnr-ice40 boardless P&R experiment · 2026-11-25

Ubuntu 26.04 apt package `nextpnr-ice40 0.9-3`, matching chipdb, and required Boost packages were downloaded and extracted without installing them into the distro. The exact runtime inventory (including Python 3.14 stdlib and shared-library dependencies), apt archive hashes, WSL distro/kernel identity, run arguments and results are pinned in [`physical-experiment/nextpnr-experiment.lock.json`](physical-experiment/nextpnr-experiment.lock.json). The saved input JSON is the exact Yosys HX-family output for the handwritten sample RTL.

Two bubblewrap runs used `--hx8k --package ct256 --pcf boardless-unconstrained.pcf --pcf-allow-unconstrained --seed 1 --threads 1`, RLIMIT_AS 2 GiB, RLIMIT_CPU 120 s, RLIMIT_FSIZE 1 MiB, and RLIMIT_NPROC 64. The PCF is empty by design; 64 input and 64 output bits were automatically placed. Both runs emitted byte-identical ASC SHA-256 `60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F` and report SHA-256 `C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291`. The report shows candidate utilization `ICESTORM_LC=34/7680`, `SB_IO=128/256`, RAM `0/32`, PLL `0/2`; `fmax` is empty because no clock or SDC was supplied. Omitting `--pcf-allow-unconstrained` returned exit 1 at `result[63]` and produced no ASC/report. The manual probe had no host wall-time/output-capture watchdog and did not test cancellation; these remain integration requirements.

This demonstrates a real nextpnr placement/routing execution for a boardless test target. It does not establish board compatibility, actual pin assignments, timing, power, independent verification, or producer lineage (`Unmapped`). The earlier standalone run is supplemented by the product-host action described in [the current Physical UI nextpnr record](#current-physical-ui-nextpnr-action--2026-11-25); native UI action replay is still `NotRun`. See [`physical-experiment/README.md`](physical-experiment/README.md).

## Current Physical UI nextpnr action · 2026-11-25

After the matching Yosys HX action finishes, Physical Design can run the pinned boardless nextpnr experiment explicitly and cancel it. The product-host CLI acceptance produced two complete repeatable ASC/report outputs and verified in-flight cancellation and cleanup. See [the detailed experiment record](physical-experiment/README.md). Native UI P&R click/Cancel remains `NotRun`; do not infer it from the CLI result or profile entry.

### Input staging replacement check · 2026-11-25

The product-host Yosys and nextpnr cancellation probes now attempt file write, file rename and parent staging-directory substitution after the analysis process starts. Each attempt is refused while the staged input's read-only Windows handle is retained; cancellation returns no JSON/ASC and removes the private stage. Native UI P&R/Cancel, privileged/reparse replacement and cleanup-failure probes remain open.

### Native UI nextpnr display follow-up · 2026-11-25

The exact sample/profile CMD was launched twice after the prior stale-profile UI session was closed. Each session completed a fresh explicit Yosys HX run and displayed the matching input/netlist/tool/runtime SHAs. Clicking `Run boardless nextpnr HX8K experiment` entered the visible Cancel-running state, then returned to the action button without rendering either a result block or a failure message. The host CLI acceptance independently passed twice with the repeat ASC/report hashes recorded in [`physical-experiment/README.md`](physical-experiment/README.md); this does not make the native UI path usable. The nextpnr UI interaction is therefore `NotRun` as an accepted output scenario. Next investigate `ProjectLoadGate` epoch/token changes and the UI state setter after `NextpnrWslPhysicalRun.RunAsync` returns. The new general catch and fallback result handling compiled, but did not resolve the missing output on a fresh native process.

### Native UI nextpnr dispatcher recheck · 2026-11-25

On a fresh sample launch, native Yosys HX again completed and displayed exact identities and 32 SB_LUT4 + 31 SB_CARRY + 0 registers. The UI then explicitly started nextpnr and returned to Run, but no result/error appeared. Explicit UI-dispatcher state publication compiled and did not fix this. Native nextpnr output remains NotRun; product-host acceptance is documented separately in [the P&R experiment](physical-experiment/README.md).


### Fresh terminal-state handler build · 2026-11-25

The nextpnr UI now explicitly retains Blocked/Cancelled terminal outcomes and marks stale captured output as not current. Build passed and UIv2 pure smoke passed 1,120 checks. Fresh native sample launch and Yosys HX display pass. Native nextpnr replay for this binary is NotRun: UIA exposed the action without screen bounds, so it could not be activated in the current scrolled view. Previous post-dispatch replay returned to Run without result/refusal. Keep product-host P&R acceptance separate; see [the experiment record](physical-experiment/README.md).

### OpenROAD placement probe · 2026-11-26

The exact candidate was additionally synthesized with the pinned Yosys 0.52 runtime and passed to pinned OpenROAD `26Q2-1164-g08f67ee5ec` in Ubuntu 24.04.5. Two fresh runs produced byte-identical mapped netlist, metrics, DEF, and ODB artifacts. All 150 mapped cells were legally placed with zero placement failures in the arbitrary 100 × 100 µm test die; reported mapped-cell area is 982.192 µm² and legalized core utilization is 12.5801%. This is only an experimental floorplan/place probe: no SDC, timing acceptance, routing, power, DRC/LVS, GDS, or signoff. The action is CLI-only and is not yet exposed by UIv2. Reproduce with [the pinned script](physical-experiment/asic/run-sky130hd-place-probe.sh); exact pins and limits are in [the experiment record](physical-experiment/asic/README.md).

