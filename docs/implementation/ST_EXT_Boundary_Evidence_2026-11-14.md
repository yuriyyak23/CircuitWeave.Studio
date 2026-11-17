# Boundary evidence: свежая проверка, 2026-11-14

Источник: текущая Windows-копия; отсутствие commit identity для этого содержимого означает, что результаты нельзя приписывать remote SHA. Профиль `%LOCALAPPDATA%\CircuitWeaveStudio\external-tools.local.json`; секреты или содержимое пользовательского проекта в probes не использовались. .NET SDK `11.0.100`. Ограничения и будущая модель — [threat model](../roadmap/external-tools-isolation-evidence/THREAT_MODEL.md).

Из корня проекта, PowerShell (сборка текущих исходников, без restore):

```powershell
$p = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$s = $p.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore -- --slang-pinned-version $s.executable $s.sha256
$y = $p.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $y.executable $p.yosysRuntime.libraryDirectory --blocked
```

Оба exit 0. EXT01: scripted multifile/LSP controls, stale и mutation refusal, case-sensitive положительный контроль и отказ case aliases; сам scripted набор сообщает `real EDA NOT RUN`. Отдельно фактический pinned slang-server `--version` дважды прошёл AppContainer и unsafe action был отклонён. Сборка выдала четыре CA1416 warning. EXT02: runtime identity `5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`, Yosys и восемь DLL, `-V` дважды; source action и script/plugin/Tcl/Python/inline hooks отклонены до запуска. Положительный контроль на фактическом pinned Yosys `0.70+368` выполнил фиксированный Temp `.ys` и создал marker; тот же утверждённый `-s` через runner отказал до запуска, создание marker и перезапись sentinel отсутствовали. Проверены DLL/PE/name negatives и cancellation; одна CA1416 warning. Temp fixtures принадлежат harness и удаляются им; постоянный evidence artifact этих запусков — эта запись и воспроизводимые test sources, сырые logs отдельно не сохранены.

В соответствии с checkpoint profile pin slang-server SHA-256 `B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3`, Yosys executable `D97C400B77E048B1EC4578FAFFED4C6D40C33BEFB2AAE30AD82AF85F635ADF41`; тесты сверяют текущие bytes с profile/runtime identity. Вывод предыдущего version probe slang `0.3.1+2ad996f`; текущий harness подтверждает version по ожиданию, но не печатает её здесь. Данная проверка не устанавливает полную provenance инсталляции.

Read-only readiness: `Containers-DisposableClientVM`, `Microsoft-Hyper-V-All`, `HypervisorPlatform` = 2; `VirtualMachinePlatform` = 1; `HypervisorPresent=False`; WindowsSandbox.exe отсутствует. Никакие системные компоненты не включались. Это не проверка будущего guest. Snapshot/aliases, network, процессы, races, crash и recovery в новой boundary не выполнялись. Старый AppContainer outside-read counterexample не устранён этими admission checks. Source execution остаётся **Blocked**.

## Независимый review и повтор контрпримеров

