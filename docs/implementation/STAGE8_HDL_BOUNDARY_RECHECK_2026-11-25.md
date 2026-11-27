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

### Итог product WSL cgroup v2 и Stage 8 experiment · 2026-11-25

Актуальная рабочая ревизия Studio: 6aaff761421b8c66e432d8618f5cfd5685e9fa1f (проверки поверх незакоммиченного дерева). Product host требует уникальную WSL cgroup v2 для каждого Yosys/nextpnr запуска: memory.max=4294967296, memory.swap.max=0, pids.max=64, cpu.max=200000 100000, memory.oom.group=1. Root bootstrap переходит в cgroup до закреплённого setpriv; EDA запускается UID/GID 65534, без supplementary groups и effective capabilities. Отдельный WSL root cleanup обязателен после success/cancel/timeout; неподтверждённый cleanup блокирует результат. При недоступном cgroup/helper/controller запуск EDA прекращается до старта.

Проверки из корня Studio с профилем samples/HybridCPU/external-tools.local.json:

- --wsl-cgroup-boundary-probe <profile> — PASS: nobody увидел 4 GiB/0 swap/64 PIDs/2 CPU, capabilities равны нулю.
- --wsl-cgroup-physical-experiment <profile> — PASS: полный Yosys→nextpnr повторён в product cgroup; candidate utilization 34/7680 ICESTORM_LC и 128/256 SB_IO, CompletedUnqualified. SHA входа DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4, Yosys 30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F, netlist 9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289, ASC 60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F, report C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291.
- --yosys-wsl-aggregate-memory-cap-probe <profile> — PASS: test cgroup at 64 MiB killed synthetic 12M-bit XOR (oom_kill=5), Blocked without JSON; stage and cgroup cleaned.
- --yosys-wsl-production-memory-cap-probe <profile> — PASS: production RLIMIT_AS=2 GiB refused allocation before JSON; Blocked and stage removed.
- --yosys-wsl-process-cap-probe <profile> and --yosys-wsl-inflight-cancel-probe <profile> — PASS: fork capped; cancellation returned without JSON and stage write/rename/parent substitution were refused.
- --yosys-wsl-broad-acl-include-probe <profile> and --yosys-wsl-path-alias-probe <profile> alias_probe — PASS: outside include with broad Windows ACL and /mnt/c, /mnt/C, //mnt/c, C:/ aliases refused without JSON.
- --wsl-cgroup-cleanup-failure-probe — PASS: injected cleanup failure blocks even success-shaped guest output.

samples/HybridCPU/Open-HybridCPU-UIv2.cmd -> Run-CircuitWeave-Studio.cmd was rerun; UIv2 loaded HybridCPU Studio examples — NOT VERIFIED, and accessibility tree exposed Stage 08 Physical Design. Automated UIA E2E on isolated apphost verifies passive startup, explicit top, repeated Yosys HX, nextpnr cancel without artifact, two repeatable boardless results, visible input/tool/runtime/output SHA. Yosys reports mapped logical structure (SB_LUT4=32, SB_CARRY=31), not ASIC area. nextpnr reports HX8K/CT256 candidate resource use without board/PCF/clocks/timing constraints. Core lineage remains Unmapped.

Network namespace check: both fixed product argv use bubblewrap --unshare-all. Compared active Ubuntu WSL addresses/routes with a one-off bubblewrap shell using the distro filesystem read-only: host had eth0 IPv4 172.19.184.78/20 and a default route; the isolated shell exposed only loopback 127.0.0.1/8 and no IPv4 routes. This is a direct namespace sanity check, not an adversarial egress test against all possible kernel/WSL channels. The first ad-hoc attempt lacked the runtime loader mounts and did not start; it is not counted as a pass.

Not covered: privileged Windows raw-volume/reparse replacement; real root cgroup cleanup failure (only injected); production 4 GiB sustained OOM (the aggregate OOM test uses 64 MiB and the separate process test exercises 2 GiB RLIMIT_AS). An injected unavailable-controller probe verifies failure before the guest command and cleanup of the absent group; it does not emulate every WSL controller failure. Native UIA/Narrator/keyboard-focus/High Contrast/DPI matrix remains incomplete. OpenROAD/OpenSTA/ASIC library/power/timing flow are not configured. Qualified physical design remains gated on Core-owned artifact IDs/SHA/endpoints/lineage and independent verifier.

