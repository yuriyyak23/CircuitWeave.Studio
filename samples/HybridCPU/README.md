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

В Physical Design доступны отдельные явные действия для generic Yosys analysis и для Yosys `synth_ice40 -device hx`. Второе действие использует закреплённую 289-файловую WSL runtime closure из [локального профиля](external-tools.local.json), требует явно заданный top и показывает mapped cell counts с SHA результата. Для примера подтверждены 32 `SB_LUT4`, 31 `SB_CARRY`, 0 регистров. Это HX-family mapping observation, а не utilization выбранного HX8K/package и не физическая площадь; P&R, timing, power, независимая проверка остаются `NotRun`, lineage `Unmapped`. Выполнение, точные pins, лимиты и ограничения описаны в [RTL-EXPERIMENT.md](RTL-EXPERIMENT.md).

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

Последний проход: два Yosys HX результата `CompletedUnqualified` с 32 `SB_LUT4`, 31 `SB_CARRY`, 0 registers; nextpnr UI Cancel дал `Cancelled` без P&R артефактов, затем два `CompletedUnqualified` маршрута с 34/7680 `ICESTORM_LC`, 128/256 `SB_IO`, RAM/PLL 0 и совпадающими pins/output SHA из [записи эксперимента](physical-experiment/README.md). Тест проверяет UI-контракт и не повышает статус результата. Generic Yosys, keyboard/focus/Narrator/High Contrast/DPI и стресс 2 GiB не покрыты.
### Проверка штатного 2 GiB memory limit · 2026-11-25

Из корня Studio checkout проверьте per-process границу штатного product host:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-production-memory-cap-probe $profilePath
```

Это одноразовый синтетический 12M-bit XOR stress, не RTL-пример публикации. Host запускает закреплённый Yosys под production `RLIMIT_AS=2 GiB/process` и требует allocation refusal до JSON, `Blocked` без принятого отчёта и удаление temp stage. Проверка прошла. Текущий WSL cgroup не ограничивает совокупную память (`memory.max=max`); этот тест не доказывает aggregate quota.

Исследование WSL cgroup v2 подтвердило, что root Ubuntu может создать ограниченную группу, но текущий `nobody` не может в неё вступить (`Permission denied`). Поэтому совокупный лимит пока не включён в продукт. Для него нужны root bootstrap/cleanup в host и отдельный закреплённый runtime для сброса привилегий; подробности и точная граница — в [записи проверки изоляции](../../docs/implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md).

Отдельный двухфазный probe подтвердил root → `setpriv` → `nobody` запуск с UID/GID 65534, пустыми supplementary groups, нулевыми effective capabilities и реально читаемыми лимитами cgroup (3 GiB, swap 0, PID 64). Группу удалил отдельный root вызов host: сам bootstrap shell не смог мигрировать себя в родительский cgroup. Пока helper binaries не включены в закреплённый runtime и lifecycle не встроен в host, это только feasibility probe, не защита продуктового запуска.