Другой reviewer пересобрал текущий source и повторил следующие probes с тем же profile, что в командах выше:

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $y.executable $p.yosysRuntime.libraryDirectory --outside-include-probe
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Debug --no-restore -- --slang-outside-probe $s.executable $s.sha256
```

Оба exit 1 вследствие обнаруженного нарушения boundary. Для Yosys положительные контроли staged include и точного внешнего файла на host прошли; AppContainer прочитал внешний AAP-readable include и выдал marker cell. Для Slang прошли staged include и host control точного внешнего AAP-readable файла; AppContainer также прочитал его. Debug-only Slang probe обходит только product enablement guard для исследования; Release seam отсутствует. В Slang probe direct/hardlink/8.3/junction случаи показали ACL denial, но device namespace **inconclusive**: host positive control не разрешил include. Нельзя считать его отказом boundary. Временные fixture принадлежат harness и удаляются им; отдельные сырые журналы не сохранены.

Review модели указал на необходимость подтверждённого `Destroyed`, recovery до создания guest, привязки approval и результатов к run/manifest/runtime/image, повторной сверки после передачи, и host validation output. Требования внесены в threat model; это проектные требования, а не утверждение о реализации. Доказательства новой boundary и независимый полный повтор её матрицы отсутствуют.

## Fresh MXC process, cancellation and output-quota research (2026-11-14)

Из текущего snapshot, SDK `11.0.100`, команда из корня проекта:

```powershell
$p = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$s = $p.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests\CircuitWeave.Studio.EXT01.MxcProbe\CircuitWeave.Studio.EXT01.MxcProbe.csproj -c Release --no-restore -- $s.executable $s.sha256
```

Exit 0. Фактический Slang SHA сверяется с AppData pin `B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3`. Прошли синтетические selected-include и cross-file navigation positive controls; approval refusal до запуска; stale snapshot refusal; внешний include diagnostic; wrong server-version refusal. Cancellation probe дождался запуска MXC root process, отменил duplex request и проверил статус `Cancelled` и отсутствие живого root PID. Cumulative stdout quota приняла ровно лимит в 4 bytes, отказала на следующем read и повторно отказала через poisoned stream. Harness вывел: `C:-only deny is bypassable on other volumes; isolation and RTL verification NOT QUALIFIED`.

Пределы: это MXC research harness, явно не квалифицированный для недоверенных проектов и не production boundary; запуск Slang производится в MXC, не в disposable Windows guest. Команда с двумя аргументами не включает helper launcher или реальные child-process flood fixtures; `JobPolicyLauncher.exe`, `ChildPolicyLauncher.exe` и `OutputFlood.exe` отсутствуют в текущем snapshot. Поэтому descendant termination/inheritance, реальные stdout/stderr flood и job containment этой командой не проверялись. Snapshot/path/network/crash recovery также не закрыты. Source execution остаётся **Blocked**.

## Follow-up: MXC launcher/flood fixtures (2026-11-14)

Исследовательские native fixtures `ChildPolicyLauncher.cpp`, `OutputFlood.cpp` и `OutputFlood.cpp` с `FLOOD_STDERR` собраны локальным MSVC 14.52.37025 и Windows SDK 10.0.26100.0 из исходников harness. SHA-256: child launcher `502980975824A0A58AB2DA9EA7D354A210C73B4B235E1EDFE3F509200EA2CB17`, stdout flood `414868006EF0538D6B7CCD1064BCFA519B3A6DEEFBA0CE1A270E5327F7263303`, stderr flood `873A01D02E9298D4B60178E05D77CF82C7ADDED440D5FD094BEE1F76A95771ED`. Перед запуском копии сверены по hashes; проба вызывалась с фактическим slang pin из AppData.

Набор с fixtures завершился exit 1 и `BackendError: writing to the sandbox stream failed` как при размещении fixtures в отдельном `%LOCALAPPDATA%\Temp\cw-mxc-task-20261114`, так и из уже использованного harness `bin\ResearchFixtures`. Ни `PASS ... child`, ни flood assertions не наблюдались. После запуска `Win32_Process` не обнаружил живых slang/launcher/payload/flood процессов, а probe не оставил `cw-mxc-probe-*` install temp directory. Это **inconclusive backend failure**, не подтверждение quota или descendant cleanup.

Попытка собрать `JobPolicyLauncher.cpp` текущим MSVC отдельно завершилась compile error C2664: `CreateProcessW` получает `const wchar_t*` для изменяемого command line; fixture не менялся и не запускался. Базовый MXC набор без launcher ранее проходил. Даже успешный результат этих probes квалифицировал бы только исследовательский MXC runner, не disposable Windows boundary.

## MXC launcher/flood harness repair attempt (2026-11-14)

Review of current test sources found three fixture wiring defects: `DrainAsync` treated the first stderr line as the PID line although `ChildPolicyLauncher` prints a banner first; flood runner copied the binary under `payload.exe` although `OutputFlood.exe` writes its own executable name; and launcher arguments were hardcoded to `--lsp` even for a synthetic flood payload. The research harness now scans stderr lines for the PID marker, accepts an explicit payload filename and launcher mode, and FloodProbe supplies the flood executable basename with `--version`. These changes affect only `tests/CircuitWeave.Studio.EXT01.MxcProbe`, not production runner/policy.

Rebuilt Release base harness against exact pinned Slang: exit 0 with prior selected include/navigation, stale/approval/version refusal, cancellation/root termination and stdout quota controls. Then rebuilt with the repaired sources and reran the supplied child/stdout/stderr fixtures. It still exited 1 with `BackendError: writing to the sandbox stream failed` before any child/flood PASS line; therefore those assertions remain unobserved and unqualified. After failure, process query found no live matching slang/launcher/payload/flood processes and no `cw-mxc-probe-*`/`cw-mxc-flood-*` temp directories. Fixture copies remain in workspace `tests/.../bin/ResearchFixtures`; hashes match those previously recorded. Earlier removal attempts were rejected by the execution policy; cleanup remains outstanding. MXC is still not a production boundary and source execution remains Blocked.

## Fresh MXC volumes and loopback/process controls (2026-11-14)

### Volumes and aliases

Compiled `OpenProbe.cpp` with MSVC 14.52.37025 / Windows SDK 10.0.26100.0; SHA-256 `22991EEF69CCBCC3B21DE1B77F360C40D2DB4D5B94CD4A14D2F9BE22BF4A7330`. Host positive controls opened selected harmless read-only targets `C:\Windows\win.ini` and `D:\Windows\win.ini`.

```powershell
$probe = Join-Path $env:TEMP 'cw-ext01-volume-probe-20261114\open-probe.exe'
$hash = (Get-FileHash $probe -Algorithm SHA256).Hash
dotnet run --project tests\CircuitWeave.Studio.EXT01.MxcVolumeProbe\CircuitWeave.Studio.EXT01.MxcVolumeProbe.csproj -c Release --no-restore -- $probe $hash 'C:\Windows\win.ini' 'D:\Windows\win.ini'
```

Exit 0. Stage control passed; C root denied with `ERROR_ACCESS_DENIED`; D root and `\\?\D:` escaped C-only deny (error 0) and were denied when both roots were configured (error 5). Volume GUID, Win32 device drive path and stage directory junction had the same observed 0/5 pair with host positive controls. File symlink was skipped because link creation/host control failed with `IOException`; no denial is inferred. Harness deleted the per-run stage and junction. This confirms specific MXC policy escape cases, not production boundary, arbitrary aliases, or all volumes.

### Loopback and child process

Compiled `Probe.cpp` with MSVC 14.52.37025 / Windows SDK 10.0.26100.0 and `ws2_32.lib`; fixture SHA-256 `33962B069A91747EEE4CD2E8908B76F6B314821D2156FE6799B42457F9B64F1E`.

```powershell
$probe = Join-Path $env:TEMP 'cw-ext01-process-probe-20261114\probe.exe'
$hash = (Get-FileHash $probe -Algorithm SHA256).Hash
dotnet run --project tests\CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe\CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe.csproj -c Release --no-restore -- $probe $hash
```

Exit 0. Host positive control: child created, exit 42; loopback connected, error 0. MXC: child also created and exited 42; loopback returned Winsock 10013. Thus this experiment shows child creation permitted and this IPv4 loopback connect denied under its tested policy. It does not prove general ingress/egress, DNS, IPv6, descendants, inherited handles, detached processes or production cancellation/tree cleanup. The harness-owned MXC stage was removed; no probe process or `cw-mxc-process-network-*` / `cw-mxc-volume-probe-*` stage remained. Both fixture EXEs remain only in named task temp directories. Source execution stays **Blocked**.

### Process/job/network lifecycle with job guard (2026-11-14)

Built `Probe.cpp` and `JobGuardLauncher.cpp` with MSVC 14.52.37025 / Windows SDK 10.0.26100.0; fixture SHA-256: probe `33962B069A91747EEE4CD2E8908B76F6B314821D2156FE6799B42457F9B64F1E`, job guard `0EAD7F64E7B6C88A926A5530C6F7542A7B45F12DAF19C94D88BE5D171AAFA3FC`.

```powershell
$d = Join-Path $env:TEMP 'cw-ext01-process-probe-20261114'
$probe = Join-Path $d 'probe.exe'; $guard = Join-Path $d 'job-guard.exe'
$ph = (Get-FileHash $probe -Algorithm SHA256).Hash
$gh = (Get-FileHash $guard -Algorithm SHA256).Hash
dotnet run --project tests\CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe\CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe.csproj -c Release --no-restore -- $probe $ph $guard $gh
```

Exit 0. Host/MXC direct controls: child exit 42 in both; host loopback success (0), MXC loopback Winsock 10013. With one-process job limit, child creation failed with `ERROR_NOT_ENOUGH_QUOTA` 1816 on host/MXC. Breakaway allow positive control succeeded on host (0/42); breakaway deny returned `ERROR_ACCESS_DENIED` 5 with zero child exit on host/MXC. Lifecycle controls passed: independent retained-handle observer saw payload termination after host owner kill and after MXC owner kill; MXC job kill-on-close passed; explicit MXC `Kill()` and harness cancellation callback both stopped observed owner and payload within five seconds. Harness run also reported no warnings and bounded completion.

Post-run process query found no `probe.exe`/`job-guard.exe`; harness-owned `cw-mxc-process-network-*` stage was absent. This is research fixture and one tested MXC/job configuration. It does not establish production broker behavior, all descendants/breakaway/process APIs, all inherited handles, network DNS/UDP/IPv6/remote paths, or a disposable OS boundary. Source execution remains **Blocked**.

## Fresh shared-runner handle inheritance and environment control (2026-11-14)

Built `JobHandleInheritanceProbe.cpp` with MSVC 14.52.37025 / Windows SDK 10.0.26100.0; SHA-256 `50DCEB70EF5D5F35DA5D6E472ADA34787BB4F5BF46339991F78D55F12EE94131`.

Host positive/negative controls:

```powershell
$exe = Join-Path $env:TEMP 'cw-ext01-handles-20261114\job-handle-probe.exe'
& $exe
```

Exit 0: non-inheritable job handle produced child exit 43; inheritable job handle produced exit 42; broad inherited event was signalled and independently observed; handle query reached child; explicit handle list transmitted allowed event and excluded unrelated event.

Then ran the current Release shared AppContainer harness:

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore -- --handle-list-appcontainer $exe
```