Runtime and namespace details: the active pinned Yosys WSL runtime identity shown in UI is E3FC71E404BC3CE5C67B6B5E0A45381096D691B9F1B5EF72FFF25D78D82B7180; executable SHA 30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F. The cgroup helper source SHA is 1F201B3CB0E1581A779133F7C61318E48CC3FBA322CA6B03ED904B2B382E3BDF; pinned binary SHA 7B50400E13E3B18DFA534DCB440CFF3B7AF29FF671646E3AD8A906F50B6DE2EB. Source compiler/provenance and pin refresh instructions are maintained in samples/HybridCPU/README.md. The --wsl-cgroup-unavailable-probe simulates controller failure and confirms exit 125 before setpriv/EDA plus absent-group cleanup; it does not emulate every WSL failure mode.

### Exact replay commands · 2026-11-25

From the Studio checkout root (PowerShell):

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-boundary-probe $profilePath
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-physical-experiment $profilePath
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-unavailable-probe
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-cleanup-failure-probe
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore
    dotnet run --project tests\CircuitWeave.Studio.UIv2.Smoke --no-restore -p:Platform=x64
    cmd /d /c samples\HybridCPU\Open-HybridCPU-UIv2.cmd

The network namespace comparison used:

    wsl.exe -d Ubuntu --exec /usr/sbin/ip -brief -4 addr
    wsl.exe -d Ubuntu --exec /usr/sbin/ip -4 route
    wsl.exe -d Ubuntu --exec /usr/bin/bwrap --unshare-all --ro-bind / / --proc /proc --dev /dev /usr/sbin/ip -brief -4 addr
    wsl.exe -d Ubuntu --exec /usr/bin/bwrap --unshare-all --ro-bind / / --proc /proc --dev /dev /usr/sbin/ip -4 route

The first two commands showed host eth0 and a default route; the last two showed loopback only and no IPv4 route. The read-only root bind was used solely for this one-off observation; product EDA invocations retain their narrower runtime/stage mounts.

### Production 4 GiB aggregate quota stress · 2026-11-25

The previously untested production-sized cgroup ceiling was exercised through the actual pinned Yosys host path. The test starts four concurrent Yosys processes, each with the normal per-process RLIMIT_AS of 2 GiB, inside one production cgroup configured at 4 GiB RAM, zero swap, 64 PIDs, two CPU cores and memory.oom.group=1. The synthetic input is a 12M-bit XOR fixture and is not sample RTL.

Exact command:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-production-aggregate-memory-cap-probe $profilePath

Pass: Yosys analysis was killed/refused by the aggregate cgroup (memory.events oom_kill=5 on the latest run); host returned Blocked with no JSON. The harness independently confirmed both one-shot cgroups were absent after cleanup and the private stage had been deleted. A root WSL inventory immediately after completion found no cw-studio-* cgroups. WSL reported MemAvailable about 15.3 GiB before the test; the 4 GiB group bounded the workload.

This proves the configured 4 GiB aggregate cap can terminate a real pinned Yosys workload under concurrent pressure. It does not prove behavior under every machine load, kernel/WSL failure, or repeated OOM sequence. The production cap and injected 64 MiB boundary are both covered; production per-process RLIMIT_AS remains 2 GiB.

### Current producer and ASIC tool inventory · 2026-11-25

Rechecked Core at HEAD 66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c; its worktree was clean. src/CircuitWeave.Orchestration/External/README.md describes declarations only; Ice40Hx8kTargetImplementationProvider returns NotRun after preflight, and the Sky130 descriptor provider also refuses native execution. The Core source therefore does not publish an executed synthesis/physical chain or exact design endpoints for the sample. HardwareBridge was not changed.

Local package/path inventory found no OpenROAD, OpenSTA or standalone STA executable, no Liberty/LEF/DEF PDK collateral. The OSS CAD Suite contains a Sky130 behavioral Verilog model and an SDC stub, neither suitable for ASIC area/timing. OpenROAD/OpenSTA installation would not produce a defensible result without a Core-owned netlist/lineage, constraints, process/library and units. The existing pinned nextpnr HX8K candidate remains the executable Stage 8 experiment; no ASIC area or power result is claimed.

### NTFS junction alias at the pinned Yosys runtime root · 2026-11-25

A directory junction can be created by this Windows user without symlink privilege. The generic --validate-profile mode accepts the declaration because it does not capture the WSL runtime. The product cgroup-boundary probe does capture the runtime; with RuntimeDirectory redirected through the junction, YosysWslRuntimeSnapshot rejected the reparse path before WSL launch.

