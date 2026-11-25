# Stage 8 · проверка границы HDL и образца HybridCPU · 2026-11-25

До изменений `git status --short --branch` и `git log -4 --oneline` показали грязные деревья во всех трёх репозиториях. Применимых AGENTS.md в деревьях и родительских каталогах не обнаружено. HEAD Studio `a05a091196af21a69510dfdf1f1b87f15a571f12` (master, ahead 1), Core `23c01bf5baeb1377a1317e2523a25f96713a1c75`, HardwareBridge `2be1784125193911ea635cb4fce0661b0b4a4bda`. Использовалось текущее рабочее дерево Studio, включая существующие staged/unstaged/untracked файлы. Core и HardwareBridge просмотрены без правок. SHA-256 публикации `9A611CEEC0084CDD739F2B2FE9D6B5EBD4100B2D54F32FA9475911F12E452F9C`, SHA-256 профиля `98CCD157784453B611525440253A98482DCF1C363893921331DA4048951EAC48`.

## Граница

[Предыдущий проверенный сбой AppContainer](ST_EXT_Current_Checkpoint_2026-11-14.md#confirmed-pinned-tool-outside-include-boundary-failure-2026-11-14) остаётся открытым. AppContainer используется для фиксированных проверок версии. Исходный HDL по-прежнему блокируется до запуска. `Win32_OptionalFeature` вернул InstallState 2 для Windows Sandbox и Hyper-V и 1 для VirtualMachinePlatform. Проверка выполнялась с обычным пользовательским токеном. На Ubuntu WSL2 присутствует bubblewrap 0.11.1. Контроль `wsl -d Ubuntu -- bwrap --unshare-all --ro-bind /usr /usr --symlink usr/bin /bin --symlink usr/lib /lib --symlink usr/lib64 /lib64 /bin/true` завершился с кодом 0. В обычной сессии Ubuntu видны `/mnt/c/Windows` и Windows interop. Контроль проверяет доступность механизма namespace, а квалификация filesystem boundary требует отдельного гостевого окружения и ограниченного runtime. См. [предыдущие исследования lifecycle и квот](EXT13_Physical.md#wsl-bubblewrap-isolation-capability-probe--2026-11-24).

Условие разблокировки — доступный одноразовый изолированный гость с закреплённым образом/runtime, без host-drive mounts, Windows interop и сети, с передачей только снимка выбранного staging и ограниченного результата. Studio broker должен привязать одноразовое разрешение к SHA входа, top, argv и полной идентичности инструмента, подтвердить их перед стартом, завершать всё дерево при отмене и тайм-ауте, ограничивать совокупную память, процессы, вывод и scratch, очищать данные после отказа и прерывания. Перед включением запуска нужны положительный staging, отрицательные outside-read (включая широкие ACL), проверки применимых алиасов, подмены, лимитов, отмены и отказа без запуска. Для штатной цепочки producer отдельно публикует точные ID/SHA/endpoints и упорядоченную lineage. Независимый verifier отвечает за переход к Verified.

## Повторение из корня Studio · PowerShell

```powershell
$p = Get-Content samples/HybridCPU/external-tools.local.json -Raw | ConvertFrom-Json
$yosys = ($p.tools | Where-Object id -eq 'oss-cad-suite').executable
dotnet run --project tests/CircuitWeave.Studio.EXT02.YosysInstallation -- "$yosys" "$($p.yosysRuntime.libraryDirectory)" --blocked
dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -- --validate-profile "$((Resolve-Path samples/HybridCPU/external-tools.local.json).Path)"
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.EXT13.Physical
cmd /d /c samples\HybridCPU\Open-HybridCPU-UIv2.cmd
```

| Проверка | Результат |
| --- | --- |
| Native Debug WinUI, штатный CMD | PASS. В argv проверены пути публикации и профиля. В окне открылась принятая публикация HybridCPU. В Physical Design видны ID/SHA входа и пины Yosys. Ввод top показал предложенный скрипт, `NotRun` и `Unmapped`. При пассивной навигации и вводе top EDA не запускался по пути кода, а снимок процессов не показал Yosys/nextpnr. Трассировка старта всех процессов не проводилась. |
| UIv2 и ConsumerE2E | PASS 1119 и 11 проверок. Проверены актуальный digest-bound вход, исключение неоднозначного/устаревшего входа и несовпадающего SHA, синтаксис top, загрузка образца и привязка его RTL по ID, 262 байтам и SHA. |
| EXT13 | PASS 45 контрактных проверок, нативные EDA-вызовы NotRun. |
| EXT02 `--blocked` | PASS. Source actions отказаны до запуска. Пустой staging для `-V` дал два успешных запуска с отдельными разрешениями. Отказ hooks, изменённая/отсутствующая DLL, неверный PE и имя, отмена прошли. Положительный контроль фиксированного тестового скрипта создаёт синтетический marker на хосте и проверяет чувствительность отказа. Он не проверяет новую границу и не анализирует загруженный образец. |
| Полный профиль | PASS. 11 executable pins, Yosys executable + 8 DLL, nextpnr static 50 файлов, Python 10535 файлов / 250381978 байт, HX8K 2 файла. Установки и пины совпали. OpenROAD и OpenSTA отсутствуют в активном профиле, в проверенном PATH и локальном дереве пакетов. |
| nextpnr и физический анализ | NotRun. Повторный запуск анализа, вывод результата, staging с HDL, outside-include с широкими ACL, алиасы, подмена входа при запуске, отмена и превышение лимитов через новый broker остаются NotRun, поскольку новый квалифицированный broker отсутствует. |

nextpnr executable SHA-256 `0D2FCACD8EFDA637DAC782B0B8911415C05B958FF05FD680A87E9122AE21BF09`, runtime `4B98291E8C80C97C42CC4936C2EA5F199BA64E73958C11012914EF5CEF2A75C7`, HX8K `AF734FC993D20C777BE4AF15858DB1176D86707CCD0896B926FE30D780BB0867`, embedded Python `24E5325E8E14BBEA46A72FEBD0F7DF28E64C4DE436E8C30561B6F3CB43E04AAA`. Для эксперимента достаточно начать с Yosys generic structure. При дальнейшем выборе FPGA pipe нужны точный device/package, ограничения I/O/такта, синтез для этого семейства и квалификация следующей стадии. Ширина колонок, переносы и доступность кнопок при узкой ширине зарегистрированы в техдолге.

## WSL bubblewrap Yosys experiment · resource and include probes · 2026-11-25

Добавлены точные lock-файлы bubblewrap (`bubblewrap 0.11.1`, SHA-256 `523DA3E7399044BE5163AEE6F57A77A6BEF7454376E28F0A0627920BAE1B76B6`) и 18-файлового Linux Yosys+bubblewrap runtime. Runtime включает Yosys 0.52 (`fee39a3284c90249e1d9684cf6944ffbbcbb8f90`, ELF SHA-256 `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`), bubblewrap и dynamic dependencies, loader/libs, `dash` и `prlimit`. Скрипт запускает именно закреплённую копию bubblewrap из runtime, а не системный `/usr/bin/bwrap`. Перед запуском он сверяет profile manifest entry (ID, 262 bytes и SHA входа), каждый runtime SHA/size и bubblewrap version.

Повторяемая команда из корня Studio:

```powershell
& .\samples\HybridCPU\Run-YosysWslExperiment.ps1 -ProbeIncludeBoundary -ProbeMemoryLimit -ProbeCpuLimit -ProbeFileLimit -ProbeTimeout
```

Команда завершилась успешно. Положительный include probe прочитал read-only staged `x.svh`; отрицательный source использовал абсолютный `/mnt/c/.../x.svh` с проверенным Windows ACL `Everyone: Modify`, но в namespace header не был смонтирован и Yosys вернул `Can't open include file`. Namespace создаёт PID/network/mount isolation (`--unshare-all`, `--as-pid-1`, `--die-with-parent`), отдельные `/proc` и `/dev`; доступен только read-only runtime и выбранные input файлы, сеть не разделяется с host.

Каждый экспериментальный запуск получает wall timeout 180 s; `Process.Kill(entireProcessTree: true)` вызывается при timeout/прерывании, затем проверяется завершение процесса с уникальным маркером. Бесконечный synthetic shell probe был остановлен за 2 s, WSL `pgrep` не нашёл остаточный процесс, следующий обычный прогон продолжился. Внутри гостя применяются RLIMIT_CPU 120 s, RLIMIT_AS 2 GiB на процесс, RLIMIT_FSIZE 1 MiB и RLIMIT_NPROC 64. Отрицательные resource probes подтвердили, что с RLIMIT_AS 16 MiB Yosys не оставил завершённый JSON, а RLIMIT_CPU 1 s остановил busy loop примерно за 1.3 s; file-size probe при ограничении 512 bytes оставил ровно 512 bytes неполного JSON, отвергнутого parser (Yosys/bwrap вернул process exit 0, поэтому проверка основана на реальном размере и parser rejection, а не exit status). Process-count ceiling установлен, но не stress-tested.

Обычный запуск дважды завершился для top `scalar_addw_preview`, `$add=1`; оба JSON имеют SHA-256 `4DADF2CF2AD56C6A5B8BF5FF19D81DD495F3B4559F517A1CAFBEBAEAA682EE98`. Статус результата `StructuralOnly`, независимая проверка `NotRun`; area, LUT/FF, timing, power и P&R не производились. Эксперимент использует отдельный Linux Yosys 0.52 runtime; объявленный Windows Yosys 0.70+368 из профиля не запускался.

Пределы проверки: process-count cap и memory allocation beyond cap не stress-tested по отдельному allocator; memory negative probe подтверждает отказ Yosys при 16 MiB. Не проверены эквивалентность всех Windows path aliases, подмена входа в гонке между копированием и запуском и wall timeout на длительном HDL parse. Это ручной лабораторный runner, не UI broker; Physical UIv2 продолжает показывать `NotRun`/`Unmapped`, source execution в продукте не включён. Условие следующего шага — перенести управление WSL lifecycle/cancellation, streaming output capture и runtime/sandbox identity в Studio host, закрыть оставшиеся differential/race/quota tests и подключить явное действие UI. Для штатного full flow дополнительно нужен Core-owned точный artifact/lineage contract и независимый verifier.

## Studio host integration iteration · 2026-11-25

Added `YosysWslStructuralRun` to ToolProviders and connected an explicit **Run generic Yosys analysis** action to Physical Design. The root revalidates the current unique candidate and top, reads exact artifact bytes with `StudioSecureArtifactReader`, checks the accepted SHA/size, and discards stale completion after session/revision/profile changes. Cancel reaches the process runner. The guest receives a read-only staged RTL file and pinned 18-file Linux runtime under `bwrap --unshare-all`; output is capped at 1 MiB per stream, wall time at 20 s, CPU at 120 s, RLIMIT_AS at 2 GiB per process and RLIMIT_NPROC at 64. There is no cgroup cap on aggregate guest memory, and quota stress is still `NotRun`. Runtime is recopied and rehashed into the one-run temp stage, which is deleted in `finally`.

Exact host command: `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-experiment "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json" "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\scalar_addw.sample.sv" scalar_addw_preview`. It passed twice, refused a run without explicit approval, refused a pre-cancelled action, and rejected a mismatched captured SHA before launch. Each completed run reported Yosys 0.52, one generic `$add`, JSON SHA `4DADF2CF2AD56C6A5B8BF5FF19D81DD495F3B4559F517A1CAFBEBAEAA682EE98`, and runtime identity `144997BC18B0D65F8FB1AF1400855B9E0607B66CA52F96623D44FEE79D3629AF`. ToolProviders build passed with 0 warnings/errors; UIv2 Debug x64 compile passed with 0 errors (63 warnings). UIv2 pure smoke passed 1,119 checks.

The native Debug app opened through `samples/HybridCPU/Open-HybridCPU-UIv2.cmd`; Physical Design showed the candidate and pinned WSL runtime. After entering `scalar_addw_preview`, two explicit UI runs completed and displayed `CompletedUnqualified`, 1 generic logic cell, input SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, Yosys 0.52, executable SHA `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`, runtime identity `144997BC18B0D65F8FB1AF1400855B9E0607B66CA52F96623D44FEE79D3629AF`, and identical JSON SHA `4DADF2CF2AD56C6A5B8BF5FF19D81DD495F3B4559F517A1CAFBEBAEAA682EE98`. A UI cancel click was attempted on a second run, but the fast sample completed before the cancelled state could be observed; cancellation of an in-flight native Yosys process remains `NotRun`.

Product-host outside-include command: `dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-outside-include-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json" "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\outside-include-host-probe.sv" outside_probe`. The temporary RTL tried to include the existing host sample by its absolute WSL `/mnt/c/...` path; the runner returned `Blocked`, emitted no JSON, and exposed no host content. The fixture was removed. This confirms the product host namespace rejects this outside path; its **Everyone: Modify ACL differential was not run**. The separate manual lab did pass that ACL case. An attempt in this turn to create the ACL fixture was rejected by command policy (`CreateProcess ... blocked by policy`), so the broad-ACL product-host check stays `NotRun`.

Follow-up product-host alias matrix command: `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-path-alias-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json" outside_probe`. Four include spellings targeting the same existing sample were refused with no JSON/content: `/mnt/c/...`, `/mnt/C/...`, `//mnt/c/...`, and `C:/...`.

Output-cap command: `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-output-cap-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"`. The generated 8,000-XOR design exceeded the one-MiB captured stdout limit; host returned `OutputLimitExceeded` and no JSON. This tests process termination/output refusal at the cap, but is not a CPU or memory quota stress.

Fail-closed command: `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-missing-isolation-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"`. The runtime root was deliberately empty; the injected no-process runner observed zero invocation attempts and the host returned `Blocked`. A post-probe Ubuntu process snapshot (`wsl.exe -d Ubuntu -- ps -eo comm=,args=`) contained no `yosys` or `bwrap` process. This verifies refusal before launch when the pinned runtime closure, including bubblewrap, is unavailable.

Windows path-alias differential, input replacement race, resource exhaustion/process-count stress, no-bwrap startup refusal and cleanup failure injection also remain `NotRun`; the separate PowerShell lab probes are not substitutes. The source-execution AppContainer policy remains false. No UI/WebView2 policy was relaxed. Next: run those tests against the host itself. The result is generic logic structure only; no area/PPA/power/P&R or independent verification.

### In-flight host cancellation follow-up · 2026-11-25

Added a test-only process-start hook to `BoundedProcessRunner` and ran the explicit product-host probe:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-inflight-cancel-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
```

PASS: the probe observed two launcher process starts (version probe, then the analysis invocation), requested cancellation 1.5 seconds after the second `wsl.exe` start, received `Cancelled`, and returned no JSON. This proves cancellation after the Yosys analysis command was launched through WSL, but does not independently observe the guest Yosys PID. A subsequent Ubuntu process check found no `yosys` or `bwrap`; `%TEMP%` contained no `cw-yosys-wsl-*` stage. Native UI Cancel remains `NotRun`: the earlier click on the small sample raced with completion. Broad-ACL differential in the product host, input replacement race, CPU/memory/process-count stress, and cleanup-failure injection remain `NotRun`; the execution policy stays fail-closed for the previous AppContainer path.

The same in-flight host probe also exercised the staged-input substitution window. On the second launcher start, while the host still held private `stage/input.sv` open with `FileShare.Read`, the test attempted both a write-open and a rename. Windows refused both operations; the probe then cancelled, returned `Cancelled` with no JSON, and cleanup left no guest `yosys`/`bwrap` or host stage. This demonstrates denial of ordinary concurrent write/rename through the staged Windows path during execution. It does not test privileged/raw-volume modification, every DrvFs alias or reparse scenario, nor broad-ACL outside-file access through the product host; those remain open.

## Broad-ACL boundary and iCE40 closure discovery · 2026-11-25

The product-host differential now uses the existing `C:\Windows\System32\drivers\etc\hosts` file; the observed ACL grants read to All Application Packages and All Restricted Application Packages. Yosys produced the specific `Can't open include file` error under WSL/bubblewrap; status `Blocked`, no JSON/content. Exact probe is `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-broad-acl-include-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"`.

An isolated Yosys 0.52 `synth_ice40 -device hx` experiment mapped the handwritten sample to `SB_LUT4=32`, `SB_CARRY=31`, registers 0, netlist SHA-256 `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`. The run required 269 additional Yosys share files plus `yosys-abc`, `libbz2`, and `/bin/sh` mapping. Their measured identities and result status are in `samples/HybridCPU/yosys-ice40-experiment.lock.json`. These additional dependencies are not pinned in the active host profile; iCE40 mode is not yet exposed in UI. This evidence is mapped structure, not placed/routed device utilization, PPA or lineage.

## Product-host HX mode current replay · 2026-11-25

После включения полного runtime closure в Studio profile повторены product-host сценарии текущей сборки. Все команды выполнялись из `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main`:

```powershell
dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-ice40-experiment "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json" "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\scalar_addw.sample.sv" scalar_addw_preview
dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-experiment "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json" "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\scalar_addw.sample.sv" scalar_addw_preview
dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-broad-acl-include-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-inflight-cancel-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-path-alias-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json" scalar_addw_preview
dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-output-cap-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
dotnet run --no-build --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-missing-isolation-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
```

HX mapping passed with 32 `SB_LUT4`, 31 `SB_CARRY`, 0 registers and netlist SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`; generic mode passed with one `$add`, JSON SHA `4DADF2CF2AD56C6A5B8BF5FF19D81DD495F3B4559F517A1CAFBEBAEAA682EE98`. Four alternate outside paths (`/mnt/c`, `/mnt/C`, `//mnt/c`, `C:/`) to the sample were refused without JSON/content. The Windows `hosts` outside-include probe observed the specific include-open denial under ACL grants to All Application Packages and All Restricted Application Packages. Output ceiling returned `OutputLimitExceeded` and no JSON. An empty/missing pinned isolation runtime returned `Blocked` before any process invocation. Cancellation after the analysis invocation started returned `Cancelled`, denied staged input write/rename, returned no JSON and cleaned WSL processes and temporary stage.

`dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke` passed **307 assertions**; `dotnet run --project tests\CircuitWeave.Studio.UIv2.Smoke` passed **1,120 checks**; Debug x64 UI build passed with **0 errors / 65 warnings**. `git diff --check` passed. These are product-host and pure-contract checks; native UI activation of the Stage 8 action is `NotRun`: the sample CMD started the apphost and loaded the sample publication/profile, but CUA AX click returned `coordinate input geometry is unavailable` and the screenshot adapter captured Visual Studio. Product-host address-space hard-limit, aggregate memory/cgroup, process-count stress, privileged/raw-volume and reparse alias substitution, cleanup-failure injection, native repeated UI run and UI Cancel remain `NotRun`. Manual WSL/bubblewrap RLIMIT probes documented earlier are separate evidence and do not close these host checks.

The active app source policy remains `YosysExecutionPolicy.IsSourceExecutionEnabled == false`; no WebView2 policy was changed. The product-host WSL/bubblewrap route is now used for explicit sample analysis. It is isolated to a pinned runtime/input mount and does not provide the Windows AppContainer boundary.

### Native UI explicit HX run · 2026-11-25

Fresh `Open-HybridCPU-UIv2.cmd` sample session loaded the project and profile. Physical Design showed exact RTL ID/SHA, explicit top field, both fixed Yosys scripts and enabled explicit action after entering `scalar_addw_preview`. Two explicit native HX-family runs completed as `CompletedUnqualified` with identical source/tool/runtime/result identities and counts: input SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, Yosys SHA `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`, runtime identity `7CDEB6DCB971D9EE8DF36DAFB9A05CF41083BF827BA75604220D6650DF69A11C`, JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`, `SB_LUT4=32`, `SB_CARRY=31`, registers 0. The report remained `StructuralOnly`, package/PCF/P&R/timing/power `NotRun`, lineage `Unmapped`.

Native Cancel remains `NotRun`. A follow-up double-click attempt was interrupted by CUA's “user input was detected in this window” guard; I then only re-read AX state, which showed the second run had completed normally. Product-host cancellation probe remains the verified cancellation evidence. Native loaded-project display and repeated HX run are now `Pass`; keyboard/focus and accessibility scenarios are still separate.

### Native result heading correction · 2026-11-25

The native replay exposed a stale fixed heading `Yosys RTL experiment · NotRun` above a completed result. The UI now uses a status-neutral heading (`Yosys RTL experiment`); the result status remains in its own result line. UIv2 pure contract smoke again passed **1,120 checks**. Because the running UI held its apphost open, the usual in-place build was refused by Windows after the retry limit; isolated Debug x64 build to `C:\Users\Yuriy\AppData\Local\Temp\CircuitWeave-Stage8-Physical-6e05bf08cfc541898867fdb0d0570bf4\` passed with **0 errors / 65 warnings**. The corrected header itself was not re-rendered natively in this session; relaunch the current build to observe it. Visual column sizing/wrapping remains explicitly deferred to [technical debt](../technical-debt/TODO.md).

### nextpnr environment recheck · 2026-11-25

WSL Ubuntu has no `nextpnr-ice40` executable (`which` returned no path; `dpkg-query -W nextpnr-ice40` reported no installed package). The Windows bundle remains pinned in the active profile, including its embedded Python 3.11 tree (10,535 files / 250,381,978 bytes), but its provider only permits the fixed `--version` action; design execution and Python-hook isolation are not implemented/qualified. The handwritten sample has 96 top-level I/O bits and no assigned package pins. Do not route it into nextpnr until a clearly experimental target/package plus reviewed PCF/pin source is selected, the runtime/Python hook closure is isolated with cancellation/resource/output limits, and the run remains explicitly separate from Core publication and producer lineage.

### Product-host address-space enforcement probe · 2026-11-25

Added an internal test-only constructor seam to lower the runner address-space limit; the public production constructor still sets 2 GiB per process. The seam is not part of UI or external profile configuration. Command:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-memory-cap-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
```

The real product host passed a generated 512,000-bit XOR RTL candidate through its pinned WSL runtime and bubblewrap namespace with a 96 MiB per-process address-space ceiling. Yosys failed during analysis with an allocation diagnostic; the process runner returned `Blocked`, no JSON was accepted, and the failure happened before output capture reached its cap. This demonstrates that the host's RLIMIT_AS prefix is effective against the actual analysis invocation. It does not stress the full production 2 GiB boundary or bound aggregate WSL guest memory; WSL cgroup/aggregate memory remains `NotRun`.

### Iterative recheck · 2026-11-25

Re-ran `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke` (**307 assertions**), the 96 MiB product-host memory probe, pinned generic and iCE40-HX product-host experiments, `dotnet run --project tests\CircuitWeave.Studio.UIv2.Smoke` (**1,120 checks**) and `dotnet build src\CircuitWeave.Studio.UIv2\CircuitWeave.Studio.UIv2.csproj -c Debug -p:Platform=x64 --no-restore` (**0 errors / 63 warnings**). HX output stayed `SB_LUT4=32`, `SB_CARRY=31`, registers 0, JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`; source SHA and runtime identity matched the active sample pins. The memory probe again returned `Blocked` with an allocation diagnostic and no JSON.

An additional bounded process-count probe attempt did not reach its expected workload: the temporary nested-shell probe returned exit 0 with a malformed `[` expression and no `spawned=` observation. The temporary probe code was removed, so this is not evidence that `RLIMIT_NPROC=64` stopped process creation. Process-count stress remains `NotRun` because the test harness did not deliver the bounded script as intended. Production Yosys invocations still apply `prlimit --nproc=64`; effectiveness under the actual user/mount/PID namespace requires a correctly staged bounded probe. Full 2 GiB memory stress, aggregate WSL memory cap, native UI Cancel, cleanup-failure injection and reparse/raw-volume input replacement also remain `NotRun`.

This iteration did not change Core, HardwareBridge, WebView2 policy, publication artifacts, the sample RTL or `sample-physical.txt`. The current outcome is still a usable explicit generic/HX-family Yosys experiment; device-specific P&R and verified physical evidence are not available.

### nextpnr package source recheck · 2026-11-25

The WSL Ubuntu 26.04 (`resolute`) apt index offers `nextpnr-ice40` **0.9-3** (apt-metadata-declared archive SHA-256 `658927A177620D21A5E7027D3E38738D11D0FC823D0BA4BD87AF630C59163A77`) and matching `nextpnr-ice40-chipdb` **0.9-3** (apt-metadata-declared archive SHA-256 `BDB95A1FB4ED4786E93ABF6522300BC3FAB8109D75B2189C43AC6FF692DE44C3`). Simulated dependency resolution requires five packages total: the executable, chipdb, and three Boost 1.90 libraries; `libpython3.14` is already part of the distro. The chipdb package expands to about 225 MB and pins a specific Ubuntu/Debian release ABI. Nothing was downloaded or installed. The active Windows profile still only exposes fixed `--version`, and no WSL package/runtime identity exists. This is an available acquisition path, not evidence that nextpnr is runnable or qualified.

Next step if pursuing P&R: decide and lock a test-only HX8K/CT256 pin assignment/PCF with explicit “unconstrained board experiment” semantics, acquire/extract the exact package closure into a private runtime, verify all hashes/versions, and run it through the existing WSL/bwrap boundary with resource/cancellation/output limits. The 96-I/O synthetic top has no board pin provenance; do not make a board compatibility claim. P&R, timing and device utilization remain `NotRun` until this is completed.

### Product-host process-count enforcement · 2026-11-25

The original host launched WSL as root, so `RLIMIT_NPROC` was bypassable even with `prlimit --nproc=8`; the first bounded probe spawned all 16 test children. The runner now launches WSL as `nobody` with `--user nobody --exec`, verifies the real WSL process reports UID/GID `65534`, only supplementary group `65534`, and zero effective capabilities, then enters bubblewrap with `--cap-drop ALL`. A mismatch returns `Blocked` before the version or design process and cleans the one-run stage. The native `YosysExecutionPolicy.IsSourceExecutionEnabled` remains false.

Exact bounded probe:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-process-cap-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
```

Pass: the production-host probe recorded Linux `Max processes 64 64`, received `Cannot fork` during at most 80 bounded child attempts, returned `Blocked` with no JSON, and a follow-up `pgrep -af process-count-child.sh` found no remaining child (exit 1, empty output). This establishes enforcement at the configured 64-process ceiling for the isolated execution UID; it does not bound other UIDs or aggregate WSL resources. A separate fake-runner negative returned a deliberately wrong identity and verified only the identity preflight launched; no bwrap/Yosys invocation occurred and temp staging was deleted.

The generic product-host experiment passed twice with exact input SHA and generic JSON SHA unchanged. iCE40-HX product-host synthesis still yields 32 `SB_LUT4`, 31 `SB_CARRY`, 0 registers and JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`. Broad-ACL outside include, all four path spellings, 96 MiB address-space refusal, output cap and in-flight host cancellation pass under the `nobody` launch. ToolProviders smoke passed **307 assertions**, UIv2 smoke **1,120 checks**, and Debug x64 build **0 errors / 63 warnings**.

The current native app was opened by `samples\HybridCPU\Open-HybridCPU-UIv2.cmd`; current code loaded the sample publication/profile and one explicit native HX action completed `CompletedUnqualified` for top `scalar_addw_preview` with input SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, Yosys SHA `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`, runtime identity `7CDEB6DCB971D9EE8DF36DAFB9A05CF41083BF827BA75604220D6650DF69A11C`, result JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`. A second native run was not attempted after CUA detected user input; repeated native run and UI Cancel remain `NotRun` for this updated launcher. The result remains HX-family mapped logic only, with package/PCF/P&R/timing/power/independent verification `NotRun`, lineage `Unmapped`.

Still open: full 2 GiB memory boundary stress, aggregate WSL memory/cgroup cap, native repeat and Cancel, cleanup-failure injection, privileged/reparse path replacement, and qualification of nextpnr design execution. The previous AppContainer source policy remains disabled; WebView2 policy and Core/HardwareBridge were unchanged.

### Staged file and parent-directory substitution checks · 2026-11-25

The product-host in-flight Yosys probe was extended so that, after the analysis WSL process starts and before cancellation, it attempts to open the staged RTL for writing, rename the file, and rename/replace its parent staging directory. All three operations were refused while the host retained a `FileShare.Read` handle; the run returned `Cancelled`, no JSON, and no residual stage. Exact command:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --yosys-wsl-inflight-cancel-probe "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json"
```

The nextpnr host now likewise retains and hashes read-only leases for the netlist and empty PCF for the complete guest run. Its cancellation acceptance probe attempts staged netlist write, file rename and parent-directory move; all were refused, cancellation returned without ASC, and cleanup removed the stage. The two repeated full runs still produced ASC SHA `60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F` (978,567 bytes) and report SHA `C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291`. This covers ordinary Windows file and parent-directory operations by same-user processes during execution. It does not test privileged/raw-volume replacement, reparse-point attacks, WSL metadata behavior under adversarial remounts, cleanup-failure injection or aggregate WSL memory.

### Shared experiment-summary projection and fresh native replay · 2026-11-25

Extracted the Physical Design Yosys/nextpnr result text projection to `PhysicalExperimentSummary` and use that same formatter from the UIv2 page and `PhysicalWorkspaceSmoke`. The formatter reports generic/mapped cell counts and the explicit qualification boundary; malformed receipts degrade to unavailable text. UIv2 smoke passed **1,123 checks**, including complete HX/nextpnr summary and malformed-receipt fallback. The isolated Debug x64 build passed with **0 errors / 63 warnings**. This test proves presentation projection behavior, not native automation.

The newly built apphost was opened, then the sample project and its local tool profile were selected in the UI. Opening/loading did not launch an EDA process. After explicitly setting top `scalar_addw_preview`, the user explicitly ran Yosys HX and then nextpnr; both visible result blocks showed `CompletedUnqualified`. Yosys showed `SB_LUT4=32`, `SB_CARRY=31`, registers 0 and the same source/tool/runtime/JSON SHAs recorded above. nextpnr showed HX8K candidate/CT256, `ICESTORM_LC=34/7680`, `SB_IO=128/256`, RAM/PLL 0, no clock/SDC, with the previously pinned executable/runtime, empty PCF, ASC and report identities. Timing, board fit, physical area, power, signoff and producer lineage remain `NotRun`/`Unmapped`. Native repeat and cancellation were not attempted on this specific build; previous native run/repeat/cancel evidence remains separately recorded in the roadmap below.

Remaining isolation checks: full 2 GiB boundary stress, aggregate WSL memory/cgroup cap, cleanup-failure injection, privileged/raw-volume and reparse replacement, and adversarial mount/alias variants. Remaining Stage 8 QA: automated UI end-to-end result assertion and fresh-build native repeat/cancel. None of those gaps changes the explicit experiment's current unqualified status.

### Fresh isolated UIv2 capability-copy replay · 2026-11-25

Rebuilt UIv2 apphost from the current dirty Studio checkout into `C:\Users\Yuriy\AppData\Local\Temp\cw-stage8-physical-ui-check-fc516d4fd77240f5b9cfead58fbde424` and launched it with the sample project/profile arguments. The fresh native Physical Design page visibly rendered the corrected Russian copy: the pinned boardless nextpnr experiment is available; Python hooks and board constraints are unqualified; qualified Physical Design remains unavailable. No tool ran on project open. After explicitly keeping top `scalar_addw_preview`, the user action ran Yosys HX and displayed `CompletedUnqualified`, source SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, Yosys 0.52 executable SHA `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`, runtime identity `7CDEB6DCB971D9EE8DF36DAFB9A05CF41083BF827BA75604220D6650DF69A11C`, JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`, `SB_LUT4=32`, `SB_CARRY=31`, registers 0. A separate explicit nextpnr action displayed `CompletedUnqualified` for the same exact input/netlist, nextpnr `0.9-3` executable SHA `996ED85E63096226880937E18FE967C6B6E3B6C0813A111279D4CB053A0DCAC9`, runtime identity `665162EF831BEB63FEC57CC1FABF026D4F584BEF9914E9F35F6D481AB29813CB`, empty PCF SHA `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855`, ASC SHA `60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F`, report SHA `C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291`. Visible metrics: 34/7680 `ICESTORM_LC`, 128/256 `SB_IO`, 0/32 RAM, 0/2 PLL; all I/Os unconstrained and automatically placed, no clock/SDC, timing/board fit/power/verification `NotRun`, lineage `Unmapped`. This confirms native display of the updated copy and one successful run each in the fresh isolated-output build. Native repeat and Cancel were not attempted in this session; prior native repeat/cancel evidence remains documented above. Full UI automation, keyboard/focus parity, aggregate WSL memory, full 2 GiB stress, cleanup-failure injection and privileged/reparse replacement remain open.

### Follow-up: host memory-cap and fail-closed probes · 2026-11-25

Re-ran the product-host `--yosys-wsl-memory-cap-probe` with the pinned sample profile. A generated 512,000-bit XOR design under a test-injected **96 MiB per-process address-space** cap returned `Blocked`, emitted `std::bad_alloc`, and returned no JSON; this is a real analysis-process refusal, not an output-cap result. The first attempt exposed a stale smoke expectation for two runner phases; the host now does three phases (execution identity, pinned version, analysis) and the probe assertion was corrected to expect three. Re-run passed. `--yosys-wsl-missing-isolation-probe` also passed: absent pinned WSL/bubblewrap files returned `Blocked` before any process invocation. These checks do not stress the production 2 GiB per-process ceiling and do not provide an aggregate WSL memory cap.
### Automated native UIv2 E2E · 2026-11-25

Added the Windows-only, no-third-party-package UIA runner at `tests/CircuitWeave.Studio.UIv2.NativeE2E`. It launches the actual UIv2 apphost with the sample publication and local profile, opens Physical Design from the sample Overview, sets the explicit top and invokes only the visible HX/nextpnr actions. It waits for controls to become enabled, reads full result text through UIA TextPattern, and checks exact run pins. The test also snapshots `wsl.exe` PIDs before app launch and asserts that project/profile loading and Physical navigation start no new WSL process.

Reproducible build/run from the Studio checkout:

```powershell
$nativeOut = Join-Path $env:TEMP 'cw-stage8-native-e2e-apphost'
dotnet build src\CircuitWeave.Studio.UIv2\CircuitWeave.Studio.UIv2.csproj -c Debug -p:Platform=x64 -p:OutDir="$nativeOut\" --no-restore
dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug
dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- "$nativeOut\CircuitWeave.Studio.UIv2.exe" (Resolve-Path 'samples\HybridCPU\studio.project.json').Path (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
```

Run at Studio HEAD `b92923b64adb9e1fcbefff15732ea8da68865853`; isolated Debug x64 UIv2 apphost built successfully (0 errors / 63 existing warnings), SHA-256 `183DB40387727FAEB6371BCE1C73AA7E4A64D0A8E56149F7E04AD5D9B1DBE5DA`. NativeE2E built with 0 warnings/errors. Passes: passive project/profile open (no new WSL PID), Physical navigation and top `scalar_addw_preview`; two explicit Yosys HX launches displayed `CompletedUnqualified`, `SB_LUT4=32`, `SB_CARRY=31`, 0 registers, source SHA `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`, Yosys SHA `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`, runtime identity `7CDEB6DCB971D9EE8DF36DAFB9A05CF41083BF827BA75604220D6650DF69A11C`, JSON SHA `9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289`. UIA then caught an in-flight explicit nextpnr Cancel: visible state `Cancelled`, P&R source/ASC/report SHA values `Unavailable`, no utilization output. The subsequent explicit route and repeat both displayed `CompletedUnqualified`, HX8K candidate utilization 34/7680 `ICESTORM_LC`, 128/256 `SB_IO`, 0 RAM/PLL, with source/netlist/nextpnr/runtime/empty-PCF pins and ASC SHA `60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F`, report SHA `C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291`.

This automated pass launches the built apphost directly; the documented sample CMD launch was verified separately in earlier manual native runs. Generic Yosys mode, native keyboard/focus parity, Narrator, High Contrast and DPI are not covered by this harness. Results remain unqualified; no physical area, power, timing, board fit, signoff or producer lineage is established. Remaining host gaps (full 2 GiB stress, aggregate WSL memory, cleanup-failure injection and privileged/reparse replacement) are unchanged.
### Production 2 GiB per-process Yosys memory boundary · 2026-11-25

Added `--yosys-wsl-production-memory-cap-probe` to the existing ToolProviders smoke harness. This invokes the real product `YosysWslStructuralRun` with its default production **2 GiB per-process** `RLIMIT_AS`; a test-only script elaborates and optimizes a synthetic 12,000,000-bit XOR design and runs `stat`, so memory pressure is exercised before JSON generation/output capture. The probe requires an allocation refusal diagnostic (`ENOMEM`, `std::bad_alloc` or virtual-memory exhaustion), nonzero analysis exit, `Blocked`, no JSON, all three host phases (identity/version/analysis), and deletion of the temporary stage.

Exact command:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-production-memory-cap-probe $profilePath
```

Pass: `RLIMIT_AS` refused the design during elaboration/stat before JSON/output capture; host accepted no JSON and removed the one-run stage. During this run WSL reported `MemAvailable=14626496 kB`; Windows reported about 14.4 GiB free. WSL cgroup reported `memory.max=max`, so this establishes the configured per-process boundary only, not an aggregate guest cap. The subsequent full ToolProviders smoke passed **307 assertions**; Icarus and nextpnr symbolic-link negatives remain skipped because this token cannot create the required symlink fixtures. The probe RTL is a resource stress fixture, not producer output or sample RTL.

### WSL aggregate cgroup feasibility probe · 2026-11-25

Read-only inventory of the active Ubuntu WSL instance found a writable cgroup v2 hierarchy at `/sys/fs/cgroup`, with `memory`, `cpu` and `pids` controllers delegated in `cgroup.subtree_control`; the root currently has `memory.max=max` and `memory.swap.max=max`. The hierarchy exposes `cgroup.kill` and `cgroup.freeze`. A disposable `cw-stage8-*` child cgroup created as WSL root accepted `memory.max=3221225472`, `memory.swap.max=0` and `pids.max=64`; the root shell successfully moved itself to `cgroup.procs`, and the probe removed the group after leaving it. A search after the probes found no leftover `cw-stage8-*` group.


A follow-up two-phase probe confirmed the privilege-drop mechanics: root created a unique group, applied 3 GiB memory / zero swap / 64 PID limits, joined it, then launched `setpriv` with UID/GID 65534, empty supplementary groups and zero effective capabilities. The nobody child saw the configured values in its own cgroup and `/proc/self/cgroup`. A separate WSL root invocation successfully killed/removed the group. Attempting to have the bootstrap shell move itself back to the parent produced `EIO`; the host-side separate cleanup call is therefore a required design element, not optional housekeeping. The probe used distro `/usr/bin/mkdir`, `/usr/bin/setpriv` and `/usr/bin/rmdir` directly, so it is feasibility evidence only: these helpers are not yet part of the product's pinned staged runtime, and no cgroup limits are enforced by product runs.

### Product-host process cap and in-flight cancel replay · 2026-11-25

Re-ran the existing product runner's process-count probe against the active sample profile:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-process-cap-probe $profilePath
```

Pass: the pinned `prlimit` applied soft/hard `RLIMIT_NPROC=64`, fork was refused at the ceiling, Yosys reported the 64-process maximum, the PID namespace had no surviving child, and no JSON was returned. This is separate from a cgroup-wide process count cap.

Then replayed the current product-host cancellation/substitution probe:

```powershell
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-inflight-cancel-probe $profilePath
```

Pass: cancellation arrived after WSL analysis had started; the host observed all three expected launcher phases, refused staged write/file rename/parent-directory substitution, and returned no JSON. This verifies host-side stage integrity and cancellation response, not termination of arbitrary WSL descendants after a hostile guest escape. Combined with the UIA nextpnr cancellation replay above, explicit UI cancellation is exercised for both routes; aggregate cgroup cleanup remains unimplemented.