Exit 0. The fixed native fixture launched; undeclared stage entry was refused; two unrelated inheritable event handles queried by the fixture returned `STATUS_INVALID_HANDLE`, while shared runner allowlisted its three stdio handles. Environment control observed marker vars and PATH on host; AppContainer observed no host/launch marker or PATH, did observe SystemRoot, and resolved USERPROFILE/APPDATA plus LOCALAPPDATA/TEMP/TMP within launch stage. Test build emitted four CA1416 warnings. Post-run checks found no fixture process or matching AppContainer/MXC stage. This is direct evidence for this fixture and shared one-shot AppContainer runner only; it does not prove persistent Slang duplex inheritance, all handles/processes, or overall filesystem boundary. Source execution remains Blocked.

### Repeat handle inheritance run and artifact state (2026-11-14)

Repeated host controls and shared Release AppContainer harness using the same fixture SHA `50DCEB70EF5D5F35DA5D6E472ADA34787BB4F5BF46339991F78D55F12EE94131`; both commands completed with exit 0. Host observed non-inheritable job handle refusal (child exit 43), inheritable job handle acceptance (42), broad inherited event signal, and explicit handle-list allow/exclude behavior. AppContainer shared runner again refused two unrelated inheritable event handles with `STATUS_INVALID_HANDLE`; environment checks passed (no marker vars/PATH, SystemRoot present, profile/temp paths within stage). Full harness also repeated EXT01 scripted LSP cases; it states real EDA not run. No probe processes remained.