Reproduction from the Studio checkout root (the probe is expected to fail its runtime capture; the wrapper below asserts the exact failure):

    $ErrorActionPreference = 'Stop'
    $sourceProfile = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    $profile = Get-Content -LiteralPath $sourceProfile -Raw | ConvertFrom-Json
    $tempRoot = Join-Path $env:TEMP ('cw-yosys-junction-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tempRoot | Out-Null
    $junction = Join-Path $tempRoot 'runtime'
    $probeProfile = Join-Path $tempRoot 'external-tools.local.json'
    try {
        New-Item -ItemType Junction -Path $junction -Target (Resolve-Path 'samples\HybridCPU\yosys-wsl-runtime').Path | Out-Null
        $profile.yosysWslRuntime.runtimeDirectory = $junction
        [IO.File]::WriteAllText($probeProfile, ($profile | ConvertTo-Json -Depth 64), [Text.UTF8Encoding]::new($false))
        $output = (& dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-cgroup-boundary-probe $probeProfile 2>&1 | Out-String)
        $probeExit = $LASTEXITCODE
        if ($probeExit -eq 0 -or $output -notmatch 'Reparse point or symbolic link rejected') { throw "Unexpected probe result: $output" }
        'PASS: product runtime capture rejected junction before WSL launch'
    } finally {
        if (Test-Path -LiteralPath $junction) { Remove-Item -LiteralPath $junction }
        if (Test-Path -LiteralPath $probeProfile) { Remove-Item -LiteralPath $probeProfile }
        if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot }
    }

Observed: IOException at SafeToolPaths.CheckComponentsNoLinks → YosysWslRuntimeSnapshot.CaptureAsync, before any WSL phase. This covers a pre-existing unprivileged directory junction at the pinned runtime root. Privileged raw-volume and in-flight reparse replacement remain untested.

Automated regression command for the same unprivileged junction case:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --wsl-runtime-junction-probe $profilePath

Pass: the harness creates an NTFS junction to the current pinned runtime, confirms the reparse attribute, calls the actual YosysWslRuntimeSnapshot capture and requires the exact reparse refusal. No WSL process is started; the fixture is removed in finally.

## Runtime lease during execution · 2026-11-25

A staged runtime could previously be hash-verified during copy and then remain replaceable while WSL was using its path. Yosys now opens every copied runtime file with a read-only Windows share lease and rehashes the opened handle against the pinned digest before its first WSL command. nextpnr does the same for both its tool runtime and sandbox runtime. Leases remain held through guest completion/cancellation and are disposed before stage cleanup. This narrows the remaining local race to path resolution before a lease handle is acquired; privileged raw-volume changes and an adversarial reparse swap in that check/open window are still NotRun.

Reproduction uses the product routes:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-inflight-cancel-probe $profilePath

The Yosys probe cancels during an active cgroup-supervised invocation after attempting staged source and pinned Yosys runtime write, file rename and runtime-directory move. Every operation was refused; cancellation returned no JSON and cgroup/stage cleanup completed. For nextpnr, use the boardless command documented in samples\HybridCPU\physical-experiment\README.md; the in-flight probe similarly attempted mutation of the netlist, pinned nextpnr executable and runtime directory. All were refused, no ASC was accepted on cancellation, and two completed runs reproduced ASC SHA 60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F and report SHA C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291.

The ToolProviders smoke includes a synthetic lease test proving write/rename denial while open and successful cleanup after release. Full smoke: 308 assertions. This does not prove race-free Windows path resolution; keep raw-volume, privileged, and pre-open reparse replacement tests open.

## Forced reparse substitution at staged runtime open · 2026-11-25

The previous post-lease record left the CheckComponentsNoLinks→open race untested. PinnedRuntimeLease now opens staged directories and files with Windows CreateFile using FILE_FLAG_OPEN_REPARSE_POINT, validates FileAttributeTagInfo on the opened handle, pins directory ancestry without write/delete sharing, and hashes each opened file handle before guest launch. The smoke harness deterministically moves a valid runtime directory aside and installs an NTFS junction to a different external tree after the path check but before CreateFile. The no-follow native open rejects the reparse handle; the fixture is restored and removed. Full ToolProviders smoke now passes 309 assertions.

Product Yosys HX and nextpnr boardless runs were repeated with native handles held through WSL; both passed with the existing pinned outputs and identities. Product cancellation probes still refused staged input/runtime write, rename and directory substitution. The tested runtime-root swap window is closed for this NTFS junction case. A race in an ancestor above the private stage root, volume/device alias manipulation and privileged raw-volume replacement remain NotRun and must not be inferred from this probe.

    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore

