# HybridCPU preview assets

> Образец содержит отдельные demonstration artifacts. Для открытия используйте [UIv2 launcher](../../README.md#build-and-launch), файл [HybridCPU.cwsolution](HybridCPU.cwsolution) или [studio.project.json](studio.project.json). Локальный sample profile и Stage 8 эксперименты описаны в [матрице инструментов](../../docs/architecture/PROVIDERS.md).

**No source was compiled to RTL to produce these files.** These assets are intentionally synthetic and illustrate only file contracts, graph structure, a synthetic VCD waveform, and panel data. They are not a Golden oracle trace, output of CIRCT, a CPU placement or a verification report.

The importer recognizes `hwir/v0.1` camelCase JSON; it returns `StructuralOnly`, never `VerifiedEvidence`. The WinUI app no longer opens synthetic data by default: use Browse/Open to load this intentionally conceptual sample, or run `Run-HybridCpu-AddWord.cmd` to publish and open a **real source-derived** Golden AddWord HWIR candidate. The sample files remain synthetic and are never treated as compiled hardware.

Source-of-truth architecture: [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave). Golden model: [HybridCPU-v2](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9/HybridCPU_ISE/CloseToHSL).

## Open the sample in UIv2

Choose **File → Open Studio solution…** and select [HybridCPU.cwsolution](HybridCPU.cwsolution). This JSON file restores the publication, the sample C# project in Solution Explorer and the Sources tab. You can also open `studio.project.json` directly to inspect the publication.

The publication contains a synthetic C# excerpt with verified capture bytes. `<local directory>\AddWordSample.cs` is its embedded Windows capture identity. The source viewer reads the captured bytes and the local project browser lists [the adjacent sample project](CSharpSample/HybridCpu.Sample.csproj). Neither implies a mapping to the sample HWIR.

Use **File → Save Studio solution as…** to save your solution. Keep the referenced publication and C# inputs alongside the solution or at the saved locations. Moving a folder together preserves paths saved relative to the solution file.

The sample solution opens all eight engineering tabs. Its blocked binding, handwritten MLIR and SystemVerilog, and synthetic VCD exercise the read-only views. Verification and Physical Design include explicit NotRun reports. The sample supplies no pass journal, independent verification or timing metrics.

## UIv2 with the project-local external-tool profile

Run [Open-HybridCPU-UIv2.cmd](Open-HybridCPU-UIv2.cmd) from this folder to open this sample publication with [external-tools.local.json](external-tools.local.json). The launcher passes absolute quoted paths, so the repository and tool-install paths may contain spaces. GTKWave is included as a pinned executable and runtime; the VCD viewer is only opened after a separate explicit user action in Studio. Startup, loading the project, and loading the profile launch no EDA tools.

The local profile has 11 exact Windows executable pins: Slang Server, Verible lint/format, Yosys, nextpnr-ice40, Icarus, vvp, Verilator, GTKWave, CIRCT `circt-opt`, and `firtool`. The active sample profile also pins a separate WSL/bubblewrap closure for the Yosys and nextpnr experiments; Physical → Overview exposes explicit design actions only for the sample's fixed Yosys and boardless nextpnr routes after their prerequisites are satisfied. The fixed **Check nextpnr --version once** action remains a separate identity probe. The WSL P&R experiment does not use the Windows OSS CAD Suite nextpnr executable pin. WSL runtime-only trees remain in the sample directory and are excluded from app-output copying; the local profile references the original sample paths. It references the adjacent copied [installation report](external-tools-installation-report.json) and [toolchain lock](external-tools-toolchain-lock.json). Its executable paths are machine-local; validate or regenerate the pins after moving/updating that installation. [external-tools.example.json](external-tools.example.json) is a placeholder template, not the active profile.

The other entries in the Studio tool catalog are not all active capabilities on this machine: Graphviz, Surfer, OpenROAD, OpenSTA, Magic, Netgen and KLayout are not present as supported pinned executables in this profile. SBY/EQY/MCY are present in the installed tool bundle but are not registered as Studio execution providers. The copied installation report records source-only viewers separately from usable binaries. Their absence is not masked with placeholder pins. Source/C# compilation and canonical IR remain producer-owned; Yosys/Slang execution on design inputs and nextpnr P&R remain behind their existing safety and publication gates.


## История эксперимента Yosys RTL · 2026-11-25

Следующие наблюдения относятся к последовательным локальным прогонам. Подключённые сейчас действия и допуск описаны в [матрице providers](../../docs/architecture/PROVIDERS.md#stage-8-wsl-experiments).

Штатный CMD открывает образец и активный профиль. В **Physical Design → Обзор** сверяйте candidate ID/SHA, введите top `scalar_addw_preview` и явно выберите generic Yosys или **Synthesize iCE40 HX family**; повторный запуск доступен после завершения, во время запуска есть **Cancel**. Результат показывает параметры и SHA запуска; он остаётся `StructuralOnly`, lineage `Unmapped`. Generic cell count не является площадью, а HX-family mapping не является device/package utilization. Запускается Linux Yosys 0.52 под bubblewrap, не Windows Yosys PE из профиля. Product host требует и проверяет WSL `nobody` UID/GID 65534, отсутствие дополнительных групп/capabilities; bubblewrap сбрасывает capabilities, чтобы `RLIMIT_NPROC` работал. Отдельный ручной набор boundary/resource probes запускается через `Run-YosysWslExperiment.ps1 -ProbeIncludeBoundary -ProbeMemoryLimit -ProbeCpuLimit -ProbeFileLimit -ProbeTimeout`; он не заменяет проверки host runner. Точные параметры и пропущенные проверки: [RTL-EXPERIMENT.md](RTL-EXPERIMENT.md).

### Дополнительные проверки Stage 8 · 2026-11-25

Product-host include probe для внешнего Windows файла с ACL чтения для All Application Packages/All Restricted Application Packages завершился конкретным `Can't open include file`, `Blocked`, без JSON/содержимого. Отдельный изолированный Yosys iCE40 HX-family эксперимент получил 32 `SB_LUT4` и 31 `SB_CARRY` для того же ручного RTL; параметры и hashes support closure находятся в [yosys-ice40-experiment.lock.json](yosys-ice40-experiment.lock.json). Этот HX режим пока **не запущен из UI** и не входит в active profile: нужны закреплённые Yosys share files, ABC/runtime dependencies. Нет выбранного package/PCF, поэтому это mapped-cell estimate, не placement/routing или полный HX8K utilization. Подробности: [RTL-EXPERIMENT.md](RTL-EXPERIMENT.md).

### Текущий эксперимент Physical Design · Yosys iCE40 HX

В Physical Design доступны отдельные явные действия generic Yosys analysis, Yosys `synth_ice40 -device hx` и SKY130 HD Liberty area estimation. HX действует на закреплённой WSL runtime closure и показывает 32 `SB_LUT4`, 31 `SB_CARRY`, 0 регистров — это HX-family mapping observation, не utilization устройства или физическая площадь. Новое действие использует отдельную закреплённую SkyWater SKY130 HD `tt_025C_1v80` Liberty-библиотеку: для синтетического `scalar_addw_preview` Yosys ABC mapping и `stat -liberty` повторно дали **982.192 µm²** по площади стандартных ячеек. Это pre-placement estimate без SDC, timing, routing, power, DRC/LVS и signoff; линия Core остаётся `Unmapped`, результат `CompletedUnqualified`. Действие доступно только по явному запросу в UI. Точные pins и ограничения описаны в [RTL-EXPERIMENT.md](RTL-EXPERIMENT.md) и [ASIC experiment notes](physical-experiment/asic/README.md).

Для nextpnr доступно отдельное явное действие в Physical Design после завершённого Yosys iCE40 HX run с тем же SHA и top. Оно запускает закреплённый Linux `nextpnr-ice40 0.9-3` через Studio product host и bubblewrap, с отменой, watchdog и ограничениями. Результат для HX8K/CT256 использует пустую PCF и разрешает незакреплённые I/O: это экспериментальный placement/routing output, не board fit и не подтверждение pinout. Наблюдались 34/7680 `ICESTORM_LC`, 128/256 `SB_IO`, без clock/fmax; физическая площадь, timing, power и producer lineage не установлены. Native UI run, repeat и in-flight cancellation проверены. Подробности и артефакты: [physical-experiment](physical-experiment/README.md). OpenROAD/OpenSTA отсутствуют в active profile.

### Автоматизированный native UI E2E · 2026-11-25

Windows-only UIA smoke находится в `tests/CircuitWeave.Studio.UIv2.NativeE2E`. Он запускает собранный UIv2 apphost с этой публикацией и локальным профилем, из Overview открывает Physical, явно задаёт top `scalar_addw_preview`, запускает HX, повторяет его, пытается отменить nextpnr в полёте, затем выполняет и повторяет маршрут. Проверяются полные SHA источника, инструмента, runtime и выходов. До явного действия тест убеждается, что при открытии проекта/profile не появился новый `wsl.exe`.

Команды из корня Studio checkout:

```powershell
$nativeOut = Join-Path $env:TEMP 'cw-stage8-native-e2e-apphost'
dotnet build src\CircuitWeave.Studio.UIv2\CircuitWeave.Studio.UIv2.csproj -c Debug -p:Platform=x64 -p:OutDir="$nativeOut\" --no-restore
dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- "$nativeOut\CircuitWeave.Studio.UIv2.exe" (Resolve-Path 'samples\HybridCPU\studio.project.json').Path (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
```

Последний проход: два Yosys HX результата `CompletedUnqualified` с 32 `SB_LUT4`, 31 `SB_CARRY`, 0 registers; nextpnr UI Cancel дал `Cancelled` без P&R артефактов, затем два `CompletedUnqualified` маршрута с 34/7680 `ICESTORM_LC`, 128/256 `SB_IO`, RAM/PLL 0 и совпадающими pins/output SHA из [записи эксперимента](physical-experiment/README.md). Тест проверяет UI-контракт и не повышает статус результата. Generic Yosys и keyboard/focus/Narrator/High Contrast/DPI не покрыты этим UIA прогоном; production 2 GiB/process и 4 GiB aggregate memory stress проверены отдельно ниже.
### Проверка штатного 2 GiB memory limit · 2026-11-25

Из корня Studio checkout проверьте per-process границу штатного product host:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-production-memory-cap-probe $profilePath
```

Это одноразовый синтетический 12M-bit XOR stress, не RTL-пример публикации. Host запускает закреплённый Yosys под production `RLIMIT_AS=2 GiB/process` и требует allocation refusal до JSON, `Blocked` без принятого отчёта и удаление temp stage. Проверка прошла. Корневой WSL cgroup по-прежнему сообщает memory.max=max; каждый product-запуск Yosys/nextpnr получает отдельную дочернюю cgroup с лимитом 4 GiB. Этот probe отдельно проверяет process-level RLIMIT_AS 2 GiB.

Промежуточная feasibility-проверка показала, что nobody не может самостоятельно вступить в root-owned cgroup. Этот ранний вывод об отсутствии совокупного лимита устарел после реализации root bootstrap/cleanup и закреплённого setpriv ниже; сведения о feasibility probe остаются в [записи проверки изоляции](../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md).

Отдельный двухфазный probe подтвердил root → `setpriv` → `nobody` запуск с UID/GID 65534, пустыми supplementary groups, нулевыми effective capabilities и реально читаемыми лимитами cgroup (3 GiB, swap 0, PID 64). Группу удалил отдельный root вызов host: сам bootstrap shell не смог мигрировать себя в родительский cgroup. Продуктовая интеграция и её проверки описаны ниже.

### Product WSL cgroup v2 boundary

Текущий product host создаёт отдельную cgroup для каждого закреплённого WSL запуска и до sandbox устанавливает **RAM 4 GiB, swap 0, PIDs 64, CPU quota 2 cores и `memory.oom.group=1`**. Затем закреплённый `setpriv` сбрасывает UID/GID до 65534 (`nobody`), supplementary groups и capabilities до нуля; после этого запускаются bubblewrap и Yosys/nextpnr. Отдельный WSL root cleanup выполняется на успехе, отмене и тайм-ауте. Если cleanup не подтверждён, host блокирует результат. Если WSL cgroup controller/helper/права недоступны, EDA не запускается. UI результат показывает границу и SHA входа/инструмента/runtime/artifact.

`external-tools.local.json` закрепляет базовые product runtime files и optional SKY130 HD Liberty pin; полный Yosys runtime identity — `BEA40DBD6918942D0FFD669F0FEF1F5E0DF6439D9232B93FF2B7086DA76A7966`. ASIC action включает закреплённую Liberty в per-run stage, generic/iCE40 actions её не копируют. Полный `yosys-wsl-runtime.lock.json` содержит 297 файлов локального runtime-каталога, включая неиспользуемые feasibility fixtures; host копирует только выбранный run closure.

`wsl-cgroup-dir.c` ограничен системным каталогом `/sys/fs/cgroup/cw-studio-<32 lowercase hex>` и двумя действиями `mkdir/rmdir`. Source SHA-256: `1F201B3CB0E1581A779133F7C61318E48CC3FBA322CA6B03ED904B2B382E3BDF`; pinned runtime binary SHA-256: `7B50400E13E3B18DFA534DCB440CFF3B7AF29FF671646E3AD8A906F50B6DE2EB`. Он собран в Ubuntu WSL GCC `15.2.0-16ubuntu1` с `-O2 -Wall -Wextra -Werror -fPIE -pie -Wl,-z,relro,-z,now`. После его обновления выполните `wsl.exe -d Ubuntu --exec gcc -O2 -Wall -Wextra -Werror -fPIE -pie '-Wl,-z,relro,-z,now' <WSL path to wsl-cgroup-dir.c> -o <WSL path to yosys-wsl-runtime/usr/bin/cw-cgroup-dir>`, затем `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --refresh-yosys-wsl-runtime-pins <absolute external-tools.local.json>`. Эта команда пересчитывает product file pins/identity и полный runtime lock.

Повторите проверки из корня Studio checkout с `$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path`: `--wsl-cgroup-boundary-probe`, `--wsl-cgroup-physical-experiment`, `--yosys-wsl-aggregate-memory-cap-probe`, `--yosys-wsl-production-memory-cap-probe`, `--yosys-wsl-process-cap-probe`, `--yosys-wsl-inflight-cancel-probe`, `--yosys-wsl-broad-acl-include-probe`; отдельно выполните `--wsl-cgroup-cleanup-failure-probe`. Проверено: тестовая cgroup 64 MiB завершила 12M-bit XOR (`memory.events oom_kill=5`), host вернул `Blocked` без JSON и удалил stage/cgroup. Product Yosys→nextpnr повторил pinned source/tool/netlist/ASC/report identities; это boardless HX8K эксперимент `CompletedUnqualified`, без вывода о физической площади, мощности, timing/signoff или Core lineage.

### Повтор продуктовой cgroup-границы

Из корня репозитория выполните точные команды:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-boundary-probe $profilePath
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-physical-experiment $profilePath
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-unavailable-probe
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-cleanup-failure-probe
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore
    dotnet run --project tests\CircuitWeave.Studio.UIv2.Smoke --no-restore -p:Platform=x64
    cmd /d /c samples\HybridCPU\Open-HybridCPU-UIv2.cmd

Проверка profile pins выполняется без запуска EDA:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --validate-profile $profilePath

### Production 4 GiB aggregate-memory stress

The test harness explicitly starts four concurrent pinned Yosys analyses with each process limited to 2 GiB RLIMIT_AS, in one production 4 GiB/zero-swap/64-PID/two-core cgroup. This is synthetic resource stress, not the sample design.

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-production-aggregate-memory-cap-probe $profilePath

Pass: cgroup OOM killed the workload (oom_kill=5 on latest replay); host returned Blocked without JSON. The harness checked both per-launch cgroups were gone and the temporary stage removed. This establishes production cgroup enforcement under concurrent pressure; it does not cover every WSL/kernel failure or all machine loads.

Runtime alias negative: a user-created NTFS directory junction at the pinned Yosys runtime root is rejected by the actual YosysWslRuntimeSnapshot capture before WSL launch. Reproduction is in the [dated boundary evidence](../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md#ntfs-junction-alias-at-the-pinned-yosys-runtime-root--2026-11-25). Privileged raw-volume and in-flight reparse replacement remain open.

Automated reparse negative:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-runtime-junction-probe $profilePath

The smoke harness creates a temporary NTFS runtime junction and verifies that Yosys runtime capture rejects it before any WSL launch, then removes the fixture.

Runtime integrity during execution: each staged Yosys, nextpnr and bubblewrap runtime file is reopened read-only and rehashed against its pin; Windows share leases remain through guest completion and cancellation. The host cancellation probes attempt staged input/runtime write, rename and runtime-directory substitution while the guest is active; these operations are refused and cancellation leaves no output artifact. Reproduce Yosys with --yosys-wsl-inflight-cancel-probe; nextpnr complete command and evidence are in the dated boundary record. Pre-open reparse races and privileged raw-volume changes remain untested.

The staged runtime open race is also exercised deterministically: after path-component validation and immediately before native open, the smoke harness swaps the runtime root to an NTFS junction pointing outside staging. The Windows no-follow handle detects the reparse attribute and refuses it. Directory handles pin the stage/runtime ancestry during analysis; each file handle is SHA-checked. ToolProviders smoke: 309 assertions. Ancestor-above-stage, device/volume alias and privileged raw-volume cases remain NotRun.

Fresh native UI replay after enabling no-follow Windows runtime handles: the rebuilt x64 apphost opened this sample/profile without launching EDA, then UIA completed two Yosys HX actions, cancelled nextpnr without output, and completed/repeated the boardless nextpnr route. Build had 0 errors / 63 warnings. Runtime pins and metrics stayed visible and lineage remained Unmapped. Command: see the Native UIA smoke commands above. This is still an unqualified experiment; ancestor-above-stage and privileged raw-volume checks remain open.

A second deterministic path test replaces the parent of the staged runtime with an external NTFS junction between validation and opening. Windows may open an ordinary directory at the final component, so the host also compares GetFinalPathNameByHandleW with the expected canonical path; the redirected stage is refused. With the runtime-root test, ToolProviders smoke now passes 310 assertions. Ancestors above the stage test base, device/volume aliases and privileged raw-volume mutation remain NotRun.

The latest native UIA replay includes resolved handle-path verification. It passed passive project/profile load, two Yosys HX actions, nextpnr cancel without a result, and completed/repeated nextpnr with pinned metrics and Unmapped lineage. The current UIv2 x64 apphost and NativeE2E builds had 0 errors; UIv2 smoke passed 1,123 checks and ToolProviders smoke 310 assertions. Alias changes above the test base and privileged/device/volume cases are still NotRun.

The path guard also rejects DOS SUBST drive aliases. This host had no existing mappings and Z: was available; the smoke temporarily mapped Z: to a staged runtime, confirmed QueryDosDevice-based refusal, and removed the mapping. Rechecked afterward: only C: is mounted and no temporary mapping/fixture remains. Two additional fixed volumes have no mount points, so raw-volume cases were NotRun.

### End-to-end запуск через штатный sample CMD

NativeE2E поддерживает --sample-cmd: он запускает Open-HybridCPU-UIv2.cmd и управляет созданным окном через UI Automation. Это проверяет настройки запуска, которые пользователь получает из рабочего примера, а не только прямой apphost invocation.

    dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug
    dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- --sample-cmd (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path (Resolve-Path 'samples\HybridCPU\studio.project.json').Path (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path

Текущий проход через CMD: пассивное открытие, явный top, два Yosys HX результата, nextpnr Cancel без utilization, затем завершённый и повторённый nextpnr boardless маршрут. До Run новый wsl.exe отсутствовал.

Yosys path validation also refuses both a real Volume GUID alias and the physical-device namespace before starting any process. Reproduce without opening either volume/device:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    $volumeAlias = (Get-Volume -DriveLetter C).Path + 'cw-device-alias-probe'
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-device-alias-probe $profilePath $volumeAlias '\\.\PhysicalDrive0'

This only tests fail-closed path validation; direct raw-volume access remains NotRun.

### Experimental SKY130 HD placement probe · 2026-11-26

The sample now has a separate, manually invoked OpenROAD floorplan/place experiment using the same exact synthetic RTL and pinned SKY130 HD collateral. The UIv2 workflow still runs the Yosys mapped-area action; OpenROAD is not in the local Studio profile or launched from the UI. See [the ASIC experiment record](physical-experiment/asic/README.md), [OpenROAD runtime lock](physical-experiment/asic/openroad-runtime.lock.json), and [two-run report](physical-experiment/asic/openroad-place-probe-report.json). It floorplans and legally places 150 cells on an arbitrary test die, but has no SDC, routing, power, or signoff claim.