Cleanup audit: helper EXEs built during prior MXC child/flood attempt remain in `tests/CircuitWeave.Studio.EXT01.MxcProbe/bin/ResearchFixtures` with hashes `502980975824A0A58AB2DA9EA7D354A210C73B4B235E1EDFE3F509200EA2CB17`, `414868006EF0538D6B7CCD1064BCFA519B3A6DEEFBA0CE1A270E5327F7263303`, and `873A01D02E9298D4B60178E05D77CF82C7ADDED440D5FD094BEE1F76A95771ED`. Additional copies exist under `%LOCALAPPDATA%\Temp\cw-mxc-task-20261114`. Addressed removal commands were rejected by the execution policy, so cleanup is explicitly **not verified**. These files are inert synthetic fixtures and were not consumed by the shared AppContainer test. This runner result remains limited to this fixture and one-shot AppContainer path; source execution stays **Blocked**.

## Fresh pinned Slang/Yosys outside-include counterexample rerun (2026-11-14)

### Slang

```powershell
$p = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$s = $p.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Debug --no-restore -- --slang-outside-probe $s.executable $s.sha256
```

Exit 1 intentionally due reproduced violation. In-stage selected include positive control passed. Direct outside, hardlink alias, 8.3 alias and directory junction cases observed `Access is denied`; exact external host/AppContainer AAP grant positive-control pair then confirmed the pinned Slang AppContainer consumed the outside header and returned the marker-dependent definition. Unsafe Windows system-file URI remained blocked by the product's selected-source validation. Device namespace was **inconclusive**: although host `CreateFile` positive control opened the path, pinned Slang host did not resolve its own include syntax (`no such file or directory`), so no boundary denial is inferred. Test build emitted four CA1416 warnings. The probe's expected counterexample exit code is 1.