The reported test is: “staged runtime leases reject writes and path renames; forced junction substitution between check/open is rejected”.

## Native UI replay with no-follow runtime leases · 2026-11-25

Rebuilt the current dirty UIv2 x64 apphost into %TEMP%\cw-stage8-native-nofollow-e2e and ran the existing Windows UIA acceptance against samples\HybridCPU\studio.project.json plus external-tools.local.json. Build: 0 errors, 63 warnings. Native E2E passed passive startup (no implicit EDA), opened Physical Design, selected scalar_addw_preview, completed and repeated Yosys HX, cancelled nextpnr without utilization output, then completed and repeated nextpnr with pinned candidate metrics and Unmapped lineage. This confirms the Windows native no-follow runtime handles remain compatible with actual UI-driven Yosys/nextpnr execution, not only the command-line product probes.

The no-follow regression specifically forces a junction swap between path check and native open and rejects it. The path above the stage root and privileged raw-volume/device aliases remain outside this evidence.

## Stage-ancestor junction substitution · 2026-11-25

Added resolved-path verification for every native runtime/stage handle using GetFinalPathNameByHandleW. The opened directory's normalized final path must equal its canonical expected path; a handle opened through a parent junction is rejected even though the final stage directory itself has no reparse attribute.

The deterministic smoke moves the checked stage parent aside and inserts an NTFS junction to a different parent immediately before opening the stage root. Native open reaches the alternate ordinary stage directory, but the resolved handle path differs and the lease refuses before any EDA process. Together with the forced runtime-root swap test, ToolProviders smoke now passes 310 assertions.

After this change, actual pinned Yosys HX again completed (32 SB_LUT4, 31 SB_CARRY, 0 registers) and boardless nextpnr again completed/repeated (34/7680 ICESTORM_LC, 128/256 SB_IO, same report/ASC hashes). The UI-driven native acceptance is being replayed against this exact build. A swap in ancestors above the stage root's test base, DOS device/volume aliases, and privileged raw-volume mutation remain NotRun; path resolution uses a DOS volume path and fails closed on a differing resolved path.

**Current resolved-path build native acceptance · 2026-11-25:** Rebuilt current UIv2 x64 apphost and reran NativeE2E after adding GetFinalPathNameByHandleW equality checks. PASS: passive sample/profile open, explicit top, two Yosys HX results, nextpnr Cancel without utilization, then completed and repeated nextpnr with pinned candidate metrics/Unmapped lineage. Incremental apphost build: 0 errors; NativeE2E build: 0 errors; UIv2 smoke: 1,123 checks. The full ToolProviders smoke immediately before this UI replay passed 310 assertions. Thus the current no-follow plus resolved-path implementation works through the native UI. Only aliases above the test base, device/volume aliases, and privileged raw-volume changes remain NotRun.

## DOS drive alias inventory and refusal · 2026-11-26

The host inventory showed C: as the only mounted filesystem drive, two additional fixed volumes with no mount points, and no pre-existing SUBST mappings. System32\subst.exe is available, and an unused Z: mapping was created without elevation for the smoke. The test pointed Z: at a temporary stage containing a pinned runtime; PinnedRuntimeLease refused specifically because QueryDosDeviceW reported a DOS drive substitution. The test removed Z: in finally. A subsequent drive/alias and temp-fixture inventory showed only C: and the ordinary Temp PSDrive; no Z: mapping or test fixture remained.

SafeToolPaths now permits local HarddiskVolume<N> targets and Volume{GUID} drive mappings and rejects SUBST/nonlocal DOS-device mappings. Combined with no-follow handles, opened-handle final-path equality, forced runtime junction, forced stage-ancestor junction and SUBST drive tests, ToolProviders smoke passes 311 assertions. UIv2 smoke passes 1,123; current native UIA E2E passes passive open, Yosys repeat, nextpnr cancel and nextpnr result/repeat.

Raw volume access was not exercised: two fixed volumes reported by mountvol have no mount points. Privileged raw-volume mutation and device/volume alias cases remain NotRun. The active route does not require mounting those volumes.

## Native UIA through the sample CMD · 2026-11-26