### Yosys

```powershell
$y = $p.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $y.executable $p.yosysRuntime.libraryDirectory --outside-include-probe
```

Exit 1 intentionally due reproduced violation. Runtime identity recomputed as `5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`; pinned executable/eight DLLs matched. In-stage marker include passed; exact AAP-readable outside include host positive control passed; AppContainer Yosys then consumed it and emitted `$not` marker. Existing DLL/PE/name and cancellation controls passed. One CA1416 warning was emitted. These controls confirm the source gate rationale, not qualification of a new disposable boundary.

Post-run process and owned Temp fixture checks found no lingering Slang/Yosys processes and no matching probe directories. No host/system component state was changed. WSL, MXC, AppContainer and LPAC results remain explicitly outside the required production boundary; source execution stays **Blocked**.

## Pinned Yosys Slang-plugin file intake probe (2026-11-14)

The current installed OSS CAD tree contains `share/yosys/plugins/slang.so` (SHA-256 `2B1C4FB05B75A964F8C5D2E64405CBF5FF64B89165E0A2B9BBEFFD454BDDCF19`) and standalone `bin/slang.exe`; no alternate slang plugin was found. Ran the existing opt-in `--plugin-probe` against the profile-pinned Yosys executable and runtime. The probe exited 1 at its required confined staged-file `$not` assertion. Built-in `read_verilog` from the staged file succeeded; `read_slang` by relative and absolute staged file path returned `Unknown error`/`Bad command`; fixed wildcard returned no input files. Positive controls through plugin stdin succeeded for a synthetic `$not` module and package `$and` module. Standalone Slang version probe returned `12.1.0+42710c788`; standalone path-based reads also failed, so these file-path observations do not demonstrate an AppContainer denial and remain a tool/plugin/fixture compatibility failure. Plugin outside-include diagnostic named `win.ini`; because stdin/plugin syntax differs, this is not an independent positive proof that the plugin consumed the exact outside file. Do not treat the incomplete suite as a plugin boundary pass.

After the plugin investigation, reran Yosys `--blocked` against the same installed runtime: exit 0, identity `5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`; actual `0.70+368 -V` twice; source action and script/plugin/Tcl/Python/inline hook injection refused prelaunch; fixed Temp `.ys` positive control created marker; same approved `-s` was refused before marker creation and preexisting sentinel overwrite; DLL/PE/name and cancellation checks passed. Plugin probe cleanup found no `cw-yosys-plugin-probe-*` directory and no live Yosys/Slang process. No product gates changed; source execution stays Blocked.

## Snapshot/race and pinned formatter lifecycle follow-up (2026-11-14)

Fresh source-built EXT01 Release scripted run with the current pinned Slang completed successfully: multifile snapshot/navigation positive, stale/version/source mutation refusal, project config exclusion, hardlink materialization, malformed/oversized/timeout/request refusal and initialization budget controls; the suite explicitly reports `real EDA NOT RUN`. Exact pinned Slang `--version` was observed twice through AppContainer by the same run. The focused `--stage-mutation-appcontainer <job-handle-probe.exe>` Release run exited 0. It exercised writer and new-entry positive controls, stale SHA and exact-manifest refusal, hardlink/junction replacement races, unchanged external sentinel ACL/bytes, pre-ACL and partial-ACL cancellation, same-leaf replacement, aggregate growth, and successful AppContainer staged read after seal. Four CA1416 warnings were emitted. These are current AppContainer/lease research results; the earlier independent AAP outside-read counterexample remains and this is not a qualified outer boundary.

The formatter lifecycle harness originally passed `test-sandbox` as the expected version although the actual pinned `verible-verilog-format.exe --version` returns `v0.0-4298-g085eef05`; this harness pin was corrected to that exact value. Profile executable SHA-256 is `D8A01A12969DD75ADEFD7302430466C829BDE055878A6C3A0ADCB1941FDD8613` and matches actual bytes. Fresh `--formatter-sandbox-probe` then passed the scripted EXT01 suite but failed before lifecycle assertions: first formatter run returned `ProcessFailed` / `Blocked: external process returned nonzero exit code`. The focused harness currently omits captured stdout/stderr from that exception, so the native formatter confinement positive-control result is inconclusive; timeout/cancel/quota lifecycle cases were not reached. Post-run checks found no `cw-format-sandbox-smoke-*` or `cw-verible-format-*` temp directory and no live Verible process. Next step: adjust only the research harness to include the bounded receipt stdout/stderr in its failure report, then rerun exact pinned formatter host/AppContainer positive and negative controls before interpreting status.

## MXC fixture cleanup and memory-suite deferral (2026-11-14)

The required per-turn cleanup audit re-confirmed prior harness artifacts. `ResearchFixtures` contains only the three locally built synthetic `child-launcher.exe`, `flood.exe`, and `flood-stderr.exe` with hashes recorded above. Two known Temp paths contain the same helper artifacts or prior race fixtures. Owner/content/reparse checks were read-only; addressed file and directory cleanup commands continue to be rejected by the execution policy. Therefore cleanup remains **not performed**. I deferred the independent `--job-memory-appcontainer` crash/recovery suite because it creates additional crash journals/recovery state under `%LOCALAPPDATA%\CircuitWeaveStudio\appcontainer-runs`; running it while known artifacts cannot be cleaned would create more persistent evidence state. No new system state was changed.

The pinned Verible formatter probe was corrected to use its actual version and a real synthetic SystemVerilog input; its format positive control and refusal of `--inplace=true` pass under AppContainer. Its timeout/cancel/quota section remains defective: it invokes the formatter with `WAIT`/`SPAM` sentinels, but those modes exist only in the unrelated `AppContainerProbe.cpp` fixture. The exact Verible action therefore exits `ProcessFailed` before lifecycle assertions. Do not report this as timeout/cancel/quota evidence. Next code step is to split the test responsibilities: retain pinned formatter formatting and unsafe-action refusal, and run WAIT/SPAM against the dedicated native `AppContainerProbe` harness through its own fixed appcontainer runner; then repeat exact pinned formatter and lifecycle controls. Existing source gate remains **Blocked**.

## Pinned formatter and Job Object lifecycle follow-up (2026-11-14)

The focused formatter research harness was corrected to match actual component roles. It now uses the current executable pin/version (`v0.0-4298-g085eef05`, SHA-256 `D8A01A12969DD75ADEFD7302430466C829BDE055878A6C3A0ADCB1941FDD8613`) only for a real synthetic SystemVerilog formatting positive control and explicit refusal of `--inplace=true` even with a bridge grant. Release command `dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore -- --formatter-sandbox-probe <exe> <sha>` exited 0; scripted EXT01 controls, formatter positive and inplace refusal passed. The former `WAIT`/`SPAM` inputs were removed from this formatter harness because they belong to `AppContainerProbe.cpp`, not Verible. No formatter timeout/cancel/quota claim is made by this focused test.

The separate fixed `JobMemoryLimitProbe.cpp` fixture was built with MSVC 14.52.37025 / Windows SDK 10.0.26100.0; SHA-256 `B6607D2B126BA4D0E71DEC771386377C1EED2E05C321AB899D52F8E7F39A6FA0`. Run:

```powershell
$exe = Join-Path $env:TEMP 'cw-ext01-memory-20261114\job-memory-limit-probe.exe'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --job-memory-appcontainer $exe
```

Exit 0. Host committed/released 128 MiB; AppContainer Job Object rejected that allocation under the 64 MiB test ceiling. Zero and >2 GiB limits failed closed before resume. Injected post-create failure killed the job-assigned suspended child and removed exact journal resources; an unexpected journal entry was preserved, then recovery succeeded after removal. Cancellation stopped a 30 s child before deadline. Null and invalid-owner-PID journals remained fail-closed and sentinels survived. Independent worker termination closed Job Object and killed suspended child; abrupt owner death after the first of two staged files recovered runner-owned partial stage while caller/unrelated sentinels survived. Post-run: no `cw-job-crash-*.json`, `cw-job-memory-*`, live fixture/worker process, or entries in `appcontainer-runs`; only old unrelated-by-this-run `cw-stage-race-*` artifacts from previous evidence attempts remain. This verifies selected shared AppContainer runner memory/recovery paths, not persistent Slang session, general broker, or disposable boundary.

Cleanup gap remains: `tests/CircuitWeave.Studio.EXT01.MxcProbe/bin/ResearchFixtures`, `%LOCALAPPDATA%\Temp\cw-mxc-task-20261114`, and two known `cw-stage-race-*` paths contain synthetic artifacts from earlier turns. Read-only owner/content checks were performed; address-specific removal commands were rejected by execution policy. Do not claim their cleanup. Source execution remains **Blocked**.