NativeE2E now accepts --sample-cmd <Open-HybridCPU-UIv2.cmd> <studio.project.json> <external-tools.local.json>. It invokes the actual sample CMD and attaches to the new UIv2 window. Current exact command:

    dotnet build tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug
    dotnet run --project tests\CircuitWeave.Studio.UIv2.NativeE2E\CircuitWeave.Studio.UIv2.NativeE2E.csproj -c Debug --no-build -- --sample-cmd (Resolve-Path 'samples\HybridCPU\Open-HybridCPU-UIv2.cmd').Path (Resolve-Path 'samples\HybridCPU\studio.project.json').Path (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path

Pass: sample CMD loaded its configured publication/profile without implicit WSL/EDA, UIA selected scalar_addw_preview, two explicit Yosys HX results appeared, nextpnr Cancel produced no utilization, then completed/repeated nextpnr displayed pinned unqualified metrics and Unmapped lineage. The wrapper and UI process both exited cleanly. This closes native launch/action validation for the documented sample command, not qualification of the design.

## Volume GUID and physical-device path refusal · 2026-11-26

The current C: Volume GUID path and the Windows raw-device namespace were passed to the real Yosys product action with a no-launch runner. Both were rejected as Blocked during runtime-profile path validation; the runner invocation count remained zero and the WSL PID set did not change. No raw device or volume was opened.

Reproduction:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    $volumeAlias = (Get-Volume -DriveLetter C).Path + 'cw-device-alias-probe'
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-device-alias-probe $profilePath $volumeAlias '\\.\PhysicalDrive0'

Pass observed:
- Volume GUID: \\?\Volume{d921b015-4213-42e2-8513-2c022d039ef3}\cw-device-alias-probe
- Physical device: \\.\PhysicalDrive0

This is a path-alias refusal test, not raw-volume I/O. The two additional fixed volumes reported by mountvol still have no mount points; direct privileged/raw-volume mutation remains NotRun.

Follow-up read-only enumeration (2026-11-26): `Get-Volume` exposed one filesystem volume without a drive letter, `\\?\Volume{f7cc034e-5c86-47a4-97da-b4c4f1e50d2d}\` (NTFS, 947,908,608 bytes). `Get-ChildItem -Force` succeeded on its Volume GUID path. A bounded recursive filename-only search visited three entries and found no OpenROAD/OpenSTA, Liberty/LEF, Sky130 or ASAP7 names. This establishes ordinary filesystem enumeration access for that volume; it does not test raw-device access, write access, or the second fixed volume reported by `mountvol` (which `Get-Volume` did not expose in this query). No files were opened for content and no volume was modified. ASIC collateral remains unavailable through the checked profile/package search and this one volume's visible namespace.

## 8.3 short-name alias refusal · 2026-11-26

`GetShortPathNameW` returned a distinct path for the pinned runtime directory: `C:\Users\Yuriy\Desktop\CIRCUI~1\samples\HYBRID~1\YOSYS-~1`. Passing this alias to the actual Yosys WSL product action with the no-launch runner returned `Blocked`; invocation count stayed zero. The final opened-handle path check detects that the alias resolves to a different canonical name. No WSL process was started and no files were changed.

Reproduction:

    $profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
    # GetShortPathNameW(runtimeDirectory) => C:\Users\Yuriy\Desktop\CIRCUI~1\samples\HYBRID~1\YOSYS-~1
    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-device-alias-probe $profilePath 'C:\Users\Yuriy\Desktop\CIRCUI~1\samples\HYBRID~1\YOSYS-~1'

The shared probe also checks Volume GUID and raw-device aliases. This covers this host's available 8.3 spelling only; it does not exhaust filesystem aliases or privileged namespace mutation.

## Ancestor-above-test-base reparse race · 2026-11-26

Extended `PinnedRuntimeLeaseSmoke` with a deterministic swap one directory above the stage test base. At the callback boundary after component checks and before `CreateFileW`, the test renames that ancestor and replaces it with an NTFS junction to a parallel tree containing different bytes. The no-follow handle's resolved-path comparison rejects the redirected staging-root open. The fixture restores the original ancestor and removes its temporary tree. Full ToolProviders smoke passes **312 assertions** with this additional case; Windows symlink creation itself remains skipped where the separate Icarus symlink fixture lacks privilege. This covers ordinary unprivileged junction substitution at the tested depth, not kernel/admin namespace changes.

## Pinned SKY130 HD Liberty area action · 2026-11-26

Added the upstream SKY130 HD typical-corner Liberty asset to the optional Yosys runtime map: 12,800,135 bytes, SHA-256 `EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9`, source OpenROAD Flow Scripts commit `7aee0ab06c2d77b794ed8ae8f21883af676ce8d0`, Git blob `5773657fe730d984ac06726d0addfdad80395b9b`. The full profile identity with this extra pin is `BEA40DBD6918942D0FFD669F0FEF1F5E0DF6439D9232B93FF2B7086DA76A7966`. Generic and iCE40 runs capture/copy only their original required keys; the new explicit area mode includes and leases the Liberty file.

Actual product-host command (the mode is repeated twice, and each run checks the exact input/runtime/library pins and Yosys stat JSON):

    dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke --no-restore -- --yosys-wsl-sky130-area-experiment (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path (Resolve-Path 'samples\HybridCPU\scalar_addw.sample.sv').Path scalar_addw_preview (Join-Path (Resolve-Path 'samples\HybridCPU\physical-experiment\asic').Path 'sky130hd-area-stat.json')

Pass: `scalar_addw_preview` mapped to 150 cells / 17 SKY130 HD cell types, Liberty area `982.192 µm²`; repeated stats SHA-256 `13DE98C9BCA2135D1C1D459F45170067B1A5EAF64A3C8D422FAA8D22695856C0`. The Yosys ELF SHA is `30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`; source SHA is `DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4`. The sample-only report is kept outside `studio.project.json` at `samples/HybridCPU/physical-experiment/asic/sky130hd-area-stat.json`.

The Liberty scale was cross-checked read-only against the matching merged LEF from the same upstream commit: `sky130_fd_sc_hd__a2111o_1` Liberty area `11.2608` matches LEF dimensions `4.14 µm × 2.72 µm = 11.2608 µm²`. UIv2 summary labels this as pre-placement mapped standard-cell area at typical 25 °C / 1.80 V. No SDC, load/drive assumptions or placement was supplied; timing, power, P&R, DRC/LVS, signoff and producer lineage remain NotRun/Unmapped. The upstream PDK marks its release an experimental preview; see [the sample ASIC experiment record](../../samples/HybridCPU/physical-experiment/asic/README.md).

Follow-up compared all 17 distinct cell types in the saved Yosys statistics report against the same-commit merged LEF: **17/17 Liberty cell area values exactly matched `SIZE width × height` in µm²** within 1e-6. The sample now keeps exact `sky130hd/lock.json` provenance plus the matching `.tlef` and merged `.lef` collateral for future work; the runtime profile stages only the Liberty file for this Yosys area action. The LEF files do not imply that OpenROAD was installed or run.

## Physical tool/runtime inventory refresh · 2026-11-26

PATH and the active local profile contain no OpenROAD, OpenSTA or STA action/pin. A targeted package search for OpenROAD/OpenSTA/STA, Sky130, Liberty and LEF found only the existing behavioral sky130_fd_sc_hd.v example; no Liberty/LEF technology collateral is available. Thus installing another ASIC executable would still not enable a defensible area/STA route. The current practical route remains pinned Yosys iCE40 HX plus pinned nextpnr-ice40 boardless experiment, with all metrics unqualified and no ASIC area/power claim.

## OpenROAD package and floorplan/place probe · 2026-11-26

The earlier PATH/profile inventory above remains an accurate snapshot of the original Ubuntu 26.04 distribution. Follow-up found an official OpenROAD prebuilt for Ubuntu 24.04 and registered a separate `Ubuntu-24.04` WSL distribution, leaving `Ubuntu` untouched. OpenROAD package version `26Q2-1164-g08f67ee5ec` has SHA-256 `F3F1EEAA18F327503F72CC45DCEF5B1514EC2E89726EC53B4553BF4F951168A3`; installed `/usr/bin/openroad` SHA-256 is `FCD7DCFC37D329BD43A7EDE75805319A2E70E6879DA11D42B4FD1C2E50E645C3`. The separate distro's 569-package manifest and explicit runtime lock are under `samples/HybridCPU/physical-experiment/asic/`.

The pinned sample command stages and verifies all 297 Yosys runtime files plus the RTL, Liberty, technology LEF, and merged cell LEF into a read-only temporary WSL directory; each tool process has a 180 s timeout, 4 GiB address-space limit, 180 s CPU limit, 100 MiB per-file output limit, 32-process limit, and one OpenROAD worker. Two successful fresh runs yielded byte-identical mapped netlist, metrics, DEF, and ODB. All 150 cells were legally placed with no placement failures; mapped-cell area was 982.192 µm² and arbitrary test-core area/utilization were 7,807.488 µm² / 12.5801%. The design still has no SDC; the nominal 100 × 100 µm die and 5 µm margin are test settings. Routing, timing acceptance, power, GDS, DRC/LVS, signoff, producer lineage, and UIv2 OpenROAD invocation remain NotRun/Unmapped. See [the sample report](../../samples/HybridCPU/physical-experiment/asic/openroad-place-probe-report.json) and [the roadmap follow-up](../roadmap/External_Tools_Integration_Queue.md).

### Writable scratch recheck · 2026-11-26

Production OpenROAD bubblewrap now uses two independently bounded 64 MiB tmpfs mounts (`/tmp`, `/output`). ToolProviders smoke verifies the exact sandbox argv. The full sample UI NativeE2E and repeatable product-host run both passed after the mount limit was introduced; the output remains `CompletedUnqualified` / `Unmapped`. Limits are memory-backed and inside the 4 GiB cgroup, while pinned runtime staging and output capture are separately byte-bounded; there is no host disk quota. Raw-device I/O, elevated device-volume mutation and randomized/kernel-level alias/reparse stress remain NotRun. See [EXT13 scratch recheck](EXT13_Physical.md#openroad-writable-scratch-bounds-and-full-ui-repeat--2026-11-26) and the [experiment README](../../samples/HybridCPU/physical-experiment/asic/README.md).

## Live Icarus wall-timeout path · 2026-11-26

The current product host was exercised with the pinned Icarus runtime and deliberately nonterminating testbenches at reduced 10 s and production 120 s wall limits, production `RLIMIT_CPU=90 s`, and production cgroup memory cap. The exact staged loader→VVP argv was observed; runs were refused without admitting checks and observed WSL processes exited. CPU cleanup measured 95.37 s in cgroup `cpu.stat` before exit 137/Killed. Four VVPs triggered `memory.max=4 GiB` with `oom_kill=5`; cleanup removed the group. A 10 s three-VVP production-quota probe recorded 28 throttled periods / 2.79 s throttled time; sustained full-duration saturation remains `NotRun`. See the exact replay and receipts in `samples/HybridCPU/physical-experiment/icarus-wsl/README.md`.

**Production Icarus aggregate CPU quota · 2026-11-26:** A 10 s three-VVP probe used the pinned runtime under production `cpu.max=200000 100000`. cgroup `cpu.stat` recorded 28 throttled periods / 2,792,207 μs; the host withheld results, cleaned up, and observed WSL process exit. This verifies actual quota throttling. Sustained full-duration saturation remains `NotRun`. See the receipt and command in the [Icarus experiment record](../../samples/HybridCPU/physical-experiment/icarus-wsl/README.md).

## Live isolation and UI replay after cgroup cleanup retry · 2026-11-26

Current dirty Studio worktree HEAD is `d4e4684ad6bf6e153600c4cf00f9ed7a316b5388`; active sample profile SHA-256 is `7172BE1B992DD84566D4508969123796E47EA8313987D1E0CC082DECDB391CEF`. After adding the bounded cgroup `rmdir` retry, the pinned Yosys product-host checks were repeated:

- Broad-ACL outside include: the Windows `System32\drivers\etc\hosts` file is readable by All Application Packages and All Restricted Application Packages. The real WSL/bubblewrap action returned the Yosys `Can't open include file` diagnostic, `Blocked`, and no JSON or outside content.
- Four source include path spellings to an existing host sample (`/mnt/c`, `/mnt/C`, `//mnt/c`, `C:/`) each returned `Blocked` without JSON/content.
- Missing pinned WSL/bubblewrap runtime returned `Blocked` before any process invocation.
- A 512,000-bit synthetic XOR generated `std::bad_alloc` under the injected 96 MiB per-process address-space cap; no JSON was returned. An 8,000-bit synthetic XOR exceeded the bounded output capture and returned `OutputLimitExceeded` without JSON.
- During live Yosys invocation, write, file rename and directory substitution attempts against both staged source and copied pinned runtime were refused. Cancellation returned `Cancelled`; no JSON was admitted and cgroup cleanup was confirmed.
- The production 20 s Yosys timeout and injected nested-cgroup cleanup-failure evidence are recorded in [EXT13](EXT13_Physical.md#live-product-yosys-production-wall-time-refusal--2026-11-26) and the [timeout receipt](../../samples/HybridCPU/physical-experiment/results/yosys-live-wall-timeout-20261126-092040.json).

The full sample-CMD NativeE2E was rebuilt and rerun after the cleanup change: passive startup added no known EDA process; explicit/repeated Yosys HX passed; nextpnr cancellation returned no utilization, then successful/repeated HX8K mapping passed; SKY130 HD area mapping and Yosys→OpenROAD placement/virtual-clock STA passed twice with matching identities. UIv2 pure smoke passed 1129 checks and EXT13 Physical passed 45 assertions (`native EDA invocations: NOT RUN`). Exact experiment values and qualification limits are in [the NativeE2E replay record](../../samples/HybridCPU/physical-experiment/results/native-e2e-sample-cmd-20261126.md).

Commands from the Studio repository root:

```powershell
$profilePath = (Resolve-Path 'samples\HybridCPU\external-tools.local.json').Path
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug --no-build -- --yosys-wsl-broad-acl-include-probe $profilePath
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug --no-build -- --yosys-wsl-path-alias-probe $profilePath alias_probe
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug --no-build -- --yosys-wsl-missing-isolation-probe $profilePath
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug --no-build -- --yosys-wsl-output-cap-probe $profilePath
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug --no-build -- --yosys-wsl-inflight-cancel-probe $profilePath
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Debug --no-build -- --yosys-wsl-memory-cap-probe $profilePath
```

Symbolic-link probes requiring host privilege, raw device/volume access, and randomized kernel-level alias/reparse races remain `NotRun`. This evidence verifies the exercised WSL/bubblewrap boundary on this machine; it does not claim resistance to every Windows kernel/device path or race.

The same post-fix run repeated the Windows runtime alias matrix: eight actual-machine path spellings (GLOBALROOT, NT device path, DOS object path, Win32 and extended C: paths, current Volume GUID, current 8.3 short name, and PhysicalDrive0) were each refused before any WSL process. The probe is documented in [the alias record](../../samples/HybridCPU/physical-experiment/asic/WINDOWS-DEVICE-ALIASES-2026-11-26.md). It validates path refusal only; raw-device bytes and elevated writes were not accessed.

## Current symlink test privilege state · 2026-11-26

The full ToolProviders Smoke was rerun on the current build and passed **312 assertions**. Its symlink-specific negatives reported `SKIP`: Icarus snapshot symlink, nextpnr Python symlink, dangling output symlink, symlink executable, and profile override reparse cases. The current `whoami /priv` listing does not include `SeCreateSymbolicLinkPrivilege`; the Developer Mode `AppModelUnlock` properties are absent. A one-off temp symlink creation attempt was rejected by the execution policy before the shell ran, so no symlink fixture was created. Existing forced NTFS junction/reparse substitution probes remain passed and cover runtime, stage, and ancestor-above-test-base replacement; they do not substitute for a real symbolic link negative.

To unblock the skipped tests, run them in a Windows session with Developer Mode symlink creation enabled or a token granted `SeCreateSymbolicLinkPrivilege`, then rerun ToolProviders Smoke. This machine configuration was not changed. Separately, raw-volume read/write testing requires an accessible mounted volume/device and appropriate elevation; the no-launch alias refusal probes do not test raw device I/O.

**Sequential Stage 8 smoke replay · 2026-11-26:** On Studio HEAD `d4e4684ad6bf6e153600c4cf00f9ed7a316b5388`, `dotnet run --project tests\CircuitWeave.Studio.UIv2.Smoke -c Release` passed **1,129** checks and `dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -c Release` passed **312** assertions. `dotnet run --project tests\CircuitWeave.Studio.EXT13.Physical -c Release` passed **45** assertions when rerun sequentially. The initial parallel compile attempt failed because multiple MSBuild processes contended for shared Release `obj` DLLs; no source issue was observed, and the sequential retry passed. Full sample-CMD NativeE2E and product-host isolation evidence remain recorded above. Producer publication is still blocked as recorded in the [current Core consumer audit](../../samples/HybridCPU/physical-experiment/results/core-publication-consumer-audit-20261126.md#current-core-head-publication-attempt--2026-11-26).

## Current WSL Yosys boundary replay · 2026-11-27

The current active profile passed the real broad-ACL external-include negative (Windows hosts file), all four available WSL/drive spellings of an outside include, missing-runtime refusal before launch, in-flight staged-input/runtime mutation denial plus cancellation/cleanup, bounded-output refusal, and a 64 MiB aggregate-memory OOM/cleanup probe. The current sample-CMD positive path also ran explicit Yosys HX on the pinned staged manual RTL and repeated it. This validates the exercised WSL2/bubblewrap host only; privileged raw-device and symlink cases remain NotRun. Windows AppContainer source execution remains disabled. Exact tree/profile/tool pins, commands and results: [Yosys boundary recheck](../../samples/HybridCPU/physical-experiment/results/yosys-wsl-boundary-recheck-20261127.md).