### Readiness recheck (2026-11-15)

Initial non-elevated `Get-WindowsOptionalFeature -Online` again refused with “The requested operation requires elevation”, but a current read-only `Get-CimInstance Win32_OptionalFeature` inventory did return feature state: `Containers-DisposableClientVM=2`, `Microsoft-Hyper-V-All=2`, `HypervisorPlatform=2`, `VirtualMachinePlatform=1`. The same query observed `Win32_ComputerSystem.HypervisorPresent=True` and `Test-Path $env:WINDIR\System32\WindowsSandbox.exe=False`. Thus the Windows Sandbox and Hyper-V features required here are disabled and the Sandbox executable is absent; the running hypervisor alone does not provide the requested disposable guest. No feature, service, policy, or environment setting was changed. Next concrete step: use a separately provisioned and identified disposable Windows VM (network disabled, no writable host shares, constrained broker) or provision one under explicit authorization, then rerun the roadmap matrix there. Until then, network evidence remains limited to MXC IPv4 loopback and lacks DNS, UDP, IPv6, independent ingress, and remote-egress controls. MXC does not qualify as the requested boundary.

Read-only command used:

```powershell
Get-CimInstance Win32_OptionalFeature |
  Where-Object { $_.Name -in @('Containers-DisposableClientVM','Microsoft-Hyper-V-All','HypervisorPlatform','VirtualMachinePlatform') } |
  Sort-Object Name | Format-Table Name,InstallState -AutoSize
$cs = Get-CimInstance Win32_ComputerSystem
[pscustomobject]@{ HypervisorPresent=$cs.HypervisorPresent; Model=$cs.Model; SandboxExe=(Test-Path -LiteralPath "$env:WINDIR\System32\WindowsSandbox.exe") }
```

The MXC process/network README and fixture were inspected on this date; no new network outcome was claimed and no external destination was contacted. Known synthetic artifact cleanup also remains unverified because prior address-specific deletion was rejected; it is not counted as successful cleanup.

### Release contract and pinned-runtime controls rerun (2026-11-15)

Current source was rerun from the workspace with `dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore`. Exit 0; every scripted assertion passed, including multifile snapshot/navigation, stale and mutation refusals, config exclusion, hardlink materialization, bounds, and case-sensitive alias control. The program explicitly reports `real EDA NOT RUN`; this suite does not test a disposable boundary.

Then the user-profile executable paths were loaded and checked against their exact configured pins before running the controls below:

```powershell
$p = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$s = $p.tools | Where-Object id -eq 'slang-server'
$y = $p.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --slang-pinned-version $s.executable $s.sha256
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-build --no-restore -- $y.executable $p.yosysRuntime.libraryDirectory --blocked
```

Both exit 0. Exact pins matched: Slang `B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3` (`0.3.1+2ad996f`) and Yosys `D97C400B77E048B1EC4578FAFFED4C6D40C33BEFB2AAE30AD82AF85F635ADF41` (`0.70+368`; runtime identity `5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`). Slang's `--version` ran twice in AppContainer and unsafe action was refused. Yosys again executed its fixed `.ys` positive control and created `hook-marker.json`; the same approved source action was refused before launch, leaving marker and sentinel unchanged. Script/plugin/Tcl/Python/inline injection and identity, DLL, PE, executable-name and cancellation controls passed. These do not negate the reproduced outside-read counterexamples and do not close snapshot/runtime boundary evidence. Source execution remains **Blocked**.

Immediately afterward, the exact pinned-runtime outside-read differentials were rerun with their staged and host controls. The Yosys `--outside-include-probe` Release command exited 2 as designed: staged include emitted marker; ordinary-host control consumed exact AAP-readable outside include; pinned Yosys in AppContainer also consumed it and emitted marker (`CONFIRMED BOUNDARY FAILURE`). Identity/DLL/PE/name/cancellation controls passed. The Slang Debug `--slang-outside-probe` command also exited 2 as designed: staged include passed; direct outside, hardlink, 8.3 alias, and checked directory-junction paths were denied; exact outside AAP-readable host positive succeeded; pinned Slang AppContainer then consumed that outside include (`CONFIRMED BOUNDARY FAILURE`). Device namespace remained explicitly inconclusive because the host Slang could not resolve its own path; system-file URI was refused. Both use the AppContainer research/production-shared code path, not the required disposable guest, and preserve the existing blocker. The harness-reported Temp fixtures were removed in `finally`; this does not clean the unrelated historical artifacts listed above.

An independent reviewer then reran both outside-read probes without editing the workspace. Their profile pin checks matched the hashes above; both designed exit-2 counterexamples and positive controls reproduced with the same limitations. The reviewer found no matching tool/test processes or probe Temp directories afterward and found this record's scope statements accurate. This independently confirms the AppContainer counterexample; it does not qualify the unavailable disposable boundary.

## Fixed native lifecycle fixture: timeout, cancellation and stdout quota (2026-11-15)

The previous formatter suite had mixed unrelated `WAIT`/`SPAM` sentinels into a Verible invocation. That lifecycle code was removed from the formatter harness; the pinned Verible test now only formats synthetic SV and refuses inplace mode (Release exit 0, exact version `v0.0-4298-g085eef05`, SHA `D8A01A12969DD75ADEFD7302430466C829BDE055878A6C3A0ADCB1941FDD8613`). Lifecycle tests were added to the shared AppContainer Job Object suite with an explicit fixed synthetic fixture mode in `JobMemoryLimitProbe.cpp`.

Fixture built with MSVC 14.52.37025 / Windows SDK 10.0.26100.0; SHA-256 `209C4602C95474B67B9F5D74C1C291A0A2621A0648EF6E6D96C7856487DD2B88`.

```powershell
$exe = Join-Path $env:TEMP 'cw-ext01-memory-20261115\job-memory-limit-probe.exe'
dotnet build tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore --nologo -v quiet
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --job-memory-appcontainer $exe
```

Build exit 0, four existing CA1416 warnings. Test exit 0. Host positives: 128 MiB committed; `--wait` emitted `waiting` and remained live until externally terminated; `--spam` emitted exactly 32,768 bytes. AppContainer/shared one-shot: 128 MiB commit denied under 64 MiB Job Object ceiling; the same `--wait` was stopped by the runner deadline and by explicit caller cancellation after launch; a 32 KiB `--spam` output was stopped with 4 KiB per-stream quota and reported truncated bounded capture. Invalid memory limits failed closed; injected create failure, unexpected journal entry, cancellation, host crash, null/invalid journals and partial-stage recovery controls passed, preserving caller/unrelated sentinels. This is shared one-shot AppContainer/Job Object evidence, not the persistent Slang duplex path or disposable guest boundary.

Post-run: no fixture process, crash JSON, populated job-memory stage, or run-journal entry remained. A single empty Temp stage from the first failed run, `cw-job-memory-xqtyo04b.suh`, remains; read-only inspection found it empty, current-user-owned, and not a reparse point, but the address-specific removal was rejected by execution policy. Earlier MXC child/flood EXEs and two old `cw-stage-race-*` paths also remain from prior probes. Cleanup is therefore not complete. Source execution remains Blocked.

### Lifecycle/recovery suite repeat (2026-11-15)

Rechecked the fixed `JobMemoryLimitProbe.exe` before execution; SHA-256 remained `209C4602C95474B67B9F5D74C1C291A0A2621A0648EF6E6D96C7856487DD2B88`. Repeated:

```powershell
$exe = Join-Path $env:TEMP 'cw-ext01-memory-20261115\job-memory-limit-probe.exe'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --job-memory-appcontainer $exe
```

Exit 0. The full EXT01 scripted contract suite passed (`real EDA NOT RUN`). Host positive controls again proved 128 MiB allocation, live `WAIT` until external stop, and exact 32 KiB stdout. Shared AppContainer/Job Object controls again proved 64 MiB ceiling rejection, deadline and caller cancellation of `WAIT`, output quota stopping 32 KiB flood at 4 KiB, fail-closed invalid limits, post-create failure termination, unknown-journal preservation/recovery, cancellation, null/invalid-owner journal refusal, forced owner termination, and partial two-file stage recovery while caller/unrelated sentinels survived. Post-run process query found no live fixture process; no crash JSON, populated `cw-job-memory-*` stage or journal entries remained. The previously documented empty, current-user-owned non-reparse Temp directory `cw-job-memory-xqtyo04b.suh` still exists (creation 2026-11-15 00:09:36, zero entries); it predates this repeat and remains a cleanup gap. This repeats selected shared AppContainer/Job Object lifecycle behavior only, not pinned Slang/Yosys isolation or disposable-boundary qualification. Source execution remains **Blocked**.
